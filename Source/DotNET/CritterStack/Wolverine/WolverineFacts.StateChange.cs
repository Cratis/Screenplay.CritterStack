// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Generation;
using Cratis.Screenplay.Generation.DotNet;
using Microsoft.CodeAnalysis;

namespace Cratis.CritterStack.Screenplay.Wolverine;

internal static partial class WolverineFacts
{
    const string UnreadCollectionReason = "returns a collection that Wolverine appends to the event stream, but its events could not be read";
    const string PartiallyUnreadCollectionReason = "returns a collection that Wolverine appends to the event stream, but some of its events could not be read";

    internal static IPropertySymbol? IdentityProperty(INamedTypeSymbol command, INamedTypeSymbol? aggregate)
    {
        var properties = command.GetMembers().OfType<IPropertySymbol>().ToArray();
        var attributed = properties.FirstOrDefault(_ => _.GetAttributes().Any(attribute =>
            attribute.AttributeClass is { } attributeType &&
            DotNetSubjectIds.MetadataName(attributeType.OriginalDefinition) == WellKnownTypes.JasperFxIdentityAttribute));
        if (attributed is not null)
        {
            return attributed;
        }

        if (aggregate is not null)
        {
            var aggregateId = properties.FirstOrDefault(_ => string.Equals(_.Name, $"{aggregate.Name}Id", StringComparison.OrdinalIgnoreCase));
            if (aggregateId is not null)
            {
                return aggregateId;
            }
        }

        return properties.FirstOrDefault(_ => string.Equals(_.Name, "Id", StringComparison.OrdinalIgnoreCase));
    }

    static StateChangeShape DiscoverStateChangeShape(
        IMethodSymbol method,
        IParameterSymbol? request,
        INamedTypeSymbol? messageType,
        WolverineFactScope scope,
        bool isHttpEndpoint)
    {
        var project = scope.Project;
        var aggregateWorkflow = HasWritableAggregateWorkflow(method, project);
        var dcb = WolverineDcb.Discover(method, request, project, isHttpEndpoint);
        var parameterBindings = WolverineEventStreams.ParameterBindings(method, messageType, project);
        var fetchedBindings = OwnedFetchedBindings(scope, method, WolverineFetchedEventStreams.Bindings(method, messageType, project));
        IReadOnlyList<WolverineStateBinding> streamBindings = [.. parameterBindings, .. fetchedBindings];
        var aggregate = dcb is null ? AggregateParameter(method, request, aggregateWorkflow, project) : null;
        var yieldsAggregateEvents = dcb is null && aggregateWorkflow && parameterBindings.Count == 0;
        var returnIdentity = ReturnIdentityOf(messageType, aggregate);
        var inputs = new StateChangeInputs(method, project, isHttpEndpoint, scope.NativeContext is null);
        var followedAppends = scope.Implementations?.SessionAppends(method, request, project, scope.Diagnostics) ?? [];
        var returnConsequences = ReturnConsequencesFor(inputs, dcb, aggregateWorkflow, parameterBindings.Count > 0);
        var writesReturnToStream = yieldsAggregateEvents && WritesReturnToStream(inputs, returnConsequences);
        var provedEvents = scope.ProvesReturnedEvents && writesReturnToStream ? WolverineProvedReturnedEvents.Discover(method, project) : null;
        var provesOperations = scope.ProvesReturnedEvents && HasReturnedMartenOperation(method);
        var provedStart = provesOperations
            ? WolverineProvedStreamStart.Discover(method, project)
            : null;
        var provedDocument = provesOperations && provedStart is null
            ? WolverineProvedDocumentOperation.Discover(method, project)
            : null;
        return new StateChangeShape
        {
            Method = method,
            Dcb = dcb,
            AggregateWorkflow = aggregateWorkflow,
            ParameterBindings = parameterBindings,
            FetchedBindings = fetchedBindings,
            StreamBindings = streamBindings,
            AppendDiscovery = WolverineEventStreams.Appends(method, project, streamBindings),
            Aggregate = aggregate,
            ReturnEvents = ReturnEvents(inputs, dcb, yieldsAggregateEvents),
            BodyEvents = provedStart?.EventTypes ?? provedEvents?.CollectionEvents ?? BodyEventsOf(inputs, dcb, returnConsequences.Any(IsAppendedStoreCollection)),
            ReturnIdentity = returnIdentity,
            SessionAppends = [.. SessionAppendsOf(inputs, request, dcb), .. followedAppends],
            Yields = YieldsOf(inputs, returnIdentity, yieldsAggregateEvents),
            ReturnConsequences = returnConsequences,
            WritesReturnToStream = writesReturnToStream,
            ProvedReturnedEvents = provedEvents,
            ProvedStreamStart = provedStart,
            ProvedDocumentOperation = provedDocument,
            ProvedSessionWrites = scope.ProvesReturnedEvents ? WolverineProvedSessionWrites.Discover(method, scope, isHttpEndpoint) : null,
            AppendsCollectionBesideStream = AppendsCollectionBesideStream(inputs, aggregateWorkflow, parameterBindings.Count > 0),
            OutgoingMessages = DiscoverOutgoingMessages(method, project),
            BusConsequences = WolverineBusConsequences.Discover(method, project)
        };
    }

