// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.Marten;
using Cratis.Screenplay.Generation;
using Cratis.Screenplay.Generation.DotNet;
using Microsoft.CodeAnalysis;

namespace Cratis.CritterStack.Screenplay.Wolverine;

internal static partial class WolverineFacts
{
    static readonly HashSet<string> _eventWrappers =
    [
        "JasperFx.Events.IEvent", "JasperFx.Events.IEvent`1", "Marten.Events.IEvent", "Marten.Events.IEvent`1"
    ];

    // Reflection also finds attributes that derive from the ignore attribute.
    internal static bool IsIgnoreAttribute(INamedTypeSymbol type) =>
        DotNetSymbols.IsOrInheritsFrom(type, WellKnownTypes.WolverineIgnoreAttribute) ||
        DotNetSymbols.IsOrInheritsFrom(type, WellKnownTypes.WolverineLegacyIgnoreAttribute);

    // Reflection finds the attribute on an overridden method too.
    internal static bool IsIgnoredMethod(IMethodSymbol method) => IsIgnored(method) || OverridesIgnored(method);

    internal static bool OverridesIgnored(IMethodSymbol method)
    {
        for (var current = method.OverriddenMethod; current is not null; current = current.OverriddenMethod)
        {
            if (PassesOnIgnore(current))
            {
                return true;
            }
        }

        return false;
    }

    internal static string NativeEffectId(AdapterIdentity adapter, string id)
    {
        const string legacyPrefix = "wolverine:";
        return adapter.Id == WolverineMartenScreenplayAdapter.AdapterId && id.StartsWith(legacyPrefix, StringComparison.Ordinal)
            ? $"{adapter.Id}:{id[legacyPrefix.Length..]}"
            : id;
    }

