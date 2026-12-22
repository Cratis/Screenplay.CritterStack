// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Generation;
using Cratis.Screenplay.Generation.DotNet;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Cratis.CritterStack.Screenplay.Wolverine;

internal static partial class WolverineFacts
{
    static void AddStorageActionConsequences(
        WolverineFactScope scope,
        SubjectId sourceSubject,
        IMethodSymbol method,
        IReadOnlyList<WolverineReturnConsequence> consequences,
        Evidence evidence)
    {
        var artifactIds = new HashSet<string>(StringComparer.Ordinal);
        var factoryMethodsBySlot = StorageFactoryMethodsBySlot(method, scope.Project);
        foreach (var consequence in consequences)
        {
            if (StoredRelationship(consequence, factoryMethodsBySlot) is not (INamedTypeSymbol entityType, RelationshipKind relationshipKind))
            {
                continue;
            }

            var entitySubject = scope.Subjects.SubjectForType(scope.Project, entityType);
            AddStoredEntityArtifact(scope, artifactIds, entitySubject, entityType);
            AddPersistenceRelationship(scope, Relationship(scope, new WolverineRelationshipFact(
                $"wolverine:stores:{sourceSubject.Value}:{entitySubject.Value}:{consequence.Slot}",
                sourceSubject,
                relationshipKind,
                entitySubject,
                evidence with
                {
                    Strength = EvidenceStrength.Exact,
                    Explanation = "Wolverine applies this returned storage action to the persistence layer"
                })
            {
                Discriminator = $"storage-action:{consequence.Slot}"
            }));
        }
    }

    static (INamedTypeSymbol EntityType, RelationshipKind Kind)? StoredRelationship(
        WolverineReturnConsequence consequence,
        Dictionary<int, List<IMethodSymbol?>> factoryMethodsBySlot)
    {
        if (StoredEntityType(consequence) is not { } entityType)
        {
            return null;
        }

        return StorageActionRelationshipKind(consequence.Slot, entityType, factoryMethodsBySlot) is { } kind
            ? (entityType, kind)
            : null;
    }

    static INamedTypeSymbol? StoredEntityType(WolverineReturnConsequence consequence) =>
        consequence.Kind == WolverineReturnConsequenceKind.StorageAction
            ? consequence.EntityType as INamedTypeSymbol
            : null;

    static void AddStoredEntityArtifact(
        WolverineFactScope scope,
        HashSet<string> artifactIds,
        SubjectId entitySubject,
        INamedTypeSymbol entityType)
    {
        var artifactId = $"wolverine:read-model:{entitySubject.Value}";
        if (!artifactIds.Add(artifactId))
        {
            return;
        }

        var key = scope.Key(entitySubject, ArtifactKind.ReadModel);
        var file = SourceFileOf(entityType, scope.Project);
        var evidence = CritterStackSource.EvidenceFor(entityType, scope.Adapter, scope.Project, EvidenceStrength.Exact, "Wolverine persists this model through a returned storage action");
        if (scope.NativeContext is { } context)
        {
            DeclareNativeArtifact(scope.Facts, context, new(key, entityType.Name, file, entityType, evidence));
        }
        else
        {
            scope.Facts.Add(Artifact(new WolverineArtifactFact(artifactId, key, entityType.Name, file, DotNetTypeShapes.PropertiesOf(entityType), evidence)));
        }
    }

    static RelationshipKind? StorageActionRelationshipKind(
        int slot,
        ITypeSymbol entityType,
        Dictionary<int, List<IMethodSymbol?>> factoryMethodsBySlot)
    {
        if (!factoryMethodsBySlot.TryGetValue(slot, out var slotMethods))
        {
            return RelationshipKind.Stores;
        }

        var factoryMethods = slotMethods
            .OfType<IMethodSymbol>()
            .Where(_ => _.TypeArguments.Any(typeArgument => SymbolEqualityComparer.Default.Equals(typeArgument, entityType)))
            .ToArray();
        return AllResolved(slotMethods, factoryMethods) ? DistinctKind(factoryMethods) : RelationshipKind.Stores;
    }

    static bool AllResolved(List<IMethodSymbol?> slotMethods, IMethodSymbol[] factoryMethods) =>
        !slotMethods.Exists(_ => _ is null) && factoryMethods.Length == slotMethods.Count;

    static RelationshipKind? DistinctKind(IMethodSymbol[] factoryMethods)
    {
        var kinds = factoryMethods
            .Select(FactoryRelationshipKind)
            .Where(_ => _ is not null)
            .Distinct()
            .ToArray();
        return kinds.Length switch
        {
            0 => null,
            1 => kinds[0],
            _ => RelationshipKind.Stores
        };
    }

    static RelationshipKind? FactoryRelationshipKind(IMethodSymbol factoryMethod) => factoryMethod.Name switch
    {
        "Delete" => RelationshipKind.Deletes,
        "Update" => RelationshipKind.Updates,
        "Nothing" or "StartStream" => null,
        _ => RelationshipKind.Stores
    };

