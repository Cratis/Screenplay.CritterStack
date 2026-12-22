// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Generation;
using Cratis.Screenplay.Generation.DotNet;
using Microsoft.CodeAnalysis;

namespace Cratis.CritterStack.Screenplay.Wolverine;

internal static partial class WolverineFacts
{
    static readonly string[] _frameworkNamespaces = ["System", "Microsoft", "Wolverine", "Marten", "JasperFx"];

    // Wolverine runs inherited methods, but only declared members are discovered. Say so instead of adding to the model.
    static void AddInheritedHandlerDiagnostics(WolverineFactScope scope, WolverineHandlerDiscoveryPolicy policy)
    {
        var project = scope.Project;
        foreach (var type in new DotNetArtifactCatalog(project.Compilation).Types
                     .Where(type => type is { TypeKind: TypeKind.Class, IsAbstract: false, IsStatic: false, IsGenericType: false })
                     .OrderBy(DotNetSubjectIds.MetadataName, StringComparer.Ordinal))
        {
            var isSaga = WolverineSagaFacts.IsAdmissibleType(type, project, policy);
            if (!isSaga && !IsCandidateType(type, project))
            {
                continue;
            }

            var inherited = InheritedMethods(type)
                .Where(method => isSaga ? WolverineSagaRoles.IsRoleName(method.Name) && method.Parameters.Length > 0 : IsEntryPoint(type, method, project, policy))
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

    static bool IsEntryPoint(INamedTypeSymbol type, IMethodSymbol method, DotNetProjectCompilation project, WolverineHandlerDiscoveryPolicy policy) =>
        EndpointFor(method) is not null ||
        (IsHandler(type, method, policy) &&
         RequestParameter(method, project) is { } request &&
         MessageElementType(request.Type) is { } requestType &&
         !WolverineSagaTypes.IsSagaState(requestType, project));

    // Reflection finds public instance methods of every base class, but not inherited static ones.
    static IEnumerable<IMethodSymbol> InheritedMethods(INamedTypeSymbol type)
    {
        var declared = type.GetMembers().OfType<IMethodSymbol>().ToList();
        for (var current = type.BaseType; current is not null; current = current.BaseType)
        {
            var methods = current.GetMembers().OfType<IMethodSymbol>().ToArray();
            if (!IsFrameworkType(current))
            {
                foreach (var method in methods.Where(method => IsInheritable(method) && !declared.Exists(other => HasSameSignature(other, method))))
                {
                    yield return method;
                }
            }

            declared.AddRange(methods);
        }
    }

    static bool IsInheritable(IMethodSymbol method) =>
        method is { DeclaredAccessibility: Accessibility.Public, MethodKind: MethodKind.Ordinary, IsStatic: false, IsGenericMethod: false } &&
        !IsIgnored(method);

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