    // Wolverine appends a returned collection whether or not the handler also takes the event stream.
    static bool AppendsCollectionBesideStream(StateChangeInputs inputs, bool aggregateWorkflow, bool hasParameterBindings) =>
        aggregateWorkflow && hasParameterBindings && AppendedCollectionSlot(inputs.Method, inputs.Project, inputs.IsHttpEndpoint) is not null;

    static IReadOnlyList<WolverineProduction> YieldsOf(StateChangeInputs inputs, ISymbol? identity, bool yieldsAggregateEvents) =>
        yieldsAggregateEvents && !(inputs.IsHttpEndpoint && WolverineReturnConsequences.YieldsResponseBody(inputs.Method)) &&
        WolverineEventCollections.SelectedSlot(WolverineReturnTypes.CreatedValues(inputs.Method), inputs.Project) is not null
            ? WolverineProductionLinks.AggregateYields(inputs.Method, identity, inputs.Project)
            : [];

    static bool WritesReturnToStream(StateChangeInputs inputs, IReadOnlyList<WolverineReturnConsequence> consequences) =>
        WolverineEventCollections.SelectedSlot(WolverineReturnTypes.CreatedValues(inputs.Method), inputs.Project) is { } slot
            ? consequences[slot].Kind == WolverineReturnConsequenceKind.PersistenceOperation
            : consequences.Any(IsAppendedStoreCollection) || YieldsUnselectedSequence(inputs);

    static bool IsAppendedStoreCollection(WolverineReturnConsequence consequence) =>
        consequence.Kind == WolverineReturnConsequenceKind.PersistenceOperation &&
        WolverineEventCollections.IsStoreCollection(consequence.Type);

    // Wolverine does not select an iterator's sequence of this type as a collection, so it appends the sequence itself.
    static bool YieldsUnselectedSequence(StateChangeInputs inputs) =>
        !(inputs.IsHttpEndpoint && WolverineReturnConsequences.YieldsResponseBody(inputs.Method)) &&
        WolverineProductionLinks.AggregateYields(inputs.Method, null, inputs.Project).Count > 0;

    static IPropertySymbol? ReturnIdentityOf(INamedTypeSymbol? messageType, IParameterSymbol? aggregate) =>
        messageType is not null && aggregate?.Type is INamedTypeSymbol identityAggregate
            ? IdentityProperty(messageType, identityAggregate)
            : null;

    static ITypeSymbol[] BodyEventsOf(StateChangeInputs inputs, WolverineDcbDiscovery? dcb, bool returnsStoreCollection) =>
        dcb is null ? [.. PersistenceEvents(inputs, returnsStoreCollection)] : [];

