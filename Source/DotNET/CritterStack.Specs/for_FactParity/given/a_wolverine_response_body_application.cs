// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity.given;

/// <summary>HTTP endpoints whose first created value Wolverine either writes as the response body or keeps.</summary>
public abstract class a_wolverine_response_body_application : a_marten_aggregate_workflow
{
    const string ResponseFramework = """
        namespace Wolverine.Http
        {
            [System.AttributeUsage(System.AttributeTargets.Class | System.AttributeTargets.Method)]
            public sealed class EmptyResponseAttribute : System.Attribute;
            [System.AttributeUsage(System.AttributeTargets.Method)]
            public sealed class StreamResponseAttribute : System.Attribute;
        }
        namespace Wolverine.Configuration
        {
            public interface IWolverineReturnType;
        }
        namespace Wolverine
        {
            public class OutgoingMessages : System.Collections.Generic.List<object>, Wolverine.Configuration.IWolverineReturnType;
        }
        namespace Wolverine.Marten
        {
            public class Events : System.Collections.Generic.List<object>, Wolverine.Configuration.IWolverineReturnType;
            public class UpdatedAggregate : Wolverine.Configuration.IWolverineReturnType;
        }
        """;

    const string Application = """
        public sealed record Account(System.Guid Id);
        public sealed record Plain(System.Guid AccountId);
        public sealed record OnMethod(System.Guid AccountId);
        public sealed record OnClass(System.Guid AccountId);
        public sealed record OnBaseClass(System.Guid AccountId);
        public sealed record OnOverridden(System.Guid AccountId);
        public sealed record Responding(System.Guid AccountId);
        public sealed record Updating(System.Guid AccountId);
        public sealed record Sending(System.Guid AccountId);
        public sealed record Notifying(System.Guid AccountId);
        public sealed record Handled(System.Guid AccountId);

        public sealed record PlainDone(System.Guid Id);
        public sealed record OnMethodDone(System.Guid Id);
        public sealed record OnClassDone(System.Guid Id);
        public sealed record OnBaseClassDone(System.Guid Id);
        public sealed record OnOverriddenDone(System.Guid Id);
        public sealed record Receipt(System.Guid Id);
        public sealed record RespondingDone(System.Guid Id);
        public sealed record UpdatingDone(System.Guid Id);
        public sealed record SendingDone(System.Guid Id);
        public sealed record Notice(System.Guid Id);
        public sealed record HandledDone(System.Guid Id);

        public static class PlainEndpoint
        {
            [Wolverine.Http.WolverinePost("/plain")]
            public static PlainDone Post(Plain command, [Wolverine.Persistence.EventSourcing.WriteModel] Account account) => new(account.Id);
        }
        public static class OnMethodEndpoint
        {
            [Wolverine.Http.EmptyResponse, Wolverine.Http.WolverinePost("/method")]
            public static OnMethodDone Post(OnMethod command, [Wolverine.Persistence.EventSourcing.WriteModel] Account account) => new(account.Id);
        }
        [Wolverine.Http.EmptyResponse]
        public static class OnClassEndpoint
        {
            [Wolverine.Http.WolverinePost("/class")]
            public static OnClassDone Post(OnClass command, [Wolverine.Persistence.EventSourcing.WriteModel] Account account) => new(account.Id);
        }
        [Wolverine.Http.EmptyResponse]
        public abstract class SilentEndpoint;
        public sealed class OnBaseClassEndpoint : SilentEndpoint
        {
            [Wolverine.Http.WolverinePost("/base")]
            public static OnBaseClassDone Post(OnBaseClass command, [Wolverine.Persistence.EventSourcing.WriteModel] Account account) => new(account.Id);
        }
        public abstract class VirtualEndpoint
        {
            [Wolverine.Http.EmptyResponse]
            public virtual OnOverriddenDone Post(OnOverridden command, [Wolverine.Persistence.EventSourcing.WriteModel] Account account) => new(account.Id);
        }
        public sealed class OnOverriddenEndpoint : VirtualEndpoint
        {
            [Wolverine.Http.WolverinePost("/overridden")]
            public override OnOverriddenDone Post(OnOverridden command, [Wolverine.Persistence.EventSourcing.WriteModel] Account account) => new(account.Id);
        }
        public static class RespondingEndpoint
        {
            [Wolverine.Http.WolverinePost("/responding")]
            public static (Receipt, RespondingDone) Post(Responding command, [Wolverine.Persistence.EventSourcing.WriteModel] Account account) =>
                (new(account.Id), new(account.Id));
        }
        public static class UpdatingEndpoint
        {
            [Wolverine.Http.WolverinePost("/updating")]
            public static (Wolverine.Marten.UpdatedAggregate, UpdatingDone) Post(Updating command, [Wolverine.Persistence.EventSourcing.WriteModel] Account account) =>
                (new(), new(account.Id));
        }
        public static class SendingEndpoint
        {
            [Wolverine.Http.WolverinePost("/sending")]
            public static (Wolverine.OutgoingMessages, SendingDone) Post(Sending command, [Wolverine.Persistence.EventSourcing.WriteModel] Account account) =>
                (new(), new(account.Id));
        }
        [Wolverine.Http.EmptyResponse]
        public static class NotifyingEndpoint
        {
            [Wolverine.Http.WolverinePost("/notifying")]
            public static Notice Post(Notifying command) => new(command.AccountId);
        }
        public static class HandledHandler
        {
            public static HandledDone Handle(Handled command, [Wolverine.Persistence.EventSourcing.WriteModel] Account account) => new(account.Id);
        }
        """;

