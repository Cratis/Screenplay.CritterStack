// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.given;

namespace Cratis.CritterStack.Screenplay.for_WolverineMartenScreenplayAdapter;

public class when_a_handler_leaves_a_loop_before_producing : a_returned_event_collection_application
{
    [Theory]
    [InlineData("foreach (var line in command.OrderId.ToByteArray()) { yield break; }")]
    [InlineData("for (var line = 0; line < 1; line++) { yield break; }")]
    [InlineData("while (command.OrderId == default) { yield break; }")]
    [InlineData("do { if (command.OrderId == default) { break; } yield break; } while (false);")]
    void should_not_claim_that_the_command_produces_the_event(string loop)
    {
        var result = AnalyzeIntegration(HandlerWithBody(
            "System.Collections.Generic.IEnumerable<object>",
            $"{loop} yield return new OrderShipped(command.OrderId);"));

        result.Events.ShouldEqual(["OrderShipped"]);
        result.Codes.ShouldEqual(["WOLVERINE0025"]);
    }
}
