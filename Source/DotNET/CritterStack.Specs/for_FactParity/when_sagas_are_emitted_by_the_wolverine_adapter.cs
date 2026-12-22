// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity;

/// <summary>Saga roles, correlation, cascades, bus publishes and timeouts are emitted natively as the compatibility path does.</summary>
public class when_sagas_are_emitted_by_the_wolverine_adapter : given.a_native_saga_comparison
{
    const string Application =
        """
        namespace FactParity
        {
            public sealed record StartOrder(System.Guid OrderSagaId);
            public sealed record OrderAccepted(System.Guid OrderSagaId);
            public sealed record RequestPayment(System.Guid OrderSagaId);
            public sealed record Unrelated(string Code);
            public sealed record Notify(System.Guid OrderSagaId);
            public sealed record Notified(System.Guid OrderSagaId);
            public sealed record PaymentDeadline(System.Guid OrderSagaId) : Wolverine.TimeoutMessage(System.TimeSpan.FromMinutes(5));
            public sealed class OrderSaga : Wolverine.Saga
            {
                public System.Guid Id { get; set; }
                public string Status { get; set; } = string.Empty;
                public static (OrderSaga, OrderAccepted) Start(StartOrder command) => (new OrderSaga { Id = command.OrderSagaId }, new(command.OrderSagaId));
                public PaymentDeadline Handle(RequestPayment command) => new(command.OrderSagaId);
                public void Handle(Unrelated message) => MarkCompleted();
                public void Consume(Notify message, Wolverine.IMessageBus bus) => _ = bus.PublishAsync(new Notified(message.OrderSagaId));
            }
        }
        """;

    void Because() => Compare($"{SagaFramework}\n{Application}");

    [Fact] void should_be_admitted_by_the_real_runner() => IsAdmitted.ShouldBeTrue();
    [Fact] void should_match_the_artifacts() => ArtifactsMatchWithOnlyTheDocumentedDelta().ShouldBeTrue();
    [Fact] void should_match_the_relationships() => Relationships(Public).ShouldEqual(Relationships(Expected));
    [Fact] void should_match_the_diagnostics() => Diagnostics(Public).ShouldEqual(Diagnostics(Expected));
    [Fact] void should_match_the_source() => Public.Source.ShouldEqual(Expected.Source);
    [Fact] void should_not_report_the_saga_as_omitted() => Omissions.ShouldBeEmpty();
    [Fact] void should_declare_the_saga() => Native.Facts.OfType<ArtifactDeclarationFact>().ShouldContain(_ => _.Definition.Artifact.Kind == ArtifactKind.Saga);
    [Fact] void should_handle_every_role_message() => NativeRelationships(RelationshipKind.Handles).Count().ShouldEqual(4);
    [Fact] void should_cascade_the_returned_messages() => NativeRelationships(RelationshipKind.Cascades).Count().ShouldEqual(2);
    [Fact] void should_publish_the_bus_message() => NativeRelationships(RelationshipKind.Publishes).Count().ShouldEqual(1);
}
