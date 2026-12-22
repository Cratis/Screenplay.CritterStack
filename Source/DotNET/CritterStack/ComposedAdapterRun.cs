// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Globalization;
using Cratis.Screenplay.Generation;
using Cratis.Screenplay.Generation.DotNet;

namespace Cratis.CritterStack.Screenplay;

/// <summary>
/// Holds the bound contributions and applicability of the compatibility roster.
/// </summary>
/// <param name="analyses">Each adapter and its bound contribution, or no contribution if it did not apply.</param>
sealed class ComposedAdapterRun(IReadOnlyList<(IDotNetScreenplayAdapter Adapter, AdapterContribution? Contribution)> analyses)
{
    /// <summary>
    /// Gets the contributions for generation without a report.
    /// </summary>
    public IEnumerable<AdapterContribution> Contributions => analyses.Select(analysis => analysis.Contribution).OfType<AdapterContribution>();

    /// <summary>
    /// Creates a report retry snapshot if every repeated fact ID is unreferenced by adapter input.
    /// </summary>
    /// <param name="snapshot">The original composed snapshot.</param>
    /// <returns>A snapshot with occurrence IDs, or no snapshot if the input cannot be retried.</returns>
    public static AdapterRunSnapshot? WithUniqueFactIds(AdapterRunSnapshot snapshot)
    {
        var contributions = snapshot.Adapters.Select(record => record.Execution).OfType<AdapterExecutionCompleted>()
            .Select(execution => execution.Contribution).ToArray();
        var ids = contributions.SelectMany(contribution => contribution.Facts).CountBy(fact => fact.Id).ToArray();
        var repeated = ids.Where(entry => entry.Value > 1).Select(entry => entry.Key).ToHashSet();
        var reserved = contributions.SelectMany(ReferencedIds).ToHashSet();
        if (repeated.Count == 0 || reserved.Overlaps(repeated))
        {
            return null;
        }

        reserved.UnionWith(ids.Select(entry => entry.Key));
        var ordinals = new Dictionary<FactId, int>();
        return snapshot with { Adapters = [.. snapshot.Adapters.Select(RenameFacts)] };

        AdapterRunRecord RenameFacts(AdapterRunRecord record) => record.Execution is AdapterExecutionCompleted execution
            ? record with { Execution = execution with { Contribution = execution.Contribution with { Facts = [.. execution.Contribution.Facts.Select(Rename)] } } }
            : record;

        GenerationFact Rename(GenerationFact fact)
        {
            if (ordinals.TryAdd(fact.Id, 1))
            {
                return fact;
            }

            var ordinal = ordinals[fact.Id];
            FactId id;
            do
            {
                id = new() { Value = string.Create(CultureInfo.InvariantCulture, $"{fact.Id.Value}:occurrence:{++ordinal}") };
            }
            while (!reserved.Add(id));

            ordinals[fact.Id] = ordinal;
            return fact with { Id = id };
        }
    }

    /// <summary>
    /// Records the completed compatibility analysis without re-running adapter admission.
    /// </summary>
    /// <returns>The run snapshot for report generation.</returns>
    public AdapterRunSnapshot ToSnapshot() => new()
    {
        Adapters = [.. analyses.Select(analysis => ToRecord(analysis.Adapter, analysis.Contribution))]
    };

    static IEnumerable<FactId> ReferencedIds(AdapterContributionSnapshot contribution) => contribution.Facts
        .Select(fact => fact switch
        {
            MethodFactSupportFact support => support.Definition?.Candidate,
            TypeUseBindingPolicyFact policy => policy.Definition?.TypeUse,
            TypeUseCompatibilityProjectionFact projection => projection.Definition?.TypeUse,
            _ => null
        })
        .OfType<FactId>()
        .Concat(contribution.Diagnostics.Concat(contribution.Facts.SelectMany(FactDiagnostics)).OfType<GenerationDiagnostic>().SelectMany(DiagnosticIds));

    static IEnumerable<GenerationDiagnostic> FactDiagnostics(GenerationFact fact) => fact switch
    {
        ArtifactMemberRoleSelectionFact selection => selection.Definition?.Diagnostics ?? [],
        MethodFactSupportFact support => (support.Definition?.Alternatives ?? []).SelectMany(alternative => alternative?.Diagnostics ?? []),
        _ => SingleFactDiagnostic(fact) is { } diagnostic ? [diagnostic] : []
    };

    static GenerationDiagnostic? SingleFactDiagnostic(GenerationFact fact) => fact switch
    {
        ArtifactDeclarationFact declaration => declaration.Definition?.NameConflictYield?.Diagnostic,
        DeclarationInputMemberTargetOmittedFact omission => omission.Definition?.Diagnostic,
        MethodDiagnosticProjectionFact projection => projection.Definition?.Diagnostic,
        MethodExecutionClassificationFact classification => classification.Definition?.OmissionReason,
        OccurrenceOmissionDiagnosticFact omission => omission.Definition?.Diagnostic,
        TypeUseTargetOmittedFact omission => omission.Definition?.Diagnostic,
        _ => null
    };

    static IEnumerable<FactId> DiagnosticIds(GenerationDiagnostic diagnostic)
    {
        IEnumerable<FactId> facts = diagnostic.Facts.IsDefaultOrEmpty ? [] : diagnostic.Facts;
        return facts.Concat(diagnostic.Lineage?.Inputs is { IsDefaultOrEmpty: false } inputs ? inputs : []);
    }

    static AdapterRunRecord ToRecord(IDotNetScreenplayAdapter adapter, AdapterContribution? contribution)
    {
        var descriptor = adapter is IDescribedDotNetScreenplayAdapter described
            ? described.Descriptor
            : new AdapterDescriptor
            {
                Identity = adapter.Identity,
                SourceLanguage = AdapterSourceLanguage.CSharp,
                Category = AdapterCategory.Legacy
            };
        return contribution is null
            ? new AdapterRunRecord
            {
                Considered = true,
                Probed = true,
                Descriptor = descriptor,
                Probe = new AdapterProbeNotApplicable(),
                Disposition = AdapterRunDisposition.NotApplicable
            }
            : new AdapterRunRecord
            {
                Considered = true,
                Probed = true,
                Executed = true,
                Descriptor = descriptor,
                Probe = new AdapterProbeApplicable(),
                Disposition = AdapterRunDisposition.Admitted,
                Execution = new AdapterExecutionCompleted
                {
                    Contribution = new AdapterContributionSnapshot
                    {
                        Descriptor = descriptor,
                        Facts = [.. contribution.Facts],
                        Diagnostics = [.. contribution.Diagnostics]
                    }
                }
            };
    }
}
