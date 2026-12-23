// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.for_FactParity.given;

namespace Cratis.CritterStack.Screenplay.for_WolverineMartenScreenplayAdapter;

public class when_a_stage_takes_another_handlers_message : a_marten_aggregate_workflow
{
    const string Application = """
        public sealed record OpenAccount(System.Guid Id);
        public sealed record UpdateAccount(System.Guid Id);
        public sealed record AccountOpened(System.Guid Id);
        public sealed record AccountUpdated(System.Guid Id);
        public sealed record Account(System.Guid Id);

        [Wolverine.Marten.AggregateHandler]
        public static class AccountHandler
        {
            public static void Validate(UpdateAccount command) { }
            public static AccountOpened Handle(OpenAccount command, Account account) => new(command.Id);
            public static AccountUpdated Handle(UpdateAccount command, Account account) => new(command.Id);
        }
        """;

    DotNetProjectCompilation _project = null!;
    AdapterContribution _result = null!;

    void Establish() => _project = AggregateProject(Application);

    void Because() => _result = new WolverineMartenScreenplayAdapter().Analyze(new([_project]), new());

    [Fact] void should_report_only_the_unproved_open_handler() => _result.Diagnostics.Select(diagnostic =>
        (diagnostic.Code, IsOpenHandler: diagnostic.Subject?.Value.Contains("OpenAccount", StringComparison.Ordinal) == true))
        .ShouldEqual([("WOLVERINE0040", true)]);

    [Fact] void should_emit_only_the_update_command() => _result.Facts.OfType<ArtifactDeclarationFact>()
        .Where(fact => fact.Definition.Artifact.Kind == ArtifactKind.Command).Select(fact => fact.Definition.Name).ShouldEqual(["UpdateAccount"]);
}
