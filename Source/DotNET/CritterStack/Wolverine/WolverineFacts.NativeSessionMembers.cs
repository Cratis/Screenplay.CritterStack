// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Generation.DotNet;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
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
            UsesThisAsValue(declaration.Declaration, declaration.SemanticModel) ||
            AuthoredMemberReferences(declaration.Declaration, declaration.SemanticModel, hierarchy).Any(target =>
                target is not IMethodSymbol { IsStatic: true } helper || hasStaticSession && CanAccessStaticSession(helper, project, hierarchy)));
    }

    static IEnumerable<INamedTypeSymbol> SessionMemberHierarchy(INamedTypeSymbol type)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            yield return current;
        }
    }

    static bool UsesThisAsValue(MethodDeclarationSyntax declaration, SemanticModel model) =>
        declaration.DescendantNodes().OfType<ThisExpressionSyntax>().Any(receiver =>
            !IsPlainReceiver(receiver) && !IsUnderNameof(receiver, model));

    static bool IsPlainReceiver(ExpressionSyntax expression) => expression.Parent switch
    {
        MemberAccessExpressionSyntax access => access.Expression == expression,
        ConditionalAccessExpressionSyntax access => access.Expression == expression,
        ElementAccessExpressionSyntax access => access.Expression == expression,
        ParenthesizedExpressionSyntax parenthesized => IsPlainReceiver(parenthesized),
        PostfixUnaryExpressionSyntax unary when unary.IsKind(SyntaxKind.SuppressNullableWarningExpression) => IsPlainReceiver(unary),
        _ => false
    };

    static IEnumerable<ISymbol> AuthoredMemberReferences(
        MethodDeclarationSyntax declaration,
        SemanticModel model,
        INamedTypeSymbol[] hierarchy) =>
        declaration.DescendantNodes().OfType<ExpressionSyntax>()
            .Where(expression => expression is SimpleNameSyntax or ElementAccessExpressionSyntax or ElementBindingExpressionSyntax)
            .Select(expression => (Expression: expression, Symbol: model.GetSymbolInfo(expression).Symbol))
            .Where(reference => reference.Symbol is { } member && IsAuthoredMember(member, hierarchy) &&
                !IsUnderNameof(reference.Expression, model) && IsUnfollowedMemberUse(member, reference.Expression, model))
            .Select(reference => reference.Symbol!);

    static bool IsAuthoredMember(ISymbol member, INamedTypeSymbol[] hierarchy) => member.ContainingType is { } containingType &&
        hierarchy.Any(type => SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, containingType.OriginalDefinition)) &&
        member.DeclaringSyntaxReferences.Any(reference => !DotNetGeneratedSource.IsGenerated(reference.SyntaxTree));

    static bool IsUnfollowedMemberUse(ISymbol member, ExpressionSyntax expression, SemanticModel model) => member switch
    {
        IMethodSymbol method => method.MethodKind == MethodKind.Ordinary,
        IPropertySymbol property => HasAccessorBody(property) || IsDelegateRead(property.Type, MemberExpression(expression), model),
        IFieldSymbol field => IsDelegateRead(field.Type, MemberExpression(expression), model),
        _ => false
    };

    static bool HasAccessorBody(IPropertySymbol property) => property.DeclaringSyntaxReferences.Any(reference => reference.GetSyntax() switch
    {
        PropertyDeclarationSyntax { ExpressionBody: not null } or IndexerDeclarationSyntax { ExpressionBody: not null } => true,
        BasePropertyDeclarationSyntax declaration => declaration.AccessorList?.Accessors.Any(accessor =>
            accessor.Body is not null || accessor.ExpressionBody is not null) == true,
        _ => false
    });

    static ExpressionSyntax MemberExpression(ExpressionSyntax expression) => expression.Parent switch
    {
        MemberAccessExpressionSyntax access when access.Name == expression => access,
        MemberBindingExpressionSyntax binding when binding.Name == expression => binding,
        _ => expression
    };

    static bool IsDelegateRead(ITypeSymbol type, ExpressionSyntax expression, SemanticModel model) =>
        type.TypeKind == TypeKind.Delegate && !IsDelegateAssignmentTarget(expression) && !IsNullCheck(expression, model);

    static bool IsDelegateAssignmentTarget(ExpressionSyntax expression) =>
        expression.Parent is AssignmentExpressionSyntax assignment && assignment.Left == expression && assignment.IsKind(SyntaxKind.SimpleAssignmentExpression);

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
        return sessionParameters.Count > 0 && declaration.Members.Where(member => CanCapturePrimaryParameter(member, model))
            .SelectMany(member => member.DescendantNodes().OfType<IdentifierNameSyntax>())
            .Any(name => model.GetSymbolInfo(name).Symbol is IParameterSymbol parameter && sessionParameters.Contains(parameter));
    }

    static bool CanCapturePrimaryParameter(MemberDeclarationSyntax member, SemanticModel model) =>
        member is MethodDeclarationSyntax or BasePropertyDeclarationSyntax or ConstructorDeclarationSyntax ||
        member is FieldDeclarationSyntax field && field.Declaration.Variables.Any(variable =>
            model.GetDeclaredSymbol(variable) is IFieldSymbol { Type.TypeKind: TypeKind.Delegate });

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
