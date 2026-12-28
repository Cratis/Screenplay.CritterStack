// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Generation.DotNet;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Cratis.CritterStack.Screenplay.Wolverine;

internal static partial class WolverineFacts
{
    static bool HasDocumentPersistence(
        IMethodSymbol method,
        DotNetProjectCompilation project,
        WolverineProvedDocumentOperation? provedDocument = null,
        WolverineProvedSessionWrites? provedWrites = null) =>
        WolverineMethodSyntax.Declarations(method, project).Any(declaration =>
            declaration.Declaration.DescendantNodes()
                .OfType<InvocationExpressionSyntax>()
                .Where(invocation => provedDocument?.Contains(invocation) != true && provedWrites?.Contains(invocation) != true)
                .Select(invocation => declaration.SemanticModel.GetSymbolInfo(invocation).Symbol as IMethodSymbol)
                .Any(invoked => invoked is not null &&
                                _documentPersistenceMethods.Contains(invoked.Name) &&
                                IsPersistenceNamespace(invoked)));

    static IEnumerable<(INamedTypeSymbol Type, InvocationExpressionSyntax Invocation)> DocumentDeletes(IMethodSymbol method, DotNetProjectCompilation project)
    {
        foreach (var (declaration, semanticModel) in WolverineMethodSyntax.Declarations(method, project))
        {
            foreach (var invocation in declaration.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                if (DeletedDocumentType(invocation, semanticModel) is { } documentType)
                {
                    yield return (documentType, invocation);
                }
            }
        }
    }

    static INamedTypeSymbol? DeletedDocumentType(InvocationExpressionSyntax invocation, SemanticModel semanticModel) =>
        semanticModel.GetSymbolInfo(invocation).Symbol is IMethodSymbol invoked &&
        string.Equals(invoked.Name, "Delete", StringComparison.Ordinal) &&
        IsPersistenceNamespace(invoked)
            ? invoked.TypeArguments.FirstOrDefault() as INamedTypeSymbol
            : null;

    static IEnumerable<ITypeSymbol> PersistenceEvents(StateChangeInputs inputs, bool returnsStoreCollection)
    {
        var (method, project) = (inputs.Method, inputs.Project);
        var declarations = returnsStoreCollection ? ScannedDeclarations(method, project) : WolverineMethodSyntax.Declarations(method, project);
        foreach (var (declaration, semanticModel) in declarations)
        {
            foreach (var eventType in AppendedEvents(declaration, semanticModel, inputs))
            {
                yield return eventType;
            }

            foreach (var eventType in AssignedEvents(declaration, semanticModel, project))
            {
                yield return eventType;
            }

            foreach (var eventType in AddedEvents(declaration, semanticModel, project))
            {
                yield return eventType;
            }

            foreach (var eventType in CollectionExpressionEvents(declaration, semanticModel, project))
            {
                yield return eventType;
            }
        }
    }

    static IEnumerable<INamedTypeSymbol> AppendedEvents(
        MethodDeclarationSyntax declaration,
        SemanticModel semanticModel,
        StateChangeInputs inputs) =>
        declaration.DescendantNodes()
            .OfType<InvocationExpressionSyntax>()
            .Where(invocation => !IsExactEventStreamAppend(invocation, semanticModel, inputs.Project) &&
                IsPersistenceAppend(invocation, semanticModel) &&
                (!inputs.ReadsOnlyStoredArguments || !IsUnusedStreamStart(invocation, semanticModel, inputs.Project)))
            .SelectMany(invocation => invocation.ArgumentList.Arguments)
            .Where(argument => !IsConvertedStreamIdentity(argument.Expression, semanticModel))
            .Select(argument => AuthoredEventType(semanticModel.GetTypeInfo(argument.Expression).Type, inputs.Project))
            .OfType<INamedTypeSymbol>()
            .Where(eventType => !SymbolEqualityComparer.Default.Equals(eventType, inputs.Method.ContainingType));

    /// <summary>Determines whether an argument is converted to a stream identity, so it names a stream and is not an event.</summary>
    static bool IsConvertedStreamIdentity(ExpressionSyntax argument, SemanticModel model) =>
        model.GetTypeInfo(argument).ConvertedType is { } converted &&
        (converted.SpecialType == SpecialType.System_String ||
         string.Equals(converted.ToDisplayString(), "System.Guid", StringComparison.Ordinal));

