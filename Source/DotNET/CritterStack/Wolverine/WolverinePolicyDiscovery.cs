// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Generation;
using Cratis.Screenplay.Generation.DotNet;
using Microsoft.CodeAnalysis;

namespace Cratis.CritterStack.Screenplay.Wolverine;

internal static partial class WolverinePolicyDiscovery
{
    static readonly Dictionary<string, (string Code, string Meaning)> _endpointPolicies = new()
    {
        [WellKnownTypes.WolverineDeduplicatedWithResponseAttribute] = (WolverineDiagnosticCodes.EndpointIdempotencyOmitted, "controls response deduplication"),
        [WellKnownTypes.WolverineAlwaysPublishResponseAttribute] = (WolverineDiagnosticCodes.AlwaysPublishResponseOmitted, "controls always-publish response semantics"),
        [WellKnownTypes.WolverineTopicAttribute] = (WolverineDiagnosticCodes.TopicRoutingOmitted, "controls topic routing")
    };

    public static IReadOnlyList<GenerationDiagnostic> Discover(
        DotNetProjectCompilation project,
        CritterStackSubjectResolver subjects,
        WolverineMiddlewareRegistrations registrations)
    {
        var diagnostics = new List<GenerationDiagnostic>();
        foreach (var type in new DotNetArtifactCatalog(project.Compilation).Types.Where(_ => IsAuthored(_, project)))
        {
            foreach (var owner in new ISymbol[] { type }.Concat(type.GetMembers().OfType<IMethodSymbol>()))
            {
                AddPolicyDiagnostics(project, subjects.SubjectForType(project, type), owner, diagnostics);
                AddMiddlewareAttributeDiagnostics(project, subjects.SubjectForType(project, type), owner, diagnostics);
            }
        }

        foreach (var registration in registrations.Unresolved)
        {
            diagnostics.Add(Unresolved(
                registration.Source,
                subjects.SubjectForType(project, registration.Owner),
                "AddMiddleware registration has a runtime filter, conditional execution, or a middleware type that cannot be resolved as authored source"));
        }

        return diagnostics;
    }

    public static SourceRange? AttributeSource(AttributeData attribute, DotNetProjectCompilation project) =>
        attribute.ApplicationSyntaxReference is { } syntax
            ? CritterStackSource.RangeForProject(syntax.GetSyntax().GetLocation(), project)
            : null;

    static void AddPolicyDiagnostics(
        DotNetProjectCompilation project,
        SubjectId subject,
        ISymbol owner,
        List<GenerationDiagnostic> diagnostics)
    {
        foreach (var attribute in owner.GetAttributes())
        {
            if (attribute.AttributeClass is not { } type ||
                !_endpointPolicies.TryGetValue(DotNetSubjectIds.MetadataName(type), out var policy))
            {
                continue;
            }

            diagnostics.Add(new()
            {
                Code = policy.Code,
                Severity = GenerationDiagnosticSeverity.Warning,
                Outcome = GenerationDiagnosticOutcome.Unsupported,
                Message = $"Wolverine policy '{type.Name}' {policy.Meaning}; this behavior is not represented",
                Source = AttributeSource(attribute, project),
                Subject = subject
            });
        }
    }

    static void AddMiddlewareAttributeDiagnostics(
        DotNetProjectCompilation project,
        SubjectId subject,
        ISymbol owner,
        List<GenerationDiagnostic> diagnostics)
    {
        foreach (var (attribute, declaredOn) in MiddlewareAttributes(owner))
        {
            // An authored declaring symbol is visited itself, so only report what nothing else will.
            var declaredHere = SymbolEqualityComparer.Default.Equals(declaredOn, owner);
            if ((declaredHere || !IsAuthored(declaredOn as INamedTypeSymbol ?? declaredOn.ContainingType, project)) &&
                !HasResolvedMiddlewareTypes(attribute, project))
            {
                diagnostics.Add(Unresolved(
                    declaredHere ? AttributeSource(attribute, project) : null,
                    subject,
                    "Middleware attribute scope or type cannot be resolved as authored source"));
            }
        }
    }

    static GenerationDiagnostic Unresolved(SourceRange? source, SubjectId subject, string reason) => new()
    {
        Code = WolverineDiagnosticCodes.HandlerDiscoveryConfigurationUnresolved,
        Severity = GenerationDiagnosticSeverity.Warning,
        Outcome = GenerationDiagnosticOutcome.Unknown,
        Message = $"Wolverine middleware was not applied because {reason}",
        Source = source,
        Subject = subject
    };

    static bool IsMiddlewareType(INamedTypeSymbol type, DotNetProjectCompilation project) =>
        !type.IsUnboundGenericType && IsAuthored(type, project);

    static bool IsAuthored(INamedTypeSymbol type, DotNetProjectCompilation project) =>
        type.DeclaringSyntaxReferences.Any(_ => project.AuthoredSyntaxTrees.Contains(_.SyntaxTree) && !DotNetGeneratedSource.IsGenerated(_.SyntaxTree));
}

sealed record WolverineMiddlewareApplication(INamedTypeSymbol Type, SourceRange? Source, bool MatchByMessageType = false, bool IsRegistered = false);
