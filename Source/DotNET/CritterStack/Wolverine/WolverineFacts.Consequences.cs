// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Generation;
using Cratis.Screenplay.Generation.DotNet;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Cratis.CritterStack.Screenplay.Wolverine;

internal static partial class WolverineFacts
{
    const string DelayedCascade = "delayed";

    static void AddDirectBusConsequences(
        MessageEmission emission,
        IMethodSymbol method,
        List<GenerationDiagnostic> diagnostics,
        IReadOnlyList<WolverineBusConsequence>? discovered = null)
    {
        foreach (var consequence in discovered ?? WolverineBusConsequences.Discover(method, emission.Project))
        {
            if (!IsPublishedMessage(consequence, emission.Project))
            {
                continue;
            }

            var messageType = (INamedTypeSymbol)consequence.MessageType;
            var messageSubject = emission.Subjects.SubjectForType(emission.Project, messageType);
            AddMessageRelationship(
                emission,
                messageType,
                RelationshipKind.Publishes,
                $"wolverine:publishes:{consequence.Discriminator}:{emission.SourceSubject.Value}:{messageSubject.Value}",
                consequence.Discriminator);
            diagnostics.Add(DirectBusDiagnostic(emission, method, consequence, messageType));
        }
    }

    static bool IsPublishedMessage(WolverineBusConsequence consequence, DotNetProjectCompilation project) =>
        consequence.MessageType is INamedTypeSymbol messageType &&
        IsEventPayloadType(messageType) &&
        !WolverineSagaTypes.IsSagaState(messageType, project);

    static GenerationDiagnostic DirectBusDiagnostic(
        MessageEmission emission,
        IMethodSymbol method,
        WolverineBusConsequence consequence,
        INamedTypeSymbol messageType) => new()
        {
            Code = consequence.IsScheduled
                ? WolverineDiagnosticCodes.DelayedMessageOmitted
                : WolverineDiagnosticCodes.DirectMessageDeliveryOmitted,
            Severity = GenerationDiagnosticSeverity.Warning,
            Outcome = GenerationDiagnosticOutcome.Unsupported,
            Message = consequence.IsScheduled
                ? $"Handler '{method.ContainingType.Name}.{method.Name}' schedules '{messageType.Name}', which the current Screenplay language cannot represent"
                : $"Handler '{method.ContainingType.Name}.{method.Name}' performs Wolverine {consequence.Discriminator} delivery of '{messageType.Name}', which the current Screenplay language cannot represent",
            Source = emission.Evidence.Source,
            Subject = emission.SourceSubject
        };

    static List<WolverineOutgoingMessageConsequence> DiscoverOutgoingMessages(
        IMethodSymbol method,
        DotNetProjectCompilation project) =>
    [
        .. WolverineMethodSyntax.Declarations(method, project)
            .SelectMany(_ => OutgoingMessageElements(_.Declaration, _.SemanticModel)
                .Select(element => OutgoingMessage(element, _.SemanticModel, project)))
            .OfType<WolverineOutgoingMessageConsequence>()
    ];

    static IEnumerable<ExpressionElementSyntax> OutgoingMessageElements(MethodDeclarationSyntax declaration, SemanticModel semanticModel) =>
        declaration.DescendantNodes()
            .OfType<CollectionExpressionSyntax>()
            .Where(collection => IsOutgoingMessagesCollection(semanticModel.GetTypeInfo(collection).ConvertedType))
            .SelectMany(collection => collection.Elements.OfType<ExpressionElementSyntax>());

    static bool IsOutgoingMessagesCollection(ITypeSymbol? type) =>
        type is INamedTypeSymbol collectionType &&
        DotNetSubjectIds.MetadataName(collectionType.OriginalDefinition) == WellKnownTypes.WolverineOutgoingMessages;

