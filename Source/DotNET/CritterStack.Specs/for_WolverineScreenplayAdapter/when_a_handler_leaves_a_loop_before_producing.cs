// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.given;

namespace Cratis.CritterStack.Screenplay.for_WolverineScreenplayAdapter;

public class when_a_handler_leaves_a_loop_before_producing : a_returned_event_collection_application
{
    const string Objects = "System.Collections.Generic.IEnumerable<object>";
    const string Produce = "yield return new OrderShipped(command.OrderId);";

    [Theory]
    [InlineData("foreach (var line in command.OrderId.ToByteArray()) { yield break; }")]
    [InlineData("foreach (var (line, quantity) in new (int, int)[0]) { yield break; }")]
    [InlineData("for (var line = 0; line < 1; line++) { yield break; }")]
    [InlineData("while (command.OrderId == default) { yield break; }")]
    [InlineData("do { if (command.OrderId == default) { break; } yield break; } while (false);")]
    [InlineData("do { if (command.OrderId == default) { continue; } yield break; } while (false);")]
    void should_not_claim_that_the_command_produces_the_event(string loop)
    {
        var result = Analyze(HandlerWithBody(Objects, $"{loop} {Produce}"));

        result.Events.ShouldEqual(["OrderShipped"]);
        result.Reported("WOLVERINE0025").ShouldEqual(1);
    }

    // A do body always runs once, so an exit nothing can skip is as certain as one outside a loop.
    [Fact]
    void should_treat_an_exit_that_a_do_body_always_reaches_like_any_other_certain_exit()
    {
        var result = Analyze(HandlerWithBody(Objects, $"do {{ yield break; }} while (false); {Produce}"));

        result.Reported("WOLVERINE0025").ShouldEqual(0);
    }

    [Fact]
    void should_treat_a_return_inside_a_loop_as_uncertain_for_a_later_append()
    {
        const string handler = """
            [Wolverine.Marten.AggregateHandler]
            public static class CaseHandler
            {
                public static void Handle(ShipOrder command, Order order, Marten.IDocumentSession session)
                {
                    while (command.OrderId == default) { return; }
                    session.Events.Append(command.OrderId, new OrderShipped(command.OrderId));
                }
            }
            """;

        var result = Analyze(handler);

        result.Events.ShouldEqual(["OrderShipped"]);
        result.Reported("WOLVERINE0025").ShouldEqual(1);
    }
}
