// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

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
    /// Records the completed compatibility analysis without re-running adapter admission.
    /// </summary>
    /// <returns>The run snapshot for report generation.</returns>
    public AdapterRunSnapshot ToSnapshot() => new()
    {
        Adapters = [.. analyses.Select(analysis => ToRecord(analysis.Adapter, analysis.Contribution))]
    };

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
