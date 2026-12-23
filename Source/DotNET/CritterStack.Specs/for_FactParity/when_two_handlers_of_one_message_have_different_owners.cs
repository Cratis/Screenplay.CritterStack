// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity;

public class when_two_handlers_of_one_message_have_different_owners : given.a_marten_aggregate_workflow
{
    const string ProjectionFramework = """
        namespace Marten.Events
        {
            public interface IEventStoreOptions { bool EnableSideEffectsOnInlineProjections { get; set; } }
        }
        namespace Marten.Events.Aggregation
        {
            public abstract class SingleStreamProjection<T>;
        }
        namespace Marten.Events.Projections
        {
            public enum ProjectionLifecycle { Inline }
            public class ProjectionOptions { public void Add<T>(T projection, ProjectionLifecycle lifecycle) { } }
        }
        namespace JasperFx.Events
        {
            public interface IEventSlice<T> { void PublishMessage(object message); }
        }
        """;

    const string Application = """
        public sealed record Notify(string Code);
        public sealed record Notification(string Code);
        public static class NotifyHandler
        {
            public static Notification Handle(Notify message) => new(message.Code);
        }

        public sealed record OpenAccount(System.Guid Id);
        public sealed record AccountOpened(System.Guid Id);
        public sealed record Account(System.Guid Id);

        [Wolverine.Marten.AggregateHandler]
        public static class NotifyAccountHandler
        {
            public static AccountOpened Handle(OpenAccount command, Account account, Wolverine.IMessageBus bus)
            {
                bus.PublishAsync(new Notification(command.Id.ToString()));
                return new(command.Id);
            }
        }

        public record Summary(string Id);
        public class SummaryProjection : Marten.Events.Aggregation.SingleStreamProjection<Summary>
        {
            public Summary Apply(AccountOpened opened, Summary current, JasperFx.Events.IEventSlice<Summary> slice)
            {
                slice.PublishMessage(new Notification(opened.Id.ToString()));
                return current with { Id = opened.Id.ToString() };
            }
        }

        public static class ProjectionConfiguration
        {
            public static void Configure(Marten.Events.IEventStoreOptions events, Marten.Events.Projections.ProjectionOptions projections)
            {
                events.EnableSideEffectsOnInlineProjections = true;
                projections.Add(new SummaryProjection(), Marten.Events.Projections.ProjectionLifecycle.Inline);
            }
        }
        """;

    DotNetProjectCompilation _project = null!;
    GenerationReportResult _pair = null!;
    GenerationReportResult _composed = null!;

    void Establish() => _project = AggregateProject(Application, ProjectionFramework);

    void Because()
    {
        var marten = new MartenScreenplayAdapter();
        var wolverine = new WolverineScreenplayAdapter();
        var options = new CritterStackScreenplayOptions { Domain = "FactParity" };
        _pair = new CritterStackScreenplayGenerator([marten, wolverine]).GenerateReport([_project], options);
        _composed = new CritterStackScreenplayGenerator([marten, wolverine, new WolverineMartenScreenplayAdapter()]).GenerateReport([_project], options);
    }

    [Fact] void should_not_refuse_either_report() => _pair.Refusals.Concat(_composed.Refusals).ShouldBeEmpty();
    [Fact] void should_keep_the_existing_marten_admission_outcome() => new[] { _pair, _composed }.Select(result =>
        result.Report!.Adapters.Single(adapter => adapter.Id == "marten").Outcome)
        .ShouldEqual([AdapterRunDisposition.ContributionRejected, AdapterRunDisposition.ContributionRejected]);
    [Fact] void should_keep_distinct_message_declarations_for_the_two_handler_adapters() => _composed.Report!.Facts.Where(fact =>
        fact.Origin == GenerationReportFactOrigin.Direct && fact.Family == "artifactDeclaration" &&
        fact.Subject.EndsWith("/FactParity.Notification", StringComparison.Ordinal))
        .Select(fact => fact.Producer.Adapter!.Id).Order(StringComparer.Ordinal).ShouldEqual(["wolverine", "wolverine-marten"]);
}
