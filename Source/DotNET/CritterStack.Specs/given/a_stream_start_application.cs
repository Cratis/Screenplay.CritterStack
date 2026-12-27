// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.for_FactParity.given;

namespace Cratis.CritterStack.Screenplay.given;

/// <summary>Message handlers and HTTP endpoints that return a Marten operation.</summary>
public abstract class a_stream_start_application : a_marten_aggregate_endpoint_workflow
{
    protected const string StreamFramework = """
        namespace JasperFx.Events
        {
            public interface IEvent;
        }
        namespace Wolverine
        {
            public class OutgoingMessages : System.Collections.Generic.List<object>, Wolverine.Configuration.IWolverineReturnType;
        }
        namespace Wolverine.Http
        {
            public record CreationResponse(string Url);
        }
        namespace Wolverine.Marten
        {
            public interface ITenantedMartenOp : IMartenOp;
            public interface IStartStream : IMartenOp;
            public class StartStream<T> : ITenantedMartenOp, IStartStream where T : class
            {
                public StartStream<T> With(object[] events) => this;
                public StartStream<T> With(object @event) => this;
                public StartStream<T> With(System.Collections.Generic.IList<object> events) => this;
            }
            public class StartStreamWithoutAggregate : ITenantedMartenOp;
            public class DocumentOp<T> : ITenantedMartenOp;
            public class StreamOp : ITenantedMartenOp;
            public static class MartenOpExtensions
            {
                public static TOp ForTenant<TOp>(this TOp op, string tenantId) where TOp : ITenantedMartenOp => op;
            }
            public static class MartenOps
            {
                public static DocumentOp<T> Store<T>(T document) => new();
                public static DocumentOp<T> Insert<T>(T document) => new();
                public static DocumentOp<T> Update<T>(T document) => new();
                public static DocumentOp<T> Delete<T>(T document) => new();
                public static DocumentOp<T> StoreMany<T>(params T[] documents) => new();
                public static StreamOp Append(System.Guid streamId, params object[] events) => new();
                public static StreamOp ArchiveStream(System.Guid streamId) => new();
                public static StartStreamWithoutAggregate StartStream(System.Guid streamId, params object[] events) => new();
                public static StartStreamWithoutAggregate StartStream(string streamKey, params object[] events) => new();
                public static StartStream<T> StartStream<T>(System.Guid streamId, params object[] events) where T : class => new();
                public static IStartStream StartStream<T>(params object[] events) where T : class => new StartStream<T>();
                public static IStartStream StartStream<T>(string streamKey, params object[] events) where T : class => new StartStream<T>();
                public static StartStream<T> StartStream<T>(System.Guid streamId, string tenantId, params object[] events) where T : class => new();
                public static IStartStream StartStream<T>(string streamKey, string tenantId, params object[] events) where T : class => new StartStream<T>();
            }
        }
        """;

    const string Usings = """
        global using System.Threading.Tasks;
        global using Wolverine;
        global using Wolverine.Marten;
        """;

    // The probe read makes the adapters recognize the application as a Marten application.
    const string Types = """
        namespace FactParity;
        [WolverineIgnore]
        public static class Configuration
        {
            public static object? Read(Marten.IQuerySession session, System.Guid id) => session.Load<object>(id);
        }
        public sealed record PlaceOrder(System.Guid Id);
        public sealed record Order(System.Guid Id);
        public sealed record Invoice(System.Guid Id);
        public sealed record OrderPlaced(System.Guid Id) { public string Note { get; set; } = ""; }
        public sealed record OrderConfirmed(System.Guid Id);
        public sealed record NotifyCustomer(System.Guid Id);
        public sealed record WrappedOrderPlaced(System.Guid Id) : JasperFx.Events.IEvent;

        """;

    /// <summary>A handler class for the command, with the members a case needs.</summary>
    /// <param name="members">The handler members.</param>
    /// <returns>The source.</returns>
    protected static string Handlers(string members) => $"public static partial class PlaceOrderHandler {{ {members} }}";

    protected static string Endpoints(string members) => $"public static class PlaceOrderEndpoint {{ {members} }}";

    /// <summary>An application made of the command, its types and a case.</summary>
    /// <param name="source">The case source.</param>
    /// <returns>The project.</returns>
    protected static DotNetProjectCompilation StreamProject(string source) => fact_vectors.Project(
    [
        CSharpSyntaxTree.ParseText(Usings, path: "/workspace/FactParity/Usings.cs"),
        CSharpSyntaxTree.ParseText(
            $"{Framework}\n{MartenFramework}\n{IntegrationFramework}\n{EndpointFramework}\n{StreamFramework}",
            path: "/workspace/FactParity/Framework.cs"),
        CSharpSyntaxTree.ParseText(Types + source, path: "/workspace/FactParity/Application.cs")
    ]);

    protected static IEnumerable<string> CompilationErrors(DotNetProjectCompilation project) => project.Compilation.GetDiagnostics()
        .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
        .Select(diagnostic => diagnostic.ToString());

    protected static AdapterContribution Analyze(IDotNetScreenplayAdapter adapter, DotNetProjectCompilation project) =>
        adapter.Analyze(new([project]), new());

    protected static string[] Declared(AdapterContribution contribution, ArtifactKind kind) =>
    [
        .. contribution.Facts.OfType<ArtifactDeclarationFact>()
            .Where(fact => fact.Definition.Artifact.Kind == kind)
            .Select(fact => fact.Definition.Name)
            .Distinct()
            .Order(StringComparer.Ordinal)
    ];

    protected static string[] ListedEvents(AdapterContribution contribution) =>
    [
        .. contribution.Facts.OfType<ArtifactFact>()
            .Where(fact => fact.Definition.Key.Kind == ArtifactKind.Event)
            .Select(fact => fact.Definition.Name)
            .Distinct()
            .Order(StringComparer.Ordinal)
    ];

    protected static string[] Targets(AdapterContribution contribution, RelationshipKind kind) =>
    [
        .. contribution.Facts.OfType<RelationshipFact>()
            .Where(fact => fact.Definition.Key.Kind == kind)
            .Select(fact => fact.Definition.Key.Target.Value.Split('.')[^1])
    ];
}
