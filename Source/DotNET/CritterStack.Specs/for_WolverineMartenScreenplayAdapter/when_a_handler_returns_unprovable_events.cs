// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.given;

namespace Cratis.CritterStack.Screenplay.for_WolverineMartenScreenplayAdapter;

public class when_a_handler_returns_unprovable_events : a_returned_event_collection_application
{
    const string Events = "Wolverine.Marten.Events";
    const string ImmutableList = "System.Collections.Immutable.ImmutableList<object>";
    const string Objects = "System.Collections.Generic.IEnumerable<object>";
    const string Shipped = "new OrderShipped(command.OrderId)";

    public static TheoryData<string, string, string, string> Cases => new()
    {
        { "helper", Events, "return Pack();", $"static {Events} Pack() => [];" },
        { "element from a helper", Events, $"return [{Shipped}, Pack()];", "static object Pack() => new();" },
        { "variable element", Events, $"object packed = new OrderPacked(command.OrderId); return [{Shipped}, packed];", string.Empty },
        { "spread", Events, $"object[] packed = [new OrderPacked(command.OrderId)]; return [{Shipped}, .. packed];", string.Empty },
        { "copy constructor", Events, "return new(new object[] { new OrderPacked(command.OrderId) });", string.Empty },
        { "copied and initialized", Events, $"return new(Packed) {{ {Shipped} }};", "static readonly object[] Packed = [];" },
        { "sequence query", Objects, $"return System.Linq.Enumerable.Select(new[] {{ 1, 2 }}, _ => (object){Shipped});", string.Empty },
        { "field", Events, "return Packed;", $"static readonly {Events} Packed = [new OrderPacked(System.Guid.Empty)];" },
        { "switch expression", Events, $"return order.Id == default ? [] : command.OrderId switch {{ _ => [{Shipped}] }};", string.Empty },
        { "discarded immutable Add", ImmutableList, $"{ImmutableList} events = [{Shipped}]; events.Add(new OrderPacked(command.OrderId)); return events;", string.Empty },
        { "Add of a variable", Events, $"{Events} events = [{Shipped}]; var packed = new OrderPacked(command.OrderId); events.Add(packed); return events;", string.Empty },
        { "Add of a helper result", Events, $"{Events} events = [{Shipped}]; events.Add(Pack()); return events;", "static object Pack() => new();" },
        { "Add through an alias", Events, $"{Events} events = [{Shipped}]; var alias = events; alias.Add(new OrderPacked(command.OrderId)); return events;", string.Empty },
        { "AddRange", Events, $"{Events} events = [{Shipped}]; events.AddRange(order.Id == default ? [] : [events]); return events;", string.Empty },
        { "reassigned local", Events, $"{Events} events = [{Shipped}]; events = []; return events;", string.Empty },
        { "aliased local", Events, $"{Events} events = [{Shipped}]; var alias = events; alias += new OrderPacked(command.OrderId); return events;", string.Empty },
        { "argument", Events, $"{Events} events = [{Shipped}]; Pack(events); return events;", $"static void Pack({Events} events) {{ }}" },
        { "lambda capture", Events, $"{Events} events = [{Shipped}]; System.Action pack = () => events += new OrderPacked(command.OrderId); pack(); return events;", string.Empty },
        { "unproved local value", Events, $"{Events} events = [{Shipped}]; events += Pack(); return events;", "static object Pack() => new();" },
        { "one unproved return", Events, $"if (order.Id == default) {{ return Pack(); }} return [{Shipped}];", $"static {Events} Pack() => [];" },
        { "always empty", Events, "return order.Id == default ? new() : [];", string.Empty },
        { "own collection type", "PackedItems", $"return [{Shipped}];", string.Empty },
        { "store collection subclass", "ShipmentEvents", $"return [{Shipped}];", string.Empty },
        { "subclass beside a collection", $"({Events}, ShipmentEvents)", $"return ([{Shipped}], []);", string.Empty },
        { "two collections", $"({Events}, System.Collections.Generic.List<object>)", $"return ([{Shipped}], [new OrderPacked(command.OrderId)]);", string.Empty },
        { "event wrapper", Events, "return [new Envelope(command.OrderId)];", string.Empty },
        { "unproved yield", Objects, $"yield return {Shipped}; yield return Pack();", "static object Pack() => new();" },
        { "yielded sequence", Objects, $"yield return new object[] {{ {Shipped} }};", string.Empty },
        { "struct event", Events, "return [new OrderWeighed(command.OrderId)];", string.Empty },
        {
            "stage collection",
            "OrderPacked",
            "return new(command.OrderId);",
            $"public static {Events} Load(ShipOrder command) => [{Shipped}];"
        },
        {
            "session append beside the collection",
            Events,
            $"session.Events.Append(command.OrderId, new OrderPacked(command.OrderId)); return [{Shipped}];",
            "static readonly Marten.IDocumentSession session = null!;"
        }
    };

    [Theory]
    [MemberData(nameof(Cases))]
    void should_report_the_handler_once_and_emit_nothing_for_it(string _, string returns, string body, string members)
    {
        const string types = """
            public sealed class ShipmentEvents : Wolverine.Marten.Events;
            public record struct OrderWeighed(System.Guid Id);
            public sealed record Envelope(System.Guid Id) : JasperFx.Events.IEvent<object>;
            """;

        var result = AnalyzeIntegration(types + HandlerWithBody(returns, body, members));

        result.Codes.ShouldEqual(["WOLVERINE0040"]);
        result.Events.ShouldBeEmpty();
        result.Commands.ShouldBeEmpty();
    }
}
