// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayGenerator.when_generating_a_report;

public class with_the_default_roster : given.a_composed_vogen_critter_stack_application
{
    readonly CritterStackScreenplayGenerator _generator = new();
    readonly CritterStackScreenplayOptions _options = new() { Domain = "Ordering" };
    GenerationReportResult _result = null!;

    void Because() => _result = _generator.GenerateReport([Project], _options);

    [Fact] void should_emit_the_report() => _result.Report.ShouldNotBeNull();
    [Fact] void should_not_refuse_the_report() => _result.Refusals.ShouldBeEmpty();
    [Fact] void should_preserve_the_generated_source() => _result.Definition.Source.ShouldEqual(_generator.Generate([Project], _options).Source);

    [Fact]
    void should_preserve_generation_diagnostics() =>
        JsonSerializer.Serialize(_result.Definition.Diagnostics).ShouldEqual(JsonSerializer.Serialize(_generator.Generate([Project], _options).Diagnostics));

    [Fact]
    void should_repeat_the_canonical_report_bytes()
    {
        _result.CanonicalBytes.ShouldNotBeEmpty();
        _result.CanonicalBytes.SequenceEqual(_generator.GenerateReport([Project], _options).CanonicalBytes).ShouldBeTrue();
    }
}
