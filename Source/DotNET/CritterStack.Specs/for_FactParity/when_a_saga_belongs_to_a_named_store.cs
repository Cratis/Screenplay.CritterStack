// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity;

/// <summary>A saga owned by one named Marten store carries the same scope as the compatibility output in every roster order.</summary>
public class when_a_saga_belongs_to_a_named_store : given.a_native_saga_comparison
{
    const string Application =
        """
        namespace FactParity
        {
            public interface IAccounts : Marten.IDocumentStore;
            public sealed record Account(System.Guid Id);
            public sealed record StartOrder(System.Guid OrderSagaId);
            public sealed record OrderAccepted(System.Guid OrderSagaId);
            public static class Configuration
            {
                public static void Configure(Microsoft.Extensions.DependencyInjection.IServiceCollection services) =>
                    Marten.MartenServiceCollectionExtensions.AddMartenStore<IAccounts>(services, options => options.Schema.For<Account>());
            }
            [Wolverine.Marten.MartenStore(typeof(IAccounts))]
            public sealed class OrderSaga : Wolverine.Saga
            {
                public System.Guid Id { get; set; }
                public static (OrderSaga, OrderAccepted) Start(StartOrder command) => (new OrderSaga(), new(command.OrderSagaId));
            }
        }
        """;

    void Because() => CompareWithMarten($"{SagaFramework}\n{Application}");

    IEnumerable<GeneratedScreenplayDefinition> Composites => [Composed, ComposedReverse, PublicComposed, PublicComposedReverse];

    [Fact] void should_scope_the_saga_to_the_store() => Native.Facts.OfType<ArtifactDeclarationFact>().Single(_ => _.Definition.Artifact.Kind == ArtifactKind.Saga).Definition.Artifact.Scope.ShouldNotBeNull();
    [Fact] void should_match_artifacts_in_every_order() => Composites.All(_ => ArtifactsMatchWithOnlyTheDocumentedDelta(_, Expected)).ShouldBeTrue();
    [Fact] void should_match_relationships_in_every_order() => Composites.All(_ => Relationships(_) == Relationships(Expected)).ShouldBeTrue();
    [Fact] void should_match_diagnostics_in_every_order() => Composites.All(_ => Diagnostics(_).SequenceEqual(Diagnostics(Expected))).ShouldBeTrue();
    [Fact] void should_match_source_in_every_order() => Composites.All(_ => _.Source == Expected.Source).ShouldBeTrue();
    [Fact] void should_be_admitted_in_every_order() => Composites.All(Admitted).ShouldBeTrue();
    [Fact] void should_not_report_the_saga_as_omitted() => Omissions.ShouldBeEmpty();
}
