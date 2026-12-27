// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.Marten;
using Cratis.Screenplay.Generation.DotNet;
using Microsoft.CodeAnalysis;

namespace Cratis.CritterStack.Screenplay.Wolverine;

internal static partial class WolverineFacts
{
    static void EmitIntegrationQueryForDefaultStore(
        WolverineFactScope scope,
        DotNetAnalysisContext context,
        HttpEndpoint endpoint,
        WolverineValidationAuthorizationDiscoveryResult validation,
        BackendOwnership defaultOwnership)
    {
        var method = endpoint.Method;
        if (!HasMartenAggregateWorkflow(method, scope.Project) && !method.Parameters.Any(parameter =>
            WolverineReadModelParameters.AttributeFor(parameter, scope.Project, WellKnownTypes.WolverineHttpAggregateAttribute) is not null))
        {
            return;
        }

        if (!UsesDefaultMartenStore(scope, method, defaultOwnership))
        {
            ReportOmittedIntegrationEndpoint(scope, endpoint, "does not model HTTP queries using an unproved or non-default Marten store", "query");
            return;
        }

        // The combined adapter treats a bare [ReadAggregate] as a query result, not a scoped Marten session read.
        AnalyzeWithSlicePattern(scope, method, endpoint, owned =>
            EmitIntegrationQuery(owned.WithOwnership(BackendOwnership.Legacy), context, endpoint, validation));
    }

    static void EmitIntegrationQuery(
        WolverineFactScope scope,
        DotNetAnalysisContext context,
        HttpEndpoint endpoint,
        WolverineValidationAuthorizationDiscoveryResult validation)
    {
        var candidate = ObserveQuery(scope.Project, endpoint);
        if (IntegrationQueryOmission(scope, endpoint, candidate) is { } reason)
        {
            ReportOmittedIntegrationEndpoint(scope, endpoint, reason, "query");
            return;
        }

        var observation = candidate!;
        var method = endpoint.Method;
        if (RequestParameter(method, scope.Project)?.Type is INamedTypeSymbol requestType)
        {
            scope.Diagnostics.AddRange(validation.ValidationDiagnostics(method, requestType, observation.Subject, isHttpEndpoint: true));
        }

        scope.Diagnostics.AddRange(validation.AuthorizationDiagnostics(method, observation.Subject));
        var result = QueryArtifacts(scope.Project, context, scope.Options, scope.Adapter).Emit(observation, scope.Ownership);
        foreach (var fact in result.Facts)
        {
            AddNativeFact(scope.Facts, fact);
        }

        scope.Placements.AddRange(result.Placements ?? []);
        scope.Diagnostics.AddRange(result.Diagnostics);
    }

    static string? IntegrationQueryOmission(WolverineFactScope scope, HttpEndpoint endpoint, WolverineQueryObservation? candidate)
    {
        var project = scope.Project;
        var method = endpoint.Method;
        if (!HasExactGetVerb(endpoint, project) || IsPartialIntegrationMethod(method))
        {
            return "does not model HTTP queries without a single authored GET endpoint and a non-partial method";
        }

        var stateInputs = method.Parameters.Where(parameter => IsStateInputParameter(parameter, project)).ToArray();
        if (HasAggregateHandlerMetadata(method) || stateInputs is not [var read] || !IsPlainReadAggregate(read, project) ||
            method.Parameters.Any(parameter => HasUnprovedQueryParameter(parameter, project)))
        {
            return "does not model HTTP queries with write state, natural-key loading or other inputs besides one plain read aggregate";
        }

        if (candidate is null || candidate.Result.IsCollection || !SymbolEqualityComparer.Default.Equals(read.Type, candidate.Result.Model))
        {
            return "does not model HTTP queries whose result is not the single loaded aggregate type";
        }

        return HasUnprovedPipeline(scope, method, RequestParameter(method, project)?.Type ?? method.ContainingType, isHttpEndpoint: true) ||
            HasUnreadOwnBeforeMessages(scope, method) || HasIntegrationQueryEffects(scope, candidate) ||
            !WolverineAggregateQueryReturn.Proves(method, read, candidate.Result.IsOptional, project)
            ? "does not model HTTP queries without a proved aggregate return and pipeline"
            : null;
    }

    static bool HasExactGetVerb(HttpEndpoint endpoint, DotNetProjectCompilation project) =>
        endpoint.Verb == "GET" &&
        endpoint.Method.GetAttributes().Where(attribute => IsEndpointAttribute(attribute.AttributeClass)).ToArray() is [var verb] &&
        IsExactAuthoredAttribute(verb, "Wolverine.Http.WolverineGetAttribute", project);

    static bool HasAggregateHandlerMetadata(IMethodSymbol method) => IsAggregateWorkflow(method) ||
        DotNetSymbols.HasAttributeAssignableTo(method.ContainingType, WellKnownTypes.WolverineLegacyAggregateHandlerAttribute);

    static bool IsPlainReadAggregate(IParameterSymbol parameter, DotNetProjectCompilation project) =>
        parameter.GetAttributes().Where(attribute => attribute.AttributeClass is { } type &&
            DotNetSymbols.IsOrInheritsFrom(type, WellKnownTypes.WolverineReadModelAttribute)).ToArray() is [var attribute] &&
        IsExactAuthoredAttribute(attribute, WellKnownTypes.WolverineLegacyReadAggregateAttribute, project) &&
        !attribute.NamedArguments.Any(argument => argument.Key == "NaturalKey");

    static bool HasUnprovedQueryParameter(IParameterSymbol parameter, DotNetProjectCompilation project) =>
        IsPersistenceBoundParameter(parameter) || IsUnsupportedStateInput(parameter, project) || HasUnsupportedBoundary(parameter, project);

    static bool HasIntegrationQueryEffects(WolverineFactScope scope, WolverineQueryObservation candidate)
    {
        var method = candidate.Endpoint.Method;
        var project = scope.Project;
        var compiledQueries = MartenCompiledQueryDiscovery.Discover(method, candidate.Subject, project, scope.Adapter, scope.Subjects);
        return compiledQueries.Links.Count > 0 || compiledQueries.Diagnostics.Count > 0 ||
            HasUnsupportedPersistenceApi(scope, method, isMartenAggregate: true) ||
            new MartenSessionReadDiscovery(project, scope.Adapter, scope.Resolver).Discover(method, scope.Ownership).Count > 0 ||
            WolverineBusConsequences.Discover(method, project).Count > 0 ||
            EndpointStages(scope, candidate.Endpoint).Any(stage =>
                new MartenSessionReadDiscovery(project, scope.Adapter, scope.Resolver).Discover(stage.Method, scope.Ownership).Count > 0);
    }
}
