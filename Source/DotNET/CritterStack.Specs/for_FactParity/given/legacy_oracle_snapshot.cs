// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity.given;

// Test only: legacy marten:/wolverine: fact IDs cannot pass the combined adapter's prefix validator.
static class legacy_oracle_snapshot
{
    /// <summary>
    /// Composes the compatibility adapter with an independent concept producer as the public facade does: the composite closure (#149)
    /// sees the roster's concepts, references bind to the independent concepts, conflicting enum concepts yield, and missing ones are dropped.
    /// </summary>
    /// <param name="context">The analysis context.</param>
    /// <param name="independent">The independent concept producer's contribution.</param>
    /// <returns>The compatibility and independent contributions.</returns>
    public static IReadOnlyList<AdapterContribution> ComposeCompatibility(DotNetAnalysisContext context, AdapterContribution independent)
    {
        var compatibility = new CritterStackScreenplayAdapter().AnalyzeForComposition(context, new(), useSharedPlacement: context.Projects.Any(_ => _.SourceContext is not null));
        var bound = ConceptTypeReferenceBinder.Bind(context, [CritterStackScreenplayAdapter.WithCompositeTypes(context, compatibility, [compatibility, independent]), independent]);
        return ConceptTypeReferenceBinder.WithoutMissingTypes(context, ConceptTypeReferenceBinder.WithoutConflictingConcepts(bound));
    }

    public static AdapterRunSnapshot Create(IEnumerable<(AdapterDescriptor Descriptor, AdapterContribution Contribution)> contributions) => new()
    {
        Adapters =
        [
            .. contributions.Select(item => new AdapterRunRecord
            {
                Considered = true,
                Probed = true,
                Executed = true,
                Descriptor = item.Descriptor,
                Probe = new AdapterProbeApplicable(),
                Disposition = AdapterRunDisposition.Admitted,
                Execution = new AdapterExecutionCompleted
                {
                    Contribution = new AdapterContributionSnapshot
                    {
                        Descriptor = item.Descriptor,
                        Facts = [.. item.Contribution.Facts],
                        Diagnostics = [.. item.Contribution.Diagnostics]
                    }
                }
            })
        ]
    };
}
