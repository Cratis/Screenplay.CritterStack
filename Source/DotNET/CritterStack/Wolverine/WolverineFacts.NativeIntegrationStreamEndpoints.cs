// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.Marten;
using Cratis.Screenplay.Generation.DotNet;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Cratis.CritterStack.Screenplay.Wolverine;

internal static partial class WolverineFacts
{
    const string MartenRegistrationExtensions = "Marten.MartenServiceCollectionExtensions";
    const string MartenIntegrationExtensions = "Wolverine.Marten.WolverineOptionsMartenExtensions";

    static readonly string[] _storeConfigurationTypes =
    [
        WellKnownTypes.MartenStoreOptions,
        WellKnownTypes.MartenDocumentStore,
        WellKnownTypes.MartenEventStoreOptions,
        "Marten.DocumentStore",
        "Marten.Events.EventGraph",
        "Marten.IConfigureMarten",
        "Marten.IAsyncConfigureMarten",
        "Wolverine.Marten.MartenIntegration",
        MartenRegistrationExtensions + "+MartenConfigurationExpression"
    ];

    /// <summary>Checks the HTTP-only stream shape before reusing the shared command and append emission.</summary>
    static bool HasMartenStreamEndpointProof(
        WolverineFactScope scope,
        EndpointCommand command,
        IParameterSymbol? request,
        Lazy<bool> guidDefaultStore)
    {
        var shape = command.Shape;
        var method = shape.Method;
        var project = scope.Project;
        return request is { Type: INamedTypeSymbol requestType } && shape.StreamBindings is [{ LoadsModel: true, Parameter: { } stream } binding] &&
            HasPlainStreamEndpointSignature(command.Endpoint, request, stream, project) &&
            HasConventionalGuidStreamIdentity(binding, requestType, project) &&
            HasOnlyStreamAppendEffects(scope, shape, request) &&
            !HasUnprovedPipeline(scope, method, requestType, isHttpEndpoint: true, hasAdditionalStageEffects: stage => !IsEmptyStreamEndpointStage(stage, project)) &&
            guidDefaultStore.Value;
    }

    static bool HasPlainStreamEndpointSignature(HttpEndpoint endpoint, IParameterSymbol request, IParameterSymbol stream, DotNetProjectCompilation project) =>
        endpoint.Route is { } route && !route.Contains('{') &&
        IsPlainStreamEndpointMethod(endpoint.Method, project) && IsPlainBodyRequest(request, project) && IsPlainWriteAggregateStream(stream, project);

    static bool IsPlainStreamEndpointMethod(IMethodSymbol method, DotNetProjectCompilation project) =>
        method is { IsStatic: true, IsGenericMethod: false, ReturnsVoid: true, DeclaredAccessibility: Accessibility.Public, Parameters: [_, _] } &&
        method.ContainingType is { IsStatic: true, DeclaredAccessibility: Accessibility.Public } && HasMetadataHttpVerb(method, project) &&
        !IsPartialIntegrationMethod(method) && !HasStreamEndpointStoreOverride(method) &&
        !HasNativeDeciderAttribute(method, project, isMartenAggregate: true) && !HasQueryMessageBusAccess(method, project);

    static bool HasStreamEndpointStoreOverride(IMethodSymbol method) =>
        HasSessionWriteStoreOverride(method) || DotNetSymbols.HasAttributeAssignableTo(method, "Wolverine.Persistence.StorageAttribute") ||
        SessionMemberHierarchy(method.ContainingType).Any(type => DotNetSymbols.HasAttributeAssignableTo(type, "Wolverine.Persistence.StorageAttribute"));

    static bool IsPlainBodyRequest(IParameterSymbol request, DotNetProjectCompilation project) =>
        request is { Ordinal: 0, RefKind: RefKind.None } && request.GetAttributes().Length == 0 &&
        !IsPersistenceBoundParameter(request) && !HasUnsupportedBoundary(request, project);

    static bool IsPlainWriteAggregateStream(IParameterSymbol stream, DotNetProjectCompilation project) =>
        stream is { Ordinal: 1, RefKind: RefKind.None } &&
        IsFrameworkMetadataType(stream.Type, WellKnownTypes.JasperFxEventStream, "JasperFx.Events", project) &&
        stream.GetAttributes() is [{ ConstructorArguments.Length: 0, NamedArguments.Length: 0, AttributeClass: { } attribute }] &&
        IsFrameworkMetadataType(attribute, WellKnownTypes.WolverineLegacyWriteAggregateAttribute, "Wolverine.Marten", project);

    static bool HasMetadataHttpVerb(IMethodSymbol method, DotNetProjectCompilation project) =>
        method.GetAttributes().Where(attribute => IsEndpointAttribute(attribute.AttributeClass)).ToArray() is [{ AttributeClass: { } verb }] &&
        IsFrameworkMetadataType(verb, DotNetSubjectIds.MetadataName(verb), "Wolverine.Http", project);

