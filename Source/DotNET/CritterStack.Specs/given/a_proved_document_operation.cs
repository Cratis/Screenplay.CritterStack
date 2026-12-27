// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.given;

/// <summary>Handlers and endpoints that return one operation on an authored document.</summary>
public abstract class a_proved_document_operation : a_stream_start_application
{
    const string Handler = "public static IMartenOp Handle(PlaceOrder command)";
    const string Store = "MartenOps.Store(new Order(command.Id))";

    static readonly Dictionary<string, (string Members, RelationshipKind Kind, bool Collection, string[] Cascades)> _cases = new()
    {
        ["store"] = ($"{Handler} => {Store};", RelationshipKind.Stores, false, []),
        ["insert"] = ($"{Handler} => MartenOps.Insert(new Order(command.Id));", RelationshipKind.Stores, false, []),
        ["update"] = ($"{Handler} => MartenOps.Update(new Order(command.Id));", RelationshipKind.Updates, false, []),
        ["delete document"] = ($"{Handler} => MartenOps.Delete(new Order(command.Id));", RelationshipKind.Deletes, false, []),
        ["delete by id"] = ($"{Handler} => MartenOps.Delete<Order>(command.Id);", RelationshipKind.Deletes, false, []),
        ["store many"] = (
            "public static StoreManyDocs<Order> Handle(PlaceOrder command) { Order[] documents = [new(command.Id)]; return MartenOps.StoreMany(documents); }",
            RelationshipKind.Stores,
            true,
            []),
        ["local"] = ($"{Handler} {{ var operation = {Store}; return operation; }}", RelationshipKind.Stores, false, []),
        ["cascade"] = (
            $"public static (IMartenOp, NotifyCustomer) Handle(PlaceOrder command) => ({Store}, new NotifyCustomer(command.Id));",
            RelationshipKind.Stores,
            false,
            ["NotifyCustomer"])
    };

    static readonly Dictionary<string, (string Members, RelationshipKind Kind)> _endpoints = new()
    {
        ["post with response"] = ("""
            [Wolverine.Http.WolverinePost("/orders")]
            public static (Wolverine.Http.CreationResponse, IMartenOp) Post(PlaceOrder command) =>
                (new("/orders"), MartenOps.Store(new Order(command.Id)));
            """, RelationshipKind.Stores),
        ["put with operation alone"] = ("""
            [Wolverine.Http.WolverinePut("/orders")]
            public static IMartenOp Put(PlaceOrder command) => MartenOps.Update(new Order(command.Id));
            """, RelationshipKind.Updates),
        ["delete with route only"] = ("""
            [Wolverine.Http.WolverineDelete("/orders/{id}")]
            public static IMartenOp Delete(System.Guid id) => MartenOps.Delete<Order>(id);
            """, RelationshipKind.Deletes),
        ["delete with request body"] = ("""
            [Wolverine.Http.WolverineDelete("/orders/{id}")]
            public static IMartenOp Delete(PlaceOrder command, System.Guid id) => MartenOps.Delete<Order>(id);
            """, RelationshipKind.Deletes)
    };

    public static TheoryData<string> Cases => [.. _cases.Keys];

    public static TheoryData<string> EndpointCases => [.. _endpoints.Keys];

    protected static (string Members, RelationshipKind Kind, bool Collection, string[] Cascades) Case(string name) => _cases[name];

    protected static (string Members, RelationshipKind Kind) EndpointCase(string name) => _endpoints[name];
}
