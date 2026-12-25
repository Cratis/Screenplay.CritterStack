// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Generation.DotNet;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Cratis.CritterStack.Screenplay.Wolverine;

internal static partial class WolverinePolicyDiscovery
{
    public static IReadOnlyList<WolverineMiddlewareApplication> MiddlewareFor(
        IMethodSymbol handler,
        DotNetProjectCompilation project,
        WolverineMiddlewareRegistrations registrations,
        bool isHttpEndpoint)
    {
        var applications = new List<WolverineMiddlewareApplication>();
        foreach (var (attribute, _) in HandlerMiddlewareAttributes(handler))
        {
            if (AppliesTo(attribute, isHttpEndpoint) && HasResolvedMiddlewareTypes(attribute, project))
            {
                applications.AddRange(MiddlewareTypes(attribute, project).Where(_ => IsAuthored(_, project))
                    .Select(_ => new WolverineMiddlewareApplication(_, AttributeSource(attribute, project))));
            }
        }

        applications.AddRange(registrations.ApplicationsFor(isHttpEndpoint, scope => HandlesMessagesOf(handler, scope, project)));
        return applications;
    }

    // MiddlewareFor drops unresolved middleware, which may still run on an entry point unless it is limited to other chains.
    public static bool HasUnresolvedMiddleware(
        IMethodSymbol handler,
        DotNetProjectCompilation project,
        WolverineMiddlewareRegistrations registrations,
        bool isHttpEndpoint) =>
        registrations.HasUnresolvedFor(isHttpEndpoint, scope => HandlesMessagesOf(handler, scope, project)) ||
        HandlerMiddlewareAttributes(handler)
            .Any(_ => AppliesTo(_.Attribute, isHttpEndpoint) && !HasResolvedMiddlewareTypes(_.Attribute, project));

    // A policy matches the chain's input type by assignability.
    public static bool HandlesMessagesOf(IMethodSymbol handler, ITypeSymbol messageType, DotNetProjectCompilation project)
    {
        if (WolverineFacts.InputTypeOf(handler, project) is not { } inputType || project.Compilation is not CSharpCompilation compilation)
        {
            return false;
        }

        var conversion = compilation.ClassifyConversion(inputType, messageType);
        return conversion.IsIdentity || (conversion.IsImplicit && (conversion.IsReference || conversion.IsBoxing));
    }

    public static ITypeSymbol MessageTypeOf(ITypeSymbol parameterType) =>
        parameterType is INamedTypeSymbol { TypeArguments: [var message, ..] } wrapper &&
        DotNetSymbols.HasAttributeAssignableTo(wrapper.OriginalDefinition, WellKnownTypes.WolverineMessageWrapperAttribute)
            ? message
            : parameterType;

    public static bool AppliesTo(AttributeData attribute, bool isHttpEndpoint)
    {
        var namedScoping = attribute.NamedArguments.FirstOrDefault(_ => _.Key == "Scoping");
        var scoping = namedScoping.Key is not null
            ? namedScoping.Value
            : attribute.ConstructorArguments.FirstOrDefault(IsMiddlewareScoping);
        return scoping.Value switch
        {
            null or 0 => true,
            1 => !isHttpEndpoint,
            2 => isHttpEndpoint,
            3 => false,
            _ => false
        };
    }

    public static WolverineMiddlewareRegistrations DiscoverRegistrations(DotNetProjectCompilation project) =>
        new(Registrations(project));

    static bool IsMiddlewareScoping(TypedConstant value) =>
        value.Type is INamedTypeSymbol type && DotNetSubjectIds.MetadataName(type) == WellKnownTypes.WolverineMiddlewareScoping;

    static IEnumerable<WolverineMiddlewareRegistration> Registrations(DotNetProjectCompilation project)
    {
        foreach (var tree in project.AuthoredSyntaxTrees.Where(_ => !DotNetGeneratedSource.IsGenerated(_)).OrderBy(_ => _.FilePath, StringComparer.Ordinal))
        {
            var model = project.Compilation.GetSemanticModel(tree);
            foreach (var invocation in tree.GetRoot().DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                if (RegistrationFrom(invocation, model, project) is { } registration)
                {
                    yield return registration;
                }
            }
        }
    }

