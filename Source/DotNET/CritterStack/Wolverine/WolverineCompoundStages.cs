// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Generation;
using Cratis.Screenplay.Generation.DotNet;
using Microsoft.CodeAnalysis;

namespace Cratis.CritterStack.Screenplay.Wolverine;

sealed record WolverineCompoundStage(
    IMethodSymbol Method,
    string StageKind,
    SourceRange? Source = null,
    bool IsExplicit = false,
    bool DiscardsReturnedMessages = false)
{
    public const string OnException = "on-exception";

    public bool IsFailurePath => string.Equals(StageKind, OnException, StringComparison.Ordinal);
}

internal static partial class WolverineCompoundStages
{
    static readonly HashSet<string> _handlerMethodNames =
    [
        "Handle",
        "HandleAsync",
        "Handles",
        "HandlesAsync",
        "Consume",
        "ConsumeAsync",
        "Consumes",
        "ConsumesAsync"
    ];

    static readonly HashSet<string> _afterMethodNames =
    [
        "After",
        "AfterAsync",
        "PostProcess",
        "PostProcessAsync",
        "Finally",
        "FinallyAsync"
    ];

    static readonly HashSet<string> _finallyMethodNames = ["Finally", "FinallyAsync"];

    static readonly HashSet<string> _beforeStageKinds = ["before", "load"];

    static readonly HashSet<string> _afterCommitMethodNames = ["AfterCommit", "AfterCommitAsync"];

    static readonly HashSet<string> _onExceptionMethodNames = ["OnException", "OnExceptionAsync"];

    static readonly (HashSet<string> Names, string StageKind)[] _namedStages =
    [
        (["Load", "LoadAsync"], "load"),
        (["Before", "BeforeAsync"], "before"),
        (_afterMethodNames, "after"),
        (_afterCommitMethodNames, "after-commit")
    ];

    public static IReadOnlyList<IMethodSymbol> ValidationMethodsFor(
        IMethodSymbol handler,
        DotNetProjectCompilation project) =>
        [.. CandidateMethods(handler.ContainingType, project).Where(_ =>
            !SymbolEqualityComparer.Default.Equals(_, handler) &&
            (string.Equals(_.Name, "Validate", StringComparison.Ordinal) ||
             string.Equals(_.Name, "ValidateAsync", StringComparison.Ordinal)) &&
            IsInScope(_, WolverineFacts.IsHttpEndpoint(handler)) &&
            MatchesValidationParameters(handler, _))];

    /// <summary>
    /// Gets the validation methods Wolverine runs for an entry point, from its own type and its middleware.
    /// </summary>
    /// <param name="handler">The entry point method.</param>
    /// <param name="source">The project and middleware registrations.</param>
    /// <param name="isHttpEndpoint">Whether the entry point is an HTTP endpoint.</param>
    /// <returns>The validation methods as before stages, carrying the registration source of middleware.</returns>
    public static IEnumerable<WolverineCompoundStage> ValidationStagesFor(
        IMethodSymbol handler,
        WolverineCompoundStageSource source,
        bool isHttpEndpoint) =>
        ValidationMethodsFor(handler, source.Project)
            .Select(method => new WolverineCompoundStage(method, "before"))
            .Concat(MiddlewareStagesFor(handler, source, isHttpEndpoint, "before", IsValidationMethod))
            .DistinctBy(stage => stage.Method, SymbolEqualityComparer.Default);

    /// <summary>
    /// Gets the load methods Wolverine runs for an entry point, whether or not the entry point uses what they return.
    /// </summary>
    /// <param name="handler">The entry point method.</param>
    /// <param name="source">The project and middleware registrations.</param>
    /// <param name="isHttpEndpoint">Whether the entry point is an HTTP endpoint.</param>
    /// <returns>The load methods, carrying the registration source of middleware.</returns>
    public static IEnumerable<WolverineCompoundStage> LoadStagesFor(
        IMethodSymbol handler,
        WolverineCompoundStageSource source,
        bool isHttpEndpoint) =>
        CandidateMethods(handler.ContainingType, source.Project)
            .Where(method => IsLoadMethod(method) && IsInScope(method, isHttpEndpoint))
            .Select(method => new WolverineCompoundStage(method, "load"))
            .Concat(MiddlewareStagesFor(handler, source, isHttpEndpoint, "load", IsLoadMethod))
            .DistinctBy(stage => stage.Method, SymbolEqualityComparer.Default);

    /// <summary>
    /// Gets the before methods Wolverine runs from the entry point's own type, whether or not they take the message.
    /// </summary>
    /// <param name="handler">The entry point method.</param>
    /// <param name="project">The project that declares the entry point.</param>
    /// <param name="isHttpEndpoint">Whether the entry point is an HTTP endpoint.</param>
    /// <returns>The before methods as before stages.</returns>
    public static IEnumerable<WolverineCompoundStage> OwnBeforeStagesFor(
        IMethodSymbol handler,
        DotNetProjectCompilation project,
        bool isHttpEndpoint) =>
        CandidatesFor(handler.ContainingType, project, isHttpEndpoint)
            .Where(stage => string.Equals(stage.StageKind, "before", StringComparison.Ordinal) &&
                !SymbolEqualityComparer.Default.Equals(stage.Method, handler));

