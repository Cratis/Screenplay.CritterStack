// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Generation.DotNet;
using Microsoft.CodeAnalysis;

namespace Cratis.CritterStack.Screenplay.Wolverine;

internal static partial class WolverineCompoundStages
{
    const string OnExceptionAttribute = "Wolverine.Attributes.WolverineOnExceptionAttribute";

    static readonly HashSet<string> _validationMethodNames = ["Validate", "ValidateAsync"];

    static readonly HashSet<string> _frameworkSuppliedTypes =
    [
        "Wolverine.Envelope",
        "Wolverine.Runtime.MessageContext",
        "System.Threading.CancellationToken"
    ];

    static readonly (string Name, string Kind)[] _nonFailureStageAttributes =
    [
        (WellKnownTypes.WolverineBeforeAttribute, "before"),
        (WellKnownTypes.WolverineAfterAttribute, "after"),
        (WellKnownTypes.WolverineFinallyAttribute, "after"),
        (WellKnownTypes.WolverineAfterCommitAttribute, "after-commit")
    ];

    // The integration proof also needs stages Wolverine selects without the shared matcher's parameter checks.
    internal static IEnumerable<(WolverineCompoundStage Stage, bool HasUnknownBinding)> UnmatchedStagesFor(
        IMethodSymbol handler,
        ITypeSymbol requestType,
        WolverineFactScope scope,
        IReadOnlyList<WolverineCompoundStage> matchedStages,
        bool isHttpEndpoint)
    {
        var matched = matchedStages.Select(stage => stage.Method).ToHashSet<IMethodSymbol>(SymbolEqualityComparer.Default);
        var middleware = WolverinePolicyDiscovery.MiddlewareFor(handler, scope.Project, scope.MiddlewareRegistrations, isHttpEndpoint);
        var selected = SelectedStages(handler.ContainingType, isHttpEndpoint)
            .Concat(middleware.SelectMany(application =>
            {
                var candidates = SelectedStages(application.Type, ScopeFor(application, isHttpEndpoint)).ToArray();
                return candidates.Where(stage => IsCalled(application, stage, candidates, handler, scope.Project));
            }))
            .Where(stage => !SymbolEqualityComparer.Default.Equals(stage.Method, handler))
            .DistinctBy(stage => stage.Method, SymbolEqualityComparer.Default).ToArray();
        var handlerInputs = handler.Parameters.Select(parameter => parameter.Type).Append(requestType);
        foreach (var stage in selected.Where(stage => !matched.Contains(stage.Method)))
        {
            var available = handlerInputs.Concat(selected.Where(other => other != stage)
                .SelectMany(other => WolverineReturnTypes.CreatedValues(other.Method)))
                .ToHashSet<ITypeSymbol>(SymbolEqualityComparer.Default);
            yield return (stage, stage.Method.Parameters.Any(parameter =>
                !HasServiceOrFrameworkBinding(stage, parameter) && !available.Contains(parameter.Type)));
        }
    }

    internal static bool IsValidationMethod(IMethodSymbol method) => _validationMethodNames.Contains(method.Name);

    // Wolverine selects by convention and scope on public methods, including inherited instance methods.
    static IEnumerable<WolverineCompoundStage> SelectedStages(INamedTypeSymbol type, bool? isHttpEndpoint) =>
        PublicMethods(type)
            .Select(method => (Method: method, Kind: SelectedStageKind(method, isHttpEndpoint)))
            .Where(_ => _.Kind is not null)
            .Select(_ => new WolverineCompoundStage(_.Method, _.Kind!));

    // Wolverine wraps the before methods of middleware with any finally method in try/finally, and then
    // does not capture the outgoing messages they return.
    static bool HasFinallyMethod(WolverineMiddlewareApplication application, bool isHttpEndpoint) =>
        PublicMethods(application.Type).Any(method => IsInScope(method, ScopeFor(application, isHttpEndpoint)) &&
            (_finallyMethodNames.Contains(method.Name) ||
             StageAttributes(method).Any(attribute => HasStageAttribute(attribute, WellKnownTypes.WolverineFinallyAttribute))));

