// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Generation.DotNet;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Cratis.CritterStack.Screenplay.Wolverine;

static class WolverineTransactionPolicy
{
    public static bool Saves(IMethodSymbol method, DotNetProjectCompilation project) =>
        !HasTransactionOverride(method) && !HasOtherPersistenceProvider(project) && HasRegistration(project);

    static bool IsExactType(ITypeSymbol type, string metadataName, DotNetProjectCompilation project) =>
        project.Compilation.GetTypeByMetadataName(metadataName) is { } expected &&
        SymbolEqualityComparer.Default.Equals(type, expected) && !expected.Locations.Any(location => location.IsInSource);

    static bool HasRegistration(DotNetProjectCompilation project)
    {
        var registrations = project.AuthoredSyntaxTrees.Where(tree => !DotNetGeneratedSource.IsGenerated(tree))
            .SelectMany(tree => Invocations(tree, project)).ToArray();
        var setups = registrations.Where(call => IsHostSetup(call, project)).ToArray();
        var policies = registrations.Where(call => IsTransactionPolicy(call.TargetMethod, project)).ToArray();
        return setups is [var setup] && policies is [var policy] &&
            setup.Syntax is InvocationExpressionSyntax syntax && IsUnconditionalSetup(syntax) &&
            setup.Arguments.Select(argument => OptionsLambda(argument.Value, project)).OfType<IAnonymousFunctionOperation>().ToArray() is [var options] &&
            IsDirectCall(policy, options) && !ReassignsOptions(options) &&
            policy.Instance is IPropertyReferenceOperation { Instance: IParameterReferenceOperation receiver } property &&
            string.Equals(property.Property.Name, "Policies", StringComparison.Ordinal) &&
            IsExactType(property.Property.ContainingType, WellKnownTypes.WolverineOptions, project) &&
            SymbolEqualityComparer.Default.Equals(receiver.Parameter, options.Symbol.Parameters[0]);
    }

    static IEnumerable<IInvocationOperation> Invocations(SyntaxTree tree, DotNetProjectCompilation project)
    {
        var model = project.Compilation.GetSemanticModel(tree);
        return tree.GetRoot().DescendantNodes().OfType<InvocationExpressionSyntax>()
            .Select(syntax => model.GetOperation(syntax)).OfType<IInvocationOperation>();
    }

    static bool IsHostSetup(IInvocationOperation call, DotNetProjectCompilation project) =>
        call.TargetMethod.Name == "UseWolverine" &&
        IsExactType((call.TargetMethod.ReducedFrom ?? call.TargetMethod).ContainingType, WellKnownTypes.WolverineHostBuilderExtensions, project);

    static IAnonymousFunctionOperation? OptionsLambda(IOperation operation, DotNetProjectCompilation project) => operation switch
    {
        IDelegateCreationOperation { Target: IAnonymousFunctionOperation lambda } when lambda.Syntax is LambdaExpressionSyntax &&
            lambda.Symbol.Parameters is [var parameter] && IsExactType(parameter.Type, WellKnownTypes.WolverineOptions, project) => lambda,
        _ => null
    };

    static bool IsTransactionPolicy(IMethodSymbol method, DotNetProjectCompilation project) =>
        method.Name == "AutoApplyTransactions" && IsExactType(method.ContainingType, WellKnownTypes.WolverinePolicies, project) &&
        (method.Parameters is [] || (method.Parameters is [var parameter] &&
            IsExactType(parameter.Type, WellKnownTypes.WolverineIdempotencyStyle, project)));

    static bool ReassignsOptions(IAnonymousFunctionOperation options) => options.Body.Descendants().OfType<IParameterReferenceOperation>()
        .Any(reference => SymbolEqualityComparer.Default.Equals(reference.Parameter, options.Symbol.Parameters[0]) &&
            ParentsOf(reference).Any(parent => parent switch
            {
                IAssignmentOperation assignment => assignment.Target.Syntax.Span.Contains(reference.Syntax.Span),
                IArgumentOperation { Syntax: ArgumentSyntax argument } => argument.RefKindKeyword.IsKind(SyntaxKind.RefKeyword) ||
                    argument.RefKindKeyword.IsKind(SyntaxKind.OutKeyword),
                _ => false
            }));

    static IEnumerable<IOperation> ParentsOf(IOperation operation)
    {
        for (var parent = operation.Parent; parent is not null; parent = parent.Parent)
        {
            yield return parent;
        }
    }

