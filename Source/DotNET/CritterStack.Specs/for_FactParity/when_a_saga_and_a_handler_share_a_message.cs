// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity;

/// <summary>A message handled by both a saga and a handler is emitted without repeating a fact id.</summary>
public class when_a_saga_and_a_handler_share_a_message : given.a_native_saga_comparison
{
    const string Application =
        """
        namespace FactParity
        {
            public sealed record Shared(System.Guid OrderSagaId);
            public sealed record FromSaga(System.Guid OrderSagaId);
            public sealed record FromHandler(System.Guid OrderSagaId);
            public sealed class OrderSaga : Wolverine.Saga
            {
                public System.Guid Id { get; set; }
                public static (OrderSaga, FromSaga) Start(Shared command) => (new OrderSaga(), new(command.OrderSagaId));
            }
            public static class SharedHandler
            {
                public static FromHandler Handle(Shared message) => new(message.OrderSagaId);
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
    [Fact] void should_keep_both_cascades() => NativeRelationships(RelationshipKind.Cascades).Count().ShouldEqual(2);
    [Fact] void should_not_repeat_a_fact_id() => HasUniqueFactIds.ShouldBeTrue();
}
