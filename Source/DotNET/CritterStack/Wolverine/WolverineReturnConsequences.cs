// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Generation.DotNet;
using Microsoft.CodeAnalysis;

namespace Cratis.CritterStack.Screenplay.Wolverine;

enum WolverineReturnConsequenceKind
{
    Unknown,
    HttpResponse,
    PersistedEvent,
    PersistenceOperation,
    Cascade,
    OutgoingMessages,
    SideEffect,
    StorageAction,
    SagaState
}

sealed record WolverineReturnConsequence(
    int Slot,
    ITypeSymbol Type,
    WolverineReturnConsequenceKind Kind,
    ITypeSymbol? EntityType = null,
    WolverineMartenOperation? MartenOperation = null);

sealed record WolverineMartenOperation(string FactoryName, INamedTypeSymbol ModelType);

sealed record WolverineReturnContext(
    DotNetProjectCompilation Project,
    bool IsHttpEndpoint,
    bool AggregateWorkflow,
    bool HasEventStream,
    bool EmptyResponse,
    bool StreamResponse,
    int? CollectionSlot);

static class WolverineReturnConsequences
{
    static readonly HashSet<string> _persistenceOperations =
    [
        WellKnownTypes.WolverineEvents,
        WellKnownTypes.WolverineEventsToAppend,
        WellKnownTypes.WolverineStartStream
    ];

    static readonly HashSet<string> _martenFactories =
    [
        "Store", "Insert", "Update", "Delete", "StoreMany", "StartStream"
    ];

    public static IReadOnlyList<WolverineReturnConsequence> Classify(
        IMethodSymbol method,
        DotNetProjectCompilation project,
        bool isHttpEndpoint,
        bool aggregateWorkflow,
        bool hasEventStream)
    {
        var values = WolverineReturnTypes.CreatedValues(method);
        var context = new WolverineReturnContext(
            project,
            isHttpEndpoint,
            aggregateWorkflow,
            hasEventStream,
            HasEmptyResponse(method),
            HasStreamResponse(method),
            aggregateWorkflow && !hasEventStream ? WolverineEventCollections.SelectedSlot(values, project) : null);
        return [.. values.Select((type, slot) =>
            MartenOperation(method, project, type, slot) ?? Classify(type, slot, context))];
    }

    /// <summary>
    /// Determines whether an HTTP endpoint writes the sequence it yields as the response body instead of running its return action.
    /// </summary>
    /// <param name="method">The endpoint method.</param>
    /// <returns><see langword="true"/> when the yielded values are the response body.</returns>
    public static bool YieldsResponseBody(IMethodSymbol method)
    {
        if (HasEmptyResponse(method) || method.ReturnType is not INamedTypeSymbol returned)
        {
            return false;
        }

        if (IsStreamedResponse(returned, HasStreamResponse(method)))
        {
            return true;
        }

        return !IsEnumerableOfObject(returned) && !IsCastableToAsyncEnumerableOfObject(returned);
    }

    public static bool IsTimeoutMessage(INamedTypeSymbol type) =>
        WolverineReturnTypes.IsAssignableTo(type, WellKnownTypes.WolverineTimeoutMessage);

    // HttpChain only reserves the first slot for the body when its type is eligible and the response is not empty.
    internal static bool WritesResponseBody(IMethodSymbol method, ITypeSymbol type) =>
        !HasEmptyResponse(method) && IsResponseBodyCollection(type) && !IsReturnAction(type);

    static WolverineReturnConsequence? MartenOperation(IMethodSymbol method, DotNetProjectCompilation project, ITypeSymbol type, int slot)
    {
        if (type is not INamedTypeSymbol named || !WolverineReturnTypes.IsAssignableTo(named, WellKnownTypes.WolverineMartenOp))
        {
            return null;
        }

        var factories = WolverineReturnTypes.MartenFactories(method, project, slot);
        if (factories.Count == 0 || factories.Any(_ => _ is null))
        {
            return null;
        }

        var operation = SharedOperation([.. factories.OfType<IMethodSymbol>().Select(MartenOperation)]);
        return operation is null ? null : new(slot, type, WolverineReturnConsequenceKind.StorageAction, MartenOperation: operation);
    }

    static WolverineMartenOperation? MartenOperation(IMethodSymbol factory) =>
        _martenFactories.Contains(factory.Name) &&
        factory.TypeArguments is [INamedTypeSymbol modelType]
            ? new(factory.Name, modelType)
            : null;

    static WolverineMartenOperation? SharedOperation(WolverineMartenOperation?[] operations)
    {
        var first = operations[0];
        return first is not null && operations.All(operation => SameOperation(operation, first)) ? first : null;
    }

