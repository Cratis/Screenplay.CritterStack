// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Generation;
using Cratis.Screenplay.Generation.DotNet;
using Microsoft.CodeAnalysis;

namespace Cratis.CritterStack.Screenplay.Wolverine;

internal static partial class WolverineFacts
{
    static void EmitIntegrationHandlers(
        WolverineFactScope scope,
        WolverineHandlerDiscoveryPolicy policy,
        WolverineValidationAuthorizationDiscoveryResult validation,
        BackendOwnership defaultOwnership)
    {
        var handlers = ObserveEntryPoints(scope.Project, policy)
            .Where(entry => entry.Endpoint is null && HasMartenAggregateWorkflow(entry.Method, scope.Project));
        foreach (var handler in handlers)
        {
            EmitIntegrationHandler(scope, handler.Method, validation, defaultOwnership);
        }
    }

    static void EmitIntegrationHandler(
        WolverineFactScope scope,
        IMethodSymbol method,
        WolverineValidationAuthorizationDiscoveryResult validation,
        BackendOwnership defaultOwnership)
    {
        var request = RequestParameter(method, scope.Project);
        if (request is null || MessageElementType(request.Type) is not { } requestType || WolverineSagaTypes.IsSagaState(requestType, scope.Project))
        {
            ReportUnprovedIntegrationHandler(scope, method);
            return;
        }

        var shape = DiscoverStateChangeShape(method, request, requestType, scope, isHttpEndpoint: false);
        if (IsNativeDeleteHandler(scope, method, request.Type, shape))
        {
            return;
        }

        if (!UsesDefaultMartenStore(scope, method, defaultOwnership) || !HasIntegrationAggregateProof(scope, shape, request, requestType))
        {
            ReportUnprovedIntegrationHandler(scope, method);
            return;
        }

        var firstFact = scope.Facts.Count;
        AnalyzeWithSlicePattern(scope, method, null, owned => AnalyzeHandler(owned, method, validation));
        if (scope.Facts.Count == firstFact)
        {
            ReportUnprovedIntegrationHandler(scope, method);
        }
    }

    static bool UsesDefaultMartenStore(WolverineFactScope scope, IMethodSymbol method, BackendOwnership defaultOwnership) =>
        defaultOwnership.CanEmit && (scope.Resolver?.ForMethod(scope.Project, method) ?? BackendOwnership.Legacy) == defaultOwnership;

    static bool HasIntegrationAggregateProof(WolverineFactScope scope, StateChangeShape shape, IParameterSymbol request, INamedTypeSymbol requestType)
    {
        if (HasUnprovedAggregateEffects(scope, shape) || HasUnprovedIntegrationStages(scope, shape.Method, requestType))
        {
            return false;
        }

        var project = scope.Project;
        return NeedsEventSourcingProof(shape, project, isMartenAggregate: true)
            ? HasNativeDeciderProof(shape, request, project, isHttpEndpoint: false, isMartenAggregate: true)
            : shape.Method.Parameters.Any(parameter => HasExactNativeAttribute(parameter, WellKnownTypes.WolverineLegacyReadAggregateAttribute, project));
    }

    static bool HasUnprovedIntegrationStages(WolverineFactScope scope, IMethodSymbol method, INamedTypeSymbol requestType)
    {
        var validationStages = WolverineCompoundStages.ValidationMethodsFor(method, scope.Project)
            .Select(validation => new WolverineCompoundStage(validation, "before"));
        return WolverineCompoundStages.StagesFor(method, requestType, scope).Concat(validationStages).Any(stage =>
            IsPartialIntegrationMethod(stage.Method) || StageHasUnprovedConsequences(scope, stage) ||
            HasUnsupportedPersistenceApi(scope, stage.Method, admittedAggregateHandlerType: method.ContainingType));
    }

    static bool HasUnprovedAggregateEffects(WolverineFactScope scope, StateChangeShape shape) =>
        IsPartialIntegrationMethod(shape.Method) || HasUnsupportedPersistenceApi(scope, shape.Method, isMartenAggregate: true) ||
        shape.Method.Parameters.Any(parameter => HasUnprovedAggregateInput(parameter, scope.Project)) ||
        HasUnprovedReturns(shape, scope.Project) || HasUnsupportedEventSources(shape) ||
        !HasOnlyProvedEventOperations(shape, scope.Project) || DocumentDeletes(shape.Method, scope.Project).Any();

    // Native proof does not follow the implementing part of a partial handler or stage.
    static bool IsPartialIntegrationMethod(IMethodSymbol method) => method.IsPartialDefinition || method.PartialDefinitionPart is not null;

    static bool HasUnprovedAggregateInput(IParameterSymbol parameter, DotNetProjectCompilation project) =>
        HasUnsupportedBoundary(parameter, project) || IsUnsupportedStateInput(parameter, project) ||
        (IsReadModelParameter(parameter, project) && parameter.Type is not INamedTypeSymbol { TypeKind: not TypeKind.Error });

    static bool IsSupportedMartenAggregateAttribute(ISymbol symbol, AttributeData attribute, DotNetProjectCompilation project) =>
        symbol is IParameterSymbol
            ? IsExactAuthoredAttribute(attribute, WellKnownTypes.WolverineLegacyWriteAggregateAttribute, project) ||
              IsExactAuthoredAttribute(attribute, WellKnownTypes.WolverineLegacyReadAggregateAttribute, project)
            : IsExactAuthoredAttribute(attribute, WellKnownTypes.WolverineLegacyAggregateHandlerAttribute, project);

    static void ReportUnprovedIntegrationHandler(WolverineFactScope scope, IMethodSymbol method) => scope.Diagnostics.Add(new()
    {
        Code = WolverineDiagnosticCodes.IntegrationEntryPointOmitted,
        Severity = GenerationDiagnosticSeverity.Warning,
        Outcome = GenerationDiagnosticOutcome.Unsupported,
        Message = $"Message handler '{DotNetMethodIdentity.DisplayName(method)}' is not emitted because the Wolverine-Marten adapter could not prove its complete aggregate workflow",
        Source = MethodEvidence(method, scope.Project, scope.Adapter, EvidenceStrength.Exact, "Wolverine-Marten message handler").Source,
        Subject = MethodSubject(scope.Project, method, "handler")
    });
}