    static WolverineOutgoingMessageConsequence? OutgoingMessage(
        ExpressionElementSyntax element,
        SemanticModel semanticModel,
        DotNetProjectCompilation project)
    {
        if (semanticModel.GetTypeInfo(element.Expression).Type is not INamedTypeSymbol elementType)
        {
            return null;
        }

        var messageType = IsWolverineDeliveryEnvelope(elementType) && elementType.TypeArguments.FirstOrDefault() is INamedTypeSymbol delivered
            ? delivered
            : elementType;
        if (!IsEventPayloadType(messageType) || WolverineSagaTypes.IsSagaState(messageType, project))
        {
            return null;
        }

        var delayed = element.Expression.DescendantNodesAndSelf()
            .OfType<InvocationExpressionSyntax>()
            .Any(_ => _.Expression.ToString().Contains("Delayed", StringComparison.Ordinal) || IsScheduledAt(_, semanticModel));
        return new(messageType, delayed);
    }

    static bool IsWolverineDeliveryEnvelope(INamedTypeSymbol type)
    {
        var name = DotNetSubjectIds.MetadataName(type.OriginalDefinition);
        return string.Equals(name, WellKnownTypes.WolverineDeliveryMessage, StringComparison.Ordinal) ||
            string.Equals(name, WellKnownTypes.WolverineScheduledMessage, StringComparison.Ordinal);
    }

    static bool IsScheduledAt(InvocationExpressionSyntax invocation, SemanticModel semanticModel) =>
        semanticModel.GetSymbolInfo(invocation).Symbol is IMethodSymbol method &&
        string.Equals(method.Name, "ScheduledAt", StringComparison.Ordinal) &&
        string.Equals(method.ContainingType.ContainingNamespace.ToDisplayString(), "Wolverine", StringComparison.Ordinal);

    static void AddOutgoingMessages(
        MessageEmission emission,
        IMethodSymbol method,
        IReadOnlyList<WolverineOutgoingMessageConsequence> consequences,
        List<GenerationDiagnostic> diagnostics)
    {
        foreach (var consequence in consequences)
        {
            var messageSubject = emission.Subjects.SubjectForType(emission.Project, consequence.MessageType);
            AddMessageRelationship(
                emission,
                consequence.MessageType,
                RelationshipKind.Cascades,
                $"wolverine:cascades:{emission.SourceSubject.Value}:{messageSubject.Value}",
                consequence.Delayed ? DelayedCascade : "immediate");

            if (consequence.Delayed)
            {
                diagnostics.Add(DelayedDispatchDiagnostic(emission, method, consequence.MessageType));
            }
        }
    }

    static GenerationDiagnostic DelayedDispatchDiagnostic(MessageEmission emission, IMethodSymbol method, INamedTypeSymbol messageType) => new()
    {
        Code = WolverineDiagnosticCodes.DelayedMessageOmitted,
        Severity = GenerationDiagnosticSeverity.Warning,
        Outcome = GenerationDiagnosticOutcome.Unsupported,
        Message = $"Handler '{method.ContainingType.Name}.{method.Name}' dispatches '{messageType.Name}' after a delay, which the current Screenplay language cannot represent",
        Source = emission.Evidence.Source,
        Subject = emission.SourceSubject
    };

    static void AddReturnConsequences(
        MessageEmission emission,
        IReadOnlyList<WolverineReturnConsequence> consequences)
    {
        foreach (var consequence in consequences.Where(_ => _.MartenOperation is not null))
        {
            AddMartenOperation(emission, consequence);
        }

        foreach (var consequence in consequences.Where(IsCascadeConsequence))
        {
            var messageType = (INamedTypeSymbol)consequence.Type;
            var messageSubject = emission.Subjects.SubjectForType(emission.Project, messageType);
            AddMessageRelationship(
                emission,
                messageType,
                RelationshipKind.Cascades,
                $"wolverine:cascades:return:{emission.SourceSubject.Value}:{consequence.Slot}:{messageSubject.Value}",
                $"return-slot:{consequence.Slot}");
        }
    }