    static IReadOnlyList<WolverineProduction> SessionAppendsOf(
        StateChangeInputs inputs,
        IParameterSymbol? request,
        WolverineDcbDiscovery? dcb) =>
        dcb is null ? WolverineProductionLinks.SessionAppends(inputs.Method, request, inputs.Project) : [];

    static IReadOnlyList<WolverineReturnConsequence> ReturnConsequencesFor(
        StateChangeInputs inputs,
        WolverineDcbDiscovery? dcb,
        bool aggregateWorkflow,
        bool hasParameterBindings) =>
        WolverineReturnConsequences.Classify(
            inputs.Method,
            inputs.Project,
            inputs.IsHttpEndpoint,
            aggregateWorkflow || dcb is { IsBoundaryParameter: false },
            dcb is null && hasParameterBindings);

    static IReadOnlyList<ITypeSymbol> ReturnEvents(
        StateChangeInputs inputs,
        WolverineDcbDiscovery? dcb,
        bool yieldsAggregateEvents)
    {
        if (dcb is not null)
        {
            return dcb.EventTypes;
        }

        return yieldsAggregateEvents ? [.. AggregateReturnEvents(inputs)] : [];
    }

    static void AddStateReadFacts(
        WolverineFactScope scope,
        SubjectId commandSubject,
        string commandName,
        StateChangeShape shape,
        bool isHttpEndpoint)
    {
        AddPersistenceBoundReads(scope, commandSubject, shape.Method, shape.Aggregate);
        AddReadModelParameterFacts(scope, commandSubject, shape.Method);
        AddConsistentAggregateDiagnostics(scope, shape);
        AddUnreadEventCollectionDiagnostic(scope, shape, isHttpEndpoint);
        AddEventStreamBindingFacts(scope, new CommandRef(commandSubject, commandName), shape.StreamBindings, isHttpEndpoint);
        AddDcbFacts(scope, commandSubject, commandName, shape.Dcb);
    }

    static void AddUnreadEventCollectionDiagnostic(WolverineFactScope scope, StateChangeShape shape, bool isHttpEndpoint)
    {
        if (UnrepresentedCollectionReason(scope.Project, shape, isHttpEndpoint) is not { } reason)
        {
            return;
        }

        var method = shape.Method;
        scope.Diagnostics.Add(new GenerationDiagnostic
        {
            Code = WolverineDiagnosticCodes.EventWriteTargetUnresolved,
            Severity = GenerationDiagnosticSeverity.Warning,
            Outcome = GenerationDiagnosticOutcome.Unknown,
            Message = $"'{DotNetMethodIdentity.DisplayName(method)}' {reason}",
            Source = CritterStackSource.EvidenceFor(method, scope.Adapter, scope.Project, EvidenceStrength.Exact).Source,
            Subject = DotNetMethodIdentity.SubjectFor(scope.Project, method)
        });
    }

    static string? UnrepresentedCollectionReason(DotNetProjectCompilation project, StateChangeShape shape, bool isHttpEndpoint)
    {
        if (shape.Dcb is not null)
        {
            return UnreadBoundaryCollectionReason(project, shape, isHttpEndpoint);
        }

        if (shape.AppendsCollectionBesideStream)
        {
            return "returns a collection that Wolverine appends to the event stream, which is not read as a whole beside an IEventStream<T> parameter, so its events may be missing from the model";
        }

        return shape.WritesReturnToStream && shape.ProvedReturnedEvents is null && shape.Yields.Count == 0
            ? UnreadEventCollectionReason(project, shape)
            : null;
    }

    static string? UnreadBoundaryCollectionReason(DotNetProjectCompilation project, StateChangeShape shape, bool isHttpEndpoint)
    {
        var values = WolverineReturnTypes.CreatedValues(shape.Method);
        if (AppendedCollectionSlot(shape.Method, project, isHttpEndpoint) is not { } slot)
        {
            return WolverineEventCollections.SelectedSlot(values, project) is null && values.Any(WolverineEventCollections.IsStoreCollection)
                ? UnselectedCollectionReason(shape.Method, values)
                : null;
        }

        var isRead = WolverineEventCollections.IsStoreCollection(values[slot])
            ? !WolverineDcb.ReturnsCollectionFromLocal(shape.Method, slot, project)
            : WolverineDcb.ReadsReturnedCollection(shape.Method, shape.Dcb!.IsBoundaryParameter, project);
        return isRead
            ? null
            : UnreadCollectionReason;
    }

