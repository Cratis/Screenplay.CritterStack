// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.Wolverine;
using Cratis.Screenplay.Generation;
using Cratis.Screenplay.Generation.DotNet;

namespace Cratis.CritterStack.Screenplay;

/// <summary>
/// Admits authored Wolverine application source without requiring Marten and emits the entry points that need no persistence.
/// Every other recognised entry point is reported.
/// </summary>
sealed class WolverineScreenplayAdapter : IDescribedDotNetScreenplayAdapter, IDotNetScreenplayAdapter
{
    const string AdapterId = "wolverine";
    const string AdapterVersion = "1.0.0";

    public AdapterIdentity Identity { get; } = new() { Id = AdapterId, Version = AdapterVersion };

    public AdapterDescriptor Descriptor { get; } = new()
    {
        Identity = new AdapterIdentity { Id = AdapterId, Version = AdapterVersion },
        SourceLanguage = AdapterSourceLanguage.CSharp,
        Category = AdapterCategory.ApplicationFramework,
        CompatibleGenerationVersions = new GenerationVersionRange { MinimumInclusive = new Version(0, 42, 0) },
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
            GenerationFactCapability.EntryPoint,
            GenerationFactCapability.EntryPointInputTransfer
        ]
    };

    public bool CanAnalyze(DotNetAnalysisContext context) => Probe(context) is AdapterProbeApplicable;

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
                CritterStackAdapterProbe.WolverineUnsafeSourceMapping,
                "Wolverine");
        }
        catch (DotNetSourceTreeNotMapped)
        {
            return CritterStackAdapterProbe.UnsafeSourceMapping(CritterStackAdapterProbe.WolverineUnsafeSourceMapping, "Wolverine");
        }
    }

    public AdapterContribution Analyze(DotNetAnalysisContext context, DotNetAdapterOptions options) =>
        WolverineFacts.EmitNative(context, options, Identity);
}
