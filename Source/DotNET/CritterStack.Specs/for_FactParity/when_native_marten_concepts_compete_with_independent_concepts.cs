// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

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

    // Added: five omitted Order member facts, incompatible targets, the unbound member and the composite/concept name conflict. Removed: the
    // oracle's Order document omission notice, because the atomic roster loses the document before lowering.
    static readonly string[] _generationGapDelta =
    [
        .. Enumerable.Repeat($"+{GenerationDiagnosticCodes.OmittedGenerationFact}", 5),
        $"+{GenerationDiagnosticCodes.ConflictingTypeUseTarget}",
        $"+{GenerationDiagnosticCodes.IncompleteArtifactMember}",
        $"+{GenerationDiagnosticCodes.ConflictingCompositeTypeName}",
        $"-{GenerationDiagnosticCodes.UnsupportedArtifact}"
    ];

    SubjectId OtherStatus => Project.SubjectForType(Project.Compilation.GetTypeByMetadataName("Other.Status")!);

    void Because() => Compare();

    string[] DiagnosticDelta(GeneratedScreenplayDefinition result)
    {
        var actual = result.Diagnostics.Select(diagnostic => diagnostic.Code).ToList();
        var expected = ExpectedWithVogen.Diagnostics.Select(diagnostic => diagnostic.Code).ToList();
        var added = actual.Where(code => !expected.Remove(code)).Select(code => $"+{code}").ToArray();
        return [.. added.Order(StringComparer.Ordinal), .. expected.Order(StringComparer.Ordinal).Select(code => $"-{code}")];
    }

    [Fact] void should_admit_vogen_in_the_public_marten_then_vogen_roster() => PublicMartenThenVogen.Diagnostics.ShouldNotContain(_ => _.Code == "DOTNETADAPTER005");
    [Fact] void should_admit_vogen_in_the_public_vogen_then_marten_roster() => PublicVogenThenMarten.Diagnostics.ShouldNotContain(_ => _.Code == "DOTNETADAPTER005");
    [Fact] void should_declare_the_independent_concept_in_the_public_marten_then_vogen_roster() => PublicMartenThenVogen.Source.ShouldContain("concept Status : Uuid");
    [Fact] void should_declare_the_independent_concept_in_the_public_vogen_then_marten_roster() => PublicVogenThenMarten.Source.ShouldContain("concept Status : Uuid");
    [Fact] void should_print_the_oracle_source_in_both_orders() => new[] { MartenThenVogen, VogenThenMarten }.ShouldEachConformTo(result => result.Source == ExpectedWithVogen.Source);
    [Fact] void should_declare_the_independent_concept_once_in_both_orders() => new[] { MartenThenVogen, VogenThenMarten }.ShouldEachConformTo(result => result.Graph.Artifacts.SelectMany(artifact => artifact.Variants).Count(variant => variant.Definition.Key.Kind == ArtifactKind.Concept && variant.Definition.Key.Subject == OtherStatus) == 1);

    // Documented delta, Generation gap (draft: .ai-work/csk44-generation-issue.md, "SDK runner: let an adapter's inferred composite yield to a
    // concept another adapter contributes for the same subject"). An atomic adapter's composite closure cannot see Vogen's concept, so Marten
    // nominates a composite for Other.Status; the facade oracle passes roster concepts into the closure and has no collision. Until Generation
    // closes the gap, the atomic roster reports the collision and fails verification; the printed source still matches. When it closes, replace
    // these facts with IsEqualWithVogen and AssertDiagnosticsMatch for both orders.
    [Fact] void should_report_the_generation_gap_collision_in_marten_then_vogen_order() => DiagnosticDelta(MartenThenVogen).ShouldEqualInOrder(_generationGapDelta);
    [Fact] void should_report_the_generation_gap_collision_in_vogen_then_marten_order() => DiagnosticDelta(VogenThenMarten).ShouldEqualInOrder(_generationGapDelta);
    [Fact] void should_fail_verification_in_both_orders_until_the_generation_gap_closes() => new[] { MartenThenVogen, VogenThenMarten }.ShouldEachConformTo(result => !result.IsSuccess && ExpectedWithVogen.IsSuccess);
    [Fact] void should_admit_the_independent_concept_producer_in_both_orders() => new[] { MartenThenVogen, VogenThenMarten }.ShouldEachConformTo(result => Admitted(result.AdapterRun.Adapters.Single(record => record.Descriptor.Identity == new VogenConceptScreenplayAdapter().Identity)));
    [Fact] void should_not_report_a_missing_concept_in_either_order() => new[] { ExpectedWithVogen, MartenThenVogen, VogenThenMarten }.ShouldEachConformTo(result => Warnings(result, "GEN0016") == 0);
    [Fact] void should_report_the_enum_yield_once() => Warnings(MartenThenVogen, CritterStackDiagnosticCodes.EnumConceptNameConflict).ShouldEqual(Warnings(Expected, CritterStackDiagnosticCodes.EnumConceptNameConflict));
}
