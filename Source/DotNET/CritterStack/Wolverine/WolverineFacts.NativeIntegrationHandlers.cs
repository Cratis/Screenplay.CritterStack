// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Generation;
using Cratis.Screenplay.Generation.DotNet;
using Microsoft.CodeAnalysis;

namespace Cratis.CritterStack.Screenplay.Wolverine;

internal static partial class WolverineFacts
{
    static readonly HashSet<string> _validationMessageCollections = ["System.Collections.Generic.IEnumerable`1", "System.Collections.Generic.List`1"];

    static void EmitIntegrationHandlers(
        WolverineFactScope scope,
        WolverineHandlerDiscoveryPolicy policy,
        WolverineValidationAuthorizationDiscoveryResult validation,
        BackendOwnership defaultOwnership)
    {
        var handlers = ObserveEntryPoints(scope.Project, policy)
            .Where(entry => entry.Endpoint is null && (HasMartenAggregateWorkflow(entry.Method, scope.Project) ||
                HasReturnedMartenOperation(entry.Method) || IsSessionWriteCandidate(entry.Method, scope.Project)));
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

        if (!UsesDefaultMartenStore(scope, method, defaultOwnership) || !HasIntegrationHandlerProof(scope, shape, request, requestType))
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

    static bool HasUnprovedPipeline(
        WolverineFactScope scope,
        IMethodSymbol method,
        ITypeSymbol requestType,
        bool isHttpEndpoint,
        Func<IMethodSymbol, bool>? hasAdditionalStageEffects = null) =>
        HasUnprovedIntegrationStages(scope, method, requestType, isHttpEndpoint, hasAdditionalStageEffects) ||
        WolverinePolicyDiscovery.HasUnresolvedMiddleware(method, scope.Project, scope.MiddlewareRegistrations, isHttpEndpoint);

    static bool UsesDefaultMartenStore(WolverineFactScope scope, IMethodSymbol method, BackendOwnership defaultOwnership) =>
        defaultOwnership.CanEmit && (scope.Resolver?.ForMethod(scope.Project, method) ?? BackendOwnership.Legacy) == defaultOwnership;

    static bool HasIntegrationHandlerProof(WolverineFactScope scope, StateChangeShape shape, IParameterSymbol request, INamedTypeSymbol requestType)
    {
        if (IsSessionWriteCandidate(shape.Method, scope.Project))
        {
            return HasIntegrationSessionWriteProof(scope, shape, request, isHttpEndpoint: false);
        }

        return HasReturnedMartenOperation(shape.Method)
            ? (HasIntegrationStreamStartProof(scope, shape) || HasIntegrationDocumentOperationProof(scope, shape)) &&
                !HasUnprovedPipeline(scope, shape.Method, requestType, isHttpEndpoint: false)
            : HasIntegrationAggregateProof(scope, shape, request, requestType);
    }

    static bool HasIntegrationStreamStartProof(WolverineFactScope scope, StateChangeShape shape)
    {
        var project = scope.Project;
        var method = shape.Method;
        return shape.ProvedStreamStart is { } proved &&
            HasStandaloneStreamStart(shape, proved, project) &&
            !HasUnsupportedPersistenceApi(scope, method, provedStart: proved) && HasOnlyProvedEventOperations(shape, project) &&
            !HasUnprovedReturns(shape, project);
    }

    static bool HasIntegrationDocumentOperationProof(WolverineFactScope scope, StateChangeShape shape)
    {
        var project = scope.Project;
        return shape.ProvedDocumentOperation is { } proved && HasStandaloneDocumentOperation(shape, proved, project) &&
            !HasUnsupportedPersistenceApi(scope, shape.Method, provedDocument: proved) && HasOnlyProvedEventOperations(shape, project) &&
            !HasUnprovedReturns(shape, project);
    }

    static bool HasStandaloneDocumentOperation(StateChangeShape shape, WolverineProvedDocumentOperation proved, DotNetProjectCompilation project) =>
        !HasStandaloneOperationStateInput(shape, project) && HasNoProducedEvents(shape) &&
        shape.StreamBindings.Count == 0 && !shape.AppendDiscovery.HasDirectWrite &&
        HasMatchingDocumentReturn(shape, proved) &&
        !shape.ReturnConsequences.Any(consequence => consequence.Slot != proved.Slot && consequence.Kind == WolverineReturnConsequenceKind.StorageAction);

    static bool HasMatchingDocumentReturn(StateChangeShape shape, WolverineProvedDocumentOperation proved) =>
        shape.ReturnConsequences.SingleOrDefault(consequence => consequence.Slot == proved.Slot)?.MartenOperation is { } operation &&
        string.Equals(operation.FactoryName, proved.Operation.FactoryName, StringComparison.Ordinal) &&
        SymbolEqualityComparer.Default.Equals(operation.ModelType, proved.Operation.ModelType);

    static bool HasStandaloneStreamStart(StateChangeShape shape, WolverineProvedStreamStart proved, DotNetProjectCompilation project) =>
        !HasStandaloneOperationStateInput(shape, project) &&
        shape.StreamBindings.Count == 0 && shape.SessionAppends.Count == 0 && !shape.AppendDiscovery.HasDirectWrite &&
        shape.ReturnConsequences.SingleOrDefault(consequence => consequence.Slot == proved.Slot)?.MartenOperation is { } operation &&
        operation.FactoryName == "StartStream" && SymbolEqualityComparer.Default.Equals(operation.ModelType, proved.ModelType) &&
        !shape.ReturnConsequences.Any(consequence => consequence.Slot != proved.Slot && consequence.Kind == WolverineReturnConsequenceKind.StorageAction);

    static bool HasStandaloneOperationStateInput(StateChangeShape shape, DotNetProjectCompilation project) =>
        shape.AggregateWorkflow || shape.Dcb is not null || HasMartenAggregateWorkflow(shape.Method, project) ||
        HasNativeDeciderAttribute(shape.Method, project, isMartenAggregate: true) ||
        shape.Method.Parameters.Any(parameter => IsMartenType(parameter.Type) || IsSessionContract(parameter.Type) ||
            IsStateInputParameter(parameter, project) || IsPersistenceBoundParameter(parameter) || HasUnprovedAggregateInput(parameter, project));

    static bool HasIntegrationAggregateProof(WolverineFactScope scope, StateChangeShape shape, IParameterSymbol request, INamedTypeSymbol requestType)
    {
        if (HasUnprovedAggregateEffects(scope, shape) || HasUnprovedPipeline(scope, shape.Method, requestType, isHttpEndpoint: false))
        {
            return false;
        }

        var project = scope.Project;
        return NeedsEventSourcingProof(shape, project, isMartenAggregate: true)
            ? HasNativeDeciderProof(shape, request, project, isHttpEndpoint: false, isMartenAggregate: true)
            : shape.Method.Parameters.Any(parameter => HasExactNativeAttribute(parameter, WellKnownTypes.WolverineLegacyReadAggregateAttribute, project));
    }

    static bool HasUnprovedIntegrationStages(
        WolverineFactScope scope,
        IMethodSymbol method,
        ITypeSymbol requestType,
        bool isHttpEndpoint,
        Func<IMethodSymbol, bool>? hasAdditionalStageEffects)
    {
        var validationStages = WolverineCompoundStages.ValidationMethodsFor(method, scope.Project)
            .Select(validation => new WolverineCompoundStage(validation, "before"));
        var matchedStages = WolverineCompoundStages.StagesFor(method, requestType, scope, isHttpEndpoint).Concat(validationStages).ToArray();
        return matchedStages.Any(HasUnprovedConsequences) ||
            WolverineCompoundStages.UnmatchedStagesFor(method, requestType, scope, matchedStages, isHttpEndpoint).Any(unmatched =>
                unmatched.HasUnknownBinding || HasUnprovedConsequences(unmatched.Stage) || UnmatchedEffectsAreUnproved(unmatched.Stage.Method, method, scope.Project));

        bool HasUnprovedConsequences(WolverineCompoundStage stage) =>
            hasAdditionalStageEffects?.Invoke(stage.Method) == true || IsPartialIntegrationMethod(stage.Method) || StageHasUnprovedConsequences(scope, stage) ||
            WolverineBusConsequences.Discover(stage.Method, scope.Project).Count > 0 ||
            HasUnsupportedPersistenceApi(scope, stage.Method, admittedAggregateHandlerType: method.ContainingType);
    }

    static bool UnmatchedEffectsAreUnproved(IMethodSymbol stage, IMethodSymbol handler, DotNetProjectCompilation project) =>
        !WolverineMethodSyntax.Declarations(stage, project).Any(declaration => declaration.Declaration is { Body: not null } or { ExpressionBody: not null }) ||
        WolverineBusConsequences.Discover(stage, project).Count > 0 || HasUnprovedStageContinuation(stage) ||
        HasUnprovedCreatedValue(stage, handler) || stage.Parameters.Any(IsMessageBusParameter);

    // Wolverine cascades outgoing messages even when the handler takes them.
    static bool HasUnprovedCreatedValue(IMethodSymbol stage, IMethodSymbol handler) =>
        WolverineReturnTypes.CreatedValues(stage).Any(type => IsOutgoingMessages(type) ||
            !handler.Parameters.Any(parameter => SymbolEqualityComparer.Default.Equals(parameter.Type, type)));

    static bool IsOutgoingMessages(ITypeSymbol type) =>
        type is INamedTypeSymbol named && WolverineReturnTypes.IsAssignableTo(named, WellKnownTypes.WolverineOutgoingMessages);

    // A bus can publish through members the consequence discovery does not list.
    static bool IsMessageBusParameter(IParameterSymbol parameter) => IsMessageBusType(parameter.Type);

    static bool IsMessageBusType(ITypeSymbol? type) =>
        type is INamedTypeSymbol named && (WolverineReturnTypes.IsAssignableTo(named, WellKnownTypes.WolverineMessageBus) ||
            WolverineReturnTypes.IsAssignableTo(named, WellKnownTypes.WolverineCommandBus));

    // Wolverine also stops the chain on nonempty validation messages, without a HandlerContinuation.
    static bool HasUnprovedStageContinuation(IMethodSymbol method) => WolverineReturnTypes.CreatedValues(method).Any(type =>
        IsShortCircuitingResult(type) || (WolverineCompoundStages.IsValidationMethod(method) && IsValidationResult(type)));

    static bool IsValidationResult(ITypeSymbol type) => type switch
    {
        IArrayTypeSymbol { Rank: 1, ElementType.SpecialType: SpecialType.System_String } => true,
        INamedTypeSymbol named when DotNetSubjectIds.MetadataName(named) == "Wolverine.ValidationOutcome" => true,
        INamedTypeSymbol { TypeArguments: [{ SpecialType: SpecialType.System_String }] } named =>
            _validationMessageCollections.Contains(DotNetSubjectIds.MetadataName(named.OriginalDefinition)),
        _ => false
    };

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
        symbol is IParameterSymbol parameter
            ? !attribute.NamedArguments.Any(argument => argument.Key == "NaturalKey" && argument.Value.Value is not null) &&
              (IsExactMartenWriteAggregateAttribute(attribute, project, parameter.ContainingSymbol is IMethodSymbol method && IsHttpEndpoint(method)) ||
               IsExactAuthoredAttribute(attribute, WellKnownTypes.WolverineLegacyReadAggregateAttribute, project))
            : IsExactMartenAggregateHandlerAttribute(attribute, project);

    static bool IsExactMartenWriteAggregateAttribute(AttributeData attribute, DotNetProjectCompilation project, bool isHttpEndpoint) =>
        IsExactAuthoredAttribute(attribute, WellKnownTypes.WolverineLegacyWriteAggregateAttribute, project) ||
        IsExactAuthoredAttribute(attribute, WellKnownTypes.WolverineLegacyConsistentAggregateAttribute, project) ||
        (isHttpEndpoint && (IsExactAuthoredAttribute(attribute, WellKnownTypes.WolverineHttpAggregateAttribute, project) ||
            IsExactAuthoredAttribute(attribute, WellKnownTypes.WolverineHttpConsistentAggregateAttribute, project)));

    static bool IsExactMartenAggregateHandlerAttribute(AttributeData attribute, DotNetProjectCompilation project) =>
        IsExactAuthoredAttribute(attribute, WellKnownTypes.WolverineLegacyAggregateHandlerAttribute, project) ||
        IsExactAuthoredAttribute(attribute, WellKnownTypes.WolverineConsistentAggregateHandlerAttribute, project);

    static void ReportUnprovedIntegrationHandler(WolverineFactScope scope, IMethodSymbol method)
    {
        var reason = IsSessionWriteCandidate(method, scope.Project) ? "its session writes and save" : "its complete aggregate workflow";
        ReportIntegrationOmission(
            scope,
            method,
            $"Message handler '{DotNetMethodIdentity.DisplayName(method)}' is not emitted because the Wolverine-Marten adapter could not prove {reason}",
            "handler",
            "Wolverine-Marten message handler");
    }

    static void ReportIntegrationOmission(
        WolverineFactScope scope,
        IMethodSymbol method,
        string message,
        string subjectKind,
        string explanation) => scope.Diagnostics.Add(new()
    {
        Code = WolverineDiagnosticCodes.IntegrationEntryPointOmitted,
        Severity = GenerationDiagnosticSeverity.Warning,
        Outcome = GenerationDiagnosticOutcome.Unsupported,
        Message = message,
        Source = MethodEvidence(method, scope.Project, scope.Adapter, EvidenceStrength.Exact, explanation).Source,
        Subject = MethodSubject(scope.Project, method, subjectKind)
    });
}
