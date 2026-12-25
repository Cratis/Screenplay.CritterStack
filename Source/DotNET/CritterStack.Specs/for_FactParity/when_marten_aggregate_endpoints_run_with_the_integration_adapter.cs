// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity;

public class when_marten_aggregate_endpoints_run_with_the_integration_adapter : given.a_marten_aggregate_endpoint_workflow
{
    const string ReturnedCollection = """
        public sealed record SplitOrder(System.Guid OrderId);
        public sealed record OrderSplit(System.Guid Id);
        public static class SplitEndpoint
        {
            [Wolverine.Http.WolverinePost("/split")]
            public static (Receipt, Wolverine.Marten.Events) Post(SplitOrder command, [Wolverine.Http.Marten.Aggregate] Order order) =>
                (new(order.Id), [new OrderSplit(order.Id)]);
        }
        """;

    DotNetProjectCompilation _project = null!;
    GeneratedScreenplayDefinition _combined = null!;
    GeneratedScreenplayDefinition[] _composed = null!;

    void Establish()
    {
        _project = EndpointProject(AggregateEndpoints + ReturnedCollection);
        _combined = new CritterStackScreenplayGenerator().Generate([_project], new() { Domain = "FactParity" });
    }

    void Because() => _composed = ComposeInEveryOrder(_project);

    [Fact] void should_emit_each_command_once() => ArtifactNames(_composed[0], ArtifactKind.Command)
        .ShouldEqual(["Archive", "CancelOrder", "ExpediteOrder", "HoldOrder", "InspectOrder", "PackOrder", "ReopenOrder", "ShipOrder", "SplitOrder"]);

    [Fact] void should_emit_only_the_stored_events() => ArtifactNames(_composed[0], ArtifactKind.Event)
        .ShouldEqual(["OrderArchived", "OrderCancelled", "OrderExpedited", "OrderHeld", "OrderPacked", "OrderReopened", "OrderShipped", "OrderSplit"]);

    [Fact] void should_match_the_combined_artifacts() => ArtifactsMatchWithOnlyTheDocumentedDelta(_composed[0], _combined).ShouldBeTrue();
    [Fact] void should_match_the_combined_relationships() => Relationships(_composed[0]).ShouldEqual(Relationships(_combined));
    [Fact] void should_generate_the_same_source_in_every_order() => _composed.Select(result => result.Source).Distinct().Count().ShouldEqual(1);
    [Fact] void should_generate_the_same_diagnostics_in_every_order() => _composed.All(result => result.Diagnostics.SequenceEqual(_composed[0].Diagnostics)).ShouldBeTrue();

    [Fact] void should_name_the_owner_in_each_wolverine_warning() => _composed[0].Diagnostics
        .Count(diagnostic => diagnostic.Code == "WOLVERINE0033" && diagnostic.Message.Contains("WolverineMartenScreenplayAdapter", StringComparison.Ordinal))
        .ShouldEqual(9);

    [Fact] void should_not_report_an_unproved_integration_entry_point() => _composed[0].Diagnostics
        .Any(diagnostic => diagnostic.Code == "WOLVERINE0040").ShouldBeFalse();

    [Fact] void should_differ_from_the_combined_diagnostics_only_by_the_ownership_warnings() =>
        Diagnostics(_composed[0]).Where(meaning => !meaning.Contains("WOLVERINE0033", StringComparison.Ordinal))
            .ShouldEqual(Diagnostics(_combined));
}
