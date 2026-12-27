// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Generation;
using Cratis.Screenplay.Generation.DotNet;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Cratis.CritterStack.Screenplay.Wolverine;

/// <summary>
/// Source-native emission of sagas and of message handlers with supported consequences. What cannot be emitted yet is reported, never dropped.
/// </summary>
internal static partial class WolverineFacts
{
    internal enum EntryPointOwner
    {
        Wolverine,
        Integration,
        Unproved
    }

    // The native contribution is deliberately partial; everything it cannot yet represent completely is reported, never silently dropped.
    internal static GenerationDiagnostic NativeOmitted(string subjectDescription, SourceRange? source, SubjectId subject, bool ownedByIntegration = false) => new()
    {
        Code = WolverineDiagnosticCodes.NativeEntryPointOmitted,
        Severity = GenerationDiagnosticSeverity.Warning,
        Outcome = GenerationDiagnosticOutcome.Unsupported,
        Message = ownedByIntegration
            ? $"{subjectDescription}; this entry point belongs to the Wolverine-Marten adapter (WolverineMartenScreenplayAdapter)"
            : $"{subjectDescription} and is not yet emitted by the native Wolverine contribution",
        Source = source,
        Subject = subject
    };

    static void EmitNativeHandler(
        WolverineFactScope scope,
        DotNetAnalysisContext context,
        IMethodSymbol method,
        WolverineValidationAuthorizationDiscoveryResult validation,
        HashSet<ArtifactKey> omittedCommands)
    {
        var request = RequestParameter(method, scope.Project);
        var requestType = request is not null ? MessageElementType(request.Type) : null;
        if (requestType is not null && !WolverineSagaTypes.IsSagaState(requestType, scope.Project))
        {
            if (EmitNativeDeleteHandler(scope, context, method, validation))
            {
                return;
            }

            var shape = DiscoverStateChangeShape(method, request, requestType, scope, isHttpEndpoint: false);
            var stages = WolverineCompoundStages.StagesFor(method, requestType, scope);
            var owner = ClassifyPersistence(scope, shape, request);
            if (owner != EntryPointOwner.Wolverine || stages.Any(stage => StageHasUnprovedConsequences(scope, stage)) ||
                HasUnreadOwnBeforeMessages(scope, method))
            {
                RememberOmittedCommand(scope, shape, requestType, omittedCommands);
                scope.Diagnostics.Add(NativeOmitted(
                    $"Message handler '{DotNetMethodIdentity.DisplayName(method)}' has persistence, state-input, saga or Marten consequences",
                    MethodEvidence(method, scope.Project, scope.Adapter, EvidenceStrength.Exact, "Wolverine message handler").Source,
                    MethodSubject(scope.Project, method, "handler"),
                    owner == EntryPointOwner.Integration));
                return;
            }
        }

        AnalyzeWithSlicePattern(scope, method, null, owned => AnalyzeHandler(owned, method, validation));
    }

    static EntryPointOwner ClassifyPersistence(
        WolverineFactScope scope,
        StateChangeShape shape,
        IParameterSymbol? request,
        HttpEndpoint? endpoint = null)
    {
        var project = scope.Project;
        if ((endpoint is null && HasReturnedMartenOperation(shape.Method)) || IsSessionWriteCandidate(shape.Method, project))
        {
            return EntryPointOwner.Integration;
        }

        if (HasUnsupportedPersistenceApi(scope, shape.Method) ||
            shape.Method.Parameters.Any(parameter => HasUnsupportedBoundary(parameter, project)) ||
            HasUnprovedReturns(shape, project))
        {
            return HasMartenAggregateWorkflow(shape.Method, project)
                ? EntryPointOwner.Integration
                : EntryPointOwner.Unproved;
        }

        return NeedsEventSourcingProof(shape, project) && !HasNativeEventSourcingProof(scope, shape, request, endpoint)
            ? EntryPointOwner.Unproved
            : EntryPointOwner.Wolverine;
    }

