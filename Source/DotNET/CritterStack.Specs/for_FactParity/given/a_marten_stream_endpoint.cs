// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using static Cratis.CritterStack.Screenplay.for_FactParity.given.fact_vectors;

namespace Cratis.CritterStack.Screenplay.for_FactParity.given;

/// <summary>HTTP aggregate stream endpoints analyzed against a metadata fixture for the supported contracts.</summary>
public abstract class a_marten_stream_endpoint
{
    protected const string Append = "stream.AppendOne(new OrderPlaced(command.Id));";
    protected const string DefaultStore = "builder.Services.AddMarten(\"Host=localhost\").IntegrateWithWolverine();";
    protected const string BoundStream = "[WriteAggregate] IEventStream<Order> stream";

    const string WebContracts = """
        using Microsoft.AspNetCore.Routing;
        using Microsoft.Extensions.DependencyInjection;
        using Microsoft.Extensions.Hosting;
        namespace Microsoft.AspNetCore.Routing { public interface IEndpointRouteBuilder; }
        namespace Microsoft.AspNetCore.Builder
        {
            public sealed class WebApplication : IEndpointRouteBuilder
            {
                public static WebApplicationBuilder CreateBuilder() => new();
                public void Run(string? url = null) { }
            }
            public sealed class WebApplicationBuilder
            {
                public IServiceCollection Services { get; }
                public IHostBuilder Host { get; }
                public WebApplication Build() => new();
            }
        }
        """;

    const string EventContracts = """
        namespace JasperFx.Events
        {
            public interface IEvent;
            public interface IEvent<T> : IEvent;
            public class Event<T>(T data) : IEvent<T> where T : notnull { public T Data { get; } = data; }
            public interface IEventStream<T>
            {
                void AppendOne(object @event);
                void AppendMany(params object[] events);
                void AppendMany(System.Collections.Generic.IEnumerable<object> events);
            }
        }
        namespace JasperFx.Events.Aggregation { public class NaturalKeyAttribute : System.Attribute; }
        """;

    const string MartenContracts = """
        using Microsoft.Extensions.DependencyInjection;
        namespace Marten;
        public interface IDocumentStore;
        public interface IDocumentSession { void Store<T>(params T[] documents) where T : notnull; }
        public sealed class StoreOptions;
        public static class MartenServiceCollectionExtensions
        {
            public class MartenConfigurationExpression;
            public static MartenConfigurationExpression AddMarten(this IServiceCollection services, string connectionString) => new();
            public static MartenConfigurationExpression AddMarten(this IServiceCollection services, System.Action<StoreOptions> configure) => new();
            public static IServiceCollection ConfigureMarten(this IServiceCollection services, System.Action<StoreOptions> configure) => services;
        }
        """;

    const string WolverineContracts = """
        namespace Wolverine.Attributes { public sealed class MiddlewareAttribute(params System.Type[] types) : System.Attribute; }
        namespace Wolverine
        {
            public enum ExtensionDiscovery { Automatic, ManualOnly }
            public static class HostBuilderExtensions
            {
                public static Microsoft.Extensions.Hosting.IHostBuilder UseWolverine(
                    this Microsoft.Extensions.Hosting.IHostBuilder builder,
                    System.Action<WolverineOptions>? overrides = null,
                    ExtensionDiscovery discovery = ExtensionDiscovery.Automatic) => builder;
            }
            public sealed class WolverineOptions { public Configuration.HandlerDiscovery Discovery { get; } = new(); }
            public interface IMessageBus { System.Threading.Tasks.ValueTask PublishAsync<T>(T message); }
        }
        namespace Wolverine.Configuration
        {
            public sealed class HandlerDiscovery { public HandlerDiscovery IncludeAssembly(System.Reflection.Assembly assembly) => this; }
        }
        namespace Wolverine.Persistence.EventSourcing
        {
            public class WriteModelAttribute : System.Attribute { public System.Type NaturalKey { get; set; } }
        }
        """;

    const string HttpContracts = """
        using Microsoft.AspNetCore.Routing;
        using Microsoft.Extensions.DependencyInjection;
        namespace Wolverine.Http;
        public sealed class WolverinePostAttribute(string route) : System.Attribute;
        public sealed class HttpChain;
        public sealed class WolverineHttpOptions
        {
            public void AddMiddleware<T>(System.Func<HttpChain, bool>? filter = null) { }
        }
        public static class WolverineHttpEndpointRouteBuilderExtensions
        {
            public static IServiceCollection AddWolverineHttp(this IServiceCollection services) => services;
            public static void MapWolverineEndpoints(this IEndpointRouteBuilder endpoints, System.Action<WolverineHttpOptions>? configure = null) { }
        }
        """;

    const string IntegrationContracts = """
        using MartenConfiguration = global::Marten.MartenServiceCollectionExtensions.MartenConfigurationExpression;
        namespace Wolverine.Marten;
        public static class WolverineOptionsMartenExtensions
        {
            public static MartenConfiguration IntegrateWithWolverine(this MartenConfiguration configuration, System.Action<MartenIntegration>? configure = null) => configuration;
        }
        public sealed class MartenIntegration;
        [System.AttributeUsage(System.AttributeTargets.Parameter)]
        public class WriteAggregateAttribute : Wolverine.Persistence.EventSourcing.WriteModelAttribute
        {
            public WriteAggregateAttribute() { }
            public WriteAggregateAttribute(string routeOrParameterName) { }
        }
        public class MartenStoreAttribute(System.Type store) : System.Attribute;
        public class Events : System.Collections.Generic.List<object>;
        """;

