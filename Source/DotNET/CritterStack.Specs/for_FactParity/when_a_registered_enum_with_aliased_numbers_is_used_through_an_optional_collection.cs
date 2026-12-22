// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity;

/// <summary>
/// Preserves the removal of a registered enum concept with aliased numbers whose only use is an optional collection.
/// </summary>
public class when_a_registered_enum_with_aliased_numbers_is_used_through_an_optional_collection : given.a_marten_concept_comparison
{
    void Establish() => Source = Application("public enum Status { A = 1, B = 1 }", "System.Collections.Generic.List<Status>?", "options.RegisterValueType<Status>();");

    void Because() => Compare();

    [Fact] void should_preserve_the_output_with_only_marten() => OutputMatches(MartenOnly, Expected).ShouldBeTrue();
    [Fact] void should_match_all_marten_only_diagnostics() => AssertDiagnosticsMatch(MartenOnly, Expected);
    [Fact] void should_preserve_the_marten_then_vogen_roster() => IsEqualWithVogen(MartenThenVogen).ShouldBeTrue();
    [Fact] void should_preserve_the_vogen_then_marten_roster() => IsEqualWithVogen(VogenThenMarten).ShouldBeTrue();
}
