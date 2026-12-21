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
            MinimumInclusive = new Version(0, 42, 0)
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
            GenerationFactCapability.OccurrenceOmissionDiagnostic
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

    static AdapterContribution WithCompositeTypes(DotNetAnalysisContext context, AdapterContribution contribution)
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
        return EnumConceptFacts.AddToNative(context, contribution with
        {
            Facts = [.. contribution.Facts, .. closure.Facts],
            Diagnostics = [.. contribution.Diagnostics, .. closure.Diagnostics]
        });
    }

    AdapterContribution AnalyzeForComposition(DotNetAnalysisContext context, DotNetAdapterOptions options)
    {
        var facts = new List<GenerationFact>();
        var diagnostics = new List<GenerationDiagnostic>();
        var placements = new List<CritterStackPlacementIntent>();
        var subjects = new CritterStackSubjectResolver(context);
        var (stores, ownership) = MartenStoreScopeDiscovery.DiscoverOwnership(context, Identity, subjects);
        facts.AddRange(stores.Facts);
        diagnostics.AddRange(stores.Diagnostics);

        foreach (var project in context.Projects)
        {
            var subjectCheckpoint = subjects.Checkpoint();
            var marten = MartenFacts.Discover(new MartenCollectedFacts(project, options, Identity, subjects) { NativeContext = context }, stores);
            var observations = new MartenDocumentObservations(project, Identity, ownership)
                .Discover(MartenProjectionDiscovery.Discover(project, Identity, stores));
            var documents = new MartenDocumentCandidates(project, context, subjects).Discover(observations);
            var reads = new MartenSessionReadFacts(project, Identity, subjects, ownership).Emit(observations);
            if (subjects.HasBlockingDiagnosticsSince(subjectCheckpoint))
            {
                continue;
            }

            facts.AddRange(marten.Facts);
            facts.AddRange(documents.Facts);
            facts.AddRange(reads);
            diagnostics.AddRange(marten.Diagnostics);
            diagnostics.AddRange(documents.Diagnostics);
            placements.AddRange(marten.Placements ?? []);
        }

        diagnostics.AddRange(subjects.Diagnostics);
        facts.AddRange(CritterStackSourcePlacement.Derive(context, options, placements, diagnostics));

        return new AdapterContribution
        {
            Adapter = Identity,
            Facts = facts,
            Diagnostics = diagnostics
        };
    }
}
