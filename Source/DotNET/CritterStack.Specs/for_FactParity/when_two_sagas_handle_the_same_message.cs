// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity;

/// <summary>Two sagas starting on one message keep both handlers without repeating a fact id.</summary>
public class when_two_sagas_handle_the_same_message : given.a_native_saga_comparison
{
    const string Application =
        """
        namespace FactParity
        {
            public sealed record Shared(System.Guid SagaId);
            public sealed class OrderSaga : Wolverine.Saga
            {
                public System.Guid Id { get; set; }
                public static OrderSaga Start(Shared command) => new();
            }
            public sealed class BillingSaga : Wolverine.Saga
            {
                public System.Guid Id { get; set; }
                public static BillingSaga Start(Shared command) => new();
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
    [Fact] void should_keep_both_handles() => NativeRelationships(RelationshipKind.Handles).Count().ShouldEqual(2);
    [Fact] void should_not_repeat_a_fact_id() => HasUniqueFactIds.ShouldBeTrue();
}
