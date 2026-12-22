// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayGenerator.when_generating_a_report;

public class with_the_default_roster : given.a_composed_vogen_critter_stack_application
{
    readonly CritterStackScreenplayGenerator _generator = new();
    readonly CritterStackScreenplayOptions _options = new() { Domain = "Ordering" };
    GeneratedScreenplayDefinition _plain = null!;
    GenerationReportResult _result = null!;
    GenerationReportResult _repeated = null!;

    void Establish() => _plain = _generator.Generate([Project], _options);

    void Because()
    {
        _result = _generator.GenerateReport([Project], _options);
        _repeated = _generator.GenerateReport([Project], _options);
    }

    [Fact] void should_emit_the_report() => _result.Report.ShouldNotBeNull();
    [Fact] void should_not_refuse_the_report() => _result.Refusals.ShouldBeEmpty();
    [Fact] void should_preserve_the_generated_source() => _result.Definition.Source.ShouldEqual(_plain.Source);

    [Fact]
    void should_include_every_generation_diagnostic()
    {
        var reported = _result.Definition.Diagnostics.ToLookup(WithoutFactLinks);
        _plain.Diagnostics.CountBy(WithoutFactLinks).Where(entry => reported[entry.Key].Count() < entry.Value).ShouldBeEmpty();
    }

    [Fact]
    void should_only_add_non_error_diagnostics_for_omitted_artifacts_and_relationships()
    {
        var plain = _plain.Diagnostics.ToLookup(WithoutFactLinks);
        _result.Definition.Diagnostics.CountBy(WithoutFactLinks)
            .Where(entry => entry.Value > plain[entry.Key].Count())
            .Select(entry => entry.Key)
            .Where(diagnostic => diagnostic.Severity == GenerationDiagnosticSeverity.Error ||
                (diagnostic.Code is not (GenerationDiagnosticCodes.UnsupportedArtifact or GenerationDiagnosticCodes.UnsupportedRelationship)))
            .ShouldBeEmpty();
    }

    [Fact] void should_repeat_the_canonical_report_bytes() => _result.CanonicalBytes.SequenceEqual(_repeated.CanonicalBytes).ShouldBeTrue();

    static GenerationDiagnostic WithoutFactLinks(GenerationDiagnostic diagnostic) => diagnostic with { Facts = [], Lineage = null };
}
