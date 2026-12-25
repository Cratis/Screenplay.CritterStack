// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.given;

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

public class when_an_aggregate_handler_returns_a_subclass_of_a_store_collection : a_returned_event_collection_application
{
    [Theory]
    [InlineData("Wolverine.Marten.Events")]
    [InlineData("Wolverine.Persistence.EventSourcing.EventsToAppend")]
    void should_keep_the_other_value_as_an_event_and_report_the_subclass(string collection)
    {
        var result = Analyze(Declaring(collection) + Handler("(OrderChanges, OrderShipped)", "([], new(command.OrderId))"));

        result.Commands.ShouldEqual(["ShipOrder"]);
        result.Events.ShouldEqual(["OrderShipped"]);
        result.Cascaded.ShouldBeEmpty();
        result.Reported("WOLVERINE0013").ShouldEqual(1);
    }

    [Theory]
    [InlineData("Wolverine.Marten.Events")]
    [InlineData("Wolverine.Persistence.EventSourcing.EventsToAppend")]
    void should_keep_the_command_and_report_a_sole_subclass(string collection)
    {
        var result = Analyze(Declaring(collection) + Handler("OrderChanges", "[]"));

        result.Commands.ShouldEqual(["ShipOrder"]);
        result.Events.ShouldBeEmpty();
        result.Reported("WOLVERINE0013").ShouldEqual(1);
    }

    static string Declaring(string collection) => $"public sealed class OrderChanges : {collection};\n";
}