    static bool IsStreamStartFactory(InvocationExpressionSyntax invocation, SemanticModel model, DotNetProjectCompilation project) =>
        model.GetSymbolInfo(invocation).Symbol is IMethodSymbol factory &&
        string.Equals(factory.Name, "StartStream", StringComparison.Ordinal) &&
        IsExactNativeType(factory.ContainingType, WellKnownTypes.WolverineMartenOps, project);

    static bool IsStreamStartWith(InvocationExpressionSyntax invocation, SemanticModel model, DotNetProjectCompilation project) =>
        model.GetSymbolInfo(invocation).Symbol is IMethodSymbol method &&
        string.Equals(method.Name, "With", StringComparison.Ordinal) &&
        IsExactNativeType(method.ContainingType, WellKnownTypes.WolverineStartStreamOperation, project);

    /// <summary>
    /// Determines whether a <c>MartenOps.StartStream</c> operation, including any <c>With</c> calls on it, is provably never
    /// used. These calls only describe the write, so such an operation stores nothing.
    /// </summary>
    static bool IsUnusedStreamStart(InvocationExpressionSyntax invocation, SemanticModel model, DotNetProjectCompilation project)
    {
        var factory = invocation;
        while (factory.Expression is MemberAccessExpressionSyntax access &&
            WithoutParentheses(access.Expression) is InvocationExpressionSyntax receiver &&
            IsStreamStartWith(factory, model, project))
        {
            factory = receiver;
        }

        return IsStreamStartFactory(factory, model, project) && IsUnusedValue(WithParentheses(OutermostStreamStart(factory, model, project)), model);
    }

    static InvocationExpressionSyntax OutermostStreamStart(
        InvocationExpressionSyntax factory,
        SemanticModel model,
        DotNetProjectCompilation project)
    {
        var outermost = factory;
        while (WithParentheses(outermost).Parent is MemberAccessExpressionSyntax { Parent: InvocationExpressionSyntax call } &&
            IsStreamStartWith(call, model, project))
        {
            outermost = call;
        }

        return outermost;
    }

    static ExpressionSyntax WithoutParentheses(ExpressionSyntax expression) =>
        expression is ParenthesizedExpressionSyntax parenthesized ? WithoutParentheses(parenthesized.Expression) : expression;

    static ExpressionSyntax WithParentheses(ExpressionSyntax expression) =>
        expression.Parent is ParenthesizedExpressionSyntax parenthesized ? WithParentheses(parenthesized) : expression;

