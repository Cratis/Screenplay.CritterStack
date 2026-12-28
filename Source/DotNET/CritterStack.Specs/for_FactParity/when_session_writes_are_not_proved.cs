// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity;

public class when_session_writes_are_not_proved : given.a_session_write_application
{
    public static TheoryData<string, string> UnprovedUses => new()
    {
        { "A5 local", "var alias = session; " },
        { "A5 events", "var events = session.Events; " },
        { "A5 cast", "var alias = (IQuerySession)session; " },
        { "A5 as", "var alias = session as IQuerySession; " },
        { "A6 assignment", "session = null!; " },
        { "A6 ref", "Replace(ref session); " },
        { "A7 helper", "Use(session); " },
        { "A7 extension", "session.UseSession(); " },
        { "A11 tenant overload", "session.Events.Append(\"tenant\", command.Id, new OrderPlaced(command.Id)); " },
        { "A11 tenant access", "session.ForTenant(\"tenant\").Store(new Order(command.Id)); " },
        { "A15 mixed writes", "session.Events.Append(command.Id, 1L, new OrderPlaced(command.Id)); " },
        { "A15 conditional use", "if (session is null) { } " },
        { "A15 nested use", "Task.Run(() => Use(session)); " },
        { "E5 fetch", "await session.Events.FetchForWriting<Order>(command.Id); " }
    };

    public static TheoryData<string, string> UnprovedWrites => new()
    {
        { "A9 if", $"if (command.Id != default) {{ {Append} }}" },
        { "A9 switch", $"switch (command.Id) {{ default: {Append} break; }}" },
        { "A9 null propagation", Append.Replace("session.", "session?.", StringComparison.Ordinal) },
        { "A9 loop", $"foreach (var _ in new[] {{ 1 }}) {{ {Append} }}" },
        { "A9 try", $"try {{ {Append} }} finally {{ }}" },
        { "A9 using", $"using (var stream = new System.IO.MemoryStream()) {{ {Append} }}" },
        { "A9 lambda", $"await Task.Run(() => {{ {Append} }});" },
        { "A9 local function", $"void Write() {{ {Append} }} Write();" },
        { "A10 return", $"if (command.Id == default) return; {Append}" },
        { "A10 throw", $"if (command.Id == default) throw new System.Exception(); {Append}" },
        { "E1 expected version", "session.Events.Append(command.Id, 1L, new OrderPlaced(command.Id));" },
        { "E1 Type", "session.Events.StartStream(typeof(Order), command.Id, new OrderPlaced(command.Id));" },
        { "E1 enumerable", "session.Events.Append(command.Id, System.Linq.Enumerable.Repeat<object>(new OrderPlaced(command.Id), 1));" },
        { "E1 optimistic", "await session.Events.AppendOptimistic(command.Id, new OrderPlaced(command.Id));" },
        { "E1 exclusive", "await session.Events.AppendExclusive(command.Id, new OrderPlaced(command.Id));" },
        { "E2 interface", "System.IComparable value = \"event\"; session.Events.Append(command.Id, value);" },
        { "E2 boxed", "object value = new OrderPlaced(command.Id); session.Events.Append(command.Id, value);" },
        { "E2 array", "session.Events.Append(command.Id, new object[] { new OrderPlaced(command.Id) });" },
        { "E2 reassigned", "var value = new OrderPlaced(command.Id); value = new OrderPlaced(command.Id); session.Events.Append(command.Id, value);" },
        { "E2 escaped", "var value = new OrderPlaced(command.Id); Use(value); session.Events.Append(command.Id, value);" },
        { "E3 used result", $"var action = {Append} Use(action);" }
    };

    [Theory]
    [MemberData(nameof(UnprovedUses))]
    void should_refuse_the_whole_entry_point_for_an_unproved_use(string variant, string use) =>
        ShouldOmit(Independent(Application(EntryPoint(false, use + Append + ExplicitSave, members: Helpers))), variant);

    [Theory]
    [MemberData(nameof(UnprovedWrites))]
    void should_refuse_an_unproved_write(string variant, string write) =>
        ShouldOmit(Independent(Application(EntryPoint(false, write + ExplicitSave, members: Helpers))), variant);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    void should_refuse_payloads_from_another_assembly(bool image)
    {
        var external = External("public sealed record ExternalEvent(System.Guid Id);", image);
        ShouldOmit(Independent(Application(
            EntryPoint(true, "session.Events.Append(command.Id, new ExternalEvent(command.Id));" + ExplicitSave),
            references: [external])));
    }

