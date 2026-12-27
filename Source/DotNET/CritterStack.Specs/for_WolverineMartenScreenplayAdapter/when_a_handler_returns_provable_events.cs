// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.given;

namespace Cratis.CritterStack.Screenplay.for_WolverineMartenScreenplayAdapter;

public class when_a_handler_returns_provable_events : a_returned_event_collection_application
{
    const string Events = "Wolverine.Marten.Events";
    const string EventsToAppend = "Wolverine.Persistence.EventSourcing.EventsToAppend";
    const string Shipped = "new OrderShipped(command.OrderId)";
    const string Objects = "System.Collections.Generic.IEnumerable<object>";

    const string OutgoingMessages = """
        namespace Wolverine
        {
            public class OutgoingMessages : System.Collections.Generic.List<object>, Wolverine.Configuration.IWolverineReturnType;
        }
        """;

    public static TheoryData<string, string, string[]> Cases => new()
    {
        { Events, "return [new OrderPacked(command.OrderId), new OrderShipped(command.OrderId)];", ["OrderPacked", "OrderShipped"] },
        { Events, "return new() { new OrderShipped(command.OrderId) };", ["OrderShipped"] },
        { EventsToAppend, "return [new OrderShipped(command.OrderId)];", ["OrderShipped"] },
        { "object[]", "return new object[] { new OrderShipped(command.OrderId) };", ["OrderShipped"] },
        { "OrderShipped[]", "return [new(command.OrderId)];", ["OrderShipped"] },
        { "System.Collections.Generic.List<object>", "return [new OrderShipped(command.OrderId)];", ["OrderShipped"] },
        { $"System.Threading.Tasks.Task<{Events}>", $"return System.Threading.Tasks.Task.FromResult<{Events}>([new OrderShipped(command.OrderId)]);", ["OrderShipped"] },
        { Events, $"{Events} events = [new OrderPacked(command.OrderId)]; events += new OrderShipped(command.OrderId); return events;", ["OrderPacked", "OrderShipped"] },
        { EventsToAppend, $"var events = new {EventsToAppend}(); if (order.Id == default) {{ events += new OrderShipped(command.OrderId); }} return events;", ["OrderShipped"] },
        { Events, $"{Events} events = [{Shipped}]; events.Add(new OrderPacked(command.OrderId)); return events;", ["OrderPacked", "OrderShipped"] },
        { EventsToAppend, $"var events = new {EventsToAppend}(); if (order.Id == default) {{ events.Add(new OrderShipped(command.OrderId)); }} return events;", ["OrderShipped"] },
        { "System.Collections.Generic.List<object>", "System.Collections.Generic.List<object> events = []; events.Add(new OrderShipped(command.OrderId)); return events;", ["OrderShipped"] },
        { Events, $"{Events} events = []; events.Add(new OrderPacked(command.OrderId)); events += new OrderShipped(command.OrderId); return events;", ["OrderPacked", "OrderShipped"] },
        { Events, "return order.Id == default ? [new OrderShipped(command.OrderId)] : [];", ["OrderShipped"] },
        {
            $"({Events}, Wolverine.OutgoingMessages)",
            "if (order.Id == default) { return ([], []); } return ([new OrderShipped(command.OrderId)], [new ItemPacked(command.OrderId)]);",
            ["OrderShipped"]
        },
        { $"({Events}, ItemPacked)", "return ([new OrderShipped(command.OrderId)], new(command.OrderId));", ["OrderShipped"] },
        { Events, $"{Events} unused = []; unused += new OrderPacked(command.OrderId); return [new OrderShipped(command.OrderId)];", ["OrderShipped"] }
    };

    [Theory]
    [MemberData(nameof(Cases))]
    void should_emit_the_command_and_every_returned_event(string returns, string body, string[] events)
    {
        var result = AnalyzeIntegration(HandlerWithBody(returns, body), OutgoingMessages);

        result.Commands.ShouldEqual(["ShipOrder"]);
        result.Events.ShouldEqual(events);
        result.Codes.Distinct().ShouldEqual(["WOLVERINE0025"]);
    }

    [Theory]
    [InlineData(Objects, "yield return new OrderShipped(command.OrderId);", new string[0])]
    [InlineData("System.Collections.Generic.IEnumerable<OrderShipped>", "yield return new(command.OrderId);", new string[0])]
    [InlineData(Objects, "if (order.Id == default) { yield return new OrderShipped(command.OrderId); }", new[] { "WOLVERINE0025" })]
    [InlineData(
        "async System.Collections.Generic.IAsyncEnumerable<object>",
        "await System.Threading.Tasks.Task.Yield(); yield return new OrderShipped(command.OrderId);",
        new string[0])]
    void should_emit_yielded_events(string returns, string body, string[] codes)
    {
        var result = AnalyzeIntegration(HandlerWithBody(returns, body));

        result.Commands.ShouldEqual(["ShipOrder"]);
        result.Events.ShouldEqual(["OrderShipped"]);
        result.Codes.ShouldEqual(codes);
    }

    [Fact]
    void should_still_show_a_message_returned_beside_the_collection()
    {
        var result = AnalyzeIntegration(HandlerWithBody($"({Events}, ItemPacked)", "return ([new OrderShipped(command.OrderId)], new(command.OrderId));"));

        result.Cascaded.ShouldEqual(["ItemPacked"]);
    }
}
