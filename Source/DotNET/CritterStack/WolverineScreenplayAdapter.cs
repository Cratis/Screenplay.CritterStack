// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.Wolverine;
using Cratis.Screenplay.Generation;
using Cratis.Screenplay.Generation.DotNet;

namespace Cratis.CritterStack.Screenplay;

/// <summary>
/// Analyzes authored Wolverine handlers, HTTP endpoints, and sagas into Screenplay facts without owning Marten documents or store facts.
/// Do not combine this adapter with <see cref="CritterStackScreenplayAdapter"/>.
/// </summary>
public sealed class WolverineScreenplayAdapter : IDescribedDotNetScreenplayAdapter, IDotNetScreenplayAdapter
{
    const string AdapterId = "wolverine";
    const string AdapterVersion = "1.0.0";

    /// <inheritdoc/>
    public AdapterIdentity Identity { get; } = new() { Id = AdapterId, Version = AdapterVersion };

    /// <inheritdoc/>
    public AdapterDescriptor Descriptor { get; } = new()
    {
        Identity = new AdapterIdentity { Id = AdapterId, Version = AdapterVersion },
        SourceLanguage = AdapterSourceLanguage.CSharp,
        Category = AdapterCategory.ApplicationFramework,
        CompatibleGenerationVersions = new GenerationVersionRange { MinimumInclusive = new Version(0, 44, 0) },
        RequiredHostCapabilities = CritterStackAdapterDescriptors.HostCapabilities,
        RequiredApiCapabilities = [CritterStackAdapterApiCapabilities.WolverineApplication],
        EmittedFactCapabilities =
        [
            .. CritterStackAdapterDescriptors.EmittedFacts,
            GenerationFactCapability.ArtifactDeclaration,
            GenerationFactCapability.ArtifactMemberDeclaration,
            GenerationFactCapability.ArtifactMemberTypeUse,
            GenerationFactCapability.ArtifactMemberRole,
            GenerationFactCapability.TypeUseBindingPolicy,
            GenerationFactCapability.TypeUseTargetOmitted,
            GenerationFactCapability.EntryPoint,
            GenerationFactCapability.EntryPointInputTransfer,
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
                [
                    .. CritterStackAdapterProbe.EvidenceFor(
                        context,
                        CritterStackAdapterProbe.IsWolverineApi,
                        CritterStackAdapterApiCapabilities.WolverineApplication,
                        "Wolverine",
                        includeAttributes: true),
                    .. CritterStackAdapterProbe.SagaEvidenceFor(context, CritterStackAdapterApiCapabilities.WolverineApplication)
                ],
                WolverineDiagnosticCodes.UnsafeSourceMapping,
                "Wolverine");
        }
        catch (DotNetSourceTreeNotMapped)
        {
            return CritterStackAdapterProbe.UnsafeSourceMapping(WolverineDiagnosticCodes.UnsafeSourceMapping, "Wolverine");
        }
    }

    /// <inheritdoc/>
    public AdapterContribution Analyze(DotNetAnalysisContext context, DotNetAdapterOptions options) =>
        WolverineFacts.EmitNative(context, options, Identity);
}
