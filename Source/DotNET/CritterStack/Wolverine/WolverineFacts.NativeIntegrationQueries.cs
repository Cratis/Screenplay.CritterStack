// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.Marten;
using Cratis.Screenplay.Generation.DotNet;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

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

        if (read.Type is INamedTypeSymbol aggregate && WolverineNaturalKeyDiscovery.HasKey(aggregate))
        {
            return "cannot prove the stream identity because [ReadAggregate] may load by natural key";
        }

        if (candidate is not { Result.IsCollection: false } || !SymbolEqualityComparer.Default.Equals(read.Type, candidate.Result.Model))
        {
            return "does not model HTTP queries whose result is not the single loaded aggregate type";
        }

        return HasUnprovedQueryBehavior(scope, candidate, read)
            ? "does not model HTTP queries without a proved aggregate return and pipeline"
            : null;
    }

    static bool HasUnprovedQueryBehavior(WolverineFactScope scope, WolverineQueryObservation candidate, IParameterSymbol read)
    {
        var method = candidate.Endpoint.Method;
        return HasQueryMessageBusAccess(method, scope.Project) || HasUnprovedQueryPipeline(scope, method) ||
            HasUnreadOwnBeforeMessages(scope, method) || HasIntegrationQueryEffects(scope, candidate) ||
            !WolverineAggregateQueryReturn.Proves(method, read, candidate.Result.IsOptional, scope.Project);
    }

    static bool HasUnprovedQueryPipeline(WolverineFactScope scope, IMethodSymbol method) => HasUnprovedPipeline(
        scope,
        method,
        RequestParameter(method, scope.Project)?.Type ?? method.ContainingType,
        isHttpEndpoint: true,
        hasAdditionalStageEffects: stage => HasQueryMessageBusAccess(stage, scope.Project));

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
            HasUnprovedQueryStageEffects(scope, candidate.Endpoint);
    }

    static bool HasUnprovedQueryStageEffects(WolverineFactScope scope, HttpEndpoint endpoint) =>
        UnmatchedBeforeStagesFor(scope, endpoint.Method).Any(stage => HasQueryMessageBusAccess(stage.Method, scope.Project)) ||
        EndpointStages(scope, endpoint).Any(stage => HasQueryMessageBusAccess(stage.Method, scope.Project) ||
            new MartenSessionReadDiscovery(scope.Project, scope.Adapter, scope.Resolver).Discover(stage.Method, scope.Ownership).Count > 0);

    static bool HasQueryMessageBusAccess(IMethodSymbol method, DotNetProjectCompilation project) =>
        method.Parameters.Any(IsMessageBusParameter) || HasMessageBusDependency(method.ContainingType) ||
        WolverineMethodSyntax.Declarations(method, project).Any(declaration =>
            ((SyntaxNode?)declaration.Declaration.Body ?? declaration.Declaration.ExpressionBody) is { } body &&
            body.DescendantNodes().OfType<ExpressionSyntax>().Any(expression =>
                IsMessageBusType(declaration.SemanticModel.GetTypeInfo(expression).Type)));

    static bool HasMessageBusDependency(INamedTypeSymbol declaringType)
    {
        for (var type = declaringType; type is not null; type = type.BaseType)
        {
            if (type.InstanceConstructors.Any(constructor => constructor.Parameters.Any(IsMessageBusParameter)) ||
                type.GetMembers().Any(member => IsMessageBusType(member switch
                {
                    IFieldSymbol field => field.Type,
                    IPropertySymbol property => property.Type,
                    _ => null
                })))
            {
                return true;
            }
        }

        return false;
    }
}
