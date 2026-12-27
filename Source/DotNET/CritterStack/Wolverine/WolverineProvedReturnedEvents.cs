// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Generation.DotNet;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Cratis.CritterStack.Screenplay.Wolverine;

/// <summary>
/// The events of the one returned collection Wolverine appends, when source proves every event it can hold.
/// </summary>
/// <param name="Slot">The position of the collection among the returned values.</param>
/// <param name="EventTypes">Every event type the collection can hold; never empty.</param>
/// <param name="AreYielded">Whether the handler yields the events instead of returning a collection.</param>
sealed record WolverineProvedReturnedEvents(int Slot, IReadOnlyList<INamedTypeSymbol> EventTypes, bool AreYielded)
{
    static readonly HashSet<string> _eventWrappers =
    [
        "JasperFx.Events.IEvent", "JasperFx.Events.IEvent`1", "Marten.Events.IEvent", "Marten.Events.IEvent`1"
    ];

    /// <summary>
    /// Gets the event types that are not yielded; the yield reader describes the yielded ones.
    /// </summary>
    public ITypeSymbol[] CollectionEvents => AreYielded ? [] : [.. EventTypes];

    /// <summary>
    /// Proves the returned event collection of an aggregate workflow, completely or not at all.
    /// </summary>
    /// <param name="method">The handler or endpoint method.</param>
    /// <param name="project">The project compilation.</param>
    /// <returns>The proved events, or <see langword="null"/> when any event is unknown or there is none.</returns>
    public static WolverineProvedReturnedEvents? Discover(IMethodSymbol method, DotNetProjectCompilation project)
    {
        var values = WolverineReturnTypes.CreatedValues(method);
        if (WolverineEventCollections.SelectedSlot(values, project) is not { } slot ||
            !IsKnownCollection(values[slot]) || HasAnotherCollection(values, slot, project) ||
            WolverineMethodSyntax.Declarations(method, project).ToArray() is not [var (declaration, model)])
        {
            return null;
        }

        var yields = declaration.DescendantNodes().OfType<YieldStatementSyntax>().ToArray();
        var events = new List<INamedTypeSymbol>();
        var proved = yields.Length > 0
            ? yields.All(yield => IsProvedYield(yield, declaration, model, project, events))
            : IsProvedReturn(declaration, model, slot, project, events);
        return proved && events.Count > 0 ? new(slot, events, yields.Length > 0) : null;
    }

    // Wolverine appends one collection and sends what another one holds, so neither reading describes both.
    static bool HasAnotherCollection(IReadOnlyList<ITypeSymbol> values, int slot, DotNetProjectCompilation project)
    {
        ITypeSymbol[] others = [.. values.Where((_, position) => position != slot)];
        return WolverineEventCollections.SelectedSlot(others, project) is not null || others.Any(WolverineEventCollections.IsStoreCollection);
    }

    static bool IsProvedYield(
        YieldStatementSyntax yield,
        MethodDeclarationSyntax declaration,
        SemanticModel model,
        DotNetProjectCompilation project,
        List<INamedTypeSymbol> events) =>
        WolverineProductionLinks.IsInHandlerBody(yield, declaration) &&
        (yield.Expression is not { } expression || IsProvedEvent(model.GetOperation(expression), project, events));

    static bool IsProvedReturn(
        MethodDeclarationSyntax declaration,
        SemanticModel model,
        int slot,
        DotNetProjectCompilation project,
        List<INamedTypeSymbol> events)
    {
        ExpressionSyntax?[] returned =
        [
            .. WolverineReturnTypes.ReturnedExpressions(declaration)
                .SelectMany(expression => Branches(expression, model))
                .SelectMany(expression => ValueBranches(expression, slot, model))
        ];
        return returned.Length > 0 && returned.All(expression =>
            IsProvedCollection(expression, model, project, events) ||
            (expression is IdentifierNameSyntax identifier && model.GetSymbolInfo(identifier).Symbol is ILocalSymbol local &&
                IsProvedLocal(local, new(declaration, model, project), returned, events)));
    }

    static IEnumerable<ExpressionSyntax?> ValueBranches(ExpressionSyntax expression, int slot, SemanticModel model)
    {
        var value = expression is TupleExpressionSyntax tuple ? tuple.Arguments.ElementAtOrDefault(slot)?.Expression : expression;
        if (value is null || (slot > 0 && value == expression))
        {
            return [null];
        }

        return Branches(value, model);
    }

    static IEnumerable<ExpressionSyntax> Branches(ExpressionSyntax expression, SemanticModel model) =>
        WolverineReturnTypes.UnwrapExpression(expression, model) switch
        {
            ConditionalExpressionSyntax conditional => Branches(conditional.WhenTrue, model).Concat(Branches(conditional.WhenFalse, model)),
            var value => [value]
        };