    const string Sequences = """
        public sealed record Account(System.Guid Id);
        public sealed record Listing(System.Guid AccountId);
        public sealed record Silenced(System.Guid AccountId);
        public sealed record Appending(System.Guid AccountId);
        public sealed record Streaming(System.Guid AccountId);
        public sealed record Flowing(System.Guid AccountId);
        public sealed record Typed(System.Guid AccountId);
        public sealed record Valued(System.Guid AccountId);
        public sealed record Queued(System.Guid AccountId);
        public sealed record Returning(System.Guid AccountId);
        public sealed record ListingDone(System.Guid Id);
        public sealed record SilencedDone(System.Guid Id);
        public sealed record AppendingDone(System.Guid Id);
        public sealed record StreamingDone(System.Guid Id);
        public sealed record FlowingDone(System.Guid Id);
        public sealed record TypedDone(System.Guid Id);
        public readonly record struct ValuedDone(System.Guid Id);
        public sealed record QueuedDone(System.Guid Id);
        public sealed record Returned(System.Guid AccountId);
        public sealed record ReturnedDone(System.Guid Id);
        public sealed record Collected(System.Guid AccountId);
        public sealed record CollectedDone(System.Guid Id);

        public static class ListingEndpoint
        {
            [Wolverine.Http.WolverinePost("/listing")]
            public static System.Collections.Generic.IEnumerable<ListingDone> Post(Listing command, [Wolverine.Persistence.EventSourcing.WriteModel] Account account)
            {
                yield return new ListingDone(account.Id);
            }
        }
        public static class SilencedEndpoint
        {
            [Wolverine.Http.EmptyResponse, Wolverine.Http.WolverinePost("/silenced")]
            public static System.Collections.Generic.IEnumerable<SilencedDone> Post(Silenced command, [Wolverine.Persistence.EventSourcing.WriteModel] Account account)
            {
                yield return new SilencedDone(account.Id);
            }
        }
        public static class AppendingEndpoint
        {
            [Wolverine.Http.WolverinePost("/appending")]
            public static System.Collections.Generic.IEnumerable<object> Post(Appending command, [Wolverine.Persistence.EventSourcing.WriteModel] Account account)
            {
                yield return new AppendingDone(account.Id);
            }
        }
        public static class StreamingEndpoint
        {
            [Wolverine.Http.StreamResponse, Wolverine.Http.WolverinePost("/streaming")]
            public static async System.Collections.Generic.IAsyncEnumerable<object> Post(Streaming command, [Wolverine.Persistence.EventSourcing.WriteModel] Account account)
            {
                yield return new StreamingDone(account.Id);
            }
        }
        public static class FlowingEndpoint
        {
            [Wolverine.Http.WolverinePost("/flowing")]
            public static async System.Collections.Generic.IAsyncEnumerable<object> Post(Flowing command, [Wolverine.Persistence.EventSourcing.WriteModel] Account account)
            {
                yield return new FlowingDone(account.Id);
            }
        }
        public static class TypedEndpoint
        {
            [Wolverine.Http.WolverinePost("/typed")]
            public static async System.Collections.Generic.IAsyncEnumerable<TypedDone> Post(Typed command, [Wolverine.Persistence.EventSourcing.WriteModel] Account account)
            {
                yield return new TypedDone(account.Id);
            }
        }
        public static class ValuedEndpoint
        {
            [Wolverine.Http.WolverinePost("/valued")]
            public static async System.Collections.Generic.IAsyncEnumerable<ValuedDone> Post(Valued command, [Wolverine.Persistence.EventSourcing.WriteModel] Account account)
            {
                yield return new ValuedDone(account.Id);
            }
        }
        public static class QueuedHandler
        {
            public static System.Collections.Generic.IEnumerable<QueuedDone> Handle(Queued command, [Wolverine.Persistence.EventSourcing.WriteModel] Account account)
            {
                yield return new QueuedDone(account.Id);
            }
        }
        public static class ReturnedEndpoint
        {
            [Wolverine.Http.WolverinePost("/returned")]
            public static ReturnedDone Post(Returned command, [Wolverine.Persistence.EventSourcing.WriteModel] Account account) => new(account.Id);
        }
        public static class CollectedEndpoint
        {
            [Wolverine.Http.WolverinePost("/collected")]
            public static (Wolverine.Marten.Events, CollectedDone) Post(Collected command, [Wolverine.Persistence.EventSourcing.WriteModel] Account account) =>
                (new(), new(account.Id));
        }
        """;

    protected static DotNetProjectCompilation ResponseBodyProject() => AggregateProject(Application, ResponseFramework);

    protected static DotNetProjectCompilation ResponseSequenceProject() => AggregateProject(Sequences, ResponseFramework);
}
