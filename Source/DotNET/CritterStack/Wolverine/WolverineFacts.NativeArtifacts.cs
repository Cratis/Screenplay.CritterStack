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
    static void DeclareNativeArtifact(List<GenerationFact> facts, DotNetAnalysisContext context, NativeArtifact artifact)
    {
        var (key, name, file, memberType, evidence) = artifact;

        // One declaration per observing site: Generation then orders all the evidence itself, as it does for the compatibility facts,
        // so diagnostic locations match whatever order the sites are discovered in.
        var site = $"{evidence.Source?.Path}:{evidence.Source?.StartLine}:{evidence.Source?.StartColumn}";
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
