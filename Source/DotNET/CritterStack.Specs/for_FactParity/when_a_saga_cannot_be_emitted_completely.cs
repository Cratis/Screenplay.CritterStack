// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity;

/// <summary>A saga with no provable owner keeps its ownership diagnostic; a saga role returning a Marten operation is reported once. Neither leaves partial facts.</summary>
public class when_a_saga_cannot_be_emitted_completely : given.a_native_saga_comparison
{
    const string Application =
        """
        namespace Wolverine.Marten
        {
            public interface IMartenOp;
            public static class MartenOps
            {
                public static IMartenOp Store<T>(T document) => null!;
            }
        }
        namespace FactParity
        {
            public interface IAccounts : Marten.IDocumentStore;
            public interface IBilling : Marten.IDocumentStore;
            public sealed record Account(System.Guid Id);
            public sealed record StartOrder(System.Guid OrderSagaId);
            public sealed record Record(System.Guid DocumentSagaId);
            public static class Configuration
            {
                public static void Configure(Microsoft.Extensions.DependencyInjection.IServiceCollection services)
                {
                    Marten.MartenServiceCollectionExtensions.AddMartenStore<IAccounts>(services, options => options.Schema.For<Account>());
                    Marten.MartenServiceCollectionExtensions.AddMartenStore<IBilling>(services, options => options.Schema.For<Account>());
                }
            }
            [Wolverine.Marten.MartenStore(typeof(IAccounts))]
            [Wolverine.Marten.MartenStore(typeof(IBilling))]
            public sealed class OrderSaga : Wolverine.Saga
            {
                public System.Guid Id { get; set; }
                public static OrderSaga Start(StartOrder command) => new();
            }
            public sealed class DocumentSaga : Wolverine.Saga
            {
                public System.Guid Id { get; set; }
                public Wolverine.Marten.IMartenOp StartOrHandle(Record command) => Wolverine.Marten.MartenOps.Store(new Account(command.DocumentSagaId));
            }
        }
        """;

    void Because() => CompareWithMarten($"{SagaFramework}\n{Application}");

    [Fact] void should_report_the_marten_operation_role_once() => Omissions.Count().ShouldEqual(1);
    [Fact] void should_locate_the_omission() => Omissions.All(_ => _.Source is not null).ShouldBeTrue();
    [Fact] void should_report_the_unproven_owner() => Native.Diagnostics.Count(_ => _.Severity == GenerationDiagnosticSeverity.Error && _.Subject?.Value.Contains("OrderSaga", StringComparison.Ordinal) == true).ShouldEqual(1);
    [Fact] void should_only_declare_the_saga_with_a_proven_owner() => Native.Facts.OfType<ArtifactDeclarationFact>().Select(_ => _.Definition.Name).ShouldContainOnly("DocumentSaga");
    [Fact] void should_emit_no_partial_role_facts() => Native.Facts.OfType<RelationshipFact>().ShouldBeEmpty();
    [Fact] void should_be_admitted_by_the_real_descriptor() => Admission.Diagnostics.ShouldBeEmpty();
}
