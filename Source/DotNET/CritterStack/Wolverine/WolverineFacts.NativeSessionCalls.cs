// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.Marten;
using Cratis.Screenplay.Generation.DotNet;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Cratis.CritterStack.Screenplay.Wolverine;

internal static partial class WolverineFacts
{
    const string JasperFxQueryEventStore = "JasperFx.Events.IQueryEventStore";
    const string MartenQueryEventStore = "Marten.Events.IQueryEventStore";
    const string JasperFxDocumentReads = "JasperFx.Events.Documents.IDocumentReadOperations";
    const string MartenQuerySession = "Marten.IQuerySession";

    static readonly string[] _sessionContracts =
    [
        JasperFxQueryEventStore, MartenQueryEventStore, WellKnownTypes.JasperFxEventStoreOperations,
        WellKnownTypes.MartenEventStoreOperations, "JasperFx.Events.IEventOperations", "Marten.Events.IEventOperations",
        JasperFxDocumentReads, "JasperFx.Events.Documents.IDocumentWriteOperations", "JasperFx.Events.IStorageOperations",
        MartenQuerySession, "Marten.IDocumentOperations", "Marten.IDocumentSession", "JasperFx.Events.Documents.IDocumentSessionOperations"
    ];

    // These read APIs are introduced or redeclared on the write contract in JasperFx.Events 3.24.
    static readonly string[] _eventStoreReads = ["FetchLatest", "ProjectLatest", "EventsExistAsync", "QueryByTagsAsync", "AggregateByTagsAsync"];

    internal static bool HasUnprovedSessionCalls(IMethodSymbol method, DotNetProjectCompilation project) =>
        HasUnprovedSessionCalls(method, project, provedWrites: null);

    static bool HasUnprovedSessionCalls(IMethodSymbol method, DotNetProjectCompilation project, WolverineProvedSessionWrites? provedWrites) =>
        HasUnprovedSessionTransfers(method, project, provedWrites) || WolverineMethodSyntax.Declarations(method, project).Any(declaration =>
            declaration.Declaration.DescendantNodes().OfType<InvocationExpressionSyntax>()
                .Any(invocation => provedWrites?.Contains(invocation) != true && IsUnprovedSessionCall(invocation, declaration.SemanticModel)));

    static bool IsUnprovedSessionCall(InvocationExpressionSyntax syntax, SemanticModel model)
    {
        var boundReceiver = SessionReceiver(syntax.Expression) is { } receiver && IsSessionBoundValue(receiver, model);
        if (model.GetOperation(syntax) is not IInvocationOperation invocation)
        {
            return boundReceiver;
        }

        // In Marten 10, Events is a Marten interface, but its write members are inherited from JasperFx.
        var called = invocation.TargetMethod.ReducedFrom ?? invocation.TargetMethod;
        return IsSessionOperation(invocation, called, boundReceiver) && !IsProvedSessionConsumer(syntax, called, model);
    }

    static bool IsSessionOperation(IInvocationOperation invocation, IMethodSymbol called, bool boundReceiver) =>
        boundReceiver || IsSessionContract(called.ContainingType) || IsSessionContract(invocation.Instance?.Type) ||
        (called.IsExtensionMethod && IsSessionContract(called.Parameters[0].Type));

    static bool IsSessionContract(ITypeSymbol? type) => type switch
    {
        INamedTypeSymbol named => _sessionContracts.Any(contract => WolverineReturnTypes.IsAssignableTo(named, contract)),
        ITypeParameterSymbol parameter => parameter.ConstraintTypes.Any(IsSessionContract),
        _ => false
    };

    static bool IsSessionRead(IMethodSymbol called) => DotNetSubjectIds.MetadataName(called.ContainingType) switch
    {
        JasperFxQueryEventStore or MartenQueryEventStore or JasperFxDocumentReads => true,
        WellKnownTypes.JasperFxEventStoreOperations => _eventStoreReads.Contains(called.Name, StringComparer.Ordinal),
        MartenQuerySession or "Marten.IDocumentOperations" or "Marten.IDocumentSession" => MartenSessionReadDiscovery.IsDocumentReadMethod(called.Name),
        _ => false
    };
}
