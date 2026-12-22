// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Globalization;
using Cratis.Screenplay.Generation;
using Cratis.Screenplay.Generation.DotNet;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Cratis.CritterStack.Screenplay;

internal static partial class EnumConceptFacts
{
    internal static string ConflictMessage(string name) => $"Enum '{name}' shares its name with another source type or concept; it is not declared as a concept and its uses keep the plain type name without a concept reference";

    // Positional numbering (0, 1, 2, ...) is left implicit so existing output stays byte-identical; any other valid numbering
    // is carried in full. Numbers must be distinct int32 values, so aliases and wider values cannot be represented.
    static EnumNumbering NumberingOf(INamedTypeSymbol type, EnumDeclarationSyntax declaration)
    {
        var constants = declaration.Members
            .Select(member => type.GetMembers(member.Identifier.ValueText).OfType<IFieldSymbol>().Single().ConstantValue)
            .ToArray();
        if (constants.Any(_ => _ is null))
        {
            return new(null, "a member has no constant value");
        }

        var decimals = constants.Select(_ => Convert.ToDecimal(_, CultureInfo.InvariantCulture)).ToArray();
        if (decimals.Any(_ => _ < int.MinValue || _ > int.MaxValue))
        {
            return new(null, "a member number is outside the 32-bit signed integer range");
        }

        var numbers = decimals.Select(_ => (int)_).ToArray();
        if (numbers.Distinct().Count() != numbers.Length)
        {
            return new(null, "members share a number (aliases)");
        }

        return new(numbers.Select((number, index) => number == index).All(_ => _) ? null : numbers, null);
    }

    static GenerationDiagnostic? OmissionOf(INamedTypeSymbol type, SubjectId subject, Evidence evidence, EnumValues enumValues)
    {
        var (values, numbering) = (enumValues.Values, enumValues.Numbering);
        if (DotNetSymbols.HasAttribute(type, "System.FlagsAttribute"))
        {
            return OmittedEnum(
                CritterStackDiagnosticCodes.FlagsEnumOmitted,
                subject,
                evidence,
                $"Flags enum '{type.Name}' permits combinations that cannot be represented by an enumeration concept; it is not declared as a concept and its uses keep the plain type name without a concept reference");
        }

        if (CanLower(values))
        {
            return numbering.Problem is { } problem
                ? OmittedEnum(
                    CritterStackDiagnosticCodes.EnumNumbersNotPreserved,
                    subject,
                    evidence,
                    $"Enum '{type.Name}' has numbering that cannot be preserved: {problem}; it is not declared as a concept and its uses keep the plain type name without a concept reference")
                : null;
        }

        return OmittedEnum(
            CritterStackDiagnosticCodes.EnumValuesUnsupported,
            subject,
            evidence,
            values.Length == 0
                ? $"Enum '{type.Name}' declares no named values, which an enumeration concept cannot represent; it is not declared as a concept and its uses keep the plain type name without a concept reference"
                : $"Enum '{type.Name}' has values that collide or are not valid Screenplay identifiers after Screenplay naming; it is not declared as a concept and its uses keep the plain type name without a concept reference");
    }

    static ConceptRepresentationFact RepresentationFact(AdapterIdentity adapter, SubjectId subject, Evidence evidence, EnumValues enumValues) => new()
    {
        Id = new FactId { Value = RepresentationFactId(adapter, subject) },
        Subject = subject,
        Evidence = evidence,
        Definition = new ConceptRepresentationDefinition
        {
            Concept = subject,
            Kind = ConceptRepresentationKind.Enumeration,
            EnumerationValues = [.. enumValues.Values],
            EnumerationNumbers = enumValues.Numbering.Numbers
        }
    };

    static EnumDeclarationSyntax? AuthoredDeclaration(INamedTypeSymbol type, DotNetProjectCompilation project) =>
        DotNetSource.AuthoredDeclarationsOf(type, project.AuthoredSyntaxTrees)
            .Where(_ => !DotNetGeneratedSource.IsGenerated(_.SyntaxTree))
            .Select(_ => _.GetSyntax())
            .OfType<EnumDeclarationSyntax>()
            .SingleOrDefault();

    static GenerationDiagnostic OmittedEnum(string code, SubjectId subject, Evidence evidence, string message) => new()
    {
        Code = code,
        Severity = GenerationDiagnosticSeverity.Warning,
        Outcome = GenerationDiagnosticOutcome.Unsupported,
        Subject = subject,
        Source = evidence.Source,
        Message = message
    };

    static string ConceptFactId(AdapterIdentity adapter, SubjectId subject) => $"{adapter.Id}:concept:{subject.Value}";

    static string RepresentationFactId(AdapterIdentity adapter, SubjectId subject) => $"{adapter.Id}:concept-representation:{subject.Value}";

    // Mirrors ScreenplayLowerer (Screenplay.Generation 0.18): an enumeration concept needs at least one value, and every
    // value must remain a distinct, non-reserved Screenplay identifier after its first character is lowercased.
    static bool CanLower(IReadOnlyList<string> values)
    {
        var lowered = values.Select(ScreenplayEnumValue).ToArray();
        return lowered.Length > 0 &&
            lowered.All(IsScreenplayEnumValue) &&
            lowered.Distinct(StringComparer.Ordinal).Count() == lowered.Length;
    }

    static string ScreenplayEnumValue(string value) => value.Length == 0
        ? value
        : $"{char.ToLowerInvariant(value[0])}{value[1..]}";

    static bool IsScreenplayEnumValue(string value) =>
        value.Length > 0 &&
        (value[0] == '_' || char.IsAsciiLetterLower(value[0])) &&
        value.Skip(1).All(_ => _ == '_' || char.IsLetterOrDigit(_)) &&
        !string.Equals(value, "file", StringComparison.Ordinal) &&
        !string.Equals(value, "validate", StringComparison.Ordinal);

    sealed record EnumNumbering(IReadOnlyList<int>? Numbers, string? Problem);

    sealed record EnumValues(string[] Values, EnumNumbering Numbering);
}
