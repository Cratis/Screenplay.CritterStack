// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.given;

namespace Cratis.CritterStack.Screenplay.for_WolverineMartenScreenplayAdapter;

public class when_an_endpoint_returns_an_event_collection : a_returned_event_collection_application
{
    const string Events = "Wolverine.Marten.Events";
    const string EventsToAppend = "Wolverine.Persistence.EventSourcing.EventsToAppend";
    const string Objects = "System.Collections.Generic.IEnumerable<object>";
    const string AsyncObjects = "System.Collections.Generic.IAsyncEnumerable<object>";
    const string ObjectList = "System.Collections.Generic.List<object>";
    const string EmptyResponse = "[Wolverine.Http.EmptyResponse]";
    const string StreamResponse = "[Wolverine.Http.StreamResponse]";
    const string Shipped = "new OrderShipped(order.Id)";
    const string YieldShipped = $"yield return {Shipped};";
    const string AsyncYieldShipped = $"await System.Threading.Tasks.Task.Yield(); {YieldShipped}";

    const string OutgoingMessages = """
        namespace Wolverine
        {
            public sealed record DeliveryMessage<T>(T Message);
            public class OutgoingMessages : System.Collections.Generic.List<object>, Wolverine.Configuration.IWolverineReturnType;
            public static class DeliveryExtensions
            {
                public static DeliveryMessage<T> DelayedFor<T>(this T message, System.TimeSpan delay) => new(message);
            }
        }
        """;

    static string EndpointWithBody(string attributes, string returns, string body) => $$"""
        public sealed record Receipt(System.Guid Id);
        public sealed class ShipmentEvents : Wolverine.Marten.Events;
        public static class CaseEndpoint
        {
            {{attributes}} [Wolverine.Http.WolverinePost("/ship")]
            public static {{returns}} Post(ShipOrder command, [Wolverine.Http.Marten.Aggregate] Order order) { {{body}} }
            static {{Events}} Pack() => [];
        }
        """;

    public static TheoryData<string, string, string, string[]> Stored => new()
    {
        { "", Events, $"return [new OrderPacked(order.Id), {Shipped}];", ["OrderPacked", "OrderShipped"] },
        { "", EventsToAppend, $"return [{Shipped}];", ["OrderShipped"] },
        { "", Objects, $"return new object[] {{ {Shipped} }};", ["OrderShipped"] },
        { "", "object[]", $"return [{Shipped}];", ["OrderShipped"] },
        { "", $"(Receipt, {Events})", $"return (new(order.Id), [{Shipped}]);", ["OrderShipped"] },
        { "", $"({Events}, ItemPacked)", $"return ([{Shipped}], new(order.Id));", ["OrderShipped"] },
        { EmptyResponse, ObjectList, $"return [{Shipped}];", ["OrderShipped"] },
        { EmptyResponse, ObjectList, $"{ObjectList} events = []; events.Add({Shipped}); return events;", ["OrderShipped"] },
        { EmptyResponse, "OrderShipped[]", $"return [{Shipped}];", ["OrderShipped"] }
    };

    public static TheoryData<string, string, string> NotProved => new()
    {
        { "", Events, "return Pack();" },
        { "", Events, "return [];" },
        { "", $"(Receipt, {Events})", "return (new(order.Id), Pack());" },
        { "", "ShipmentEvents", $"return [{Shipped}];" },
        { "", ObjectList, $"return [{Shipped}];" },
        { "", "OrderShipped[]", $"return [{Shipped}];" },
        { "", "System.Collections.Generic.IEnumerable<OrderShipped>", YieldShipped },
        { StreamResponse, $"async {AsyncObjects}", AsyncYieldShipped }
    };

    [Theory]
    [MemberData(nameof(Stored))]
    void should_emit_the_command_and_every_stored_event(string attributes, string returns, string body, string[] events)
    {
        var result = AnalyzeIntegration(EndpointWithBody(attributes, returns, body));

        result.Commands.ShouldEqual(["ShipOrder"]);
        result.Events.ShouldEqual(events);
        result.Codes.Distinct().ShouldEqual(["WOLVERINE0002", "WOLVERINE0025"]);
    }

    [Theory]
    [InlineData("", Objects, YieldShipped)]
    [InlineData("", $"async {AsyncObjects}", AsyncYieldShipped)]
    [InlineData(EmptyResponse, "System.Collections.Generic.IEnumerable<OrderShipped>", YieldShipped)]
    [InlineData($"{StreamResponse} {EmptyResponse}", $"async {AsyncObjects}", AsyncYieldShipped)]
    void should_emit_yielded_events_that_are_not_the_response(string attributes, string returns, string body)
    {
        var result = AnalyzeIntegration(EndpointWithBody(attributes, returns, body));

        result.Commands.ShouldEqual(["ShipOrder"]);
        result.Events.ShouldEqual(["OrderShipped"]);
        result.Codes.ShouldNotContain("WOLVERINE0040");
    }

    [Fact]
    void should_emit_an_updated_aggregate_endpoint_with_an_early_empty_return_and_a_delayed_message()
    {
        var result = AnalyzeIntegration(
            EndpointWithBody(
                "",
                $"(Wolverine.Marten.UpdatedAggregate, {Events}, Wolverine.OutgoingMessages)",
                $"if (order.Id == default) {{ return (new(), [], []); }} return (new(), [{Shipped}], [Wolverine.DeliveryExtensions.DelayedFor(new ItemPacked(order.Id), System.TimeSpan.FromDays(3))]);"),
            OutgoingMessages);

        result.Commands.ShouldEqual(["ShipOrder"]);
        result.Events.ShouldEqual(["OrderShipped"]);
        result.Codes.ShouldEqual(["WOLVERINE0001", "WOLVERINE0002", "WOLVERINE0025"]);
    }

    [Theory]
    [MemberData(nameof(NotProved))]
    void should_report_the_endpoint_once_and_emit_nothing_for_it(string attributes, string returns, string body)
    {
        var result = AnalyzeIntegration(EndpointWithBody(attributes, returns, body));

        result.Codes.ShouldEqual(["WOLVERINE0040"]);
        result.Events.ShouldBeEmpty();
        result.Commands.ShouldBeEmpty();
    }
}