    static bool HasMartenAggregateWorkflow(IMethodSymbol method, DotNetProjectCompilation project) =>
        WolverineReadModelParameters.AttributeFor(method, project, WellKnownTypes.WolverineLegacyAggregateHandlerAttribute) is not null ||
        WolverineReadModelParameters.AttributeFor(method.ContainingType, project, WellKnownTypes.WolverineLegacyAggregateHandlerAttribute) is not null ||
        method.Parameters.Any(parameter =>
            WolverineReadModelParameters.AttributeFor(parameter, project, WellKnownTypes.WolverineLegacyWriteAggregateAttribute) is not null ||
            WolverineReadModelParameters.AttributeFor(parameter, project, WellKnownTypes.WolverineLegacyReadAggregateAttribute) is not null);

    static bool NeedsEventSourcingProof(StateChangeShape shape, DotNetProjectCompilation project, bool isMartenAggregate = false) =>
        HasEventSourcingShape(shape) || HasDeciderIntent(shape.Method, project, isMartenAggregate) || !HasNoProducedEvents(shape) ||
        shape.AppendDiscovery.HasDirectWrite || shape.Aggregate is not null ||
        shape.Method.Parameters.Any(parameter => IsAggregateParameter(parameter) || IsUnsupportedStateInput(parameter, project));

    // An AggregateHandler suffix alone does not imply a write for an integration-owned read handler.
    static bool HasDeciderIntent(IMethodSymbol method, DotNetProjectCompilation project, bool isMartenAggregate) =>
        isMartenAggregate ? HasNativeDeciderAttribute(method, project, isMartenAggregate: true) : IsAggregateWorkflow(method);

    static bool HasNativeEventSourcingProof(
        WolverineFactScope scope,
        StateChangeShape shape,
        IParameterSymbol? request,
        HttpEndpoint? endpoint)
    {
        var project = scope.Project;
        if ((endpoint is not null && !HasExactCommandVerb(endpoint, project)) ||
            HasUnsupportedEventSources(shape) || !HasOnlyProvedEventOperations(shape, project))
        {
            return false;
        }

        if (shape.Method.Parameters.Any(parameter => WolverineDcb.HasAttributedParameter(parameter, project)))
        {
            return endpoint is null && HasNativeDcbProof(scope, shape, request);
        }

        if (shape.Method.Parameters.Any(parameter => WolverineEventStreams.IsEventStream(parameter.Type)))
        {
            return HasNativeStreamProof(shape, project);
        }

        return HasNativeDeciderProof(shape, request, project, isHttpEndpoint: endpoint is not null);
    }

    static bool HasUnsupportedEventSources(StateChangeShape shape) =>
        shape.FetchedBindings.Count > 0 || shape.SessionAppends.Count > 0 ||
        (shape.ProvedReturnedEvents is null && (shape.BodyEvents.Length > 0 || shape.Yields.Count > 0)) || shape.AppendDiscovery.Unresolved.Count > 0 ||
        shape.Method.Parameters.Any(parameter => IsMartenType(parameter.Type));

    static bool HasNativeStreamProof(StateChangeShape shape, DotNetProjectCompilation project) =>
        shape.Aggregate is null && shape.ReturnEvents.Count == 0 && shape.AppendDiscovery.Appends.Count > 0 &&
        shape.Method.Parameters.Where(parameter => IsAggregateParameter(parameter) || WolverineEventStreams.IsEventStream(parameter.Type))
            .All(parameter => IsExactNativeType(parameter.Type, WellKnownTypes.JasperFxEventStream, project) &&
                HasExactNativeAttribute(parameter, WellKnownTypes.WolverineWriteModelAttribute, project) &&
                shape.ParameterBindings.Count(binding => binding.LoadsModel &&
                    SymbolEqualityComparer.Default.Equals(binding.Parameter, parameter)) == 1);

