// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.Marten;
using Cratis.Screenplay.Generation.DotNet;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Cratis.CritterStack.Screenplay.Wolverine;

internal static partial class WolverineFacts
{
    const string WebApplication = "Microsoft.AspNetCore.Builder.WebApplication";
    const string WebApplicationBuilder = "Microsoft.AspNetCore.Builder.WebApplicationBuilder";
    const string AspNetCoreAssembly = "Microsoft.AspNetCore";
    const string HttpExtensions = "Wolverine.Http.WolverineHttpEndpointRouteBuilderExtensions";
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

    // The minimal top-level startup ties the store, Wolverine HTTP, and the endpoint to the same app.
    // AddMarten(connectionString) creates Guid-stream options; IntegrateWithWolverine registers the session factory.
    static bool HasUnconfiguredGuidStore(DotNetAnalysisContext context, WolverineFactScope scope) =>
        MartenStoreRegistrations.Observe(context, scope.Subjects) is [var registration] &&
        ReferenceEquals(registration.Project.Compilation, scope.Project.Compilation) &&
        !context.Projects.Any(project => ReferencesEndpointAssembly(project, scope.Project)) &&
        ObservePlainStreamHost(registration) is { } store &&
        context.Projects.All(project => !HasStreamStoreConfiguration(project, store));

    static bool ReferencesEndpointAssembly(DotNetProjectCompilation candidate, DotNetProjectCompilation endpoint) =>
        candidate.Compilation.SourceModule.ReferencedAssemblySymbols.Any(reference => reference.Identity.Equals(endpoint.Compilation.Assembly.Identity));

    static StreamStoreCalls? ObservePlainStreamHost(MartenStoreRegistration registration)
    {
        var project = registration.Project;
        var tree = registration.Invocation.SyntaxTree;
        if (registration.Marker is not null || !IsStreamHostEntryPoint(project, tree) ||
            TopLevelHostStatements(tree) is not [var create, var register, var use, var addHttp, var build, var map, var run])
        {
            return null;
        }

        var host = new StreamHostSource(project, project.Compilation.GetSemanticModel(tree));
        var builder = HostLocal(create, host, call => IsExactHostCall(call, host, "CreateBuilder", (WebApplication, AspNetCoreAssembly)));
        if (builder is null || !ConfiguresWolverineHttp(use, addHttp, builder, host) || !RunsWolverineHttp((build, map, run), builder, host))
        {
            return null;
        }

        return PlainStoreIntegration(register, registration.Invocation, builder, host) is { } integrate
            ? new(registration.Invocation, integrate) : null;
    }

    static bool IsStreamHostEntryPoint(DotNetProjectCompilation project, SyntaxTree tree) =>
        project.Compilation.GetEntryPoint(CancellationToken.None) is { } entryPoint &&
        entryPoint.Locations.Any(location => location.SourceTree == tree);

    static StatementSyntax[] TopLevelHostStatements(SyntaxTree tree) =>
        tree.GetRoot() is CompilationUnitSyntax unit ? [.. unit.Members.OfType<GlobalStatementSyntax>().Select(member => member.Statement)] : [];

    static ILocalSymbol? HostLocal(StatementSyntax statement, StreamHostSource host, Func<InvocationExpressionSyntax, bool> isInitializer) =>
        statement is LocalDeclarationStatementSyntax { Declaration.Variables: [{ Initializer.Value: InvocationExpressionSyntax invocation } variable] } &&
        isInitializer(invocation) ? host.Model.GetDeclaredSymbol(variable) as ILocalSymbol : null;

    static InvocationExpressionSyntax? PlainStoreIntegration(
        StatementSyntax statement,
        InvocationExpressionSyntax registration,
        ILocalSymbol builder,
        StreamHostSource host)
    {
        if (statement is not ExpressionStatementSyntax { Expression: InvocationExpressionSyntax call } ||
            CallReceiver(call) is not InvocationExpressionSyntax add || add.Span != registration.Span)
        {
            return null;
        }

        return RegistersConnectionStringStore(add, builder, host) &&
            IsExactHostCall(call, host, "IntegrateWithWolverine", (MartenIntegrationExtensions, "Wolverine.Marten")) ? call : null;
    }

    static bool RegistersConnectionStringStore(InvocationExpressionSyntax add, ILocalSymbol builder, StreamHostSource host) =>
        UsesBuilderProperty(add, builder, host, "Services") &&
        add.ArgumentList.Arguments is [{ Expression: LiteralExpressionSyntax literal }] &&
        host.Model.GetConstantValue(literal) is { HasValue: true, Value: string } &&
        IsExactHostCall(add, host, "AddMarten", (MartenRegistrationExtensions, "Marten"), argumentCount: 1);

    static bool ConfiguresWolverineHttp(StatementSyntax use, StatementSyntax addHttp, ILocalSymbol builder, StreamHostSource host) =>
        UsesDefaultWolverine(use, builder, host) && RegistersWolverineHttp(addHttp, builder, host);

