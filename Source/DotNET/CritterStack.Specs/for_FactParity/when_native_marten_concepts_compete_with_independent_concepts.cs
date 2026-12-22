// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using diagnostic_parity = Cratis.CritterStack.Screenplay.given.diagnostic_parity;

namespace Cratis.CritterStack.Screenplay.for_FactParity;

/// <summary>
/// Preserves enum yielding to an independent Vogen concept and to an unbound type of the same name, and pins the documented Generation gap
/// where Marten's inferred composite collides with that concept.
/// </summary>
public class when_native_marten_concepts_compete_with_independent_concepts : given.a_marten_concept_comparison
{
    void Establish()
    {
        Generated = """
            namespace Other
            {
                [System.CodeDom.Compiler.GeneratedCode("Vogen", "8.0.7")]
                public partial struct Status
                {
                    public System.Guid Value { get; }
                }
            }
            """;
        Source = Application(
            "public enum Status { Draft, Placed }",
            extra: "namespace Other { [Vogen.ValueObject<System.Guid>] public partial struct Status; }",
            more: ", Other.Status Other");
    }

    SubjectId Order => Project.SubjectForType(Project.Compilation.GetTypeByMetadataName("Ordering.Order")!);

    SubjectId OtherStatus => Project.SubjectForType(Project.Compilation.GetTypeByMetadataName("Other.Status")!);

    void Because() => Compare();

    // Cratis/Screenplay.Generation#180 (Documentation/goals.md) is the only allowed diagnostic delta. Compare the full meaning
    // as a multiset first; then match the unmatched diagnostics by their structured subject, source range and fact IDs, reading
    // quoted message text only for details Generation exposes no field for. When Generation#180 closes, the delta disappears: delete
    // these gap assertions and assert full parity with the oracle instead, as the other for_FactParity specs do.
    void AssertDiagnosticsDifferOnlyByGenerationGap(GeneratedScreenplayDefinition result)
    {
        var orderFact = $"marten:document:{Order.Value}";
        const string application = "Ordering/Application.cs";
        var added = UnmatchedDiagnostics(result, ExpectedWithVogen);
        added.ShouldEqualInOrder(
        [
            $"GEN0040|Warning|Unsupported|{Order.Value}|{application}@5,28-5,34|facts=[{orderFact}:member:Id]|details=[]",
            $"GEN0040|Warning|Unsupported|{Order.Value}|{application}@5,28-5,34|facts=[{orderFact}:type:Id]|details=[]",
            $"GEN0040|Warning|Unsupported|{Order.Value}|{application}@5,36-5,48|facts=[{orderFact}:member:Value]|details=[]",
            $"GEN0040|Warning|Unsupported|{Order.Value}|{application}@5,36-5,48|facts=[{orderFact}:type:Value]|details=[]",
            $"GEN0040|Warning|Unsupported|{Order.Value}|{application}@5,50-5,68|facts=[{orderFact}:member:Other]|details=[]",
            $"GEN0047|Error|Conflict|{Order.Value}|{application}@23,19-23,81|facts=[marten:composite-type:{OtherStatus.Value},{orderFact}:type:Other,vogen:concept:{OtherStatus.Value}]|details=[{OtherStatus.Value}]",
            $"GEN0051|Error|Unknown|{Order.Value}|{application}@11,9-11,66|facts=[{orderFact},{orderFact}:type:Other]|details=[other]",
            $"GEN0098|Error|Conflict|{OtherStatus.Value}|none|facts=[]|details=[Status,{OtherStatus.Value},Status,{OtherStatus.Value}]"
        ]);
        UnmatchedDiagnostics(ExpectedWithVogen, result).ShouldEqualInOrder([$"GEN0004|Warning|Unsupported|{Order.Value}|{application}@11,9-11,66|facts=[]|details=[Order]"]);
    }

    static string[] UnmatchedDiagnostics(GeneratedScreenplayDefinition left, GeneratedScreenplayDefinition right)
    {
        var remaining = diagnostic_parity.Meaning(right.Diagnostics).ToList();
        return
        [
            .. left.Diagnostics.Where(diagnostic => !remaining.Remove(diagnostic_parity.Meaning([diagnostic])[0]))
                .Select(Signature)
                .Order(StringComparer.Ordinal)
        ];
    }

    static string Signature(GenerationDiagnostic diagnostic)
    {
        var facts = diagnostic.Facts.Select(fact => fact.Value).ToArray();
        var source = diagnostic.Source is { } range ? $"{range.Path}@{range.StartLine},{range.StartColumn}-{range.EndLine},{range.EndColumn}" : "none";

        // Quoted message text is read only for details with no structured field; fact IDs come from Facts.
        var details = diagnostic.Message.Split('\'').Where((token, index) => index % 2 != 0 && !facts.Contains(token, StringComparer.Ordinal));
        return $"{diagnostic.Code}|{diagnostic.Severity}|{diagnostic.Outcome}|{diagnostic.Subject?.Value}|{source}|facts=[{string.Join(',', facts)}]|details=[{string.Join(',', details)}]";
    }

