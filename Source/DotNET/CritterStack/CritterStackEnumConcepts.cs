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
    /// Adds yielding enum concept declarations, representations and target omissions for observed member type uses.
    /// </summary>
    /// <param name="context">The analysis context.</param>
    /// <param name="contribution">The contribution holding the observed member type uses and declarations.</param>
    /// <returns>The contribution enriched with enum concepts, omissions and diagnostics.</returns>
    public static AdapterContribution AddToAtomic(DotNetAnalysisContext context, AdapterContribution contribution)
    {
        // A wrapped collection element (List<E?>, E[][]) is not an enum use here. Generation would omit its target when another
        // member nominates the same enum, so those uses are withheld from it.
        var offered = contribution with { Facts = [.. contribution.Facts.Where(fact => !IsWrappedElementUse(fact))] };
        var result = DotNetEnumConceptFacts.AddToAtomic(context, offered);
        var observed = new HashSet<GenerationFact>(offered.Facts, ReferenceEqualityComparer.Instance);
        var kept = new HashSet<GenerationFact>(result.Facts, ReferenceEqualityComparer.Instance);
        return Preserve(contribution, result with
        {
            Facts =
            [
                .. contribution.Facts.Where(fact => IsWrappedElementUse(fact) || kept.Contains(fact)),
                .. result.Facts.Where(fact => !observed.Contains(fact)).Select(Translate)
            ]
        });
    }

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

    static bool IsWrappedElementUse(GenerationFact fact) =>
        fact is ArtifactMemberTypeUseFact use &&
        use.Definition.Type.Shape.SkipWhile(kind => kind != TypeUseShapeKind.Collection).Skip(1).Any(kind => kind != TypeUseShapeKind.Named);

    static GenerationFact Translate(GenerationFact fact) => fact switch
    {
        ArtifactDeclarationFact { Definition.NameConflictYield: { } nameYield } declaration => declaration with
        {
            Definition = declaration.Definition with { NameConflictYield = nameYield with { Diagnostic = Translate(nameYield.Diagnostic) } }
        },
        TypeUseTargetOmittedFact omitted => omitted with
        {
            Definition = omitted.Definition with { Diagnostic = Translate(omitted.Definition.Diagnostic) }
        },
        _ => fact
    };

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
        return nameEnd > prefix.Length
            ? $"Enum '{message[prefix.Length..nameEnd]}' shares its name with another source type or concept; it is not declared as a concept and its uses keep the plain type name without a concept reference"
            : message;
    }
}
