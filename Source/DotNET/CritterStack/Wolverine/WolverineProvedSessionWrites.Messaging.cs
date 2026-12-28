// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.Marten;
using Cratis.Screenplay.Generation.DotNet;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.Text;

namespace Cratis.CritterStack.Screenplay.Wolverine;

internal static partial class WolverineFacts
{
    const string MartenOutboxContract = "Wolverine.Marten.IMartenOutbox";
    const string MartenConfiguration = MartenRegistrationExtensions + "+MartenConfigurationExpression";
    const string ServiceCollectionContract = "Microsoft.Extensions.DependencyInjection.IServiceCollection";

    enum SessionWriteMessagingKind
    {
        DirectBus,
        EnrolledOutbox
    }

    // The stream host observer is read-only: its closed startup contains no additional registrations,
    // provider factory, options callbacks, or middleware configuration. The outbox needs the actual overloads too.
    static bool HasDefaultOutboxBinding(WolverineFactScope scope) =>
        scope.NativeContext is { } context && MartenStoreRegistrations.Observe(context, scope.Subjects) is [var registration] &&
        registration.Ownership.CanEmit && ReferenceEquals(registration.Project.Compilation, scope.Project.Compilation) &&
        ObservePlainStreamHost(registration) is { } store && IsExactOutboxRegistration(store, scope.Project) &&
        HasNoCompetingOutboxConfiguration(context, scope.Project, store);

    static bool HasNoCompetingOutboxConfiguration(DotNetAnalysisContext context, DotNetProjectCompilation host, StreamStoreCalls store) =>
        context.Projects.All(project => !ReferencesEndpointAssembly(project, host) &&
            !HasStreamStoreConfiguration(project, store) && !HasOtherOutboxConfiguration(project, store.AddMarten.SyntaxTree));

    static bool IsExactOutboxRegistration(StreamStoreCalls store, DotNetProjectCompilation project)
    {
        var model = project.Compilation.GetSemanticModel(store.AddMarten.SyntaxTree);
        return IsDefaultMartenRegistration(DefinitionOfCall(store.AddMarten, model), project) &&
            IsDefaultIntegration(DefinitionOfCall(store.IntegrateWithWolverine, model), project);
    }

    static bool IsDefaultMartenRegistration(IMethodSymbol? method, DotNetProjectCompilation project) =>
        method is { Parameters: [var services, { Type.SpecialType: SpecialType.System_String }] } &&
        IsFrameworkMetadataType(services.Type, ServiceCollectionContract, "Microsoft.Extensions.DependencyInjection.Abstractions", project) &&
        IsMartenConfiguration(method.ReturnType, project);

    static bool IsDefaultIntegration(IMethodSymbol? method, DotNetProjectCompilation project) =>
        method is { Parameters: [var configuration, var configure] } && IsDefaultIntegrationCallback(configure, project) &&
        IsMartenConfiguration(configuration.Type, project) && IsMartenConfiguration(method.ReturnType, project);

    static bool IsMartenConfiguration(ITypeSymbol type, DotNetProjectCompilation project) =>
        IsFrameworkMetadataType(type, MartenConfiguration, "Marten", project);

    static bool IsDefaultIntegrationCallback(IParameterSymbol parameter, DotNetProjectCompilation project) =>
        parameter is { IsOptional: true, HasExplicitDefaultValue: true, ExplicitDefaultValue: null, Type: INamedTypeSymbol action } &&
        DotNetSubjectIds.MetadataName(action.OriginalDefinition) == "System.Action`1" && action.TypeArguments is [var integration] &&
        IsFrameworkMetadataType(integration, "Wolverine.Marten.MartenIntegration", "Wolverine.Marten", project);

    static bool HasOtherOutboxConfiguration(DotNetProjectCompilation project, SyntaxTree startup) =>
        project.Compilation.SyntaxTrees.Any(tree =>
        {
            var model = project.Compilation.GetSemanticModel(tree);

            // Global statements in the observed tree have already been checked by ObservePlainStreamHost.
            return tree.GetRoot().DescendantNodes(node => tree != startup || node is not GlobalStatementSyntax).Any(node => node switch
            {
                ExpressionSyntax expression => IsHostConfigurationType(model.GetTypeInfo(expression).Type),
                MethodDeclarationSyntax method => model.GetDeclaredSymbol(method) is IMethodSymbol declared &&
                    DotNetSymbols.HasAttributeAssignableTo(declared, "System.Runtime.CompilerServices.ModuleInitializerAttribute"),
                _ => false
            });
        });

