// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Generation.DotNet;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.Text;

namespace Cratis.CritterStack.Screenplay.Wolverine;

internal static partial class WolverineFacts
{
    static readonly HashSet<string> _enumerableAliases = ["AsEnumerable", "Cast", "OfType"];
    static readonly HashSet<string> _listScalarQueries = ["BinarySearch", "Contains", "Exists", "FindIndex", "FindLastIndex", "IndexOf", "LastIndexOf", "TrueForAll"];

    static bool ReadsReturnedStoreCollection(IMethodSymbol method, int slot, DotNetProjectCompilation project) =>
        ScannedDeclarations(method, project).ToArray() is [var (declaration, model)] &&
        (declaration.Body is not null || declaration.ExpressionBody is not null) &&
        ReadsStoreCollectionBranches(new(declaration, model, project), slot);

    static bool ReadsStoreCollectionBranches(WolverineProductionScope scope, int slot)
    {
        var (declaration, model, _) = scope;
        var branches = WolverineReturnTypes.ReturnedExpressions(declaration)
            .SelectMany(expression => WarningBranches(expression, model))
            .Where(expression => !IsNullOrDefault(expression, model))
            .SelectMany(expression => SlotBranches(expression, slot, model))
            .SelectMany(branch => SlotWarningBranches(branch, model))
            .ToArray();
        var returnedUses = branches.OfType<IdentifierNameSyntax>().Select(identifier => identifier.Span).ToHashSet();
        return branches.All(branch => branch is not null &&
            (ReadsStoreCollectionValue(branch, scope) || ReadsStoreCollectionLocal(branch, scope, returnedUses)));
    }

    static bool ReadsStoreCollectionValue(ExpressionSyntax expression, WolverineProductionScope scope)
    {
        var (_, model, project) = scope;
        return IsNullOrDefault(expression, model) || expression switch
        {
            BaseObjectCreationExpressionSyntax => IsEmptyStoreCreation(model.GetOperation(expression)),
            CollectionExpressionSyntax collection => ReadsStoreCollectionExpression(collection, model, project),
            _ => false
        };
    }

    static bool IsEmptyStoreCreation(IOperation? operation) =>
        operation is IObjectCreationOperation { Arguments: [], Initializer: null } creation && IsEventCollectionType(creation.Type);

    static bool ReadsStoreCollectionExpression(CollectionExpressionSyntax collection, SemanticModel model, DotNetProjectCompilation project) =>
        IsEventCollectionType(model.GetTypeInfo(collection).ConvertedType) && collection.Elements.All(element =>
            element is ExpressionElementSyntax item && ReadableStoreEventType(model.GetTypeInfo(item.Expression).Type, project) is not null);

    // A local can be read only while its contents cannot be replaced, mutated or shared in an unreadable way.
    static bool ReadsStoreCollectionLocal(ExpressionSyntax branch, WolverineProductionScope scope, HashSet<TextSpan> returnedUses)
    {
        var (declaration, model, _) = scope;
        return branch is IdentifierNameSyntax identifier &&
            model.GetSymbolInfo(identifier).Symbol is ILocalSymbol { RefKind: RefKind.None } local &&
            IsEventCollectionType(local.Type) &&
            local.DeclaringSyntaxReferences.SingleOrDefault()?.GetSyntax() is VariableDeclaratorSyntax { Initializer.Value: var initializer } &&
            ReturnBranches(initializer, model).All(value => ReadsStoreCollectionValue(value, scope)) &&
            declaration.DescendantNodes().OfType<IdentifierNameSyntax>()
                .Where(use => SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(use).Symbol, local))
                .All(use => returnedUses.Contains(use.Span) || IsReadableCollectionUse(use, scope));
    }

    static bool IsReadableCollectionUse(IdentifierNameSyntax use, WolverineProductionScope scope) =>
        WolverineProductionLinks.IsInHandlerBody(use, scope.Declaration) &&
        (IsLocalCollectionRead(use, scope.SemanticModel) || IsReadableCollectionMemberOrAddition(use, scope));

    static bool IsLocalCollectionRead(IdentifierNameSyntax use, SemanticModel model) => use.Parent switch
    {
        CommonForEachStatementSyntax loop => loop.Expression == use,
        IsPatternExpressionSyntax pattern => IsCollectionPropertyPattern(pattern, use),
        ElementAccessExpressionSyntax access => access.Expression == use && IsIndexerRead(access, model),
        ArgumentSyntax argument => IsQueriedSequence(argument, model),
        _ => false
    };

    // A seed or an element has the type of a type parameter, and the query hands it on as an alias.
    static bool IsQueriedSequence(ArgumentSyntax argument, SemanticModel model) =>
        model.GetOperation(argument) is IArgumentOperation { Parameter.OriginalDefinition.Type: not ITypeParameterSymbol, Parent: IInvocationOperation invocation } &&
        IsEnumerableQuery(invocation.TargetMethod);

    static bool IsCollectionPropertyPattern(IsPatternExpressionSyntax pattern, IdentifierNameSyntax use) =>
        pattern.Expression == use && pattern.Pattern is RecursivePatternSyntax { PropertyPatternClause: not null, Designation: null };

    static bool IsReadableCollectionMemberOrAddition(IdentifierNameSyntax use, WolverineProductionScope scope)
    {
        var (_, model, project) = scope;
        return use.Parent switch
        {
            AssignmentExpressionSyntax assignment when assignment.Left == use =>
                IsStoreCollectionAddition(assignment, model) && ReadableStoreEventType(model.GetTypeInfo(assignment.Right).Type, project) is not null,
            MemberAccessExpressionSyntax access when access.Expression == use => IsReadableCollectionMember(access, model, project),
            _ => false
        };
    }

    static bool IsReadableCollectionMember(MemberAccessExpressionSyntax access, SemanticModel model, DotNetProjectCompilation project) =>
        access.Parent is InvocationExpressionSyntax invocation && invocation.Expression == access
            ? AddedEvent(invocation, model, project) is not null || IsCollectionQuery(model.GetSymbolInfo(invocation).Symbol)
            : model.GetSymbolInfo(access).Symbol is IPropertySymbol { IsReadOnly: true, RefKind: RefKind.None };

    static bool IsIndexerRead(ElementAccessExpressionSyntax access, SemanticModel model) =>
        model.GetOperation(access) is IPropertyReferenceOperation { Property: { IsIndexer: true, RefKind: RefKind.None } } indexer &&
        indexer.Parent switch
        {
            IAssignmentOperation assignment => assignment.Target != indexer,
            IIncrementOrDecrementOperation or ITupleOperation => false,
            _ => true
        };

    static bool IsCollectionQuery(ISymbol? symbol) =>
        IsEnumerableQuery(symbol) ||
        (symbol is IMethodSymbol method &&
            DotNetSubjectIds.MetadataName(method.ContainingType.OriginalDefinition) == "System.Collections.Generic.List`1" &&
            _listScalarQueries.Contains(method.Name));

    // These LINQ adapters can return the source itself, so a later use could change the collection through an alias.
    static bool IsEnumerableQuery(ISymbol? symbol) =>
        symbol is IMethodSymbol method &&
        DotNetSubjectIds.MetadataName((method.ReducedFrom ?? method).ContainingType) == "System.Linq.Enumerable" &&
        !_enumerableAliases.Contains(method.Name);
}
