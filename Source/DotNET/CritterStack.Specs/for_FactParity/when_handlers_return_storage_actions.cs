// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity;

/// <summary>Storage actions keep their operation and do not swallow message cascades.</summary>
public class when_handlers_return_storage_actions : given.a_wolverine_persistence_comparison
{
    const string Application =
        """
        namespace FactParity
        {
            using Wolverine.Persistence;
            public sealed record Account(System.Guid Id);
            public sealed record Open(System.Guid Id);
            public sealed record Adjust(System.Guid Id);
            public sealed record Close(System.Guid Id);
            public sealed record Recover(System.Guid Id);
            public sealed record Adjusted(System.Guid Id);
            public static class AccountHandler
            {
                public static IStorageAction<Account> Handle(Open command) => Storage.Insert(new Account(command.Id));
                public static (IStorageAction<Account>, Adjusted) Handle(Adjust command) => (Storage.Update(new Account(command.Id)), new(command.Id));
                public static IStorageAction<Account> Handle(Close command) => Storage.Delete(new Account(command.Id));
                public static IStorageAction<Account> Handle(Recover command) => UnknownFactory(command.Id);
                static IStorageAction<Account> UnknownFactory(System.Guid id) => default!;
            }
        }
        """;

    void Because() => Compare($"{PersistenceFramework}\n{Application}");

    [Theory]
    [InlineData("Open", RelationshipKind.Stores)]
    [InlineData("Adjust", RelationshipKind.Updates)]
    [InlineData("Close", RelationshipKind.Deletes)]
    [InlineData("Recover", RelationshipKind.Stores)]
    void should_preserve_the_storage_operation(string command, RelationshipKind kind) => Native.Facts.OfType<RelationshipFact>()
        .Single(_ => _.Definition.Key.Source.Value.EndsWith(command, StringComparison.Ordinal) &&
                     _.Definition.Key.Target.Value.EndsWith("Account", StringComparison.Ordinal))
        .Definition.Key.Kind.ShouldEqual(kind);

    [Fact] void should_keep_the_tuple_cascade() => Native.Facts.OfType<RelationshipFact>().Count(_ => _.Definition.Key.Kind == RelationshipKind.Cascades).ShouldEqual(1);
    [Fact] void should_be_admitted_by_the_real_runner() => IsAdmitted.ShouldBeTrue();
    [Fact] void should_match_the_artifacts() => ArtifactsMatchWithOnlyTheDocumentedDelta().ShouldBeTrue();
    [Fact] void should_match_the_relationships() => Relationships(Public).ShouldEqual(Relationships(Expected));
    [Fact] void should_match_the_diagnostics() => Diagnostics(Public).ShouldEqual(Diagnostics(Expected));
    [Fact] void should_match_the_source() => Public.Source.ShouldEqual(Expected.Source);
    [Fact] void should_not_report_an_omission() => Omissions.ShouldBeEmpty();
}
