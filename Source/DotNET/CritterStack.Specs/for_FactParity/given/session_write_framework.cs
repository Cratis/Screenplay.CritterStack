// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity.given;

/// <summary>Minimal framework contracts used as metadata for the session write scenarios.</summary>
/// <remarks>Hosting contracts come from the shared platform references.</remarks>
static class session_write_framework
{
    internal const string Source = """
        using System;
        using System.Collections.Generic;
        using System.Threading;
        using System.Threading.Tasks;

        namespace Wolverine
        {
            public enum ExtensionDiscovery { Automatic }
            public class Saga;
            public interface IMessageBus;
            public interface IWolverineExtension { void Configure(WolverineOptions options); }
            public interface IPolicies
            {
                void AutoApplyTransactions();
                void AutoApplyTransactions(Persistence.IdempotencyStyle idempotency);
            }
            public class WolverineOptions { public IPolicies Policies => null; }
            public static class HostBuilderExtensions
            {
                public static Microsoft.Extensions.Hosting.IHostBuilder UseWolverine(
                    this Microsoft.Extensions.Hosting.IHostBuilder builder,
                    Action<WolverineOptions> configure = null,
                    ExtensionDiscovery discovery = ExtensionDiscovery.Automatic) => builder;
            }
        }
        namespace Wolverine.Persistence { public enum IdempotencyStyle { None } }
        namespace Wolverine.Attributes
        {
            public class TransactionalAttribute : Attribute;
            public class NonTransactionalAttribute : Attribute;
            public class WolverineIgnoreAttribute : Attribute;
        }
        namespace Wolverine.Http { public sealed class WolverinePostAttribute(string route) : Attribute; }
        namespace Wolverine.Marten
        {
            public class AggregateHandlerAttribute : Attribute;
            public class WriteAggregateAttribute : Attribute;
            public class MartenStoreAttribute(Type store) : Attribute;
            public interface IMartenOp;
            public class Events : List<object>;
            public static class MartenOps { public static IMartenOp Store<T>(T document) => null; }
            public static class WolverineOptionsMartenExtensions
            {
                public static global::Marten.MartenServiceCollectionExtensions.MartenConfigurationExpression IntegrateWithWolverine(
                    this global::Marten.MartenServiceCollectionExtensions.MartenConfigurationExpression configuration) => configuration;
            }
        }
        namespace Marten
        {
            public static class SessionExtensions { public static void UseSession(this IDocumentSession session) { } }
            public class ServiceCollection;
            public interface IDocumentStore;
            public interface IQuerySession
            {
                Events.IQueryEventStore Events { get; }
                T Load<T>(Guid id) where T : class;
            }
            public interface IDocumentOperations : IQuerySession
            {
                new Events.IEventStoreOperations Events { get; }
                void Store<T>(IEnumerable<T> entities) where T : notnull;
                void Store<T>(params T[] entities) where T : notnull;
                void Insert<T>(params T[] documents) where T : notnull;
                void Update<T>(params T[] documents) where T : notnull;
                void StoreObjects(IEnumerable<object> documents);
                void Delete<T>(Guid id) where T : notnull;
            }
            public interface ITenantOperations : IDocumentOperations;
            public interface IDocumentSession : IDocumentOperations
            {
                Task SaveChangesAsync(CancellationToken token = default);
                ITenantOperations ForTenant(string tenantId);
            }
            public static class MartenServiceCollectionExtensions
            {
                public class MartenConfigurationExpression;
                public static MartenConfigurationExpression AddMarten(this ServiceCollection services, string connectionString) => new();
            }
        }
        namespace Marten.Events
        {
            public interface IQueryEventStore;
            public interface IEventStoreOperations : JasperFx.Events.IEventOperations, IQueryEventStore
            {
                Task<object> FetchForWriting<T>(Guid id);
                Task AppendExclusive(Guid id, params object[] events);
                Task AppendOptimistic(Guid id, params object[] events);
            }
        }
        namespace JasperFx.Events
        {
            public class StreamAction;
            public interface IEventOperations
            {
                StreamAction Append(Guid stream, params object[] events);
                StreamAction Append(string stream, params object[] events);
                StreamAction Append(Guid stream, long expectedVersion, params object[] events);
                StreamAction Append(string tenantId, Guid stream, params object[] events);
                StreamAction Append(Guid stream, IEnumerable<object> events);
                StreamAction StartStream<T>(Guid id, params object[] events) where T : class;
                StreamAction StartStream<T>(string id, params object[] events) where T : class;
                StreamAction StartStream<T>(params object[] events) where T : class;
                StreamAction StartStream(Type aggregateType, Guid id, params object[] events);
            }
        }
        namespace JasperFx.Events.Tags { public interface IEventBoundary<T>; }
        namespace JasperFx.Events.Aggregation
        {
            public class NaturalKeyAttribute : Attribute;
        }
        """;
}