    static bool IsHostConfigurationType(ITypeSymbol? type) => type is INamedTypeSymbol named &&
        (WolverineReturnTypes.IsAssignableTo(named, ServiceCollectionContract) ||
         WolverineReturnTypes.IsAssignableTo(named, "Microsoft.Extensions.DependencyInjection.ServiceDescriptor") ||
         WolverineReturnTypes.IsAssignableTo(named, "Microsoft.Extensions.Hosting.IHostBuilder") ||
         WolverineReturnTypes.IsAssignableTo(named, "Microsoft.AspNetCore.Hosting.IWebHostBuilder") ||
         WolverineReturnTypes.IsAssignableTo(named, "Microsoft.AspNetCore.Hosting.IHostingStartup"));

    sealed record SessionWriteMessaging(IParameterSymbol Parameter, SessionWriteMessagingKind Kind);

    sealed record SessionMessageCall(TextSpan Call, TextSpan Payload, ITypeSymbol Type, string Discriminator);

    private sealed partial class WolverineProvedSessionWrites
    {
        readonly List<SessionMessageCall> _messages = [];
        readonly HashSet<TextSpan> _admittedBusUses = [];
        readonly HashSet<TextSpan> _admittedLocalPayloads = [];
        int _enrollment = -1;

        public bool IsMessagingParameter(IParameterSymbol parameter) =>
            SymbolEqualityComparer.Default.Equals(messaging?.Parameter, parameter);

        // Both walks follow source order; compare every effect without changing shared discovery.
        public bool MatchesMessaging(IReadOnlyList<WolverineBusConsequence> consequences) =>
            consequences.Count == _messages.Count && _messages.Zip(consequences).All(pair =>
                !pair.Second.IsScheduled && pair.First.Discriminator == pair.Second.Discriminator &&
                SymbolEqualityComparer.Default.Equals(pair.First.Type, pair.Second.MessageType));

        public bool HasUnprovedStage(IMethodSymbol stage) => HasSessionWriteStageUse(stage, source.Project) ||
            (messaging is not null && !IsInertMessagingStage(stage));

        static bool TrySelectMessaging(IMethodSymbol method, WolverineFactScope scope, out SessionWriteMessaging? selection)
        {
            selection = null;
            var candidates = method.Parameters.Where(parameter => IsMessagingValueType(parameter.Type)).ToArray();
            if (candidates.Length == 0)
            {
                return true;
            }

            if (candidates is not [var parameter] || !CanProveMessaging(parameter, method, scope))
            {
                return false;
            }

            if (IsFrameworkMetadataType(parameter.Type, MartenOutboxContract, "Wolverine.Marten", scope.Project))
            {
                selection = new(parameter, SessionWriteMessagingKind.EnrolledOutbox);
            }
            else if (IsFrameworkMetadataType(parameter.Type, WellKnownTypes.WolverineMessageBus, "Wolverine", scope.Project))
            {
                selection = new(parameter, SessionWriteMessagingKind.DirectBus);
            }

            return selection is not null;
        }

        static bool CanProveMessaging(IParameterSymbol parameter, IMethodSymbol method, WolverineFactScope scope) =>
            scope.ProvesReturnedEvents && IsUnmodifiedServiceParameter(parameter) && !HasUnprovedMessagingConfiguration(method, scope.Project);

        static bool IsUnmodifiedServiceParameter(IParameterSymbol parameter) =>
            parameter is { RefKind: RefKind.None, ScopedKind: ScopedKind.None, IsOptional: false, IsParams: false } &&
            parameter.GetAttributes().Length == 0;

        static bool HasUnprovedMessagingConfiguration(IMethodSymbol method, DotNetProjectCompilation project) =>
            WolverineReturnTypes.IsAssignableTo(method.ContainingType, "Wolverine.Configuration.IHandlerConfiguration") ||
            HasStorageOverride(method) || HasUnprovedChainAttribute(method, project) || method.Parameters.Any(HasStorageOverride) ||
            SessionMemberHierarchy(method.ContainingType).Any(type => HasStorageOverride(type) || HasUnprovedChainAttribute(type, project) ||
                type.GetMembers("Configure").OfType<IMethodSymbol>().Any(configure => configure.IsStatic));

        // Built-in middleware has its own stage and registration checks in the session-write gate.
        static bool HasUnprovedChainAttribute(ISymbol symbol, DotNetProjectCompilation project) => symbol.GetAttributes().Any(attribute =>
            attribute.AttributeClass is { } type && IsChainModifier(type) &&
            !IsFrameworkMetadataType(type, "Wolverine.Attributes.MiddlewareAttribute", "Wolverine", project));

