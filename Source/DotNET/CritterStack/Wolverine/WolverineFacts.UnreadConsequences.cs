// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Generation;
using Cratis.Screenplay.Generation.DotNet;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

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
        AddUnreadOutgoingMessagesDiagnostic(scope, method, subject);
        AddSideEffectDiagnostic(scope, method, subject);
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

    static void AddUnreadOutgoingMessagesDiagnostic(WolverineFactScope scope, IMethodSymbol method, SubjectId subject)
    {
        var slots = OutgoingMessageSlots(method);
        var unread = WolverineMethodSyntax.Declarations(method, scope.Project)
            .SelectMany(declaration => UnreadOutgoingReturns(declaration.Declaration, declaration.SemanticModel, slots, scope.Project))
            .FirstOrDefault();
        if (unread is null)
        {
            return;
        }

        AddUnreadConsequence(scope, method, subject, unread, new(
            WolverineDiagnosticCodes.OutgoingMessagesUnresolved,
            GenerationDiagnosticOutcome.Unknown,
            $"'{method.ContainingType.Name}.{method.Name}' returns Wolverine OutgoingMessages that cannot be read from source, so messages it sends may be missing from the generated model"));
    }

    static IEnumerable<ExpressionSyntax> UnreadOutgoingReturns(
        MethodDeclarationSyntax declaration,
        SemanticModel model,
        int[] slots,
        DotNetProjectCompilation project)
    {
        var branches = WolverineReturnTypes.ReturnedExpressions(declaration)
            .SelectMany(expression => ReturnBranches(expression, model))
            .Where(returned => !IsNullOrDefault(returned))
            .SelectMany(returned => slots.SelectMany(slot => SlotBranches(returned, slot, model)
                .Select(branch => (Returned: returned, Branch: branch))))
            .ToArray();
        var returnedUses = branches.Select(_ => _.Branch).OfType<IdentifierNameSyntax>().Select(identifier => identifier.Span).ToHashSet();
        return branches
            .Where(_ => _.Branch is null ||
                (!IsProvablyEmptyOutgoing(_.Branch, declaration, model, returnedUses) &&
                !(ReturnedCollection(_.Branch, declaration, model, returnedUses) is { } collection &&
                    IsResolvedOutgoingCollection(collection, model, project))))
            .Select(_ => _.Branch ?? _.Returned);
    }

    static bool IsProvablyEmptyOutgoing(
        ExpressionSyntax expression,
        MethodDeclarationSyntax declaration,
        SemanticModel model,
        HashSet<TextSpan> returnedUses)
    {
        if (expression is not IdentifierNameSyntax identifier)
        {
            return IsEmptyOutgoingValue(expression, model);
        }

        return model.GetSymbolInfo(identifier).Symbol is ILocalSymbol { RefKind: RefKind.None } local &&
            local.DeclaringSyntaxReferences.SingleOrDefault()?.GetSyntax() is VariableDeclaratorSyntax { Initializer.Value: var initializer } &&
            IsEmptyOutgoingValue(WolverineReturnTypes.UnwrapExpression(initializer, model), model) &&
            declaration.DescendantNodes().OfType<IdentifierNameSyntax>().All(use =>
                returnedUses.Contains(use.Span) || !SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(use).Symbol, local));
    }

    static bool IsEmptyOutgoingValue(ExpressionSyntax expression, SemanticModel model) =>
        IsNullOrDefault(expression) ||
        (expression is BaseObjectCreationExpressionSyntax { Initializer: null } creation &&
            creation.ArgumentList?.Arguments.Count is null or 0 &&
            IsOutgoingMessagesCollection(model.GetTypeInfo(creation).Type));

    static bool IsNullOrDefault(ExpressionSyntax expression) =>
        expression is DefaultExpressionSyntax ||
        expression.IsKind(SyntaxKind.NullLiteralExpression) ||
        expression.IsKind(SyntaxKind.DefaultLiteralExpression);

    static void AddSideEffectDiagnostic(WolverineFactScope scope, IMethodSymbol method, SubjectId subject)
    {
        var effects = WolverineReturnConsequences.Classify(method, scope.Project, isHttpEndpoint: false, aggregateWorkflow: false, hasEventStream: false)
            .Where(consequence => consequence.Kind == WolverineReturnConsequenceKind.SideEffect && consequence.MartenOperation is null)
            .Select(consequence => consequence.Type)
            .OfType<INamedTypeSymbol>()
            .Where(type => !IsFrameworkSideEffect(type))
            .Select(type => $"'{type.Name}'")
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        if (effects.Length == 0)
        {
            return;
        }

        var declaration = WolverineMethodSyntax.Declarations(method, scope.Project).Select(_ => _.Declaration).FirstOrDefault();
        if (declaration is null)
        {
            return;
        }

        AddUnreadConsequence(scope, method, subject, declaration.ReturnType, new(
            WolverineDiagnosticCodes.SideEffectOmitted,
            GenerationDiagnosticOutcome.Unsupported,
            $"'{method.ContainingType.Name}.{method.Name}' returns the side effect {string.Join(", ", effects)}, which is not represented in the generated model"));
    }

    // Every IMartenOp is left alone, including hand-written ones, as are the types Wolverine and Marten ship.
    static bool IsFrameworkSideEffect(INamedTypeSymbol type)
    {
        var @namespace = type.ContainingNamespace?.ToDisplayString() ?? string.Empty;
        return IsMartenType(type) ||
            @namespace == "Wolverine" ||
            @namespace.StartsWith("Wolverine.", StringComparison.Ordinal) ||
            WolverineReturnTypes.IsAssignableTo(type, WellKnownTypes.WolverineMartenOp);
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
