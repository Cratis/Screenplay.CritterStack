// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity;

public class when_marten_aggregate_handlers_run_with_the_integration_adapter : given.a_marten_aggregate_workflow
{
    const string CollectionFramework = """
        namespace Wolverine.Marten
        {
            public class Events : System.Collections.Generic.List<object>;
        }
        """;

    const string ReturnedCollection = """
        public sealed record CloseAccount(System.Guid Id);
        public sealed record AccountClosed(System.Guid Id);

        [Wolverine.Marten.AggregateHandler]
        public static class CloseAccountHandler
        {
            public static Wolverine.Marten.Events Handle(CloseAccount command, Account account) => [new AccountClosed(command.Id)];
        }
        """;

    readonly CritterStackScreenplayOptions _options = new() { Domain = "FactParity" };
    DotNetProjectCompilation _project = null!;
    GeneratedScreenplayDefinition _combined = null!;
    GeneratedScreenplayDefinition[] _composed = null!;

    void Establish()
    {
        _project = AggregateProject(AggregateHandlers + ReturnedCollection, CollectionFramework);
        _combined = new CritterStackScreenplayGenerator().Generate([_project], _options);
    }

    void Because()
    {
        var marten = new MartenScreenplayAdapter();
        var wolverine = new WolverineScreenplayAdapter();
        var integration = new WolverineMartenScreenplayAdapter();
        _composed =
        [
            Generate(marten, wolverine, integration), Generate(marten, integration, wolverine),
            Generate(wolverine, marten, integration), Generate(wolverine, integration, marten),
            Generate(integration, marten, wolverine), Generate(integration, wolverine, marten)
        ];
    }

    [Fact] void should_match_the_combined_artifacts() => ArtifactsMatchWithOnlyTheDocumentedDelta(_composed[0], _combined).ShouldBeTrue();
    [Fact] void should_match_the_combined_relationships() => Relationships(_composed[0]).ShouldEqual(Relationships(_combined));
    [Fact] void should_emit_each_command_once() => Commands(_composed[0]).Select(command => command.Name).Order().ShouldEqual(["CloseAccount", "OpenAccount", "UpdateAccount"]);
    [Fact] void should_generate_the_same_source_in_every_order() => _composed.Select(result => result.Source).Distinct().Count().ShouldEqual(1);
    [Fact] void should_generate_the_same_diagnostics_in_every_order() => _composed.All(result => result.Diagnostics.SequenceEqual(_composed[0].Diagnostics)).ShouldBeTrue();
    [Fact] void should_keep_the_wolverine_ownership_warnings() => _composed[0].Diagnostics.Count(diagnostic => diagnostic.Code == "WOLVERINE0033").ShouldEqual(4);

    [Fact] void should_not_report_an_unproved_integration_entry_point() => _composed[0].Diagnostics
        .Any(diagnostic => diagnostic.Code == "WOLVERINE0040").ShouldBeFalse();

    GeneratedScreenplayDefinition Generate(params IDotNetScreenplayAdapter[] roster) =>
        new CritterStackScreenplayGenerator(roster).Generate([_project], _options);
}
