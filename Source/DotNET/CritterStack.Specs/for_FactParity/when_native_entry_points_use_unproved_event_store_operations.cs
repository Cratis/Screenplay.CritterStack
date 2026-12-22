// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity;

public class when_native_entry_points_use_unproved_event_store_operations : given.a_native_saga_comparison
{
    [Theory]
    [InlineData("session.Events.ArchiveStream(command.Id);")]
    [InlineData("await session.Events.AppendExclusive(command.Id, new Closed(command.Id));")]
    [InlineData("session.Events.Append(command.Id, new Closed(command.Id));")]
    [InlineData("session.Events.StartStream(command.Id, new Closed(command.Id));")]
    [InlineData("session.HardDelete<Closed>(command.Id);")]
    void should_omit_handlers_and_post_endpoints_without_partial_effects(string write)
    {
        Compare($$"""
            {{MartenFramework}}
            namespace FactParity
            {
                public sealed record Close(System.Guid Id);
                public sealed record Closed(System.Guid Id);
                public sealed record Notify(System.Guid Id);
                public static class SilentHandler
                {
                    public static async System.Threading.Tasks.Task Handle(Close command, Marten.IDocumentSession session)
                    {
                        {{write}}
                    }
                }
                public static class CascadingHandler
                {
                    public static async System.Threading.Tasks.Task<Notify> Handle(Close command, Marten.IDocumentSession session)
                    {
                        {{write}}
                        return new(command.Id);
                    }
                }
                public static class Endpoint
                {
                    [Wolverine.Http.WolverinePost("/close")]
                    public static async System.Threading.Tasks.Task Post(Close command, Marten.IDocumentSession session)
                    {
                        {{write}}
                    }
                }
            }
            """);

        Native.Diagnostics.Where(_ => _.Code == "WOLVERINE0033").Select(_ => _.Subject).Distinct().Count().ShouldEqual(3);
        Native.Facts.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("LoadAsync")]
    [InlineData("FetchLatest")]
    void should_emit_a_post_endpoint_that_only_reads_the_event_store(string read)
    {
        Compare($$"""
            {{MartenFramework}}
            namespace FactParity
            {
                public sealed record Inspect(System.Guid Id);
                public sealed record Closed(System.Guid Id);
                public static class Endpoint
                {
                    [Wolverine.Http.WolverinePost("/inspect")]
                    public static async System.Threading.Tasks.Task Post(Inspect command, Marten.IDocumentSession session) =>
                        _ = await session.Events.{{read}}<Closed>(command.Id);
                }
            }
            """);

        Commands(Public).Select(_ => _.Name).ShouldContainOnly("Inspect");
        Native.Diagnostics.ShouldNotContain(_ => _.Code == "WOLVERINE0033");
    }

    [Fact]
    void should_omit_an_entry_point_with_an_unproved_compound_stage_write()
    {
        Compare($$"""
            {{MartenFramework}}
            namespace FactParity
            {
                public sealed record Close(System.Guid Id);
                public sealed record Notify(System.Guid Id);
                public static class CloseHandler
                {
                    public static Notify Handle(Close command) => new(command.Id);
                    public static void After(Close command, Marten.IDocumentSession session) => session.Events.ArchiveStream(command.Id);
                }
            }
            """);

        Native.Diagnostics.Count(_ => _.Code == "WOLVERINE0033").ShouldEqual(1);
        Native.Facts.ShouldBeEmpty();
        Expected.Graph.Artifacts.ShouldNotBeEmpty();
    }

    [Fact]
    void should_omit_a_saga_role_with_an_unproved_event_store_write()
    {
        Compare($$"""
            {{MartenFramework}}
            {{SagaFramework}}
            namespace FactParity
            {
                public sealed record Close(System.Guid OrderSagaId);
                public sealed record Notify(System.Guid Id);
                public sealed class OrderSaga : Wolverine.Saga
                {
                    public System.Guid Id { get; set; }
                    public Notify Handle(Close command, Marten.IDocumentSession session)
                    {
                        session.Events.ArchiveStream(command.OrderSagaId);
                        return new(command.OrderSagaId);
                    }
                }
            }
            """);

        Omissions.Count().ShouldEqual(1);
        NativeRelationships(RelationshipKind.Handles).ShouldBeEmpty();
        NativeRelationships(RelationshipKind.Cascades).ShouldBeEmpty();
        Native.Facts.OfType<ArtifactDeclarationFact>().Select(_ => _.Definition.Name).ShouldContainOnly("OrderSaga");
    }
}
