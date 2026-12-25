// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.given;

namespace Cratis.CritterStack.Screenplay.for_WolverineMartenScreenplayAdapter;

public class when_a_stream_or_boundary_handler_returns_events : a_stream_or_boundary_application
{
    const string Events = "Wolverine.Marten.Events";
    const string Body = "return [new OrderPacked(command.OrderId)];";

    [Fact]
    void should_omit_and_report_an_event_stream_handler()
    {
        var result = AnalyzeIntegration(StreamHandler(Events, Body), Framework);

        result.Commands.ShouldBeEmpty();
        result.Events.ShouldBeEmpty();
        result.Codes.ShouldEqual(["WOLVERINE0040"]);
    }

    // A boundary handler is not a Marten aggregate workflow, so only the combined adapter describes it.
    [Fact]
    void should_leave_a_boundary_handler_to_the_wolverine_adapter()
    {
        var result = AnalyzeIntegration(BoundaryHandler(Events, Body), Framework);

        result.Facts.ShouldBeEmpty();
        result.Diagnostics.ShouldBeEmpty();
    }
}
