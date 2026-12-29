// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.Marten;
using Cratis.CritterStack.Screenplay.Wolverine;
using Cratis.Screenplay.Generation;
using Cratis.Screenplay.Generation.DotNet;
using Cratis.Screenplay.Generation.DotNet.Vogen;
using Microsoft.CodeAnalysis;

namespace Cratis.CritterStack.Screenplay;

/// <summary>
/// Defines a generator that creates a verified Screenplay definition from composed .NET source semantics.
/// </summary>
public interface ICritterStackScreenplayGenerator
{
    /// <summary>
    /// Generates from one Roslyn compilation.
    /// </summary>
    /// <param name="compilation">The application compilation.</param>
    /// <param name="options">Generation options.</param>
    /// <returns>The generated Screenplay definition.</returns>
    GeneratedScreenplayDefinition Generate(Compilation compilation, CritterStackScreenplayOptions options);

    /// <summary>
    /// Generates from project-aware Roslyn compilations that form one application.
    /// </summary>
    /// <param name="projects">The project compilations to analyze together.</param>
    /// <param name="options">Generation options.</param>
    /// <returns>The generated Screenplay definition.</returns>
    GeneratedScreenplayDefinition Generate(
        IReadOnlyList<DotNetProjectCompilation> projects,
        CritterStackScreenplayOptions options);
}

