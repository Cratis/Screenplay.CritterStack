// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.for_FactParity.given;

namespace Cratis.CritterStack.Screenplay.given;

/// <summary>Aggregate workflows that return a collection of events next to other values.</summary>
public abstract class a_returned_event_collection_application : a_marten_aggregate_endpoint_workflow
{
    protected const string Types = """
        public sealed record Order(System.Guid Id);
        public sealed record ShipOrder(System.Guid OrderId);
        public sealed record OrderPacked(System.Guid Id);
        public sealed record OrderShipped(System.Guid Id);
        public sealed record ItemPacked(System.Guid Id);
        public sealed class PackedItems : System.Collections.Generic.List<object>;
        public sealed class Shipment : Wolverine.Saga
        {
            public System.Guid Id { get; set; }
        }
        """;

    protected static string Handler(string returns, string value) => $$"""
        [Wolverine.Marten.AggregateHandler]
        public static class CaseHandler
        {
            public static {{returns}} Handle(ShipOrder command, Order order) => {{value}};
        }
        """;

    protected static string Endpoint(string returns, string value, string attributes = "") => $$"""
        public static class CaseEndpoint
        {
            {{attributes}} [Wolverine.Http.WolverinePost("/ship")]
            public static {{returns}} Post(ShipOrder command, [Wolverine.Http.Marten.Aggregate] Order order) => {{value}};
        }
        """;

    protected static case_result Analyze(string source, string framework = "")
    {
        var contribution = new CritterStackScreenplayAdapter().Analyze(new([AggregateProject(Types + source, EndpointFramework + framework)]), new());
        return new(contribution.Facts, contribution.Diagnostics);
    }

    protected static string HandlerWithBody(string returns, string body, string members = "") => $$"""
        [Wolverine.Marten.AggregateHandler]
        public static class CaseHandler
        {
            public static {{returns}} Handle(ShipOrder command, Order order) { {{body}} }
            {{members}}
        }
        """;

    protected static integration_result AnalyzeIntegration(string source, string framework = "")
    {
        var contribution = new WolverineMartenScreenplayAdapter().Analyze(new([AggregateProject(Types + source, EndpointFramework + framework)]), new());
        return new(contribution.Facts, contribution.Diagnostics);
    }

    static string[] Targets(IReadOnlyList<GenerationFact> facts, RelationshipKind kind) =>
    [
        .. facts.OfType<RelationshipFact>()
            .Where(fact => fact.Definition.Key.Kind == kind)
            .Select(fact => fact.Definition.Key.Target.Value.Split('.')[^1])
    ];

    /// <summary>What the integration adapter alone declares, and the codes it reports.</summary>
    protected sealed record integration_result(IReadOnlyList<GenerationFact> Facts, IReadOnlyList<GenerationDiagnostic> Diagnostics)
    {
        public string[] Events => Declarations(ArtifactKind.Event);

        public string[] Commands => Declarations(ArtifactKind.Command);

        public string[] Codes => [.. Diagnostics.Select(diagnostic => diagnostic.Code).Order(StringComparer.Ordinal)];

        public string[] Produced => Targets(Facts, RelationshipKind.Produces);

        public string[] Cascaded => Targets(Facts, RelationshipKind.Cascades);

        string[] Declarations(ArtifactKind kind) =>
        [
            .. Facts.OfType<ArtifactDeclarationFact>()
                .Where(fact => fact.Definition.Artifact.Kind == kind)
                .Select(fact => fact.Definition.Name)
                .Distinct()
                .Order(StringComparer.Ordinal)
        ];
    }

    protected sealed record case_result(IReadOnlyList<GenerationFact> Facts, IReadOnlyList<GenerationDiagnostic> Diagnostics)
    {
        public string[] Events => Declarations(ArtifactKind.Event);

        public string[] Commands => Declarations(ArtifactKind.Command);

        public string[] Produced => Targets(Facts, RelationshipKind.Produces);

        public string[] Cascaded => Targets(Facts, RelationshipKind.Cascades);

        public int Reported(string code) => Diagnostics.Count(diagnostic => diagnostic.Code == code);

        string[] Declarations(ArtifactKind kind) =>
        [
            .. Facts.OfType<ArtifactFact>()
                .Where(fact => fact.Definition.Key.Kind == kind)
                .Select(fact => fact.Definition.Name)
                .Distinct()
                .Order(StringComparer.Ordinal)
        ];
    }
}
