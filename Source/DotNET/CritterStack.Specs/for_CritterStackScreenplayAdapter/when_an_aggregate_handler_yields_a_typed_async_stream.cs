// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.given;

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

public class when_an_aggregate_handler_yields_a_typed_async_stream : a_returned_event_collection_application
{
    static string Yielding(string returns) => $$"""
        [Wolverine.Marten.AggregateHandler]
        public static class CaseHandler
        {
            public static async {{returns}} Handle(ShipOrder command, Order order)
            {
                await System.Threading.Tasks.Task.Yield();
                yield return new OrderShipped(command.OrderId);
            }
        }
        """;

    [Fact]
    void should_not_report_the_typed_values_as_stored_events()
    {
        var result = Analyze(Yielding("System.Collections.Generic.IAsyncEnumerable<OrderShipped>"));

        result.Commands.ShouldEqual(["ShipOrder"]);
        result.Events.ShouldBeEmpty();
        result.Reported("WOLVERINE0013").ShouldEqual(1);
    }

    [Theory]
    [InlineData("System.Collections.Generic.IAsyncEnumerable<object>")]
    [InlineData("System.Collections.Generic.IEnumerable<object>")]
    [InlineData("System.Collections.Generic.IEnumerable<OrderShipped>")]
    void should_keep_the_values_of_a_stored_sequence(string returns)
    {
        var source = Yielding(returns);
        if (!returns.Contains("IAsyncEnumerable", StringComparison.Ordinal))
        {
            source = source.Replace("static async ", "static ", StringComparison.Ordinal)
                .Replace("await System.Threading.Tasks.Task.Yield();", string.Empty, StringComparison.Ordinal);
        }

        var result = Analyze(source);

        result.Events.ShouldEqual(["OrderShipped"]);
        result.Reported("WOLVERINE0013").ShouldEqual(0);
    }
}
