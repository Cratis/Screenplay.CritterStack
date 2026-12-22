// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayGenerator.when_generating_a_report;

public class with_a_diagnostic_referencing_a_repeated_fact_id : Specification
{
    readonly CritterStackScreenplayGenerator _generator = new(
        [
            new CritterStackScreenplayAdapter(),
            new MethodFactAdapter("first", ("shared", "App.Method")),
            new MethodFactAdapter("second", ("shared", "App.Method"))
            {
                Diagnostics =
                [
                    new GenerationDiagnostic
                    {
                        Code = "TEST0001",
                        Severity = GenerationDiagnosticSeverity.Warning,
                        Message = "Warning about the second adapter's observation",
                        Facts = [new FactId { Value = "shared" }]
                    }
                ]
            }
        ]);
    GeneratedScreenplayDefinition _plain = null!;
    GenerationReportResult _result = null!;

    void Establish() => _plain = _generator.Generate([], new());

    void Because() => _result = _generator.GenerateReport([], new());

    [Fact] void should_refuse_the_report_for_the_reused_identity() => _result.Refusals.Select(refusal => refusal.Code).ShouldContain(GenerationDiagnosticCodes.DuplicateReportIdentity);
    [Fact] void should_not_emit_a_report() => _result.Report.ShouldBeNull();
    [Fact] void should_preserve_the_generated_source() => _result.Definition.Source.ShouldEqual(_plain.Source);
}
