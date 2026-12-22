// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.Marten;
using Cratis.Screenplay.Generation;
using Cratis.Screenplay.Generation.DotNet;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Cratis.CritterStack.Screenplay.Wolverine;

sealed record WolverineSagaDiscoveryResult(
    IReadOnlyList<GenerationFact> Facts,
    IReadOnlyList<GenerationDiagnostic> Diagnostics);

sealed record WolverineSagaRoleMethod(
    IMethodSymbol Method,
    INamedTypeSymbol MessageType,
    string Role,
    bool IsCreationCapable);

sealed record WolverineSagaRoleAdmission(
    IMethodSymbol Method,
    WolverineSagaRoleMethod? Role,
    GenerationDiagnostic? Diagnostic);

sealed record WolverineSagaCorrelation(
    string? TargetMember,
    Evidence? Evidence,
    string? UnresolvedReason = null);

sealed record WolverineSagaMemberMatch(
    ISymbol? Member,
    bool IsAmbiguous);

sealed record WolverineSagaFactScope(
    DotNetProjectCompilation Project,
    AdapterIdentity Adapter,
    CritterStackSubjectResolver Subjects,
    List<GenerationFact> Facts,
    List<GenerationDiagnostic> Diagnostics,
    MartenBackendOwnershipResolver? Resolver,
    BackendOwnership Ownership,
    DotNetAnalysisContext? NativeContext);

// The native contribution shares its fact list so one declaration site is never repeated.
sealed record WolverineNativeSagaTarget(DotNetAnalysisContext Context, List<GenerationFact> Facts);

sealed record WolverineSagaRoleScope(
    INamedTypeSymbol SagaType,
    WolverineSagaRoleMethod Role,
    SubjectId HandlerSubject,
    Evidence RoleEvidence);

static class WolverineSagaFacts
{
    public static WolverineSagaDiscoveryResult Discover(
        DotNetProjectCompilation project,
        AdapterIdentity adapter,
        CritterStackSubjectResolver subjects,
        WolverineHandlerDiscoveryPolicy discovery,
        MartenBackendOwnershipResolver? resolver = null,
        WolverineNativeSagaTarget? native = null)
    {
        var scope = new WolverineSagaFactScope(project, adapter, subjects, native?.Facts ?? [], [], resolver, BackendOwnership.Legacy, native?.Context);
        var catalog = new DotNetArtifactCatalog(project.Compilation);
        foreach (var sagaType in catalog.Types
                     .Where(type => IsAdmissibleType(type, project, discovery))
                     .OrderBy(DotNetSubjectIds.MetadataName, StringComparer.Ordinal))
        {
            var admitted = WolverineSagaRoles.Admit(sagaType, project, adapter);
            scope.Diagnostics.AddRange(admitted.Diagnostics);
            if (admitted.Roles.Count > 0)
            {
                AddSagaFacts(scope, sagaType, admitted.Roles);
            }
        }

        return new(scope.Facts, scope.Diagnostics);
    }

    public static bool IsSagaType(INamedTypeSymbol type, DotNetProjectCompilation project) =>
        WolverineSagaTypes.IsSagaState(type, project);

    internal static SubjectId HandlerSubject(DotNetProjectCompilation project, IMethodSymbol method) =>
        DotNetMethodIdentity.SubjectFor(project, method);

    internal static string HandlerName(IMethodSymbol method) =>
        DotNetMethodIdentity.DisplayName(method);

    internal static bool IsIgnored(ISymbol symbol, DotNetProjectCompilation project) => symbol.GetAttributes().Any(attribute =>
        attribute.AttributeClass is not null &&
        (DotNetSubjectIds.MetadataName(attribute.AttributeClass.OriginalDefinition) == WellKnownTypes.WolverineIgnoreAttribute ||
         DotNetSubjectIds.MetadataName(attribute.AttributeClass.OriginalDefinition) == WellKnownTypes.WolverineLegacyIgnoreAttribute) &&
        IsAuthoredOrMetadataAttribute(attribute, project));

    internal static bool IsIgnoredMethod(IMethodSymbol method, DotNetProjectCompilation project)
    {
        for (var current = method; current is not null; current = current.OverriddenMethod)
        {
            if (IsIgnored(current, project))
            {
                return true;
            }
        }

        return false;
    }

    internal static bool IsPublicAuthoredMember(ISymbol member, DotNetProjectCompilation project) =>
        !member.IsStatic &&
        member.DeclaredAccessibility == Accessibility.Public &&
        member.Locations.Any(location => IsAuthoredSourceLocation(location, project));

