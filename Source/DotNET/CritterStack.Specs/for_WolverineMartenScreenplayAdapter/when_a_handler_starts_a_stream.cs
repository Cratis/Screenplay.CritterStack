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

    [Fact]
    void should_leave_an_endpoint_that_starts_a_stream_to_a_later_change()
    {
        const string endpoint = """
            public static class PlaceOrderEndpoint
            {
                [Wolverine.Http.WolverinePost("/orders")]
                public static (Wolverine.Http.CreationResponse, IStartStream) Post(PlaceOrder command) =>
                    (new("/orders"), MartenOps.StartStream<Order>(command.Id, new OrderPlaced(command.Id)));
            }
            """;
        var project = StreamProject(endpoint);
        CompilationErrors(project).ShouldBeEmpty();

        var result = Analyze(new WolverineMartenScreenplayAdapter(), project);

        Declared(result, ArtifactKind.Command).ShouldBeEmpty();
        Targets(result, RelationshipKind.StartsStream).ShouldBeEmpty();
    }
}