    static IEnumerable<ArtifactDefinition> Artifacts(GeneratedScreenplayDefinition result) => result.Graph.Artifacts
        .SelectMany(artifact => artifact.Variants)
        .Select(variant => variant.Definition);

    void AssertGraphDiffersOnlyByGenerationGap(GeneratedScreenplayDefinition result)
    {
        var document = new ArtifactKey { Kind = ArtifactKind.Document, Subject = Order };
        var composite = new ArtifactKey { Kind = ArtifactKind.CompositeType, Subject = OtherStatus };
        var oracleArtifacts = Artifacts(ExpectedWithVogen).ToArray();
        var nativeArtifacts = Artifacts(result).ToArray();

        var affectedDocument = oracleArtifacts.Single(artifact => artifact.Key == document);
        affectedDocument.Properties.Single(property => string.Equals(property.Name, "other", StringComparison.Ordinal)).Type.Subject.ShouldEqual(OtherStatus);
        var conflictingComposite = nativeArtifacts.Single(artifact => artifact.Key == composite);
        conflictingComposite.Properties.Single().Type.Name.ShouldEqual("Uuid");

        JsonSerializer.Serialize(nativeArtifacts.Where(artifact => artifact.Key != composite))
            .ShouldEqual(JsonSerializer.Serialize(oracleArtifacts.Where(artifact => artifact.Key != document)));
        JsonSerializer.Serialize(result.Graph.Relationships.SelectMany(relationship => relationship.Definitions))
            .ShouldEqual(JsonSerializer.Serialize(ExpectedWithVogen.Graph.Relationships.SelectMany(relationship => relationship.Definitions)));
    }

    [Fact] void should_admit_vogen_in_the_public_marten_then_vogen_roster() => PublicMartenThenVogen.Diagnostics.ShouldNotContain(_ => _.Code == "DOTNETADAPTER005");
    [Fact] void should_admit_vogen_in_the_public_vogen_then_marten_roster() => PublicVogenThenMarten.Diagnostics.ShouldNotContain(_ => _.Code == "DOTNETADAPTER005");
    [Fact] void should_declare_the_independent_concept_in_the_public_marten_then_vogen_roster() => PublicMartenThenVogen.Source.ShouldContain("concept Status : Uuid");
    [Fact] void should_declare_the_independent_concept_in_the_public_vogen_then_marten_roster() => PublicVogenThenMarten.Source.ShouldContain("concept Status : Uuid");
    [Fact] void should_print_the_oracle_source_in_both_orders() => new[] { MartenThenVogen, VogenThenMarten }.ShouldEachConformTo(result => result.Source == ExpectedWithVogen.Source);
    [Fact] void should_declare_the_independent_concept_once_in_both_orders() => new[] { MartenThenVogen, VogenThenMarten }.ShouldEachConformTo(result => result.Graph.Artifacts.SelectMany(artifact => artifact.Variants).Count(variant => variant.Definition.Key.Kind == ArtifactKind.Concept && variant.Definition.Key.Subject == OtherStatus) == 1);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    void should_preserve_the_graph_outside_the_generation_gap(bool vogenFirst) => AssertGraphDiffersOnlyByGenerationGap(vogenFirst ? VogenThenMarten : MartenThenVogen);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    void should_report_only_the_generation_gap_diagnostic_delta(bool vogenFirst) => AssertDiagnosticsDifferOnlyByGenerationGap(vogenFirst ? VogenThenMarten : MartenThenVogen);

    [Fact] void should_report_failed_generation_in_both_orders_until_the_generation_gap_closes() => new[] { MartenThenVogen, VogenThenMarten }.ShouldEachConformTo(result => !result.IsSuccess && ExpectedWithVogen.IsSuccess);
    [Fact] void should_admit_the_independent_concept_producer_in_both_orders() => new[] { MartenThenVogen, VogenThenMarten }.ShouldEachConformTo(result => Admitted(result.AdapterRun.Adapters.Single(record => record.Descriptor.Identity == new VogenConceptScreenplayAdapter().Identity)));
    [Fact] void should_not_report_a_missing_concept_in_either_order() => new[] { ExpectedWithVogen, MartenThenVogen, VogenThenMarten }.ShouldEachConformTo(result => Warnings(result, "GEN0016") == 0);
    [Fact] void should_report_the_enum_yield_once() => Warnings(MartenThenVogen, CritterStackDiagnosticCodes.EnumConceptNameConflict).ShouldEqual(Warnings(Expected, CritterStackDiagnosticCodes.EnumConceptNameConflict));
}
