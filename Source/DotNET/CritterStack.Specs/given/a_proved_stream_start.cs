// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.given;

/// <summary>Handlers whose complete stream start can be read from source.</summary>
public abstract class a_proved_stream_start : a_stream_start_application
{
    const string Placed = "new OrderPlaced(command.Id)";
    const string Confirmed = "new OrderConfirmed(command.Id)";
    const string Guid = $"MartenOps.StartStream<Order>(command.Id, {Placed})";

    static readonly Dictionary<string, (string Members, string[] Events, string[] Cascaded)> _cases = new()
    {
        ["guid id"] = ($"public static IStartStream Handle(PlaceOrder command) => {Guid};", ["OrderPlaced"], []),
        ["generated id"] = ($"public static IStartStream Handle(PlaceOrder command) => MartenOps.StartStream<Order>({Placed});", ["OrderPlaced"], []),
        ["string key"] = ($"public static IStartStream Handle(PlaceOrder command) => MartenOps.StartStream<Order>(\"order\", {Placed});", ["OrderPlaced"], []),
        ["concrete type"] = ($"public static StartStream<Order> Handle(PlaceOrder command) => {Guid};", ["OrderPlaced"], []),
        ["declared as IMartenOp"] = ($"public static IMartenOp Handle(PlaceOrder command) => {Guid};", ["OrderPlaced"], []),
        ["local event and local operation"] = (
            $"public static IStartStream Handle(PlaceOrder command) {{ var placed = {Placed}; var start = MartenOps.StartStream<Order>(placed.Id, placed); return start; }}",
            ["OrderPlaced"],
            []),
        ["local event with a declared type"] = (
            $"public static IStartStream Handle(PlaceOrder command) {{ OrderPlaced placed = {Placed}; return MartenOps.StartStream<Order>(command.Id, placed); }}",
            ["OrderPlaced"],
            []),
        ["local event read beside the operation"] = (
            $"public static (IStartStream, NotifyCustomer) Handle(PlaceOrder command) {{ var placed = {Placed}; return (MartenOps.StartStream<Order>(placed), new NotifyCustomer(placed.Id)); }}",
            ["OrderPlaced"],
            ["NotifyCustomer"]),
        ["two events"] = ($"public static IStartStream Handle(PlaceOrder command) => MartenOps.StartStream<Order>(command.Id, {Placed}, {Confirmed});", ["OrderConfirmed", "OrderPlaced"], []),
        ["two returns for the same aggregate"] = (
            $"public static IStartStream Handle(PlaceOrder command) {{ if (command.Id == default) {{ return {Guid}; }} return MartenOps.StartStream<Order>(command.Id, {Confirmed}); }}",
            ["OrderConfirmed", "OrderPlaced"],
            []),
        ["async"] = ($"public static async Task<IStartStream> Handle(PlaceOrder command) {{ await Task.CompletedTask; return {Guid}; }}", ["OrderPlaced"], []),
        ["with a message"] = (
            $"public static (IStartStream, NotifyCustomer) Handle(PlaceOrder command) => ({Guid}, new NotifyCustomer(command.Id));",
            ["OrderPlaced"],
            ["NotifyCustomer"]),
        ["with outgoing messages"] = (
            $"public static (IStartStream, OutgoingMessages) Handle(PlaceOrder command) => ({Guid}, [new NotifyCustomer(command.Id)]);",
            ["OrderPlaced"],
            ["NotifyCustomer"])
    };

    public static TheoryData<string> Cases => [.. _cases.Keys];

    protected static (string Members, string[] Events, string[] Cascaded) Case(string name) => _cases[name];
}
