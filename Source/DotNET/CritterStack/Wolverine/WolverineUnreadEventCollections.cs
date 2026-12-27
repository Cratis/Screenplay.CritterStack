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
    static bool ReadsReturnedStoreCollection(IMethodSymbol method, int slot, DotNetProjectCompilation project) =>
        WolverineMethodSyntax.Declarations(method, project).ToArray() is [var (declaration, model)] &&
        ReadsStoreCollectionBranches(new(declaration, model, project), slot);

    static bool ReadsStoreCollectionBranches(WolverineProductionScope scope, int slot)
    {
        var (declaration, model, _) = scope;
        var branches = WolverineReturnTypes.ReturnedExpressions(declaration)
            .SelectMany(expression => ReturnBranches(expression, model))
            .Where(expression => !IsNullOrDefault(expression, model))
            .SelectMany(expression => SlotBranches(expression, slot, model))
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
            BaseObjectCreationExpressionSyntax =>
                model.GetOperation(expression) is IObjectCreationOperation { Arguments: [], Initializer: null } creation &&
                IsEventCollectionType(creation.Type),
            CollectionExpressionSyntax collection =>
                IsEventCollectionType(model.GetTypeInfo(collection).ConvertedType) && collection.Elements.All(element =>
                    element is ExpressionElementSyntax item && AuthoredEventType(model.GetTypeInfo(item.Expression).Type, project) is not null),
            _ => false
        };
    }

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

    static bool IsReadableCollectionUse(IdentifierNameSyntax use, WolverineProductionScope scope)
    {
        var (declaration, model, project) = scope;
        return WolverineProductionLinks.IsInHandlerBody(use, declaration) && use.Parent switch
        {
            AssignmentExpressionSyntax assignment when assignment.Left == use =>
                IsStoreCollectionAddition(assignment, model) && AuthoredEventType(model.GetTypeInfo(assignment.Right).Type, project) is not null,
            MemberAccessExpressionSyntax access when access.Expression == use =>
                IsReadableCollectionMember(access, model, project),
            _ => false
        };
    }

    static bool IsReadableCollectionMember(MemberAccessExpressionSyntax access, SemanticModel model, DotNetProjectCompilation project) =>
        access.Parent is InvocationExpressionSyntax invocation && invocation.Expression == access
            ? AddedEvent(invocation, model, project) is not null
            : model.GetSymbolInfo(access).Symbol is IPropertySymbol { IsReadOnly: true, RefKind: RefKind.None };
}
