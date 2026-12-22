// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Generation.DotNet;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Cratis.CritterStack.Screenplay.Wolverine;

internal static partial class WolverineFacts
{
    static bool HasUnfollowedSessionMember(IMethodSymbol method, DotNetProjectCompilation project)
    {
        INamedTypeSymbol[] hierarchy = [.. SessionMemberHierarchy(method.ContainingType)];
        var hasInstanceSession = hierarchy.Any(type => HasInstanceSession(type, project));
        var hasStaticSession = hierarchy.Any(type => type.GetMembers().Any(member => member.IsStatic && IsSessionStorage(member)));
        return (hasInstanceSession || hasStaticSession) && WolverineMethodSyntax.Declarations(method, project).Any(declaration =>
            AuthoredMemberReferences(declaration.Declaration, declaration.SemanticModel, hierarchy).Any(target =>
                target.IsStatic ? hasStaticSession && CanAccessStaticSession(target, project, hierarchy) : hasInstanceSession || hasStaticSession));
    }

    static IEnumerable<INamedTypeSymbol> SessionMemberHierarchy(INamedTypeSymbol type)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            yield return current;
        }
    }

    static IEnumerable<IMethodSymbol> AuthoredMemberReferences(
        MethodDeclarationSyntax declaration,
        SemanticModel model,
        INamedTypeSymbol[] hierarchy) =>
        declaration.DescendantNodes().OfType<SimpleNameSyntax>()
            .Where(name => !IsUnderNameof(name, model))
            .Select(name => model.GetSymbolInfo(name).Symbol)
            .OfType<IMethodSymbol>()
            .Where(method => IsAuthoredMember(method, hierarchy));

    static bool IsAuthoredMember(IMethodSymbol method, INamedTypeSymbol[] hierarchy) =>
        method.MethodKind == MethodKind.Ordinary &&
        hierarchy.Any(type => SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, method.ContainingType.OriginalDefinition)) &&
        method.DeclaringSyntaxReferences.Any(reference => !DotNetGeneratedSource.IsGenerated(reference.SyntaxTree));

    static bool HasInstanceSession(INamedTypeSymbol type, DotNetProjectCompilation project) =>
        type.GetMembers().Any(member => !member.IsStatic && IsSessionStorage(member)) ||
        type.DeclaringSyntaxReferences.Any(reference => reference.GetSyntax() is TypeDeclarationSyntax { ParameterList: { } parameters } declaration &&
            CapturesPrimarySession(type, declaration, parameters, project));

    static bool IsSessionStorage(ISymbol member) => member switch
    {
        IFieldSymbol field => IsSessionContract(field.Type),
        IPropertySymbol property => IsSessionContract(property.Type),
        _ => false
    };

    static bool CapturesPrimarySession(
        INamedTypeSymbol type,
        TypeDeclarationSyntax declaration,
        ParameterListSyntax parameters,
        DotNetProjectCompilation project)
    {
        if (!project.Compilation.ContainsSyntaxTree(declaration.SyntaxTree))
        {
            // We cannot prove whether a primary session parameter in a referenced base type was captured.
            return type.InstanceConstructors.SelectMany(constructor => constructor.Parameters).Any(parameter =>
                IsSessionContract(parameter.Type) && parameter.Locations.Any(location =>
                    location.SourceTree == declaration.SyntaxTree && parameters.Span.Contains(location.SourceSpan)));
        }

        var model = project.Compilation.GetSemanticModel(declaration.SyntaxTree);
        var sessionParameters = parameters.Parameters.Select(parameter => model.GetDeclaredSymbol(parameter)).OfType<IParameterSymbol>()
            .Where(parameter => IsSessionContract(parameter.Type)).ToHashSet(SymbolEqualityComparer.Default);
        return sessionParameters.Count > 0 && declaration.Members.Where(CanCapturePrimaryParameter)
            .SelectMany(member => member.DescendantNodes().OfType<IdentifierNameSyntax>())
            .Any(name => model.GetSymbolInfo(name).Symbol is IParameterSymbol parameter && sessionParameters.Contains(parameter));
    }

    static bool CanCapturePrimaryParameter(MemberDeclarationSyntax member) =>
        member is MethodDeclarationSyntax or BasePropertyDeclarationSyntax or ConstructorDeclarationSyntax;

    // A static helper cannot access instance injection. On a type with static storage, only a helper
    // with no session references or calls to other authored members is proved not to use that storage.
    static bool CanAccessStaticSession(IMethodSymbol method, DotNetProjectCompilation project, INamedTypeSymbol[] hierarchy)
    {
        var declarations = WolverineMethodSyntax.Declarations(method, project).ToArray();
        return declarations.Length == 0 || declarations.Any(declaration =>
            AuthoredMemberReferences(declaration.Declaration, declaration.SemanticModel, hierarchy).Any() ||
            declaration.Declaration.DescendantNodes().OfType<SimpleNameSyntax>().Any(name =>
                declaration.SemanticModel.GetSymbolInfo(name).Symbol is { IsStatic: true } member && IsSessionStorage(member)));
    }
}
