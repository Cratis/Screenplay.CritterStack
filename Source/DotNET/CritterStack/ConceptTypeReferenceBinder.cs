// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Generation;
using Cratis.Screenplay.Generation.DotNet;
using Microsoft.CodeAnalysis;

namespace Cratis.CritterStack.Screenplay;

static class ConceptTypeReferenceBinder
{
    public static IReadOnlyList<AdapterContribution> Bind(
        DotNetAnalysisContext context,
        IReadOnlyList<AdapterContribution> contributions)
    {
        var conceptSubjects = contributions
            .SelectMany(_ => _.Facts)
            .OfType<ArtifactFact>()
            .Where(_ => _.Definition.Key.Kind == ArtifactKind.Concept)
            .Select(_ => _.Subject)
            .ToHashSet();
        if (conceptSubjects.Count == 0)
        {
            return contributions;
        }

        var sourceTypes = SourceTypes(context);

        return
        [
            .. contributions.Select(contribution => contribution with
            {
                Facts =
                [
                    .. contribution.Facts.Select(fact => fact is ArtifactFact artifact
                        ? BindArtifact(context, artifact, conceptSubjects, sourceTypes)
                        : fact)
                ]
            })
        ];
    }

    public static IReadOnlyList<AdapterContribution> WithoutConflictingConcepts(IReadOnlyList<AdapterContribution> contributions) =>
        EnumConceptFacts.WithoutCapturedNames(EnumConceptFacts.WithoutConflictingNames(contributions));

    public static AdapterContribution ObserveFieldTypes(
        DotNetAnalysisContext context,
        AdapterContribution contribution,
        IReadOnlyList<KeyValuePair<INamedTypeSymbol, ArtifactKey>> roots)
    {
        var types = roots.ToLookup(root => root.Value, root => root.Key);
        return contribution with
        {
            Facts =
            [
                .. contribution.Facts.Select(fact => fact is ArtifactFact artifact &&
                    types[artifact.Definition.Key].FirstOrDefault() is { } sourceType
                        ? RewriteProperties(artifact, sourceType, (property, sourceProperty) => ObserveFieldType(context, property, sourceProperty))
                        : fact)
            ]
        };
    }

    /// <summary>
    /// Keeps the plain name, shape, and optionality of properties whose exact type is not declared as a value type.
    /// </summary>
    /// <param name="context">The analysis context identifying enums intentionally left as plain names.</param>
    /// <param name="contributions">The contributions after concept and composite nomination.</param>
    /// <returns>The contributions whose property type subjects all reference declared value types.</returns>
    public static IReadOnlyList<AdapterContribution> WithoutMissingTypes(DotNetAnalysisContext context, IReadOnlyList<AdapterContribution> contributions)
    {
        var valueSubjects = contributions
            .SelectMany(_ => _.Facts)
            .OfType<ArtifactFact>()
            .Where(_ => _.Definition.Key.Kind is ArtifactKind.Concept or ArtifactKind.CompositeType)
            .Select(_ => _.Subject)
            .ToHashSet();
        var unnamedEnums = SourceTypes(context)
            .Where(pair => pair.Value.TypeKind == TypeKind.Enum && !valueSubjects.Contains(pair.Key))
            .Select(pair => pair.Key)
            .ToHashSet();
        bool IsMissing(PropertyDefinition property) => property.Type.Subject is { } subject && !valueSubjects.Contains(subject);

        return
        [
            .. contributions.Select(contribution => contribution with
            {
                Facts =
                [
                    .. contribution.Facts.Select(fact => fact switch
                    {
                        ArtifactFact artifact when artifact.Definition.Properties.Any(IsMissing) => artifact with
                        {
                            Definition = artifact.Definition with
                            {
                                Properties =
                                [
                                    .. artifact.Definition.Properties.Select(property => IsMissing(property)
                                        ? property with { Type = property.Type with { Subject = null } }
                                        : property)
                                ]
                            }
                        },
                        ArtifactMemberTypeUseFact member when member.Definition.Member.Artifact.Kind == ArtifactKind.CompositeType &&
                            member.Definition.Type is { ObservedScope: null, Nodes: null, ObservedTypeSubject: { } subject } && unnamedEnums.Contains(subject) => member with
                        {
                            Definition = member.Definition with { Type = member.Definition.Type with { ObservedTypeSubject = null } }
                        },
                        _ => fact
                    })
                ]
            })
        ];
    }

