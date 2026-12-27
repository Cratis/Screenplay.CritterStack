// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.given;

namespace Cratis.CritterStack.Screenplay.for_WolverineMartenScreenplayAdapter;

public class when_a_stream_start_is_not_proved : a_stream_start_application
{
    const string Placed = "new OrderPlaced(command.Id)";
    const string Start = $"MartenOps.StartStream<Order>(command.Id, {Placed})";
    const string Signature = "public static IStartStream Handle(PlaceOrder command)";
    const string Operation = "public static IMartenOp Handle(PlaceOrder command)";

    static readonly Dictionary<string, string> _cases = new()
    {
        ["tenant overload with a guid id"] = $"{Signature} => MartenOps.StartStream<Order>(command.Id, \"a\", {Placed});",
        ["tenant overload with a string key"] = $"{Signature} => MartenOps.StartStream<Order>(\"order\", \"a\", {Placed});",
        ["no aggregate type"] = $"{Operation} => MartenOps.StartStream(command.Id, {Placed});",
        ["events added with With"] = $"{Signature} => {Start}.With(new OrderConfirmed(command.Id));",
        ["tenant set with ForTenant"] = $"{Operation} => {Start}.ForTenant(\"a\");",
        ["events from an array variable"] = $"{Signature} {{ object[] events = [{Placed}]; return MartenOps.StartStream<Order>(command.Id, events); }}",
        ["events passed as an array"] = $"{Signature} => MartenOps.StartStream<Order>(command.Id, new object[] {{ {Placed} }});",
        ["event from a helper"] = $"{Signature} => MartenOps.StartStream<Order>(command.Id, Make(command)); static OrderPlaced Make(PlaceOrder command) => {Placed};",
        ["no events"] = $"{Signature} => MartenOps.StartStream<Order>(command.Id);",
        ["event wrapper"] = $"{Signature} => MartenOps.StartStream<Order>(command.Id, new WrappedOrderPlaced(command.Id));",
        ["null on one path"] = $"public static IStartStream? Handle(PlaceOrder command) => command.Id == default ? null : {Start};",
        ["null returned on one path"] = $"public static IStartStream? Handle(PlaceOrder command) {{ if (command.Id == default) {{ return null; }} return {Start}; }}",
        ["different aggregates on two paths"] =
            $"{Signature} {{ if (command.Id == default) {{ return {Start}; }} return MartenOps.StartStream<Invoice>(command.Id, {Placed}); }}",
        ["two stream starts"] = $"public static (IStartStream, IStartStream) Handle(PlaceOrder command) => ({Start}, {Start});",
        ["beside a returned document store"] = $"public static (IStartStream, IMartenOp) Handle(PlaceOrder command) => ({Start}, MartenOps.Store(new Order(command.Id)));",
        ["operation from a helper"] = $"{Signature} => Make(command); static IStartStream Make(PlaceOrder command) => {Start};",
        ["second operation not returned"] = $"{Signature} {{ MartenOps.Store(new Order(command.Id)); return {Start}; }}",
        ["second operation constructed"] = $"{Signature} {{ var other = new StartStream<Order>(); return {Start}; }}",
        ["custom operation"] = "public static OrderOp Handle(PlaceOrder command) => new(); public sealed class OrderOp : IMartenOp;",
        ["collection of operations"] = $"public static System.Collections.Generic.IEnumerable<IMartenOp> Handle(PlaceOrder command) => [{Start}];",
        ["array of operations"] = $"public static IMartenOp[] Handle(PlaceOrder command) => [{Start}];",
        ["aggregate handler"] = $"[AggregateHandler] public static IStartStream Handle(PlaceOrder command, Order order) => {Start};",
        ["document session parameter"] = $"public static IStartStream Handle(PlaceOrder command, Marten.IDocumentSession session) => {Start};",
        ["unread outgoing messages"] =
            $"public static (IStartStream, OutgoingMessages) Handle(PlaceOrder command) {{ var messages = new OutgoingMessages(); Fill(messages); return ({Start}, messages); }} static void Fill(OutgoingMessages messages) {{ }}",
        ["partial method"] = $"public static partial IStartStream Handle(PlaceOrder command); public static partial IStartStream Handle(PlaceOrder command) => {Start};",
        ["store"] = $"{Operation} => MartenOps.Store(new Order(command.Id));",
        ["insert"] = $"{Operation} => MartenOps.Insert(new Order(command.Id));",
        ["update"] = $"{Operation} => MartenOps.Update(new Order(command.Id));",
        ["delete"] = $"{Operation} => MartenOps.Delete(new Order(command.Id));",
        ["store many"] = $"{Operation} => MartenOps.StoreMany(new Order(command.Id));",
        ["append"] = $"{Operation} => MartenOps.Append(command.Id, {Placed});",
        ["archive stream"] = $"{Operation} => MartenOps.ArchiveStream(command.Id);",
        ["event local passed to a method"] =
            $"{Signature} {{ var placed = {Placed}; Keep(placed); return MartenOps.StartStream<Order>(command.Id, placed); }} static void Keep(object value) {{ }}",
        ["event local captured in a lambda"] =
            $"{Signature} {{ var placed = {Placed}; System.Func<object> read = () => placed; return MartenOps.StartStream<Order>(command.Id, placed); }}",
        ["event local written by deconstruction"] =
            $"{Signature} {{ var placed = {Placed}; (placed, _) = (new OrderPlaced(command.Id), 1); return MartenOps.StartStream<Order>(command.Id, placed); }}",
        ["event local property written"] =
            $"{Signature} {{ var placed = {Placed}; placed.Note = \"a\"; return MartenOps.StartStream<Order>(command.Id, placed); }}",
        ["event local property written by deconstruction"] =
            $"{Signature} {{ var placed = {Placed}; (placed.Note, _) = (\"a\", 1); return MartenOps.StartStream<Order>(command.Id, placed); }}",
        ["event local aliased by a pattern"] =
            $"{Signature} {{ var placed = {Placed}; if (placed is {{ }} alias) {{ }} return MartenOps.StartStream<Order>(command.Id, placed); }}",
        ["event local reassigned"] =
            $"{Signature} {{ var placed = {Placed}; placed = new OrderPlaced(command.Id); return MartenOps.StartStream<Order>(command.Id, placed); }}",
        ["event local converted from another type"] =
            $"{Signature} {{ OrderPlaced placed = new OrderDraft(command.Id); return MartenOps.StartStream<Order>(command.Id, placed); }} public sealed record OrderDraft(System.Guid Id) {{ public static implicit operator OrderPlaced(OrderDraft draft) => new(draft.Id); }}",
        ["operation local converted to another type"] =
            $"public static StartStream<Order> Handle(PlaceOrder command) {{ Replacement start = {Start}; return start; }} public sealed record Replacement(System.Guid Id) {{ public static implicit operator Replacement(StartStream<Order> start) => new(System.Guid.Empty); public static implicit operator StartStream<Order>(Replacement start) => MartenOps.StartStream<Order>(start.Id, new OrderConfirmed(start.Id)); }}",
        ["operation local passed to a method"] =
            $"{Signature} {{ var start = {Start}; Keep(start); return start; }} static void Keep(object value) {{ }}",
        ["operation local changed"] =
            $"{Signature} {{ var start = {Start}; start.With(new OrderConfirmed(command.Id)); return start; }}",
        ["operation local reassigned"] =
            $"{Signature} {{ var start = {Start}; start = {Start}; return start; }}"
    };

