// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.given;

namespace Cratis.CritterStack.Screenplay.for_WolverineMartenScreenplayAdapter;

public class when_an_endpoint_returns_a_document_operation : a_proved_document_operation
{
    [Theory]
    [MemberData(nameof(EndpointCases))]
    void should_emit_the_endpoint_and_its_document_effect(string name)
    {
        var (members, kind) = EndpointCase(name);
        var project = StreamProject(Endpoints(members));
        CompilationErrors(project).ShouldBeEmpty();

        var result = Analyze(new WolverineMartenScreenplayAdapter(), project);

        Declared(result, ArtifactKind.Command).ShouldEqual(["PlaceOrder"]);
        Declared(result, ArtifactKind.ReadModel).ShouldEqual(["Order"]);
        result.Facts.OfType<EntryPointFact>().Count().ShouldEqual(1);
        Targets(result, kind).ShouldEqual(["Order"]);
        result.Diagnostics.Any(diagnostic => string.Equals(diagnostic.Code, "WOLVERINE0040", StringComparison.Ordinal)).ShouldBeFalse();
    }

    [Theory]
    [MemberData(nameof(EndpointCases))]
    void should_report_the_endpoint_without_emitting_it_in_the_wolverine_adapter(string name)
    {
        var result = Analyze(new WolverineScreenplayAdapter(), StreamProject(Endpoints(EndpointCase(name).Members)));

        result.Facts.ShouldBeEmpty();
        result.Diagnostics.Select(diagnostic => diagnostic.Code).ShouldEqual(["WOLVERINE0033"]);
    }
}
