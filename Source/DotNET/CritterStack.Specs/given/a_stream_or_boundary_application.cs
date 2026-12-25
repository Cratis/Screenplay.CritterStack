// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.given;

namespace Cratis.CritterStack.Screenplay.given;

/// <summary>Handlers that take an event stream or a consistency boundary and return a collection.</summary>
public abstract class a_stream_or_boundary_application : a_returned_event_collection_application
{
    protected const string Framework = """
        namespace Wolverine.Persistence.EventSourcing { public class DcbModelAttribute : System.Attribute; }
        namespace JasperFx.Events { public interface IEventStream<T> { void AppendOne(object value); } }
        namespace JasperFx.Events.Tags
        {
            public sealed class EventTagQuery
            {
                public static EventTagQuery For<T>(T value) => new();
                public EventTagQuery AndEventsOfType<T>() => this;
            }
            public interface IEventBoundary<out T> where T : class { void AppendOne(object value); }
        }
        """;

    protected const string BoundaryOfOrder = "JasperFx.Events.Tags.IEventBoundary<Order> boundary";

    protected static string StreamHandler(string returns, string body) => $$"""
        [Wolverine.Marten.AggregateHandler]
        public static class CaseHandler
        {
            public static {{returns}} Handle(ShipOrder command, JasperFx.Events.IEventStream<Order> stream) { {{body}} }
        }
        """;

    protected static string BoundaryHandler(string returns, string body, string parameter = "Order order") => $$"""
        public static class CaseHandler
        {
            public static JasperFx.Events.Tags.EventTagQuery Load(ShipOrder command) =>
                JasperFx.Events.Tags.EventTagQuery.For(command.OrderId).AndEventsOfType<ItemPacked>();

            public static {{returns}} Handle(ShipOrder command, [Wolverine.Persistence.EventSourcing.DcbModel] {{parameter}}) { {{body}} }
        }
        """;
}
