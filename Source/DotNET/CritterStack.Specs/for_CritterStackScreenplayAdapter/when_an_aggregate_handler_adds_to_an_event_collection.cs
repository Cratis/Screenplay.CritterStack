// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.given;

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

public class when_an_aggregate_handler_adds_to_an_event_collection : a_returned_event_collection_application
{
    const string Events = "Wolverine.Marten.Events";
    const string EventsToAppend = "Wolverine.Persistence.EventSourcing.EventsToAppend";
    const string Messages = "Wolverine.OutgoingMessages";
    const string Packed = "new OrderPacked(order.Id)";
    const string Shipped = "new OrderShipped(order.Id)";
    const string Add = $"events.Add({Packed});";
    const string Framework = """
        namespace Wolverine
        {
            public class OutgoingMessages : System.Collections.Generic.List<object>, Wolverine.Configuration.IWolverineReturnType;
        }
        namespace Marten.Events
        {
            public interface IEvent;
            public interface IEvent<T> : IEvent;
        }
        """;

    static readonly string[] CollectionTypes = [Events, EventsToAppend];

    public static TheoryData<string, string> Cases
    {
        get
        {
            var data = new TheoryData<string, string>();
            foreach (var collection in CollectionTypes)
            {
                foreach (var scenario in Scenarios(collection))
                {
                    data.Add(collection, scenario.Name);
                }
            }

            return data;
        }
    }

    static IEnumerable<scenario> Scenarios(string collection)
    {
        var create = $"{collection} events = new();";
        var more = $"static {collection} More() => [new OrderPacked(System.Guid.Empty)];";
        var pack = $"static {collection} Pack() => [new OrderPacked(System.Guid.Empty)];";
        yield return new("Add", HandlerWithBody(collection, $"{create} {Add} return events;"), ["OrderPacked"]);
        yield return new("Add in a condition", HandlerWithBody(collection, $"{create} if (order.Id == default) {{ {Add} }} return events;"), ["OrderPacked"]);
        yield return new("Add and +=", HandlerWithBody(collection, $"{create} {Add} events += {Shipped}; return events;"), ["OrderPacked", "OrderShipped"]);
        yield return new("Add of an event variable", HandlerWithBody(collection, $"{create} var packed = {Packed}; events.Add(packed); return events;"), ["OrderPacked"]);
        yield return new("AddRange", HandlerWithBody(collection, $"{collection} events = [{Shipped}]; events.AddRange(More()); return events;", more), ["OrderShipped"], 1);
        yield return new("spread", HandlerWithBody(collection, $"return [{Shipped}, .. More()];", more), ["OrderShipped"], 1);
        yield return new("helper", HandlerWithBody(collection, "return Pack();", pack), [], 1);
        yield return new("unknown element", HandlerWithBody(collection, $"{create} events.Add(Pack()); return events;", "static object Pack() => new();"), [], 1);
        yield return new("passed to a method", HandlerWithBody(collection, $"{create} Fill(events); return events;", $"static void Fill({collection} events) {{ }}"), [], 1);
        yield return new("two unread returns", HandlerWithBody(collection, "if (order.Id == default) { return Pack(); } return Pack();", pack), [], 1);
        yield return new("empty expression", Handler(collection, "[]"), []);
        yield return new("empty creation", Handler(collection, "new()"), []);
        yield return new("conditional empty", Handler(collection, "order.Id == default ? [] : new()"), []);
        yield return new("outgoing expression", $"{HandlerWithBody($"({collection}, {Messages})", $"{create} {Add} {Messages} messages = [new NotifyCustomer(order.Id)]; return (events, messages);")} public sealed record NotifyCustomer(System.Guid Id);", ["OrderPacked"], Cascaded: ["NotifyCustomer"]);
        yield return new("imperative outgoing", $"{HandlerWithBody($"({collection}, {Messages})", $"{create} {Add} {Messages} messages = []; messages.Add(new NotifyCustomer(order.Id)); return (events, messages);")} public sealed record NotifyCustomer(System.Guid Id);", ["OrderPacked"], UnreadOutgoing: 1);
        foreach (var scenario in CollectionUses(collection))
        {
            yield return scenario;
        }

        foreach (var scenario in UnreadPayloads(collection))
        {
            yield return scenario;
        }

        yield return new("partial Add", PartialHandler(collection, $"{create} {Add} return events;"), ["OrderPacked"]);
        yield return new("partial helper", PartialHandler(collection, "return Pack();", pack), [], 1);
        var noWorkflow = $$"""
            public static class CaseHandler
            {
                public static {{collection}} Handle(ShipOrder command) => Pack();
                {{pack}}
            }
            """;
        yield return new("no aggregate workflow", noWorkflow, [], HasCommand: false);
        yield return new("endpoint Add", EndpointWithBody(collection, $"{create} {Add} return events;", pack), ["OrderPacked"]);
        yield return new("endpoint helper", EndpointWithBody(collection, "return Pack();", pack), [], 1);
        yield return new("endpoint Add beside a response", EndpointWithBody($"(Receipt, {collection})", $"{create} {Add} return (new(order.Id), events);", pack), ["OrderPacked"]);
        yield return new("endpoint helper beside a response", EndpointWithBody($"(Receipt, {collection})", "return (new(order.Id), Pack());", pack), [], 1);
    }

