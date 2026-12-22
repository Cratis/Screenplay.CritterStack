// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity;

/// <summary>Guards that every fact kind the native Wolverine adapter emits is a capability its descriptor declares.</summary>
public class when_the_wolverine_adapter_emits_facts_over_its_fixture_corpus : given.a_wolverine_event_sourcing_comparison
{
    const string Application =
        """
        namespace Wolverine
        {
            public abstract class Saga;
            public sealed record DeliveryMessage<T>(T Message);
            public class OutgoingMessages : System.Collections.Generic.List<object>;
            public static class DeliveryExtensions
            {
                public static DeliveryMessage<T> DelayedFor<T>(this T message, System.TimeSpan delay) => new(message);
            }
        }
        namespace FactParity
        {
            public enum Tier { Basic, Plus }
            public sealed record Line(string Sku, Tier Tier);
            public sealed record Document(System.Guid Id);
            public sealed record Register(System.Guid Id, Tier Tier, System.Collections.Generic.List<Line> Lines);
            public sealed record Registered(System.Guid Id, Line First);
            public sealed record Remove(System.Guid Id);
            public sealed record Revise(System.Guid Id);
            public static class ReviseHandler
            {
                public static Wolverine.Persistence.IStorageAction<Document> Handle(Revise command, [Wolverine.Persistence.Entity] Document document) =>
                    Wolverine.Persistence.Storage.Update(document);
            }
            public sealed record Item(int Id, Tier Tier);
            public sealed record StartOrder(System.Guid OrderSagaId);
            public sealed class OrderSaga : Wolverine.Saga
            {
                public System.Guid Id { get; set; }
                public static OrderSaga Start(StartOrder command) => new();
            }
            public static class RegisteredHandler
            {
                public static Wolverine.OutgoingMessages Handle(Registered message) => [new Remove(message.Id)];
            }
            public static class Endpoints
            {
                [Wolverine.Http.WolverinePost("/register")]
                public static System.Threading.Tasks.ValueTask Post(Register command, Wolverine.IMessageBus bus) => bus.PublishAsync(new Registered(command.Id, command.Lines[0]));
                [Wolverine.Http.WolverineDelete("/documents")]
                public static void Delete(Remove command, Marten.IDocumentSession session) => session.Delete<Document>(command.Id);
                [Wolverine.Http.WolverineGet("/items/{id}")]
                public static Item? Find(int id) => null;
            }
        }
        """;

    void Because() => CompareWithMarten($"{PersistenceFramework}\n{EventFramework}\n{EventSourcingApplication}\n{Application}");

    [Fact] void should_declare_every_emitted_fact_capability() => Admission.Diagnostics.ShouldNotContain(_ => _.Code == AdapterContributionAdmissionDiagnosticCode.UndeclaredFactCapability);
    [Fact] void should_be_admitted_by_the_real_runner() => IsAdmitted.ShouldBeTrue();
    [Fact] void should_emit_a_persistence_input() => NativeReads.ShouldContain(_ => _.Key.Discriminator == "entity");
    [Fact] void should_emit_a_storage_action() => Native.Facts.OfType<RelationshipFact>().ShouldContain(_ => _.Definition.Key.Kind == RelationshipKind.Updates);
    [Fact] void should_emit_declarations_for_event_sourced_roles() => Native.Facts.OfType<ArtifactDeclarationFact>().Select(_ => _.Definition.Artifact.Kind)
        .ShouldContain(ArtifactKind.Aggregate);
    [Fact] void should_emit_production_and_targeted_append_relationships() => NativeRelationships.Select(_ => _.Key.Kind)
        .Distinct().Count(_ => _ is RelationshipKind.Appends or RelationshipKind.Produces).ShouldEqual(2);
    [Fact] void should_emit_more_than_five_fact_kinds() => Native.Facts.Select(_ => _.GetType()).Distinct().Count().ShouldBeGreaterThan(5);
}