    // The local may only be created, added to with += or Add, and returned. Any other use can change or share it unseen.
    static bool IsProvedLocal(
        ILocalSymbol local,
        WolverineProductionScope scope,
        ExpressionSyntax?[] returned,
        List<INamedTypeSymbol> events)
    {
        var (declaration, model, project) = scope;
        return local.RefKind == RefKind.None &&
            local.DeclaringSyntaxReferences is [var reference] &&
            reference.GetSyntax() is VariableDeclaratorSyntax { Initializer.Value: { } initializer } &&
            IsProvedCollection(initializer, model, project, events) &&
            declaration.DescendantNodes().OfType<IdentifierNameSyntax>()
                .Where(identifier => SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(identifier).Symbol, local))
                .All(identifier => returned.Contains(identifier) || IsProvedAddition(identifier, scope, events));
    }

    static bool IsProvedAddition(IdentifierNameSyntax identifier, WolverineProductionScope scope, List<INamedTypeSymbol> events) =>
        identifier.Parent switch
        {
            AssignmentExpressionSyntax { Parent: ExpressionStatementSyntax } assignment when assignment.Left == identifier =>
                IsProvedAssignment(assignment, scope, events),
            MemberAccessExpressionSyntax { Parent: InvocationExpressionSyntax { Parent: ExpressionStatementSyntax } invocation } access
                when access.Expression == identifier && invocation.Expression == access =>
                WolverineProductionLinks.IsInHandlerBody(invocation, scope.Declaration) &&
                scope.SemanticModel.GetOperation(invocation) is IInvocationOperation { TargetMethod.IsStatic: false } addition &&
                IsProvedElement(addition, scope.Project, events),
            _ => false
        };

    static bool IsProvedAssignment(AssignmentExpressionSyntax assignment, WolverineProductionScope scope, List<INamedTypeSymbol> events) =>
        assignment.IsKind(SyntaxKind.AddAssignmentExpression) &&
        WolverineProductionLinks.IsInHandlerBody(assignment, scope.Declaration) &&
        scope.SemanticModel.GetOperation(assignment) is ICompoundAssignmentOperation { OperatorMethod.ContainingType: { } store } addition &&
        WolverineEventCollections.IsExactStoreCollection(store) &&
        IsProvedEvent(addition.Value, scope.Project, events);

    static bool IsProvedCollection(
        ExpressionSyntax? expression,
        SemanticModel model,
        DotNetProjectCompilation project,
        List<INamedTypeSymbol> events) => expression is not null && model.GetOperation(expression) switch
        {
            ICollectionExpressionOperation collection => IsKnownCollection(collection.Type) &&
                expression is CollectionExpressionSyntax syntax && syntax.Elements.All(element => element is ExpressionElementSyntax) &&
                AreProvedEvents(collection.Elements, project, events),
            IArrayCreationOperation { DimensionSizes.Length: 1, Initializer: { } elements } =>
                AreProvedEvents(elements.ElementValues, project, events),
            IObjectCreationOperation { Arguments: [] } creation => IsKnownCollection(creation.Type) &&
                (creation.Initializer?.Initializers ?? []).All(element => IsProvedElement(element, project, events)),
            _ => false
        };

    static bool IsProvedElement(IOperation element, DotNetProjectCompilation project, List<INamedTypeSymbol> events) =>
        element is IInvocationOperation { Arguments: [var argument] } addition &&
        string.Equals(addition.TargetMethod.Name, "Add", StringComparison.Ordinal) &&
        IsKnownCollection(addition.TargetMethod.ContainingType) &&
        IsProvedEvent(CreatedValue(argument.Value), project, events);

    static bool AreProvedEvents(IEnumerable<IOperation> elements, DotNetProjectCompilation project, List<INamedTypeSymbol> events) =>
        elements.All(element => IsProvedEvent(CreatedValue(element), project, events));

    // new(...) in a typed collection creates exactly the element type.
    static IOperation CreatedValue(IOperation element) =>
        element is IConversionOperation { Conversion.IsUserDefined: false, Operand: IObjectCreationOperation { Syntax: ImplicitObjectCreationExpressionSyntax } creation }
            ? creation
            : element;

    static bool IsProvedEvent(IOperation? operation, DotNetProjectCompilation project, List<INamedTypeSymbol> events)
    {
        if (operation is null || WolverineEventStreams.DirectPayload(operation) is not { } eventType ||
            WolverineSagaTypes.IsSagaState(eventType, project) || eventType.AllInterfaces.Any(IsEventWrapper))
        {
            return false;
        }

        events.Add(eventType);
        return true;
    }

    // Marten stores the data such a wrapper carries, not the wrapper.
    static bool IsEventWrapper(INamedTypeSymbol type) => _eventWrappers.Contains(DotNetSubjectIds.MetadataName(type.OriginalDefinition));

    // An application's own collection type can add or drop events in its constructor or its Add method.
    static bool IsKnownCollection(ITypeSymbol? type) => type switch
    {
        IArrayTypeSymbol { Rank: 1 } => true,
        INamedTypeSymbol named => WolverineEventCollections.IsExactStoreCollection(named) ||
            DotNetSubjectIds.MetadataName(named.OriginalDefinition).StartsWith("System.Collections.", StringComparison.Ordinal),
        _ => false
    };
}
