// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.given;

public class a_wolverine_7_event_forwarding_application : an_event_forwarding_application
{
    // Wolverine V7.1.1: the core forwarding types replace the Wolverine.Marten copies.
    protected override string Framework =>
        """
        namespace Wolverine { public class WolverineOptions; }
        namespace Marten.Events { public interface IEvent<T> { T Data { get; } } }
        namespace Wolverine.Persistence.EventSourcing.Forwarding
        {
            public interface IEventForwarding { EventForwardingTransform<T> SubscribeToEvent<T>() where T : notnull; }
            public class EventForwardingTransform<T> where T : notnull
            {
                public void TransformedTo<TDestination>(System.Func<global::Marten.Events.IEvent<T>, TDestination> transform) { }
            }
        }
        namespace Wolverine.Marten
        {
            using Wolverine.Persistence.EventSourcing.Forwarding;
            public class MartenIntegration : IEventForwarding
            {
                public EventForwardingTransform<T> SubscribeToEvent<T>() where T : notnull => new();
            }
        }
        """;

    protected override string Application =>
        """
        namespace Forwarding;
        public record IncidentCategorised(string Id);
        public record IncidentClosed(string Id);
        public record IncidentReopened(string Id);
        public record TryAssignPriority(string Id);
        public record NotifyReporter(string Id);
        public static class Configuration
        {
            public static void Configure(
                Wolverine.Marten.MartenIntegration integration,
                Wolverine.Persistence.EventSourcing.Forwarding.IEventForwarding forwarding)
            {
                integration.SubscribeToEvent<IncidentCategorised>().TransformedTo(e => new TryAssignPriority(e.Data.Id));
                forwarding.SubscribeToEvent<IncidentClosed>().TransformedTo(e => new NotifyReporter(e.Data.Id));
                forwarding.SubscribeToEvent<IncidentReopened>();
            }
        }
        """;
}