    // An attribute is inherited unless the closest usage declaration says otherwise.
    internal static bool IsInheritedAttribute(INamedTypeSymbol type)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            if (current.GetAttributes().FirstOrDefault(attribute => attribute.AttributeClass?.ToDisplayString() == "System.AttributeUsageAttribute") is { } usage)
            {
                return !usage.NamedArguments.Any(argument => argument.Key == nameof(AttributeUsageAttribute.Inherited) && argument.Value.Value is false);
            }
        }

        return true;
    }

    // Marten stores the data such a wrapper carries, not the wrapper.
    internal static bool IsEventWrapper(INamedTypeSymbol type) => IsWrapperType(type) || type.AllInterfaces.Any(IsWrapperType);

    static bool IsIgnored(ISymbol symbol) =>
        symbol.GetAttributes().Any(attribute => attribute.AttributeClass is { } type && IsIgnoreAttribute(type));

    static bool PassesOnIgnore(ISymbol symbol) =>
        symbol.GetAttributes().Any(attribute => attribute.AttributeClass is { } type && IsIgnoreAttribute(type) && IsInheritedAttribute(type));

    static bool IsPublicSourceType(INamedTypeSymbol type, DotNetProjectCompilation project) =>
        type.DeclaredAccessibility == Accessibility.Public && type.Locations.Any(_ => IsAuthoredSourceLocation(_, project));

    static bool IsPublicSourceMethod(IMethodSymbol method, DotNetProjectCompilation project) =>
        method.DeclaredAccessibility == Accessibility.Public &&
        method.MethodKind == MethodKind.Ordinary &&
        method.Locations.Any(_ => IsAuthoredSourceLocation(_, project));

    static bool IsAuthoredSourceLocation(Location location, DotNetProjectCompilation project) =>
        location.IsInSource &&
        location.SourceTree is not null &&
        project.AuthoredSyntaxTrees.Contains(location.SourceTree) &&
        !DotNetGeneratedSource.IsGenerated(location.SourceTree);

    static bool IsSourceType(ITypeSymbol type) =>
        type is INamedTypeSymbol { TypeKind: not TypeKind.Enum } named && named.Locations.Any(_ => _.IsInSource);

    static bool IsAuthoredEnum(ITypeSymbol type) =>
        type is INamedTypeSymbol { TypeKind: TypeKind.Enum } named && named.Locations.Any(_ => _.IsInSource);

    static INamedTypeSymbol? MessageElementType(ITypeSymbol type) => type switch
    {
        IArrayTypeSymbol { ElementType: INamedTypeSymbol element } when IsSourceType(element) => element,
        INamedTypeSymbol named when IsSourceType(named) => named,
        _ => null
    };

    static bool IsWrapperType(INamedTypeSymbol type) => _eventWrappers.Contains(DotNetSubjectIds.MetadataName(type.OriginalDefinition));

    static bool IsConcretePayload(ITypeSymbol? type) => type is { IsAbstract: false, TypeKind: TypeKind.Class or TypeKind.Struct };

    static bool IsEventPayloadType(ITypeSymbol type) =>
        type is INamedTypeSymbol named &&
        type.SpecialType == SpecialType.None &&
        (WolverineReturnConsequences.IsTimeoutMessage(named) || !WolverineReturnTypes.IsSpecialReturn(named)) &&
        !DotNetSubjectIds.MetadataName(named.OriginalDefinition).StartsWith("System.", StringComparison.Ordinal);

    static bool IsInfrastructureParameter(ITypeSymbol type)
    {
        if (WolverineEventStreams.IsEventStream(type))
        {
            return true;
        }

        if (type.SpecialType != SpecialType.None)
        {
            return true;
        }

        return type is INamedTypeSymbol named &&
               IsInfrastructureMetadataName(DotNetSubjectIds.MetadataName(named.OriginalDefinition));
    }

    static bool IsInfrastructureMetadataName(string metadataName) =>
        _infrastructureNamespacePrefixes.Any(prefix => metadataName.StartsWith(prefix, StringComparison.Ordinal)) ||
        metadataName == WellKnownTypes.JasperFxEventStoreOperations ||
        metadataName == "System.Threading.CancellationToken";

    static ArtifactFact Artifact(
        string id,
        ArtifactKey key,
        string name,
        string? file,
        IReadOnlyList<PropertyDefinition> properties,
        Evidence evidence) => Artifact(new WolverineArtifactFact(id, key, name, file, properties, evidence));

    static ArtifactFact Artifact(WolverineArtifactFact artifact) => new()
    {
        Id = new FactId { Value = BackendOccurrenceKeys.FactId(artifact.Id, artifact.Key.Scope) },
        Subject = artifact.Key.Subject,
        Definition = new ArtifactDefinition
        {
            Key = artifact.Key,
            Name = artifact.Name,
            File = artifact.File,
            Properties = artifact.Properties
        },
        Evidence = artifact.Evidence
    };

    static RelationshipFact Relationship(
        string id,
        SubjectId source,
        RelationshipKind kind,
        SubjectId target,
        Evidence evidence,
        string? sourceMember = null,
        string? targetMember = null,
        string? discriminator = null,
        bool isCollection = false,
        bool isOptional = false,
        BackendScopeKey? sourceScope = null,
        BackendScopeKey? targetScope = null) => Relationship(new WolverineRelationshipFact(id, source, kind, target, evidence)
        {
            SourceMember = sourceMember,
            TargetMember = targetMember,
            Discriminator = discriminator,
            IsCollection = isCollection,
            IsOptional = isOptional,
            SourceScope = sourceScope,
            TargetScope = targetScope
        });

    static RelationshipFact Relationship(WolverineRelationshipFact relationship) => new()
    {
        Id = new FactId { Value = BackendOccurrenceKeys.RelationshipId(NativeEffectId(relationship.Evidence.Adapter, relationship.Id), relationship.SourceScope, relationship.TargetScope) },
        Subject = relationship.Source,
        Definition = new RelationshipDefinition
        {
            Key = new RelationshipKey
            {
                Kind = relationship.Kind,
                Source = relationship.Source,
                Target = relationship.Target,
                Discriminator = relationship.Discriminator,
                SourceScope = relationship.SourceScope,
                TargetScope = relationship.TargetScope
            },
            SourceMember = relationship.SourceMember,
            TargetMember = relationship.TargetMember,
            IsCollection = relationship.IsCollection,
            IsOptional = relationship.IsOptional
        },
        Evidence = relationship.Evidence
    };

    static Evidence MethodEvidence(
        IMethodSymbol method,
        DotNetProjectCompilation project,
        AdapterIdentity adapter,
        EvidenceStrength strength,
        string explanation) =>
        CritterStackSource.EvidenceFor(method, adapter, project, strength, explanation);

    static SubjectId MethodSubject(DotNetProjectCompilation project, IMethodSymbol method, string role) => new()
    {
        Value = $"{DotNetMethodIdentity.SubjectFor(project, method).Value}:{role}"
    };

    static string? SourceFileOf(ISymbol symbol, DotNetProjectCompilation project) =>
        CritterStackSource.EvidenceFor(symbol, new AdapterIdentity { Id = "source", Version = "1" }, project, EvidenceStrength.Exact).Source?.Path;

    static string LowerFirst(string value) => value.Length == 0
        ? value
        : $"{char.ToLowerInvariant(value[0])}{value[1..]}";
}
