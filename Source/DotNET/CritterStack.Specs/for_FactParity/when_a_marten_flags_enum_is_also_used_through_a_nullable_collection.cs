// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity;

/// <summary>
/// Preserves the native rule that a collection of optionals is not an enum use, so it receives no target omission.
/// </summary>
public class when_a_marten_flags_enum_is_also_used_through_a_nullable_collection : given.a_marten_concept_comparison
{
    AdapterContribution _contribution = null!;

    void Establish() => Source = Application("[System.Flags] public enum Status { A = 1, B = 2 }", more: ", System.Collections.Generic.List<Status?> Other");

    void Because()
    {
        Compare();
        _contribution = new MartenScreenplayAdapter().Analyze(new([Project]), new());
    }

    [Fact] void should_omit_only_the_direct_member_targets() => _contribution.Facts.OfType<TypeUseTargetOmittedFact>().Select(_ => _.Definition.Member.Name).Distinct().ShouldContainOnly(["value"]);
}