    static bool IsDirectCall(IInvocationOperation call, IAnonymousFunctionOperation options) =>
        options.Syntax is LambdaExpressionSyntax lambda && (lambda.Body == call.Syntax ||
            (call.Syntax.Parent is ExpressionStatementSyntax statement && statement.Parent == lambda.Body &&
             lambda.Body is BlockSyntax block && !block.Statements.TakeWhile(item => item != statement).Any(HasTransfer)));

    static bool IsUnconditionalSetup(InvocationExpressionSyntax syntax)
    {
        foreach (var node in syntax.Ancestors())
        {
            switch (node)
            {
                case StatementSyntax statement:
                    return statement is ExpressionStatementSyntax or LocalDeclarationStatementSyntax or ReturnStatementSyntax &&
                        IsUnconditionalSetupStatement(statement);
                case ArrowExpressionClauseSyntax arrow:
                    return arrow.Parent is BaseMethodDeclarationSyntax;
                case AnonymousFunctionExpressionSyntax or ConditionalExpressionSyntax or ConditionalAccessExpressionSyntax or SwitchExpressionSyntax:
                    return false;
                case BinaryExpressionSyntax binary when binary.Kind() is SyntaxKind.LogicalAndExpression or SyntaxKind.LogicalOrExpression or SyntaxKind.CoalesceExpression:
                    return false;
                case AssignmentExpressionSyntax assignment when assignment.IsKind(SyntaxKind.CoalesceAssignmentExpression):
                    return false;
            }
        }

        return false;
    }

    static bool IsUnconditionalSetupStatement(StatementSyntax statement) => statement.Parent switch
    {
        GlobalStatementSyntax global => global.Parent is CompilationUnitSyntax root &&
            !root.Members.OfType<GlobalStatementSyntax>().TakeWhile(item => item != global).Any(HasTransfer),
        BlockSyntax block when block.Parent is BaseMethodDeclarationSyntax =>
            !block.Statements.TakeWhile(item => item != statement).Any(HasTransfer),
        _ => false
    };

    static bool HasTransfer(SyntaxNode node) => node.DescendantNodesAndSelf(descendIntoChildren: child =>
        child is not AnonymousFunctionExpressionSyntax and not LocalFunctionStatementSyntax).Any(child =>
        child is ReturnStatementSyntax or ThrowStatementSyntax or ThrowExpressionSyntax or GotoStatementSyntax);

    static bool HasTransactionOverride(IMethodSymbol method)
    {
        for (var current = method; current is not null; current = current.OverriddenMethod)
        {
            if (current.GetAttributes().Any(IsTransactionAttribute))
            {
                return true;
            }
        }

        for (var type = method.ContainingType; type is not null; type = type.BaseType)
        {
            if (type.GetAttributes().Any(IsTransactionAttribute))
            {
                return true;
            }
        }

        return false;
    }

    static bool IsTransactionAttribute(AttributeData attribute) => attribute.AttributeClass is { } type &&
        (DotNetSymbols.IsOrInheritsFrom(type, WellKnownTypes.WolverineTransactionalAttribute) ||
         DotNetSymbols.IsOrInheritsFrom(type, WellKnownTypes.WolverineNonTransactionalAttribute));

    static bool HasOtherPersistenceProvider(DotNetProjectCompilation project) =>
        project.Compilation.SourceModule.ReferencedAssemblySymbols.Any(IsOtherProviderAssembly) || HasProvider(project.Compilation.Assembly.GlobalNamespace);

    static bool IsOtherProviderAssembly(IAssemblySymbol assembly) => assembly.Name switch
    {
        "Wolverine.EntityFrameworkCore" or "Wolverine.RavenDb" or "Wolverine.MongoDb" or "Wolverine.SqlServer" or "Wolverine.Postgresql" => true,
        "Wolverine" or "Wolverine.Marten" => false,
        _ => assembly.Modules.Any(module => module.ReferencedAssemblySymbols.Any(reference => reference.Name == "Wolverine")) &&
            HasProvider(assembly.GlobalNamespace)
    };

    static bool HasProvider(INamespaceSymbol @namespace) => @namespace.GetTypeMembers().Any(HasProviderType) ||
        @namespace.GetNamespaceMembers().Any(HasProvider);

    static bool HasProviderType(INamedTypeSymbol type) => type.AllInterfaces.Any(contract =>
        DotNetSubjectIds.MetadataName(contract) == WellKnownTypes.WolverinePersistenceFrameProvider) ||
        type.GetTypeMembers().Any(HasProviderType);
}
