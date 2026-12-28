// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.Marten;
using Cratis.Screenplay.Generation;
using Cratis.Screenplay.Generation.DotNet;
using Microsoft.CodeAnalysis;

namespace Cratis.CritterStack.Screenplay.Wolverine;

/// <summary>
/// Source-native emission of recognized Wolverine entry points and their supported consequences.
/// </summary>
internal static partial class WolverineFacts
{
    /// <summary>
    /// Emits the native facts of every entry point in the context whose consequences are supported.
    /// </summary>
    /// <param name="context">The analysis context.</param>
    /// <param name="options">The adapter options.</param>
    /// <param name="adapter">The producing adapter identity.</param>
    /// <param name="owner">The entry-point owner to emit for.</param>
    /// <returns>The native contribution, including derived source placement.</returns>
    internal static AdapterContribution EmitNative(
        DotNetAnalysisContext context,
        DotNetAdapterOptions options,
        AdapterIdentity adapter,
        EntryPointOwner owner = EntryPointOwner.Wolverine)
    {
        var facts = new List<GenerationFact>();
        var diagnostics = new List<GenerationDiagnostic>();
        var placements = new List<CritterStackPlacementIntent>();
        var hasSourceContext = context.Projects.Any(_ => _.SourceContext is not null);
        var subjects = new CritterStackSubjectResolver(hasSourceContext ? context : null, context);

        // Source observation only: the native Marten adapter owns the store facts and diagnostics.
        var (stores, ownership) = MartenStoreScopeDiscovery.DiscoverOwnership(context, adapter, subjects);
        foreach (var project in context.Projects)
        {
            if (project.Compilation.GetTypeByMetadataName(WellKnownTypes.WolverineOptions) is null)
            {
                continue;
            }

            var registrations = WolverinePolicyDiscovery.DiscoverRegistrations(project);
            var discovery = WolverineHandlerDiscovery.Discover(project, subjects, registrations);
            var validation = WolverineValidationAuthorizationDiscovery.Discover(project, subjects);
            var scope = new WolverineFactScope
            {
                Project = project,
                Options = options,
                Adapter = adapter,
                Subjects = subjects,
                Resolver = ownership,
                ProvesReturnedEvents = owner == EntryPointOwner.Integration,
                NativeContext = context,
                MiddlewareRegistrations = registrations,
                Facts = facts,
                Placements = placements,
                Diagnostics = diagnostics
            };
            if (owner == EntryPointOwner.Wolverine)
            {
                diagnostics.AddRange(discovery.Diagnostics);
                diagnostics.AddRange(validation.Diagnostics);
                diagnostics.AddRange(WolverineEventForwardingDiscovery.Discover(project));
                EmitNativeSagas(scope, context, discovery.Policy);
                EmitNativeEntryPoints(scope, context, discovery.Policy, validation);
            }
            else
            {
                var defaultOwnership = stores.HasExplicitScopes ? stores.Default() : BackendOwnership.Legacy;
                EmitIntegrationHandlers(scope, discovery.Policy, validation, defaultOwnership);
                EmitIntegrationEndpoints(scope, context, discovery.Policy, validation, defaultOwnership);
            }
        }

        diagnostics.AddRange(subjects.Diagnostics);
        facts.AddRange(CritterStackSourcePlacement.DeriveAtomic(context, options, placements, diagnostics));
        return CritterStackEnumConcepts.AddToAtomic(context, new AdapterContribution { Adapter = adapter, Facts = facts, Diagnostics = diagnostics });
    }

    // Handlers run first so an endpoint that only forwards its command to a handler can defer to it.
    static void EmitNativeEntryPoints(
        WolverineFactScope scope,
        DotNetAnalysisContext context,
        WolverineHandlerDiscoveryPolicy policy,
        WolverineValidationAuthorizationDiscoveryResult validation)
    {
        var entries = ObserveEntryPoints(scope.Project, policy);
        var firstFact = scope.Facts.Count;
        var handledCommands = new HashSet<ArtifactKey>();
        foreach (var entry in entries.Where(entry => entry.Endpoint is null))
        {
            EmitNativeHandler(scope, context, entry.Method, validation, handledCommands);
        }

        handledCommands.UnionWith(scope.Facts.Skip(firstFact)
            .OfType<ArtifactDeclarationFact>()
            .Where(fact => fact.Definition.Artifact.Kind == ArtifactKind.Command)
            .Select(fact => fact.Definition.Artifact));
        foreach (var endpoint in entries.Select(entry => entry.Endpoint).OfType<HttpEndpoint>())
        {
            AnalyzeWithSlicePattern(scope, endpoint.Method, endpoint, owned =>
            {
                if (endpoint.IsQuery)
                {
                    EmitNativeQuery(owned, context, endpoint, validation);
                }
                else
                {
                    EmitNativeHttpCommand(owned, context, endpoint, validation, handledCommands);
                }
            });
        }
    }

