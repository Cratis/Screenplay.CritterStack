// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity.given;

/// <summary>Aggregate GET endpoints and sufficient framework surface to vary their workflow.</summary>
public abstract class a_marten_aggregate_query_workflow : a_marten_aggregate_endpoint_workflow
{
    protected const string Read = "[Wolverine.Marten.ReadAggregate] Book book";
    protected const string Get = "[Wolverine.Http.WolverineGet(\"/books/{bookId}\")]";

    const string QueryFramework = """
        namespace Microsoft.Extensions.DependencyInjection { public interface IServiceCollection; }
        namespace Wolverine
        {
            public partial interface IMessageBus
            {
                System.Threading.Tasks.Task InvokeForTenantAsync(
                    string tenantId,
                    object message,
                    System.Threading.CancellationToken cancellation = default,
                    System.TimeSpan? timeout = null);
            }
        }
        namespace Wolverine.Http
        {
            public sealed class WolverineQueryAttribute(string route) : System.Attribute;
            public interface IResult;
            public static class Results { public static IResult Ok(object body) => throw new System.NotImplementedException(); }
        }
        namespace Wolverine.Attributes
        {
            public enum MiddlewareScoping { Anywhere, MessageHandlers, HttpEndpoints }
            public abstract class ScopedMiddlewareAttribute : System.Attribute { public MiddlewareScoping Scoping { get; set; } }
            public class MiddlewareAttribute(params System.Type[] middlewareTypes) : ScopedMiddlewareAttribute;
        }
        namespace Wolverine.Marten
        {
            public static class MartenOps { public static IMartenOp Store<T>(T document) => throw new System.NotImplementedException(); }
        }
        namespace Wolverine.Persistence
        {
            public sealed class EntityAttribute : System.Attribute;
        }
        namespace JasperFx.Events.Aggregation
        {
            [System.AttributeUsage(System.AttributeTargets.Property)]
            public class NaturalKeyAttribute : System.Attribute;
        }
        namespace Marten
        {
            public sealed partial class StoreOptions
            {
                public string? EventModelName { get; set; }
                public Marten.Events.Projections.ProjectionOptions Projections { get; } = new();
            }
            public static class DefaultStoreRegistration
            {
                public static void AddMarten(this Microsoft.Extensions.DependencyInjection.IServiceCollection services, System.Action<StoreOptions> configure) { }
            }
        }
        namespace Marten.Events.Projections
        {
            public class ProjectionOptions { public void Snapshot<T>() { } }
        }
        """;

    const string BookTypes = """
        #nullable enable
        public sealed record BookRegistered(System.Guid Id, string Title);
        public sealed record Book(System.Guid Id, string Title)
        {
            public static Book Create(BookRegistered registered) => new(registered.Id, registered.Title);
        }
        public sealed record BookSummary(string Title);
        public sealed record BookKey(string Value);
        public sealed record BookEnvelope(Book Value)
        {
            public static implicit operator Book(BookEnvelope envelope) => envelope.Value;
        }
        public sealed class CustomReadAttribute : Wolverine.Marten.ReadAggregateAttribute;
        public interface IBookStore : Marten.IDocumentStore;
        """;

    protected static string ReadBook(string result = "Book", string body = "=> book;", string parameters = Read) =>
        $"{Get} public static {result} Get({parameters}) {body}";

    protected static string BookEndpoint(string members, string attributes = "") => $$"""
        {{attributes}}
        public static partial class BookEndpoint
        {
            {{members}}
        }
        """;

    protected static DotNetProjectCompilation QueryProject(string application, params MetadataReference[] references) =>
        AggregateProject($"{BookTypes}\n{application}", EndpointFramework + QueryFramework, references);
}
