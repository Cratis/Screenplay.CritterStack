// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity;

/// <summary>
/// Preserves the oracle's omissions for a flags enum used directly and through an optional collection.
/// </summary>
public class when_a_marten_flags_enum_is_also_used_through_an_optional_collection : given.a_marten_concept_comparison
{
    void Establish() => Source = Application("[System.Flags] public enum Status { A = 1, B = 2 }", more: ", Status[]? Other");

    void Because() => Compare();

    [Fact] void should_preserve_the_output_with_only_marten() => OutputMatches(MartenOnly, Expected).ShouldBeTrue();
    [Fact] void should_match_all_marten_only_diagnostics() => AssertDiagnosticsMatch(MartenOnly, Expected);
    [Fact] void should_preserve_the_marten_then_vogen_roster() => IsEqualWithVogen(MartenThenVogen).ShouldBeTrue();
    [Fact] void should_preserve_the_vogen_then_marten_roster() => IsEqualWithVogen(VogenThenMarten).ShouldBeTrue();
}
