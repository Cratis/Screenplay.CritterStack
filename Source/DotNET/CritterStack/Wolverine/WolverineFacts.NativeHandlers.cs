// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Generation;
using Cratis.Screenplay.Generation.DotNet;
using Microsoft.CodeAnalysis;

namespace Cratis.CritterStack.Screenplay.Wolverine;

/// <summary>
/// Source-native emission of message handlers without persistence. Handlers and sagas that need persistence are reported, never dropped.
/// </summary>
internal static partial class WolverineFacts
{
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
            if (NeedsPersistence(scope, shape) || stages.Any(stage => StageNeedsPersistence(scope, stage)))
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

    static bool NeedsPersistence(WolverineFactScope scope, StateChangeShape shape) =>
        !HasNoPersistenceEffects(shape, scope.Project) ||
        HasDocumentPersistence(shape.Method, scope.Project) ||
        HasMartenOperations(scope, shape.Method) ||
        HasEventSourcingShape(shape) ||
        shape.Method.Parameters.Any(parameter => IsStateInputParameter(parameter, scope.Project)) ||
        shape.Aggregate is not null ||
        shape.StreamBindings.Count > 0 ||
        shape.ReturnConsequences.Any(consequence => consequence.MartenOperation is not null ||
            consequence.Kind is WolverineReturnConsequenceKind.PersistenceOperation or WolverineReturnConsequenceKind.SagaState);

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

    static void ReportNativeSagas(WolverineFactScope scope, WolverineHandlerDiscoveryPolicy policy)
    {
        // The saga facts are discarded, so no backend resolver is needed and every recognised saga is observed.
        var sagas = WolverineSagaFacts.Discover(scope.Project, scope.Adapter, scope.Subjects, policy);
        scope.Diagnostics.AddRange(sagas.Diagnostics);
        foreach (var saga in sagas.Facts.OfType<ArtifactFact>()
                     .Where(fact => fact.Definition.Key.Kind == ArtifactKind.Saga)
                     .DistinctBy(fact => fact.Definition.Key.Subject))
        {
            scope.Diagnostics.Add(NativeOmitted($"Saga '{saga.Definition.Name}' needs persistence", saga.Evidence.Source, saga.Definition.Key.Subject));
        }
    }

    // The native contribution is deliberately partial; everything it cannot yet represent completely is reported, never silently dropped.
    static GenerationDiagnostic NativeOmitted(string subjectDescription, SourceRange? source, SubjectId subject) => new()
    {
        Code = NativeHttpCommandOmittedCode,
        Severity = GenerationDiagnosticSeverity.Warning,
        Outcome = GenerationDiagnosticOutcome.Unsupported,
        Message = $"{subjectDescription} and is not yet emitted by the native Wolverine contribution",
        Source = source,
        Subject = subject
    };
}