    static void EmitNativeHttpCommand(
        WolverineFactScope scope,
        DotNetAnalysisContext context,
        HttpEndpoint endpoint,
        WolverineValidationAuthorizationDiscoveryResult validation,
        HashSet<ArtifactKey> handledCommands)
    {
        var owned = scope;
        scope = scope.WithOwnership(BackendOwnership.Legacy);
        var stages = EndpointStages(scope, endpoint);
        var command = DescribeEndpointCommand(scope, endpoint);
        var stagesHaveUnprovedConsequences = stages.Any(stage => StageHasUnprovedConsequences(scope, stage)) ||
            HasUnreadOwnBeforeMessages(scope, endpoint.Method);
        var startsStream = HasStreamStartResult(endpoint.Method, scope.Project);
        var returnsOperation = HasReturnedMartenOperation(endpoint.Method);
        var supported = !returnsOperation && !stagesHaveUnprovedConsequences && IsSupportedEndpointCommand(scope, command);
        var deletesDocuments = !supported && !startsStream && stages.Count == 0 && !OwnBeforeStagesSend(scope, endpoint.Method) && IsDocumentDeleteEndpointCommand(scope, command);
        if (!supported && !deletesDocuments)
        {
            var reason = stagesHaveUnprovedConsequences
                ? "has compound-stage consequences"
                : "has persistence, state-input, bus, return or Marten consequences";
            scope.Diagnostics.Add(NativeHttpCommandOmitted(scope, endpoint, reason, returnsOperation));
            return;
        }

        EmitEndpointCommand(owned, scope, context, command, stages, validation, supported, deletesDocuments, handledCommands);
    }

    // Emits a described endpoint. The legacy scope described it; the owned scope is used as soon as it has persistence effects.
    static void EmitEndpointCommand(
        WolverineFactScope owned,
        WolverineFactScope scope,
        DotNetAnalysisContext context,
        EndpointCommand command,
        IReadOnlyList<WolverineCompoundStage> stages,
        WolverineValidationAuthorizationDiscoveryResult validation,
        bool supported,
        bool deletesDocuments,
        HashSet<ArtifactKey> handledCommands)
    {
        var endpoint = command.Endpoint;
        if (deletesDocuments || !HasNoPersistenceEffects(command.Shape, scope.Project))
        {
            scope = owned;
        }

        if (!scope.RequireOwnership(endpoint.Method))
        {
            return;
        }

        var productionDiagnostics = new List<GenerationDiagnostic>();
        var productions = WolverineProductionPlan.Decide(
            command.Shape.ToProductionSources(command.CommandName, command.CommandSubject, command.Evidence.Source, ShortCircuitsEndpoint(validation, endpoint, stages)),
            productionDiagnostics);
        if (supported && IsForwardedCommand(scope, command, productions, handledCommands))
        {
            AddForwarderDiagnostics(scope, command, validation);
            AddResolvedCompoundStageConsequences(scope, command.CommandSubject, endpoint.Method, stages);
            return;
        }

        scope.Diagnostics.AddRange(productionDiagnostics);
        var placement = EndpointPlacementFor(scope, command);
        var key = scope.Key(command.CommandSubject, ArtifactKind.Command);
        var evidence = command.Evidence;

        // Routes sharing a request type and backend share one artifact: only its declaration and members are emitted once. Everything per route
        // (placement request, slice pattern, entry point, diagnostics) is evaluated for every route, exactly as the compatibility oracle does.
        var declaration = NativeCommandDeclaration(scope, key, command.CommandName, evidence);
        if (!scope.Facts.OfType<ArtifactDeclarationFact>().Any(_ => _.Id == declaration.Id))
        {
            scope.Facts.Add(declaration);
            foreach (var member in NativeCommandMembers(context, key, command, productions))
            {
                AddNativeFact(scope.Facts, member);
            }
        }

        scope.Placements.Add(new(
            scope.PlacementId($"wolverine:placement:command:{command.CommandSubject.Value}"),
            key,
            placement.SourceOwner,
            placement.Compatibility,
            evidence));
        scope.Facts.Add(NativeCommandEntryPoint(scope, key, endpoint.Method, evidence));
        scope.Diagnostics.Add(NativeHttpMetadata(command));
        if (!deletesDocuments)
        {
            AddEndpointAggregateFacts(scope, command);
            AddStateReadFacts(scope, command.CommandSubject, command.CommandName, command.Shape, isHttpEndpoint: true);
        }

        AddEndpointValidationDiagnostics(scope, command, validation);
        if (deletesDocuments)
        {
            AddStandaloneBoundaryDiagnostics(scope, endpoint.Method);
            AddConsistentAggregateDiagnostics(scope, command.Shape);
            AddNativeDocumentDeletes(scope, EmissionFor(scope, command.CommandSubject, evidence), endpoint.Method);
        }
        else
        {
            var eventOwner = placement.SourceOwner ?? command.CommandSubject;
            AddProductionFacts(scope, command.CommandSubject, eventOwner, productions, command.Shape, placement.Compatibility, evidence);
            AddEffectFacts(scope, command.CommandSubject, command.Shape, evidence);
            AddResolvedCompoundStageConsequences(scope, command.CommandSubject, endpoint.Method, stages);
        }
    }