    static void AddMartenOperation(MessageEmission emission, WolverineReturnConsequence consequence)
    {
        var operation = consequence.MartenOperation!;
        var targetSubject = emission.Subjects.SubjectForType(emission.Project, operation.ModelType);
        var startsStream = operation.FactoryName == "StartStream";
        var evidence = emission.Evidence with
        {
            Explanation = $"Wolverine returned MartenOps.{operation.FactoryName} operation for {operation.ModelType.Name}"
        };
        var key = BackendOccurrenceKeys.Artifact(targetSubject, startsStream ? ArtifactKind.Aggregate : ArtifactKind.ReadModel, emission.Ownership);
        var file = SourceFileOf(operation.ModelType, emission.Project);
        if (emission.NativeContext is { } context)
        {
            DeclareNativeArtifact(emission.Facts, context, new(key, operation.ModelType.Name, file, operation.ModelType, evidence));
        }
        else
        {
            emission.Facts.Add(Artifact(
                $"wolverine:marten-op:{(startsStream ? "aggregate" : "document")}:{targetSubject.Value}",
                key,
                operation.ModelType.Name,
                file,
                DotNetTypeShapes.PropertiesOf(operation.ModelType),
                evidence));
        }

        var kind = operation.FactoryName switch
        {
            "Delete" => RelationshipKind.Deletes,
            "Update" => RelationshipKind.Updates,
            "StartStream" => RelationshipKind.StartsStream,
            _ => RelationshipKind.Stores
        };
        emission.Facts.Add(Relationship(
            $"wolverine:marten-op:{emission.SourceSubject.Value}:{consequence.Slot}:{kind}:{targetSubject.Value}",
            emission.SourceSubject,
            kind,
            targetSubject,
            evidence,
            discriminator: $"marten-op:{consequence.Slot}",
            isCollection: operation.FactoryName == "StoreMany",
            sourceScope: emission.Ownership.Scope,
            targetScope: emission.Ownership.Scope));
    }

    static void AddCompoundStageConsequences(
        WolverineFactScope scope,
        SubjectId sourceSubject,
        IMethodSymbol entryPoint,
        IReadOnlyList<WolverineCompoundStage> stages)
    {
        foreach (var stage in stages)
        {
            AddCompoundStage(scope, sourceSubject, entryPoint, stage);
        }
    }

    // Validation, load and own before methods Wolverine runs although the shared stage matcher does not select them.
    static IEnumerable<WolverineCompoundStage> UnmatchedBeforeStagesFor(WolverineFactScope scope, IMethodSymbol entryPoint)
    {
        var source = new WolverineCompoundStageSource(scope.Project, scope.MiddlewareRegistrations);
        var isHttpEndpoint = IsHttpEndpoint(entryPoint);
        return WolverineCompoundStages.ValidationStagesFor(entryPoint, source, isHttpEndpoint)
            .Concat(WolverineCompoundStages.LoadStagesFor(entryPoint, source, isHttpEndpoint))
            .Concat(WolverineCompoundStages.OwnRunnableBeforeStagesFor(entryPoint, scope.Project))
            .DistinctBy(stage => stage.Method, SymbolEqualityComparer.Default);
    }

    static void AddUnmatchedBeforeStageConsequences(
        WolverineFactScope scope,
        SubjectId sourceSubject,
        IMethodSymbol entryPoint,
        WolverineCompoundStage stage)
    {
        var emission = EmissionFor(scope, sourceSubject, StageEvidence(scope, entryPoint, stage));
        AddStageOutgoingMessages(emission, stage, scope.Diagnostics);
        AddStageBusConsequences(scope, sourceSubject, entryPoint, stage);
    }

    static Evidence StageEvidence(WolverineFactScope scope, IMethodSymbol entryPoint, WolverineCompoundStage stage) =>
        MethodEvidence(
            stage.Method,
            scope.Project,
            scope.Adapter,
            EvidenceStrength.Exact,
            $"Wolverine compound handler {stage.StageKind} stage for '{DotNetMethodIdentity.DisplayName(entryPoint)}'");

    // Of the values a stage returns, Wolverine sends only the outgoing messages of one that runs before the handler.
    static void AddStageOutgoingMessages(MessageEmission emission, WolverineCompoundStage stage, List<GenerationDiagnostic> diagnostics)
    {
        if (!CapturesReturnedMessages(stage))
        {
            return;
        }

        foreach (var outgoing in DiscoverStageOutgoingMessages(stage.Method, emission.Project))
        {
            AddStageCascade(emission, stage, outgoing.MessageType);
            if (outgoing.Delayed)
            {
                diagnostics.Add(DelayedDispatchDiagnostic(emission, stage.Method, outgoing.MessageType));
            }
        }
    }

    // Wolverine captures only what a stage returns, so a collection built in one that returns none is never sent.
    static List<WolverineOutgoingMessageConsequence> DiscoverStageOutgoingMessages(IMethodSymbol method, DotNetProjectCompilation project) =>
        OutgoingMessageSlots(method).Length > 0 ? DiscoverOutgoingMessages(method, project) : [];

