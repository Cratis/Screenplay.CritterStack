// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Generation.DotNet;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.Text;

namespace Cratis.CritterStack.Screenplay.Wolverine;

internal static partial class WolverineFacts
{
    private sealed partial class WolverineProvedSessionWrites(WolverineProductionScope source, IParameterSymbol session, SessionWriteMessaging? messaging)
    {
        readonly HashSet<TextSpan> _calls = [];
        readonly HashSet<TextSpan> _receivers = [];
        readonly Dictionary<ILocalSymbol, HashSet<TextSpan>> _payloadUses = [with(SymbolEqualityComparer.Default)];
        int _lastWrite = -1;
        int _explicitSave = -1;

        public HashSet<INamedTypeSymbol> EventTypes { get; } = [with(SymbolEqualityComparer.Default)];

        public HashSet<INamedTypeSymbol> DocumentTypes { get; } = [with(SymbolEqualityComparer.Default)];

        public static WolverineProvedSessionWrites? Discover(IMethodSymbol method, WolverineFactScope scope, bool isHttpEndpoint)
        {
            var project = scope.Project;
            var sessions = method.Parameters.Where(parameter => IsSessionContract(parameter.Type) || WolverineEventStreams.IsEventStream(parameter.Type)).ToArray();
            if (sessions is not [var parameter] || !IsExactSessionParameter(parameter, project) ||
                WolverineMethodSyntax.Declarations(method, project).Take(2).ToArray() is not [var declaration] ||
                declaration.Declaration.Body is not { } body)
            {
                return null;
            }

            if (!TrySelectMessaging(method, scope, out var messaging))
            {
                return null;
            }

            var proof = new WolverineProvedSessionWrites(new(declaration.Declaration, declaration.SemanticModel, project), parameter, messaging);
            return proof.TryProve(body, method, isHttpEndpoint) && proof.HasCompleteMessaging(body, scope) ? proof : null;
        }

        public bool Contains(InvocationExpressionSyntax call) => call.SyntaxTree == source.Declaration.SyntaxTree && _calls.Contains(call.Span);

        public bool ContainsReceiver(ExpressionSyntax receiver) => receiver.SyntaxTree == source.Declaration.SyntaxTree && _receivers.Contains(receiver.Span);

        static bool IsExactSessionParameter(IParameterSymbol parameter, DotNetProjectCompilation project) =>
            IsUnmodifiedServiceParameter(parameter) && !parameter.Type.Locations.Any(location => location.IsInSource) &&
            IsExactNativeType(parameter.Type, WellKnownTypes.MartenDocumentSession, project);

        static bool IsDocumentCollection(INamedTypeSymbol type) => type.AllInterfaces.Any(contract =>
            contract.SpecialType is SpecialType.System_Collections_IEnumerable ||
            contract.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T);

        static IArrayInitializerOperation? Payloads(IInvocationOperation call) =>
            call.Arguments.FirstOrDefault(argument => argument.Parameter?.IsParams == true) is
                { ArgumentKind: ArgumentKind.ParamArray, Value: IArrayCreationOperation { IsImplicit: true, Initializer: { ElementValues.Length: > 0 } payloads } }
                    ? payloads
                    : null;

        static bool Record(HashSet<INamedTypeSymbol> types, INamedTypeSymbol type)
        {
            types.Add(type);
            return true;
        }

        static IOperation UnwrapPayload(IOperation operation) => operation switch
        {
            IConversionOperation { IsImplicit: true, Conversion.IsUserDefined: false, Type.SpecialType: SpecialType.System_Object } conversion =>
                UnwrapPayload(conversion.Operand),
            IParenthesizedOperation parentheses => UnwrapPayload(parentheses.Operand),
            _ => operation
        };

        bool TryProve(BlockSyntax body, IMethodSymbol method, bool isHttpEndpoint) =>
            body.DescendantNodes().OfType<InvocationExpressionSyntax>().All(call => TryAdmit(call, body, isHttpEndpoint)) &&
            _lastWrite >= 0 && _explicitSave > _lastWrite &&
            !body.DescendantNodes().OfType<ExpressionSyntax>().Any(IsUnprovedSessionUse) &&
            !HasUnfollowedSessionMember(method, source.Project) && !UsesHierarchySession(method, source.Project, rejectUnavailable: true) &&
            _payloadUses.All(use => OperationLocalReferences(use.Key, source).All(reference =>
                use.Value.Contains(reference.Span) || IsSessionWritePayloadMemberRead(reference, source)));

        bool TryAdmit(InvocationExpressionSyntax call, BlockSyntax body, bool isHttpEndpoint)
        {
            var invocation = source.SemanticModel.GetOperation(call) as IInvocationOperation;
            if (invocation is not { TargetMethod.IsExtensionMethod: false } || !TryGetReceivers(call, out var receiver, out var events))
            {
                return TryAdmitOtherCall(call, invocation, body);
            }

            if (IsProvedRead(call, invocation.TargetMethod) || TryRecordWrite(invocation, body, events is not null, isHttpEndpoint))
            {
                Admit(call, receiver, events);
                return true;
            }

            if (events is not null || !IsExplicitSave(invocation) || !IsTopLevel(call, body, isAwaited: true) || _explicitSave >= 0)
            {
                return false;
            }

            _explicitSave = call.SpanStart;
            Admit(call, receiver, events);
            return true;
        }