    static bool HasNativeDeciderProof(
        StateChangeShape shape,
        IParameterSymbol? request,
        DotNetProjectCompilation project,
        bool isHttpEndpoint,
        bool isMartenAggregate = false)
    {
        if (shape.Aggregate is not { } aggregate || !IsAuthoredStateType(aggregate.Type, project) ||
            shape.AppendDiscovery.HasDirectWrite || !HasProvedReturnedEvents(shape, project))
        {
            return false;
        }

        var explicitState = shape.Method.Parameters.Where(IsAggregateParameter).ToArray();
        var method = shape.Method;
        if (explicitState.Length > 0)
        {
            var exactMartenState = isMartenAggregate && aggregate.GetAttributes().Any(attribute =>
                IsExactMartenWriteAggregateAttribute(attribute, project, isHttpEndpoint));
            return HasExactDeciderState(aggregate, explicitState, project, exactMartenState) &&
                (isHttpEndpoint || exactMartenState || HasNativeDeciderAttribute(method, project, isMartenAggregate));
        }

        // Without a request an endpoint's [AggregateHandler] has no identity to load the stream by.
        return (!isHttpEndpoint || (isMartenAggregate && request is not null)) &&
            HasNativeDeciderAttribute(method, project, isMartenAggregate) &&
            IsEligibleDeciderState(aggregate, request, project) &&
            shape.Method.Parameters.Count(parameter => IsEligibleDeciderState(parameter, request, project)) == 1;
    }

    static bool HasProvedReturnedEvents(StateChangeShape shape, DotNetProjectCompilation project) =>
        shape.ProvedReturnedEvents is not null || (shape.ReturnEvents.Count > 0 && !CreatesEventCollection(shape.Method, project));

    // With such a value Wolverine appends only that collection, so no other returned value can be proved to be stored.
    static bool CreatesEventCollection(IMethodSymbol method, DotNetProjectCompilation project) =>
        WolverineEventCollections.SelectedSlot(WolverineReturnTypes.CreatedValues(method), project) is not null;

    static bool HasExactDeciderState(
        IParameterSymbol aggregate,
        IParameterSymbol[] explicitState,
        DotNetProjectCompilation project,
        bool exactMartenState) =>
        explicitState.Length == 1 && SymbolEqualityComparer.Default.Equals(explicitState[0], aggregate) &&
        (exactMartenState || HasExactNativeAttribute(aggregate, WellKnownTypes.WolverineWriteModelAttribute, project));

    static bool HasNativeDeciderAttribute(IMethodSymbol method, DotNetProjectCompilation project, bool isMartenAggregate) =>
        HasNativeDeciderMetadata(method, project, isMartenAggregate) || HasNativeDeciderMetadata(method.ContainingType, project, isMartenAggregate);

    static bool HasNativeDeciderMetadata(ISymbol symbol, DotNetProjectCompilation project, bool isMartenAggregate) =>
        HasExactNativeAttribute(symbol, WellKnownTypes.WolverineAggregateHandlerAttribute, project) ||
        (isMartenAggregate && symbol.GetAttributes().Any(attribute => IsExactMartenAggregateHandlerAttribute(attribute, project)));

    static bool IsEligibleDeciderState(IParameterSymbol parameter, IParameterSymbol? request, DotNetProjectCompilation project) =>
        !SymbolEqualityComparer.Default.Equals(parameter, request) &&
        !IsInfrastructureParameter(parameter.Type) && !IsStateInputParameter(parameter, project) &&
        IsAuthoredStateType(parameter.Type, project);

    static bool IsAuthoredStateType(ITypeSymbol type, DotNetProjectCompilation project) =>
        IsSourceType(type) && WolverineSymbolAuthority.IsAuthoredOrMetadataSymbol(type, project);

