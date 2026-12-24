// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.for_FactParity.given;

namespace Cratis.CritterStack.Screenplay.for_WolverineMartenScreenplayAdapter;

public class when_analyzing_an_unproved_entry_point : a_marten_aggregate_workflow
{
    const string Application = """
        public sealed record OpenAccount(System.Guid Id);

        [Wolverine.Marten.AggregateHandler]
        public static class OpenAccountHandler
        {
            public static void Handle(OpenAccount command) { }
        }
        """;

    DotNetProjectCompilation _project = null!;
    AdapterContribution _result = null!;

    void Establish() => _project = AggregateProject(Application);

    void Because() => _result = new WolverineMartenScreenplayAdapter().Analyze(new([_project]), new());

    [Fact] void should_not_emit_partial_facts() => _result.Facts.ShouldBeEmpty();
    [Fact] void should_report_the_unproved_entry_point() => _result.Diagnostics.Select(diagnostic => diagnostic.Code).ShouldEqual(["WOLVERINE0040"]);
    [Fact] void should_identify_the_entry_point() => _result.Diagnostics.Single().Subject?.Value.ShouldContain("OpenAccountHandler");
    [Fact] void should_locate_the_entry_point() => _result.Diagnostics.Single().Source?.FileIdentity.ShouldNotBeNull();
}
