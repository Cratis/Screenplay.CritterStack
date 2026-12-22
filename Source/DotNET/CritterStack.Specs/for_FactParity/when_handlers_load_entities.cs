// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity;

/// <summary>Persistence inputs describe the handler command and preserve read cardinality.</summary>
public class when_handlers_load_entities : given.a_wolverine_persistence_comparison
{
    const string Application =
        """
        #nullable enable
        namespace FactParity
        {
            using Wolverine.Persistence;
            public sealed record Review(System.Guid Id);
            public sealed record RequiredAccount(System.Guid Id);
            public sealed record NullableAccount(System.Guid Id);
            public sealed record OptionalAccount(System.Guid Id);
            public sealed record DefaultAccount(System.Guid Id);
            public sealed record ListedAccount(System.Guid Id);
            public static class ReviewHandler
            {
                public static void Handle(
                    [Queryable] System.Linq.IQueryable<ListedAccount> listed,
                    Review command,
                    [Entity("Id")] RequiredAccount required,
                    [Entity] NullableAccount? nullable,
                    [Entity(Required = false)] OptionalAccount optional,
                    [FirstOrDefault] DefaultAccount? first) { }
            }
        }
        """;

    void Because() => Compare($"{PersistenceFramework}\n{Application}");

    [Fact] void should_emit_the_message_as_a_command() => Commands(Public).Single().Name.ShouldEqual("Review");

    [Theory]
    [InlineData("RequiredAccount", "entity", false, false)]
    [InlineData("NullableAccount", "entity", false, true)]
    [InlineData("OptionalAccount", "entity", false, true)]
    [InlineData("DefaultAccount", "first-or-default", false, true)]
    [InlineData("ListedAccount", "queryable", true, false)]
    void should_preserve_the_read_shape(string model, string binding, bool collection, bool optional)
    {
        var read = NativeReads.Single(_ => _.Key.Target.Value.EndsWith(model, StringComparison.Ordinal));
        (read.Key.Discriminator, read.IsCollection, read.IsOptional).ShouldEqual((binding, collection, optional));
    }

    [Fact] void should_be_admitted_by_the_real_runner() => IsAdmitted.ShouldBeTrue();
    [Fact] void should_match_the_artifacts() => ArtifactsMatchWithOnlyTheDocumentedDelta().ShouldBeTrue();
    [Fact] void should_match_the_relationships() => Relationships(Public).ShouldEqual(Relationships(Expected));
    [Fact] void should_match_the_diagnostics() => Diagnostics(Public).ShouldEqual(Diagnostics(Expected));
    [Fact] void should_match_the_source() => Public.Source.ShouldEqual(Expected.Source);
    [Fact] void should_not_report_an_omission() => Omissions.ShouldBeEmpty();
}