    static bool IsSupportedEndpointCommand(WolverineFactScope scope, EndpointCommand command) =>
        ClassifyPersistence(scope, command.Shape, RequestParameter(command.Endpoint.Method, scope.Project), command.Endpoint) == EntryPointOwner.Wolverine &&
        command.Shape.ReturnConsequences.All(_ => _.Kind is WolverineReturnConsequenceKind.HttpResponse
            or WolverineReturnConsequenceKind.Cascade
            or WolverineReturnConsequenceKind.OutgoingMessages
            or WolverineReturnConsequenceKind.StorageAction
            or WolverineReturnConsequenceKind.PersistedEvent);

    static GenerationDiagnostic NativeHttpCommandOmitted(WolverineFactScope scope, HttpEndpoint endpoint, string reason, bool returnsOperation) => NativeOmitted(
        $"HTTP {endpoint.Verb} endpoint '{endpoint.Method.ContainingType.Name}.{endpoint.Method.Name}' {reason}",
        MethodEvidence(endpoint.Method, scope.Project, scope.Adapter, EvidenceStrength.Exact, "Wolverine HTTP endpoint").Source,
        MethodSubject(scope.Project, endpoint.Method, "command"),
        returnsOperation || HasMartenAggregateWorkflow(endpoint.Method, scope.Project) ||
        IsSessionWriteCandidate(endpoint.Method, scope.Project));

    static ArtifactDeclarationFact NativeCommandDeclaration(WolverineFactScope scope, ArtifactKey key, string name, Evidence evidence) => new()
    {
        Id = new() { Value = BackendOccurrenceKeys.FactId($"{scope.Adapter.Id}:command-artifact:{key.Subject.Value}:{key.Kind}", key.Scope) },
        Subject = key.Subject,
        Evidence = evidence,
        Definition = new() { Artifact = key, Name = name, File = evidence.Source?.Path }
    };

    static IReadOnlyList<GenerationFact> NativeCommandMembers(
        DotNetAnalysisContext context,
        ArtifactKey key,
        EndpointCommand command,
        IReadOnlyList<WolverineProductionDecision> productions)
    {
        if (command.CommandType is not { } commandType)
        {
            return QueryMemberFacts(command.Endpoint.Method, key, context, command.Evidence);
        }

        var members = WolverineCommandMembers.DeclareNative(commandType, key, context, command.Evidence);
        var identity = WolverineCommandMembers.IdentifyNative(CommandIdentityInput(commandType, command.Shape, productions), key, command.Evidence);
        return identity is null ? members : [.. members, identity];
    }

    static IReadOnlyList<GenerationFact> NativeTypedCommandMembers(
        DotNetAnalysisContext context, ArtifactKey key, INamedTypeSymbol commandType, Evidence evidence)
    {
        var members = WolverineCommandMembers.DeclareNative(commandType, key, context, evidence);
        var identity = WolverineCommandMembers.IdentifyNative(new(commandType, null, [], false, null), key, evidence);
        return identity is null ? members : [.. members, identity];
    }

    static EntryPointFact NativeCommandEntryPoint(WolverineFactScope scope, ArtifactKey key, IMethodSymbol entry, Evidence evidence)
    {
        var method = DotNetMethodIdentity.SubjectFor(scope.Project, entry);
        var site = entry.Locations.FirstOrDefault() is { } location ? InvocationSite(location, scope.Project) : "unknown";
        return new()
        {
            Id = new() { Value = BackendOccurrenceKeys.FactId($"{scope.Adapter.Id}:command-entry:{method.Value}:{site}", key.Scope) },
            Subject = method,
            Evidence = evidence,
            Definition = new() { Method = method, Artifact = key }
        };
    }

    // Native invocation-site identity: the host file identity the Generation SDK models for the source file, plus the span. It is independent of the display root.
    static string InvocationSite(Location location, DotNetProjectCompilation project)
    {
        var source = CritterStackSource.RangeForProject(location, project);
        return $"{Uri.EscapeDataString(source?.FileIdentity?.ToString() ?? source?.Path ?? string.Empty)}:{location.SourceSpan.Start}:{location.SourceSpan.Length}";
    }

    static GenerationDiagnostic NativeHttpMetadata(EndpointCommand command) => new()
    {
        Code = WolverineDiagnosticCodes.HttpMetadataOmitted,
        Severity = GenerationDiagnosticSeverity.Information,
        Outcome = GenerationDiagnosticOutcome.Unsupported,
        Message = $"HTTP {command.Endpoint.Verb} route '{command.Endpoint.Route}' for '{command.CommandName}' is not represented by the current Screenplay language",
        Source = command.Evidence.Source,
        Subject = command.CommandSubject
    };
}
