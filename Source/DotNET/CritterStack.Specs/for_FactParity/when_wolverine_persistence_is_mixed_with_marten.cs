// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity;

/// <summary>Marten persistence and compound-stage state cannot partially emit a Wolverine entry point.</summary>
public class when_wolverine_persistence_is_mixed_with_marten : given.a_wolverine_persistence_comparison
{
    const string Application =
        """
        namespace Wolverine.Marten
        {
            [System.AttributeUsage(System.AttributeTargets.Parameter)]
            public class ReadAggregateAttribute : System.Attribute;
        }
        namespace Wolverine.Http.Marten
        {
            public class ReadDocumentAttribute : Wolverine.Persistence.EventSourcing.ReadModelAttribute;
        }
        namespace FactParity
        {
            using Wolverine.Persistence;
            public sealed record Account(System.Guid Id);
            public sealed record Update(System.Guid Id);
            public sealed record Inspect(System.Guid Id);
            public sealed record Review(System.Guid Id);
            public sealed record Examine(System.Guid Id);
            public sealed class ReadStoredAccountAttribute : Wolverine.Marten.ReadAggregateAttribute;
            public sealed class ReadDocumentAccountAttribute : Wolverine.Http.Marten.ReadDocumentAttribute;
            public static class UpdateHandler
            {
                public static void Handle(Update command, [Entity] Account account, Marten.IDocumentSession session) => session.Store(account);
            }
            public static class InspectHandler
            {
                public static void Handle(Inspect command, [ReadStoredAccount] Account account) { }
            }
            public static class ExamineHandler
            {
                public static void Handle(Examine command, [ReadDocumentAccount] Account account) { }
            }
            public static class AccountEndpoints
            {
                [Wolverine.Http.WolverineGet("/accounts")]
                public static Account Get([Wolverine.Persistence.EventSourcing.ReadModel] Account account) => account;
            }
            public static class ReviewHandler
            {
                public static void Handle(Review command) { }
                public static void After(Review command, [Entity] Account account) { }
            }
        }
        """;

    void Because() => CompareWithMarten($"{PersistenceFramework}\n{Application}");

    [Fact] void should_report_each_entry_point_once() => Omissions.Count().ShouldEqual(5);
    [Fact] void should_report_distinct_subjects() => Omissions.Select(_ => _.Subject).Distinct().Count().ShouldEqual(5);
    [Fact] void should_locate_every_omission() => Omissions.All(_ => _.Source is not null).ShouldBeTrue();
    [Fact] void should_not_emit_partial_facts() => Native.Facts.ShouldBeEmpty();
    [Fact] void should_be_admitted_in_both_roster_orders() => new[] { PublicComposed, PublicComposedReverse }.All(_ => Admitted(_) && Admitted(_, MartenIdentity)).ShouldBeTrue();
}