    static bool HasNativeDcbProof(WolverineFactScope scope, StateChangeShape shape, IParameterSymbol? request)
    {
        var project = scope.Project;
        return request is not null && shape.Dcb is { IsBoundaryParameter: false, QueryResolved: true } dcb &&
            HasExactNativeAttribute(dcb.Parameter, WellKnownTypes.WolverineDcbModelAttribute, project) &&
            IsNativeDcbCompanion(dcb.Companion, request, project) &&
            !shape.Method.Parameters.Any(parameter => IsAggregateParameter(parameter) || WolverineEventStreams.IsEventStream(parameter.Type)) &&
            !shape.AppendDiscovery.HasDirectWrite && !HasUnsupportedPersistenceApi(scope, dcb.Companion) &&
            shape.Method.ContainingType.GetMembers().OfType<IMethodSymbol>()
                .Count(method => IsNativeDcbCompanion(method, request, project)) == 1;
    }

    static bool IsNativeDcbCompanion(IMethodSymbol method, IParameterSymbol request, DotNetProjectCompilation project) =>
        method.DeclaredAccessibility == Accessibility.Public && method.MethodKind == MethodKind.Ordinary &&
        !IsIgnoredMethod(method) && IsDcbCompanionName(method.Name) &&
        IsExactNativeType(WolverineReturnTypes.UnwrapTask(method.ReturnType), WellKnownTypes.JasperFxEventTagQuery, project) &&
        method.Parameters.Count(parameter => SymbolEqualityComparer.Default.Equals(parameter.Type, request.Type)) == 1 &&
        WolverineMethodSyntax.Declarations(method, project).Any();

    static bool IsDcbCompanionName(string name) =>
        string.Equals(name, "Before", StringComparison.Ordinal) || string.Equals(name, "BeforeAsync", StringComparison.Ordinal) ||
        string.Equals(name, "Load", StringComparison.Ordinal) || string.Equals(name, "LoadAsync", StringComparison.Ordinal);

    static bool HasOnlyProvedEventOperations(StateChangeShape shape, DotNetProjectCompilation project) =>
        WolverineMethodSyntax.Declarations(shape.Method, project).All(declaration =>
            (shape.ProvedReturnedEvents is { AreYielded: true } || !declaration.Declaration.DescendantNodes().OfType<YieldStatementSyntax>().Any()) &&
            declaration.Declaration.DescendantNodes().OfType<InvocationExpressionSyntax>().All(invocation =>
                IsProvedEventOperation(declaration.SemanticModel, invocation, shape, project)) &&
            (shape.Dcb is null || !declaration.Declaration.DescendantNodes().OfType<ExpressionSyntax>().Any(expression =>
                IsDcbPersistenceWrapper(declaration.SemanticModel.GetTypeInfo(expression).Type, project))));

    static bool IsProvedEventOperation(
        SemanticModel model,
        InvocationExpressionSyntax syntax,
        StateChangeShape shape,
        DotNetProjectCompilation project)
    {
        if (shape.ProvedStreamStart?.Contains(syntax) == true || shape.ProvedDocumentOperation?.Contains(syntax) == true ||
            shape.ProvedSessionWrites?.Contains(syntax) == true)
        {
            return true;
        }

        if (model.GetOperation(syntax) is not IInvocationOperation invocation)
        {
            return !IsStreamAppendName(syntax.Expression switch
            {
                MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText,
                MemberBindingExpressionSyntax binding => binding.Name.Identifier.ValueText,
                SimpleNameSyntax name => name.Identifier.ValueText,
                _ => null
            });
        }

        var called = invocation.TargetMethod;
        if (IsStreamAppendName(called.Name))
        {
            return IsExactNativeType(called.ContainingType, WellKnownTypes.JasperFxEventStream, project) &&
                WolverineEventStreams.IsExactAppend(invocation, project) &&
                shape.AppendDiscovery.Appends.Any(append => append.Binding.Parameter is not null &&
                    append.Source == CritterStackSource.RangeForProject(syntax.GetLocation(), project));
        }

        return !IsMartenType((called.ReducedFrom ?? called).ContainingType) &&
            !IsPersistenceAppend(syntax, model) &&
            !string.Equals(called.Name, "FetchForWriting", StringComparison.Ordinal) &&
            !string.Equals(called.Name, "FetchManyForWriting", StringComparison.Ordinal);
    }