    static bool HasConventionalGuidStreamIdentity(WolverineStateBinding binding, INamedTypeSymbol request, DotNetProjectCompilation project) =>
        IsPlainStreamIdentityType(binding.ModelType, project) && IsPlainStreamIdentityType(request, project) &&
        HasConventionalMartenGuidId(binding.ModelType, project) &&
        binding.IdentityMember is IPropertySymbol identity && IsGuidIdentityProperty(identity, project) &&
        request.GetMembers().Count(member => IsIdentityMemberNamed(member, identity.Name)) == 1 &&
        binding.VersionMember is null && !binding.HasAmbiguousConventionalVersion;

    static bool HasConventionalMartenGuidId(INamedTypeSymbol model, DotNetProjectCompilation project) =>
        model.GetMembers().Where(member => IsIdentityMemberNamed(member, "Id")).ToArray() is [IPropertySymbol identity] &&
        IsGuidIdentityProperty(identity, project);

    static bool IsIdentityMemberNamed(ISymbol member, string name) =>
        member is IPropertySymbol or IFieldSymbol && string.Equals(member.Name, name, StringComparison.OrdinalIgnoreCase);

    static bool IsPlainStreamIdentityType(INamedTypeSymbol type, DotNetProjectCompilation project) =>
        type is { TypeKind: TypeKind.Class, Arity: 0, BaseType.SpecialType: SpecialType.System_Object } &&
        IsAuthoredStateType(type, project) && type.GetAttributes().Length == 0 && type.AllInterfaces.All(contract => IsRecordEquality(contract, type, project)) &&
        !WolverineNaturalKeyDiscovery.HasKey(type) && !type.GetMembers().Any(member =>
            DotNetSymbols.HasAttributeAssignableTo(member, WellKnownTypes.JasperFxIdentityAttribute));

    static bool IsRecordEquality(INamedTypeSymbol contract, INamedTypeSymbol type, DotNetProjectCompilation project) =>
        type.IsRecord && IsExactNativeType(contract, "System.IEquatable`1", project) &&
        contract.TypeArguments is [var argument] && SymbolEqualityComparer.Default.Equals(argument, type);

    static bool IsGuidIdentityProperty(IPropertySymbol property, DotNetProjectCompilation project) =>
        property is { IsStatic: false, GetMethod.DeclaredAccessibility: Accessibility.Public, SetMethod.DeclaredAccessibility: Accessibility.Public } &&
        property.Type.Locations.All(location => location.IsInMetadata) && IsExactNativeType(property.Type, "System.Guid", project);

    static bool HasOnlyStreamAppendEffects(WolverineFactScope scope, StateChangeShape shape, IParameterSymbol request) =>
        shape is { Aggregate: null, Dcb: null, SessionAppends.Count: 0, ReturnConsequences.Count: 0, ReturnEvents.Count: 0, BodyEvents.Length: 0,
            Yields.Count: 0, OutgoingMessages.Count: 0, BusConsequences.Count: 0, AppendsCollectionBesideStream: false } &&
        shape.AppendDiscovery is { HasDirectWrite: true, Appends.Count: > 0, Unresolved.Count: 0 } &&
        !HasUnsupportedPersistenceApi(scope, shape.Method, isMartenAggregate: true) && HasOnlyProvedEventOperations(shape, scope.Project) &&
        WolverineMethodSyntax.Declarations(shape.Method, scope.Project).ToArray() is [({ Body: { } body }, var model)] &&
        body.Statements.Count == shape.AppendDiscovery.Appends.Count &&
        body.Statements.All(statement => IsDirectStreamAppend(statement, model, request, scope.Project));

    static bool IsDirectStreamAppend(StatementSyntax statement, SemanticModel model, IParameterSymbol request, DotNetProjectCompilation project) =>
        statement is ExpressionStatementSyntax { Expression: InvocationExpressionSyntax invocation } &&
        model.GetOperation(invocation) is IInvocationOperation call && WolverineEventStreams.IsExactAppend(call, project) &&
        invocation.ArgumentList.Arguments.Count > 0 && invocation.ArgumentList.Arguments.All(argument =>
            argument.Expression is BaseObjectCreationExpressionSyntax { Initializer: null, ArgumentList: { } arguments } &&
            arguments.Arguments.All(value => IsPlainStreamPayloadValue(value.Expression, model, request)));

    static bool IsPlainStreamPayloadValue(ExpressionSyntax expression, SemanticModel model, IParameterSymbol request) =>
        model.GetConstantValue(expression).HasValue ||
        (model.GetOperation(expression) is IPropertyReferenceOperation { Instance: IParameterReferenceOperation receiver } property &&
            SymbolEqualityComparer.Default.Equals(receiver.Parameter, request) && IsAutoProperty(property.Property));

    static bool IsAutoProperty(IPropertySymbol property) =>
        property.ContainingType.GetMembers().OfType<IFieldSymbol>().Any(field =>
            field.IsImplicitlyDeclared && SymbolEqualityComparer.Default.Equals(field.AssociatedSymbol, property));