    static bool SameOperation(WolverineMartenOperation? operation, WolverineMartenOperation first) =>
        operation is not null && operation.FactoryName == first.FactoryName &&
        SymbolEqualityComparer.Default.Equals(operation.ModelType, first.ModelType);

    static WolverineReturnConsequence Classify(ITypeSymbol type, int slot, WolverineReturnContext context)
    {
        if (slot == context.CollectionSlot)
        {
            return new(slot, type, CollectionKind(type, slot, context));
        }

        if (IsAppendedAsOneValue(type, context))
        {
            return new(slot, type, WolverineReturnConsequenceKind.PersistenceOperation);
        }

        if (type is not INamedTypeSymbol named)
        {
            return new(slot, type, WolverineReturnConsequenceKind.Unknown);
        }

        if (MessagingKind(named, context.Project) is { } messaging)
        {
            return new(slot, type, messaging);
        }

        if (StorageActionEntityType(named) is { } entityType)
        {
            return new(slot, type, WolverineReturnConsequenceKind.StorageAction, entityType);
        }

        return new(slot, type, ResponseKind(named, slot, context));
    }

    /// <summary>
    /// The kinds decided before a storage action: saga state, timeouts, outgoing messages and side effects, in that order.
    /// </summary>
    /// <param name="named">The returned type.</param>
    /// <param name="project">The project compilation.</param>
    /// <returns>The kind, or <see langword="null"/> when a later stage decides.</returns>
    static WolverineReturnConsequenceKind? MessagingKind(INamedTypeSymbol named, DotNetProjectCompilation project)
    {
        if (IsSagaState(named, project))
        {
            return WolverineReturnConsequenceKind.SagaState;
        }

        if (IsTimeoutMessage(named))
        {
            return WolverineReturnConsequenceKind.Cascade;
        }

        if (DotNetSubjectIds.MetadataName(named.OriginalDefinition) == WellKnownTypes.WolverineOutgoingMessages)
        {
            return WolverineReturnConsequenceKind.OutgoingMessages;
        }

        return WolverineReturnTypes.IsAssignableTo(named, WellKnownTypes.WolverineSideEffect) ? WolverineReturnConsequenceKind.SideEffect : null;
    }

    /// <summary>
    /// The kinds decided after a storage action: persistence operations, responses, aggregate events, the HTTP body and cascades.
    /// </summary>
    /// <param name="named">The returned type.</param>
    /// <param name="slot">The position of the value among the created values.</param>
    /// <param name="context">The classification context.</param>
    /// <returns>The kind.</returns>
    static WolverineReturnConsequenceKind ResponseKind(INamedTypeSymbol named, int slot, WolverineReturnContext context)
    {
        if (_persistenceOperations.Contains(DotNetSubjectIds.MetadataName(named.OriginalDefinition)))
        {
            return WolverineReturnConsequenceKind.PersistenceOperation;
        }

        if (WolverineReturnTypes.IsHttpResponseType(named))
        {
            return WolverineReturnConsequenceKind.HttpResponse;
        }

        // Wolverine writes an endpoint's first value as the response body instead of running its return action.
        if (IsHttpBody(slot, context))
        {
            return WolverineReturnConsequenceKind.HttpResponse;
        }

        if (IsAggregateEvent(named, context))
        {
            return WolverineReturnConsequenceKind.PersistedEvent;
        }

        return IsPayload(named) ? WolverineReturnConsequenceKind.Cascade : WolverineReturnConsequenceKind.Unknown;
    }

    static bool IsReturnAction(ITypeSymbol type) => type switch
    {
        IArrayTypeSymbol array => IsSideEffect(array.ElementType),
        INamedTypeSymbol named => WolverineReturnTypes.IsAssignableTo(named, WellKnownTypes.WolverineReturnType) ||
            named.AllInterfaces.Append(named).Any(contract =>
                contract.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T && IsSideEffect(contract.TypeArguments[0])),
        _ => false
    };

    static bool IsSideEffect(ITypeSymbol type) =>
        type is INamedTypeSymbol named && WolverineReturnTypes.IsAssignableTo(named, WellKnownTypes.WolverineSideEffect);

    // Wolverine reads the attribute by reflection, which also finds it on overridden methods and base classes.
    static bool HasEmptyResponse(IMethodSymbol method) =>
        SelfAndAncestors(method, _ => _.OverriddenMethod).Any(IsMarkedEmptyResponse) ||
        SelfAndAncestors(method.ContainingType, _ => _.BaseType).Any(IsMarkedEmptyResponse);