    static bool IsStreamAppendName(string? name) =>
        string.Equals(name, "AppendOne", StringComparison.Ordinal) || string.Equals(name, "AppendMany", StringComparison.Ordinal);

    static bool IsDcbPersistenceWrapper(ITypeSymbol? type, DotNetProjectCompilation project) =>
        IsExactNativeType(type, WellKnownTypes.WolverineEventsToAppend, project) ||
        IsExactNativeType(type, WellKnownTypes.WolverineEvents, project);

    static bool HasExactCommandVerb(HttpEndpoint endpoint, DotNetProjectCompilation project)
    {
        var name = endpoint.Verb switch
        {
            "POST" => "Wolverine.Http.WolverinePostAttribute",
            "PUT" => "Wolverine.Http.WolverinePutAttribute",
            "PATCH" => "Wolverine.Http.WolverinePatchAttribute",
            "DELETE" => "Wolverine.Http.WolverineDeleteAttribute",
            "HEAD" => "Wolverine.Http.WolverineHeadAttribute",
            "OPTIONS" => "Wolverine.Http.WolverineOptionsAttribute",
            _ => null
        };
        if (name is null)
        {
            return false;
        }

        // A second verb-like attribute could be the one that supplied the shared endpoint's route.
        var verbAttributes = endpoint.Method.GetAttributes().Where(attribute => IsEndpointAttribute(attribute.AttributeClass)).ToArray();
        return verbAttributes.Length == 1 && IsExactAuthoredAttribute(verbAttributes[0], name, project);
    }

    static bool IsEndpointAttribute(INamedTypeSymbol? type) => type is not null &&
        (DotNetSymbols.IsOrInheritsFrom(type, WellKnownTypes.WolverineHttpMethodAttribute) ||
         (string.Equals(type.ContainingNamespace.ToDisplayString(), "Wolverine.Http", StringComparison.Ordinal) &&
          type.Name.StartsWith("Wolverine", StringComparison.Ordinal) && type.Name.EndsWith("Attribute", StringComparison.Ordinal)));

    static bool HasExactNativeAttribute(ISymbol symbol, string metadataName, DotNetProjectCompilation project) =>
        symbol.GetAttributes().Any(attribute => IsExactAuthoredAttribute(attribute, metadataName, project));

    static bool IsExactAuthoredAttribute(AttributeData attribute, string metadataName, DotNetProjectCompilation project) =>
        attribute.ApplicationSyntaxReference?.SyntaxTree is { } tree && project.AuthoredSyntaxTrees.Contains(tree) &&
        !DotNetGeneratedSource.IsGenerated(tree) && IsExactNativeType(attribute.AttributeClass, metadataName, project);

    static bool IsExactNativeType(ITypeSymbol? type, string metadataName, DotNetProjectCompilation project) =>
        type is INamedTypeSymbol named && project.Compilation.GetTypeByMetadataName(metadataName) is { } expected &&
        SymbolEqualityComparer.Default.Equals(named.OriginalDefinition, expected) &&
        WolverineSymbolAuthority.IsAuthoredOrMetadataSymbol(expected, project);

    static bool IsMartenType(ITypeSymbol type)
    {
        var @namespace = type.ContainingNamespace?.ToDisplayString() ?? string.Empty;
        return CritterStackAdapterProbe.IsMartenApi(@namespace) || CritterStackAdapterProbe.IsIntegrationApi(@namespace);
    }

