// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.given;

namespace Cratis.CritterStack.Screenplay.for_WolverineScreenplayAdapter;

public class when_an_event_stream_handler_returns_an_event_collection : a_stream_or_boundary_application
{
    const string Events = "Wolverine.Marten.Events";
    const string Objects = "System.Collections.Generic.List<object>";

    [Theory]
    [InlineData(Events, "return [new OrderPacked(command.OrderId)];")]
    [InlineData(Events, "return new Wolverine.Marten.Events { new OrderPacked(command.OrderId) };")]
    [InlineData(Objects, "return [new OrderPacked(command.OrderId)];")]
    [InlineData(Objects, "stream.AppendOne(new ItemPacked(command.OrderId)); return [new OrderPacked(command.OrderId)];")]
    [InlineData("object[]", "return new object[] { new OrderPacked(command.OrderId) };")]
    [InlineData("System.Collections.Generic.IEnumerable<object>", "yield return new OrderPacked(command.OrderId);")]
    void should_report_the_collection_it_cannot_show_as_produced(string returns, string body)
    {
        var result = Analyze(StreamHandler(returns, body), Framework);

        result.Reported("WOLVERINE0013").ShouldEqual(1);
        result.Produced.ShouldNotContain("OrderShipped");
    }

    [Fact]
    void should_still_show_a_message_returned_beside_the_collection()
    {
        var result = Analyze(StreamHandler($"({Objects}, OrderShipped)", "return ([], new(command.OrderId));"), Framework);

        result.Reported("WOLVERINE0013").ShouldEqual(1);
        result.Cascaded.ShouldEqual(["OrderShipped"]);
    }

    [Theory]
    [InlineData("OrderShipped", "return new(command.OrderId);")]
    [InlineData("OrderChanges", "return [];")]
    void should_not_report_a_value_that_is_not_appended(string returns, string body)
    {
        const string declaration = "public sealed class OrderChanges : Wolverine.Marten.Events;\n";

        var result = Analyze(declaration + StreamHandler(returns, body), Framework);

        result.Reported("WOLVERINE0013").ShouldEqual(0);
    }
}
