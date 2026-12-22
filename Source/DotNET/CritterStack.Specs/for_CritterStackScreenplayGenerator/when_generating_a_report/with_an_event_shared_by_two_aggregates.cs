// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayGenerator.when_generating_a_report;

public class with_an_event_shared_by_two_aggregates : given.an_atomic_adapter_probe_context
{
    const string Application =
        """
        namespace Marten
        {
            public sealed class StoreOptions
            {
                public Events.Projections.ProjectionOptions Projections { get; } = new();
            }
        }

        namespace Marten.Events.Projections
        {
            public enum SnapshotLifecycle { Inline }
            public sealed class ProjectionOptions
            {
                public void Snapshot<T>(SnapshotLifecycle lifecycle) { }
            }
        }

        namespace App
        {
            public record OrderPlaced(System.Guid Id);

            public class Order
            {
                public System.Guid Id { get; set; }
                public void Apply(OrderPlaced placed) { }
            }

            public class Fulfillment
            {
                public System.Guid Id { get; set; }
                public void Apply(OrderPlaced placed) { }
            }

            public static class Configuration
            {
                public static void Configure(Marten.StoreOptions options)
                {
                    options.Projections.Snapshot<Order>(Marten.Events.Projections.SnapshotLifecycle.Inline);
                    options.Projections.Snapshot<Fulfillment>(Marten.Events.Projections.SnapshotLifecycle.Inline);
                }
            }
        }
        """;

    readonly CritterStackScreenplayGenerator _generator = new();
    DotNetAnalysisContext _context = null!;
    GeneratedScreenplayDefinition _plain = null!;
    GenerationReportResult _result = null!;

    void Establish()
    {
        _context = CreateContext(Application);
        _plain = _generator.Generate(_context.Projects, new());
    }

    void Because() => _result = _generator.GenerateReport(_context.Projects, new());

    [Fact] void should_emit_the_report() => _result.Report.ShouldNotBeNull();
    [Fact] void should_not_refuse_the_report() => _result.Refusals.Select(refusal => refusal.Code).ShouldBeEmpty();
    [Fact] void should_only_use_each_fact_id_once() => _result.Report!.Facts.CountBy(fact => fact.Id, StringComparer.Ordinal).Where(entry => entry.Value > 1).ShouldBeEmpty();
    [Fact] void should_preserve_the_generated_source() => _result.Definition.Source.ShouldEqual(_plain.Source);

    [Fact]
    void should_keep_both_event_observations() => _result.Report!.Facts.Count(fact =>
        fact.Origin == GenerationReportFactOrigin.Direct &&
        string.Equals(fact.Family, "artifact", StringComparison.Ordinal) &&
        fact.Subject.EndsWith("/App.OrderPlaced", StringComparison.Ordinal)).ShouldEqual(2);
}
