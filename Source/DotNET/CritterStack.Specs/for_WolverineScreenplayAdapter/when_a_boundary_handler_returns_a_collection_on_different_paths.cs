// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.given;

namespace Cratis.CritterStack.Screenplay.for_WolverineScreenplayAdapter;

public class when_a_boundary_handler_returns_a_collection_on_different_paths : a_stream_or_boundary_application
{
    const string Objects = "System.Collections.Generic.IEnumerable<object>";
    const string Packed = "return [new OrderPacked(command.OrderId)];";

    [Theory]
    [InlineData("System.Threading.Tasks.ValueTask<System.Collections.Generic.List<object>>", "return new([new OrderPacked(command.OrderId)]);")]
    [InlineData(Objects, $"if (order is null) return System.Array.Empty<object>(); {Packed}")]
    [InlineData(Objects, $"if (order is null) return System.Linq.Enumerable.Empty<object>(); {Packed}")]
    [InlineData(Objects, $"if (order is null) return new System.Collections.Generic.List<object>(); {Packed}")]
    [InlineData(Objects, $"if (order is null) return new object[0]; {Packed}")]
    [InlineData("Wolverine.Marten.Events", $"if (order is null) return []; {Packed}")]
    [InlineData("Wolverine.Marten.Events", $"if (order is null) return new Wolverine.Marten.Events(); {Packed}")]
    void should_show_the_events_without_a_warning(string returns, string body)
    {
        var result = Analyze(BoundaryHandler(returns, body), Framework);

        result.Produced.ShouldContain("OrderPacked");
        result.Reported("WOLVERINE0013").ShouldEqual(0);
    }

    [Theory]
    [InlineData("Wolverine.Marten.Events", "var events = new Wolverine.Marten.Events(); events.Add(new OrderPacked(command.OrderId)); return events;", "Order order")]
    [InlineData("(Wolverine.Marten.Events, OrderShipped)", "var events = new Wolverine.Marten.Events(); events.Add(new OrderPacked(command.OrderId)); return (events, new(command.OrderId));", "Order order")]
    [InlineData("Wolverine.Persistence.EventSourcing.EventsToAppend", "var events = new Wolverine.Persistence.EventSourcing.EventsToAppend(); events.Add(new OrderPacked(command.OrderId)); return events;", BoundaryOfOrder)]
    void should_report_events_built_in_a_local(string returns, string body, string parameter)
    {
        var result = Analyze(BoundaryHandler(returns, body, parameter), Framework);

        result.Reported("WOLVERINE0013").ShouldEqual(1);
        result.Produced.ShouldNotContain("OrderPacked");
    }
}
