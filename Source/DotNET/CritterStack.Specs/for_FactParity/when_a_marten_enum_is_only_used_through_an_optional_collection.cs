// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity;

/// <summary>
/// Preserves the oracle's enum concept for an enum whose only use is an optional collection of it.
/// </summary>
public class when_a_marten_enum_is_only_used_through_an_optional_collection : given.a_marten_concept_comparison
{
    void Establish() => Source = Application("public enum Status { Draft, Placed }", "System.Collections.Generic.List<Status>?");

    void Because() => Compare();

    [Fact] void should_declare_the_enum_concept_in_the_oracle() => Expected.Source.ShouldContain("concept Status");
    [Fact] void should_preserve_the_output_with_only_marten() => OutputMatches(MartenOnly, Expected).ShouldBeTrue();
    [Fact] void should_match_all_marten_only_diagnostics() => AssertDiagnosticsMatch(MartenOnly, Expected);
    [Fact] void should_preserve_the_marten_then_vogen_roster() => IsEqualWithVogen(MartenThenVogen).ShouldBeTrue();
    [Fact] void should_preserve_the_vogen_then_marten_roster() => IsEqualWithVogen(VogenThenMarten).ShouldBeTrue();
}
