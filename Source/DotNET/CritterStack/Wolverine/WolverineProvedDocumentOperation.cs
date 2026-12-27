// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Generation.DotNet;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.Text;

namespace Cratis.CritterStack.Screenplay.Wolverine;

internal static partial class WolverineFacts
{
    /// <summary>The one document operation proved for every return of an entry point.</summary>
    /// <param name="Slot">The operation's position among the returned values.</param>
    /// <param name="Operation">The exact MartenOps factory name and authored document type.</param>
    /// <param name="Tree">The entry point's syntax tree.</param>
    /// <param name="Calls">The spans of the factory calls returned by the entry point.</param>
    sealed record WolverineProvedDocumentOperation(int Slot, WolverineMartenOperation Operation, SyntaxTree Tree, IReadOnlySet<TextSpan> Calls)
    {
        /// <summary>Proves that every return carries the same supported document operation.</summary>
        /// <param name="method">The entry point.</param>
        /// <param name="project">The project compilation.</param>
        /// <returns>The proved operation, if any.</returns>
        public static WolverineProvedDocumentOperation? Discover(IMethodSymbol method, DotNetProjectCompilation project)
        {
            var slots = WolverineReturnTypes.CreatedValues(method).Select((type, slot) => (Type: type, Slot: slot))
                .Where(value => IsOperationResult(value.Type)).ToArray();
            if (slots is not [var value] || !IsMartenOperation(value.Type) || IsPartialIntegrationMethod(method) ||
                WolverineMethodSyntax.Declarations(method, project).ToArray() is not [var (declaration, model)])
            {
                return null;
            }

            var scope = new WolverineProductionScope(declaration, model, project);
            return ProveReturns(value.Type, value.Slot, scope);
        }

        /// <summary>Checks whether a call is one of the proved returned factories.</summary>
        /// <param name="call">The invocation to check.</param>
        /// <returns>Whether the invocation was proved.</returns>
        public bool Contains(InvocationExpressionSyntax call) => call.SyntaxTree == Tree && Calls.Contains(call.Span);

        static WolverineProvedDocumentOperation? ProveReturns(ITypeSymbol type, int slot, WolverineProductionScope scope)
        {
            var returned = WolverineReturnTypes.ReturnedExpressions(scope.Declaration)
                .Select(expression => ReturnedValue(expression, slot, scope)).ToArray();
            var calls = new HashSet<TextSpan>();
            var factories = new List<IMethodSymbol>();
            foreach (var expression in returned)
            {
                if (ResolveReturnedOperation(expression, returned, scope) is not InvocationExpressionSyntax syntax ||
                    ReturnedDocumentFactory(syntax, scope) is not { } returnedFactory ||
                    !ReturnsUnconverted(returnedFactory, type, scope.Project))
                {
                    return null;
                }

                factories.Add(returnedFactory);
                calls.Add(syntax.Span);
            }

            return factories is [var factory, ..] && factories.TrueForAll(other => MatchesFactory(factory, other)) &&
                AuthoredDocument(factory, scope.Project) is { } document &&
                !scope.Declaration.DescendantNodes().OfType<ExpressionSyntax>().Any(expression => IsOtherMartenOperation(expression, scope, calls))
                    ? new(slot, new(factory.Name, document), scope.Declaration.SyntaxTree, calls)
                    : null;
        }

        static INamedTypeSymbol? AuthoredDocument(IMethodSymbol factory, DotNetProjectCompilation project) =>
            factory.TypeArguments[0] is INamedTypeSymbol document && IsAuthoredStateType(document, project) &&
            IsConcretePayload(document) && !WolverineSagaTypes.IsSagaState(document, project) ? document : null;

        static IMethodSymbol? ReturnedDocumentFactory(InvocationExpressionSyntax syntax, WolverineProductionScope scope) =>
            scope.SemanticModel.GetOperation(syntax) is IInvocationOperation call && IsDocumentFactory(call.TargetMethod, scope.Project)
                ? call.TargetMethod
                : null;

        // An authored conversion to the returned type can replace the operation, so Wolverine would run something else.
        static bool ReturnsUnconverted(IMethodSymbol factory, ITypeSymbol type, DotNetProjectCompilation project) =>
            project.Compilation.ClassifyConversion(factory.ReturnType, type) is { IsIdentity: true } or { IsImplicit: true, IsReference: true };

        static bool MatchesFactory(IMethodSymbol first, IMethodSymbol other) =>
            string.Equals(first.Name, other.Name, StringComparison.Ordinal) &&
            SymbolEqualityComparer.Default.Equals(first.TypeArguments[0], other.TypeArguments[0]);

        static bool IsDocumentFactory(IMethodSymbol factory, DotNetProjectCompilation project)
        {
            if (factory is not { IsStatic: true, TypeArguments: [var document], Parameters: [var parameter] } ||
                !IsExactNativeType(factory.ContainingType, WellKnownTypes.WolverineMartenOps, project))
            {
                return false;
            }

            if (string.Equals(factory.Name, "StoreMany", StringComparison.Ordinal))
            {
                return parameter is { IsParams: true, Type: IArrayTypeSymbol { Rank: 1 } array } &&
                    SymbolEqualityComparer.Default.Equals(array.ElementType, document);
            }

            if (string.Equals(factory.Name, "Delete", StringComparison.Ordinal))
            {
                return SymbolEqualityComparer.Default.Equals(parameter.Type, document) ||
                    parameter.Type.SpecialType is SpecialType.System_String or SpecialType.System_Int32 or SpecialType.System_Int64 or SpecialType.System_Object ||
                    IsExactNativeType(parameter.Type, "System.Guid", project);
            }

            return IsSingleDocumentWrite(factory.Name) && SymbolEqualityComparer.Default.Equals(parameter.Type, document);
        }

        static bool IsSingleDocumentWrite(string name) =>
            string.Equals(name, "Store", StringComparison.Ordinal) || string.Equals(name, "Insert", StringComparison.Ordinal) ||
            string.Equals(name, "Update", StringComparison.Ordinal);
    }
}
