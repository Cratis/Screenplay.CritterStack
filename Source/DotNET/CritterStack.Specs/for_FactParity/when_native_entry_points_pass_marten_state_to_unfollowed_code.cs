// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity;

public class when_native_entry_points_pass_marten_state_to_unfollowed_code : given.a_native_saga_comparison
{
    const string Helpers = """
        public static class Helpers
        {
            public static readonly Marten.IDocumentSession Session = null!;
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

    [Fact]
    void should_still_emit_proved_document_delete_commands()
    {
        CompareWithMarten(Application("session.Delete<Closed>(command.Id); Helpers.Use(command.Id);", "", "void"));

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