    /// <summary>
    /// Gets the before methods of the entry point's own type that the adapter lists for this entry point.
    /// </summary>
    /// <remarks>
    /// Wolverine also selects a before method that takes the message of another entry point of the type. The adapter
    /// does not list it here: it assumes that nothing else, such as dependency injection, supplies that message.
    /// </remarks>
    /// <param name="handler">The entry point method.</param>
    /// <param name="project">The project that declares the entry point.</param>
    /// <returns>The before methods, without those that take the message of another entry point of the type.</returns>
    public static IEnumerable<WolverineCompoundStage> OwnRunnableBeforeStagesFor(IMethodSymbol handler, DotNetProjectCompilation project)
    {
        var otherMessages = handler.ContainingType.GetMembers().OfType<IMethodSymbol>()
            .Where(method => !SymbolEqualityComparer.Default.Equals(method, handler) &&
                (_handlerMethodNames.Contains(method.Name) || WolverineFacts.IsHttpEndpoint(method)))
            .Select(method => WolverineFacts.InputTypeOf(method, project))
            .OfType<ITypeSymbol>()
            .ToHashSet<ITypeSymbol>(SymbolEqualityComparer.Default);
        otherMessages.ExceptWith(handler.Parameters.Select(parameter => parameter.Type));
        return OwnBeforeStagesFor(handler, project, WolverineFacts.IsHttpEndpoint(handler))
            .Where(stage => !stage.Method.Parameters.Any(parameter => otherMessages.Contains(parameter.Type)));
    }

    public static IReadOnlyList<WolverineCompoundStage> StagesFor(
        IMethodSymbol handler,
        ITypeSymbol requestType,
        WolverineFactScope scope,
        bool isHttpEndpoint = false) => StagesFor(handler, requestType, new WolverineCompoundStageSource(scope.Project, scope.MiddlewareRegistrations), isHttpEndpoint);

    public static IReadOnlyList<WolverineCompoundStage> StagesFor(
        IMethodSymbol handler,
        ITypeSymbol requestType,
        WolverineCompoundStageSource source,
        bool isHttpEndpoint = false)
    {
        var project = source.Project;
        var stages = CandidatesFor(handler.ContainingType, project, isHttpEndpoint).ToList();
        foreach (var application in WolverinePolicyDiscovery.MiddlewareFor(handler, project, source.MiddlewareRegistrations, isHttpEndpoint))
        {
            var candidates = CandidatesFor(application.Type, project, ScopeFor(application, isHttpEndpoint)).ToArray();
            var discards = HasFinallyMethod(application, isHttpEndpoint);
            stages.AddRange(candidates
                .Where(_ => IsCalled(application, _, candidates, handler, project))
                .Select(_ => _ with { Source = application.Source, IsExplicit = true, DiscardsReturnedMessages = discards }));
        }

        var seen = new HashSet<IMethodSymbol>(SymbolEqualityComparer.Default);
        return [.. stages.Where(_ => !SymbolEqualityComparer.Default.Equals(_.Method, handler) &&
            MatchesHandler(handler, requestType, _) && seen.Add(_.Method))];
    }

    /// <summary>
    /// Gets the parameter through which a failure stage receives the exception it handles.
    /// </summary>
    /// <param name="method">The failure stage method.</param>
    /// <returns>The exception parameter, or null when the method does not accept an exception.</returns>
    public static IParameterSymbol? ExceptionParameter(IMethodSymbol method) =>
        method.Parameters.FirstOrDefault(_ => IsException(_.Type));

    static IEnumerable<WolverineCompoundStage> MiddlewareStagesFor(
        IMethodSymbol handler,
        WolverineCompoundStageSource source,
        bool isHttpEndpoint,
        string stageKind,
        Func<IMethodSymbol, bool> isStage) =>
        WolverinePolicyDiscovery.MiddlewareFor(handler, source.Project, source.MiddlewareRegistrations, isHttpEndpoint)
            .SelectMany(application =>
            {
                var discards = HasFinallyMethod(application, isHttpEndpoint);
                return CandidateMethods(application.Type, source.Project)
                    .Where(method => isStage(method) && IsInScope(method, ScopeFor(application, isHttpEndpoint)))
                    .Select(method => new WolverineCompoundStage(method, stageKind, application.Source, DiscardsReturnedMessages: discards))
                    .Where(stage => IsCalled(application, stage, [], handler, source.Project));
            });

    static bool IsLoadMethod(IMethodSymbol method) =>
        _namedStages.Any(stage => string.Equals(stage.StageKind, "load", StringComparison.Ordinal) && stage.Names.Contains(method.Name));

