// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity;

public class when_a_marten_aggregate_handler_has_harmless_validation : given.a_marten_aggregate_workflow
{
    const string Application = """
        public sealed record OpenAccount(System.Guid Id);
        public sealed record AccountOpened(System.Guid Id);
        public sealed record Account(System.Guid Id);

        [Wolverine.Marten.AggregateHandler]
        public static class OpenAccountHandler
        {
            public static void Validate(OpenAccount command) { }

            public static AccountOpened Handle(OpenAccount command, Account account) => new(command.Id);
        }
        """;

    readonly CritterStackScreenplayOptions _options = new() { Domain = "FactParity" };
    DotNetProjectCompilation _project = null!;
    GeneratedScreenplayDefinition _combined = null!;
    GeneratedScreenplayDefinition _composed = null!;

    void Establish()
    {
        _project = AggregateProject(Application);
        _combined = new CritterStackScreenplayGenerator().Generate([_project], _options);
    }

    void Because() => _composed = new CritterStackScreenplayGenerator(
        [new MartenScreenplayAdapter(), new WolverineScreenplayAdapter(), new WolverineMartenScreenplayAdapter()]).Generate([_project], _options);

    [Fact] void should_match_the_combined_artifacts() => ArtifactsMatchWithOnlyTheDocumentedDelta(_composed, _combined).ShouldBeTrue();
    [Fact] void should_match_the_combined_relationships() => Relationships(_composed).ShouldEqual(Relationships(_combined));
    [Fact] void should_not_report_an_unproved_entry_point() => _composed.Diagnostics.Any(diagnostic => diagnostic.Code == "WOLVERINE0040").ShouldBeFalse();
}
