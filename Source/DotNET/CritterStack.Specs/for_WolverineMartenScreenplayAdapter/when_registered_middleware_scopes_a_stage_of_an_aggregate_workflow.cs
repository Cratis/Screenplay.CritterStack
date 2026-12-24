// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.for_FactParity.given;

namespace Cratis.CritterStack.Screenplay.for_WolverineMartenScreenplayAdapter;

/// <summary>A stage of registered middleware runs although it is scoped to the other chain kind, so the proven model includes what it sends.</summary>
public class when_registered_middleware_scopes_a_stage_of_an_aggregate_workflow : a_marten_aggregate_endpoint_workflow
{
    const string MiddlewareFramework = """
        namespace Wolverine
        {
            public class OutgoingMessages : System.Collections.Generic.List<object>;
            public interface IPolicies { void AddMiddleware<T>(); }
            public sealed partial class WolverineOptions { public IPolicies Policies => null!; }
        }
        namespace Wolverine.Attributes
        {
            public enum MiddlewareScoping { Anywhere, MessageHandlers, HttpEndpoints }
            public abstract class ScopedMiddlewareAttribute(MiddlewareScoping scoping) : System.Attribute
            {
                public MiddlewareScoping Scoping { get; } = scoping;
            }
            public class WolverineBeforeAttribute(MiddlewareScoping scoping = MiddlewareScoping.Anywhere) : ScopedMiddlewareAttribute(scoping);
        }
        """;

    const string Domain = """
        public sealed record Order(System.Guid Id);
        public sealed record ShipOrder(System.Guid OrderId);
        public sealed record OrderShipped(System.Guid Id);
        public sealed record OrderAudited(System.Guid Id);
        """;

    const string Handler = """
        public static class ShipOrderHandler
        {
            public static OrderShipped Handle(ShipOrder command, [Wolverine.Marten.WriteAggregate] Order order) => new(order.Id);
        }
        """;

    const string Endpoint = """
        public static class ShipOrderEndpoint
        {
            [Wolverine.Http.EmptyResponse, Wolverine.Http.WolverinePost("/ship")]
            public static OrderShipped Post(ShipOrder command, [Wolverine.Http.Marten.Aggregate] Order order) => new(order.Id);
        }
        """;

    AdapterContribution _handler = null!;
    AdapterContribution _endpoint = null!;

    void Because()
    {
        _handler = Analyze(Handler, "HttpEndpoints", "options.Policies.AddMiddleware<Audit>();");
        _endpoint = Analyze(Endpoint, "MessageHandlers", "http.AddMiddleware<Audit>();");
    }

    [Fact] void should_show_what_the_stage_sends_from_the_handler() => Cascades(_handler).ShouldContain("OrderAudited");
    [Fact] void should_show_what_the_stage_sends_from_the_endpoint() => Cascades(_endpoint).ShouldContain("OrderAudited");

    static IEnumerable<string> Cascades(AdapterContribution result) => result.Facts.OfType<RelationshipFact>()
        .Where(fact => fact.Definition.Key.Kind == RelationshipKind.Cascades)
        .Select(fact => fact.Definition.Key.Target.Value.Split('.')[^1]);

    static AdapterContribution Analyze(string entryPoint, string scoping, string registration)
    {
        var middleware = $$"""
            public sealed class Audit
            {
                [Wolverine.Attributes.WolverineBefore(Wolverine.Attributes.MiddlewareScoping.{{scoping}})]
                public static Wolverine.OutgoingMessages Before(ShipOrder command) => [new OrderAudited(command.OrderId)];
            }
            public static class Setup
            {
                public static void Configure(Wolverine.WolverineOptions options, Wolverine.Http.WolverineHttpOptions http)
                {
                    {{registration}}
                }
            }
            """;
        return new WolverineMartenScreenplayAdapter().Analyze(
            new([AggregateProject($"{Domain}\n{entryPoint}\n{middleware}", EndpointFramework + MiddlewareFramework)]),
            new());
    }
}
