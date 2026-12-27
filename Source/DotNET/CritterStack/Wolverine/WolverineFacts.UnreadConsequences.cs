// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Generation;
using Cratis.Screenplay.Generation.DotNet;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.Text;

namespace Cratis.CritterStack.Screenplay.Wolverine;

sealed record WolverineUnreadScope(
    DotNetProjectCompilation Project,
    AdapterIdentity Adapter,
    List<GenerationDiagnostic> Diagnostics,
    SubjectId Subject);

internal static partial class WolverineFacts
{
    // Closed lists: warning about every unrecognized session call would warn about ordinary code.
    static readonly UnreadOperationFamily _eventStoreWrites = new(
        [WellKnownTypes.JasperFxEventStoreOperations, WellKnownTypes.MartenEventStoreOperations, WellKnownTypes.WolverineStartStreamOperation],
        [
            "With", "ArchiveStream", "UnArchiveStream", "TombstoneStream", "AppendExclusive", "OverwriteEvent",
            "CompletelyReplaceEvent", "CompactStreamAsync", "AssignTagWhere", "WriteToAggregate", "WriteExclusivelyToAggregate"
        ],
        WolverineDiagnosticCodes.EventStoreOperationOmitted,
        "writes to the event store");

    static readonly UnreadOperationFamily _documentHardDeletes = new(
        [WellKnownTypes.MartenDocumentOperations],
        ["HardDelete", "HardDeleteWhere"],
        WolverineDiagnosticCodes.DocumentDeleteOmitted,
        "deletes documents");

    static readonly string[] _messageCapturingStages = ["before", "load"];

    internal static void AddUnreadEntryPointDiagnostics(WolverineUnreadScope scope, IMethodSymbol method)
    {
        AddUnreadOperationDiagnostic(scope, method, _eventStoreWrites);
        AddUnreadOperationDiagnostic(scope, method, _documentHardDeletes);
        AddUnreadOutgoingMessagesDiagnostic(scope, method);
        AddSideEffectDiagnostic(scope, method);
    }

    // The combined adapter keeps what it recognizes and says what it did not read. The independent adapter omits instead.
    static void AddUnreadConsequenceDiagnostics(
        WolverineFactScope scope,
        IMethodSymbol method,
        SubjectId subject,
        IReadOnlyList<WolverineCompoundStage> stages)
    {
        if (scope.NativeContext is not null)
        {
            return;
        }

        var unread = new WolverineUnreadScope(scope.Project, scope.Adapter, scope.Diagnostics, subject);
        AddUnreadEntryPointDiagnostics(unread, method);
        AddUnreadStageDiagnostics(unread, method, stages);
        AddUnselectedStageOutgoingDiagnostics(scope, unread, method, stages);
    }

    // Wolverine also captures from before and load methods that are not among the stages read for facts.
    static void AddUnselectedStageOutgoingDiagnostics(
        WolverineFactScope scope,
        WolverineUnreadScope unread,
        IMethodSymbol entryPoint,
        IReadOnlyList<WolverineCompoundStage> stages)
    {
        var read = stages.Select(stage => stage.Method)
            .Concat(WolverineCompoundStages.ValidationMethodsFor(entryPoint, scope.Project))
            .ToHashSet<IMethodSymbol>(SymbolEqualityComparer.Default);
        var unselected = UnmatchedBeforeStagesFor(scope, entryPoint)
            .Concat(WolverineCompoundStages.OwnBeforeStagesFor(entryPoint, scope.Project, IsHttpEndpoint(entryPoint)))
            .Where(stage => CapturesReturnedMessages(stage) && !read.Contains(stage.Method))
            .DistinctBy(stage => stage.Method, SymbolEqualityComparer.Default);
        foreach (var stage in unselected)
        {
            AddUnreadOutgoingMessagesDiagnostic(unread, stage.Method);
        }
    }

    // Wolverine does not run a stage's side effects, and only captures the messages of stages that run before the handler.
    static void AddUnreadStageDiagnostics(WolverineUnreadScope scope, IMethodSymbol entryPoint, IReadOnlyList<WolverineCompoundStage> stages)
    {
        var validations = WolverineCompoundStages.ValidationMethodsFor(entryPoint, scope.Project)
            .Select(method => new WolverineCompoundStage(method, "before"));
        foreach (var stage in stages.Concat(validations))
        {
            AddUnreadOperationDiagnostic(scope, stage.Method, _eventStoreWrites);
            AddUnreadOperationDiagnostic(scope, stage.Method, _documentHardDeletes);
            if (stage.IsFailurePath || CapturesReturnedMessages(stage))
            {
                AddUnreadOutgoingMessagesDiagnostic(scope, stage.Method);
            }
        }
    }

