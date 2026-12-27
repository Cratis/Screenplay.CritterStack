// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity;

public class when_session_event_handlers_run_with_the_integration_adapter : given.a_session_write_application
{
    public static TheoryData<string, string, string, string> Cases => new()
    {
        { Start, ExplicitSave, "", "System.Guid Id" },
        { Append, ExplicitSave, "", "System.Guid Id" },
        { Start, "", Policy, "System.Guid Id" },
        { Append, "", Policy, "System.Guid Id" },
        { Append, "", PolicyWithIdempotency, "System.Guid Id" },
        { Append, ExplicitSave, "", "OrderId Id" },
        { "var placed = new OrderPlaced(command.Id); var id = placed.Id; session.Events.Append(command.Id, placed);", ExplicitSave, "", "System.Guid Id" },
        { "_ = session.Load<Order>(command.Id); " + Append, ExplicitSave, "", "System.Guid Id" }
    };

    [Theory]
    [MemberData(nameof(Cases))]
    void should_emit_the_combined_command_and_its_single_production(string write, string save, string policy, string request)
    {
        var project = Application(EntryPoint(false, write + save), Host(policy), request);
        var result = Independent(project);
        var combined = Combined(project);
        CommandNames(combined).ShouldEqual(["PlaceOrder"]);
        CommandNames(result).ShouldEqual(CommandNames(combined));
        ProducedEvents(result).ShouldEqual(["OrderPlaced"]);
        ProductionJson(result).ShouldEqual(ProductionJson(combined));
        DiagnosticJson(result, "WOLVERINE0040").ShouldEqual("[]");
    }

    [Fact]
    void should_report_the_same_identity_loss_as_the_combined_adapter()
    {
        var project = Application(EntryPoint(false, "session.Events.StartStream<Order>(new OrderPlaced(command.Id));" + ExplicitSave));
        var combined = DiagnosticJson(Combined(project), "WOLVERINE0025");
        combined.ShouldNotEqual("[]");
        DiagnosticJson(Independent(project), "WOLVERINE0025").ShouldEqual(combined);
    }
}
