// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Generation;
using Cratis.Screenplay.Generation.DotNet;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Cratis.CritterStack.Screenplay.Wolverine;

/// <summary>
/// Source-native emission of sagas and of message handlers with supported consequences. What cannot be emitted yet is reported, never dropped.
/// </summary>
internal static partial class WolverineFacts
{
    // The native contribution is deliberately partial; everything it cannot yet represent completely is reported, never silently dropped.
    internal static GenerationDiagnostic NativeOmitted(string subjectDescription, SourceRange? source, SubjectId subject) => new()
    {
        Code = NativeHttpCommandOmittedCode,
        Severity = GenerationDiagnosticSeverity.Warning,
        Outcome = GenerationDiagnosticOutcome.Unsupported,
        Message = $"{subjectDescription} and is not yet emitted by the native Wolverine contribution",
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
            if (HasUnsupportedPersistence(scope, shape) || stages.Any(stage => StageNeedsPersistence(scope, stage)))
            {
                RememberOmittedCommand(scope, shape, requestType, omittedCommands);
                scope.Diagnostics.Add(NativeOmitted(
                    $"Message handler '{DotNetMethodIdentity.DisplayName(method)}' has persistence, state-input, saga or Marten consequences",
                    MethodEvidence(method, scope.Project, scope.Adapter, EvidenceStrength.Exact, "Wolverine message handler").Source,
                    MethodSubject(scope.Project, method, "handler")));
                return;
            }
        }

        AnalyzeWithSlicePattern(scope, method, null, owned => AnalyzeHandler(owned, method, validation));
    }

    static bool HasUnsupportedPersistence(WolverineFactScope scope, StateChangeShape shape) =>
        HasUnsupportedPersistenceApi(scope, shape.Method) ||
        HasEventSourcingShape(shape) ||
        IsAggregateWorkflow(shape.Method) ||
        !HasNoProducedEvents(shape) ||
        shape.AppendDiscovery.HasDirectWrite ||
        shape.Aggregate is not null ||
        shape.Method.Parameters.Any(parameter => IsUnsupportedStateInput(parameter, scope.Project)) ||
        shape.ReturnConsequences.Any(IsUnsupportedPersistenceReturn);

    static bool IsUnsupportedStateInput(IParameterSymbol parameter, DotNetProjectCompilation project) =>
        WolverineDcb.HasAttributedParameter(parameter, project) || WolverineEventStreams.IsEventStream(parameter.Type);

    static bool IsUnsupportedPersistenceReturn(WolverineReturnConsequence consequence) =>
        consequence.MartenOperation is not null ||
        consequence.Kind is WolverineReturnConsequenceKind.PersistenceOperation or WolverineReturnConsequenceKind.SagaState ||
        (consequence.Type is INamedTypeSymbol type && WolverineReturnTypes.IsAssignableTo(type, WellKnownTypes.WolverineMartenOp));

    static bool HasUnsupportedPersistenceApi(WolverineFactScope scope, IMethodSymbol method) =>
        HasDocumentPersistence(method, scope.Project) ||
        HasMartenOperations(scope, method) ||
        HasMartenAttribute(method) ||
        HasMartenAttribute(method.ContainingType) ||
        method.Parameters.Any(HasMartenAttribute) ||
        WolverineMethodSyntax.Declarations(method, scope.Project).Any(declaration =>
            declaration.Declaration.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(invocation =>
                declaration.SemanticModel.GetSymbolInfo(invocation).Symbol is IMethodSymbol called &&
                CritterStackAdapterProbe.IsIntegrationApi((called.ReducedFrom ?? called).ContainingNamespace.ToDisplayString())));

    static bool HasMartenAttribute(ISymbol symbol) =>
        symbol.GetAttributes().Any(attribute => IsMartenAttribute(attribute.AttributeClass));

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

    static bool StageNeedsPersistence(WolverineFactScope scope, WolverineCompoundStage stage) =>
        HasDocumentPersistence(stage.Method, scope.Project) ||
        DocumentDeletes(stage.Method, scope.Project).Any() ||
        HasMartenOperations(scope, stage.Method) ||
        stage.Method.Parameters.Any(parameter => IsStateInputParameter(parameter, scope.Project));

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