    // Under a message type policy Wolverine calls a method only when the message can be its first parameter. Failure
    // stages are exempt. With before methods, finally methods follow a matching one and are otherwise skipped.
    static bool IsCalled(
        WolverineMiddlewareApplication application,
        WolverineCompoundStage stage,
        IEnumerable<WolverineCompoundStage> candidates,
        IMethodSymbol handler,
        DotNetProjectCompilation project)
    {
        if (!application.MatchByMessageType || stage.IsFailurePath)
        {
            return true;
        }

        // Validate is not a compound stage here, but Wolverine counts it as a before method.
        var befores = IsFinally(stage.Method)
            ? candidates.Where(_ => _beforeStageKinds.Contains(_.StageKind)).Select(_ => _.Method)
                .Concat(CandidateMethods(application.Type, project).Where(IsValidationMethod)).ToArray()
            : [];
        return befores.Length > 0 ? befores.Any(TakesMessage) : TakesMessage(stage.Method);

        bool TakesMessage(IMethodSymbol candidate) => candidate.Parameters is [var first, ..] &&
            WolverinePolicyDiscovery.HandlesMessagesOf(handler, WolverinePolicyDiscovery.MessageTypeOf(first.Type), project);
    }

    static bool IsFinally(IMethodSymbol method) => _finallyMethodNames.Contains(method.Name) ||
        DotNetSymbols.HasAttributeAssignableTo(method, WellKnownTypes.WolverineFinallyAttribute);

    static IEnumerable<WolverineCompoundStage> CandidatesFor(
        INamedTypeSymbol type,
        DotNetProjectCompilation project,
        bool? isHttpEndpoint) =>
        CandidateMethods(type, project)
            .Where(_ => !_handlerMethodNames.Contains(_.Name) && _.Name is not "Validate" and not "ValidateAsync")
            .Select(_ => StageFor(_, project, isHttpEndpoint))
            .OfType<WolverineCompoundStage>();

    static WolverineCompoundStage? StageFor(IMethodSymbol method, DotNetProjectCompilation project, bool? isHttpEndpoint)
    {
        var isOnException = _onExceptionMethodNames.Contains(method.Name) ||
            DotNetSymbols.HasAttributeAssignableTo(method, WellKnownTypes.WolverineOnExceptionAttribute);
        if (isOnException && ExceptionParameter(method) is not null && IsInScope(method, isHttpEndpoint))
        {
            return new(method, WolverineCompoundStage.OnException);
        }

        var attribute = method.GetAttributes().FirstOrDefault(_ => AttributeStageKind(_) is not null);
        if (attribute is not null)
        {
            return AttributeStageFor(method, attribute, project, isHttpEndpoint);
        }

        if (_namedStages.FirstOrDefault(_ => _.Names.Contains(method.Name)).StageKind is { } stageKind)
        {
            return new(method, stageKind);
        }

        if (DotNetSymbols.HasAttributeAssignableTo(method, WellKnownTypes.WolverineAfterCommitAttribute))
        {
            return new(method, "after-commit");
        }

        return null;
    }

    static WolverineCompoundStage? AttributeStageFor(
        IMethodSymbol method,
        AttributeData attribute,
        DotNetProjectCompilation project,
        bool? isHttpEndpoint) => MatchesScope(attribute, isHttpEndpoint)
            ? new(method, AttributeStageKind(attribute)!, WolverinePolicyDiscovery.AttributeSource(attribute, project), IsExplicit: true)
            : null;

    static string? AttributeStageKind(AttributeData attribute) => attribute.AttributeClass is { } type
        ? DotNetSubjectIds.MetadataName(type) switch
        {
            WellKnownTypes.WolverineBeforeAttribute => "before",
            WellKnownTypes.WolverineAfterAttribute or WellKnownTypes.WolverineFinallyAttribute => "after",
            WellKnownTypes.WolverineAfterCommitAttribute => "after-commit",
            _ => null
        }
        : null;

    static IEnumerable<IMethodSymbol> CandidateMethods(
        INamedTypeSymbol type,
        DotNetProjectCompilation project) =>
        type.GetMembers()
            .OfType<IMethodSymbol>()
            .Where(_ =>
                _.DeclaredAccessibility == Accessibility.Public &&
                !WolverineFacts.IsIgnoredMethod(_) &&
                _.Locations.Any(location => IsAuthoredSourceLocation(location, project)))
            .OrderBy(_ => _.Locations.First(location => IsAuthoredSourceLocation(location, project)).SourceSpan.Start);

    static bool IsAuthoredSourceLocation(Location location, DotNetProjectCompilation project) => location is
    {
        IsInSource: true,
        SourceTree: not null
    } && project.AuthoredSyntaxTrees.Contains(location.SourceTree) &&
         !DotNetGeneratedSource.IsGenerated(location.SourceTree);
}
