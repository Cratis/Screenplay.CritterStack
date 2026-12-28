// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Generation.DotNet;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Cratis.CritterStack.Screenplay.Wolverine;

internal static partial class WolverineFacts
{
    static bool IsSessionWritePayloadMemberRead(IdentifierNameSyntax reference, WolverineProductionScope scope)
    {
        if (!WolverineProductionLinks.IsInHandlerBody(reference, scope.Declaration))
        {
            return false;
        }

        ExpressionSyntax use = reference;
        while (use.Parent is ParenthesizedExpressionSyntax parentheses)
        {
            use = parentheses;
        }

        return use.Parent is MemberAccessExpressionSyntax member && member.Expression == use &&
            scope.SemanticModel.GetSymbolInfo(member).Symbol is IPropertySymbol { RefKind: RefKind.None } or IFieldSymbol { RefKind: RefKind.None } &&
            scope.SemanticModel.GetTypeInfo(member).Type is { IsValueType: true } or { SpecialType: SpecialType.System_String } &&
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

    private sealed partial class WolverineProvedSessionWrites
    {
        static bool IsNaturalKeyReference(IOperation value) => value is IPropertyReferenceOperation property &&
            (DotNetSymbols.HasAttributeAssignableTo(property.Property, WellKnownTypes.JasperFxNaturalKeyAttribute) ||
             (property.Instance?.Type is INamedTypeSymbol type && WolverineNaturalKeyDiscovery.HasKey(type)));

        static bool ExitsBody(StatementSyntax statement) => statement.DescendantNodesAndSelf(descendIntoChildren: node =>
            node is not AnonymousFunctionExpressionSyntax and not LocalFunctionStatementSyntax).Any(node =>
            node is ThrowStatementSyntax or ThrowExpressionSyntax or ReturnStatementSyntax or GotoStatementSyntax);

        bool UsesNaturalKey(IArgumentOperation? identity) => identity?.Value.DescendantsAndSelf().Any(value =>
            IsNaturalKeyReference(value) || (value is ILocalReferenceOperation local &&
                OperationLocalInitializer(local.Local, source) is { } initializer &&
                source.SemanticModel.GetOperation(initializer)?.DescendantsAndSelf().Any(IsNaturalKeyReference) == true)) == true;

        bool IsTopLevel(InvocationExpressionSyntax call, BlockSyntax body, bool isAwaited)
        {
            var parent = isAwaited ? (call.Parent as AwaitExpressionSyntax)?.Parent : call.Parent;
            return parent is ExpressionStatementSyntax statement && statement.Parent == body &&
                !WolverineProductionLinks.IsConditional(call, source.Declaration) &&
                !body.Statements.TakeWhile(item => item != statement).Any(ExitsBody);
        }

        bool IsExplicitSave(IInvocationOperation invocation) => invocation.TargetMethod is
            { Arity: 0, Parameters: [{ RefKind: RefKind.None } token] } method &&
            string.Equals(method.Name, "SaveChangesAsync", StringComparison.Ordinal) &&
            IsExactNativeType(method.ContainingType, WellKnownTypes.MartenDocumentSession, source.Project) &&
            IsExactNativeType(token.Type, "System.Threading.CancellationToken", source.Project) &&
            IsExactNativeType(method.ReturnType, "System.Threading.Tasks.Task", source.Project);

        bool TryGetReceivers(InvocationExpressionSyntax call, out ExpressionSyntax sessionReceiver, out ExpressionSyntax? eventsReceiver)
        {
            sessionReceiver = null!;
            eventsReceiver = null;
            if (call.Expression is not MemberAccessExpressionSyntax access)
            {
                return false;
            }

            if (IsSessionReference(access.Expression))
            {
                sessionReceiver = access.Expression;
                return true;
            }

            if (access.Expression is not MemberAccessExpressionSyntax events || !IsSessionReference(events.Expression) ||
                source.SemanticModel.GetSymbolInfo(events).Symbol is not IPropertySymbol { Name: "Events" } property ||
                (!IsExactNativeType(property.ContainingType, WellKnownTypes.MartenDocumentSession, source.Project) &&
                 !IsExactNativeType(property.ContainingType, WellKnownTypes.MartenDocumentOperations, source.Project) &&
                 !IsExactNativeType(property.ContainingType, MartenQuerySession, source.Project)))
            {
                return false;
            }

            sessionReceiver = events.Expression;
            eventsReceiver = events;
            return true;
        }

        bool IsSessionReference(ExpressionSyntax expression) => expression is IdentifierNameSyntax &&
            SymbolEqualityComparer.Default.Equals(source.SemanticModel.GetSymbolInfo(expression).Symbol, session);

        void Admit(InvocationExpressionSyntax call, ExpressionSyntax receiver, ExpressionSyntax? events)
        {
            _calls.Add(call.Span);
            _receivers.Add(receiver.Span);
            if (events is not null)
            {
                _receivers.Add(events.Span);
            }
        }

        bool IsUnprovedSessionUse(ExpressionSyntax expression) => !ContainsReceiver(expression) &&
            (IsSessionReference(expression) || (IsValueExpression(expression, source.SemanticModel) &&
                (IsSessionBoundValue(expression, source.SemanticModel) || IsSessionMethodGroup(expression, source.SemanticModel)) &&
                source.SemanticModel.GetConstantValue(expression) is not { HasValue: true, Value: null }));
    }
}
