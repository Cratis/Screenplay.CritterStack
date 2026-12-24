// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity;

public class when_a_wolverine_endpoint_returns_its_response_body : given.a_wolverine_response_body_application
{
    DotNetProjectCompilation _project = null!;
    GeneratedScreenplayDefinition[] _results = null!;

    void Establish() => _project = ResponseBodyProject();

    void Because() => _results =
    [
        new CritterStackScreenplayGenerator().Generate([_project], new CritterStackScreenplayOptions { Domain = "FactParity" }),
        new CritterStackScreenplayGenerator([new WolverineScreenplayAdapter()]).Generate([_project], new() { Domain = "FactParity" })
    ];

    [Fact] void should_compile_the_application() => _project.Compilation.GetDiagnostics(TestContext.Current.CancellationToken)
        .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();

    [Fact] void should_store_only_what_the_combined_adapter_sees_wolverine_append() => Events(_results[0]).ShouldEqual(
        ["HandledDone", "OnBaseClassDone", "OnClassDone", "OnMethodDone", "OnOverriddenDone", "RespondingDone", "SendingDone", "UpdatingDone"]);

    [Fact] void should_store_only_what_the_independent_adapter_sees_wolverine_append() => Events(_results[1]).ShouldEqual(
        ["OnBaseClassDone", "OnClassDone", "OnMethodDone", "OnOverriddenDone", "RespondingDone", "UpdatingDone"]);

    [Fact] void should_report_the_endpoint_the_independent_adapter_leaves_out() => _results[1].Diagnostics.Any(diagnostic =>
        diagnostic.Code == WolverineDiagnosticCodes.NativeEntryPointOmitted && diagnostic.Message.Contains("'PlainEndpoint.Post'", StringComparison.Ordinal)).ShouldBeTrue();

    [Fact] void should_cascade_from_an_endpoint_with_an_empty_response_class() => _results.All(result => result.Graph.Relationships.Any(relationship =>
        relationship.Key.Kind == RelationshipKind.Cascades && relationship.Key.Target.Value.EndsWith(".Notice", StringComparison.Ordinal))).ShouldBeTrue();

    [Fact] void should_not_mention_the_response_body_as_stored() => _results.All(result => !result.Source.Contains("PlainDone") &&
        !result.Diagnostics.Any(diagnostic => diagnostic.Message.Contains("PlainDone", StringComparison.Ordinal))).ShouldBeTrue();

    static IEnumerable<string> Events(GeneratedScreenplayDefinition result) => result.Graph.Artifacts
        .Where(artifact => artifact.Key.Kind == ArtifactKind.Event)
        .Select(artifact => artifact.Variants[0].Definition.Name)
        .Order(StringComparer.Ordinal);
}