    [Theory]
    [InlineData("class OrderHandler(Marten.IDocumentSession session)", "", "session")]
    [InlineData("class OrderHandler", "static Marten.IDocumentSession Session = null!;", "Session")]
    [InlineData("class OrderHandler", "Marten.IDocumentSession Session { get; } = null!;", "Session")]
    [InlineData("class OrderHandler : SessionBase", "", "Session")]
    void should_refuse_session_storage(string declaration, string members, string receiver) => ShouldOmit(Independent(Application(
        EntryPoint(
            true,
            Append.Replace("session.", $"{receiver}.", StringComparison.Ordinal) + ExplicitSave.Replace("session.", $"{receiver}.", StringComparison.Ordinal),
            parameters: "int unused",
            members: members,
            declaration: declaration,
            modifier: ""),
        declarations: "public class SessionBase { protected Marten.IDocumentSession Session { get; } = null!; }")));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    void should_refuse_a_helper_using_a_session_in_a_referenced_base_type(bool image)
    {
        var external = External(
            "public class SessionBase { protected Marten.IDocumentSession Session { get; } = null!; protected void Write() => Session.Delete<object>(default); }",
            image);
        ShouldOmit(Independent(Application(
            EntryPoint(false, "Write();" + Append + ExplicitSave, declaration: "class OrderHandler : SessionBase", modifier: ""),
            references: [external])));
    }

    [Fact]
    void should_refuse_a_followed_session_append() => ShouldOmit(Independent(Application(EntryPoint(
        false,
        "Write(command);" + ExplicitSave,
        members: "static Marten.IDocumentSession _other = null!; static void Write(PlaceOrder command) => _other.Events.Append(command.Id, new OrderPlaced(command.Id));"))));

    [Fact]
    void should_refuse_a_helper_using_a_session_field() => ShouldOmit(Independent(Application(EntryPoint(
        false,
        "Write(command);" + Append + ExplicitSave,
        members: "static Marten.IDocumentSession _other = null!; static void Write(PlaceOrder command) => _other.Store(new Order(command.Id));"))));

    [Fact]
    void should_refuse_an_authored_copy_of_the_session_contract() => ShouldOmit(Independent(Application(
        EntryPoint(false, Append + ExplicitSave, parameters: "global::Marten.IDocumentSession session"),
        additionalSource: "namespace Marten { public interface IDocumentSession : IDocumentOperations { System.Threading.Tasks.Task SaveChangesAsync(); } }")));

    [Fact]
    void should_refuse_a_derived_session_interface() => ShouldOmit(Independent(Application(
        EntryPoint(false, Append + ExplicitSave, parameters: "IApplicationSession session"),
        declarations: "public interface IApplicationSession : Marten.IDocumentSession;")));

    [Theory]
    [InlineData("static void Before(PlaceOrder command, Marten.IDocumentSession session) { }")]
    [InlineData("static Task Load(PlaceOrder command, Marten.IDocumentSession session) => session.SaveChangesAsync();")]
    [InlineData("static void Validate(PlaceOrder command, Marten.IDocumentSession session) => session.Store(new Order(command.Id));")]
    [InlineData("static Task After(PlaceOrder command, Marten.IDocumentSession session) => session.SaveChangesAsync();")]
    [InlineData("static Task Before(string unknown, Marten.IDocumentSession session) => session.SaveChangesAsync();")]
    [InlineData("static void Load(string unknown, Marten.IDocumentSession session) => session.Store(new Order(default));")]
    void should_refuse_session_using_stages(string stage) => ShouldOmit(Independent(Application(EntryPoint(
        false,
        Append + ExplicitSave,
        members: $"public {stage}"))));

    [Theory]
    [InlineData("")]
    [InlineData("if (command.Id != default) " + ExplicitSave)]
    [InlineData("session.SaveChangesAsync();")]
    [InlineData("await new System.Func<Task>(() => session.SaveChangesAsync())();")]
    void should_refuse_a_missing_or_unproved_save(string save) => ShouldOmit(Independent(Application(EntryPoint(false, Append + save))));

    [Fact]
    void should_refuse_a_save_before_the_last_write() => ShouldOmit(Independent(Application(EntryPoint(false, ExplicitSave + Append))));

    [Fact]
    void should_refuse_saving_a_different_session() => ShouldOmit(Independent(Application(EntryPoint(
        false,
        Append + "await other.SaveChangesAsync();",
        parameters: "Marten.IDocumentSession session, Marten.IDocumentSession other"))));

    [Fact]
    void should_refuse_a_non_default_store() => ShouldOmit(Independent(Application(
        EntryPoint(true, Store + ExplicitSave, attribute: "[MartenStore(typeof(INamedStore))]"),
        declarations: "public interface INamedStore : Marten.IDocumentStore;")));

    [Theory]
    [InlineData(false, Append)]
    [InlineData(true, Append)]
    [InlineData(true, Store)]
    void should_refuse_a_keyed_session(bool http, string write) => ShouldOmit(Independent(Application(EntryPoint(
        http,
        write + ExplicitSave,
        parameters: "[Microsoft.Extensions.DependencyInjection.FromKeyedServices(\"billing\")] Marten.IDocumentSession session"))));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    void should_refuse_a_store_specific_session(bool image)
    {
        var external = External("public interface INamedSession : Marten.IDocumentSession;", image);
        ShouldOmit(Independent(Application(
            EntryPoint(true, Store + ExplicitSave, parameters: "INamedSession session"),
            references: [external])));
    }