    static bool CapturesReturnedMessages(WolverineCompoundStage stage) =>
        !stage.DiscardsReturnedMessages && _messageCapturingStages.Contains(stage.StageKind, StringComparer.Ordinal);

    // A bus call in a stage is read like one in the entry point body, whose publications are already in the facts.
    static void AddStageBusConsequences(
        WolverineFactScope scope,
        SubjectId sourceSubject,
        IMethodSymbol entryPoint,
        WolverineCompoundStage stage)
    {
        var consequences = WolverineBusConsequences.Discover(stage.Method, scope.Project)
            .Distinct()
            .Where(_ => !IsAlreadyPublished(scope, sourceSubject, _))
            .ToArray();
        if (consequences.Length == 0)
        {
            return;
        }

        var evidence = MethodEvidence(
            stage.Method,
            scope.Project,
            scope.Adapter,
            EvidenceStrength.Exact,
            $"Wolverine compound handler {stage.StageKind} stage for '{DotNetMethodIdentity.DisplayName(entryPoint)}'");
        AddDirectBusConsequences(EmissionFor(scope, sourceSubject, evidence), entryPoint, scope.Diagnostics, consequences);
    }

    static bool IsAlreadyPublished(WolverineFactScope scope, SubjectId sourceSubject, WolverineBusConsequence consequence)
    {
        if (consequence.MessageType is not INamedTypeSymbol messageType)
        {
            return false;
        }

        var messageSubject = scope.Subjects.SubjectForType(scope.Project, messageType);
        return scope.Facts.OfType<RelationshipFact>().Any(_ =>
            _.Definition.Key.Kind == RelationshipKind.Publishes &&
            _.Definition.Key.Source == sourceSubject &&
            _.Definition.Key.Target == messageSubject &&
            _.Definition.Key.Discriminator == consequence.Discriminator);
    }

    static void AddCompoundStage(
        WolverineFactScope scope,
        SubjectId sourceSubject,
        IMethodSymbol entryPoint,
        WolverineCompoundStage stage)
    {
        var entryPointName = DotNetMethodIdentity.DisplayName(entryPoint);
        if (stage.IsFailurePath)
        {
            AddFailureStage(scope, sourceSubject, entryPointName, stage);
            return;
        }

        var evidence = MethodEvidence(
            stage.Method,
            scope.Project,
            scope.Adapter,
            EvidenceStrength.Exact,
            $"Wolverine compound handler {stage.StageKind} stage for '{entryPointName}'");
        var emission = EmissionFor(scope, sourceSubject, evidence);

        AddStageOutgoingMessages(emission, stage, scope.Diagnostics);

        AddStageBusConsequences(scope, sourceSubject, entryPoint, stage);
        var canShortCircuit = WolverineReturnConsequences.Classify(
                stage.Method,
                scope.Project,
                isHttpEndpoint: false,
                aggregateWorkflow: false,
                hasEventStream: false)
            .Any(_ => IsCompoundStageControl(_.Type));
        scope.Diagnostics.Add(new()
        {
            Code = WolverineDiagnosticCodes.CompoundStageOmitted,
            Severity = GenerationDiagnosticSeverity.Information,
            Outcome = GenerationDiagnosticOutcome.Unsupported,
            Message = $"Compound handler stage '{stage.Method.Name}' ({stage.StageKind}) participates in entry point '{entryPointName}' and {(canShortCircuit ? "can short-circuit" : "does not expose recognized short-circuit control")}; its data-loading and continuation semantics are not fully represented",
            Source = evidence.Source,
            Subject = sourceSubject
        });
    }

    static void AddStageCascade(
        MessageEmission emission,
        WolverineCompoundStage stage,
        INamedTypeSymbol messageType)
    {
        var messageSubject = emission.Subjects.SubjectForType(emission.Project, messageType);

        // The entry point or another stage may already send this message now; the model relates the two once.
        if (UndelayedCascadeTargets(emission).Contains(messageSubject))
        {
            return;
        }

        var relationshipId = $"wolverine:cascades:stage:{emission.SourceSubject.Value}:{stage.Method.MetadataName}:{messageSubject.Value}";
        AddMessageRelationship(emission, messageType, RelationshipKind.Cascades, relationshipId, $"stage:{stage.Method.Name}");
    }

