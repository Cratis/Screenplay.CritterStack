// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Generation;
using Cratis.Screenplay.Generation.DotNet;
using Microsoft.CodeAnalysis;

namespace Cratis.CritterStack.Screenplay.Wolverine;

/// <summary>
/// Source-native facts shared by the native emission paths. A contribution must not repeat a fact id.
/// </summary>
internal static partial class WolverineFacts
{
    internal static void DeclareNativeArtifact(List<GenerationFact> facts, DotNetAnalysisContext context, NativeArtifact artifact)
    {
        var (key, name, file, memberType, evidence, authored) = artifact;

        // One declaration per observing site: Generation then orders all the evidence itself, as it does for the compatibility facts,
        // so diagnostic locations match whatever order the sites are discovered in.
        var site = $"{evidence.Source?.Path}:{evidence.Source?.StartLine}:{evidence.Source?.StartColumn}";
        if (key.Kind == ArtifactKind.ReadModel)
        {
            // A storage action and a decider read use the same type location but record different evidence strengths.
            site = $"{site}:{evidence.Strength}";
        }

        var id = new FactId { Value = BackendOccurrenceKeys.FactId($"{evidence.Adapter.Id}:artifact:{key.Subject.Value}:{key.Kind}:{site}", key.Scope) };
        if (facts.Exists(fact => fact.Id == id))
        {
            return;
        }

        var declared = facts.OfType<ArtifactDeclarationFact>().Any(fact => fact.Definition.Artifact == key);
        facts.Add(new ArtifactDeclarationFact
        {
            Id = id,
            Subject = key.Subject,
            Evidence = evidence,
            Definition = new() { Artifact = key, Name = name, File = file }
        });
        if (memberType is not null && !declared)
        {
            foreach (var member in WolverineCommandMembers.DeclareNative(memberType, key, context, evidence, authored))
            {
                AddNativeFact(facts, member);
            }
        }
    }

    internal static void AddNativeFact(List<GenerationFact> facts, GenerationFact fact)
    {
        if (!facts.Exists(existing => existing.Id == fact.Id))
        {
            facts.Add(fact);
        }
    }

    static void AddPersistenceRelationship(WolverineFactScope scope, RelationshipFact relationship)
    {
        if (scope.NativeContext is null)
        {
            scope.Facts.Add(relationship);
            return;
        }

        var existing = scope.Facts.OfType<RelationshipFact>().FirstOrDefault(fact => fact.Id == relationship.Id);
        if (existing is not null && existing.Definition != relationship.Definition)
        {
            var key = relationship.Definition.Key;
            relationship = relationship with
            {
                Id = new() { Value = $"{relationship.Id.Value}:{key.Kind}:{key.Discriminator}:{relationship.Definition.SourceMember}" }
            };
        }

        AddNativeFact(scope.Facts, relationship);
    }

    // AuthoredProperties limits the members to the named ones; null keeps every member.
    internal sealed record NativeArtifact(
        ArtifactKey Key,
        string Name,
        string? File,
        INamedTypeSymbol? MemberType,
        Evidence Evidence,
        IReadOnlyList<PropertyDefinition>? AuthoredProperties = null);
}
