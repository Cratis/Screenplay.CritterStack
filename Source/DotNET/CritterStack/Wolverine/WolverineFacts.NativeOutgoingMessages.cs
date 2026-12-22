// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Generation.DotNet;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Cratis.CritterStack.Screenplay.Wolverine;

internal static partial class WolverineFacts
{
    internal static bool HasUnprovedOutgoingMessages(IMethodSymbol method, DotNetProjectCompilation project)
    {
        var slots = OutgoingMessageSlots(method);
        var declarations = WolverineMethodSyntax.Declarations(method, project).ToArray();
        return (slots.Length > 0 && declarations.Length == 0) || declarations.Any(declaration =>
            !HasOnlyResolvedOutgoingCollections(declaration.Declaration, declaration.SemanticModel, slots, project));
    }

    static int[] OutgoingMessageSlots(IMethodSymbol method) =>
        [.. WolverineReturnTypes.CreatedValues(method)
            .Select((type, slot) => (type, slot))
            .Where(item => item.type is INamedTypeSymbol named && WolverineReturnTypes.IsAssignableTo(named, WellKnownTypes.WolverineOutgoingMessages))
            .Select(item => item.slot)];

    static bool HasOnlyResolvedOutgoingCollections(
        MethodDeclarationSyntax declaration,
        SemanticModel model,
        int[] slots,
        DotNetProjectCompilation project)
    {
        var returned = WolverineReturnTypes.ReturnedExpressions(declaration).ToArray();
        if (slots.Length > 0 && returned.Length == 0)
        {
            return false;
        }

        var branches = returned.SelectMany(expression => ReturnBranches(expression, model))
            .SelectMany(expression => slots.SelectMany(slot => SlotBranches(expression, slot, model))).ToArray();
        var returnedUses = branches.OfType<IdentifierNameSyntax>().Select(identifier => identifier.Span).ToHashSet();
        var collections = branches.Select(expression => ReturnedCollection(expression, declaration, model, returnedUses)).ToArray();
        if (collections.Any(collection => collection is null || !IsResolvedOutgoingCollection(collection, model, project)))
        {
            return false;
        }

        return AllNonemptyOutgoingCollectionsAreReturned(declaration, model, collections);
    }

    // The common reader scans the whole method. Do not emit messages from collections that were not returned.
    static bool AllNonemptyOutgoingCollectionsAreReturned(
        MethodDeclarationSyntax declaration,
        SemanticModel model,
        CollectionExpressionSyntax?[] collections)
    {
        var returned = collections.OfType<CollectionExpressionSyntax>().Select(collection => collection.Span).ToHashSet();
        return NonemptyOutgoingCollections(declaration, model).All(collection => returned.Contains(collection.Span));
    }

    static IEnumerable<CollectionExpressionSyntax> NonemptyOutgoingCollections(MethodDeclarationSyntax declaration, SemanticModel model) =>
        declaration.DescendantNodes().OfType<CollectionExpressionSyntax>().Where(collection =>
            collection.Elements.Count > 0 && IsOutgoingMessagesCollection(model.GetTypeInfo(collection).ConvertedType));

    static IEnumerable<ExpressionSyntax?> SlotBranches(ExpressionSyntax expression, int slot, SemanticModel model)
    {
        var value = expression switch
        {
            TupleExpressionSyntax tuple => tuple.Arguments.ElementAtOrDefault(slot)?.Expression,
            _ when slot == 0 => expression,
            _ => null
        };
        if (value is null)
        {
            return [null];
        }

        return ReturnBranches(value, model);
    }

    static IEnumerable<ExpressionSyntax> ReturnBranches(ExpressionSyntax expression, SemanticModel model)
    {
        var value = WolverineReturnTypes.UnwrapExpression(expression, model);
        return value switch
        {
            ConditionalExpressionSyntax conditional => ReturnBranches(conditional.WhenTrue, model).Concat(ReturnBranches(conditional.WhenFalse, model)),
            SwitchExpressionSyntax @switch => @switch.Arms.SelectMany(arm => ReturnBranches(arm.Expression, model)),
            ThrowExpressionSyntax => [],
            _ => [value]
        };
    }

    static CollectionExpressionSyntax? ReturnedCollection(
        ExpressionSyntax? expression,
        MethodDeclarationSyntax declaration,
        SemanticModel model,
        HashSet<TextSpan> returnedUses) => expression switch
        {
            CollectionExpressionSyntax collection => collection,
            IdentifierNameSyntax identifier when model.GetSymbolInfo(identifier).Symbol is ILocalSymbol { RefKind: RefKind.None } local =>
                UnchangedCollection(local, declaration, model, returnedUses),
            _ => null
        };

    // Other uses may replace, mutate or leak the collection. Only its initializer and direct returned uses are proved.
    static CollectionExpressionSyntax? UnchangedCollection(
        ILocalSymbol local,
        MethodDeclarationSyntax declaration,
        SemanticModel model,
        HashSet<TextSpan> returnedUses)
    {
        if (local.DeclaringSyntaxReferences.SingleOrDefault()?.GetSyntax() is not VariableDeclaratorSyntax { Initializer.Value: CollectionExpressionSyntax collection })
        {
            return null;
        }

        return declaration.DescendantNodes().OfType<IdentifierNameSyntax>().All(identifier =>
            returnedUses.Contains(identifier.Span) || !SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(identifier).Symbol, local))
            ? collection : null;
    }

    static bool IsResolvedOutgoingCollection(CollectionExpressionSyntax collection, SemanticModel model, DotNetProjectCompilation project) =>
        IsOutgoingMessagesCollection(model.GetTypeInfo(collection).ConvertedType) && collection.Elements.All(element =>
            element is ExpressionElementSyntax expression && OutgoingMessage(expression, model, project)?.MessageType is
                { IsAbstract: false, TypeKind: TypeKind.Class or TypeKind.Struct });
}
