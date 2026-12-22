// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Generation;
using Cratis.Screenplay.Generation.DotNet;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Cratis.CritterStack.Screenplay.Wolverine;

internal static partial class WolverineFacts
{
    // A closed list: warning about every unrecognized session call would warn about ordinary code.
    static readonly string[] _unreadEventStoreOperations =
    [
        "ArchiveStream", "UnArchiveStream", "TombstoneStream", "AppendExclusive", "OverwriteEvent",
        "CompletelyReplaceEvent", "CompactStreamAsync", "AssignTagWhere"
    ];

    // The combined adapter keeps what it recognizes and says what it did not read. The independent adapter omits instead.
    static void AddUnreadConsequenceDiagnostics(WolverineFactScope scope, IMethodSymbol method, SubjectId subject)
    {
        if (scope.NativeContext is not null)
        {
            return;
        }

        AddEventStoreOperationDiagnostic(scope, method, subject);
    }

    static void AddEventStoreOperationDiagnostic(WolverineFactScope scope, IMethodSymbol method, SubjectId subject)
    {
        var calls = WolverineMethodSyntax.Declarations(method, scope.Project)
            .SelectMany(declaration => declaration.Declaration.DescendantNodes().OfType<InvocationExpressionSyntax>()
                .Select(invocation => (Invocation: invocation, Name: UnreadEventStoreOperation(invocation, declaration.SemanticModel))))
            .Where(call => call.Name is not null)
            .ToArray();
        if (calls.Length == 0)
        {
            return;
        }

        var names = string.Join(", ", calls.Select(call => $"'{call.Name}'").Distinct(StringComparer.Ordinal));
        AddUnreadConsequence(scope, method, subject, calls[0].Invocation, new(
            WolverineDiagnosticCodes.EventStoreOperationOmitted,
            GenerationDiagnosticOutcome.Unsupported,
            $"'{method.ContainingType.Name}.{method.Name}' writes to the event store through {names}, which is not represented in the generated model"));
    }

    static string? UnreadEventStoreOperation(InvocationExpressionSyntax invocation, SemanticModel model)
    {
        if (model.GetSymbolInfo(invocation).Symbol is not IMethodSymbol symbol)
        {
            return null;
        }

        var called = symbol.ReducedFrom ?? symbol;
        var contract = DotNetSubjectIds.MetadataName(called.ContainingType.OriginalDefinition);
        return (contract == WellKnownTypes.JasperFxEventStoreOperations || contract == WellKnownTypes.MartenEventStoreOperations) &&
            _unreadEventStoreOperations.Contains(called.Name, StringComparer.Ordinal)
                ? called.Name
                : null;
    }

    static void AddUnreadConsequence(
        WolverineFactScope scope,
        IMethodSymbol method,
        SubjectId subject,
        SyntaxNode node,
        UnreadConsequence consequence) =>
        scope.Diagnostics.Add(new()
        {
            Code = consequence.Code,
            Severity = GenerationDiagnosticSeverity.Warning,
            Outcome = consequence.Outcome,
            Message = consequence.Message,
            Source = CritterStackSource.RangeForProject(node.GetLocation(), scope.Project) ??
                MethodEvidence(method, scope.Project, scope.Adapter, EvidenceStrength.Exact, consequence.Message).Source,
            Subject = subject
        });

    sealed record UnreadConsequence(string Code, GenerationDiagnosticOutcome Outcome, string Message);
}
