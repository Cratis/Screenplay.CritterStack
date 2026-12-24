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

    protected static DotNetProjectCompilation ResponseBodyProject() => AggregateProject(Application, ResponseFramework);
}
