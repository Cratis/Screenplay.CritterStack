// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity;

public class when_marten_aggregate_handlers_run_without_the_integration_adapter : given.a_marten_aggregate_workflow
{
    DotNetProjectCompilation _project = null!;
    GeneratedScreenplayDefinition _result = null!;

    void Establish() => _project = AggregateProject(AggregateHandlers);

    void Because() => _result = new CritterStackScreenplayGenerator([new MartenScreenplayAdapter(), new WolverineScreenplayAdapter()])
        .Generate([_project], new() { Domain = "FactParity" });

    [Fact] void should_not_emit_partial_artifacts() => _result.Graph.Artifacts.ShouldBeEmpty();
    [Fact] void should_not_emit_partial_relationships() => _result.Graph.Relationships.ShouldBeEmpty();
    [Fact] void should_report_one_omission_per_handler() => _result.Diagnostics.Where(diagnostic => diagnostic.Code == "WOLVERINE0033")
        .GroupBy(diagnostic => diagnostic.Subject).Select(group => group.Count()).ShouldEqual([1, 1, 1]);
}