    static IEnumerable<SubjectId> UndelayedCascadeTargets(MessageEmission emission) => emission.Facts.OfType<RelationshipFact>()
        .Select(fact => fact.Definition.Key)
        .Where(key => key.Kind == RelationshipKind.Cascades && key.Source == emission.SourceSubject && key.Discriminator != DelayedCascade)
        .Select(key => key.Target);

    static void AddHandlerChainConfigurationDiagnostics(
        WolverineFactScope scope,
        SubjectId entryPointSubject,
        IMethodSymbol entryPoint)
    {
        var entryPointName = DotNetMethodIdentity.DisplayName(entryPoint);
        foreach (var configure in entryPoint.ContainingType.GetMembers()
                     .OfType<IMethodSymbol>()
                     .Where(_ => IsHandlerChainConfigure(_, scope.Project)))
        {
            var evidence = MethodEvidence(
                configure,
                scope.Project,
                scope.Adapter,
                EvidenceStrength.Exact,
                $"Wolverine per-chain configuration for '{entryPointName}'");
            scope.Diagnostics.Add(new()
            {
                Code = WolverineDiagnosticCodes.HandlerChainConfigurationOmitted,
                Severity = GenerationDiagnosticSeverity.Information,
                Outcome = GenerationDiagnosticOutcome.Unsupported,
                Message = $"Handler chain configuration member '{configure.Name}' for entry point '{entryPointName}' may alter retry or discard delivery semantics, which are not represented",
                Source = evidence.Source,
                Subject = entryPointSubject
            });
        }
    }

    static bool IsHandlerChainConfigure(IMethodSymbol method, DotNetProjectCompilation project) =>
        string.Equals(method.Name, "Configure", StringComparison.Ordinal) &&
        method.DeclaredAccessibility == Accessibility.Public &&
        method.IsStatic &&
        method.ReturnsVoid &&
        method.Parameters is [{ Type: INamedTypeSymbol parameterType }] &&
        DotNetSubjectIds.MetadataName(parameterType.OriginalDefinition) == WellKnownTypes.WolverineHandlerChain &&
        method.Locations.Any(location => IsAuthoredSourceLocation(location, project));

    static bool IsCompoundStageMessage(WolverineReturnConsequence consequence, DotNetProjectCompilation project) =>
        IsCascadeConsequence(consequence) &&
        !IsCompoundStageControl(consequence.Type) &&
        !SymbolEqualityComparer.Default.Equals(consequence.Type, project.Compilation.GetTypeByMetadataName(WellKnownTypes.JasperFxEventTagQuery));

    static bool IsCompoundStageControl(ITypeSymbol type)
    {
        if (type is not INamedTypeSymbol named)
        {
            return false;
        }

        var metadataName = DotNetSubjectIds.MetadataName(named.OriginalDefinition);
        return string.Equals(metadataName, WellKnownTypes.WolverineHandlerContinuation, StringComparison.Ordinal) ||
               string.Equals(metadataName, WellKnownTypes.WolverineRequirementResult, StringComparison.Ordinal);
    }

    static bool IsCascadeConsequence(WolverineReturnConsequence consequence) =>
        consequence.Kind == WolverineReturnConsequenceKind.Cascade &&
        consequence.Type is INamedTypeSymbol messageType &&
        IsEventPayloadType(messageType);

