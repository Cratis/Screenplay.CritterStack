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
    /// <summary>The single returned stream start, proved for every return of a handler.</summary>
    /// <param name="Slot">The position of the operation among the returned values.</param>
    /// <param name="ModelType">The aggregate type supplied to every factory call.</param>
    /// <param name="EventTypes">All of the authored event types supplied to the factory.</param>
    /// <param name="Tree">The authored handler's syntax tree.</param>
    /// <param name="Calls">The factory calls that are returned by the handler.</param>
    sealed record WolverineProvedStreamStart(
        int Slot,
        INamedTypeSymbol ModelType,
        ITypeSymbol[] EventTypes,
        SyntaxTree Tree,
        IReadOnlySet<TextSpan> Calls)
    {
        const string StartStreamContract = "Wolverine.Marten.IStartStream";
        const string StartStreamType = "Wolverine.Marten.StartStream`1";

        /// <summary>Proves the returned stream start and all of its event payloads.</summary>
        /// <param name="method">The message handler.</param>
        /// <param name="project">The project compilation.</param>
        /// <returns>The proved operation, or <see langword="null"/> when any return is unproved.</returns>
        public static WolverineProvedStreamStart? Discover(IMethodSymbol method, DotNetProjectCompilation project)
        {
            var slots = WolverineReturnTypes.CreatedValues(method).Select((type, slot) => (Type: type, Slot: slot))
                .Where(value => IsOperationResult(value.Type)).ToArray();
            if (slots is not [var value] || !IsStreamStartReturn(value.Type, project) || IsPartialIntegrationMethod(method) ||
                WolverineMethodSyntax.Declarations(method, project).ToArray() is not [var (declaration, model)])
            {
                return null;
            }

            var scope = new WolverineProductionScope(declaration, model, project);
            var returned = WolverineReturnTypes.ReturnedExpressions(declaration)
                .Select(expression => ReturnedValue(expression, value.Slot, scope)).ToArray();
            var proof = new StreamStartProof(scope);
            if (returned.Length == 0 || !returned.All(expression => proof.TryAddReturn(expression, returned)) ||
                proof.ModelType is not { } aggregate || !proof.HasOnlyProvedUses())
            {
                return null;
            }

            return new(value.Slot, aggregate, [.. proof.Events], declaration.SyntaxTree, proof.Calls);
        }

        /// <summary>Checks whether the invocation is one of the returned factories.</summary>
        /// <param name="call">The invocation to check.</param>
        /// <returns>Whether the invocation was proved.</returns>
        public bool Contains(InvocationExpressionSyntax call) => call.SyntaxTree == Tree && Calls.Contains(call.Span);

        static bool IsStreamStartReturn(ITypeSymbol type, DotNetProjectCompilation project) =>
            IsExactNativeType(type, WellKnownTypes.WolverineMartenOp, project) ||
            IsExactNativeType(type, StartStreamContract, project) || IsExactNativeType(type, StartStreamType, project);

        static bool IsFactory(IInvocationOperation call, DotNetProjectCompilation project) =>
            call.TargetMethod is { IsStatic: true, TypeArguments.Length: 1 } factory && factory.Name == "StartStream" &&
            IsExactNativeType(factory.ContainingType, WellKnownTypes.WolverineMartenOps, project) &&
            factory.Parameters.LastOrDefault() is { IsParams: true, Type: IArrayTypeSymbol { Rank: 1, ElementType.SpecialType: SpecialType.System_Object } } &&
            IsDefaultTenantOverload(factory.Parameters, project);

        static bool IsDefaultTenantOverload(IReadOnlyList<IParameterSymbol> parameters, DotNetProjectCompilation project) => parameters switch
        {
            [_] => true,
            [{ Type.SpecialType: SpecialType.System_String } key, _] => key.Name == "streamKey",
            [var id, _] => id.Name == "streamId" && IsExactNativeType(id.Type, "System.Guid", project),
            _ => false
        };

        sealed class StreamStartProof(WolverineProductionScope scope)
        {
            readonly Dictionary<ILocalSymbol, HashSet<TextSpan>> _eventUses = [with(SymbolEqualityComparer.Default)];

            public INamedTypeSymbol? ModelType { get; private set; }

            public List<INamedTypeSymbol> Events { get; } = [];

            public HashSet<TextSpan> Calls { get; } = [];

            public bool TryAddReturn(ExpressionSyntax? expression, ExpressionSyntax?[] returned)
            {
                if (ReturnedFactory(expression, returned) is not { } call ||
                    call.TargetMethod.TypeArguments[0] is not INamedTypeSymbol model || !IsAuthoredStateType(model, scope.Project))
                {
                    return false;
                }

                ModelType ??= model;
                return SymbolEqualityComparer.Default.Equals(ModelType, model) &&
                    (!Calls.Add(call.Syntax.Span) || TryAddEvents(call));
            }

            public bool HasOnlyProvedUses() =>
                _eventUses.All(use => OperationLocalReferences(use.Key, scope).All(reference => use.Value.Contains(reference.Span) || IsMemberRead(reference))) &&
                !scope.Declaration.DescendantNodes().OfType<ExpressionSyntax>().Any(expression => IsOtherMartenOperation(expression, scope, Calls));

            static ExpressionSyntax ThroughParentheses(ExpressionSyntax expression) =>
                expression.Parent is ParenthesizedExpressionSyntax parentheses ? ThroughParentheses(parentheses) : expression;

            static IOperation UnwrapPayload(IOperation operation) => operation switch
            {
                IConversionOperation { IsImplicit: true, Conversion.IsUserDefined: false, Type.SpecialType: SpecialType.System_Object } conversion =>
                    UnwrapPayload(conversion.Operand),
                IParenthesizedOperation parentheses => UnwrapPayload(parentheses.Operand),
                _ => operation
            };

            IInvocationOperation? ReturnedFactory(ExpressionSyntax? expression, ExpressionSyntax?[] returned)
            {
                expression = ResolveReturnedOperation(expression, returned, scope);
                return expression is InvocationExpressionSyntax syntax && scope.SemanticModel.GetOperation(syntax) is IInvocationOperation call &&
                    IsFactory(call, scope.Project) ? call : null;
            }

            bool TryAddEvents(IInvocationOperation factory) =>
                factory.Arguments.SingleOrDefault(argument => argument.Parameter?.IsParams == true) is
                    { ArgumentKind: ArgumentKind.ParamArray, Value: IArrayCreationOperation { IsImplicit: true, Initializer: { ElementValues.Length: > 0 } events } } &&
                events.ElementValues.All(TryAddEvent);

            bool TryAddEvent(IOperation operation)
            {
                operation = UnwrapPayload(operation);
                if (operation is ILocalReferenceOperation reference)
                {
                    if (OperationLocalInitializer(reference.Local, scope) is not { } initializer || scope.SemanticModel.GetOperation(initializer) is not { } value)
                    {
                        return false;
                    }

                    if (!_eventUses.TryGetValue(reference.Local, out var uses))
                    {
                        _eventUses[reference.Local] = uses = [];
                    }

                    uses.Add(reference.Syntax.Span);
                    operation = value;
                }

                if (ReadableStoreEventType(WolverineEventStreams.DirectPayload(operation), scope.Project) is not { } eventType ||
                    !IsAuthoredStateType(eventType, scope.Project))
                {
                    return false;
                }

                Events.Add(eventType);
                return true;
            }

            bool IsMemberRead(IdentifierNameSyntax reference)
            {
                if (!WolverineProductionLinks.IsInHandlerBody(reference, scope.Declaration))
                {
                    return false;
                }

                var use = ThroughParentheses(reference);
                if (use.Parent is not MemberAccessExpressionSyntax member || member.Expression != use ||
                    scope.SemanticModel.GetSymbolInfo(member).Symbol is not (IPropertySymbol { RefKind: RefKind.None } or IFieldSymbol { RefKind: RefKind.None }))
                {
                    return false;
                }

                // Passing the value of a member (for example placed.Id) is a read; passing the payload itself is not.
                return scope.SemanticModel.GetTypeInfo(member).Type is { IsValueType: true } or { SpecialType: SpecialType.System_String } &&
                    !member.Ancestors().TakeWhile(node => node is not StatementSyntax and not ArrowExpressionClauseSyntax).Any(node => node switch
                    {
                        AssignmentExpressionSyntax assignment => assignment.Left.Span.Contains(member.Span),
                        InvocationExpressionSyntax invocation => invocation.Expression.Span.Contains(member.Span),
                        ArgumentSyntax argument => argument.RefKindKeyword.RawKind != 0,
                        PrefixUnaryExpressionSyntax prefix => prefix.Kind() is SyntaxKind.PreIncrementExpression or SyntaxKind.PreDecrementExpression or SyntaxKind.AddressOfExpression,
                        PostfixUnaryExpressionSyntax postfix => postfix.Kind() is SyntaxKind.PostIncrementExpression or SyntaxKind.PostDecrementExpression,
                        RefExpressionSyntax or IsPatternExpressionSyntax => true,
                        _ => false
                    });
            }
        }
    }
}
