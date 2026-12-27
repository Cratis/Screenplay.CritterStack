// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity;

public class when_consistent_aggregate_commands_run_with_the_integration_adapter : given.a_marten_aggregate_endpoint_workflow
{
    const string OrderTypes = """
        public sealed record Order(System.Guid Id);
        public sealed record ShipOrder(System.Guid OrderId);
        public sealed record OrderShipped(System.Guid Id);
        """;

    const string WriteAggregate = "Wolverine.Marten.WriteAggregate";
    const string MartenConsistent = "Wolverine.Marten.ConsistentAggregate";
    const string HttpConsistent = "Wolverine.Http.Marten.ConsistentAggregate";
    const string AggregateHandler = "Wolverine.Marten.AggregateHandler";
    const string ConsistentHandler = "Wolverine.Marten.ConsistentAggregateHandler";
    const string Ensure = "(AlwaysEnforceConsistency = true)";
    const string Disable = "(AlwaysEnforceConsistency = false)";

    public static TheoryData<string, string, int> Cases => new()
    {
        { "plain write aggregate", Endpoint(WriteAggregate), 0 },
        { "write aggregate with explicit consistency", Endpoint(WriteAggregate + Ensure), 1 },
        { "write aggregate with disabled consistency", Endpoint(WriteAggregate + Disable), 0 },
        { "HTTP aggregate with explicit consistency", Endpoint("Wolverine.Http.Marten.Aggregate" + Ensure), 1 },
        { "Marten consistent aggregate", Endpoint(MartenConsistent), 1 },
        { "HTTP consistent aggregate", Endpoint(HttpConsistent), 1 },
        { "HTTP consistent aggregate with disabled consistency", Endpoint(HttpConsistent + Disable), 0 },
        { "consistent aggregate on a handler parameter", Handler(parameter: MartenConsistent), 1 },
        { "consistent aggregate handler class", Handler(onClass: ConsistentHandler), 1 },
        { "consistent aggregate handler method", Handler(onMethod: ConsistentHandler), 1 },
        { "consistent aggregate handler with disabled consistency", Handler(onMethod: ConsistentHandler + Disable), 0 },
        { "aggregate handler with explicit consistency", Handler(onMethod: AggregateHandler + Ensure), 1 },
        { "consistent handler metadata on an endpoint", Endpoint(onMethod: ConsistentHandler), 1 }
    };

    [Theory]
    [MemberData(nameof(Cases))]
    void should_compose_the_command_and_event_and_report_consistency_like_the_combined_adapter(string name, string application, int expectedDiagnostics)
    {
        var project = EndpointProject(OrderTypes + application);
        var combined = new CritterStackScreenplayGenerator().Generate([project], new() { Domain = "FactParity" });
        var composed = ComposeInEveryOrder(project);

        foreach (var result in composed)
        {
            (name, ArtifactNames(result, ArtifactKind.Command).SingleOrDefault()).ShouldEqual((name, "ShipOrder"));
            ArtifactNames(result, ArtifactKind.Event).ShouldEqual(["OrderShipped"]);
            ArtifactsMatchWithOnlyTheDocumentedDelta(result, combined).ShouldBeTrue();
            Relationships(result).ShouldEqual(Relationships(combined));
            (name, ConsistencyDiagnostics(result).Count()).ShouldEqual((name, expectedDiagnostics));
            ConsistencyDiagnostics(result).SequenceEqual(ConsistencyDiagnostics(combined)).ShouldBeTrue();
            result.Diagnostics.Any(diagnostic => diagnostic.Code == WolverineDiagnosticCodes.IntegrationEntryPointOmitted).ShouldBeFalse();
        }
    }

    [Fact]
    void should_report_the_handler_class_declaration_only_once_for_two_commands()
    {
        const string application = """
            public sealed record PackOrder(System.Guid OrderId);
            public sealed record OrderPacked(System.Guid Id);

            [Wolverine.Marten.ConsistentAggregateHandler]
            public static class OrderHandler
            {
                public static OrderShipped Handle(ShipOrder command, Order order) => new(order.Id);
                public static OrderPacked Handle(PackOrder command, Order order) => new(order.Id);
            }
            """;
        var project = EndpointProject(OrderTypes + application);
        var direct = new WolverineMartenScreenplayAdapter().Analyze(new([project]), new());

        direct.Facts.OfType<ArtifactDeclarationFact>().Where(fact => fact.Definition.Artifact.Kind == ArtifactKind.Command)
            .Select(fact => fact.Definition.Name).Order(StringComparer.Ordinal).ToArray().ShouldEqual(["PackOrder", "ShipOrder"]);
        direct.Diagnostics.Count(diagnostic => diagnostic.Code == WolverineDiagnosticCodes.StreamVersionOmitted).ShouldEqual(1);
    }

    static string Endpoint(string parameter = "", string onMethod = "") => $$"""
        public static class ShipEndpoint
        {
            [Wolverine.Http.EmptyResponse, Wolverine.Http.WolverinePost("/ship")]
            {{Attribute(onMethod)}}
            public static OrderShipped Post(ShipOrder command, {{Attribute(parameter)}} Order order) => new(order.Id);
        }
        """;

    static string Handler(string onClass = "", string onMethod = "", string parameter = "") => $$"""
        {{Attribute(onClass)}}
        public static class ShipHandler
        {
            {{Attribute(onMethod)}}
            public static OrderShipped Handle(ShipOrder command, {{Attribute(parameter)}} Order order) => new(order.Id);
        }
        """;

    static string Attribute(string name) => name.Length == 0 ? string.Empty : $"[{name}]";

    static IEnumerable<GenerationDiagnostic> ConsistencyDiagnostics(GeneratedScreenplayDefinition result) =>
        result.Diagnostics.Where(diagnostic => diagnostic.Code == WolverineDiagnosticCodes.StreamVersionOmitted);
}
