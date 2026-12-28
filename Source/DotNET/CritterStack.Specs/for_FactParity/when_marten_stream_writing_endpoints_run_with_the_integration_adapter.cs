// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity;

public class when_marten_stream_writing_endpoints_run_with_the_integration_adapter : given.a_marten_stream_endpoint
{
    [Theory]
    [InlineData(Append)]
    [InlineData("stream.AppendMany(new OrderPlaced(command.Id));")]
    void should_emit_the_command_and_structural_append_without_a_transaction_policy(string body)
    {
        var project = Application(Endpoint(body));
        var result = Independent(project);

        ArtifactNames(result, ArtifactKind.Command).ShouldEqual(["PlaceOrder"]);
        ArtifactNames(result, ArtifactKind.Event).ShouldEqual(["OrderPlaced"]);
        var relationships = result.Graph.Relationships.SelectMany(relationship => relationship.Definitions).ToArray();
        relationships.Where(definition => definition.Key.Kind == RelationshipKind.Reads).Select(definition => definition.SourceMember).ShouldEqual(["id"]);
        relationships.Where(definition => definition.Key.Kind == RelationshipKind.Appends).Select(definition => definition.SourceMember).ShouldEqual(["id"]);
        var production = relationships.Single(definition => definition.Key.Kind == RelationshipKind.Produces);
        var command = result.Graph.Artifacts.Single(artifact => artifact.Key.Kind == ArtifactKind.Command);
        var @event = result.Graph.Artifacts.Single(artifact => artifact.Key.Kind == ArtifactKind.Event);
        production.Key.Source.ShouldEqual(command.Key.Subject);
        production.Key.Target.ShouldEqual(@event.Key.Subject);
        command.Variants.Single().Definition.Properties.Where(property => property.IsIdentifier).Select(property => property.Name).ShouldEqual(["id"]);
        result.Diagnostics.Any(diagnostic => diagnostic.Code == "WOLVERINE0040").ShouldBeFalse();
    }

    [Fact]
    void should_not_emit_the_command_without_the_integration_adapter() =>
        ArtifactNames(Independent(Application(Endpoint(Append)), integration: false), ArtifactKind.Command).ShouldBeEmpty();

    [Theory]
    [InlineData("if (command.Id == default) { " + Append + " }")]
    [InlineData("if (command.Id == default) { return; } " + Append)]
    [InlineData("var alias = stream; alias.AppendOne(new OrderPlaced(command.Id));")]
    [InlineData("var placed = new OrderPlaced(command.Id); stream.AppendOne(placed);")]
    [InlineData(Append, BoundStream + ", IDocumentSession session")]
    [InlineData(Append, BoundStream + ", [WriteAggregate] IEventStream<Order> other")]
    [InlineData(Append, BoundStream + ", IMessageBus bus")]
    [InlineData(Append, "[DerivedWrite] IEventStream<Order> stream")]
    [InlineData(Append, "[WriteAggregate(\"id\")] IEventStream<Order> stream")]
    [InlineData(Append, "[WriteAggregate(NaturalKey = typeof(System.Guid))] IEventStream<Order> stream")]
    void should_omit_an_endpoint_without_a_proved_append_and_binding(string body, string parameters = BoundStream) =>
        ShouldOmit(Independent(Application(Endpoint(body, parameters), declarations: "public sealed class DerivedWriteAttribute : WriteAggregateAttribute;")));

    [Theory]
    [InlineData("string Id", "System.Guid Id")]
    [InlineData("System.Guid Id", "string Id")]
    [InlineData("System.Guid Id", "[property: JasperFx.Events.Aggregation.NaturalKey] System.Guid Id")]
    void should_omit_an_endpoint_without_a_proved_guid_identity(string request, string model) =>
        ShouldOmit(Independent(Application(Endpoint(Append), request: $"public sealed record PlaceOrder({request});", model: model)));

    [Theory]
    [InlineData("builder.Services.AddMarten(\"Host=localhost\");")]
    [InlineData("builder.Services.AddMarten(_ => { }).IntegrateWithWolverine();")]
    [InlineData("builder.Services.AddMarten(\"Host=localhost\").IntegrateWithWolverine(_ => { });")]
    [InlineData(DefaultStore + " builder.Services.AddMarten(\"second\");")]
    [InlineData(DefaultStore + " builder.Services.ConfigureMarten(_ => { });")]
    void should_omit_an_endpoint_without_one_unconfigured_default_store(string store) =>
        ShouldOmit(Independent(Application(Endpoint(Append), store: store)));