    static bool UsesDefaultWolverine(StatementSyntax statement, ILocalSymbol builder, StreamHostSource host) =>
        statement is ExpressionStatementSyntax { Expression: InvocationExpressionSyntax invocation } &&
        UsesBuilderProperty(invocation, builder, host, "Host") &&
        IsExactHostCall(invocation, host, "UseWolverine", ("Wolverine.HostBuilderExtensions", "Wolverine"), argumentCount: 1) &&
        invocation.ArgumentList.Arguments is [{ NameColon: { } argumentName, Expression: { } expression }] &&
        string.Equals(argumentName.Name.Identifier.ValueText, "discovery", StringComparison.Ordinal) &&
        host.Model.GetSymbolInfo(expression).Symbol is IFieldSymbol field &&
        string.Equals(field.Name, "ManualOnly", StringComparison.Ordinal) &&
        IsFrameworkMetadataType(field.ContainingType, "Wolverine.ExtensionDiscovery", "Wolverine", host.Project);

    static bool RegistersWolverineHttp(StatementSyntax statement, ILocalSymbol builder, StreamHostSource host) =>
        statement is ExpressionStatementSyntax { Expression: InvocationExpressionSyntax invocation } &&
        UsesBuilderProperty(invocation, builder, host, "Services") &&
        IsExactHostCall(invocation, host, "AddWolverineHttp", (HttpExtensions, "Wolverine.Http"));

    static bool RunsWolverineHttp((StatementSyntax Build, StatementSyntax Map, StatementSyntax Run) startup, ILocalSymbol builder, StreamHostSource host) =>
        HostLocal(startup.Build, host, call => IsLocalReceiver(CallReceiver(call), builder, host) &&
            IsExactHostCall(call, host, "Build", (WebApplicationBuilder, AspNetCoreAssembly))) is { } app &&
        IsAppCall(startup.Map, app, host, "MapWolverineEndpoints", (HttpExtensions, "Wolverine.Http")) &&
        IsAppCall(startup.Run, app, host, "Run", (WebApplication, AspNetCoreAssembly));

    static bool IsAppCall(StatementSyntax statement, ILocalSymbol app, StreamHostSource host, string name, (string Type, string Assembly) owner) =>
        statement is ExpressionStatementSyntax { Expression: InvocationExpressionSyntax invocation } &&
        IsLocalReceiver(CallReceiver(invocation), app, host) && IsExactHostCall(invocation, host, name, owner);

    static bool UsesBuilderProperty(InvocationExpressionSyntax call, ILocalSymbol builder, StreamHostSource host, string name) =>
        CallReceiver(call) is MemberAccessExpressionSyntax access && IsLocalReceiver(access.Expression, builder, host) &&
        host.Model.GetSymbolInfo(access).Symbol is IPropertySymbol property && string.Equals(property.Name, name, StringComparison.Ordinal) &&
        IsFrameworkMetadataType(property.ContainingType, WebApplicationBuilder, AspNetCoreAssembly, host.Project);

    static bool IsLocalReceiver(ExpressionSyntax? receiver, ILocalSymbol local, StreamHostSource host) =>
        receiver is IdentifierNameSyntax && SymbolEqualityComparer.Default.Equals(host.Model.GetSymbolInfo(receiver).Symbol, local);

    static ExpressionSyntax? CallReceiver(InvocationExpressionSyntax call) =>
        call.Expression is MemberAccessExpressionSyntax access ? access.Expression : null;

    static bool IsExactHostCall(InvocationExpressionSyntax invocation, StreamHostSource host, string name, (string Type, string Assembly) owner, int argumentCount = 0) =>
        invocation.ArgumentList.Arguments.Count == argumentCount && DefinitionOfCall(invocation, host.Model) is { IsGenericMethod: false } method &&
        string.Equals(method.Name, name, StringComparison.Ordinal) && IsFrameworkMetadataType(method.ContainingType, owner.Type, owner.Assembly, host.Project);

    static IMethodSymbol? DefinitionOfCall(ExpressionSyntax expression, SemanticModel model) =>
        expression is InvocationExpressionSyntax && model.GetSymbolInfo(expression).Symbol is IMethodSymbol called ? called.ReducedFrom ?? called : null;

    static bool HasStreamStoreConfiguration(DotNetProjectCompilation project, StreamStoreCalls store) =>
        project.Compilation.SyntaxTrees.Any(tree =>
        {
            var model = project.Compilation.GetSemanticModel(tree);
            return tree.GetRoot().DescendantNodes().OfType<ExpressionSyntax>().Any(expression =>
                !store.Contains(expression) && IsStreamStoreConfiguration(expression, model));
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

    sealed record StreamHostSource(DotNetProjectCompilation Project, SemanticModel Model);

    sealed record StreamStoreCalls(InvocationExpressionSyntax AddMarten, InvocationExpressionSyntax IntegrateWithWolverine)
    {
        public bool Contains(ExpressionSyntax expression) => expression.SyntaxTree == AddMarten.SyntaxTree &&
            (expression.Span == AddMarten.Span || expression.Span == IntegrateWithWolverine.Span);
    }
}
