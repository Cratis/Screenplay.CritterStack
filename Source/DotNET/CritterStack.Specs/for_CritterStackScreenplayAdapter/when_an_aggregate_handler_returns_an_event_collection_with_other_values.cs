// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.given;

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

public class when_an_aggregate_handler_returns_an_event_collection_with_other_values : a_returned_event_collection_application
{
    public static TheoryData<string, string, string[], int> Cases => new()
    {
        { "Wolverine.Marten.Events", "[new OrderPacked(command.OrderId)]", ["OrderPacked"], 0 },
        { "Wolverine.Persistence.EventSourcing.EventsToAppend", "[new OrderPacked(command.OrderId)]", ["OrderPacked"], 0 },
        { "System.Collections.Generic.List<ShipmentLine>", "[]", [], 1 },
        { "ShipmentLines", "[]", [], 1 },
        { "System.Collections.Generic.IEnumerable<object>", "[new OrderPacked(command.OrderId)]", [], 1 }
    };

    [Theory]
    [MemberData(nameof(Cases))]
    void should_store_only_the_collection_and_cascade_the_other_value(string collection, string contents, string[] events, int unread)
    {
        var result = Analyze(Handler($"({collection}, OrderShipped)", $"({contents}, new(command.OrderId))"));

        result.Commands.ShouldEqual(["ShipOrder"]);
        result.Events.ShouldEqual(events);
        result.Cascaded.ShouldEqual(["OrderShipped"]);
        result.Reported("WOLVERINE0013").ShouldEqual(unread);
    }

    [Fact]
    void should_keep_every_value_as_an_event_when_no_collection_is_returned()
    {
        var result = Analyze(Handler("(OrderPacked, OrderShipped)", "(new(command.OrderId), new(command.OrderId))"));

        result.Events.ShouldEqual(["OrderPacked", "OrderShipped"]);
        result.Cascaded.ShouldBeEmpty();
        result.Reported("WOLVERINE0013").ShouldEqual(0);
    }
}
