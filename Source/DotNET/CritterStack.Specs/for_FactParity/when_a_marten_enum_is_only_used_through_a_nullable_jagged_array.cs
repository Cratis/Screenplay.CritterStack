// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity;

/// <summary>
/// Preserves the oracle's enum concept rule for an enum whose only use is an optional array of arrays of it: the compatibility binder looks
/// through one collection layer only, so no enum concept is declared and nothing is reported for the enum.
/// </summary>
/// <remarks>
/// Full parity is not asserted: the nested collection document member itself diverges (GEN0049) for any element type.
/// </remarks>
public class when_a_marten_enum_is_only_used_through_a_nullable_jagged_array : given.a_marten_concept_comparison
{
    void Establish() => Source = Application("public enum Status { Draft, Placed }", "Status[][]?");

    void Because() => Compare();

    SubjectId Status => Project.SubjectForType(Project.Compilation.GetTypeByMetadataName("Ordering.Status")!);

    [Fact] void should_not_declare_the_enum_concept_in_the_oracle() => Expected.Source.ShouldNotContain("concept Status");
    [Fact] void should_not_declare_the_enum_concept_in_any_roster() => new[] { MartenOnly, MartenThenVogen, VogenThenMarten }.ShouldEachConformTo(result => !result.Source.Contains("concept Status", StringComparison.Ordinal));
    [Fact] void should_report_nothing_for_the_enum_in_the_oracle() => Expected.Diagnostics.ShouldNotContain(_ => _.Subject == Status);
    [Fact] void should_report_nothing_for_the_enum_in_any_roster() => new[] { MartenOnly, MartenThenVogen, VogenThenMarten }.ShouldEachConformTo(result => !result.Diagnostics.Any(_ => _.Subject == Status));
}
