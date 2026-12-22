// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Generation.DotNet;
using Microsoft.CodeAnalysis;

namespace Cratis.CritterStack.Screenplay.Wolverine;

sealed record WolverineSourceEntryPoint(IMethodSymbol Method, HttpEndpoint? Endpoint);

internal static partial class WolverineFacts
{
    public static IReadOnlyList<WolverineSourceEntryPoint> ObserveEntryPoints(
        DotNetProjectCompilation project,
        WolverineHandlerDiscoveryPolicy policy) =>
    [
        .. CandidateMethods(project, policy)
            .Select(method => new WolverineSourceEntryPoint(method, InheritsIgnore(method.ContainingType) ? null : EndpointFor(method)))
            .Where(entry => entry.Endpoint is not null || IsHandler(entry.Method.ContainingType, entry.Method, policy))
    ];

    // Explicit registration makes Wolverine look for handlers below an ignored base type, but not for endpoints. A handler
    // method there stays a handler even when it declares a route.
    static IEnumerable<IMethodSymbol> CandidateMethods(DotNetProjectCompilation project, WolverineHandlerDiscoveryPolicy policy) =>
        new DotNetArtifactCatalog(project.Compilation).Types
            .Where(type => IsCandidateType(type, project) && (!InheritsIgnore(type) || policy.IncludesExplicitly(type)))
            .SelectMany(type => SourceMethods(type, project));

    static IEnumerable<IMethodSymbol> SourceMethods(INamedTypeSymbol type, DotNetProjectCompilation project) =>
        type.GetMembers().OfType<IMethodSymbol>()
            .Where(method => IsPublicSourceMethod(method, project) && !IsIgnoredMethod(method));

    static bool IsCandidateType(INamedTypeSymbol type, DotNetProjectCompilation project) =>
        IsPublicSourceType(type, project) && !IsIgnored(type) && !WolverineSagaFacts.IsSagaType(type, project);
}
