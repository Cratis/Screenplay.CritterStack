// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Generation;
using Cratis.Screenplay.Generation.DotNet;
using Microsoft.CodeAnalysis;

namespace Cratis.CritterStack.Screenplay.Wolverine;

/// <summary>
/// Source-native facts shared by the native emission paths. A contribution must not repeat a fact id, so equal facts are kept once.
/// </summary>
internal static partial class WolverineFacts
{
    static void DeclareNativeArtifact(List<GenerationFact> facts, DotNetAnalysisContext context, NativeArtifact artifact)
    {
        var (key, name, file, memberType, evidence) = artifact;
        var id = new FactId { Value = BackendOccurrenceKeys.FactId($"{evidence.Adapter.Id}:artifact:{key.Subject.Value}:{key.Kind}", key.Scope) };
        if (facts.Exists(fact => fact.Id == id))
        {
            return;
        }

        facts.Add(new ArtifactDeclarationFact
        {
            Id = id,
            Subject = key.Subject,
            Evidence = evidence,
            Definition = new() { Artifact = key, Name = name, File = file }
        });
        if (memberType is not null)
        {
            facts.AddRange(WolverineCommandMembers.DeclareNative(memberType, key, context, evidence));
        }
    }

    // The same id with a different definition is a distinct relationship, so it is told apart by its discriminator rather than dropped.
    static void AddNativeRelationship(List<GenerationFact> facts, RelationshipFact relationship, string discriminator)
    {
        var existing = facts.OfType<RelationshipFact>().FirstOrDefault(fact => fact.Id == relationship.Id);
        if (existing is null)
        {
            facts.Add(relationship);
        }
        else if (existing.Definition != relationship.Definition)
        {
            AddNativeFact(facts, relationship with { Id = new() { Value = $"{relationship.Id.Value}:{discriminator}" } });
        }
    }

    static void AddNativeFact(List<GenerationFact> facts, GenerationFact fact)
    {
        if (!facts.Exists(existing => existing.Id == fact.Id))
        {
            facts.Add(fact);
        }
    }

    sealed record NativeArtifact(ArtifactKey Key, string Name, string? File, INamedTypeSymbol? MemberType, Evidence Evidence);
}