    // Discovery passes the defining part of a partial method, which has no body to read.
    static IEnumerable<(MethodDeclarationSyntax Declaration, SemanticModel SemanticModel)> ScannedDeclarations(
        IMethodSymbol method,
        DotNetProjectCompilation project) =>
        WolverineMethodSyntax.Declarations(method.PartialImplementationPart ?? method, project);

    static void AddUnreadOperationDiagnostic(WolverineUnreadScope scope, IMethodSymbol method, UnreadOperationFamily family)
    {
        var calls = ScannedDeclarations(method, scope.Project)
            .SelectMany(declaration => ReachableInvocations(declaration.Declaration, declaration.SemanticModel)
                .Select(invocation => (
                    Invocation: invocation,
                    Name: IsUnusedStreamStart(invocation, declaration.SemanticModel, scope.Project)
                        ? null
                        : UnreadOperation(invocation, declaration.SemanticModel, family) ??
                            UnreadStreamStart(invocation, declaration.SemanticModel, family, scope.Project))))
            .Where(call => call.Name is not null)
            .ToArray();
        if (calls.Length == 0)
        {
            return;
        }

        var names = string.Join(", ", calls.Select(call => $"'{call.Name}'").Distinct(StringComparer.Ordinal));
        AddUnreadConsequence(scope, method, calls[0].Invocation, new(
            family.Code,
            GenerationDiagnosticOutcome.Unsupported,
            $"'{method.ContainingType.Name}.{method.Name}' {family.Action} through {names}, which is not represented in the generated model"));
    }

    // A local function that nothing references never runs. Lambdas are kept: silence would hide a real write.
    static IEnumerable<InvocationExpressionSyntax> ReachableInvocations(MethodDeclarationSyntax declaration, SemanticModel model)
    {
        var references = declaration.DescendantNodes().OfType<SimpleNameSyntax>()
            .Select(name => (Name: name, Function: model.GetSymbolInfo(name).Symbol as IMethodSymbol))
            .Where(reference => reference.Function?.MethodKind == MethodKind.LocalFunction)
            .ToArray();
        var reachable = new HashSet<LocalFunctionStatementSyntax>();
        bool IsReachable(SyntaxNode node) => node.Ancestors().OfType<LocalFunctionStatementSyntax>().All(reachable.Contains);
        bool IsReferenced(LocalFunctionStatementSyntax function)
        {
            var symbol = model.GetDeclaredSymbol(function);
            return references.Any(reference =>
                !function.Span.Contains(reference.Name.Span) &&
                SymbolEqualityComparer.Default.Equals(reference.Function!.OriginalDefinition, symbol) &&
                IsReachable(reference.Name));
        }

        var functions = declaration.DescendantNodes().OfType<LocalFunctionStatementSyntax>().ToArray();
        int reachedBefore;
        do
        {
            reachedBefore = reachable.Count;
            reachable.UnionWith([.. functions.Where(IsReferenced)]);
        }
        while (reachable.Count > reachedBefore);

        return declaration.DescendantNodes().OfType<InvocationExpressionSyntax>().Where(IsReachable);
    }

    static string? UnreadOperation(InvocationExpressionSyntax invocation, SemanticModel model, UnreadOperationFamily family)
    {
        if (model.GetSymbolInfo(invocation).Symbol is not IMethodSymbol symbol)
        {
            return null;
        }

        var called = symbol.ReducedFrom ?? symbol;
        var contract = DotNetSubjectIds.MetadataName(called.ContainingType.OriginalDefinition);
        return family.Contracts.Contains(contract, StringComparer.Ordinal) &&
            family.Names.Contains(called.Name, StringComparer.Ordinal)
                ? called.Name
                : null;
    }

    /// <summary>
    /// Names a stream start that is given its events as an array rather than as separate values, which are not read.
    /// </summary>
    static string? UnreadStreamStart(
        InvocationExpressionSyntax invocation,
        SemanticModel model,
        UnreadOperationFamily family,
        DotNetProjectCompilation project) =>
        family == _eventStoreWrites &&
        model.GetOperation(invocation) is IInvocationOperation operation &&
        operation.Arguments.Any(argument => argument.ArgumentKind == ArgumentKind.Explicit &&
            string.Equals(argument.Parameter?.Name, "events", StringComparison.Ordinal)) &&
        IsStreamStartFactory(invocation, model, project)
            ? operation.TargetMethod.Name
            : null;

