// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.given;

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

public class when_an_aggregate_endpoint_streams_its_response : a_returned_event_collection_application
{
    const string Route = """[Wolverine.Http.WolverinePost("/ship")]""";
    const string Parameters = "(ShipOrder command, [Wolverine.Http.Marten.Aggregate] Order order)";
    const string Yielding = "{ await System.Threading.Tasks.Task.Yield(); yield return new OrderShipped(command.OrderId); }";
    const string Stream = "System.Collections.Generic.IAsyncEnumerable<object>";

    static string Declared(string attributes, string returns, string body) => $$"""
        public static class CaseEndpoint
        {
            {{attributes}} {{Route}}
            public static {{returns}} Post{{Parameters}} {{body}}
        }
        """;

    public static TheoryData<string> Bodies =>
    [
        Declared("[Wolverine.Http.StreamResponse]", $"async {Stream}", Yielding),
        Declared("[Wolverine.Http.StreamResponse]", Stream, "=> null!;"),
        Declared("[Wolverine.Http.StreamResponse]", $"System.Threading.Tasks.Task<{Stream}>", "=> null!;"),
        $$"""
            public abstract class StreamingEndpoint
            {
                [Wolverine.Http.StreamResponse]
                public abstract {{Stream}} Post{{Parameters}};
            }
            public sealed class CaseEndpoint : StreamingEndpoint
            {
                {{Route}}
                public override {{Stream}} Post{{Parameters}} => null!;
            }
            """
    ];

    [Theory]
    [MemberData(nameof(Bodies))]
    void should_neither_store_nor_report_the_response_body(string endpoint)
    {
        var result = Analyze(endpoint);

        result.Commands.ShouldEqual(["ShipOrder"]);
        result.Events.ShouldBeEmpty();
        result.Reported("WOLVERINE0013").ShouldEqual(0);
    }

    [Fact]
    void should_cascade_the_values_returned_next_to_the_response_body()
    {
        var result = Analyze(Declared("[Wolverine.Http.StreamResponse]", $"({Stream}, OrderShipped)", "=> (null!, new(command.OrderId));"));

        result.Events.ShouldBeEmpty();
        result.Cascaded.ShouldEqual(["OrderShipped"]);
        result.Reported("WOLVERINE0013").ShouldEqual(0);
    }

    [Theory]
    [InlineData("async ", Yielding, new[] { "OrderShipped" }, 0)]
    [InlineData("", "=> null!;", new string[0], 1)]
    void should_store_the_stream_when_the_endpoint_has_no_response(string modifier, string body, string[] events, int unread)
    {
        var result = Analyze(Declared("[Wolverine.Http.StreamResponse, Wolverine.Http.EmptyResponse]", modifier + Stream, body));

        result.Events.ShouldEqual(events);
        result.Reported("WOLVERINE0013").ShouldEqual(unread);
    }
}