    static IEnumerable<scenario> CollectionUses(string collection)
    {
        var create = $"{collection} events = [{Packed}];";
        foreach (var (name, use) in new (string Name, string Use)[]
        {
            ("Count property", "_ = events.Count;"),
            ("LINQ Any", "_ = System.Linq.Enumerable.Any(events);"),
            ("LINQ Count", "_ = System.Linq.Enumerable.Count(events, item => item is OrderPacked);"),
            ("Contains", $"_ = events.Contains({Packed});"),
            ("FindIndex", "_ = events.FindIndex(item => item is OrderPacked);"),
            ("foreach", "foreach (var item in events) { _ = item; }"),
            ("indexer read", "var first = events[0];"),
            ("property pattern", "_ = events is { Count: 0 };"),
        })
        {
            yield return new(name, HandlerWithBody(collection, $"{create} {use} return events;"), ["OrderPacked"]);
        }

        foreach (var (name, use) in new (string Name, string Use)[]
        {
            ("Remove", $"events.Remove({Packed});"),
            ("RemoveAll", "events.RemoveAll(item => item is OrderPacked);"),
            ("RemoveAt", "events.RemoveAt(0);"),
            ("Clear", "events.Clear();"),
            ("Insert", $"events.Insert(0, {Shipped});"),
            ("indexer write", $"events[0] = {Shipped};"),
            ("reassigned local", "events = [];"),
            ("aliased local", "var alias = events;"),
            ("Add in lambda", $"System.Action ship = () => events.Add({Shipped}); ship();"),
            ("pattern alias", "if (events is { } alias) { alias.Clear(); }"),
            ("Aggregate seed", $"System.Linq.Enumerable.Aggregate(new[] {{ 1 }}, events, (all, _) => {{ all.Add({Shipped}); return all; }});"),
            ("Repeat element", "System.Linq.Enumerable.First(System.Linq.Enumerable.Repeat(events, 1)).Clear();"),
            ("indexer deconstruction", $"(events[0], var count) = ({Shipped}, 1);"),
        })
        {
            yield return new(name, HandlerWithBody(collection, $"{create} {use} return events;"), ["OrderPacked"], 1);
        }

        yield return new("null-forgiving return", HandlerWithBody(collection, $"{create} return events!;"), ["OrderPacked"]);
        yield return new("null-forgiving tuple slot", HandlerWithBody($"({collection}, {Messages})", $"{create} return (events!, []);"), ["OrderPacked"]);
        yield return new("object initializer", Handler(collection, $"new() {{ {Packed} }}"), [], 1);
    }

    static IEnumerable<scenario> UnreadPayloads(string collection)
    {
        const string types = "public interface IOrderEvent; public abstract record OrderEvent; public sealed record Envelope : Marten.Events.IEvent<OrderPacked>;";
        foreach (var (type, name) in new (string Type, string Name)[]
        {
            ("IOrderEvent", "IOrderEvent"),
            ("OrderEvent", "OrderEvent"),
            ("Marten.Events.IEvent", "IEvent"),
            ("Marten.Events.IEvent<OrderPacked>", "IEvent<T>"),
            ("Envelope", "Envelope"),
        })
        {
            var decide = $"static {type} Decide(Order order) => throw new System.NotSupportedException();";
            yield return new($"Add {name}", types + HandlerWithBody(collection, $"{collection} events = []; events.Add(Decide(order)); return events;", decide), [], 1);
        }

        const string decideAbstract = "static OrderEvent Decide(Order order) => throw new System.NotSupportedException();";
        yield return new("+= abstract type", types + HandlerWithBody(collection, $"{collection} events = []; events += Decide(order); return events;", decideAbstract), ["OrderEvent"], 1);
        yield return new("collection expression with abstract type", types + HandlerWithBody(collection, "return [Decide(order)];", decideAbstract), ["OrderEvent"], 1);
    }

    static string PartialHandler(string collection, string body, string members = "") => $$"""
        [Wolverine.Marten.AggregateHandler]
        public static partial class CaseHandler
        {
            public static partial {{collection}} Handle(ShipOrder command, Order order);
        }

        public static partial class CaseHandler
        {
            public static partial {{collection}} Handle(ShipOrder command, Order order) { {{body}} }
            {{members}}
        }
        """;

    static string EndpointWithBody(string returns, string body, string members) => $$"""
        public sealed record Receipt(System.Guid Id);
        public static class CaseEndpoint
        {
            [Wolverine.Http.WolverinePost("/ship")]
            public static {{returns}} Post(ShipOrder command, [Wolverine.Http.Marten.Aggregate] Order order) { {{body}} }
            {{members}}
        }
        """;

    [Theory]
    [MemberData(nameof(Cases))]
    void should_read_events_and_report_unread_contents_once(string collection, string name)
    {
        var scenario = Scenarios(collection).Single(scenario => scenario.Name == name);
        var result = Analyze(scenario.Source, Framework);

        result.Commands.ShouldEqual(scenario.HasCommand ? ["ShipOrder"] : []);
        result.Events.ShouldEqual(scenario.Events);
        result.Reported("WOLVERINE0013").ShouldEqual(scenario.Unread);
        result.Cascaded.ShouldEqual(scenario.Cascaded ?? []);
        result.Reported("WOLVERINE0036").ShouldEqual(scenario.UnreadOutgoing);
    }

    sealed record scenario(
        string Name,
        string Source,
        string[] Events,
        int Unread = 0,
        string[]? Cascaded = null,
        int UnreadOutgoing = 0,
        bool HasCommand = true);
}