/// <summary>
/// Generates verified Screenplay definitions from independently composed .NET source adapters.
/// </summary>
/// <param name="adapters">The independently identified source adapters.</param>
/// <param name="generator">The shared Screenplay definition generator.</param>
public sealed class CritterStackScreenplayGenerator(
    IReadOnlyList<IDotNetScreenplayAdapter> adapters,
    ScreenplayDefinitionGenerator generator) : ICritterStackScreenplayGenerator
{
    /// <summary>
    /// Initializes the generator with the default Vogen concept and Critter Stack adapters.
    /// </summary>
    public CritterStackScreenplayGenerator()
        : this(
            [new VogenConceptScreenplayAdapter(), new CritterStackScreenplayAdapter()],
            new ScreenplayDefinitionGenerator())
    {
    }

    /// <summary>
    /// Initializes the generator with one adapter and a shared generation pipeline.
    /// </summary>
    /// <param name="adapter">The source adapter.</param>
    /// <param name="generator">The shared Screenplay definition generator.</param>
    public CritterStackScreenplayGenerator(
        IDotNetScreenplayAdapter adapter,
        ScreenplayDefinitionGenerator generator)
        : this([adapter], generator)
    {
    }

    /// <summary>
    /// Initializes the generator with an externally composed adapter list and the default shared generation pipeline.
    /// </summary>
    /// <param name="adapters">The independently identified source adapters.</param>
    public CritterStackScreenplayGenerator(IReadOnlyList<IDotNetScreenplayAdapter> adapters)
        : this(adapters, new ScreenplayDefinitionGenerator())
    {
    }

    /// <inheritdoc/>
    public GeneratedScreenplayDefinition Generate(Compilation compilation, CritterStackScreenplayOptions options)
    {
        var name = compilation.AssemblyName ?? "Application";
        return Generate(
            [
                new DotNetProjectCompilation
                {
                    Name = name,
                    Compilation = compilation,
                    AuthoredSyntaxTrees = compilation.SyntaxTrees.ToHashSet()
                }
            ],
            options,
            useCompatibilityPlacement: true);
    }

    /// <inheritdoc/>
    public GeneratedScreenplayDefinition Generate(
        IReadOnlyList<DotNetProjectCompilation> projects,
        CritterStackScreenplayOptions options) =>
        Generate(
            projects,
            options,
            useCompatibilityPlacement: projects.All(_ => _.SourceContext is null));

    /// <summary>
    /// Generates a Screenplay definition and its realization report from one analysis of the selected projects.
    /// </summary>
    /// <remarks>
    /// The definition also reports omitted artifacts and relationships that <c>Generate</c> does not report.
    /// In a composed run, later facts with a repeated ID receive a suffix in the report only if no adapter input
    /// refers to that ID and the generated source and diagnostic details are unchanged.
    /// </remarks>
    /// <param name="projects">The project compilations to analyze together.</param>
    /// <param name="options">Generation options.</param>
    /// <returns>The generated definition and canonical report, or the definition and report refusal diagnostics.</returns>
    public GenerationReportResult GenerateReport(
        IReadOnlyList<DotNetProjectCompilation> projects,
        CritterStackScreenplayOptions options)
    {
        var identities = new List<MartenReadModelIdentity>();
        var (generationOptions, snapshot, composition) = Analyze(projects, options, projects.All(_ => _.SourceContext is null), identities);
        var keys = identities.Exists(identity => identity.Member is not null)
            ? CritterStackReadModelKeys.Select(GenerateDefinition(generationOptions, snapshot, composition), identities)
            : [];
        var reportSnapshot = CritterStackReadModelKeys.AddTo(snapshot ?? composition!.ToSnapshot(), keys);
        return snapshot is not null
            ? generator.GenerateReport(reportSnapshot, generationOptions, new())
            : GenerateComposedReport(reportSnapshot, generationOptions);
    }

    internal GeneratedScreenplayDefinition GenerateCompatibility(
        IReadOnlyList<DotNetProjectCompilation> projects,
        CritterStackScreenplayOptions options) =>
        Generate(projects, options, useCompatibilityPlacement: true);

    static bool HasSameOutcome(GeneratedScreenplayDefinition original, GeneratedScreenplayDefinition retry)
    {
        if (!string.Equals(original.Source, retry.Source, StringComparison.Ordinal))
        {
            return false;
        }

        var originalDiagnostics = original.Diagnostics.ToLookup(Key);
        var retryDiagnostics = retry.Diagnostics.ToLookup(Key);
        return originalDiagnostics.Count == retryDiagnostics.Count && originalDiagnostics.All(group => group.Count() == retryDiagnostics[group.Key].Count());

        static (string Code, GenerationDiagnosticSeverity Severity, GenerationDiagnosticOutcome? Outcome, string Message, SubjectId? Subject, SourceRange? Source) Key(GenerationDiagnostic diagnostic) =>
            (diagnostic.Code, diagnostic.Severity, diagnostic.Outcome, diagnostic.Message, diagnostic.Subject, diagnostic.Source);
    }

    GenerationReportResult GenerateComposedReport(AdapterRunSnapshot snapshot, ScreenplayGenerationOptions options)
    {
        var original = generator.GenerateReport(snapshot, options, new());
        if (!original.Refusals.Any(refusal => string.Equals(refusal.Code, GenerationDiagnosticCodes.DuplicateReportIdentity, StringComparison.Ordinal)) ||
            ComposedAdapterRun.WithUniqueFactIds(snapshot) is not { } unique)
        {
            return original;
        }

        var retry = generator.GenerateReport(unique, options, new());

        // Keep the refusal if changing IDs affected generation rather than just report identity.
        return retry.Report is not null && HasSameOutcome(original.Definition, retry.Definition) ? retry : original;
    }

    GeneratedScreenplayDefinition Generate(
        IReadOnlyList<DotNetProjectCompilation> projects,
        CritterStackScreenplayOptions options,
        bool useCompatibilityPlacement)
    {
        var identities = new List<MartenReadModelIdentity>();
        var (generationOptions, snapshot, composition) = Analyze(projects, options, useCompatibilityPlacement, identities);
        var baseline = GenerateDefinition(generationOptions, snapshot, composition);
        if (!identities.Exists(identity => identity.Member is not null)) return baseline;
        var keys = CritterStackReadModelKeys.Select(baseline, identities);
        if (keys.Length == 0) return baseline;
        return snapshot is not null
            ? generator.Generate(CritterStackReadModelKeys.AddTo(snapshot, keys), generationOptions)
            : generator.Generate(composition!.Contributions.Select(contribution => CritterStackReadModelKeys.AddTo(contribution, keys)), generationOptions);
    }

    GeneratedScreenplayDefinition GenerateDefinition(ScreenplayGenerationOptions options, AdapterRunSnapshot? snapshot, ComposedAdapterRun? composition) =>
        snapshot is not null ? generator.Generate(snapshot, options) : generator.Generate(composition!.Contributions, options);

    (ScreenplayGenerationOptions Options, AdapterRunSnapshot? Snapshot, ComposedAdapterRun? Composition) Analyze(
        IReadOnlyList<DotNetProjectCompilation> projects,
        CritterStackScreenplayOptions options,
        bool useCompatibilityPlacement,
        List<MartenReadModelIdentity> identities)
    {
        var hasCombinedAdapter = adapters.Any(adapter => adapter is CritterStackScreenplayAdapter);
        RejectOverlappingCoverage(hasCombinedAdapter);

        var context = new DotNetAnalysisContext(projects);
        var adapterOptions = new DotNetAdapterOptions
        {
            FeatureRoot = options.FeatureRoot,
            Module = options.Module,
            NamespaceSegmentsToSkip = options.NamespaceSegmentsToSkip
        };
        var generationOptions = new ScreenplayGenerationOptions
        {
            Domain = options.Domain ?? (projects.Count == 1 ? projects[0].Name : "Application")
        };
        if (!hasCombinedAdapter && adapters.Any(adapter => adapter is IDescribedDotNetScreenplayAdapter))
        {
            var roster = adapters.Select(adapter => adapter switch
            {
                MartenScreenplayAdapter marten when adapters.Count > 1 =>
                    DotNetAdapterRegistration.For(new MartenWithReadModelIdentities(marten, identities)),
                IDescribedDotNetScreenplayAdapter described => DotNetAdapterRegistration.For(described),
                _ => DotNetAdapterRegistration.ForLegacy(adapter)
            });
            return (generationOptions, DotNetAdapterRunner.Run(roster, context, adapterOptions), null);
        }

        return (generationOptions, null, AnalyzeComposition(context, adapterOptions, options.FollowAuthoredAbstractions, useCompatibilityPlacement, identities));
    }

    ComposedAdapterRun AnalyzeComposition(
        DotNetAnalysisContext context,
        DotNetAdapterOptions adapterOptions,
        bool followAuthoredAbstractions,
        bool useCompatibilityPlacement,
        List<MartenReadModelIdentity> identities)
    {
        var implementations = followAuthoredAbstractions ? new AuthoredImplementationManifest(context) : null;
        var analyses = adapters.Select(AnalyzeAdapter).ToArray();
        var applicable = analyses.Where(analysis => analysis.Applies).ToArray();
        var contributions = applicable.Select(analysis => analysis.Contribution!).ToArray();
        var withComposites = applicable.Select(analysis => analysis.Adapter is CritterStackScreenplayAdapter
            ? CritterStackScreenplayAdapter.WithCompositeTypes(context, analysis.Contribution!, contributions)
            : analysis.Contribution!);
        var boundContributions = ConceptTypeReferenceBinder.WithoutMissingTypes(
            context,
            ConceptTypeReferenceBinder.WithoutConflictingConcepts(ConceptTypeReferenceBinder.Bind(context, [.. withComposites])));

        // Binding preserves the order of applicable contributions.
        var boundIndex = 0;
        for (var index = 0; index < analyses.Length; index++)
        {
            if (analyses[index].Applies)
            {
                analyses[index].Contribution = boundContributions[boundIndex++];
            }
        }

        return new([.. analyses.Select(analysis => (analysis.Adapter, analysis.Contribution))]);

        (IDotNetScreenplayAdapter Adapter, bool Applies, AdapterContribution? Contribution) AnalyzeAdapter(IDotNetScreenplayAdapter adapter) => adapter.CanAnalyze(context)
            ? (adapter, true, adapter switch
            {
                CritterStackScreenplayAdapter critterStack => critterStack.AnalyzeForComposition(context, adapterOptions, useSharedPlacement: !useCompatibilityPlacement, implementations: implementations, readModelIdentities: identities),
                _ => adapter.Analyze(context, adapterOptions)
            })
            : (adapter, false, null);
    }

    void RejectOverlappingCoverage(bool hasCombinedAdapter)
    {
        if (hasCombinedAdapter && adapters.Any(adapter => adapter is MartenScreenplayAdapter or WolverineScreenplayAdapter or WolverineMartenScreenplayAdapter))
        {
            throw new OverlappingCritterStackAdapters();
        }
    }

    sealed class MartenWithReadModelIdentities(MartenScreenplayAdapter adapter, List<MartenReadModelIdentity> identities) : IDescribedDotNetScreenplayAdapter
    {
        public AdapterDescriptor Descriptor => adapter.Descriptor;

        public AdapterProbeResult Probe(DotNetAnalysisContext context) => adapter.Probe(context);

        public AdapterContribution Analyze(DotNetAnalysisContext context, DotNetAdapterOptions options) =>
            adapter.AnalyzeWithReadModelIdentities(context, options, identities);
    }
}
