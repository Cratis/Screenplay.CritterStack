// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity;

/// <summary>Repeated command observations preserve each effect without repeating member facts.</summary>
public class when_a_persisting_handler_and_an_endpoint_share_a_request_type : given.a_wolverine_persistence_comparison
{
    const string Application =
        """
        namespace FactParity
        {
            using Wolverine.Http;
            using Wolverine.Persistence;
            public sealed record Review(System.Guid Id, string Reason);
            public sealed record Account(System.Guid Id);
            public sealed record Profile(System.Guid Id);
            public static class AccountHandler
            {
                public static void Handle(Review command, [Entity] Account account) { }
            }
            public static class ProfileHandler
            {
                public static void Handle(Review command, [Entity] Profile profile) { }
            }
            public static class ReviewEndpoint
            {
                [WolverinePost("/review")]
                public static void Post(Review command) { }
            }
        }
        """;

    void Because() => Compare($"{PersistenceFramework}\n{Application}");

    [Fact] void should_emit_one_command() => Commands(Public).Single().Name.ShouldEqual("Review");
    [Fact] void should_emit_both_handlers_reads() => NativeReads.Count().ShouldEqual(2);
    [Fact] void should_be_admitted_by_the_real_runner() => IsAdmitted.ShouldBeTrue();
    [Fact] void should_match_the_artifacts() => ArtifactsMatchWithOnlyTheDocumentedDelta().ShouldBeTrue();
    [Fact] void should_match_the_relationships() => Relationships(Public).ShouldEqual(Relationships(Expected));
    [Fact] void should_match_the_diagnostics() => Diagnostics(Public).ShouldEqual(Diagnostics(Expected));
    [Fact] void should_match_the_source() => Public.Source.ShouldEqual(Expected.Source);
    [Fact] void should_not_report_an_omission() => Omissions.ShouldBeEmpty();
}
