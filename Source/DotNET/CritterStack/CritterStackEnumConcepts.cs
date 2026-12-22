// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Generation;
using Cratis.Screenplay.Generation.DotNet;

namespace Cratis.CritterStack.Screenplay;

/// <summary>
/// Uses Generation's enum concept conventions with CritterStack's published diagnostics.
/// </summary>
internal static class CritterStackEnumConcepts
{
    /// <summary>
    /// Adds authored enum concepts to the contribution.
    /// </summary>
    /// <param name="context">The analysis context.</param>
    /// <param name="contribution">The contribution holding the observed member type uses.</param>
    /// <returns>The contribution enriched with enum concepts and diagnostics.</returns>
    public static AdapterContribution AddTo(DotNetAnalysisContext context, AdapterContribution contribution) =>
        Preserve(contribution, DotNetEnumConceptFacts.AddTo(context, contribution));

    /// <summary>
    /// Removes enum concepts that share a concept name with a different subject.
    /// </summary>
    /// <param name="contributions">The contributions to normalize together.</param>
    /// <returns>The contributions without conflicting enum concepts, with a located diagnostic for each dropped enum.</returns>
    public static IReadOnlyList<AdapterContribution> WithoutConflictingNames(IReadOnlyList<AdapterContribution> contributions) =>
        Preserve(contributions, DotNetEnumConceptFacts.WithoutConflictingNames(contributions));

    /// <summary>
    /// Removes enum concepts that would capture a different field type's plain name.
    /// </summary>
    /// <param name="contributions">The contributions to normalize together, with legacy property references already bound.</param>
    /// <returns>The contributions without capturing enum concepts, with a located diagnostic for each dropped enum.</returns>
    public static IReadOnlyList<AdapterContribution> WithoutCapturedNames(IReadOnlyList<AdapterContribution> contributions) =>
        Preserve(contributions, DotNetEnumConceptFacts.WithoutCapturedNames(contributions));

    static AdapterContribution[] Preserve(IReadOnlyList<AdapterContribution> before, IReadOnlyList<AdapterContribution> after)
    {
        if (before.Count != after.Count)
        {
            throw new InvalidOperationException("Enum concept normalization must preserve the number of contributions.");
        }

        return [.. after.Select((contribution, index) => Preserve(before[index], contribution))];
    }

    static AdapterContribution Preserve(AdapterContribution before, AdapterContribution after)
    {
        if (ReferenceEquals(before.Diagnostics, after.Diagnostics))
        {
            return after;
        }

        // Other adapters may already have reported Generation enum diagnostics; only translate the ones we added.
        var existing = new HashSet<GenerationDiagnostic>(before.Diagnostics, ReferenceEqualityComparer.Instance);
        return after with { Diagnostics = [.. after.Diagnostics.Select(diagnostic => existing.Contains(diagnostic) ? diagnostic : Translate(diagnostic))] };
    }

    static GenerationDiagnostic Translate(GenerationDiagnostic diagnostic) => diagnostic.Code switch
    {
        DotNetEnumDiagnosticCodes.FlagsEnumOmitted => diagnostic with { Code = CritterStackDiagnosticCodes.FlagsEnumOmitted },
        DotNetEnumDiagnosticCodes.EnumValuesUnsupported => diagnostic with { Code = CritterStackDiagnosticCodes.EnumValuesUnsupported },
        DotNetEnumDiagnosticCodes.EnumConceptNameConflict => diagnostic with
        {
            Code = CritterStackDiagnosticCodes.EnumConceptNameConflict,
            Message = ConflictMessage(diagnostic.Message)
        },
        DotNetEnumDiagnosticCodes.EnumNumbersNotPreserved => diagnostic with { Code = CritterStackDiagnosticCodes.EnumNumbersNotPreserved },
        _ => diagnostic
    };

    static string ConflictMessage(string message)
    {
        const string prefix = "Enum '";
        if (!message.StartsWith(prefix, StringComparison.Ordinal))
        {
            return message;
        }

        var nameEnd = message.IndexOf('\'', prefix.Length);
        return nameEnd > prefix.Length ? EnumConceptFacts.ConflictMessage(message[prefix.Length..nameEnd]) : message;
    }
}