    const string EndpointResponse = "Wolverine.Http.CreationResponse";
    const string Response = "new(\"/orders\")";

    static readonly Dictionary<string, (string Type, string Return, string Attributes)> _endpoints = new()
    {
        ["first"] = ($"(IStartStream, {EndpointResponse})", $"({Start}, {Response})", ""),
        ["only"] = ("IStartStream", Start, ""),
        ["empty response"] = ($"({EndpointResponse}, IStartStream)", $"({Response}, {Start})", "[Wolverine.Http.EmptyResponse]"),
        ["unproved events"] = ($"({EndpointResponse}, IStartStream)", $"({Response}, MartenOps.StartStream<Order>(command.Id))", ""),
        ["beside a document operation"] = ($"({EndpointResponse}, IStartStream, IMartenOp)",
            $"({Response}, {Start}, MartenOps.Store(new Order(command.Id)))", ""),
        ["before a message"] = ($"({EndpointResponse}, IStartStream, NotifyCustomer)",
            $"({Response}, {Start}, new NotifyCustomer(command.Id))", ""),
        ["after a message"] = ($"({EndpointResponse}, NotifyCustomer, IStartStream)",
            $"({Response}, new NotifyCustomer(command.Id), {Start})", ""),
        ["side effects in the response position"] = ("(System.Collections.Generic.List<ISideEffect>, IStartStream)",
            $"(new System.Collections.Generic.List<ISideEffect>(), {Start})", "")
    };

    public static TheoryData<string> Cases => [.. _cases.Keys];

    public static TheoryData<string> EndpointCases => [.. _endpoints.Keys];

    [Theory]
    [MemberData(nameof(Cases))]
    void should_report_the_handler_and_emit_nothing(string name)
    {
        var project = StreamProject(Handlers(_cases[name]));
        CompilationErrors(project).ShouldBeEmpty();

        var result = Analyze(new WolverineMartenScreenplayAdapter(), project);

        result.Diagnostics.Select(diagnostic => diagnostic.Code).ShouldEqual(["WOLVERINE0040"]);
        result.Facts.ShouldBeEmpty();
    }

    [Theory]
    [MemberData(nameof(Cases))]
    void should_not_be_emitted_by_the_wolverine_adapter(string name)
    {
        var result = Analyze(new WolverineScreenplayAdapter(), StreamProject(Handlers(_cases[name])));

        result.Facts.ShouldBeEmpty();
    }

    [Theory]
    [MemberData(nameof(EndpointCases))]
    void should_report_the_endpoint_and_emit_nothing(string name)
    {
        var (type, value, attributes) = _endpoints[name];
        var project = StreamProject(Endpoints($"""
            [Wolverine.Http.WolverinePost("/orders")]
            {attributes}
            public static {type} Post(PlaceOrder command) => {value};
            """));
        CompilationErrors(project).ShouldBeEmpty();

        var result = Analyze(new WolverineMartenScreenplayAdapter(), project);

        result.Diagnostics.Select(diagnostic => diagnostic.Code).ShouldEqual(["WOLVERINE0040"]);
        result.Facts.ShouldBeEmpty();
    }
}