    /// <summary>A user-defined conversion to the type of a local is authored code, which can use the value.</summary>
    static bool IsUnusedValue(ExpressionSyntax value, SemanticModel model) =>
        value.Parent switch
        {
            ExpressionStatementSyntax => true,
            AssignmentExpressionSyntax { Parent: ExpressionStatementSyntax } assignment =>
                model.GetSymbolInfo(assignment.Left).Symbol is IDiscardSymbol,
            EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax { Parent.Parent: LocalDeclarationStatementSyntax } declarator } =>
                !model.GetConversion(value).IsUserDefined && IsUnmentionedLocal(declarator, model),
            _ => false
        };

    static bool IsUnmentionedLocal(VariableDeclaratorSyntax declarator, SemanticModel model) =>
        model.GetDeclaredSymbol(declarator) is { } local &&
        declarator.FirstAncestorOrSelf<MethodDeclarationSyntax>() is { } method &&
        !method.DescendantNodes()
            .OfType<IdentifierNameSyntax>()
            .Any(name => SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(name).Symbol, local));

    static IEnumerable<INamedTypeSymbol> AssignedEvents(
        MethodDeclarationSyntax declaration,
        SemanticModel semanticModel,
        DotNetProjectCompilation project) =>
        declaration.DescendantNodes()
            .OfType<AssignmentExpressionSyntax>()
            .Where(assignment => IsStoreCollectionAddition(assignment, semanticModel))
            .Select(assignment => AuthoredEventType(semanticModel.GetTypeInfo(assignment.Right).Type, project))
            .OfType<INamedTypeSymbol>();

    static bool IsStoreCollectionAddition(AssignmentExpressionSyntax assignment, SemanticModel model) =>
        assignment.IsKind(SyntaxKind.AddAssignmentExpression) && IsEventCollectionType(model.GetTypeInfo(assignment.Left).Type);

    static IEnumerable<INamedTypeSymbol> AddedEvents(
        MethodDeclarationSyntax declaration,
        SemanticModel semanticModel,
        DotNetProjectCompilation project) =>
        declaration.DescendantNodes()
            .OfType<InvocationExpressionSyntax>()
            .Where(invocation => WolverineProductionLinks.IsInHandlerBody(invocation, declaration))
            .Select(invocation => AddedEvent(invocation, semanticModel, project))
            .OfType<INamedTypeSymbol>();

    static INamedTypeSymbol? AddedEvent(
        InvocationExpressionSyntax invocation,
        SemanticModel model,
        DotNetProjectCompilation project) =>
        invocation is { Expression: MemberAccessExpressionSyntax access, ArgumentList.Arguments: [var argument] } &&
        IsEventCollectionType(model.GetTypeInfo(access.Expression).Type) &&
        model.GetOperation(invocation) is IInvocationOperation { TargetMethod: { IsStatic: false } target } &&
        string.Equals(target.Name, "Add", StringComparison.Ordinal)
            ? ReadableStoreEventType(model.GetTypeInfo(argument.Expression).Type, project)
            : null;

    static IEnumerable<INamedTypeSymbol> CollectionExpressionEvents(
        MethodDeclarationSyntax declaration,
        SemanticModel semanticModel,
        DotNetProjectCompilation project) =>
        declaration.DescendantNodes()
            .OfType<CollectionExpressionSyntax>()
            .Where(collection => IsEventCollectionType(semanticModel.GetTypeInfo(collection).ConvertedType))
            .SelectMany(collection => collection.Elements.OfType<ExpressionElementSyntax>())
            .Select(element => AuthoredEventType(semanticModel.GetTypeInfo(element.Expression).Type, project))
            .OfType<INamedTypeSymbol>();

    static bool IsExactEventStreamAppend(InvocationExpressionSyntax invocation, SemanticModel semanticModel, DotNetProjectCompilation project) =>
        semanticModel.GetOperation(invocation) is IInvocationOperation operation &&
        WolverineEventStreams.IsExactAppend(operation, project);

    static bool IsPersistenceAppend(InvocationExpressionSyntax invocation, SemanticModel semanticModel) =>
        semanticModel.GetSymbolInfo(invocation).Symbol is IMethodSymbol invoked &&
        _persistenceMethods.Contains(invoked.Name) &&
        IsPersistenceNamespace(invoked);

    static INamedTypeSymbol? ReadableStoreEventType(ITypeSymbol? type, DotNetProjectCompilation project) =>
        AuthoredEventType(type, project) is { } eventType && IsConcretePayload(eventType) && !IsEventWrapper(eventType) ? eventType : null;

    static INamedTypeSymbol? AuthoredEventType(ITypeSymbol? type, DotNetProjectCompilation project) =>
        type is INamedTypeSymbol eventType &&
        IsEventPayloadType(eventType) &&
        !WolverineSagaTypes.IsSagaState(eventType, project)
            ? eventType
            : null;

    static bool IsEventCollectionType(ITypeSymbol? type) => type is INamedTypeSymbol named && IsEventCollection(named);

    static bool IsEventCollection(INamedTypeSymbol type)
    {
        var metadataName = DotNetSubjectIds.MetadataName(type.OriginalDefinition);
        return metadataName == WellKnownTypes.WolverineEvents ||
               metadataName == WellKnownTypes.WolverineEventsToAppend;
    }

    static bool IsPersistenceNamespace(IMethodSymbol method)
    {
        var candidate = method.ReducedFrom ?? method;
        var @namespace = candidate.ContainingNamespace.ToDisplayString();
        return @namespace.StartsWith("Marten", StringComparison.Ordinal) ||
               @namespace.StartsWith("JasperFx.Events", StringComparison.Ordinal) ||
               @namespace.StartsWith("Wolverine.Marten", StringComparison.Ordinal);
    }
}