    static bool HasUnsupportedBoundary(IParameterSymbol parameter, DotNetProjectCompilation project) =>
        IsExactNativeType(parameter.Type, WellKnownTypes.JasperFxEventBoundary, project) ||
        (parameter.Type is INamedTypeSymbol named && named.AllInterfaces.Any(type =>
            IsExactNativeType(type, WellKnownTypes.JasperFxEventBoundary, project))) ||
        (!IsStateInputParameter(parameter, project) &&
            WolverineReadModelParameters.AttributeFor(parameter.Type, project, WellKnownTypes.JasperFxBoundaryAggregateAttribute) is not null);

    static bool IsUnsupportedStateInput(IParameterSymbol parameter, DotNetProjectCompilation project) =>
        WolverineDcb.HasAttributedParameter(parameter, project) || WolverineEventStreams.IsEventStream(parameter.Type);

    static bool HasUnprovedReturns(StateChangeShape shape, DotNetProjectCompilation project) =>
        HasUnprovedOutgoingMessages(shape.Method, project) || shape.ReturnConsequences
            .Any(consequence => consequence.Slot != shape.ProvedReturnedEvents?.Slot &&
                consequence.Slot != shape.ProvedStreamStart?.Slot &&
                consequence.Slot != shape.ProvedDocumentOperation?.Slot && IsUnsupportedPersistenceReturn(consequence));

    static bool IsUnsupportedPersistenceReturn(WolverineReturnConsequence consequence) =>
        consequence.MartenOperation is not null ||
        consequence.Kind is WolverineReturnConsequenceKind.PersistenceOperation or WolverineReturnConsequenceKind.SagaState
            or WolverineReturnConsequenceKind.SideEffect or WolverineReturnConsequenceKind.Unknown ||
        (consequence.Type is INamedTypeSymbol type && WolverineReturnTypes.IsAssignableTo(type, WellKnownTypes.WolverineMartenOp));

    static bool HasUnsupportedPersistenceApi(
        WolverineFactScope scope,
        IMethodSymbol method,
        bool isMartenAggregate = false,
        INamedTypeSymbol? admittedAggregateHandlerType = null,
        WolverineProvedStreamStart? provedStart = null,
        WolverineProvedDocumentOperation? provedDocument = null,
        WolverineProvedSessionWrites? provedWrites = null) =>
        HasUnprovedPersistenceCalls(scope, method, provedDocument, provedWrites) ||
        HasUnsupportedMartenAttribute(method, scope.Project, isMartenAggregate) ||
        HasUnsupportedMartenAttribute(
            method.ContainingType,
            scope.Project,
            isMartenAggregate || SymbolEqualityComparer.Default.Equals(method.ContainingType, admittedAggregateHandlerType)) ||
        method.Parameters.Any(parameter => HasUnsupportedMartenAttribute(parameter, scope.Project, isMartenAggregate)) ||
        WolverineMethodSyntax.Declarations(method, scope.Project).Any(declaration =>
            declaration.Declaration.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(invocation =>
                provedStart?.Contains(invocation) != true && provedDocument?.Contains(invocation) != true && provedWrites?.Contains(invocation) != true &&
                declaration.SemanticModel.GetSymbolInfo(invocation).Symbol is IMethodSymbol called &&
                CritterStackAdapterProbe.IsIntegrationApi((called.ReducedFrom ?? called).ContainingNamespace.ToDisplayString())));

    static bool HasUnsupportedMartenAttribute(ISymbol symbol, DotNetProjectCompilation project, bool isMartenAggregate) =>
        symbol.GetAttributes().Any(attribute => IsMartenAttribute(attribute.AttributeClass) &&
            (!isMartenAggregate || !IsSupportedMartenAggregateAttribute(symbol, attribute, project)));

    static bool IsMartenAttribute(INamedTypeSymbol? attributeType)
    {
        for (var type = attributeType; type is not null; type = type.BaseType)
        {
            if (CritterStackAdapterProbe.IsIntegrationApi(type.ContainingNamespace.ToDisplayString()))
            {
                return true;
            }
        }

        return false;
    }

