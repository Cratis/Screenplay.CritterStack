// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity;

/// <summary>Generic read-only state drives a reaction with or without a bus publication.</summary>
public class when_handlers_read_generic_read_models : given.a_wolverine_persistence_comparison
{
    const string Application =
        """
        namespace FactParity
        {
            using Wolverine.Persistence.EventSourcing;
            public sealed record Account(System.Guid Id);
            public sealed record Review(System.Guid Id);
            public sealed record Notify(System.Guid Id);
            public sealed record Notified(System.Guid Id);
            public static class ReviewHandler
            {
                public static void Handle(Review message, [ReadModel] Account account) { }
            }
            public static class NotifyHandler
            {
                public static System.Threading.Tasks.ValueTask Handle(Notify message, [ReadModel] Account account, Wolverine.IMessageBus bus) =>
                    bus.PublishAsync(new Notified(account.Id));
            }
        }
        """;

    void Because() => Compare($"{PersistenceFramework}\n{Application}");

    [Fact] void should_not_emit_a_command() => Commands(Public).ShouldBeEmpty();
    [Fact] void should_emit_a_reaction_for_each_reader() => Native.Facts.OfType<ArtifactDeclarationFact>().Count(_ => _.Definition.Artifact.Kind == ArtifactKind.Reaction).ShouldEqual(2);
    [Fact] void should_emit_both_reads() => NativeReads.Count().ShouldEqual(2);
    [Fact] void should_emit_the_publication() => Native.Facts.OfType<RelationshipFact>().Count(_ => _.Definition.Key.Kind == RelationshipKind.Publishes).ShouldEqual(1);
    [Fact] void should_be_admitted_by_the_real_runner() => IsAdmitted.ShouldBeTrue();
    [Fact] void should_match_the_artifacts() => ArtifactsMatchWithOnlyTheDocumentedDelta().ShouldBeTrue();
    [Fact] void should_match_the_relationships() => Relationships(Public).ShouldEqual(Relationships(Expected));
    [Fact] void should_match_the_diagnostics() => Diagnostics(Public).ShouldEqual(Diagnostics(Expected));
    [Fact] void should_match_the_source() => Public.Source.ShouldEqual(Expected.Source);
    [Fact] void should_not_report_an_omission() => Omissions.ShouldBeEmpty();
}
