// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.given;

public class an_unread_consequence_application : Specification
{
    protected static readonly string[] UnreadConsequenceCodes = ["WOLVERINE0035", "WOLVERINE0036", "WOLVERINE0037", "WOLVERINE0038"];

    const string FrameworkSource =
        """
        namespace Wolverine
        {
            public class WolverineOptions;
            public interface ISideEffect;
            public class WolverineIgnoreAttribute : System.Attribute;
            public abstract class Saga
            {
                protected void MarkCompleted() { }
            }
            public class OutgoingMessages : System.Collections.Generic.List<object>;
            public class DeliveryMessage<T>;
            public static class DeliveryMessageExtensions
            {
                public static DeliveryMessage<T> DelayedFor<T>(this T message, System.TimeSpan delay) => new();
            }
            public interface IMessageBus
            {
                System.Threading.Tasks.ValueTask PublishAsync<T>(T message);
            }
        }
        namespace Wolverine.Attributes
        {
            [System.AttributeUsage(System.AttributeTargets.Class | System.AttributeTargets.Method)]
            public class MiddlewareAttribute(params System.Type[] types) : System.Attribute;
        }
        namespace Wolverine.Configuration
        {
            public sealed class HandlerDiscovery
            {
                public HandlerDiscovery IncludeType<T>() => this;
            }
        }
        namespace Wolverine.Marten
        {
            public interface IMartenOp : Wolverine.ISideEffect;
            public interface IStartStream : IMartenOp;
            public class Events : System.Collections.Generic.List<object>;
            public class UpdatedAggregate;
            public static class MartenOps
            {
                public static IStartStream StartStream<T>(System.Guid id, params object[] events) => null!;
                public static IMartenOp Store<T>(T document) => null!;
            }
        }
        namespace Wolverine.Persistence
        {
            public interface IStorageAction<T> : Wolverine.ISideEffect;
            public class Insert<T> : IStorageAction<T>;
            public class UnitOfWork<T> : System.Collections.Generic.List<IStorageAction<T>>;
        }
        namespace Wolverine.Http
        {
            public sealed class WolverinePostAttribute(string route) : System.Attribute;
        }
        namespace JasperFx.Events
        {
            public interface IEventOperations
            {
                void Append(System.Guid stream, params object[] events);
                void StartStream(System.Guid stream, params object[] events);
                void AppendOptimistic(System.Guid stream, params object[] events);
            }
            public interface IEventStream<T>
            {
                void AppendOne(object @event);
                void AppendMany(params object[] events);
            }
            public interface IEventStoreOperations : IEventOperations
            {
                System.Threading.Tasks.Task<IEventStream<T>> FetchForWriting<T>(System.Guid id);
                System.Threading.Tasks.Task<IEventStream<T>> FetchForExclusiveWriting<T>(System.Guid id);
                System.Threading.Tasks.Task<IEventStream<T>> FetchManyForWriting<T>(System.Guid id);
                System.Threading.Tasks.Task<T> FetchLatest<T>(System.Guid id);
                System.Threading.Tasks.Task<T> AggregateStreamAsync<T>(System.Guid id);
                System.Threading.Tasks.Task<object> LoadAsync(System.Guid id);
                System.Threading.Tasks.Task<object> FetchStreamAsync(System.Guid id);
                void ArchiveStream(System.Guid streamId);
                System.Threading.Tasks.Task AppendExclusive(System.Guid streamId, params object[] events);
                void UnArchiveStream(System.Guid streamId);
                void TombstoneStream(System.Guid streamId);
                void OverwriteEvent(object @event);
                void CompletelyReplaceEvent(long sequence, object @event);
                System.Threading.Tasks.Task CompactStreamAsync<T>(System.Guid streamId);
                void AssignTagWhere(object expression, object tag);
                System.Threading.Tasks.Task WriteToAggregate<T>(System.Guid id, System.Action<IEventStream<T>> writing);
                System.Threading.Tasks.Task WriteToAggregate<T>(System.Guid id, System.Func<IEventStream<T>, System.Threading.Tasks.Task> writing);
                System.Threading.Tasks.Task WriteExclusivelyToAggregate<T>(System.Guid id, System.Action<IEventStream<T>> writing);
                System.Threading.Tasks.Task WriteExclusivelyToAggregate<T>(System.Guid id, System.Func<IEventStream<T>, System.Threading.Tasks.Task> writing);
            }
        }
        namespace Marten.Events
        {
            public interface IEventStoreOperations : JasperFx.Events.IEventStoreOperations;
        }
        namespace Marten
        {
            public interface IDocumentOperations
            {
                void HardDelete<T>(T document);
                void HardDeleteWhere<T>(System.Func<T, bool> predicate);
            }
            public interface IDocumentSession : IDocumentOperations
            {
                Events.IEventStoreOperations Events { get; }
                System.Threading.Tasks.Task SaveChangesAsync();
                void Store<T>(T document);
                void Delete<T>(T document);
            }
        }
        """;

    protected static DotNetProjectCompilation CreateApplication(params (string Path, string Source)[] files)
    {
        SyntaxTree[] trees =
        [
            CSharpSyntaxTree.ParseText(FrameworkSource, path: "/workspace/Framework.cs"),
            .. files.Select(file => CSharpSyntaxTree.ParseText(file.Source, path: $"/workspace/{file.Path}"))
        ];
        return new()
        {
            Name = "Unread",
            ProjectPath = "/workspace/Unread/Unread.csproj",
            SourceRoot = "/workspace",
            Compilation = CSharpCompilation.Create("Unread", trees, SharedPlatformReferences.All, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)),
            AuthoredSyntaxTrees = trees.ToHashSet()
        };
    }
}
