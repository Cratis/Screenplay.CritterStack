// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.given;

namespace Cratis.CritterStack.Screenplay.for_WolverineMartenScreenplayAdapter;

public class when_a_document_operation_is_not_proved : a_stream_start_application
{
    const string Handler = "public static IMartenOp Handle(PlaceOrder command)";
    const string Store = "MartenOps.Store(new Order(command.Id))";
    const string Converted = "public sealed class AuditOnly : IMartenOp { public static implicit operator AuditOnly(StoreDoc<Order> operation) => new(); }";

    static readonly Dictionary<string, string> _handlers = new()
    {
        ["store objects"] = $"{Handler} => MartenOps.StoreObjects(new Order(command.Id));",
        ["delete where"] = $"{Handler} => MartenOps.DeleteWhere<Order>(order => order.Id == command.Id);",
        ["hard delete"] = $"{Handler} => MartenOps.HardDelete<Order>(command.Id);",
        ["hard delete where"] = $"{Handler} => MartenOps.HardDeleteWhere<Order>(order => order.Id == command.Id);",
        ["undo delete where"] = $"{Handler} => MartenOps.UndoDeleteWhere<Order>(order => order.Id == command.Id);",
        ["update expected version"] = $"{Handler} => MartenOps.UpdateExpectedVersion(new Order(command.Id), command.Id);",
        ["update revision"] = $"{Handler} => MartenOps.UpdateRevision(new Order(command.Id), 2);",
        ["nothing"] = $"{Handler} => MartenOps.Nothing();",
        ["tenant store"] = $"{Handler} => MartenOps.Store(new Order(command.Id), \"tenant\");",
        ["tenant delete by string id"] = $"{Handler} => MartenOps.Delete<Order>(\"id\", \"tenant\");",
        ["tenant store many"] = $"{Handler} => MartenOps.StoreMany(\"tenant\", new Order(command.Id));",
        ["tenant extension"] = $"{Handler} => {Store}.ForTenant(\"tenant\");",
        ["custom operation"] = $"{Handler} => new OrderOperation(); public sealed class OrderOperation : IMartenOp;",
        ["collection of operations"] = $"public static System.Collections.Generic.IEnumerable<IMartenOp> Handle(PlaceOrder command) => [{Store}];",
        ["two operations"] = $"public static (IMartenOp, IMartenOp) Handle(PlaceOrder command) => ({Store}, {Store});",
        ["second operation not returned"] = $"{Handler} {{ MartenOps.Update(new Order(command.Id)); return {Store}; }}",
        ["different operations per branch"] = $"{Handler} {{ if (command.Id == default) {{ return {Store}; }} return MartenOps.Delete<Order>(command.Id); }}",
        ["different document types per branch"] = $"{Handler} {{ if (command.Id == default) {{ return {Store}; }} return MartenOps.Store(new Invoice(command.Id)); }}",
        ["null in a branch"] = $"public static IMartenOp? Handle(PlaceOrder command) {{ if (command.Id == default) {{ return null; }} return {Store}; }}",
        ["stream start"] = $"public static (IMartenOp, IStartStream) Handle(PlaceOrder command) => ({Store}, MartenOps.StartStream<Order>(command.Id, new OrderPlaced(command.Id)));",
        ["aggregate workflow"] = $"[AggregateHandler] public static IMartenOp Handle(PlaceOrder command, Order order) => {Store};",
        ["session parameter"] = $"public static IMartenOp Handle(PlaceOrder command, Marten.IDocumentSession session) => {Store};",
        ["authored conversion"] = $"public static AuditOnly Handle(PlaceOrder command) => {Store}; {Converted}",
        ["authored conversion of a local"] = $"public static AuditOnly Handle(PlaceOrder command) {{ var store = {Store}; return store; }} {Converted}",
        ["authored conversion in a pair"] = $"public static (OrderAccepted, AuditOnly) Handle(PlaceOrder command) => (new(command.Id), {Store}); {Converted} public sealed record OrderAccepted(System.Guid Id);"
    };

    static readonly Dictionary<string, string> _endpoints = new()
    {
        ["operation before response"] = $"public static (IMartenOp, Wolverine.Http.CreationResponse) Post(PlaceOrder command) => ({Store}, new(\"/orders\"));",
        ["empty response with pair"] = $"[Wolverine.Http.EmptyResponse] public static (Wolverine.Http.CreationResponse, IMartenOp) Post(PlaceOrder command) => (new(\"/orders\"), {Store});",
        ["tenant overload"] = "public static IMartenOp Post(PlaceOrder command) => MartenOps.Store(new Order(command.Id), \"tenant\");"
    };

    public static TheoryData<string> HandlerCases => [.. _handlers.Keys];

    public static TheoryData<string> EndpointCases => [.. _endpoints.Keys];

    [Theory]
    [MemberData(nameof(HandlerCases))]
    void should_report_the_unproved_handler_without_emitting_it(string name) => ShouldReportOmission(Handlers(_handlers[name]));

    [Theory]
    [MemberData(nameof(EndpointCases))]
    void should_report_the_unproved_endpoint_without_emitting_it(string name) =>
        ShouldReportOmission(Endpoints($"[Wolverine.Http.WolverinePost(\"/orders\")] {_endpoints[name]}"));

    static void ShouldReportOmission(string source)
    {
        var project = StreamProject(source);
        CompilationErrors(project).ShouldBeEmpty();

        var integration = Analyze(new WolverineMartenScreenplayAdapter(), project);
        var wolverine = Analyze(new WolverineScreenplayAdapter(), project);

        integration.Facts.ShouldBeEmpty();
        integration.Diagnostics.Select(diagnostic => diagnostic.Code).ShouldEqual(["WOLVERINE0040"]);
        wolverine.Facts.ShouldBeEmpty();
    }
}