    public static IReadOnlySet<SubjectId> ReferencedSubjects(
        DotNetAnalysisContext context,
        IEnumerable<ArtifactFact> artifacts)
    {
        var sourceTypes = SourceTypes(context);
        var materialized = artifacts.ToArray();

        return materialized
            .Where(artifact => sourceTypes.ContainsKey(artifact.Subject))
            .SelectMany(artifact => PropertiesOf(sourceTypes[artifact.Subject])
                .GroupBy(property => PropertyName(property.Name), StringComparer.Ordinal)
                .Select(group => group.First())
                .Where(property => artifact.Definition.Properties.Any(_ => _.Name == PropertyName(property.Name))))
            .Select(property => DotNetTypeShapes.TypeReferenceFor(property.Type, context).Subject)
            .OfType<SubjectId>()
            .Concat(materialized.SelectMany(artifact => artifact.Definition.Properties)
                .Select(property => property.Type.Subject).OfType<SubjectId>())
            .ToHashSet();
    }

    static Dictionary<SubjectId, INamedTypeSymbol> SourceTypes(DotNetAnalysisContext context) => context.Projects
        .SelectMany(project => new DotNetArtifactCatalog(project.Compilation).Types
            .Select(type => new { Subject = project.SubjectForType(type), Type = type }))
        .GroupBy(_ => _.Subject)
        .ToDictionary(_ => _.Key, _ => _.First().Type);

    static ArtifactFact BindArtifact(
        DotNetAnalysisContext context,
        ArtifactFact artifact,
        IReadOnlySet<SubjectId> conceptSubjects,
        Dictionary<SubjectId, INamedTypeSymbol> sourceTypes)
    {
        return sourceTypes.TryGetValue(artifact.Subject, out var sourceType)
            ? RewriteProperties(artifact, sourceType, (property, sourceProperty) => BindProperty(context, property, conceptSubjects, sourceProperty))
            : artifact;
    }

    static ArtifactFact RewriteProperties(
        ArtifactFact artifact,
        INamedTypeSymbol sourceType,
        Func<PropertyDefinition, IPropertySymbol, PropertyDefinition> rewrite)
    {
        var sourceProperties = PropertiesOf(sourceType)
            .GroupBy(_ => PropertyName(_.Name), StringComparer.Ordinal)
            .ToDictionary(_ => _.Key, _ => _.First(), StringComparer.Ordinal);
        var properties = artifact.Definition.Properties
            .Select(property => sourceProperties.TryGetValue(property.Name, out var sourceProperty) ? rewrite(property, sourceProperty) : property)
            .ToArray();

        return artifact with { Definition = artifact.Definition with { Properties = properties } };
    }

    static PropertyDefinition BindProperty(
        DotNetAnalysisContext context,
        PropertyDefinition property,
        IReadOnlySet<SubjectId> conceptSubjects,
        IPropertySymbol sourceProperty)
    {
        var type = DotNetTypeShapes.TypeReferenceFor(sourceProperty.Type, context);
        return type.Subject is not null && conceptSubjects.Contains(type.Subject)
            ? property with { Type = type }
            : property;
    }

    static PropertyDefinition ObserveFieldType(DotNetAnalysisContext context, PropertyDefinition property, IPropertySymbol sourceProperty)
    {
        var observed = DotNetTypeShapes.TypeReferenceFor(sourceProperty.Type, context);
        return property.Type.Subject is null && observed.Subject is not null &&
            string.Equals(property.Type.Name, observed.Name, StringComparison.Ordinal) && property.Type.IsCollection == observed.IsCollection
                ? property with { Type = property.Type with { Subject = observed.Subject } }
                : property;
    }

    static IEnumerable<IPropertySymbol> PropertiesOf(INamedTypeSymbol type)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            foreach (var property in current.GetMembers()
                         .OfType<IPropertySymbol>()
                         .Where(_ => !_.IsStatic &&
                                     !_.IsIndexer &&
                                     _.DeclaredAccessibility == Accessibility.Public &&
                                     _.GetMethod?.DeclaredAccessibility == Accessibility.Public)
                         .OrderBy(SourceOrder)
                         .ThenBy(_ => _.Name, StringComparer.Ordinal))
            {
                yield return property;
            }
        }
    }

    static int SourceOrder(ISymbol member) => member.Locations
        .Where(_ => _.IsInSource)
        .Select(_ => _.SourceSpan.Start)
        .DefaultIfEmpty(int.MaxValue)
        .Min();

    static string PropertyName(string value) => value.Length == 0
        ? value
        : $"{char.ToLowerInvariant(value[0])}{value[1..]}";
}
