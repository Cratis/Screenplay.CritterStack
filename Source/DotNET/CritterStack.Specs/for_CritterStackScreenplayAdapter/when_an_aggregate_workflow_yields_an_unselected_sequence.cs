// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.given;

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

public class when_an_aggregate_workflow_yields_an_unselected_sequence : a_returned_event_collection_application
{
    const string Weighed = "public readonly record struct OrderWeighed(System.Guid Id);";
    const string Yielding = "{ yield return new OrderWeighed(command.OrderId); }";

    [Theory]
    [InlineData("System.Collections.Generic.IEnumerable<OrderWeighed>")]
    [InlineData("System.Collections.Generic.IEnumerator<OrderWeighed>")]
    [InlineData("System.Collections.IEnumerable")]
    void should_report_the_handler_and_store_no_yielded_value(string returns)
    {
        var result = Analyze($$"""
            {{Weighed}}
            [Wolverine.Marten.AggregateHandler]
            public static class CaseHandler
            {
                public static {{returns}} Handle(ShipOrder command, Order order) {{Yielding}}
            }
            """);

        result.Commands.ShouldEqual(["ShipOrder"]);
        result.Events.ShouldBeEmpty();
        result.Reported("WOLVERINE0013").ShouldEqual(1);
    }

    [Theory]
    [InlineData("", 0)]
    [InlineData("[Wolverine.Http.EmptyResponse]", 1)]
    void should_report_the_endpoint_only_when_the_sequence_is_not_its_response_body(string attributes, int unread)
    {
        var result = Analyze($$"""
            {{Weighed}}
            public static class CaseEndpoint
            {
                {{attributes}} [Wolverine.Http.WolverinePost("/ship")]
                public static System.Collections.Generic.IEnumerable<OrderWeighed> Post(ShipOrder command, [Wolverine.Http.Marten.Aggregate] Order order) {{Yielding}}
            }
            """);

        result.Events.ShouldBeEmpty();
        result.Reported("WOLVERINE0013").ShouldEqual(unread);
    }
}