    // The position of the returned collection that Wolverine appends, unless it is written as the response body instead.
    static int? AppendedCollectionSlot(IMethodSymbol method, DotNetProjectCompilation project, bool isHttpEndpoint) =>
        WolverineEventCollections.SelectedSlot(WolverineReturnTypes.CreatedValues(method), project) is { } slot &&
        WolverineReturnConsequences.Classify(method, project, isHttpEndpoint, aggregateWorkflow: true, hasEventStream: false)[slot].Kind ==
            WolverineReturnConsequenceKind.PersistenceOperation
            ? slot
            : null;

    static string? UnreadEventCollectionReason(DotNetProjectCompilation project, StateChangeShape shape)
    {
        var values = WolverineReturnTypes.CreatedValues(shape.Method);
        if (WolverineEventCollections.SelectedSlot(values, project) is not { } slot)
        {
            return UnselectedCollectionReason(shape.Method, values);
        }

        if (!WolverineEventCollections.IsStoreCollection(values[slot]))
        {
            return UnreadCollectionReason;
        }

        return ReadsReturnedStoreCollection(shape.Method, slot, project) ? null : PartiallyUnreadCollectionReason;
    }

    static string UnselectedCollectionReason(IMethodSymbol method, IReadOnlyList<ITypeSymbol> values)
    {
        if (values.FirstOrDefault(WolverineEventCollections.IsStoreCollection) is { } subclass)
        {
            return $"returns {subclass.Name}, which Wolverine does not read as a collection of events, so its values are not represented";
        }

        var returned = (INamedTypeSymbol)method.ReturnType;
        var item = returned.TypeArguments is [var argument] ? $"<{argument.Name}>" : string.Empty;
        return $"yields {returned.Name}{item}, which Wolverine does not read as a collection of events, so the yielded values are not represented";
    }

    static void AddProductionFacts(
        WolverineFactScope scope,
        SubjectId commandSubject,
        SubjectId eventOwner,
        IReadOnlyList<WolverineProductionDecision> productions,
        StateChangeShape shape,
        ArtifactPlacement compatibilityPlacement,
        Evidence evidence)
    {
        var writer = new EventWriteContext(commandSubject, eventOwner, compatibilityPlacement);
        foreach (var production in productions)
        {
            foreach (var ownership in ProductionOwnerships(scope, shape, production))
            {
                if (!ownership.CanEmit)
                {
                    scope.Diagnostics.Add(ownership.Diagnostic(commandSubject, evidence.Source, "The backend owning this event production could not be proven"));
                    continue;
                }

                var firstFact = scope.Facts.Count;
                AddEventAndProduction(scope, writer with { TargetOwnership = ownership }, production, evidence);
                if (scope.NativeContext is null)
                {
                    AddAuthoredProductionEvidence(scope, production, firstFact);
                }
            }
        }

        AddEventStreamAppendFacts(scope, writer, shape.AppendDiscovery);
    }

    static void AddAuthoredProductionEvidence(WolverineFactScope scope, WolverineProductionDecision production, int firstFact)
    {
        if (production.AuthoredSources.Count == 0)
        {
            return;
        }

        var producedFacts = scope.Facts.Skip(firstFact).ToArray();
        foreach (var source in production.AuthoredSources)
        {
            var location = $"{Uri.EscapeDataString(source.FileIdentity?.ToString() ?? source.Path)}:{source.StartLine}:{source.StartColumn}:{source.EndLine}:{source.EndColumn}";
            foreach (var fact in producedFacts)
            {
                scope.Facts.Add(fact with
                {
                    Id = new FactId { Value = $"{fact.Id.Value}:authored:{location}" },
                    Evidence = fact.Evidence with
                    {
                        Source = source,
                        Strength = EvidenceStrength.Exact,
                        Explanation = "The selected authored call chain and implementation body establish this event production"
                    }
                });
            }
        }
    }

