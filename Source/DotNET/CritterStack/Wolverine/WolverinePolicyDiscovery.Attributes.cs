// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Generation.DotNet;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Cratis.CritterStack.Screenplay.Wolverine;

internal static partial class WolverinePolicyDiscovery
{
    static IEnumerable<(AttributeData Attribute, ISymbol DeclaredOn)> HandlerMiddlewareAttributes(IMethodSymbol handler) =>
        MessageTypeMiddlewareAttributes(handler)
            .Concat(MiddlewareAttributes(handler.ContainingType))
            .Concat(MiddlewareAttributes(handler));

    // A handler chain also reads the attributes of its message type; an HTTP chain does not read its request type's.
    static IEnumerable<(AttributeData Attribute, ISymbol DeclaredOn)> MessageTypeMiddlewareAttributes(IMethodSymbol handler) =>
        !WolverineFacts.IsHttpEndpoint(handler) && handler.Parameters is [var message, ..]
            ? MiddlewareAttributes(MessageTypeOf(message.Type))
            : [];

    // Wolverine reads these with GetCustomAttributes, which includes derived attributes, base classes and overridden methods.
    static IEnumerable<(AttributeData Attribute, ISymbol DeclaredOn)> MiddlewareAttributes(ISymbol owner)
    {
        var seen = new HashSet<INamedTypeSymbol>(SymbolEqualityComparer.Default);
        for (var current = owner; current is not null; current = Inherited(current))
        {
            var declaredHere = SymbolEqualityComparer.Default.Equals(current, owner);
            foreach (var attribute in current.GetAttributes())
            {
                if (attribute.AttributeClass is { } type && IsVisibleMiddlewareAttribute(type, declaredHere) &&
                    (seen.Add(type) || AllowsMultiple(type)))
                {
                    yield return (attribute, current);
                }
            }
        }
    }

    static bool IsVisibleMiddlewareAttribute(INamedTypeSymbol type, bool declaredHere) =>
        DotNetSymbols.IsOrInheritsFrom(type, WellKnownTypes.WolverineMiddlewareAttribute) &&
        (declaredHere || WolverineFacts.IsInheritedAttribute(type));

    static ISymbol? Inherited(ISymbol symbol) => symbol switch
    {
        INamedTypeSymbol type => type.BaseType,
        IMethodSymbol method => method.OverriddenMethod,
        _ => null
    };

    static bool AllowsMultiple(INamedTypeSymbol type)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            if (current.GetAttributes().FirstOrDefault(_ => _.AttributeClass?.ToDisplayString() == "System.AttributeUsageAttribute") is { } usage)
            {
                return usage.NamedArguments.Any(_ => _.Key == nameof(AttributeUsageAttribute.AllowMultiple) && _.Value.Value is true);
            }
        }

        return false;
    }

    static IEnumerable<object?> MiddlewareValues(AttributeData attribute, DotNetProjectCompilation project) =>
        DotNetSubjectIds.MetadataName(attribute.AttributeClass!) == WellKnownTypes.WolverineMiddlewareAttribute
            ? attribute.ConstructorArguments.SelectMany(ValuesOf).Select(_ => _.Value)
            : DerivedMiddlewareValues(attribute, project);

    static IEnumerable<TypedConstant> ValuesOf(TypedConstant value)
    {
        if (value.Kind != TypedConstantKind.Array)
        {
            return [value];
        }

        return value.IsNull ? [] : value.Values;
    }

    // A derived attribute is readable only when a parameterless constructor passes typeof literals straight to the base.
    static IEnumerable<object?> DerivedMiddlewareValues(AttributeData attribute, DotNetProjectCompilation project)
    {
        if (!IsPlainDerivedAttribute(attribute.AttributeClass!, project) ||
            attribute.AttributeConstructor is not { Parameters.Length: 0, DeclaringSyntaxReferences: [var reference] })
        {
            return [];
        }

        var syntax = reference.GetSyntax();
        var arguments = syntax switch
        {
            ConstructorDeclarationSyntax { Body.Statements.Count: 0, Initializer: { } initializer }
                when initializer.IsKind(SyntaxKind.BaseConstructorInitializer) => initializer.ArgumentList.Arguments,
            TypeDeclarationSyntax { BaseList.Types: [PrimaryConstructorBaseTypeSyntax primary, ..] } => primary.ArgumentList.Arguments,
            _ => default
        };
        var model = project.Compilation.GetSemanticModel(syntax.SyntaxTree);
        return [.. arguments.Select(_ => _.Expression is TypeOfExpressionSyntax typeOf ? model.GetTypeInfo(typeOf.Type).Type : null)];
    }

    static bool IsPlainDerivedAttribute(INamedTypeSymbol type, DotNetProjectCompilation project) =>
        type.BaseType is { } baseType && DotNetSubjectIds.MetadataName(baseType) == WellKnownTypes.WolverineMiddlewareAttribute &&
        IsAuthored(type, project) && type.GetMembers("Modify").Length == 0;

    static IEnumerable<INamedTypeSymbol> MiddlewareTypes(AttributeData attribute, DotNetProjectCompilation project) =>
        MiddlewareValues(attribute, project).OfType<INamedTypeSymbol>();

    static bool HasResolvedMiddlewareTypes(AttributeData attribute, DotNetProjectCompilation project)
    {
        var values = MiddlewareValues(attribute, project).ToArray();
        var scoping = attribute.NamedArguments.FirstOrDefault(_ => _.Key == "Scoping").Value.Value;
        return scoping is null or 0 or 1 or 2 or 3 && values.Length > 0 &&
            values.All(_ => _ is INamedTypeSymbol type && IsMiddlewareType(type, project));
    }
}
