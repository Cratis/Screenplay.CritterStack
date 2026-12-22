// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity;

public class when_native_entry_points_pass_marten_state_to_unfollowed_code : given.a_native_saga_comparison
{
    const string Helpers = """
        public static class Helpers
        {
            public static readonly Marten.IDocumentSession Session = null!;
            public static Marten.IDocumentSession Current { get; set; } = null!;
            public sealed class Context { public Marten.IDocumentSession Session { get; set; } = null!; }
            public static void Run(Context context) { }
            public static void UseSessions(Marten.IDocumentSession[] sessions) { }
            public static void Defer(System.Func<Marten.IDocumentSession> getSession) { }
            public static void ArchiveCurrent(System.Guid id) => Current.Events.ArchiveStream(id);
            public static void Archive(Marten.IDocumentSession session, System.Guid id) => session.Events.ArchiveStream(id);
            public static void Use<T>(T value) { }
            public static void Invoke(System.Action<System.Guid> action) { }
            public static void ArchiveOrder(this Marten.IDocumentSession session, System.Guid id) => session.Events.ArchiveStream(id);
        }
        """;

    [Theory]
    [InlineData("Helpers.Archive(session, command.Id);")]
    [InlineData("Helpers.Use((object)session.Events);")]
    [InlineData("Helpers.Invoke(Helpers.Session.Events.ArchiveStream);")]
    [InlineData("var events = session.Events; System.Action<System.Guid> archive = events.ArchiveStream; Helpers.Use(archive);")]
    [InlineData("session.ArchiveOrder(command.Id);")]
    [InlineData("Helpers.Run(new Helpers.Context { Session = session });")]
    [InlineData("Helpers.Use(new[] { session });")]
    [InlineData("Helpers.UseSessions([session]);")]
    [InlineData("Helpers.Use(new { session });")]
    [InlineData("Helpers.Defer(() => session);")]
    [InlineData("Helpers.Current = session; Helpers.ArchiveCurrent(command.Id);")]
    void should_omit_handler_and_post_endpoint_instead_of_emitting_partial_facts(string call)
    {
        CompareWithMarten(Application(call, "return new(command.Id);", "Closed"));

        Omissions.Select(_ => _.Subject).Distinct().Count().ShouldEqual(2);
        Native.Facts.ShouldBeEmpty();
        Commands(Expected).Select(_ => _.Name).ShouldContainOnly("Close");
    }

    [Fact]
    void should_omit_document_delete_commands_if_the_session_also_escapes()
    {
        CompareWithMarten(Application("session.Delete<Closed>(command.Id); Helpers.Archive(session, command.Id);", "", "void"));

        Omissions.Select(_ => _.Subject).Distinct().Count().ShouldEqual(2);
        Native.Facts.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("session.Delete<Closed>(command.Id); Helpers.Use(command.Id);")]
    [InlineData("System.ArgumentNullException.ThrowIfNull(session); session.Delete<Closed>(command.Id);")]
    [InlineData("Helpers.Use(nameof(session)); session.Delete<Closed>(command.Id);")]
    [InlineData("Marten.IDocumentSession alias = session; alias.Delete<Closed>(command.Id);")]
    void should_still_emit_proved_document_delete_commands(string call)
    {
        CompareWithMarten(Application(call, "", "void"));

        Omissions.ShouldBeEmpty();
        Commands(Public).Select(_ => _.Name).ShouldContainOnly("Close");
        NativeRelationships(RelationshipKind.Deletes).Count().ShouldEqual(2);
    }