    static void AddEffectFacts(
        WolverineFactScope scope,
        SubjectId commandSubject,
        StateChangeShape shape,
        Evidence evidence)
    {
        var emission = EmissionFor(scope, commandSubject, evidence);
        var method = shape.Method;
        AddDocumentDeletes(scope, emission, method, shape.ProvedDocumentOperation);
        AddReturnConsequences(emission, shape.ReturnConsequences);
        AddStorageActionConsequences(scope, commandSubject, method, shape.ReturnConsequences, evidence);
        AddDirectBusConsequences(emission, method, scope.Diagnostics, shape.BusConsequences);
        AddOutgoingMessages(emission, method, shape.OutgoingMessages, scope.Diagnostics);
    }

    static void AddReadModelAndRelationship(
        WolverineFactScope scope,
        SubjectId commandSubject,
        INamedTypeSymbol? commandType,
        INamedTypeSymbol aggregateType,
        Evidence evidence)
    {
        var project = scope.Project;
        var aggregateSubject = scope.Subjects.SubjectForType(project, aggregateType);
        WolverineNaturalKeyDiscovery.AddDiagnostics(scope, aggregateType);
        var key = scope.Key(aggregateSubject, ArtifactKind.ReadModel);
        var file = SourceFileOf(aggregateType, project);
        var stateEvidence = CritterStackSource.EvidenceFor(aggregateType, scope.Adapter, project, EvidenceStrength.Conventional, "Wolverine loads this model as aggregate decision state");
        if (scope.NativeContext is { } context)
        {
            DeclareNativeArtifact(scope.Facts, context, new(key, aggregateType.Name, file, aggregateType, stateEvidence));
        }
        else
        {
            scope.Facts.Add(Artifact($"wolverine:read-model:{aggregateSubject.Value}", key, aggregateType.Name, file, DotNetTypeShapes.PropertiesOf(aggregateType), stateEvidence));
        }

        AddPersistenceRelationship(scope, Relationship(scope, new WolverineRelationshipFact(
            $"wolverine:reads:{commandSubject.Value}:{aggregateSubject.Value}",
            commandSubject,
            RelationshipKind.Reads,
            aggregateSubject,
            evidence)
        {
            SourceMember = commandType is null ? null : IdentityPropertyName(commandType, aggregateType)
        }));
    }