    static bool HasUnprovedPersistenceCalls(
        WolverineFactScope scope,
        IMethodSymbol method,
        WolverineProvedDocumentOperation? provedDocument = null,
        WolverineProvedSessionWrites? provedWrites = null) =>
        HasDocumentPersistence(method, scope.Project, provedDocument, provedWrites) ||
        HasMartenOperations(scope, method, provedWrites) ||
        HasUnprovedSessionCalls(method, scope.Project, provedWrites);

    static bool StageHasUnprovedConsequences(WolverineFactScope scope, WolverineCompoundStage stage) =>
        HasUnprovedPersistenceCalls(scope, stage.Method) ||
        DocumentDeletes(stage.Method, scope.Project).Any() ||
        HasUnprovedStageReturns(scope, stage) ||
        HasExactNativeAttribute(stage.Method, WellKnownTypes.WolverineAggregateHandlerAttribute, scope.Project) ||
        stage.Method.Parameters.Any(parameter => IsStateInputParameter(parameter, scope.Project) ||
            IsUnsupportedStateInput(parameter, scope.Project) || HasUnsupportedBoundary(parameter, scope.Project));

    static bool HasUnreadOwnBeforeMessages(WolverineFactScope scope, IMethodSymbol method) =>
        WolverineCompoundStages.OwnRunnableBeforeStagesFor(method, scope.Project)
            .Any(stage => HasUnprovedReturnedMessages(stage, scope.Project));

    // Wolverine captures only the messages a stage returns, so a collection it builds for itself needs no proof.
    static bool HasUnprovedReturnedMessages(WolverineCompoundStage stage, DotNetProjectCompilation project) =>
        OutgoingMessageSlots(stage.Method).Length > 0 && HasUnprovedOutgoingMessages(stage.Method, project);

    // A delete-only command lists no messages, so it cannot stand for an entry point whose before methods send any.
    static bool OwnBeforeStagesSend(WolverineFactScope scope, IMethodSymbol method) =>
        HasUnreadOwnBeforeMessages(scope, method) ||
        WolverineCompoundStages.OwnRunnableBeforeStagesFor(method, scope.Project).Any(stage =>
            DiscoverStageOutgoingMessages(stage.Method, scope.Project).Count > 0 ||
            WolverineBusConsequences.Discover(stage.Method, scope.Project).Count > 0);

    static bool HasUnprovedStageReturns(WolverineFactScope scope, WolverineCompoundStage stage) =>
        HasUnprovedReturnedMessages(stage, scope.Project) || WolverineReturnTypes.CreatedValues(stage.Method).Any(type =>
            type is INamedTypeSymbol named && WolverineReturnTypes.IsAssignableTo(named, WellKnownTypes.WolverineSideEffect));

    // An endpoint forwarding to a handler that would own this command must still defer to it, although the command is not emitted yet.
    static void RememberOmittedCommand(
        WolverineFactScope scope,
        StateChangeShape shape,
        INamedTypeSymbol requestType,
        HashSet<ArtifactKey> omittedCommands)
    {
        if (HasNoPersistenceEffects(shape, scope.Project))
        {
            return;
        }

        var ownership = IsLegacyPersistingShape(scope, shape.Method, shape)
            ? BackendOwnership.Legacy
            : scope.Resolver?.ForMethod(scope.Project, shape.Method) ?? BackendOwnership.Legacy;
        if (ownership.CanEmit)
        {
            var subject = scope.Subjects.SubjectForType(scope.Project, requestType);
            omittedCommands.Add(scope.WithOwnership(ownership).Key(subject, ArtifactKind.Command));
        }
    }

    static void EmitNativeSagas(WolverineFactScope scope, DotNetAnalysisContext context, WolverineHandlerDiscoveryPolicy policy)
    {
        var sagas = WolverineSagaFacts.Discover(scope.Project, scope.Adapter, scope.Subjects, policy, scope.Resolver, new(context, scope.Facts));
        scope.Diagnostics.AddRange(sagas.Diagnostics);
    }
}