        bool IsProvedRead(InvocationExpressionSyntax call, IMethodSymbol method) => IsSessionRead(method) &&
            !method.ContainingType.Locations.Any(location => location.IsInSource) && WolverineProductionLinks.IsInHandlerBody(call, source.Declaration);

        bool TryRecordWrite(IInvocationOperation invocation, BlockSyntax body, bool accessesEvents, bool isHttpEndpoint)
        {
            if (invocation.Syntax is not InvocationExpressionSyntax call || !IsTopLevel(call, body, isAwaited: false) ||
                !TryAddWrite(invocation, accessesEvents, isHttpEndpoint))
            {
                return false;
            }

            _lastWrite = Math.Max(_lastWrite, call.SpanStart);
            return true;
        }

        bool TryAddWrite(IInvocationOperation invocation, bool accessesEvents, bool isHttpEndpoint) => accessesEvents
            ? TryAddEventWrite(invocation)
            : isHttpEndpoint && TryAddDocumentWrite(invocation);

        bool TryAddEventWrite(IInvocationOperation invocation)
        {
            var method = invocation.TargetMethod;
            if (!IsEventOperationSignature(method) || Payloads(invocation) is not { } payloads)
            {
                return false;
            }

            if (method.TypeArguments is [var aggregate] && (aggregate is not INamedTypeSymbol model || !IsAuthoredStateType(model, source.Project) ||
                    WolverineNaturalKeyDiscovery.HasKey(model)))
            {
                return false;
            }

            var identity = invocation.Arguments.FirstOrDefault(argument => argument.Parameter is { IsParams: false });
            return !UsesNaturalKey(identity) && payloads.ElementValues.All(payload => TryAddPayload(payload, expectedDocument: null));
        }

        bool TryAddDocumentWrite(IInvocationOperation invocation) =>
            invocation.TargetMethod.TypeArguments is [INamedTypeSymbol document] &&
            IsDocumentWrite(invocation.TargetMethod, document) && Payloads(invocation) is { } payloads &&
            payloads.ElementValues.All(payload => TryAddPayload(payload, document));

        bool IsDocumentWrite(IMethodSymbol method, INamedTypeSymbol document) =>
            (string.Equals(method.Name, "Store", StringComparison.Ordinal) ||
             string.Equals(method.Name, "Insert", StringComparison.Ordinal) ||
             string.Equals(method.Name, "Update", StringComparison.Ordinal)) &&
            IsExactNativeType(method.ContainingType, WellKnownTypes.MartenDocumentOperations, source.Project) &&
            method.Parameters is [{ IsParams: true, Type: IArrayTypeSymbol { Rank: 1, ElementType: var element } }] &&
            SymbolEqualityComparer.Default.Equals(document, element) && IsAuthoredStateType(document, source.Project) &&
            !IsDocumentCollection(document) && !WolverineSagaTypes.IsSagaState(document, source.Project);

        bool IsEventOperationSignature(IMethodSymbol method) =>
            (IsExactNativeType(method.ContainingType, WellKnownTypes.JasperFxEventOperations, source.Project) ||
             IsExactNativeType(method.ContainingType, WellKnownTypes.MartenEventStoreOperations, source.Project)) &&
            method.Parameters.LastOrDefault() is { IsParams: true, Type: IArrayTypeSymbol { Rank: 1, ElementType.SpecialType: SpecialType.System_Object } } &&
            method.Name switch
            {
                "StartStream" when method.Arity == 1 => method.Parameters.Length == 1 || HasStreamIdentity(method),
                "Append" when method.Arity == 0 => HasStreamIdentity(method),
                _ => false
            };

        bool HasStreamIdentity(IMethodSymbol method) => method.Parameters is [var id, _] &&
            (id.Type.SpecialType == SpecialType.System_String || IsExactNativeType(id.Type, "System.Guid", source.Project));

        bool TryAddPayload(IOperation operation, INamedTypeSymbol? expectedDocument)
        {
            if (ResolvePayload(UnwrapPayload(operation)) is not { } value || WolverineEventStreams.DirectPayload(value) is not { } type ||
                !IsAuthoredStateType(type, source.Project) || !SymbolEqualityComparer.Default.Equals(value.Type, type))
            {
                return false;
            }

            return expectedDocument is null
                ? ReadableStoreEventType(type, source.Project) is not null && Record(EventTypes, type)
                : SymbolEqualityComparer.Default.Equals(type, expectedDocument) && Record(DocumentTypes, type);
        }

        IOperation? ResolvePayload(IOperation operation)
        {
            if (operation is not ILocalReferenceOperation reference)
            {
                return operation;
            }

            if (OperationLocalInitializer(reference.Local, source) is not { } initializer || initializer.SpanStart >= reference.Syntax.SpanStart ||
                source.SemanticModel.GetOperation(initializer) is not { } value || !SymbolEqualityComparer.Default.Equals(reference.Type, value.Type))
            {
                return null;
            }

            if (!_payloadUses.TryGetValue(reference.Local, out var uses))
            {
                _payloadUses[reference.Local] = uses = [];
            }

            uses.Add(reference.Syntax.Span);
            if (messaging is not null)
            {
                _admittedLocalPayloads.Add(initializer.Span);
            }

            return value;
        }
    }
}