        static bool IsChainModifier(INamedTypeSymbol type) =>
            WolverineReturnTypes.IsAssignableTo(type, "Wolverine.Attributes.ModifyChainAttribute") ||
            WolverineReturnTypes.IsAssignableTo(type, "Wolverine.Configuration.IModifyChain");

        static bool HasStorageOverride(ISymbol symbol) => DotNetSymbols.HasAttributeAssignableTo(symbol, "Wolverine.Persistence.StorageAttribute");

        static bool IsMessagingValueType(ITypeSymbol? type) => IsMessageBusType(type) || (type is INamedTypeSymbol named &&
            (WolverineReturnTypes.IsAssignableTo(named, MartenOutboxContract) ||
             WolverineReturnTypes.IsAssignableTo(named, WellKnownTypes.WolverineDestinationEndpoint)));

        static bool IsCollectionOrWrapper(INamedTypeSymbol type) => IsEventWrapper(type) || IsEventCollection(type) || IsDocumentCollection(type);

        bool IsInertMessagingStage(IMethodSymbol stage) => stage is { IsStatic: true, ReturnsVoid: true } &&
            !stage.Parameters.Any(parameter => IsMessagingValueType(parameter.Type)) &&
            WolverineMethodSyntax.Declarations(stage, source.Project).Take(2).ToArray() is [{ Declaration.Body.Statements.Count: 0 }];

        bool HasCompleteMessaging(BlockSyntax body, WolverineFactScope scope)
        {
            if (messaging is null)
            {
                return true;
            }

            if (_messages.Count == 0 || HasUnprovedMessagingBody(body))
            {
                return false;
            }

            return messaging.Kind == SessionWriteMessagingKind.DirectBus || HasProvedEnrollment(scope);
        }

        bool HasUnprovedMessagingBody(BlockSyntax body) => body.DescendantNodes().Any(node => node switch
        {
            GotoStatementSyntax or LabeledStatementSyntax => true,
            ExpressionSyntax expression => IsUnprovedMessagingUse(expression) || IsUnprovedPropertyAccess(expression),
            _ => false
        });

        bool IsUnprovedPropertyAccess(ExpressionSyntax expression) =>
            source.SemanticModel.GetOperation(expression) is IPropertyReferenceOperation && !IsAdmittedPropertyOperand(expression);

        bool IsAdmittedPropertyOperand(ExpressionSyntax expression) => ContainsReceiver(expression) ||
            _messages.Exists(message => message.Payload.Contains(expression.Span)) ||
            expression.AncestorsAndSelf().Any(IsAdmittedSessionOperand);

        bool IsAdmittedSessionOperand(SyntaxNode node) => _admittedLocalPayloads.Contains(node.Span) ||
            (node is ExpressionSyntax { Parent: ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax call } } &&
             Contains(call) && !_admittedBusUses.Contains(call.Span));

        // Constructor enrollment is not evidence that this outbox is enlisted with the session being saved here.
        bool HasProvedEnrollment(WolverineFactScope scope) => _enrollment >= 0 &&
            _messages.TrueForAll(message => message.Call.Start > _enrollment && message.Call.End < _explicitSave) &&
            IsUnmodifiedServiceParameter(session) && HasDefaultOutboxBinding(scope);

        bool IsUnprovedMessagingUse(ExpressionSyntax expression)
        {
            if (_admittedBusUses.Contains(expression.Span) || !IsValueExpression(expression, source.SemanticModel))
            {
                return false;
            }

            var type = source.SemanticModel.GetTypeInfo(expression);
            return IsMessagingValueType(type.Type) || IsMessagingValueType(type.ConvertedType) ||
                (source.SemanticModel.GetSymbolInfo(expression).Symbol is IMethodSymbol method && IsMessagingValueType(method.ContainingType));
        }

        bool TryAdmitOtherCall(InvocationExpressionSyntax call, IInvocationOperation? invocation, BlockSyntax body) =>
            messaging is null || (invocation is { TargetMethod.IsExtensionMethod: false } && TryAdmitMessagingCall(call, invocation, body));

        bool TryAdmitMessagingCall(InvocationExpressionSyntax call, IInvocationOperation invocation, BlockSyntax body)
        {
            if (call.Expression is not MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax receiver } ||
                !SymbolEqualityComparer.Default.Equals(source.SemanticModel.GetSymbolInfo(receiver).Symbol, messaging?.Parameter))
            {
                return false;
            }

