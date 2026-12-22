// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayGenerator.when_generating_a_report;

public class with_independent_adapters : given.a_generator_roster
{
    readonly CountingAdapter _adapter = new("counting");
    GenerationReportResult _result = null!;

    void Because() => _result = new CritterStackScreenplayGenerator([new MartenScreenplayAdapter(), new WolverineScreenplayAdapter(), _adapter])
        .GenerateReport([], new() { Domain = "Ordering" });

    [Fact] void should_emit_the_report() => _result.Report.ShouldNotBeNull();
    [Fact] void should_list_each_adapter() => _result.Report!.Adapters.Select(adapter => adapter.Id).ShouldEqual(["counting", "marten", "wolverine"]);
    [Fact] void should_analyze_the_applicable_adapter_once() => _adapter.AnalyzeCount.ShouldEqual(1);
}