    static IEnumerable<IMethodSymbol> PublicMethods(INamedTypeSymbol type)
    {
        var overridden = new HashSet<IMethodSymbol>(SymbolEqualityComparer.Default);
        for (var current = type; current is not null; current = current.BaseType)
        {
            var methods = current.GetMembers().OfType<IMethodSymbol>().ToArray();
            var declaredHere = SymbolEqualityComparer.Default.Equals(current, type);
            foreach (var method in methods.Where(method => IsStageCandidate(method, declaredHere) && !overridden.Contains(method)))
            {
                yield return method;
            }

            overridden.UnionWith(methods.Select(method => method.OverriddenMethod).OfType<IMethodSymbol>());
        }
    }

    static bool IsStageCandidate(IMethodSymbol method, bool declaredHere) =>
        method is { DeclaredAccessibility: Accessibility.Public, MethodKind: MethodKind.Ordinary } &&
        (declaredHere || !method.IsStatic) && !WolverineFacts.IsIgnoredMethod(method);

    static string? SelectedStageKind(IMethodSymbol method, bool? isHttpEndpoint)
    {
        var attributes = StageAttributes(method).ToArray();
        if (!IsInScope(method, isHttpEndpoint))
        {
            return null;
        }

        if (_onExceptionMethodNames.Contains(method.Name) || attributes.Any(attribute => HasStageAttribute(attribute, OnExceptionAttribute)))
        {
            return WolverineCompoundStage.OnException;
        }

        return IsValidationMethod(method) ? "before" :
            _namedStages.FirstOrDefault(stage => stage.Names.Contains(method.Name)).StageKind ??
            _nonFailureStageAttributes.FirstOrDefault(stage => attributes.Any(attribute => HasStageAttribute(attribute, stage.Name))).Kind;
    }

    // Wolverine builds registered middleware without a chain, so MiddlewareScoping on its methods is ignored.
    // A null chain kind stands for that. [Middleware] and an entry point's own methods keep their scope.
    static bool? ScopeFor(WolverineMiddlewareApplication application, bool isHttpEndpoint) =>
        application.IsRegistered ? null : isHttpEndpoint;

    static bool MatchesScope(AttributeData attribute, bool? isHttpEndpoint) =>
        isHttpEndpoint is not { } chain || WolverinePolicyDiscovery.AppliesTo(attribute, chain);

    static bool IsInScope(IMethodSymbol method, bool? isHttpEndpoint) =>
        StageAttributes(method).FirstOrDefault() is not { } attribute || MatchesScope(attribute, isHttpEndpoint);

    static bool HasStageAttribute(AttributeData attribute, string name) =>
        attribute.AttributeClass is { } type && DotNetSymbols.IsOrInheritsFrom(type, name);

    static IEnumerable<AttributeData> StageAttributes(IMethodSymbol method) =>
        method.GetAttributes().Where(IsScopedStageAttribute).Concat(method.OverriddenMethod is { } baseMethod
            ? StageAttributes(baseMethod).Where(attribute => WolverineFacts.IsInheritedAttribute(attribute.AttributeClass!))
            : []);

    static bool IsScopedStageAttribute(AttributeData attribute) => HasStageAttribute(attribute, "Wolverine.Attributes.ScopedMiddlewareAttribute");

    static bool HasServiceOrFrameworkBinding(WolverineCompoundStage stage, IParameterSymbol parameter) =>
        parameter.Type.TypeKind == TypeKind.Interface ||
        (stage.IsFailurePath && parameter.Ordinal == 0 && IsException(parameter.Type)) ||
        (parameter.Type is INamedTypeSymbol named && _frameworkSuppliedTypes.Contains(DotNetSubjectIds.MetadataName(named)));
}
