// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Generation;
using Cratis.Screenplay.Generation.DotNet;
using Microsoft.CodeAnalysis;

namespace Cratis.CritterStack.Screenplay.Wolverine;

internal static partial class WolverineFacts
{
    static readonly string[] _frameworkNamespaces = ["System", "Microsoft", "Wolverine", "Marten", "JasperFx"];

    internal static bool IsIgnoredType(INamedTypeSymbol type) => IsIgnored(type) || InheritsIgnore(type);

    internal static bool InheritsIgnore(INamedTypeSymbol type)
    {
        for (var current = type.BaseType; current is not null; current = current.BaseType)
        {
            if (PassesOnIgnore(current))
            {
                return true;
            }
        }

        return false;
    }

    // Wolverine runs inherited methods, but only declared members are discovered. Say so instead of adding to the model.
    static void AddInheritedHandlerDiagnostics(WolverineFactScope scope, WolverineHandlerDiscoveryPolicy policy)
    {
        var project = scope.Project;
        foreach (var type in new DotNetArtifactCatalog(project.Compilation).Types
                     .Where(type => type is { TypeKind: TypeKind.Class, IsAbstract: false, IsStatic: false, IsGenericType: false })
                     .OrderBy(DotNetSubjectIds.MetadataName, StringComparer.Ordinal))
        {
            var isSaga = WolverineSagaFacts.IsAdmissibleType(type, project, policy);
            var ignored = IsIgnoredType(type);
            if (!isSaga && (!IsCandidateType(type, project) || (ignored && !policy.IncludesExplicitly(type))))
            {
                continue;
            }

            var inherited = InheritedMethods(type)
                .Where(method => isSaga ? IsInheritedRole(method) : IsEntryPoint(type, method, project, policy, ignored))
                .ToArray();
            if (inherited.Length == 0)
            {
                continue;
            }

            var methods = QuotedNames(inherited.Select(method => method.Name));
            var bases = QuotedNames(inherited.Select(method => method.ContainingType.Name));
            var message = $"'{type.Name}' inherits {methods} from {bases}, which Wolverine runs but the generated model does not represent";
            scope.Diagnostics.Add(new()
            {
                Code = WolverineDiagnosticCodes.InheritedHandlerOmitted,
                Severity = GenerationDiagnosticSeverity.Warning,
                Outcome = GenerationDiagnosticOutcome.Unsupported,
                Message = message,
                Source = CritterStackSource.EvidenceFor(type, scope.Adapter, project, EvidenceStrength.Exact, message).Source,
                Subject = scope.Subjects.SubjectForType(project, type)
            });
        }
    }

    static string QuotedNames(IEnumerable<string> names) =>
        string.Join(", ", names.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).Select(name => $"'{name}'"));

    static bool IsInheritedRole(IMethodSymbol method) =>
        WolverineSagaRoles.IsRoleName(method.Name) && method.Parameters.Length > 0 && !IsPrimitive(method.ReturnType);

    // Explicit registration makes Wolverine look for handlers in an ignored type, but not for endpoints.
    static bool IsEntryPoint(
        INamedTypeSymbol type,
        IMethodSymbol method,
        DotNetProjectCompilation project,
        WolverineHandlerDiscoveryPolicy policy,
        bool ignored) =>
        (!ignored && EndpointFor(method) is not null) ||
        (IsHandler(type, method, policy) &&
         RequestParameter(method, project) is { } request &&
         MessageElementType(request.Type) is { } requestType &&
         !WolverineSagaTypes.IsSagaState(requestType, project));

    // Wolverine rejects handlers that return what reflection calls a primitive, which excludes string and decimal.
    static bool IsPrimitive(ITypeSymbol type) =>
        type.SpecialType is SpecialType.System_Boolean or SpecialType.System_Char or
            (>= SpecialType.System_SByte and <= SpecialType.System_UInt64) or
            SpecialType.System_Single or SpecialType.System_Double or SpecialType.System_IntPtr or SpecialType.System_UIntPtr;

    // Reflection finds public instance methods of every base class, but not inherited static ones.
    static IEnumerable<IMethodSymbol> InheritedMethods(INamedTypeSymbol type)
    {
        var declared = type.GetMembers().OfType<IMethodSymbol>().ToList();
        for (var current = type.BaseType; current is not null; current = current.BaseType)
        {
            var methods = current.GetMembers().OfType<IMethodSymbol>().ToArray();
            if (!IsFrameworkType(current))
            {
                foreach (var method in methods.Where(method => IsInheritable(method) && !declared.Exists(other => IsReplacedBy(method, other))))
                {
                    yield return method;
                }
            }

            declared.AddRange(methods);
        }
    }

    // Wolverine excludes 'Dispose' by name, both as a handler and as an endpoint.
    static bool IsInheritable(IMethodSymbol method) =>
        method is { DeclaredAccessibility: Accessibility.Public, MethodKind: MethodKind.Ordinary, IsStatic: false, IsGenericMethod: false } &&
        !string.Equals(method.Name, nameof(IDisposable.Dispose), StringComparison.Ordinal) &&
        !IsIgnoredMethod(method);

    // Reflection still returns a method hidden with 'new', so its route exists. A hidden handler is left out: its body may not run.
    static bool IsReplacedBy(IMethodSymbol method, IMethodSymbol other) =>
        HasSameSignature(other, method) && (other.IsOverride || EndpointFor(method) is null);

    static bool HasSameSignature(IMethodSymbol first, IMethodSymbol second) =>
        string.Equals(first.Name, second.Name, StringComparison.Ordinal) &&
        first.Parameters.Select(parameter => parameter.Type).SequenceEqual(second.Parameters.Select(parameter => parameter.Type), SymbolEqualityComparer.Default);

    static bool IsFrameworkType(INamedTypeSymbol type)
    {
        var @namespace = type.ContainingNamespace?.ToDisplayString() ?? string.Empty;
        return _frameworkNamespaces.Any(framework =>
            @namespace == framework || @namespace.StartsWith($"{framework}.", StringComparison.Ordinal));
    }
}
