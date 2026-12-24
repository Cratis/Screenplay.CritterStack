// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.given;

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

public class when_an_aggregate_handler_returns_only_an_event_collection : a_returned_event_collection_application
{
    public static TheoryData<string, string, int> Cases => new()
    {
        { "Wolverine.Marten.Events", "[]", 0 },
        { "Wolverine.Persistence.EventSourcing.EventsToAppend", "[]", 0 },
        { "System.Collections.Generic.List<ShipmentLine>", "[]", 1 },
        { "System.Collections.Generic.List<object>", "[]", 1 },
        { "ShipmentLines", "[]", 1 },
        { "System.Collections.Generic.IEnumerable<object>", "[]", 1 },
        { "object[]", "[]", 1 },
        { "System.Collections.Generic.IAsyncEnumerable<object>", "null!", 1 }
    };

    [Theory]
    [MemberData(nameof(Cases))]
    void should_keep_the_handler_a_command(string collection, string contents, int unread)
    {
        var result = Analyze(Handler(collection, contents));

        result.Commands.ShouldEqual(["ShipOrder"]);
        result.Events.ShouldBeEmpty();
        result.Reported("WOLVERINE0013").ShouldEqual(unread);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    void should_not_make_a_command_without_an_aggregate_workflow(string collection, string contents, int unread)
    {
        _ = unread;
        var result = Analyze($$"""
            public static class CaseHandler
            {
                public static {{collection}} Handle(ShipOrder command) => {{contents}};
            }
            """);

        result.Commands.ShouldBeEmpty();
        result.Reported("WOLVERINE0013").ShouldEqual(0);
    }
}
