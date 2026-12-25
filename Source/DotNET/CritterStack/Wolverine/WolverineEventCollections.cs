// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay;
using Cratis.Screenplay.Generation.DotNet;
using Microsoft.CodeAnalysis;

namespace Cratis.CritterStack.Screenplay.Wolverine;

/// <summary>Selects the returned collection that Wolverine appends to the event stream.</summary>
static class WolverineEventCollections
{
    /// <summary>
    /// Gets the position of the collection Wolverine appends. It appends at most one, and then no other returned value.
    /// </summary>
    /// <param name="values">The values the handler creates, in order.</param>
    /// <param name="project">The project compilation.</param>
    /// <returns>The position, or <see langword="null"/> when no returned value is such a collection.</returns>
    public static int? SelectedSlot(IReadOnlyList<ITypeSymbol> values, DotNetProjectCompilation project) =>
        FirstSlot(values, IsAsyncStreamOfObject) ??
        FirstSlot(values, type => IsExactly(type, WellKnownTypes.WolverineEvents)) ??
        FirstSlot(values, type => IsExactly(type, WellKnownTypes.WolverineEventsToAppend)) ??
        FirstSlot(values, type => IsSequenceOfObjects(type, project));

    /// <summary>
    /// Determines whether a type is, or derives from, the store's <c>Events</c> or <c>EventsToAppend</c> collection.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns><see langword="true"/> when it is one of those collections.</returns>
    public static bool IsStoreCollection(ITypeSymbol type) =>
        IsAssignableTo(type, WellKnownTypes.WolverineEvents) || IsAssignableTo(type, WellKnownTypes.WolverineEventsToAppend);

    /// <summary>
    /// Determines whether a type is exactly the store's <c>Events</c> or <c>EventsToAppend</c> collection.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns><see langword="true"/> when it is one of those collections and not a subclass.</returns>
    public static bool IsExactStoreCollection(ITypeSymbol type) =>
        IsExactly(type, WellKnownTypes.WolverineEvents) || IsExactly(type, WellKnownTypes.WolverineEventsToAppend);

    static int? FirstSlot(IReadOnlyList<ITypeSymbol> values, Func<ITypeSymbol, bool> matches)
    {
        for (var slot = 0; slot < values.Count; slot++)
        {
            if (matches(values[slot]))
            {
                return slot;
            }
        }

        return null;
    }

    static bool IsAssignableTo(ITypeSymbol type, string metadataName) =>
        type is INamedTypeSymbol named && WolverineReturnTypes.IsAssignableTo(named, metadataName);

    // Wolverine selects the store's collections by their exact type, so a subclass of one is not selected.
    static bool IsExactly(ITypeSymbol type, string metadataName) =>
        type is INamedTypeSymbol named && DotNetSubjectIds.MetadataName(named.OriginalDefinition) == metadataName;

    static bool IsAsyncStreamOfObject(ITypeSymbol type) =>
        type is INamedTypeSymbol { TypeArguments: [{ SpecialType: SpecialType.System_Object }] } stream &&
        DotNetSubjectIds.MetadataName(stream.OriginalDefinition) == "System.Collections.Generic.IAsyncEnumerable`1";

    static bool IsSequenceOfObjects(ITypeSymbol type, DotNetProjectCompilation project)
    {
        if (type is INamedTypeSymbol named &&
            (IsAssignableTo(named, WellKnownTypes.WolverineOutgoingMessages) || named.AllInterfaces.Any(IsReturnTypeContract)))
        {
            return false;
        }

        var compilation = project.Compilation;
        var objects = compilation.GetSpecialType(SpecialType.System_Collections_Generic_IEnumerable_T).Construct(compilation.ObjectType);
        return compilation.ClassifyCommonConversion(type, objects).IsImplicit;
    }

    static bool IsReturnTypeContract(INamedTypeSymbol type) =>
        string.Equals(DotNetSubjectIds.MetadataName(type), WellKnownTypes.WolverineReturnType, StringComparison.Ordinal) ||
        string.Equals(DotNetSubjectIds.MetadataName(type), WellKnownTypes.WolverineLegacyReturnType, StringComparison.Ordinal);
}
