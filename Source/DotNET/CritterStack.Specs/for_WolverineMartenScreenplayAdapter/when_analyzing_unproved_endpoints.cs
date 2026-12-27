// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.for_FactParity.given;

namespace Cratis.CritterStack.Screenplay.for_WolverineMartenScreenplayAdapter;

public class when_analyzing_unproved_endpoints : a_marten_aggregate_endpoint_workflow
{
    const string Application = """
        public sealed record Order(System.Guid Id);
        public sealed record OrderKey(string Value);
        public sealed class CustomConsistentAggregateAttribute : Wolverine.Marten.ConsistentAggregateAttribute;
        public sealed class CustomConsistentHandlerAttribute : Wolverine.Marten.ConsistentAggregateHandlerAttribute;
        public sealed record Receipt(System.Guid Id);
        public sealed record ShipOrder(System.Guid OrderId);
        public sealed record ConfirmOrder(System.Guid OrderId);
        public sealed record OrderShipped(System.Guid Id);
        public sealed record OrderConfirmed(System.Guid Id);
        public sealed class ShipmentLines : System.Collections.Generic.List<object>;
        public sealed class Shipment : Wolverine.Saga;
        public sealed class Notify : Wolverine.ISideEffect;
        public sealed class Stored : Wolverine.Persistence.IStorageAction<Order>;
        public sealed class StartShipment : Wolverine.Marten.IMartenOp;
        public sealed class CustomAggregateAttribute : Wolverine.Http.Marten.AggregateAttribute;
        public interface IOrderStore : Marten.IDocumentStore;

        public static class ControlEndpoint
        {
            [Wolverine.Http.WolverinePost("/confirm")]
            public static (Receipt, OrderConfirmed) Post(ConfirmOrder command, [Wolverine.Http.Marten.Aggregate] Order order) =>
                (new(order.Id), new(order.Id));
        }
        """;

    const string Aggregate = "[Wolverine.Http.Marten.Aggregate] Order order";
    const string Route = "[Wolverine.Http.WolverinePost(\"/ship\")]";

    static string Endpoint(string members, string attributes = "") => $$"""
        {{attributes}}
        public static partial class CaseEndpoint
        {
            {{members}}
        }
        """;

    static string Post(string returns, string value, string state = Aggregate, string attributes = "") => Endpoint(
        $"[Wolverine.Http.EmptyResponse] {attributes} {Route} public static {returns} Post(ShipOrder command, {state}) => {value};");

    static string Responding(string second, string value) => Endpoint(
        $"{Route} public static (Receipt, {second}, OrderShipped) Post(ShipOrder command, {Aggregate}) => (new(order.Id), {value}, new(order.Id));");