    [Fact]
    void should_omit_a_saga_role_whose_session_escapes()
    {
        Compare($$"""
            {{MartenFramework}}
            {{SagaFramework}}
            namespace FactParity
            {
                public sealed record Close(System.Guid OrderSagaId);
                public sealed record Closed(System.Guid Id);
                public sealed class OrderSaga : Wolverine.Saga
                {
                    public System.Guid Id { get; set; }
                    public Closed Handle(Close command, Marten.IDocumentSession session)
                    {
                        Helpers.Archive(session, command.OrderSagaId);
                        return new(command.OrderSagaId);
                    }
                }
                {{Helpers}}
            }
            """);

        Omissions.Count().ShouldEqual(1);
        NativeRelationships(RelationshipKind.Handles).ShouldBeEmpty();
        NativeRelationships(RelationshipKind.Cascades).ShouldBeEmpty();
        Native.Facts.OfType<ArtifactDeclarationFact>().Select(_ => _.Definition.Name).ShouldContainOnly("OrderSaga");
    }

    [Theory]
    [InlineData("void", "Helpers.Archive(session, command.Id)")]
    [InlineData("WriteFile", "new WriteFile()")]
    void should_omit_the_handler_when_a_compound_stage_has_an_unproved_effect(string returnType, string effect)
    {
        Compare($$"""
            {{MartenFramework}}
            namespace Wolverine { public interface ISideEffect; }
            namespace FactParity
            {
                public sealed record Close(System.Guid Id);
                public sealed record Closed(System.Guid Id);
                public sealed class WriteFile : Wolverine.ISideEffect;
                public static class CloseHandler
                {
                    public static Closed Handle(Close command) => new(command.Id);
                    public static {{returnType}} After(Close command, Marten.IDocumentSession session) => {{effect}};
                }
                {{Helpers}}
            }
            """);

        Omissions.Count().ShouldEqual(1);
        Native.Facts.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("(Marten.IDocumentSession session)", "", "Archive(command.Id);", "")]
    [InlineData("", "readonly Marten.IDocumentSession session = null!;", "Archive(command.Id);", "")]
    [InlineData("", "readonly Marten.IDocumentSession session = null!;", "Helpers.Invoke(Archive);", "")]
    [InlineData("(Marten.IDocumentSession session)", "", "", "public void After(Close command) => Archive(command.Id);")]
    void should_omit_a_handler_with_an_unfollowed_helper_on_its_session_holding_type(
        string constructor,
        string members,
        string call,
        string stage)
    {
        CompareWithMarten($$"""
            namespace FactParity
            {
                public sealed record Close(System.Guid Id);
                public sealed record Closed(System.Guid Id);
                public sealed class CloseHandler{{constructor}}
                {
                    {{members}}
                    public Closed Handle(Close command)
                    {
                        {{call}}
                        return new(command.Id);
                    }
                    {{stage}}
                    void Archive(System.Guid id) => session.Events.ArchiveStream(id);
                }
                {{Helpers}}
            }
            """);

        Omissions.Count().ShouldEqual(1);
        Native.Facts.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Archiver Archiver => new(session);", "Archiver.Archive(command.Id);")]
    [InlineData("Archiver this[System.Guid id] => new(session);", "this[command.Id].Archive(command.Id);")]
    [InlineData("readonly Marten.IDocumentSession Session = session;", "Helpers.Use(this);")]
    [InlineData("readonly Marten.IDocumentSession Session = session;", "var owner = this; Helpers.Use(owner);")]
    [InlineData("readonly Marten.IDocumentSession Session = session;", "Helpers.Use<System.Func<CloseHandler>>(() => this);")]
    [InlineData("readonly System.Action<System.Guid> Archive = id => session.Events.ArchiveStream(id);", "Archive(command.Id);")]
    [InlineData("System.Action<System.Guid> Archive { get; } = id => session.Events.ArchiveStream(id);", "Helpers.Invoke(Archive);")]
    void should_omit_a_handler_with_unfollowed_access_to_its_session_holding_instance(string members, string call)
    {
        CompareWithMarten(InstanceHandler(members, call));

        Omissions.Count().ShouldEqual(1);
        Native.Facts.ShouldBeEmpty();
    }

    [Fact]
    void should_emit_a_handler_that_reads_an_auto_property_on_its_session_holding_instance()
    {
        CompareWithMarten(InstanceHandler(
            "readonly Marten.IDocumentSession Session = session; int Status { get; } = 1;",
            "Helpers.Use(this.Status);"));

        Omissions.ShouldBeEmpty();
        NativeRelationships(RelationshipKind.Cascades).Count().ShouldEqual(1);
    }

    [Theory]
    [InlineData("", "")]
    [InlineData("readonly Marten.IDocumentSession session = null!;", "static")]
    void should_emit_handlers_with_helpers_that_have_no_session_access(string field, string modifier)
    {
        CompareWithMarten($$"""
            namespace FactParity
            {
                public sealed record Close(System.Guid Id);
                public sealed record Closed(System.Guid Id);
                public sealed class CloseHandler
                {
                    {{field}}
                    public Closed Handle(Close command) => Complete(command);
                    {{modifier}} Closed Complete(Close command) => new(command.Id);
                }
            }
            """);

        Omissions.ShouldBeEmpty();
        NativeRelationships(RelationshipKind.Cascades).Count().ShouldEqual(1);
    }

    [Fact]
    void should_omit_a_saga_role_with_an_unrepresented_compiled_query()
    {
        Compare($$"""
            {{SagaFramework}}
            namespace Marten.Linq
            {
                public interface ICompiledQuery<TDoc, TOut>
                {
                    System.Linq.Expressions.Expression<System.Func<System.Linq.IQueryable<TDoc>, TOut>> QueryIs();
                }
            }
            namespace Marten
            {
                public interface IQuerySession
                {
                    System.Threading.Tasks.Task<TOut> QueryAsync<TDoc, TOut>(Marten.Linq.ICompiledQuery<TDoc, TOut> query);
                }
            }
            namespace FactParity
            {
                public sealed record Close(System.Guid OrderSagaId);
                public sealed record Closed(System.Guid Id);
                public sealed class ClosedById : Marten.Linq.ICompiledQuery<Closed, Closed>
                {
                    public System.Linq.Expressions.Expression<System.Func<System.Linq.IQueryable<Closed>, Closed>> QueryIs() =>
                        query => System.Linq.Queryable.First(query);
                }
                public sealed class OrderSaga : Wolverine.Saga
                {
                    public System.Guid Id { get; set; }
                    public async System.Threading.Tasks.Task<Closed> Handle(Close command, Marten.IQuerySession session) =>
                        await session.QueryAsync(new ClosedById());
                }
            }
            """);

        Omissions.Count().ShouldEqual(1);
        NativeRelationships(RelationshipKind.Handles).ShouldBeEmpty();
        NativeRelationships(RelationshipKind.Cascades).ShouldBeEmpty();
        Native.Facts.OfType<ArtifactDeclarationFact>().Select(_ => _.Definition.Name).ShouldContainOnly("OrderSaga");
    }

    static string InstanceHandler(string members, string call) => $$"""
        namespace FactParity
        {
            public sealed record Close(System.Guid Id);
            public sealed record Closed(System.Guid Id);
            sealed class Archiver(Marten.IDocumentSession session)
            {
                public void Archive(System.Guid id) => session.Events.ArchiveStream(id);
            }
            public sealed class CloseHandler(Marten.IDocumentSession session)
            {
                {{members}}
                public Closed Handle(Close command)
                {
                    {{call}}
                    return new(command.Id);
                }
            }
            {{Helpers}}
        }
        """;

    static string Application(string call, string returned, string type) => $$"""
        namespace FactParity
        {
            public sealed record Close(System.Guid Id);
            public sealed record Closed(System.Guid Id);
            public static class CloseHandler
            {
                public static {{type}} Handle(Close command, Marten.IDocumentSession session)
                {
                    {{call}}
                    {{returned}}
                }
            }
            public static class Endpoint
            {
                [Wolverine.Http.WolverinePost("/close")]
                public static {{type}} Post(Close command, Marten.IDocumentSession session)
                {
                    {{call}}
                    {{returned}}
                }
            }
            {{Helpers}}
        }
        """;
}
