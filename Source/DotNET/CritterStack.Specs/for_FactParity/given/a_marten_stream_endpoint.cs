// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using static Cratis.CritterStack.Screenplay.for_FactParity.given.fact_vectors;

namespace Cratis.CritterStack.Screenplay.for_FactParity.given;

/// <summary>HTTP aggregate stream endpoints analyzed against a metadata fixture for the supported contracts.</summary>
public abstract class a_marten_stream_endpoint
{
    protected const string Append = "stream.AppendOne(new OrderPlaced(command.Id));";
    protected const string DefaultStore = "services.AddMarten(\"Host=localhost\").IntegrateWithWolverine();";
    protected const string BoundStream = "[WriteAggregate] IEventStream<Order> stream";

    const string EventContracts = """
        namespace JasperFx.Events
        {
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
        public interface IDocumentSession;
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
            public sealed class WolverineOptions;
            public interface IMessageBus { System.Threading.Tasks.ValueTask PublishAsync<T>(T message); }
        }
        namespace Wolverine.Persistence.EventSourcing
        {
            public class WriteModelAttribute : System.Attribute { public System.Type NaturalKey { get; set; } }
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
        var marten = Reference("Marten", MartenContracts);
        return [
            wolverine,
            Reference("Wolverine.Http", "namespace Wolverine.Http { public sealed class WolverinePostAttribute(string route) : System.Attribute; }"),
            Reference("JasperFx.Events", EventContracts),
            marten,
            Reference("Wolverine.Marten", IntegrationContracts, wolverine, marten),
            Reference("ExternalStage", "public static class ExternalStage { public static void Before() { } };")
        ];
    });

    protected static DotNetProjectCompilation Application(
        string endpoint,
        string request = "System.Guid Id",
        string model = "System.Guid Id",
        string store = DefaultStore,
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

            public sealed record PlaceOrder({{request}});
            public sealed record Order({{model}});
            public sealed record OrderPlaced(object Id);
            public static class Configuration
            {
                public static void Configure(IServiceCollection services)
                {
                    {{store}}
                }
            }

            {{declarations}}
            {{endpoint}}
            """,
            path: "/workspace/FactParity/Application.cs");
        var shadowTree = CSharpSyntaxTree.ParseText(shadow, path: "/workspace/FactParity/Shadow.cs");
        return Project([application, shadowTree], _framework.Value);
    }

    protected static GeneratedScreenplayDefinition Independent(DotNetProjectCompilation project, bool integration = true) =>
        new CritterStackScreenplayGenerator(integration
            ? [new MartenScreenplayAdapter(), new WolverineScreenplayAdapter(), new WolverineMartenScreenplayAdapter()]
            : [new MartenScreenplayAdapter(), new WolverineScreenplayAdapter()]).Generate([project], new() { Domain = "FactParity" });

    protected static string[] ArtifactNames(GeneratedScreenplayDefinition result, ArtifactKind kind) =>
        [.. result.Graph.Artifacts.Where(artifact => artifact.Key.Kind == kind).SelectMany(artifact => artifact.Variants).Select(variant => variant.Definition.Name)];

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
