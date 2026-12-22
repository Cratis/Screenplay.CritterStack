// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Generation.DotNet;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Cratis.CritterStack.Screenplay.Wolverine;

internal static partial class WolverineFacts
{
    internal static bool HasUnprovedOutgoingMessages(IMethodSymbol method, DotNetProjectCompilation project)
    {
        var slots = WolverineReturnTypes.CreatedValues(method).Select((type, slot) => (type, slot))
            .Where(item => item.type is INamedTypeSymbol named && WolverineReturnTypes.IsAssignableTo(named, WellKnownTypes.WolverineOutgoingMessages))
            .Select(item => item.slot).ToArray();
        var declarations = WolverineMethodSyntax.Declarations(method, project).ToArray();
        return (slots.Length > 0 && declarations.Length == 0) || declarations.Any(declaration =>
            !HasOnlyResolvedOutgoingCollections(declaration.Declaration, declaration.SemanticModel, slots, project));
    }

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

        var collections = returned.SelectMany(expression => ReturnBranches(expression, model))
            .SelectMany(expression => slots.SelectMany(slot => SlotBranches(expression, slot, model)))
            .Select(expression => expression as CollectionExpressionSyntax).ToArray();
        if (collections.Any(collection => collection is null || !IsResolvedOutgoingCollection(collection, model, project)))
        {
            return false;
        }

        // The common reader scans the whole method. Do not emit messages from collections that were not returned.
        return declaration.DescendantNodes().OfType<CollectionExpressionSyntax>().All(collection =>
            collection.Elements.Count == 0 || !IsOutgoingMessagesCollection(model.GetTypeInfo(collection).ConvertedType) ||
            collections.Any(returnedCollection => returnedCollection?.Span == collection.Span));
    }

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
            _ => [value]
        };
    }

    static bool IsResolvedOutgoingCollection(CollectionExpressionSyntax collection, SemanticModel model, DotNetProjectCompilation project) =>
        IsOutgoingMessagesCollection(model.GetTypeInfo(collection).ConvertedType) && collection.Elements.All(element =>
            element is ExpressionElementSyntax expression && OutgoingMessage(expression, model, project)?.MessageType is
                { IsAbstract: false, TypeKind: TypeKind.Class or TypeKind.Struct });
}
