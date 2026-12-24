// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.for_FactParity.given;

namespace Cratis.CritterStack.Screenplay.for_WolverineMartenScreenplayAdapter;

public class when_validation_archives_a_stream : a_marten_aggregate_workflow
{
    const string Application = """
        public sealed record OpenAccount(System.Guid Id);
        public sealed record AccountOpened(System.Guid Id);
        public sealed record Account(System.Guid Id);

        [Wolverine.Marten.AggregateHandler]
        public static class OpenAccountHandler
        {
            public static void Validate(OpenAccount command, Marten.IDocumentSession session) => session.Events.ArchiveStream(command.Id);

            public static AccountOpened Handle(OpenAccount command, Account account) => new(command.Id);
        }
        """;

    DotNetProjectCompilation _project = null!;
    AdapterContribution _result = null!;

    void Establish() => _project = AggregateProject(Application);

    void Because() => _result = new WolverineMartenScreenplayAdapter().Analyze(new([_project]), new());

    [Fact] void should_not_emit_partial_facts() => _result.Facts.ShouldBeEmpty();
    [Fact] void should_report_the_unproved_entry_point() => _result.Diagnostics.Select(diagnostic => diagnostic.Code).ShouldEqual(["WOLVERINE0040"]);
}
