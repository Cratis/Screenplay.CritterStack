// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.given;

namespace Cratis.CritterStack.Screenplay.for_WolverineMartenScreenplayAdapter;

public class when_an_aggregate_workflow_has_an_own_before_stage_that_sends : a_returned_event_collection_application
{
    const string Outgoing = "namespace Wolverine { public class OutgoingMessages : System.Collections.Generic.List<object>; }";

    const string Source = """
        [Wolverine.Marten.AggregateHandler]
        public static class CaseHandler
        {
            public static Wolverine.OutgoingMessages Before() => [new ItemPacked(System.Guid.Empty)];
            public static OrderShipped Handle(ShipOrder command, Order order) => new(command.OrderId);
        }
        """;

    integration_result _result = null!;

    void Because() => _result = AnalyzeIntegration(Source, Outgoing);

    [Fact] void should_omit_the_workflow() => _result.Commands.ShouldBeEmpty();
    [Fact] void should_report_the_workflow() => _result.Codes.ShouldEqual(["WOLVERINE0040"]);
}
