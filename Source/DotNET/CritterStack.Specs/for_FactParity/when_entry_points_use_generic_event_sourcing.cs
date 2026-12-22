// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity;

/// <summary>Source-native event sourcing preserves exact aggregate state, append targets and command production.</summary>
public class when_entry_points_use_generic_event_sourcing : given.a_wolverine_event_sourcing_comparison
{
    void Because() => Compare($"{PersistenceFramework}\n{EventFramework}\n{EventSourcingApplication}");

    [Theory]
    [InlineData("Review", "Reviewed", "declarative")]
    [InlineData("Confirm", "Confirmed", "declarative")]
    [InlineData("UpdateBalance", "BalanceUpdated", "declarative")]
    [InlineData("Rename", "Renamed", "declarative")]
    [InlineData("Transfer", "Transferred", "imperative")]
    [InlineData("Reconcile", "Reconciled", "imperative")]
    [InlineData("Audit", "Audited", "declarative")]
    void should_preserve_the_production(string command, string produced, string style) => NativeRelationships
        .Single(_ => _.Key.Kind == RelationshipKind.Produces && _.Key.Source.Value.EndsWith(command, StringComparison.Ordinal) &&
                     _.Key.Target.Value.EndsWith(produced, StringComparison.Ordinal))
        .Key.Discriminator.ShouldEqual(style);

    [Fact] void should_retain_both_targeted_appends() => NativeRelationships.Where(_ => _.Key.Kind == RelationshipKind.Appends && _.Key.Source.Value.EndsWith("Reconcile", StringComparison.Ordinal))
        .Select(_ => _.SourceMember).Order(StringComparer.Ordinal).ShouldEqual(["accountId", "otherAccountId"]);

    [Fact] void should_retain_both_stream_reads() => NativeReads.Count(_ => _.Key.Source.Value.EndsWith("Reconcile", StringComparison.Ordinal)).ShouldEqual(2);
    [Fact] void should_keep_the_append_handlers_cascade() => NativeRelationships.ShouldContain(_ => _.Key.Kind == RelationshipKind.Cascades && _.Key.Target.Value.EndsWith("ReconciliationNotice", StringComparison.Ordinal));
    [Fact] void should_preserve_a_historical_event() => Native.Facts.OfType<ArtifactDeclarationFact>().ShouldContain(_ => _.Definition.Artifact.Kind == ArtifactKind.Event && _.Definition.Name == "Historical");

    [Fact] void should_record_storage_and_load_evidence_without_merging_the_state_roles() => Native.Facts.OfType<ArtifactDeclarationFact>()
        .Where(_ => _.Definition.Name == "Account" && _.Definition.Artifact.Kind == ArtifactKind.ReadModel)
        .Select(_ => _.Evidence.Strength).ToHashSet().SetEquals([EvidenceStrength.Exact, EvidenceStrength.Conventional]).ShouldBeTrue();

    [Theory]
    [InlineData(WolverineDiagnosticCodes.RouteIdentityOmitted)]
    [InlineData(WolverineDiagnosticCodes.MultipleStreamMetadataOmitted)]
    [InlineData(WolverineDiagnosticCodes.DcbBoundaryOmitted)]
    void should_retain_the_framework_limitations(string code) => Native.Diagnostics.ShouldContain(_ => _.Code == code);

    [Fact] void should_be_admitted_by_the_real_runner() => IsAdmitted.ShouldBeTrue();
    [Fact] void should_match_the_artifacts() => ArtifactsMatchWithOnlyTheDocumentedDelta().ShouldBeTrue();
    [Fact] void should_match_the_relationships() => Relationships(Public).ShouldEqual(Relationships(Expected));
    [Fact] void should_match_the_diagnostics() => Diagnostics(Public).ShouldEqual(Diagnostics(Expected));
    [Fact] void should_match_the_source() => Public.Source.ShouldEqual(Expected.Source);
    [Fact] void should_not_report_an_omission() => Omissions.ShouldBeEmpty();
}
