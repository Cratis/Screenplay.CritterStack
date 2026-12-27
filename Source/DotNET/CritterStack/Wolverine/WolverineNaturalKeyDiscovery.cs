// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Generation;
using Cratis.Screenplay.Generation.DotNet;
using Microsoft.CodeAnalysis;

namespace Cratis.CritterStack.Screenplay.Wolverine;

static class WolverineNaturalKeyDiscovery
{
    public static bool HasKey(INamedTypeSymbol aggregate) =>
        Properties(aggregate).Any(property => DotNetSymbols.HasAttributeAssignableTo(property, WellKnownTypes.JasperFxNaturalKeyAttribute));

    public static void AddDiagnostics(WolverineFactScope scope, INamedTypeSymbol aggregate)
    {
        foreach (var (property, attribute) in AuthoredKeys(aggregate, scope.Project))
        {
            var diagnostic = DiagnosticFor(scope, property, attribute);
            if (!scope.Diagnostics.Exists(existing => IsNaturalKeyDiagnostic(existing) &&
                existing.Subject == diagnostic.Subject && existing.Source == diagnostic.Source && existing.Message == diagnostic.Message))
            {
                scope.Diagnostics.Add(diagnostic);
            }
        }

        OrderDiagnostics(scope.Diagnostics);
    }

    static IEnumerable<(IPropertySymbol Property, AttributeData Attribute)> AuthoredKeys(INamedTypeSymbol aggregate, DotNetProjectCompilation project)
    {
        foreach (var property in Properties(aggregate))
        {
            if (WolverineReadModelParameters.AttributeFor(property, project, WellKnownTypes.JasperFxNaturalKeyAttribute) is { } attribute)
            {
                yield return (property, attribute);
            }
        }
    }

    static IEnumerable<IPropertySymbol> Properties(INamedTypeSymbol aggregate)
    {
        for (var type = aggregate; type is not null; type = type.BaseType)
        {
            foreach (var property in type.GetMembers().OfType<IPropertySymbol>())
            {
                yield return property;
            }
        }
    }

    static GenerationDiagnostic DiagnosticFor(WolverineFactScope scope, IPropertySymbol property, AttributeData attribute) => new()
    {
        Code = WolverineDiagnosticCodes.NaturalKeyIdentityOmitted,
        Severity = GenerationDiagnosticSeverity.Information,
        Outcome = GenerationDiagnosticOutcome.Unsupported,
        Message = $"The natural-key identity of aggregate '{property.ContainingType.Name}' property '{property.Name}' cannot be represented without guessing a stream identity; existing surrogate-id handling is retained",
        Source = WolverineReadModelParameters.SourceOf(attribute, scope.Project),
        Subject = scope.Subjects.SubjectForType(scope.Project, property.ContainingType)
    };

    static bool IsNaturalKeyDiagnostic(GenerationDiagnostic diagnostic) =>
        diagnostic.Code == WolverineDiagnosticCodes.NaturalKeyIdentityOmitted;

    static void OrderDiagnostics(List<GenerationDiagnostic> diagnostics)
    {
        var ordered = diagnostics.Where(IsNaturalKeyDiagnostic)
            .OrderBy(diagnostic => diagnostic.Subject?.Value, StringComparer.Ordinal)
            .ThenBy(diagnostic => diagnostic.Source?.Path, StringComparer.Ordinal)
            .ThenBy(diagnostic => diagnostic.Source?.StartLine)
            .ThenBy(diagnostic => diagnostic.Source?.StartColumn)
            .ToArray();
        diagnostics.RemoveAll(IsNaturalKeyDiagnostic);
        diagnostics.AddRange(ordered);
    }
}
