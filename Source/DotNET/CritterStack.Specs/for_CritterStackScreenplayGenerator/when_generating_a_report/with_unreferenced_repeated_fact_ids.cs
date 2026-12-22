// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayGenerator.when_generating_a_report;

public class with_unreferenced_repeated_fact_ids : Specification
{
    readonly MethodFactAdapter _first = new("first", ("shared", "App.Method"), ("shared:occurrence:2", "App.Method"));
    readonly MethodFactAdapter _second = new("second", ("shared", "App.Method"), ("shared", "App.Method"));
    GenerationReportResult _result = null!;

    void Because() => _result = new CritterStackScreenplayGenerator([new CritterStackScreenplayAdapter(), _first, _second])
        .GenerateReport([], new());

    [Fact] void should_emit_the_report() => _result.Report.ShouldNotBeNull();
    [Fact] void should_analyze_the_counting_adapter_only_once() => _second.AnalyzeCount.ShouldEqual(1);

    [Fact]
    void should_keep_the_first_id_and_skip_existing_ids_when_suffixing_later_occurrences() =>
        _result.Report!.Facts.Where(fact => fact.Origin == GenerationReportFactOrigin.Direct)
            .Select(fact => (fact.Id, Producer: fact.Producer.Adapter!.Id))
            .OrderBy(fact => fact.Id, StringComparer.Ordinal)
            .ShouldEqual([("shared", "first"), ("shared:occurrence:2", "first"), ("shared:occurrence:3", "second"), ("shared:occurrence:4", "second")]);
}
