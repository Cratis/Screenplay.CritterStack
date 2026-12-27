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
            public class StoreDoc<T> : ITenantedMartenOp where T : notnull;
            public class InsertDoc<T> : ITenantedMartenOp where T : notnull;
            public class UpdateDoc<T> : ITenantedMartenOp where T : notnull;
            public class DeleteDoc<T> : ITenantedMartenOp where T : notnull;
            public class DeleteDocById<T> : ITenantedMartenOp where T : notnull;
            public class StoreManyDocs<T> : ITenantedMartenOp where T : notnull;
            public class StoreObjects : ITenantedMartenOp;
            public class DeleteDocWhere<T> : ITenantedMartenOp where T : notnull;
            public class HardDeleteDocById<T> : ITenantedMartenOp where T : notnull;
            public class HardDeleteDocWhere<T> : ITenantedMartenOp where T : notnull;
            public class UndoDeleteDocWhere<T> : ITenantedMartenOp where T : notnull;
            public class UpdateDocExpectedVersion<T> : ITenantedMartenOp where T : notnull;
            public class UpdateDocRevision<T> : ITenantedMartenOp where T : notnull;
            public class NoOp : IMartenOp;
            public class StreamOp : ITenantedMartenOp;
            public static class MartenOpExtensions
            {
                public static TOp ForTenant<TOp>(this TOp op, string tenantId) where TOp : ITenantedMartenOp => op;
            }
            public static class MartenOps
            {
                public static StoreDoc<T> Store<T>(T document) where T : notnull => new();
                public static InsertDoc<T> Insert<T>(T document) where T : notnull => new();
                public static UpdateDoc<T> Update<T>(T document) where T : notnull => new();
                public static DeleteDoc<T> Delete<T>(T document) where T : notnull => new();
                public static DeleteDocById<T> Delete<T>(string id) where T : notnull => new();
                public static DeleteDocById<T> Delete<T>(System.Guid id) where T : notnull => new();
                public static DeleteDocById<T> Delete<T>(int id) where T : notnull => new();
                public static DeleteDocById<T> Delete<T>(long id) where T : notnull => new();
                public static DeleteDocById<T> Delete<T>(object id) where T : notnull => new();
                public static StoreManyDocs<T> StoreMany<T>(params T[] documents) where T : notnull => new();
                public static StoreDoc<T> Store<T>(T document, string tenantId) where T : notnull => new();
                public static InsertDoc<T> Insert<T>(T document, string tenantId) where T : notnull => new();
                public static UpdateDoc<T> Update<T>(T document, string tenantId) where T : notnull => new();
                public static DeleteDoc<T> Delete<T>(T document, string tenantId) where T : notnull => new();
                public static DeleteDocById<T> Delete<T>(string id, string tenantId) where T : notnull => new();
                public static DeleteDocById<T> Delete<T>(System.Guid id, string tenantId) where T : notnull => new();
                public static DeleteDocById<T> Delete<T>(int id, string tenantId) where T : notnull => new();
                public static DeleteDocById<T> Delete<T>(long id, string tenantId) where T : notnull => new();
                public static StoreManyDocs<T> StoreMany<T>(string tenantId, params T[] documents) where T : notnull => new();
                public static DeleteDocWhere<T> DeleteWhere<T>(System.Linq.Expressions.Expression<System.Func<T, bool>> expression) where T : notnull => new();
                public static DeleteDocWhere<T> DeleteWhere<T>(System.Linq.Expressions.Expression<System.Func<T, bool>> expression, string tenantId) where T : notnull => new();
                public static HardDeleteDocById<T> HardDelete<T>(System.Guid id) where T : notnull => new();
                public static HardDeleteDocWhere<T> HardDeleteWhere<T>(System.Linq.Expressions.Expression<System.Func<T, bool>> filter) where T : notnull => new();
                public static UndoDeleteDocWhere<T> UndoDeleteWhere<T>(System.Linq.Expressions.Expression<System.Func<T, bool>> expression) where T : notnull => new();
                public static UpdateDocExpectedVersion<T> UpdateExpectedVersion<T>(T document, System.Guid version) where T : notnull => new();
                public static UpdateDocRevision<T> UpdateRevision<T>(T document, long revision) where T : notnull => new();
                public static StoreObjects StoreObjects(params object[] documents) => new();
                public static StoreObjects StoreObjects(string tenantId, params object[] documents) => new();
                public static NoOp Nothing() => new();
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