    static void AddMessageRelationship(
        MessageEmission emission,
        INamedTypeSymbol messageType,
        RelationshipKind relationshipKind,
        string relationshipId,
        string discriminator)
    {
        if (WolverineSagaTypes.IsSagaState(messageType, emission.Project))
        {
            return;
        }

        var messageSubject = emission.Subjects.SubjectForType(emission.Project, messageType);
        var messageKey = new ArtifactKey { Subject = messageSubject, Kind = ArtifactKind.Message };
        var file = SourceFileOf(messageType, emission.Project);
        if (emission.NativeContext is { } context)
        {
            var authored = emission.SagaAnalysis ? AuthoredMessageProperties(messageType, emission.Project) : null;
            DeclareNativeArtifact(emission.Facts, context, new(messageKey, messageType.Name, file, messageType, emission.Evidence, authored));
        }
        else
        {
            emission.Facts.Add(Artifact(
                $"wolverine:message:{messageSubject.Value}",
                messageKey,
                messageType.Name,
                file,
                emission.SagaAnalysis ? AuthoredMessageProperties(messageType, emission.Project) : DotNetTypeShapes.PropertiesOf(messageType),
                emission.Evidence));
        }

        var relationship = WithDistinctId(emission.Facts, Relationship(
            relationshipId,
            emission.SourceSubject,
            relationshipKind,
            messageSubject,
            emission.Evidence,
            discriminator: discriminator,
            sourceScope: emission.Ownership.Scope));
        if (emission.NativeContext is null)
        {
            emission.Facts.Add(relationship);
        }
        else
        {
            AddNativeFact(emission.Facts, relationship);
        }
    }

    // Generation rejects one id with two definitions, such as one message cascaded both immediately and delayed.
    // Only the later relationship gets another id, so the ids of every other relationship stay as they are.
    static RelationshipFact WithDistinctId(List<GenerationFact> facts, RelationshipFact relationship) =>
        facts.OfType<RelationshipFact>().Any(fact => fact.Id == relationship.Id && fact.Definition != relationship.Definition)
            ? relationship with { Id = new() { Value = $"{relationship.Id.Value}:{relationship.Definition.Key.Discriminator}" } }
            : relationship;

    /// <summary>Emits document deletes not already represented by a proved return slot.</summary>
    /// <param name="scope">The Wolverine fact scope.</param>
    /// <param name="emission">The relationship source and evidence.</param>
    /// <param name="method">The entry point.</param>
    /// <param name="provedDocument">The returned document operation, if any.</param>
    static void AddDocumentDeletes(
        WolverineFactScope scope,
        MessageEmission emission,
        IMethodSymbol method,
        WolverineProvedDocumentOperation? provedDocument)
    {
        foreach (var (documentType, invocation) in DocumentDeletes(method, emission.Project))
        {
            if (provedDocument?.Contains(invocation) == true)
            {
                continue;
            }

            var ownership = scope.Resolver?.ForInvocation(scope.Project, invocation, method) ?? scope.Ownership;
            if (!ownership.CanEmit)
            {
                scope.Diagnostics.Add(ownership.Diagnostic(emission.SourceSubject, CritterStackSource.RangeForProject(invocation.GetLocation(), scope.Project), "The backend owning this document deletion could not be proven"));
                continue;
            }

            var documentSubject = emission.Subjects.SubjectForType(emission.Project, documentType);
            emission.Facts.Add(Relationship(
                $"wolverine:deletes:{emission.SourceSubject.Value}:{documentSubject.Value}",
                emission.SourceSubject,
                RelationshipKind.Deletes,
                documentSubject,
                emission.Evidence,
                sourceScope: emission.Ownership.Scope,
                targetScope: ownership.Scope));
        }
    }

    static MessageEmission EmissionFor(WolverineFactScope scope, SubjectId sourceSubject, Evidence evidence) => new()
    {
        Project = scope.Project,
        Subjects = scope.Subjects,
        SourceSubject = sourceSubject,
        Evidence = evidence,
        Facts = scope.Facts,
        Ownership = scope.Ownership,
        NativeContext = scope.NativeContext
    };

    static MessageEmission SagaEmissionFor(WolverineSagaEmissionContext context) => new()
    {
        Project = context.Project,
        Subjects = context.Subjects,
        SourceSubject = context.SourceSubject,
        Evidence = context.Evidence,
        Facts = context.Facts,
        Ownership = context.Ownership,
        SagaAnalysis = true,
        NativeContext = context.NativeContext
    };

    sealed class MessageEmission
    {
        public required DotNetProjectCompilation Project { get; init; }

        public required CritterStackSubjectResolver Subjects { get; init; }

        public required SubjectId SourceSubject { get; init; }

        public required Evidence Evidence { get; init; }

        public required List<GenerationFact> Facts { get; init; }

        public BackendOwnership Ownership { get; init; } = BackendOwnership.Legacy;

        public bool SagaAnalysis { get; init; }

        public DotNetAnalysisContext? NativeContext { get; init; }
    }
}
