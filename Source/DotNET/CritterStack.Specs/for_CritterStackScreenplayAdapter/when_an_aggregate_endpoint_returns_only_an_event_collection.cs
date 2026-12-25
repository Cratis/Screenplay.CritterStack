// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.given;

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

public class when_an_aggregate_endpoint_returns_only_an_event_collection : a_returned_event_collection_application
{
    [Theory]
    [InlineData("Wolverine.Marten.Events", "", 0)]
    [InlineData("System.Collections.Generic.IEnumerable<object>", "", 1)]
    [InlineData("object[]", "", 1)]
    [InlineData("System.Collections.Generic.List<object>", "[Wolverine.Http.EmptyResponse]", 1)]
    [InlineData("System.Collections.Generic.List<object>", "", 0)]
    void should_report_only_an_unread_stored_collection(string collection, string attributes, int unread)
    {
        var result = Analyze(Endpoint(collection, "[]", attributes));

        result.Commands.ShouldEqual(["ShipOrder"]);
        result.Events.ShouldBeEmpty();
        result.Reported("WOLVERINE0013").ShouldEqual(unread);
    }
}