    static void AddUnreadOutgoingMessagesDiagnostic(WolverineUnreadScope scope, IMethodSymbol method)
    {
        var slots = OutgoingMessageSlots(method);
        var unread = ScannedDeclarations(method, scope.Project)
            .SelectMany(declaration => UnreadOutgoingReturns(declaration.Declaration, declaration.SemanticModel, slots, scope.Project))
            .FirstOrDefault();
        if (unread is null)
        {
            return;
        }

        AddUnreadConsequence(scope, method, unread, new(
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
            .SelectMany(expression => WarningBranches(expression, model))
            .Where(returned => !IsNullOrDefault(returned, model))
            .SelectMany(returned => slots.SelectMany(slot => SlotBranches(returned, slot, model)
                .SelectMany(branch => SlotWarningBranches(branch, model))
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

    static IEnumerable<ExpressionSyntax?> SlotWarningBranches(ExpressionSyntax? branch, SemanticModel model)
    {
        if (branch is null)
        {
            return [null];
        }

        return WarningBranches(branch, model);
    }

    static IEnumerable<ExpressionSyntax> WarningBranches(ExpressionSyntax expression, SemanticModel model) =>
        ReturnBranches(UnwrapForWarning(expression, model), model).SelectMany(branch =>
        {
            var value = UnwrapForWarning(branch, model);
            return value == branch ? [branch] : WarningBranches(value, model);
        });

    // Only the warning looks through these. Unwrapping them for facts as well could change the generated model.
    static ExpressionSyntax UnwrapForWarning(ExpressionSyntax expression, SemanticModel model)
    {
        var value = WolverineReturnTypes.UnwrapExpression(expression, model);
        if (value is PostfixUnaryExpressionSyntax suppressed && suppressed.IsKind(SyntaxKind.SuppressNullableWarningExpression))
        {
            return UnwrapForWarning(suppressed.Operand, model);
        }

        return value is BaseObjectCreationExpressionSyntax { ArgumentList.Arguments: [var argument] } creation &&
            IsValueTaskOfResult(model.GetSymbolInfo(creation).Symbol as IMethodSymbol)
                ? UnwrapForWarning(argument.Expression, model)
                : value;
    }

    static bool IsValueTaskOfResult(IMethodSymbol? constructor) =>
        constructor is { Parameters: [var parameter], ContainingType: { TypeArguments: [var result] } type } &&
        DotNetSubjectIds.MetadataName(type.OriginalDefinition) == "System.Threading.Tasks.ValueTask`1" &&
        SymbolEqualityComparer.Default.Equals(parameter.Type, result);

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
            IsEmptyOutgoingValue(UnwrapForWarning(initializer, model), model) &&
            declaration.DescendantNodes().OfType<IdentifierNameSyntax>().All(use =>
                returnedUses.Contains(use.Span) || !SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(use).Symbol, local));
    }

    static bool IsEmptyOutgoingValue(ExpressionSyntax expression, SemanticModel model) =>
        IsNullOrDefault(expression, model) ||
        (expression is BaseObjectCreationExpressionSyntax { Initializer: null } creation &&
            creation.ArgumentList?.Arguments.Count is null or 0 &&
            IsOutgoingMessagesCollection(model.GetTypeInfo(creation).Type));

    // A default of another type that a user-defined operator converts can still produce messages.
    static bool IsNullOrDefault(ExpressionSyntax expression, SemanticModel model) =>
        (expression is DefaultExpressionSyntax ||
         expression.IsKind(SyntaxKind.NullLiteralExpression) ||
         expression.IsKind(SyntaxKind.DefaultLiteralExpression)) &&
        !model.GetConversion(expression).IsUserDefined;

    static void AddSideEffectDiagnostic(WolverineUnreadScope scope, IMethodSymbol method)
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

        var declaration = ScannedDeclarations(method, scope.Project).Select(_ => _.Declaration).FirstOrDefault();
        if (declaration is null)
        {
            return;
        }

        AddUnreadConsequence(scope, method, declaration.ReturnType, new(
            WolverineDiagnosticCodes.SideEffectOmitted,
            GenerationDiagnosticOutcome.Unsupported,
            $"'{method.ContainingType.Name}.{method.Name}' returns the side effect {string.Join(", ", effects)}, which is not represented in the generated model"));
    }

    // Every IMartenOp is left alone, including hand-written ones, as is every type declared in a Wolverine or Marten namespace.
    static bool IsFrameworkSideEffect(INamedTypeSymbol type)
    {
        var @namespace = type.ContainingNamespace?.ToDisplayString() ?? string.Empty;
        return IsMartenType(type) ||
            @namespace == "Wolverine" ||
            @namespace.StartsWith("Wolverine.", StringComparison.Ordinal) ||
            WolverineReturnTypes.IsAssignableTo(type, WellKnownTypes.WolverineMartenOp);
    }

    static void AddUnreadConsequence(
        WolverineUnreadScope scope,
        IMethodSymbol method,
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
            Subject = scope.Subject
        });

    sealed record UnreadOperationFamily(string[] Contracts, string[] Names, string Code, string Action);

    sealed record UnreadConsequence(string Code, GenerationDiagnosticOutcome Outcome, string Message);
}