    static readonly Lazy<MetadataReference[]> _framework = new(() =>
    {
        var wolverine = Reference("Wolverine", WolverineContracts);
        var web = Reference("Microsoft.AspNetCore", WebContracts);
        var marten = Reference("Marten", MartenContracts);
        return [
            wolverine,
            web,
            Reference("Wolverine.Http", HttpContracts, web),
            Reference("JasperFx.Events", EventContracts),
            marten,
            Reference("Wolverine.Marten", IntegrationContracts, wolverine, marten),
            Reference("ExternalStage", "public static class ExternalStage { public static void Before() { } };")
        ];
    });

    protected static DotNetProjectCompilation Application(
        string endpoint,
        string request = "public sealed record PlaceOrder(System.Guid Id);",
        string model = "System.Guid Id",
        string? store = DefaultStore,
        string declarations = "",
        string shadow = "")
    {
        var application = CSharpSyntaxTree.ParseText(
            $$"""
            using JasperFx.Events;
            using Marten;
            using Microsoft.Extensions.DependencyInjection;
            using Wolverine;
            using Wolverine.Attributes;
            using Wolverine.Http;
            using Wolverine.Marten;

            namespace FactParity;

            {{request}}
            public sealed record Order({{model}});
            public sealed record OrderPlaced(object Id);
            {{declarations}}
            {{endpoint}}
            """,
            path: "/workspace/FactParity/Application.cs");
        var shadowTree = CSharpSyntaxTree.ParseText(shadow, path: "/workspace/FactParity/Shadow.cs");
        return store is null
            ? Project([application, shadowTree], _framework.Value)
            : Executable("FactParity", [Startup("FactParity", store), application, shadowTree], _framework.Value);
    }

    protected static DotNetProjectCompilation HostWithWriteMiddleware(DotNetProjectCompilation endpointProject) => Executable(
        "Host",
        [Startup("Host", DefaultStore, referencesEndpoint: true)],
        [.. _framework.Value, endpointProject.Compilation.ToMetadataReference()]);

    protected static GeneratedScreenplayDefinition Independent(DotNetProjectCompilation project, bool integration = true) =>
        new CritterStackScreenplayGenerator(integration
            ? [new MartenScreenplayAdapter(), new WolverineScreenplayAdapter(), new WolverineMartenScreenplayAdapter()]
            : [new MartenScreenplayAdapter(), new WolverineScreenplayAdapter()]).Generate([project], new() { Domain = "FactParity" });

    protected static GeneratedScreenplayDefinition WithHost(DotNetProjectCompilation endpoints, DotNetProjectCompilation host) =>
        new CritterStackScreenplayGenerator([new MartenScreenplayAdapter(), new WolverineScreenplayAdapter(), new WolverineMartenScreenplayAdapter()])
            .Generate([endpoints, host], new() { Domain = "FactParity" });

    protected static string[] ArtifactNames(GeneratedScreenplayDefinition result, ArtifactKind kind) =>
        [.. result.Graph.Artifacts.Where(artifact => artifact.Key.Kind == kind).SelectMany(artifact => artifact.Variants).Select(variant => variant.Definition.Name)];

    static SyntaxTree Startup(string project, string store, bool referencesEndpoint = false)
    {
        var configure = referencesEndpoint ? "options => options.Discovery.IncludeAssembly(typeof(FactParity.OrderEndpoints).Assembly), " : "";
        var middleware = referencesEndpoint ? "options => options.AddMiddleware<WriteStage>()" : "";
        var stage = referencesEndpoint
            ? "public sealed class WriteStage { public static void Before(IDocumentSession session) => session.Store(new FactParity.OrderPlaced(42)); }"
            : "";
        return CSharpSyntaxTree.ParseText(
            $$"""
            using Marten;
            using Microsoft.AspNetCore.Builder;
            using Microsoft.Extensions.DependencyInjection;
            using Wolverine;
            using Wolverine.Http;
            using Wolverine.Marten;

            var builder = WebApplication.CreateBuilder();
            {{store}}
            builder.Host.UseWolverine({{configure}}discovery: ExtensionDiscovery.ManualOnly);
            builder.Services.AddWolverineHttp();
            var app = builder.Build();
            app.MapWolverineEndpoints({{middleware}});
            app.Run();
            {{stage}}
            """,
            path: $"/workspace/{project}/Program.cs");
    }

    static DotNetProjectCompilation Executable(string name, SyntaxTree[] trees, MetadataReference[] references)
    {
        var compilation = CSharpCompilation.Create(
            name,
            trees,
            [.. SharedPlatformReferences.All, .. references],
            new CSharpCompilationOptions(OutputKind.ConsoleApplication));
        compilation.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
        return new()
        {
            Name = name,
            ProjectPath = $"/workspace/{name}/{name}.csproj",
            SourceRoot = "/workspace",
            Compilation = compilation,
            AuthoredSyntaxTrees = trees.ToHashSet(),
            SourceContext = DotNetSourcePaths.Create(
                $"{name}/{name}",
                new() { Version = 1, DisplayRoot = DotNetSourceDisplayRoot.Workspace, CasePolicy = DotNetSourcePathCasePolicy.Ordinal },
                [.. trees.Select(tree => new DotNetSourceDocument
                {
                    SyntaxTree = tree, ProjectRelativePath = Path.GetFileName(tree.FilePath), WorkspaceRelativePath = $"{name}/{Path.GetFileName(tree.FilePath)}"
                })])
        };
    }

    static MetadataReference Reference(string name, string source, params MetadataReference[] additionalReferences)
    {
        var compilation = CSharpCompilation.Create(
            name,
            [CSharpSyntaxTree.ParseText(source)],
            [.. SharedPlatformReferences.All, .. additionalReferences],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var stream = new MemoryStream();
        compilation.Emit(stream, cancellationToken: TestContext.Current.CancellationToken).Success.ShouldBeTrue();
        return MetadataReference.CreateFromImage(stream.ToArray());
    }
}
