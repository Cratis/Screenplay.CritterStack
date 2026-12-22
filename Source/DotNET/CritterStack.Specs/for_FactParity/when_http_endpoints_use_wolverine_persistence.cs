// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity;

/// <summary>HTTP commands and queries preserve Wolverine persistence input and return effects.</summary>
public class when_http_endpoints_use_wolverine_persistence : given.a_wolverine_persistence_comparison
{
    const string Application =
        """
        namespace FactParity
        {
            using Wolverine.Http;
            using Wolverine.Persistence;
            public sealed record Account(System.Guid Id);
            public sealed record Adjustment(System.Guid Id);
            public sealed record AccountDetails(System.Guid Id);
            public sealed record RemoveReceipt(System.Guid Id);
            public sealed record Receipt(System.Guid Id);
            public static class ReceiptEndpoints
            {
                [WolverineDelete("/receipts")]
                public static void Delete(RemoveReceipt command, Marten.IDocumentSession session) => session.Delete<Receipt>(command.Id);
            }
            public static class AccountEndpoints
            {
                [WolverinePost("/accounts/adjust")]
                public static IStorageAction<Account> Post(Adjustment command, [Entity] Account account) => Storage.Update(account);
                [WolverineGet("/accounts/{id}")]
                public static AccountDetails Get(System.Guid id, [Entity] Account account) => new(account.Id);
            }
        }
        """;

    void Because() => CompareWithMarten($"{PersistenceFramework}\n{Application}");

    IEnumerable<GeneratedScreenplayDefinition> Composites => [Composed, ComposedReverse, PublicComposed, PublicComposedReverse];

    [Fact] void should_emit_the_command_and_query_reads() => NativeReads.Count().ShouldEqual(2);
    [Fact] void should_emit_the_update() => Native.Facts.OfType<RelationshipFact>().Count(_ => _.Definition.Key.Kind == RelationshipKind.Updates).ShouldEqual(1);
    [Fact] void should_be_admitted_in_both_roster_orders() => Composites.All(_ => Admitted(_) && Admitted(_, MartenIdentity)).ShouldBeTrue();
    [Fact] void should_match_the_artifacts() => Composites.All(_ => ArtifactsMatchWithOnlyTheDocumentedDelta(_, Expected)).ShouldBeTrue();
    [Fact] void should_match_the_relationships() => Composites.All(_ => Relationships(_) == Relationships(Expected)).ShouldBeTrue();
    [Fact] void should_match_the_diagnostics() => Composites.All(_ => Diagnostics(_).SequenceEqual(Diagnostics(Expected))).ShouldBeTrue();
    [Fact] void should_match_the_source() => Composites.All(_ => _.Source == Expected.Source).ShouldBeTrue();
    [Fact] void should_not_report_an_omission() => Omissions.ShouldBeEmpty();
}
