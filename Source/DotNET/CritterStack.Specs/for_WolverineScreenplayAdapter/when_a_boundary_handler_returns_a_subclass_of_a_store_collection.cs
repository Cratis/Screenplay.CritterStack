// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.given;

namespace Cratis.CritterStack.Screenplay.for_WolverineScreenplayAdapter;

public class when_a_boundary_handler_returns_a_subclass_of_a_store_collection : a_stream_or_boundary_application
{
    [Theory]
    [InlineData("Wolverine.Marten.Events", "OrderChanges", "return [new OrderPacked(command.OrderId)];", "Order order")]
    [InlineData("Wolverine.Persistence.EventSourcing.EventsToAppend", "OrderChanges", "return [new OrderPacked(command.OrderId)];", "Order order")]
    [InlineData("Wolverine.Marten.Events", "System.Threading.Tasks.Task<OrderChanges>", "return System.Threading.Tasks.Task.FromResult<OrderChanges>([new OrderPacked(command.OrderId)]);", "Order order")]
    [InlineData("Wolverine.Marten.Events", "OrderChanges", "return [new OrderPacked(command.OrderId)];", BoundaryOfOrder)]
    [InlineData("Wolverine.Marten.Events", "(OrderChanges, OrderShipped)", "return ([new OrderPacked(command.OrderId)], new(command.OrderId));", "Order order")]
    void should_report_the_subclass_instead_of_showing_its_contents(string collection, string returns, string body, string parameter)
    {
        var declaration = $"public sealed class OrderChanges : {collection};\n";

        var result = Analyze(declaration + BoundaryHandler(returns, body, parameter), Framework);

        result.Events.ShouldNotContain("OrderPacked");
        result.Reported("WOLVERINE0013").ShouldEqual(1);
    }
}