            if (TryRecordEnrollment(call, invocation, body) || TryRecordMessage(call, invocation, body))
            {
                _calls.Add(call.Span);
                _admittedBusUses.Add(call.Span);
                _admittedBusUses.Add(receiver.Span);
                _admittedBusUses.Add(call.Expression.Span);
                return true;
            }

            return false;
        }

        bool TryRecordEnrollment(InvocationExpressionSyntax call, IInvocationOperation invocation, BlockSyntax body)
        {
            if (!CanEnroll(invocation.TargetMethod) || !IsTopLevel(call, body, isAwaited: false))
            {
                return false;
            }

            if (call.ArgumentList.Arguments is not [{ Expression: IdentifierNameSyntax enrolled }] || !IsSessionReference(enrolled))
            {
                return false;
            }

            _enrollment = call.SpanStart;
            _receivers.Add(enrolled.Span);
            return true;
        }

        bool CanEnroll(IMethodSymbol method) => messaging?.Kind == SessionWriteMessagingKind.EnrolledOutbox && _enrollment < 0 && IsEnrollment(method);

        bool IsEnrollment(IMethodSymbol method) =>
            string.Equals(method.Name, "Enroll", StringComparison.Ordinal) &&
            method is { Arity: 0, ReturnsVoid: true, Parameters: [{ RefKind: RefKind.None } operand] } &&
            IsFrameworkMetadataType(method.ContainingType, MartenOutboxContract, "Wolverine.Marten", source.Project) &&
            IsFrameworkMetadataType(operand.Type, WellKnownTypes.MartenDocumentSession, "Marten", source.Project);

        bool TryRecordMessage(InvocationExpressionSyntax call, IInvocationOperation invocation, BlockSyntax body)
        {
            if (DiscriminatorFor(invocation.TargetMethod) is not { } discriminator || !IsTopLevel(call, body, isAwaited: true))
            {
                return false;
            }

            if (call.ArgumentList.Arguments is not [{ Expression: ObjectCreationExpressionSyntax payload }] ||
                MessageTypeOf(invocation) is not { } type)
            {
                return false;
            }

            _messages.Add(new(call.Span, payload.Span, type, discriminator));
            return true;
        }

        INamedTypeSymbol? MessageTypeOf(IInvocationOperation invocation) =>
            invocation.Arguments is [{ ArgumentKind: ArgumentKind.Explicit, Value: IObjectCreationOperation { Type: INamedTypeSymbol type } },
                { ArgumentKind: ArgumentKind.DefaultValue }] &&
            SymbolEqualityComparer.Default.Equals(invocation.TargetMethod.TypeArguments[0], type) && IsOrdinaryMessageType(type) ? type : null;

        string? DiscriminatorFor(IMethodSymbol method) => IsDefaultMessagingOverload(method) ? method.Name switch
        {
            "PublishAsync" => "publish",
            "SendAsync" => "send",
            _ => null
        } : null;

        bool IsDefaultMessagingOverload(IMethodSymbol method) => method.Arity == 1 &&
            IsFrameworkMetadataType(method.ContainingType, WellKnownTypes.WolverineMessageBus, "Wolverine", source.Project) &&
            IsExactNativeType(method.ReturnType, "System.Threading.Tasks.ValueTask", source.Project) &&
            method.OriginalDefinition.Parameters is [{ RefKind: RefKind.None, Type: ITypeParameterSymbol }, var options] &&
            IsDefaultDeliveryOptions(options);

        bool IsDefaultDeliveryOptions(IParameterSymbol parameter) =>
            parameter is { RefKind: RefKind.None, IsOptional: true, HasExplicitDefaultValue: true, ExplicitDefaultValue: null } &&
            IsFrameworkMetadataType(parameter.Type, WellKnownTypes.WolverineDeliveryOptions, "Wolverine", source.Project);

        bool IsOrdinaryMessageType(INamedTypeSymbol type) => IsAuthoredStateType(type, source.Project) && IsConcretePayload(type) &&
            IsEventPayloadType(type) && !IsCollectionOrWrapper(type) && !IsSpecialWolverineMessage(type);

        bool IsSpecialWolverineMessage(INamedTypeSymbol type) => WolverineSagaTypes.IsSagaState(type, source.Project) ||
            WolverineReturnConsequences.IsTimeoutMessage(type) || WolverineReturnTypes.IsAssignableTo(type, WellKnownTypes.WolverineSendMyself);
    }
}