    [Theory]
    [InlineData("session.Store<object>(new Order(command.Id));")]
    [InlineData("session.StoreObjects(new[] { new Order(command.Id) });")]
    [InlineData("session.Store<Order>(System.Linq.Enumerable.Repeat(new Order(command.Id), 1));")]
    [InlineData("session.Store(new System.Collections.Generic.List<Order> { new Order(command.Id) });")]
    [InlineData("session.Store(new OrderSaga());")]
    void should_refuse_an_unproved_document_write(string write) => ShouldOmit(Independent(Application(
        EntryPoint(true, write + ExplicitSave),
        declarations: "public sealed class OrderSaga : Wolverine.Saga;")));

    [Fact]
    void should_leave_document_only_message_handlers_out() => ShouldOmit(Independent(Application(EntryPoint(false, Store + ExplicitSave))));

    [Theory]
    [InlineData("[AggregateHandler]", "Marten.IDocumentSession session")]
    [InlineData("", "Marten.IDocumentSession session, [WriteAggregate] Order order")]
    [InlineData("", "Marten.IDocumentSession session, IMessageBus bus")]
    void should_refuse_additional_workflows(string attribute, string parameters) => ShouldOmit(Independent(Application(
        EntryPoint(false, Append + ExplicitSave, parameters: parameters, attribute: attribute))));

    [Fact]
    void should_refuse_a_dcb_boundary() => ShouldOmit(Independent(Application(
        EntryPoint(false, Append + ExplicitSave, parameters: "Marten.IDocumentSession session, JasperFx.Events.Tags.IEventBoundary<Order> boundary"))));

    [Theory]
    [InlineData("Wolverine.Marten.Events", "new Wolverine.Marten.Events { new OrderPlaced(command.Id) }")]
    [InlineData("IMartenOp", "MartenOps.Store(new Order(command.Id))")]
    void should_refuse_additional_returned_consequences(string type, string value) => ShouldOmit(Independent(Application(EntryPoint(
        false,
        $"{Append}{ExplicitSave} return {value};",
        returns: $"async Task<{type}>"))));

    [Fact]
    void should_refuse_an_explicit_natural_key() => ShouldOmit(Independent(Application(
        EntryPoint(true, "session.Events.Append(command.Key, new OrderPlaced(command.Id));" + ExplicitSave),
        request: "System.Guid Id, [property: JasperFx.Events.Aggregation.NaturalKey] string Key")));

    [Fact]
    void should_refuse_an_inherited_natural_key() => ShouldOmit(Independent(Application(
        EntryPoint(true, "session.Events.Append(command.Key, new OrderPlaced(command.Id));" + ExplicitSave),
        request: "System.Guid Id",
        declarations: "public record KeyedRequest { [JasperFx.Events.Aggregation.NaturalKey] public string Key { get; } = string.Empty; }",
        requestBase: " : KeyedRequest")));

    [Fact]
    void should_refuse_a_natural_key_selected_by_the_route() => ShouldOmit(Independent(Application(
        EntryPoint(
            true,
            "session.Events.StartStream<NaturalKeyOrder>(key, new OrderPlaced(command.Id));" + ExplicitSave,
            parameters: "string key, Marten.IDocumentSession session")
            .Replace("/orders", "/orders/{key}", StringComparison.Ordinal),
        declarations: "public sealed record NaturalKeyOrder([property: JasperFx.Events.Aggregation.NaturalKey] string Key);")));

    [Fact]
    void should_refuse_a_handler_helper_using_an_injected_bus() => ShouldOmit(Independent(Application(EntryPoint(
        false,
        Append + ExplicitSave + "Notify(command);",
        members: "void Notify(PlaceOrder command) => _ = bus.PublishAsync(command);",
        declaration: "class OrderHandler(IMessageBus bus)",
        modifier: ""))));

    [Fact]
    void should_refuse_a_middleware_stage_helper_using_a_bus_field() => ShouldOmit(Independent(Application(
        EntryPoint(true, Store + ExplicitSave, attribute: "[Middleware(typeof(Audit))]"),
        declarations: """
            public static class Audit
            {
                static IMessageBus _bus = null!;
                public static void Before(PlaceOrder command) => Notify(command);
                static void Notify(PlaceOrder command) => _ = _bus.PublishAsync(command);
            }
            """)));

    const string Helpers = """
        static void Use(object value) { }
        static void Replace(ref Marten.IDocumentSession value) => value = null!;
        """;

    static void ShouldOmit(GeneratedScreenplayDefinition result, string variant = "")
    {
        CommandNames(result).ShouldBeEmpty();
        (variant, DiagnosticJson(result, "WOLVERINE0040")).ShouldNotEqual((variant, "[]"));
    }
}
