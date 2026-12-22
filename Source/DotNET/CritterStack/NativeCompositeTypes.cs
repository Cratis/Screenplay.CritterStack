// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Generation;
using Cratis.Screenplay.Generation.DotNet;

namespace Cratis.CritterStack.Screenplay;

/// <summary>
/// Completes a native contribution with the composite field types and enum concepts its artifacts use.
/// </summary>
static class NativeCompositeTypes
{
    /// <summary>
    /// Adds the field-type closure of the native artifacts and the enum concepts they use.
    /// </summary>
    /// <param name="context">The analysis context.</param>
    /// <param name="contribution">The native contribution.</param>
    /// <returns>The contribution with its composite field types and enum concepts.</returns>
    public static AdapterContribution AddTo(DotNetAnalysisContext context, AdapterContribution contribution)
    {
        var artifacts = contribution.Facts.Select(fact => fact switch
        {
            ArtifactDeclarationFact declaration => declaration.Definition.Artifact,
            ArtifactFact artifact => artifact.Definition.Key,
            _ => null
        }).OfType<ArtifactKey>().Distinct().ToArray();
        var admitted = artifacts.Where(key => key.Kind != ArtifactKind.Concept).ToLookup(key => key.Subject);
        var roots = context.Projects
            .SelectMany(project => new DotNetArtifactCatalog(project.Compilation).Types
                .SelectMany(type => admitted[project.SubjectForType(type)].Select(key => KeyValuePair.Create(type, key))))
            .ToArray();
        var declared = artifacts.Where(key => key.Kind == ArtifactKind.Concept).Select(key => key.Subject).ToHashSet();
        var closure = DotNetCompositeTypeFacts.EmitForArtifacts(roots, declared, context, contribution);
        var yielded = ConceptOnlyPoliciesOnComposites(contribution.Facts, closure.Facts);
        return EnumConceptFacts.AddToNative(context, contribution with
        {
            Facts = [.. contribution.Facts.Where(fact => !yielded.Contains(fact.Id) && !SupportsYielded(fact, yielded)), .. closure.Facts],
            Diagnostics = [.. contribution.Diagnostics, .. closure.Diagnostics]
        });
    }

    // A concept-only policy forbids binding to the composite the closure nominates for the same exact subject, which would leave the reference
    // unbound and capture the composite name. Those observations bind through the composite declaration instead, as the compatibility path does.
    static HashSet<FactId> ConceptOnlyPoliciesOnComposites(IEnumerable<GenerationFact> facts, IEnumerable<GenerationFact> closure)
    {
        HashSet<SubjectId> composites =
        [
            .. closure.OfType<ArtifactFact>()
                .Where(fact => fact.Definition.Key is { Kind: ArtifactKind.CompositeType, Scope: null })
                .Select(fact => fact.Definition.Key.Subject)
        ];
        var observed = facts.ToArray();
        HashSet<FactId> typeUses =
        [
            .. observed.OfType<ArtifactMemberTypeUseFact>()
                .Where(fact => fact.Definition.Type is { ObservedTypeSubject: { } subject, ObservedScope: null } && composites.Contains(subject))
                .Select(fact => fact.Id)
        ];
        return [.. observed.OfType<TypeUseBindingPolicyFact>().Where(policy => typeUses.Contains(policy.Definition.TypeUse)).Select(policy => policy.Id)];
    }

    // Method support for a removed policy would otherwise name a missing candidate and invalidate the method's eligibility metadata.
    static bool SupportsYielded(GenerationFact fact, HashSet<FactId> yielded) =>
        fact is MethodFactSupportFact { Definition.Candidate: { } candidate } && yielded.Contains(candidate);
}