    static bool IsMarkedEmptyResponse(ISymbol symbol) =>
        DotNetSymbols.HasAttributeAssignableTo(symbol, WellKnownTypes.WolverineEmptyResponseAttribute);

    static IEnumerable<T> SelfAndAncestors<T>(T symbol, Func<T, T?> ancestor)
        where T : class, ISymbol
    {
        for (var current = symbol; current is not null; current = ancestor(current))
        {
            yield return current;
        }
    }

    static bool HasStreamResponse(IMethodSymbol method) =>
        SelfAndAncestors(method, _ => _.OverriddenMethod)
            .Any(_ => DotNetSymbols.HasAttribute(_, WellKnownTypes.WolverineStreamResponseAttribute));

    // [StreamResponse] makes an IAsyncEnumerable<T> the response body, even of a type Wolverine otherwise appends.
    static bool IsStreamedResponse(ITypeSymbol type, bool streamResponse) =>
        streamResponse && type is INamedTypeSymbol named && IsAsyncEnumerable(named);

    // A subclass of a store collection is never selected, so without a selected one Wolverine appends the value itself.
    static bool IsAppendedAsOneValue(ITypeSymbol type, WolverineReturnContext context) =>
        context.AggregateWorkflow && !context.HasEventStream && context.CollectionSlot is null &&
        WolverineEventCollections.IsStoreCollection(type);

    static bool IsEnumerableOfObject(INamedTypeSymbol type) =>
        type.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T &&
        type.TypeArguments[0].SpecialType == SpecialType.System_Object;

    static bool IsAsyncEnumerable(INamedTypeSymbol type) =>
        DotNetSubjectIds.MetadataName(type.OriginalDefinition) == "System.Collections.Generic.IAsyncEnumerable`1";

    // IAsyncEnumerable<T> is covariant, so any reference type T makes it an IAsyncEnumerable<object>.
    static bool IsCastableToAsyncEnumerableOfObject(INamedTypeSymbol type) =>
        type.AllInterfaces.Append(type).Any(_ => IsAsyncEnumerable(_) && _.TypeArguments[0].IsReferenceType);

    static bool IsAggregateEvent(INamedTypeSymbol named, WolverineReturnContext context) =>
        context.AggregateWorkflow && !context.HasEventStream && context.CollectionSlot is null && IsPayload(named);

    static bool IsHttpBody(int slot, WolverineReturnContext context) =>
        context.IsHttpEndpoint && slot == 0 && !context.EmptyResponse;

    static WolverineReturnConsequenceKind CollectionKind(ITypeSymbol type, int slot, WolverineReturnContext context) =>
        IsHttpBody(slot, context) && (IsStreamedResponse(type, context.StreamResponse) || IsResponseBodyCollection(type))
            ? WolverineReturnConsequenceKind.HttpResponse
            : WolverineReturnConsequenceKind.PersistenceOperation;

    // Wolverine runs the return action, not the response writer, for the store's collections and untyped sequences.
    static bool IsResponseBodyCollection(ITypeSymbol type) =>
        type switch
        {
            IArrayTypeSymbol array => array.ElementType.SpecialType != SpecialType.System_Object,
            INamedTypeSymbol named => !WolverineEventCollections.IsStoreCollection(named) &&
                !IsEnumerableOfObject(named) &&
                !IsCastableToAsyncEnumerableOfObject(named),
            _ => true
        };

    static ITypeSymbol? StorageActionEntityType(INamedTypeSymbol type)
    {
        var metadataName = DotNetSubjectIds.MetadataName(type.OriginalDefinition);
        if (string.Equals(metadataName, WellKnownTypes.WolverineUnitOfWork, StringComparison.Ordinal) ||
            string.Equals(metadataName, WellKnownTypes.WolverineStorageAction, StringComparison.Ordinal))
        {
            return type.TypeArguments[0];
        }

        return type.AllInterfaces
            .FirstOrDefault(@interface => DotNetSubjectIds.MetadataName(@interface.OriginalDefinition) == WellKnownTypes.WolverineStorageAction)?
            .TypeArguments[0];
    }

    static bool IsPayload(INamedTypeSymbol type) =>
        type.SpecialType == SpecialType.None &&
        !WolverineReturnTypes.IsSpecialReturn(type) &&
        !DotNetSubjectIds.MetadataName(type.OriginalDefinition).StartsWith("System.", StringComparison.Ordinal);

    static bool IsSagaState(INamedTypeSymbol type, DotNetProjectCompilation project) =>
        WolverineSagaTypes.IsSagaState(type, project);
}
