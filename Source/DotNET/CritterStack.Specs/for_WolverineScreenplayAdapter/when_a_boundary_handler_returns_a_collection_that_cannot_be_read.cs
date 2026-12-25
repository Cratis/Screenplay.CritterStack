// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.given;

namespace Cratis.CritterStack.Screenplay.for_WolverineScreenplayAdapter;

public class when_a_boundary_handler_returns_a_collection_that_cannot_be_read : a_stream_or_boundary_application
{
    const string Objects = "System.Collections.Generic.List<object>";
    const string Tuple = $"({Objects}, OrderShipped)";

    [Theory]
    [InlineData(Tuple, "return ([], new(command.OrderId));", "Order order")]
    [InlineData(Tuple, "return ([new OrderPacked(command.OrderId)], new(command.OrderId));", "Order order")]
    [InlineData(Tuple, "return ([], new(command.OrderId));", BoundaryOfOrder)]
    [InlineData(Objects, "return Build(); static System.Collections.Generic.List<object> Build() => [];", "Order order")]
    [InlineData(Objects, "return [new OrderPacked(command.OrderId)];", BoundaryOfOrder)]
    void should_report_the_collection(string returns, string body, string parameter)
    {
        var result = Analyze(BoundaryHandler(returns, body, parameter), Framework);

        result.Reported("WOLVERINE0013").ShouldEqual(1);
        result.Produced.ShouldNotContain("OrderPacked");
    }

    [Theory]
    [InlineData(Objects, "return [new OrderPacked(command.OrderId)];")]
    [InlineData("object[]", "return new object[] { new OrderPacked(command.OrderId) };")]
    [InlineData("Wolverine.Marten.Events", "return [new OrderPacked(command.OrderId)];")]
    [InlineData("System.Threading.Tasks.Task<Wolverine.Marten.Events>", "return System.Threading.Tasks.Task.FromResult<Wolverine.Marten.Events>([new OrderPacked(command.OrderId)]);")]
    void should_show_a_collection_it_can_read(string returns, string body)
    {
        var result = Analyze(BoundaryHandler(returns, body), Framework);

        result.Reported("WOLVERINE0013").ShouldEqual(0);
        result.Produced.ShouldContain("OrderPacked");
    }
}
