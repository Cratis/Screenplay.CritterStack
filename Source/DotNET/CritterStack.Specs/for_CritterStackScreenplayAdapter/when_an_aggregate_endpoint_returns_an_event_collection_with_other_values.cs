// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.given;

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

public class when_an_aggregate_endpoint_returns_an_event_collection_with_other_values : a_returned_event_collection_application
{
    const string EmptyResponse = "[Wolverine.Http.EmptyResponse]";

    public static TheoryData<string, string, string, string[], int> Cases => new()
    {
        // Stored: never a response body, or marked as having none.
        { "Wolverine.Marten.Events", "[new OrderPacked(command.OrderId)]", "", ["OrderPacked"], 0 },
        { "Wolverine.Persistence.EventSourcing.EventsToAppend", "[new OrderPacked(command.OrderId)]", "", ["OrderPacked"], 0 },
        { "System.Collections.Generic.IEnumerable<object>", "[]", "", [], 1 },
        { "object[]", "[]", "", [], 1 },
        { "System.Collections.Generic.IAsyncEnumerable<object>", "null!", "", [], 1 },
        { "System.Collections.Generic.List<object>", "[]", EmptyResponse, [], 1 },

        // The response body: nothing is stored.
        { "System.Collections.Generic.List<object>", "[]", "", [], 0 },
        { "System.Collections.Generic.List<ShipmentLine>", "[]", "", [], 0 },
        { "System.Collections.Generic.IEnumerable<OrderShipped>", "[]", "", [], 0 }
    };

    [Theory]
    [MemberData(nameof(Cases))]
    void should_cascade_the_other_value(string collection, string contents, string attributes, string[] events, int unread)
    {
        var result = Analyze(Endpoint($"({collection}, OrderShipped)", $"({contents}, new(command.OrderId))", attributes));

        result.Commands.ShouldEqual(["ShipOrder"]);
        result.Events.ShouldEqual(events);
        result.Cascaded.ShouldEqual(["OrderShipped"]);
        result.Reported("WOLVERINE0013").ShouldEqual(unread);
    }
}
