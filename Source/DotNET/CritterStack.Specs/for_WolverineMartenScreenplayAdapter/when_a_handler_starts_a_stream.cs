// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.given;

namespace Cratis.CritterStack.Screenplay.for_WolverineMartenScreenplayAdapter;

public class when_a_handler_starts_a_stream : a_proved_stream_start
{
    [Theory]
    [MemberData(nameof(Cases))]
    void should_emit_the_command_its_events_and_the_started_stream(string name)
    {
        var (members, events, cascaded) = Case(name);
        var project = StreamProject(Handlers(members));
        CompilationErrors(project).ShouldBeEmpty();

        var result = Analyze(new WolverineMartenScreenplayAdapter(), project);

        result.Diagnostics.Any(diagnostic => diagnostic.Code == "WOLVERINE0040").ShouldBeFalse();
        Declared(result, ArtifactKind.Command).ShouldEqual(["PlaceOrder"]);
        Declared(result, ArtifactKind.Event).ShouldEqual(events);
        Declared(result, ArtifactKind.Aggregate).ShouldEqual(["Order"]);
        Targets(result, RelationshipKind.StartsStream).ShouldEqual(["Order"]);
        Targets(result, RelationshipKind.Cascades).ShouldEqual(cascaded);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    void should_be_left_to_the_integration_adapter_by_the_wolverine_adapter(string name)
    {
        var result = Analyze(new WolverineScreenplayAdapter(), StreamProject(Handlers(Case(name).Members)));

        result.Facts.ShouldBeEmpty();
        result.Diagnostics.Select(diagnostic => diagnostic.Code).ShouldEqual(["WOLVERINE0033"]);
    }

    [Theory]
    [MemberData(nameof(EndpointCases))]
    void should_emit_the_endpoint_with_its_request_events_and_started_stream(string name)
    {
        var (members, validation) = EndpointCase(name);
        var project = StreamProject(Endpoints(members));
        CompilationErrors(project).ShouldBeEmpty();

        var result = Analyze(new WolverineMartenScreenplayAdapter(), project);

        Declared(result, ArtifactKind.Command).ShouldEqual(["PlaceOrder"]);
        Declared(result, ArtifactKind.Event).ShouldEqual(["OrderPlaced"]);
        Declared(result, ArtifactKind.Aggregate).ShouldEqual(["Order"]);
        Targets(result, RelationshipKind.StartsStream).ShouldEqual(["Order"]);
        result.Facts.OfType<ArtifactMemberDeclarationFact>()
            .Where(fact => fact.Definition.Member.Artifact.Kind == ArtifactKind.Command)
            .Select(fact => fact.Definition.Member.Name).ShouldEqual(["id"]);
        result.Diagnostics.Any(diagnostic => diagnostic.Code == "WOLVERINE0005").ShouldEqual(validation);
        result.Diagnostics.Any(diagnostic => diagnostic.Code == "WOLVERINE0040").ShouldBeFalse();
    }

    [Theory]
    [MemberData(nameof(EndpointCases))]
    void should_leave_the_endpoint_to_the_integration_adapter(string name)
    {
        var project = StreamProject(Endpoints(EndpointCase(name).Members));
        var result = Analyze(new WolverineScreenplayAdapter(), project);

        result.Facts.ShouldBeEmpty();
        var diagnostic = result.Diagnostics.Single();
        diagnostic.Code.ShouldEqual("WOLVERINE0033");
        diagnostic.Message.ShouldContain(nameof(WolverineMartenScreenplayAdapter));
    }
}
