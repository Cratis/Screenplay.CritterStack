// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity;

public class when_session_writing_endpoints_run_with_the_integration_adapter : given.a_session_write_application
{
    const string Insert = "session.Insert(new Order(command.Id));";
    const string Update = "session.Update(new Order(command.Id));";

    public static TheoryData<string, string, string, string, bool> Cases => new()
    {
        { Start, ExplicitSave, "", "System.Guid Id", true },
        { Append, ExplicitSave, "", "System.Guid Id", true },
        { Store, ExplicitSave, "", "System.Guid Id", false },
        { Insert, ExplicitSave, "", "System.Guid Id", false },
        { Update, ExplicitSave, "", "System.Guid Id", false },
        { Start, "", Policy, "System.Guid Id", true },
        { Append, "", Policy, "System.Guid Id", true },
        { Store, "", Policy, "System.Guid Id", false },
        { Insert, "", Policy, "System.Guid Id", false },
        { Update, "", Policy, "System.Guid Id", false },
        { Append, "", PolicyWithIdempotency, "System.Guid Id", true },
        { Append, ExplicitSave, "", "OrderId Id", true }
    };

    [Theory]
    [MemberData(nameof(Cases))]
    void should_emit_the_combined_command_and_productions(string write, string save, string policy, string request, bool emitsEvent)
    {
        var project = Application(EntryPoint(true, write + save), Host(policy), request);
        var result = Independent(project);
        var combined = Combined(project);
        CommandNames(combined).ShouldEqual(["PlaceOrder"]);
        CommandNames(result).ShouldEqual(CommandNames(combined));
        ProducedEvents(result).ShouldEqual(emitsEvent ? ["OrderPlaced"] : []);
        ProductionJson(result).ShouldEqual(ProductionJson(combined));
        DiagnosticJson(result, "WOLVERINE0040").ShouldEqual("[]");
    }

    [Theory]
    [InlineData(Store, RelationshipKind.Stores)]
    [InlineData(Insert, RelationshipKind.Stores)]
    [InlineData(Update, RelationshipKind.Updates)]
    void should_preserve_the_marten_relationship(string write, RelationshipKind kind) => Independent(Application(EntryPoint(true, write + ExplicitSave)))
        .Graph.Relationships.SelectMany(relationship => relationship.Definitions).Count(definition => definition.Key.Kind == kind).ShouldEqual(1);
}
