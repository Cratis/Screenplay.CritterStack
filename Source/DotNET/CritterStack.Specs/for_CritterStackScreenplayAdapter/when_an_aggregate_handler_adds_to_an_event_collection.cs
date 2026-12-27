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
        """;

    static readonly string[] CollectionTypes = [Events, EventsToAppend];

    Dictionary<(string Collection, string Name), scenario> _scenarios = null!;
    Dictionary<(string Collection, string Name), case_result> _results = null!;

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

    static string EndpointWithBody(string returns, string body, string members) => $$"""
        public sealed record Receipt(System.Guid Id);
        public static class CaseEndpoint
        {
            [Wolverine.Http.WolverinePost("/ship")]
            public static {{returns}} Post(ShipOrder command, [Wolverine.Http.Marten.Aggregate] Order order) { {{body}} }
            {{members}}
        }
        """;

    void Establish() => _scenarios = CollectionTypes
        .SelectMany(collection => Scenarios(collection).Select(scenario => (Collection: collection, Scenario: scenario)))
        .ToDictionary(row => (row.Collection, row.Scenario.Name), row => row.Scenario);

    void Because() => _results = _scenarios.ToDictionary(row => row.Key, row => Analyze(row.Value.Source, Framework));

    [Theory]
    [MemberData(nameof(Cases))]
    void should_read_events_and_report_unread_contents_once(string collection, string name)
    {
        var scenario = _scenarios[(collection, name)];
        var result = _results[(collection, name)];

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