    internal static string MethodSignature(IMethodSymbol method) =>
        method.GetDocumentationCommentId() ?? method.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);

    internal static string SourcePath(ISymbol symbol) => symbol.Locations
        .Where(location => location.IsInSource)
        .Select(location => location.SourceTree?.FilePath ?? string.Empty)
        .Order(StringComparer.Ordinal)
        .FirstOrDefault() ?? string.Empty;

    internal static int SourceStart(ISymbol symbol) => symbol.Locations
        .Where(location => location.IsInSource)
        .Select(location => location.SourceSpan.Start)
        .DefaultIfEmpty(int.MaxValue)
        .Min();

    internal static string LowerFirst(string value) => value.Length == 0
        ? value
        : $"{char.ToLowerInvariant(value[0])}{value[1..]}";

    internal static bool IsAdmissibleType(
        INamedTypeSymbol type,
        DotNetProjectCompilation project,
        WolverineHandlerDiscoveryPolicy discovery) =>
        IsEffectivelyPublic(type) &&
        !type.IsAbstract &&
        !type.IsStatic &&
        !type.IsGenericType &&
        type.Locations.Any(location => IsAuthoredSourceLocation(location, project)) &&
        !IsIgnored(type, project) &&
        IsSagaType(type, project) &&
        discovery.Includes(type) &&
        (!WolverineFacts.InheritsIgnore(type) || discovery.IncludesExplicitly(type));

    static void AddSagaFacts(
        WolverineSagaFactScope scope,
        INamedTypeSymbol sagaType,
        IReadOnlyList<WolverineSagaRoleMethod> roles)
    {
        var sagaSubject = scope.Subjects.SubjectForType(scope.Project, sagaType);
        var sagaEvidence = CritterStackSource.EvidenceFor(
            sagaType,
            scope.Adapter,
            scope.Project,
            EvidenceStrength.Exact,
            "Authored public concrete type derived from Wolverine.Saga");
        var scopedRoles = roles.Select(role => (Role: role, Ownership: scope.Resolver?.ForSaga(scope.Project, role.Method) ?? BackendOwnership.Legacy)).ToArray();
        foreach (var ownership in scopedRoles.Select(item => item.Ownership).Where(ownership => ownership.CanEmit).Distinct())
        {
            var properties = SagaProperties(sagaType, scope.Project);
            if (scope.NativeContext is { } context)
            {
                var key = BackendOccurrenceKeys.Artifact(sagaSubject, ArtifactKind.Saga, ownership);
                WolverineFacts.DeclareNativeArtifact(scope.Facts, context, new(key, sagaType.Name, sagaEvidence.Source?.Path, sagaType, sagaEvidence, properties));
                continue;
            }

            scope.Facts.Add(Artifact(
                $"wolverine:saga:{sagaSubject.Value}",
                sagaSubject,
                ArtifactKind.Saga,
                sagaType.Name,
                sagaEvidence.Source?.Path,
                properties,
                sagaEvidence,
                ownership));
        }

        foreach (var (role, ownership) in scopedRoles)
        {
            if (!ownership.CanEmit)
            {
                scope.Diagnostics.Add(ownership.Diagnostic(HandlerSubject(scope.Project, role.Method), sagaEvidence.Source, "The backend owning this saga role could not be proven"));
                continue;
            }

            AddRoleFacts(scope with { Ownership = ownership }, sagaType, role, roles);
        }

        var completion = CompletionInvocation(roles, scope.Project);
        scope.Diagnostics.Add(new GenerationDiagnostic
        {
            Code = WolverineDiagnosticCodes.SagaLifecycleRealization,
            Severity = GenerationDiagnosticSeverity.Information,
            Outcome = GenerationDiagnosticOutcome.Unsupported,
            Message = completion is null
                ? $"Saga '{sagaType.Name}' uses Wolverine-managed lifecycle. Authored source does not safely establish a portable domain workflow; neutral Saga/Handler/Handles facts are retained as realization/provenance, and Screenplay uses ordinary Event Modeling building blocks"
                : $"Saga '{sagaType.Name}' invokes Wolverine.Saga.MarkCompleted() within Wolverine-managed lifecycle. Authored source does not safely establish portable conditional completion or a portable domain workflow; neutral Saga/Handler/Handles facts are retained as realization/provenance, and Screenplay uses ordinary Event Modeling building blocks",
            Source = completion ?? sagaEvidence.Source,
            Subject = sagaSubject
        });
    }

    static void AddRoleFacts(
        WolverineSagaFactScope scope,
        INamedTypeSymbol sagaType,
        WolverineSagaRoleMethod role,
        IReadOnlyList<WolverineSagaRoleMethod> allRoles)
    {
        var project = scope.Project;
        var method = role.Method;
        var handlerSubject = HandlerSubject(project, method);
        var roleEvidence = CritterStackSource.EvidenceFor(
            method,
            scope.Adapter,
            project,
            EvidenceStrength.Conventional,
            $"Authored Wolverine saga {role.Role} role method");

        if (scope.NativeContext is not null && NativeOmissionReason(method, project) is { } reason)
        {
            scope.Diagnostics.Add(WolverineFacts.NativeOmitted(
                $"Saga handler '{sagaType.Name}.{method.Name}' {reason}",
                roleEvidence.Source,
                handlerSubject));
            return;
        }

        var correlation = WolverineSagaCorrelations.For(project, scope.Adapter, sagaType, role.MessageType, allRoles);
        AddHandlerFacts(scope, role, handlerSubject, roleEvidence, correlation);

        if (correlation.TargetMember is null)
        {
            scope.Diagnostics.Add(new GenerationDiagnostic
            {
                Code = WolverineDiagnosticCodes.SagaCorrelationRuntime,
                Severity = GenerationDiagnosticSeverity.Information,
                Outcome = GenerationDiagnosticOutcome.Unknown,
                Message = correlation.UnresolvedReason ?? $"Saga handler '{sagaType.Name}.{method.Name}' has no authored message correlation member for '{role.MessageType.Name}'; correlation remains runtime-resolved",
                Source = roleEvidence.Source,
                Subject = handlerSubject
            });
        }

        AddConsequenceFacts(scope, new(sagaType, role, handlerSubject, roleEvidence));
        if (scope.NativeContext is null)
        {
            WolverineFacts.AddUnreadEntryPointDiagnostics(new(project, scope.Adapter, scope.Diagnostics, handlerSubject), method);
        }
    }

    static string? NativeOmissionReason(IMethodSymbol method, DotNetProjectCompilation project)
    {
        var consequences = ReturnConsequences(method, project);
        if (consequences.Any(consequence => consequence.MartenOperation is not null))
        {
            return "has Marten consequences";
        }

        return HasUnrepresentedCompiledQuery(method, project) || WolverineFacts.HasUnprovedSessionCalls(method, project) ||
            WolverineFacts.HasUnprovedOutgoingMessages(method, project) ||
            consequences.Any(consequence => consequence.Kind is WolverineReturnConsequenceKind.SideEffect or WolverineReturnConsequenceKind.Unknown)
                ? "has unproved return or persistence consequences"
                : null;
    }

    // Saga roles do not emit a read edge for these queries, even when the call and plan resolve.
    static bool HasUnrepresentedCompiledQuery(IMethodSymbol method, DotNetProjectCompilation project) =>
        WolverineMethodSyntax.Declarations(method, project).Any(declaration =>
            declaration.Declaration.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(invocation =>
                declaration.SemanticModel.GetSymbolInfo(invocation).Symbol is IMethodSymbol called &&
                MartenCompiledQueryDiscovery.IsCompiledQueryExecution(called)));

    static void AddHandlerFacts(
        WolverineSagaFactScope scope,
        WolverineSagaRoleMethod role,
        SubjectId handlerSubject,
        Evidence roleEvidence,
        WolverineSagaCorrelation correlation)
    {
        var project = scope.Project;
        var method = role.Method;
        var facts = scope.Facts;
        var messageSubject = scope.Subjects.SubjectForType(project, role.MessageType);
        var relationshipEvidence = correlation.Evidence ?? roleEvidence;
        var discriminator = $"wolverine:saga:{role.Role}";

        var handlesRelationship = Relationship(
            $"wolverine:saga-handles:{handlerSubject.Value}:{messageSubject.Value}:{discriminator}",
            handlerSubject,
            RelationshipKind.Handles,
            messageSubject,
            relationshipEvidence,
            targetMember: correlation.TargetMember,
            discriminator: discriminator,
            sourceScope: scope.Ownership.Scope);
        var messageFile = SourceFileOf(role.MessageType, project);
        var messageProperties = WolverineFacts.AuthoredMessageProperties(role.MessageType, project);
        if (scope.NativeContext is { } context)
        {
            var handlerKey = BackendOccurrenceKeys.Artifact(handlerSubject, ArtifactKind.Handler, scope.Ownership);
            var messageKey = new ArtifactKey { Subject = messageSubject, Kind = ArtifactKind.Message };
            WolverineFacts.DeclareNativeArtifact(facts, context, new(handlerKey, HandlerName(method), roleEvidence.Source?.Path, null, roleEvidence));
            WolverineFacts.DeclareNativeArtifact(facts, context, new(messageKey, role.MessageType.Name, messageFile, role.MessageType, relationshipEvidence, messageProperties));
            WolverineFacts.AddNativeFact(facts, handlesRelationship);
            return;
        }

        facts.Add(Artifact(
            $"wolverine:saga-handler:{handlerSubject.Value}",
            handlerSubject,
            ArtifactKind.Handler,
            HandlerName(method),
            roleEvidence.Source?.Path,
            [],
            roleEvidence,
            scope.Ownership));
        facts.Add(Artifact(
            $"wolverine:message:{messageSubject.Value}",
            messageSubject,
            ArtifactKind.Message,
            role.MessageType.Name,
            messageFile,
            messageProperties,
            relationshipEvidence));
        facts.Add(handlesRelationship);
    }

    static void AddConsequenceFacts(WolverineSagaFactScope scope, WolverineSagaRoleScope roleScope)
    {
        var project = scope.Project;
        var diagnostics = scope.Diagnostics;
        var method = roleScope.Role.Method;
        var emission = new WolverineSagaEmissionContext
        {
            Project = project,
            Subjects = scope.Subjects,
            SourceSubject = roleScope.HandlerSubject,
            Evidence = roleScope.RoleEvidence,
            Facts = scope.Facts,
            Ownership = scope.Ownership,
            NativeContext = scope.NativeContext
        };
        var returnConsequences = ReturnConsequences(method, project);
        WolverineFacts.AddSagaReturnConsequences(emission, returnConsequences);
        WolverineFacts.AddSagaOutgoingMessages(
            emission,
            method,
            WolverineFacts.DiscoverSagaOutgoingMessages(method, project),
            diagnostics);
        WolverineFacts.AddSagaDirectBusConsequences(emission, method, diagnostics);
        AddTimeoutDiagnostics(diagnostics, roleScope, returnConsequences);
    }

    static IReadOnlyList<WolverineReturnConsequence> ReturnConsequences(IMethodSymbol method, DotNetProjectCompilation project) =>
        WolverineReturnConsequences.Classify(
            method,
            project,
            isHttpEndpoint: false,
            aggregateWorkflow: false,
            hasEventStream: false);

    static void AddTimeoutDiagnostics(
        List<GenerationDiagnostic> diagnostics,
        WolverineSagaRoleScope roleScope,
        IReadOnlyList<WolverineReturnConsequence> returnConsequences)
    {
        var sagaType = roleScope.SagaType;
        var method = roleScope.Role.Method;
        var roleEvidence = roleScope.RoleEvidence;
        var handlerSubject = roleScope.HandlerSubject;
        foreach (var timeout in returnConsequences
                     .Where(consequence => consequence.Kind == WolverineReturnConsequenceKind.Cascade)
                     .Select(consequence => consequence.Type)
                     .OfType<INamedTypeSymbol>()
                     .Where(WolverineReturnConsequences.IsTimeoutMessage)
                     .Distinct(SymbolEqualityComparer.Default))
        {
            diagnostics.Add(new GenerationDiagnostic
            {
                Code = WolverineDiagnosticCodes.DelayedMessageOmitted,
                Severity = GenerationDiagnosticSeverity.Warning,
                Outcome = GenerationDiagnosticOutcome.Unsupported,
                Message = $"Saga handler '{sagaType.Name}.{method.Name}' returns timeout message '{timeout!.Name}', whose delayed delivery cannot be represented by the current Screenplay language",
                Source = roleEvidence.Source,
                Subject = handlerSubject
            });
        }
    }

    static IReadOnlyList<PropertyDefinition> SagaProperties(INamedTypeSymbol sagaType, DotNetProjectCompilation project) =>
    [
        .. sagaType.GetMembers()
            .OfType<IPropertySymbol>()
            .Where(property =>
                !property.IsStatic &&
                !property.IsIndexer &&
                property.DeclaredAccessibility == Accessibility.Public &&
                property.GetMethod?.DeclaredAccessibility == Accessibility.Public &&
                property.Locations.Any(location => IsAuthoredSourceLocation(location, project)))
            .OrderBy(SourceStart)
            .ThenBy(property => property.Name, StringComparer.Ordinal)
            .Select(property => new PropertyDefinition
            {
                Name = LowerFirst(property.Name),
                Type = DotNetTypeShapes.TypeReferenceFor(property.Type)
            })
    ];

    static SourceRange? CompletionInvocation(
        IReadOnlyList<WolverineSagaRoleMethod> roles,
        DotNetProjectCompilation project)
    {
        if (project.Compilation.GetTypeByMetadataName(WellKnownTypes.WolverineSaga) is not { } sagaType)
        {
            return null;
        }

        var invocation = roles
            .SelectMany(role => WolverineMethodSyntax.Declarations(role.Method, project))
            .Select(declaration => FirstMarkCompleted(declaration.Declaration, declaration.SemanticModel, sagaType))
            .FirstOrDefault(_ => _ is not null);
        return invocation is null ? null : CritterStackSource.RangeForProject(invocation.GetLocation(), project);
    }

    static InvocationExpressionSyntax? FirstMarkCompleted(MethodDeclarationSyntax declaration, SemanticModel semanticModel, INamedTypeSymbol sagaType) =>
        declaration
            .DescendantNodes()
            .OfType<InvocationExpressionSyntax>()
            .OrderBy(node => node.SpanStart)
            .FirstOrDefault(node => IsMarkCompleted(semanticModel, node, sagaType));

    static bool IsMarkCompleted(SemanticModel semanticModel, InvocationExpressionSyntax invocation, INamedTypeSymbol sagaType) =>
        semanticModel.GetSymbolInfo(invocation).Symbol is IMethodSymbol invoked &&
        invoked.Name == "MarkCompleted" &&
        SymbolEqualityComparer.Default.Equals(invoked.ContainingType.OriginalDefinition, sagaType.OriginalDefinition);

    static bool IsEffectivelyPublic(INamedTypeSymbol type)
    {
        for (var current = type; current is not null; current = current.ContainingType)
        {
            if (current.DeclaredAccessibility != Accessibility.Public)
            {
                return false;
            }
        }

        return true;
    }

    static bool IsAuthoredOrMetadataAttribute(AttributeData attribute, DotNetProjectCompilation project)
    {
        if (attribute.ApplicationSyntaxReference is not { } syntaxReference)
        {
            return true;
        }

        return project.AuthoredSyntaxTrees.Contains(syntaxReference.SyntaxTree) &&
               !DotNetGeneratedSource.IsGenerated(syntaxReference.SyntaxTree);
    }

    static bool IsAuthoredSourceLocation(Location location, DotNetProjectCompilation project) =>
        location.IsInSource &&
        location.SourceTree is not null &&
        project.AuthoredSyntaxTrees.Contains(location.SourceTree) &&
        !DotNetGeneratedSource.IsGenerated(location.SourceTree);

    static string? SourceFileOf(ISymbol symbol, DotNetProjectCompilation project) =>
        CritterStackSource.EvidenceFor(symbol, new AdapterIdentity { Id = "source", Version = "1" }, project, EvidenceStrength.Exact).Source?.Path;

    static ArtifactFact Artifact(
        string id,
        SubjectId subject,
        ArtifactKind kind,
        string name,
        string? file,
        IReadOnlyList<PropertyDefinition> properties,
        Evidence evidence,
        BackendOwnership? ownership = null) => new()
        {
            Id = new FactId { Value = BackendOccurrenceKeys.FactId(id, ownership?.Scope) },
            Subject = subject,
            Definition = new ArtifactDefinition
            {
                Key = BackendOccurrenceKeys.Artifact(subject, kind, ownership ?? BackendOwnership.Legacy),
                Name = name,
                File = file,
                Properties = properties
            },
            Evidence = evidence
        };

    static RelationshipFact Relationship(
        string id,
        SubjectId source,
        RelationshipKind kind,
        SubjectId target,
        Evidence evidence,
        string? targetMember = null,
        string? discriminator = null,
        BackendScopeKey? sourceScope = null) => new()
        {
            Id = new FactId { Value = BackendOccurrenceKeys.RelationshipId(id, sourceScope, null) },
            Subject = source,
            Definition = new RelationshipDefinition
            {
                Key = new RelationshipKey
                {
                    Kind = kind,
                    Source = source,
                    SourceScope = sourceScope,
                    Target = target,
                    Discriminator = discriminator
                },
                TargetMember = targetMember
            },
            Evidence = evidence
        };
}