    public static TheoryData<string, string> Cases => new()
    {
        { "only the response body", Endpoint($"{Route} public static OrderShipped Post(ShipOrder command, {Aggregate}) => new(order.Id);") },
        {
            "aggregate handler without a request",
            Endpoint($"[Wolverine.Marten.AggregateHandler, Wolverine.Http.EmptyResponse] {Route} public static OrderShipped Post({Aggregate}) => new(order.Id);")
        },
        { "events collection", Responding("ShipmentLines", "[]") },
        { "events array", Responding("object[]", "[]") },
        { "Wolverine events", Responding("Wolverine.Marten.Events", "new()") },
        { "events to append", Responding("Wolverine.Persistence.EventSourcing.EventsToAppend", "new()") },
        { "events stream", Responding("System.Collections.Generic.IAsyncEnumerable<object>", "null!") },
        {
            "collection response body",
            Endpoint($"{Route} public static (ShipmentLines, OrderShipped) Post(ShipOrder command, {Aggregate}) => ([], new(order.Id));")
        },
        {
            "collection response body of a read",
            Endpoint($"{Route} public static System.Collections.Generic.List<Receipt> Post(ShipOrder command, [Wolverine.Marten.ReadAggregate] Order order) => [];")
        },
        { "Marten operation", Responding("StartShipment", "new()") },
        { "side effect", Responding("Notify", "new()") },
        { "storage action", Responding("Stored", "new()") },
        { "saga", Responding("Shipment", "new()") },
        { "consistent aggregate with no event", Endpoint($"{Route} public static OrderShipped Post(ShipOrder command, [Wolverine.Http.Marten.ConsistentAggregate] Order order) => new(order.Id);") },
        { "consistent Marten aggregate selecting a natural key", Post("OrderShipped", "new(order.Id)", "[Wolverine.Marten.ConsistentAggregate(NaturalKey = typeof(OrderKey))] Order order") },
        { "consistent HTTP aggregate selecting a natural key", Post("OrderShipped", "new(order.Id)", "[Wolverine.Http.Marten.ConsistentAggregate(NaturalKey = typeof(OrderKey))] Order order") },
        { "HTTP aggregate selecting a natural key with explicit consistency", Post("OrderShipped", "new(order.Id)", "[Wolverine.Http.Marten.Aggregate(NaturalKey = typeof(OrderKey), AlwaysEnforceConsistency = true)] Order order") },
        { "custom consistent aggregate", Post("OrderShipped", "new(order.Id)", "[CustomConsistentAggregate] Order order") },
        { "custom consistent handler", Post("OrderShipped", "new(order.Id)", "Order order", "[CustomConsistentHandler]") },
        { "natural key aggregate", Post("OrderShipped", "new(order.Id)", "[Wolverine.Http.Marten.Aggregate<string>] Order order") },
        { "aggregate subclass", Post("OrderShipped", "new(order.Id)", "[CustomAggregate] Order order") },
        {
            "unproved stage",
            Endpoint($"public static void Before(Marten.IDocumentSession session) => session.Events.ArchiveStream(System.Guid.Empty); [Wolverine.Http.EmptyResponse] {Route} public static OrderShipped Post(ShipOrder command, {Aggregate}) => new(order.Id);")
        },
        {
            "partial method",
            Endpoint($"[Wolverine.Http.EmptyResponse] {Route} public static partial OrderShipped Post(ShipOrder command, {Aggregate}); public static partial OrderShipped Post(ShipOrder command, Order order) => new(order.Id);")
        },
        {
            "non-default store",
            Post("OrderShipped", "new(order.Id)", attributes: "[Wolverine.Marten.MartenStore(typeof(IOrderStore))]")
        },
        {
            "read-only forwarder",
            Endpoint($"{Route} public static System.Threading.Tasks.ValueTask Post(ShipOrder command, [Wolverine.Marten.ReadAggregate] Order order, Wolverine.IMessageBus bus) => bus.SendAsync(command);")
        },
        {
            "query",
            Endpoint("[Wolverine.Http.WolverineGet(\"/ship\")] public static Receipt Get([Wolverine.Marten.ReadAggregate] Order order) => new(order.Id);")
        }
    };

    [Theory]
    [MemberData(nameof(Cases))]
    void should_report_the_endpoint_and_emit_no_fact_for_it(string name, string endpoint)
    {
        var project = EndpointProject(Application + endpoint);

        var result = new WolverineMartenScreenplayAdapter().Analyze(new([project]), new());

        var omissions = result.Diagnostics
            .Where(diagnostic => diagnostic.Code == "WOLVERINE0040" && diagnostic.Subject!.Value.Contains("CaseEndpoint", StringComparison.Ordinal))
            .ToArray();
        (name, omissions.Length).ShouldEqual((name, 1));
        omissions[0].Source!.FileIdentity.ShouldNotBeNull();
        omissions[0].Message.Contains("HTTP queries", StringComparison.Ordinal).ShouldEqual(name == "query");
        string[] expectedCommands = name == "non-default store" ? [] : ["ConfirmOrder"];
        result.Facts.OfType<ArtifactDeclarationFact>()
            .Where(fact => fact.Definition.Artifact.Kind == ArtifactKind.Command)
            .Select(fact => fact.Definition.Name).ToArray()
            .ShouldEqual(expectedCommands);
        result.Facts.OfType<ArtifactDeclarationFact>().Any(fact => fact.Definition.Name == "OrderShipped").ShouldBeFalse();

        var independent = new WolverineScreenplayAdapter().Analyze(new([project]), new());

        (name, independent.Diagnostics.Count(diagnostic => diagnostic.Code == "WOLVERINE0033" &&
            diagnostic.Subject!.Value.Contains("CaseEndpoint", StringComparison.Ordinal) &&
            diagnostic.Message.Contains("WolverineMartenScreenplayAdapter", StringComparison.Ordinal))).ShouldEqual((name, 1));
    }
}