    [Theory]
    [InlineData("builder.Services.ConfigureMarten(_ => { }).AddMarten(\"Host=localhost\").IntegrateWithWolverine();")]
    [InlineData("new ServiceCollection().AddMarten(\"Host=localhost\").IntegrateWithWolverine();")]
    [InlineData("", "public static class Dormant { public static void Configure(IServiceCollection services) { services.AddMarten(\"Host=localhost\").IntegrateWithWolverine(); } }")]
    void should_omit_an_endpoint_when_the_active_host_does_not_register_the_plain_store(string store, string declarations = "") =>
        ShouldOmit(Independent(Application(Endpoint(Append), store: store, declarations: declarations)));

    [Theory]
    [InlineData("public sealed record PlaceOrder(System.Guid Id) { public System.Guid OrderId; }")]
    [InlineData("public sealed record PlaceOrder(System.Guid Id, [property: Identity] System.Guid Other); public sealed class IdentityAttribute : System.Attribute;")]
    void should_omit_an_endpoint_when_runtime_can_bind_a_different_identity(string request) =>
        ShouldOmit(Independent(Application(Endpoint(Append), request: request)));

    [Fact]
    void should_omit_a_stream_append_of_a_marten_event_envelope() => ShouldOmit(Independent(Application(
        Endpoint("stream.AppendOne(new Event<OrderPlaced>(command.Placed));"),
        request: "public sealed record PlaceOrder(System.Guid Id, OrderPlaced Placed);")));

    [Fact]
    void should_omit_a_library_endpoint_whose_host_registers_write_middleware()
    {
        var endpoints = Application(Endpoint(Append), store: null);
        ShouldOmit(WithHost(endpoints, HostWithWriteMiddleware(endpoints)));
    }

    [Theory]
    [InlineData("[Middleware(typeof(ExternalStage))]", "")]
    [InlineData("[Middleware(typeof(WriteStage))]", "public static class WriteStage { public static void Before(IDocumentSession session) { } }")]
    [InlineData("[MartenStore(typeof(IDocumentStore))]", "")]
    void should_omit_an_endpoint_with_an_unproved_stage_or_store_override(string attribute, string declarations) =>
        ShouldOmit(Independent(Application(Endpoint(Append, attribute: attribute), declarations: declarations)));

    [Theory]
    [InlineData("namespace Wolverine.Marten { public class WriteAggregateAttribute : Wolverine.Persistence.EventSourcing.WriteModelAttribute; }")]
    [InlineData("namespace JasperFx.Events { public interface IEventStream<T> { void AppendOne(object @event); } }")]
    [InlineData("namespace Wolverine.Http { public class WolverinePostAttribute(string route) : System.Attribute; }")]
    void should_omit_an_endpoint_using_a_source_shadow_of_a_framework_api(string shadow) =>
        ShouldOmit(Independent(Application(Endpoint(Append), shadow: shadow)));

    [Fact]
    void should_omit_an_endpoint_with_an_injected_bus() => ShouldOmit(Independent(Application("""
        public sealed class OrderEndpoints(IMessageBus bus)
        {
            [WolverinePost("/orders")]
            public void Post(PlaceOrder command, [WriteAggregate] IEventStream<Order> stream)
            {
                stream.AppendOne(new OrderPlaced(command.Id));
                _ = bus.PublishAsync(command);
            }
        }
        """)));

    [Fact]
    void should_omit_an_endpoint_that_also_returns_events() => ShouldOmit(Independent(Application(Endpoint(
        Append + "return [new OrderPlaced(command.Id)];", returns: "Events"))));

    static string Endpoint(string body, string parameters = BoundStream, string attribute = "", string returns = "void") => $$"""
        {{attribute}}
        public static class OrderEndpoints
        {
            [WolverinePost("/orders")]
            public static {{returns}} Post(PlaceOrder command, {{parameters}}) { {{body}} }
        }
        """;

    static void ShouldOmit(GeneratedScreenplayDefinition result) => ArtifactNames(result, ArtifactKind.Command).ShouldBeEmpty();
}