    static Dictionary<int, List<IMethodSymbol?>> StorageFactoryMethodsBySlot(
        IMethodSymbol method,
        DotNetProjectCompilation project)
    {
        var methodsBySlot = new Dictionary<int, List<IMethodSymbol?>>();
        foreach (var (declaration, semanticModel) in WolverineMethodSyntax.Declarations(method, project))
        {
            foreach (var returned in ReturnedExpressions(declaration))
            {
                AddSlotFactoryMethods(methodsBySlot, UnwrapReturnedExpression(returned, semanticModel), semanticModel);
            }
        }

        return methodsBySlot;
    }

    static void AddSlotFactoryMethods(
        Dictionary<int, List<IMethodSymbol?>> methodsBySlot,
        ExpressionSyntax expression,
        SemanticModel semanticModel)
    {
        var slotExpressions = expression is TupleExpressionSyntax tuple
            ? tuple.Arguments.Select(_ => _.Expression).ToArray()
            : [expression];
        for (var slot = 0; slot < slotExpressions.Length; slot++)
        {
            methodsBySlot.TryAdd(slot, []);
            methodsBySlot[slot].Add(StorageFactoryMethod(slotExpressions[slot], semanticModel, []));
        }
    }

    static IEnumerable<ExpressionSyntax> ReturnedExpressions(MethodDeclarationSyntax declaration)
    {
        if (declaration.ExpressionBody?.Expression is { } expressionBody)
        {
            yield return expressionBody;
        }

        if (declaration.Body is null)
        {
            yield break;
        }

        foreach (var returnStatement in declaration.Body.DescendantNodes().OfType<ReturnStatementSyntax>())
        {
            if (!IsInNestedFunction(returnStatement, declaration) && returnStatement.Expression is { } expression)
            {
                yield return expression;
            }
        }
    }

    static bool IsInNestedFunction(SyntaxNode node, MethodDeclarationSyntax declaration) =>
        node.Ancestors()
            .TakeWhile(_ => !ReferenceEquals(_, declaration))
            .Any(_ => _ is LocalFunctionStatementSyntax or AnonymousFunctionExpressionSyntax);

    static ExpressionSyntax UnwrapReturnedExpression(ExpressionSyntax expression, SemanticModel semanticModel)
    {
        while (true)
        {
            expression = expression switch
            {
                ParenthesizedExpressionSyntax parenthesized => parenthesized.Expression,
                AwaitExpressionSyntax awaited => awaited.Expression,
                CastExpressionSyntax cast => cast.Expression,
                _ => expression
            };

            if (TaskFromResultArgument(expression, semanticModel) is not { } result)
            {
                return expression;
            }

            expression = result;
        }
    }

    static ExpressionSyntax? TaskFromResultArgument(ExpressionSyntax expression, SemanticModel semanticModel) =>
        expression is InvocationExpressionSyntax invocation &&
        semanticModel.GetSymbolInfo(invocation).Symbol is IMethodSymbol taskFactory &&
        IsTaskFromResult(taskFactory)
            ? invocation.ArgumentList.Arguments.FirstOrDefault()?.Expression
            : null;

    static bool IsTaskFromResult(IMethodSymbol method) =>
        string.Equals(method.Name, "FromResult", StringComparison.Ordinal) &&
        method.ContainingType is { } containingType &&
        IsTaskTypeName(DotNetSubjectIds.MetadataName(containingType.OriginalDefinition));

    static bool IsTaskTypeName(string typeName) =>
        string.Equals(typeName, "System.Threading.Tasks.Task", StringComparison.Ordinal) ||
        string.Equals(typeName, "System.Threading.Tasks.ValueTask", StringComparison.Ordinal);

    static IMethodSymbol? StorageFactoryMethod(
        ExpressionSyntax expression,
        SemanticModel semanticModel,
        HashSet<ILocalSymbol> visitedLocals)
    {
        expression = UnwrapReturnedExpression(expression, semanticModel);
        if (StorageFactoryInvocation(expression, semanticModel) is { } invoked)
        {
            return invoked;
        }

        return LocalInitializer(expression, semanticModel, visitedLocals) is { } initializer
            ? StorageFactoryMethod(initializer, semanticModel, visitedLocals)
            : null;
    }

    static IMethodSymbol? StorageFactoryInvocation(ExpressionSyntax expression, SemanticModel semanticModel) =>
        expression is InvocationExpressionSyntax invocation &&
        semanticModel.GetSymbolInfo(invocation).Symbol is IMethodSymbol invoked &&
        invoked.IsStatic &&
        DotNetSubjectIds.MetadataName(invoked.ContainingType.OriginalDefinition) == WellKnownTypes.WolverineStorageFactory
            ? invoked
            : null;

    static ExpressionSyntax? LocalInitializer(
        ExpressionSyntax expression,
        SemanticModel semanticModel,
        HashSet<ILocalSymbol> visitedLocals)
    {
        if (semanticModel.GetSymbolInfo(expression).Symbol is not ILocalSymbol local || !visitedLocals.Add(local))
        {
            return null;
        }

        return local.DeclaringSyntaxReferences
            .Select(_ => _.GetSyntax())
            .OfType<VariableDeclaratorSyntax>()
            .Select(_ => _.Initializer?.Value)
            .OfType<ExpressionSyntax>()
            .FirstOrDefault();
    }
}
