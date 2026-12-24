// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity;

public class when_a_wolverine_endpoint_yields_its_response_body : given.a_wolverine_response_body_application
{
    DotNetProjectCompilation _project = null!;
    GeneratedScreenplayDefinition _combined = null!;
    GeneratedScreenplayDefinition _independent = null!;

    void Establish() => _project = ResponseSequenceProject();

    void Because()
    {
        _combined = new CritterStackScreenplayGenerator().Generate([_project], new CritterStackScreenplayOptions { Domain = "FactParity" });
        _independent = new CritterStackScreenplayGenerator([new WolverineScreenplayAdapter()]).Generate([_project], new() { Domain = "FactParity" });
    }

    [Fact] void should_compile_the_application() => _project.Compilation.GetDiagnostics(TestContext.Current.CancellationToken)
        .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();

    [Fact] void should_store_only_what_the_combined_adapter_sees_wolverine_append() => Events(_combined).ShouldEqual(
        ["AppendingDone", "CollectedDone", "FlowingDone", "QueuedDone", "SilencedDone", "TypedDone"]);

    [Fact] void should_not_store_any_response_body_with_the_independent_adapter() => Events(_independent).Intersect(
        ["ListingDone", "StreamingDone", "ValuedDone", "ReturnedDone"]).ShouldBeEmpty();

    [Theory]
    [InlineData("ListingEndpoint")]
    [InlineData("StreamingEndpoint")]
    [InlineData("ValuedEndpoint")]
    [InlineData("ReturnedEndpoint")]
    void should_still_report_the_endpoint_the_independent_adapter_leaves_out(string endpoint) => Omitted(endpoint).ShouldBeTrue();

    [Fact] void should_not_treat_first_events_as_the_response_body() => Omitted("CollectedEndpoint").ShouldBeTrue();

    [Theory]
    [InlineData("Listing")]
    [InlineData("Streaming")]
    [InlineData("Valued")]
    [InlineData("Returned")]
    void should_still_report_the_command_with_the_combined_adapter(string command) => _combined.Graph.Artifacts.Any(artifact =>
        artifact.Key.Kind == ArtifactKind.Command && artifact.Variants[0].Definition.Name == command).ShouldBeTrue();

    bool Omitted(string endpoint) => _independent.Diagnostics.Any(diagnostic =>
        diagnostic.Code == WolverineDiagnosticCodes.NativeEntryPointOmitted && diagnostic.Message.Contains($"'{endpoint}.Post'", StringComparison.Ordinal));

    static IEnumerable<string> Events(GeneratedScreenplayDefinition result) => result.Graph.Artifacts
        .Where(artifact => artifact.Key.Kind == ArtifactKind.Event)
        .Select(artifact => artifact.Variants[0].Definition.Name)
        .Order(StringComparer.Ordinal);
}
