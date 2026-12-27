// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.given;

namespace Cratis.CritterStack.Screenplay.for_WolverineScreenplayAdapter;

public class when_a_boundary_handler_returns_a_collection_on_different_paths : a_stream_or_boundary_application
{
    const string Objects = "System.Collections.Generic.IEnumerable<object>";
    const string Packed = "return [new OrderPacked(command.OrderId)];";

    readonly Dictionary<string, case_result> _results = [];

    void Because()
    {
        _results["value_task_of_list"] = Returning("System.Threading.Tasks.ValueTask<System.Collections.Generic.List<object>>", "return new([new OrderPacked(command.OrderId)]);");
        _results["empty_array"] = Returning(Objects, $"if (order is null) return System.Array.Empty<object>(); {Packed}");
        _results["enumerable_empty"] = Returning(Objects, $"if (order is null) return System.Linq.Enumerable.Empty<object>(); {Packed}");
        _results["empty_list"] = Returning(Objects, $"if (order is null) return new System.Collections.Generic.List<object>(); {Packed}");
        _results["zero_length_array"] = Returning(Objects, $"if (order is null) return new object[0]; {Packed}");
        _results["empty_events_expression"] = Returning("Wolverine.Marten.Events", $"if (order is null) return []; {Packed}");
        _results["empty_events"] = Returning("Wolverine.Marten.Events", $"if (order is null) return new Wolverine.Marten.Events(); {Packed}");

        _results["events"] = Returning("Wolverine.Marten.Events", "var events = new Wolverine.Marten.Events(); events.Add(new OrderPacked(command.OrderId)); return events;", "Order order");
        _results["events_in_a_tuple"] = Returning("(Wolverine.Marten.Events, OrderShipped)", "var events = new Wolverine.Marten.Events(); events.Add(new OrderPacked(command.OrderId)); return (events, new(command.OrderId));", "Order order");
        _results["events_to_append"] = Returning("Wolverine.Persistence.EventSourcing.EventsToAppend", "var events = new Wolverine.Persistence.EventSourcing.EventsToAppend(); events.Add(new OrderPacked(command.OrderId)); return events;", BoundaryOfOrder);
    }

    [Theory]
    [InlineData("value_task_of_list")]
    [InlineData("empty_array")]
    [InlineData("enumerable_empty")]
    [InlineData("empty_list")]
    [InlineData("zero_length_array")]
    [InlineData("empty_events_expression")]
    [InlineData("empty_events")]
    void should_show_the_events(string path) => _results[path].Produced.ShouldContain("OrderPacked");

    [Theory]
    [InlineData("value_task_of_list")]
    [InlineData("empty_array")]
    [InlineData("enumerable_empty")]
    [InlineData("empty_list")]
    [InlineData("zero_length_array")]
    [InlineData("empty_events_expression")]
    [InlineData("empty_events")]
    void should_not_warn_about_the_events(string path) => _results[path].Reported("WOLVERINE0013").ShouldEqual(0);

    [Theory]
    [InlineData("events")]
    [InlineData("events_in_a_tuple")]
    [InlineData("events_to_append")]
    void should_report_events_built_in_a_local(string path) => _results[path].Reported("WOLVERINE0013").ShouldEqual(1);

    [Theory]
    [InlineData("events")]
    [InlineData("events_in_a_tuple")]
    [InlineData("events_to_append")]
    void should_not_show_events_built_in_a_local(string path) => _results[path].Produced.ShouldNotContain("OrderPacked");

    static case_result Returning(string returns, string body, string parameter = "Order order") =>
        Analyze(BoundaryHandler(returns, body, parameter), Framework);
}