    static void AddPersistenceBoundReads(
        WolverineFactScope scope,
        SubjectId sourceSubject,
        IMethodSymbol method,
        IParameterSymbol? aggregateParameter,
        bool unscopedSource = false)
    {
        var artifactIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var parameter in method.Parameters.Where(IsPersistenceBoundParameter))
        {
            if (SymbolEqualityComparer.Default.Equals(parameter, aggregateParameter) ||
                PersistenceBoundRead(parameter) is not { } binding)
            {
                continue;
            }

            var documentSubject = scope.Subjects.SubjectForType(scope.Project, binding.DocumentType);
            var artifactId = $"wolverine:read-model:{documentSubject.Value}";
            var evidence = CritterStackSource.EvidenceFor(
                parameter,
                scope.Adapter,
                scope.Project,
                EvidenceStrength.Exact,
                binding.Explanation);
            if (artifactIds.Add(artifactId))
            {
                var key = scope.Key(documentSubject, ArtifactKind.ReadModel);
                var file = SourceFileOf(binding.DocumentType, scope.Project);
                if (scope.NativeContext is { } context)
                {
                    DeclareNativeArtifact(scope.Facts, context, new(key, binding.DocumentType.Name, file, binding.DocumentType, evidence));
                }
                else
                {
                    scope.Facts.Add(Artifact(artifactId, key, binding.DocumentType.Name, file, DotNetTypeShapes.PropertiesOf(binding.DocumentType), evidence));
                }
            }

            AddPersistenceRelationship(scope, Relationship(scope, new WolverineRelationshipFact(
                $"wolverine:reads:{sourceSubject.Value}:{documentSubject.Value}:{parameter.Name}",
                sourceSubject,
                RelationshipKind.Reads,
                documentSubject,
                evidence)
            {
                Discriminator = binding.Discriminator,
                IsCollection = binding.IsCollection,
                IsOptional = binding.IsOptional,
                UnscopedSource = unscopedSource
            }));
        }
    }

    static (INamedTypeSymbol DocumentType, string Discriminator, string Explanation, bool IsCollection, bool IsOptional)? PersistenceBoundRead(
        IParameterSymbol parameter)
    {
        var isNullable = parameter.Type.NullableAnnotation == NullableAnnotation.Annotated ||
                         parameter.Type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T };
        if (IsEntityParameter(parameter))
        {
            var documentType = UnwrapNullable(parameter.Type);
            return documentType is null
                ? null
                : (documentType, "entity", "Wolverine loads this entity by identity for the handler", false, isNullable || IsOptionalEntity(parameter));
        }

        if (DotNetSymbols.HasAttributeAssignableTo(parameter, WellKnownTypes.WolverineFirstOrDefaultAttribute))
        {
            var documentType = UnwrapNullable(parameter.Type);
            return documentType is null
                ? null
                : (documentType, "first-or-default", "Wolverine loads the first matching document for the handler", false, isNullable);
        }

        return QueryableElementType(parameter) is { } elementType
            ? (elementType, "queryable", "Wolverine exposes this document set as a queryable to the handler", true, isNullable)
            : null;
    }

    static INamedTypeSymbol? QueryableElementType(IParameterSymbol parameter) =>
        DotNetSymbols.HasAttributeAssignableTo(parameter, WellKnownTypes.WolverineQueryableAttribute) &&
        parameter.Type is INamedTypeSymbol queryable &&
        DotNetSubjectIds.MetadataName(queryable.OriginalDefinition) == "System.Linq.IQueryable`1"
            ? queryable.TypeArguments[0] as INamedTypeSymbol
            : null;

    static INamedTypeSymbol? UnwrapNullable(ITypeSymbol type) =>
        type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable
            ? nullable.TypeArguments[0] as INamedTypeSymbol
            : type as INamedTypeSymbol;

    static bool IsOptionalEntity(IParameterSymbol parameter) =>
        parameter.GetAttributes()
            .Where(_ => _.AttributeClass is not null && DotNetSymbols.IsOrInheritsFrom(_.AttributeClass, WellKnownTypes.WolverineEntityAttribute))
            .SelectMany(_ => _.NamedArguments)
            .Any(_ => string.Equals(_.Key, "Required", StringComparison.Ordinal) && _.Value.Value is false);

    static IReadOnlyList<PropertyDefinition> CommandProperties(
        INamedTypeSymbol commandType,
        StateChangeShape shape,
        IReadOnlyList<WolverineProductionDecision> productions) =>
        WolverineCommandMembers.Materialize(
            WolverineCommandMembers.Describe(commandType),
            WolverineCommandMembers.SelectIdentifier(CommandIdentityInput(commandType, shape, productions)));

    static WolverineCommandIdentityInput CommandIdentityInput(
        INamedTypeSymbol commandType,
        StateChangeShape shape,
        IReadOnlyList<WolverineProductionDecision> productions) => new(
            commandType,
            shape.AggregateType,
            shape.ParameterBindings,
            shape.FetchedBindings.Count > 0,
            LinkedStreamIdentity(productions));

    static IReadOnlyList<PropertyDefinition> QueryProperties(
        IMethodSymbol method,
        CritterStackSubjectResolver subjects,
        IEnumerable<PropertyDefinition>? compiledParameters = null)
    {
        var included = QueryParameterSymbols(method);

        // Authored enum parameters are kept as properties, but they never take the identifier
        // from the first non-enum parameter that was chosen before enums were admitted.
        var identifier = QueryIdentifier(included);
        var endpointParameters = included
            .Select(parameter => new PropertyDefinition
            {
                Name = LowerFirst(parameter.Name),
                Type = subjects.TypeReferenceFor(parameter.Type),
                IsIdentifier = SymbolEqualityComparer.Default.Equals(parameter, identifier)
            });
        return
        [
            .. endpointParameters
                .Concat(compiledParameters ?? [])
                .GroupBy(_ => _.Name, StringComparer.Ordinal)
                .Select(_ => _.First())
        ];
    }

    static IParameterSymbol? RequestParameter(IMethodSymbol method, DotNetProjectCompilation project) => method.Parameters.FirstOrDefault(_ =>
        MessageElementType(_.Type) is not null &&
        !IsInfrastructureParameter(_.Type) &&
        !IsAggregateParameter(_) &&
        !IsStateInputParameter(_, project) &&
        !WolverineEventStreams.IsEventStream(_.Type));

    static IParameterSymbol? AggregateParameter(
        IMethodSymbol method,
        IParameterSymbol? request,
        bool aggregateWorkflow,
        DotNetProjectCompilation project)
    {
        var candidates = method.Parameters.Where(parameter => !IsReadModelParameter(parameter, project)).ToArray();
        var attributed = candidates.FirstOrDefault(_ =>
            IsAggregateParameter(_) && !WolverineEventStreams.IsEventStream(_.Type));
        return attributed ?? (aggregateWorkflow
            ? candidates.FirstOrDefault(_ =>
                !SymbolEqualityComparer.Default.Equals(_, request) &&
                IsSourceType(_.Type) &&
                !IsInfrastructureParameter(_.Type) &&
                !WolverineEventStreams.IsEventStream(_.Type))
            : null);
    }

    static bool IsEntityParameter(IParameterSymbol parameter) =>
        DotNetSymbols.HasAttributeAssignableTo(parameter, WellKnownTypes.WolverineEntityAttribute);

    static bool IsPersistenceBoundParameter(IParameterSymbol parameter) =>
        IsEntityParameter(parameter) ||
        DotNetSymbols.HasAttributeAssignableTo(parameter, WellKnownTypes.WolverineFirstOrDefaultAttribute) ||
        DotNetSymbols.HasAttributeAssignableTo(parameter, WellKnownTypes.WolverineQueryableAttribute);

    static bool IsAggregateParameter(IParameterSymbol parameter) =>
        DotNetSymbols.HasAttributeAssignableTo(parameter, WellKnownTypes.WolverineWriteModelAttribute) ||
        DotNetSymbols.HasAttribute(parameter, WellKnownTypes.WolverineLegacyWriteAggregateAttribute) ||
        DotNetSymbols.HasAttribute(parameter, WellKnownTypes.WolverineHttpAggregateAttribute);

    static bool IsAggregateWorkflow(IMethodSymbol method) =>
        DotNetSymbols.HasAttributeAssignableTo(method, WellKnownTypes.WolverineAggregateHandlerAttribute) ||
        DotNetSymbols.HasAttributeAssignableTo(method, WellKnownTypes.WolverineLegacyAggregateHandlerAttribute) ||
        DotNetSymbols.HasAttributeAssignableTo(method.ContainingType, WellKnownTypes.WolverineAggregateHandlerAttribute) ||
        method.ContainingType.Name.EndsWith("AggregateHandler", StringComparison.Ordinal) ||
        method.Parameters.Any(IsAggregateParameter);

    static IEnumerable<ITypeSymbol> AggregateReturnEvents(StateChangeInputs inputs) =>
        WolverineReturnConsequences.Classify(
                inputs.Method,
                inputs.Project,
                inputs.IsHttpEndpoint,
                aggregateWorkflow: true,
                hasEventStream: false)
            .Where(_ => _.Kind == WolverineReturnConsequenceKind.PersistedEvent)
            .Select(_ => _.Type);

    static string StateFeature(
        string requestName,
        INamedTypeSymbol? aggregateType,
        IReadOnlyList<WolverineStateBinding> streamBindings,
        INamedTypeSymbol? dcbModelType = null)
    {
        if (aggregateType is not null)
        {
            return aggregateType.Name;
        }

        if (dcbModelType is not null)
        {
            return dcbModelType.Name;
        }

        // Explicit parameter conventions own the primary state feature; additional
        // fetched streams must not move an otherwise identical handler's placement.
        var primaryBindings = streamBindings.Any(binding => binding.Parameter is not null)
            ? streamBindings.Where(binding => binding.Parameter is not null)
            : streamBindings;
        var models = primaryBindings
            .Select(_ => _.ModelType)
            .GroupBy(DotNetSubjectIds.MetadataName, StringComparer.Ordinal)
            .Select(_ => _.First())
            .ToArray();
        return models.Length == 1 ? models[0].Name : requestName;
    }

    static string? IdentityPropertyName(INamedTypeSymbol command, INamedTypeSymbol? aggregate)
    {
        var identity = IdentityProperty(command, aggregate);
        return identity is null ? null : LowerFirst(identity.Name);
    }

    sealed record StateChangeInputs(
        IMethodSymbol Method,
        DotNetProjectCompilation Project,
        bool IsHttpEndpoint,
        bool ReadsOnlyStoredArguments);

    sealed class StateChangeShape
    {
        public required IMethodSymbol Method { get; init; }

        public required WolverineDcbDiscovery? Dcb { get; init; }

        public required bool AggregateWorkflow { get; init; }

        public required IReadOnlyList<WolverineStateBinding> ParameterBindings { get; init; }

        public required IReadOnlyList<WolverineStateBinding> FetchedBindings { get; init; }

        public required IReadOnlyList<WolverineStateBinding> StreamBindings { get; init; }

        public required WolverineEventStreamAppendDiscovery AppendDiscovery { get; init; }

        public required IParameterSymbol? Aggregate { get; init; }

        public required IReadOnlyList<ITypeSymbol> ReturnEvents { get; init; }

        public required ITypeSymbol[] BodyEvents { get; init; }

        public required IPropertySymbol? ReturnIdentity { get; init; }

        public required IReadOnlyList<WolverineProduction> SessionAppends { get; init; }

        public required IReadOnlyList<WolverineProduction> Yields { get; init; }

        public required IReadOnlyList<WolverineReturnConsequence> ReturnConsequences { get; init; }

        /// <summary>Gets whether Wolverine writes the returned value to the event stream, even when its events cannot be read.</summary>
        public required bool WritesReturnToStream { get; init; }

        /// <summary>Gets the events of the returned collection when the integration adapter proved every one of them.</summary>
        public WolverineProvedReturnedEvents? ProvedReturnedEvents { get; init; }

        public WolverineProvedStreamStart? ProvedStreamStart { get; init; }

        public WolverineProvedDocumentOperation? ProvedDocumentOperation { get; init; }

        public WolverineProvedSessionWrites? ProvedSessionWrites { get; init; }

        public bool AppendsCollectionBesideStream { get; init; }

        public required List<WolverineOutgoingMessageConsequence> OutgoingMessages { get; init; }

        public required IReadOnlyList<WolverineBusConsequence> BusConsequences { get; init; }

        public INamedTypeSymbol? AggregateType => Aggregate?.Type as INamedTypeSymbol;

        public WolverineProductionSources ToProductionSources(
            string commandName,
            SubjectId commandSubject,
            SourceRange? commandSource,
            bool hasCompoundValidation) => new(
                commandName,
                commandSubject,
                commandSource,
                ReturnEvents,
                ReturnIdentity,
                BodyEvents,
                SessionAppends,
                Yields,
                Dcb?.ImperativeEventTypes ?? [],
                [.. AppendDiscovery.Appends.SelectMany(_ => _.EventTypes)],
                hasCompoundValidation);
    }
}