    static WolverineMiddlewareRegistration? RegistrationFrom(
        InvocationExpressionSyntax invocation,
        SemanticModel model,
        DotNetProjectCompilation project)
    {
        if (model.GetSymbolInfo(invocation).Symbol is not IMethodSymbol method)
        {
            return null;
        }

        if (!IsMiddlewareRegistration(method, project, out var isHttpEndpoint, out var messageScope, out var byMessageType))
        {
            return null;
        }

        if (model.GetEnclosingSymbol(invocation.SpanStart)?.ContainingType is not { } owner)
        {
            return null;
        }

        var type = MiddlewareType(invocation, method, model);
        var hasUnknownScope = messageScope is not null && HasTypeParameter(messageScope);
        return new(
            type,
            owner,
            isHttpEndpoint,
            !hasUnknownScope && IsResolvedMiddleware(type, invocation, model, project),
            CritterStackSource.RangeForProject(invocation.GetLocation(), project),
            messageScope is not null,

            // An open message type is unknown, but it still needs an input type to match.
            hasUnknownScope ? project.Compilation.ObjectType : messageScope,
            byMessageType);
    }

    static bool IsResolvedMiddleware(
        INamedTypeSymbol? type,
        InvocationExpressionSyntax invocation,
        SemanticModel model,
        DotNetProjectCompilation project) =>
        type is not null && IsMiddlewareType(type, project) &&
        !HasRuntimeFilter(invocation, model) && !IsConditional(invocation);

    static bool IsMiddlewareRegistration(
        IMethodSymbol method,
        DotNetProjectCompilation project,
        out bool isHttpEndpoint,
        out ITypeSymbol? messageScope,
        out bool byMessageType)
    {
        var declaringType = DotNetSubjectIds.MetadataName(method.ContainingType.OriginalDefinition);
        isHttpEndpoint = declaringType == WellKnownTypes.WolverineHttpOptions;
        messageScope = declaringType == WellKnownTypes.WolverineMessageTypePolicies ? method.ContainingType.TypeArguments[0] : null;
        byMessageType = isHttpEndpoint && method.Name == "AddMiddlewareByMessageType";
        if (method.Name != "AddMiddleware" && !byMessageType)
        {
            return false;
        }

        var policies = project.Compilation.GetTypeByMetadataName(WellKnownTypes.WolverineOptions)?.GetMembers("Policies")
            .OfType<IPropertySymbol>().FirstOrDefault()?.Type;
        return isHttpEndpoint || messageScope is not null || SymbolEqualityComparer.Default.Equals(method.ContainingType, policies);
    }

    static bool HasTypeParameter(ITypeSymbol type) => type switch
    {
        ITypeParameterSymbol => true,
        IArrayTypeSymbol array => HasTypeParameter(array.ElementType),
        INamedTypeSymbol named => named.TypeArguments.Any(HasTypeParameter),
        _ => false
    };

    static INamedTypeSymbol? MiddlewareType(InvocationExpressionSyntax invocation, IMethodSymbol method, SemanticModel model)
    {
        if (method.TypeArguments is [INamedTypeSymbol genericType])
        {
            return genericType;
        }

        return model.GetOperation(invocation) is IInvocationOperation operation
            ? operation.Arguments.Where(_ => _.Parameter?.Name == "middlewareType")
                .Select(_ => _.Value).OfType<ITypeOfOperation>().Select(_ => _.TypeOperand).OfType<INamedTypeSymbol>().SingleOrDefault()
            : null;
    }

    static bool HasRuntimeFilter(InvocationExpressionSyntax invocation, SemanticModel model) =>
        model.GetOperation(invocation) is not IInvocationOperation operation || operation.Arguments.Any(_ =>
            _.Parameter?.Name == "filter" && (!_.Value.ConstantValue.HasValue || _.Value.ConstantValue.Value is not null));

    static bool IsConditional(InvocationExpressionSyntax invocation) => invocation.Ancestors().Any(_ => _ is
        IfStatementSyntax or ConditionalExpressionSyntax or ConditionalAccessExpressionSyntax or SwitchStatementSyntax or SwitchExpressionSyntax or
        ForStatementSyntax or ForEachStatementSyntax or ForEachVariableStatementSyntax or WhileStatementSyntax or DoStatementSyntax or CatchClauseSyntax);
}
