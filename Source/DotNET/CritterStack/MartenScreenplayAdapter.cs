// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.Marten;
using Cratis.Screenplay.Generation;
using Cratis.Screenplay.Generation.DotNet;
using Microsoft.CodeAnalysis;

namespace Cratis.CritterStack.Screenplay;

/// <summary>
/// Analyzes authored Marten application source into framework-neutral Screenplay facts.
/// </summary>
public sealed class MartenScreenplayAdapter : IDescribedDotNetScreenplayAdapter, IDotNetScreenplayAdapter
{
    const string AdapterId = "marten";
    const string AdapterVersion = "1.0.0";

    /// <inheritdoc/>
    public AdapterIdentity Identity { get; } = new() { Id = AdapterId, Version = AdapterVersion };

    /// <inheritdoc/>
    public AdapterDescriptor Descriptor { get; } = new()
    {
        Identity = new AdapterIdentity { Id = AdapterId, Version = AdapterVersion },
        SourceLanguage = AdapterSourceLanguage.CSharp,
        Category = AdapterCategory.EventStore,
        CompatibleGenerationVersions = new GenerationVersionRange
        {
            MinimumInclusive = new Version(0, 44, 0)
        },
        RequiredHostCapabilities =
        [
            AdapterHostCapability.AuthoredSource,
            AdapterHostCapability.StableSourceLocations,
            AdapterHostCapability.SemanticAnalysis
        ],
        RequiredApiCapabilities = [CritterStackAdapterApiCapabilities.MartenApplication],
        EmittedFactCapabilities =
        [
            GenerationFactCapability.Artifact,
            GenerationFactCapability.ArtifactPlacement,
            GenerationFactCapability.ConceptRepresentation,
            GenerationFactCapability.Relationship,
            GenerationFactCapability.BackendScope,
            GenerationFactCapability.ArtifactUsageDeclaration,
            GenerationFactCapability.MethodArtifactUsage,
            GenerationFactCapability.ArtifactDeclaration,
            GenerationFactCapability.ArtifactMemberDeclaration,
            GenerationFactCapability.ArtifactMemberTypeUse,
            GenerationFactCapability.ArtifactMemberRoleSelection,
            GenerationFactCapability.TypeUseBinding,
            GenerationFactCapability.TypeUseBindingPolicy,
            GenerationFactCapability.TypeUseTargetOmitted,
            GenerationFactCapability.MethodFactSupport,
            GenerationFactCapability.OccurrenceOmissionDiagnostic,
            GenerationFactCapability.MixedSlicePlacementFallback
        ]
    };

    /// <inheritdoc/>
    public bool CanAnalyze(DotNetAnalysisContext context) => Probe(context) is AdapterProbeApplicable;

    /// <inheritdoc/>
    public AdapterProbeResult Probe(DotNetAnalysisContext context)
    {
        try
        {
            return CritterStackAdapterProbe.Applicable(
                CritterStackAdapterProbe.EvidenceFor(
                    context,
                    CritterStackAdapterProbe.IsMartenApi,
                    CritterStackAdapterApiCapabilities.MartenApplication,
                    "Marten",
                    includeAttributes: false),
                MartenDiagnosticCodes.UnsafeSourceMapping,
                "Marten");
        }
        catch (DotNetSourceTreeNotMapped)
        {
            return CritterStackAdapterProbe.UnsafeSourceMapping(MartenDiagnosticCodes.UnsafeSourceMapping, "Marten");
        }
    }

    /// <inheritdoc/>
    public AdapterContribution Analyze(DotNetAnalysisContext context, DotNetAdapterOptions options) =>
        WithCompositeTypes(context, AnalyzeForComposition(context, options));

    /// <summary>
    /// Adds the field-type closure of the native artifacts and the enum concepts they use.
    /// </summary>
    /// <param name="context">The analysis context.</param>
    /// <param name="contribution">The native contribution.</param>
    /// <returns>The contribution with its composite field types and enum concepts.</returns>
    internal static AdapterContribution WithCompositeTypes(DotNetAnalysisContext context, AdapterContribution contribution)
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
        return CritterStackEnumConcepts.AddToAtomic(context, contribution with
        {
            Facts = [.. contribution.Facts.Where(fact => !yielded.Contains(fact.Id) && !SupportsYielded(fact, yielded)), .. closure.Facts],
            Diagnostics = [.. contribution.Diagnostics, .. closure.Diagnostics]
        });
    }

    internal AdapterContribution AnalyzeWithReadModelIdentities(
        DotNetAnalysisContext context,
        DotNetAdapterOptions options,
        List<MartenReadModelIdentity> readModelIdentities) =>
        WithCompositeTypes(context, AnalyzeForComposition(context, options, readModelIdentities));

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

    AdapterContribution AnalyzeForComposition(
        DotNetAnalysisContext context,
        DotNetAdapterOptions options,
        List<MartenReadModelIdentity>? readModelIdentities = null)
    {
        var facts = new List<GenerationFact>();
        var diagnostics = new List<GenerationDiagnostic>();
        var placements = new List<CritterStackPlacementIntent>();
        var subjects = new CritterStackSubjectResolver(context);
        var (stores, ownership) = MartenStoreScopeDiscovery.DiscoverOwnership(context, Identity, subjects);
        facts.AddRange(stores.Facts);
        diagnostics.AddRange(stores.Diagnostics);
        var identities = readModelIdentities is null ? null : new MartenReadModelIdentities(context);

        foreach (var project in context.Projects)
        {
            var subjectCheckpoint = subjects.Checkpoint();
            var projections = identities is null ? null : new List<MartenReadModelProjection>();
            var collected = new MartenCollectedFacts(project, options, Identity, subjects)
            {
                NativeContext = context,
                ReadModelProjections = projections
            };
            var marten = MartenFacts.Discover(collected, stores);
            var observations = new MartenDocumentObservations(project, Identity, ownership, identities)
                .Discover(MartenProjectionDiscovery.Discover(project, Identity, stores));
            var documents = new MartenDocumentCandidates(project, context, subjects).Discover(observations);
            var reads = new MartenSessionReadFacts(project, Identity, subjects, ownership).Emit(observations);
            if (subjects.HasBlockingDiagnosticsSince(subjectCheckpoint))
            {
                continue;
            }

            identities?.ObserveProjections(project, projections!);
            facts.AddRange(marten.Facts);
            facts.AddRange(documents.Facts);
            facts.AddRange(reads);
            diagnostics.AddRange(marten.Diagnostics);
            diagnostics.AddRange(documents.Diagnostics);
            placements.AddRange(marten.Placements ?? []);
        }

        readModelIdentities?.AddRange(identities!.Resolve());
        diagnostics.AddRange(subjects.Diagnostics);
        facts.AddRange(CritterStackSourcePlacement.DeriveAtomic(context, options, placements, diagnostics));

        return new AdapterContribution
        {
            Adapter = Identity,
            Facts = facts,
            Diagnostics = diagnostics
        };
    }
}