    static bool IsEmptyStreamEndpointStage(IMethodSymbol stage, DotNetProjectCompilation project) =>
        stage is { IsStatic: true, ReturnsVoid: true, Parameters.Length: 0 } && !HasQueryMessageBusAccess(stage, project) && !HasSessionWriteStageUse(stage, project) &&
        WolverineMethodSyntax.Declarations(stage, project).Any(source => source.Declaration.Body is { Statements.Count: 0 });

    static bool IsFrameworkMetadataType(ITypeSymbol? type, string metadataName, string assembly, DotNetProjectCompilation project) =>
        type is INamedTypeSymbol named && named.OriginalDefinition.Locations.All(location => location.IsInMetadata) &&
        string.Equals(named.ContainingAssembly?.Name, assembly, StringComparison.Ordinal) && IsExactNativeType(named, metadataName, project);

    // AddMarten(connectionString) creates fresh options with Guid streams; IntegrateWithWolverine registers
    // the factory used by the transaction frame. Wolverine reads the aggregate Id type from that store's mapping.
    static bool HasUnconfiguredGuidStore(DotNetAnalysisContext context, CritterStackSubjectResolver subjects) =>
        MartenStoreRegistrations.Observe(context, subjects) is [var registration] &&
        PlainGuidStoreChain(registration) is { } chain &&
        context.Projects.All(project => !HasStreamStoreConfiguration(project, chain));

    static ExpressionStatementSyntax? PlainGuidStoreChain(MartenStoreRegistration registration)
    {
        if (registration is not { Marker: null, Invocation.Parent: MemberAccessExpressionSyntax { Parent: InvocationExpressionSyntax integration } } ||
            integration.ArgumentList.Arguments.Count != 0 ||
            integration.Parent is not ExpressionStatementSyntax { Parent: GlobalStatementSyntax or BlockSyntax { Parent: BaseMethodDeclarationSyntax } } statement)
        {
            return null;
        }

        var project = registration.Project;
        var model = project.Compilation.GetSemanticModel(registration.Invocation.SyntaxTree);
        return IsConnectionStringRegistration(registration.Invocation, model, project) && IsDefaultWolverineIntegration(integration, model, project)
            ? statement : null;
    }

    static bool IsConnectionStringRegistration(InvocationExpressionSyntax invocation, SemanticModel model, DotNetProjectCompilation project) =>
        DefinitionOfCall(invocation, model) is { IsExtensionMethod: true, Parameters: [_, { Type.SpecialType: SpecialType.System_String }] } method &&
        string.Equals(method.Name, "AddMarten", StringComparison.Ordinal) &&
        IsFrameworkMetadataType(method.ContainingType, MartenRegistrationExtensions, "Marten", project);

    static bool IsDefaultWolverineIntegration(InvocationExpressionSyntax invocation, SemanticModel model, DotNetProjectCompilation project) =>
        DefinitionOfCall(invocation, model) is { IsExtensionMethod: true } method &&
        string.Equals(method.Name, "IntegrateWithWolverine", StringComparison.Ordinal) &&
        IsFrameworkMetadataType(method.ContainingType, MartenIntegrationExtensions, "Wolverine.Marten", project);

    static IMethodSymbol? DefinitionOfCall(ExpressionSyntax expression, SemanticModel model) =>
        expression is InvocationExpressionSyntax && model.GetSymbolInfo(expression).Symbol is IMethodSymbol called ? called.ReducedFrom ?? called : null;

    static bool HasStreamStoreConfiguration(DotNetProjectCompilation project, ExpressionStatementSyntax chain) =>
        project.Compilation.SyntaxTrees.Any(tree =>
        {
            var model = project.Compilation.GetSemanticModel(tree);
            return tree.GetRoot().DescendantNodes().OfType<ExpressionSyntax>().Any(expression =>
                (expression.SyntaxTree != chain.SyntaxTree || !chain.Span.Contains(expression.Span)) && IsStreamStoreConfiguration(expression, model));
        });

    static bool IsStreamStoreConfiguration(ExpressionSyntax expression, SemanticModel model) =>
        (model.GetTypeInfo(expression).Type is INamedTypeSymbol named &&
            _storeConfigurationTypes.Any(metadataName => DotNetSymbols.IsOrInheritsFrom(named, metadataName))) ||
        (DefinitionOfCall(expression, model) is { } called &&
            IsStoreConfigurationExtensionType(called.ContainingType));

    static bool IsStoreConfigurationExtensionType(INamedTypeSymbol type)
    {
        var metadataName = DotNetSubjectIds.MetadataName(type);
        return string.Equals(metadataName, MartenRegistrationExtensions, StringComparison.Ordinal) ||
            string.Equals(metadataName, MartenIntegrationExtensions, StringComparison.Ordinal);
    }
}
