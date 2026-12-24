// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity;

public class when_an_aggregate_endpoint_shares_a_request_with_a_handler : given.a_marten_aggregate_endpoint_workflow
{
    const string Application = """
        public sealed record Order(System.Guid Id);
        public sealed record ShipOrder(System.Guid OrderId);
        public sealed record OrderShipped(System.Guid Id);
        public sealed record ShipmentConfirmed(System.Guid Id);

        public static class ShipEndpoint
        {
            [Wolverine.Http.EmptyResponse, Wolverine.Http.WolverinePost("/ship")]
            public static OrderShipped Post(ShipOrder command, [Wolverine.Http.Marten.Aggregate] Order order) => new(order.Id);
        }
        public static class ShipHandler
        {
        """;

    const string IndependentHandler = """
            [Wolverine.Persistence.EventSourcing.DeciderFunction]
            public static ShipmentConfirmed Handle(ShipOrder command, [Wolverine.Persistence.EventSourcing.WriteModel] Order order) => new(order.Id);
        }
        """;

    const string IntegrationHandler = """
            public static ShipmentConfirmed Handle(ShipOrder command, [Wolverine.Marten.WriteAggregate] Order order) => new(order.Id);
        }
        """;

    public static TheoryData<string> Handlers => new(IndependentHandler, IntegrationHandler);

    [Theory]
    [MemberData(nameof(Handlers))]
    void should_match_the_combined_adapter_in_every_order(string handler)
    {
        var project = EndpointProject(Application + handler);
        var combined = new CritterStackScreenplayGenerator().Generate([project], new() { Domain = "FactParity" });

        var composed = ComposeInEveryOrder(project);

        ArtifactNames(composed[0], ArtifactKind.Command).ShouldEqual(["ShipOrder"]);
        ArtifactNames(composed[0], ArtifactKind.Event).ShouldEqual(["OrderShipped", "ShipmentConfirmed"]);
        ArtifactsMatchWithOnlyTheDocumentedDelta(composed[0], combined).ShouldBeTrue();
        Relationships(composed[0]).ShouldEqual(Relationships(combined));
        composed.Select(result => result.Source).Distinct().Count().ShouldEqual(1);
        composed.All(result => result.Diagnostics.SequenceEqual(composed[0].Diagnostics)).ShouldBeTrue();
        composed[0].Diagnostics.Any(diagnostic => string.Equals(diagnostic.Code, "WOLVERINE0040", StringComparison.Ordinal) || string.Equals(diagnostic.Code, "DOTNETADAPTER007", StringComparison.Ordinal)).ShouldBeFalse();
    }
}
