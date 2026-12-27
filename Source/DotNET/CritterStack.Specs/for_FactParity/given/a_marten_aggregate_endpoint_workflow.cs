// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity.given;

/// <summary>HTTP endpoints using the Marten aggregate workflow, seen through the combined and independent public rosters.</summary>
public abstract class a_marten_aggregate_endpoint_workflow : a_marten_aggregate_workflow
{
    protected const string EndpointFramework = """
        namespace Wolverine.Http
        {
            public sealed class WolverineGetAttribute(string route) : System.Attribute;
            [System.AttributeUsage(System.AttributeTargets.Class | System.AttributeTargets.Method)]
            public sealed class EmptyResponseAttribute : System.Attribute;
            [System.AttributeUsage(System.AttributeTargets.Method)]
            public sealed class StreamResponseAttribute : System.Attribute;
            public sealed class WolverineHttpOptions
            {
                public void AddMiddleware<T>() { }
            }
        }
        namespace Wolverine.Http.Marten
        {
            public class AggregateAttribute : Wolverine.Marten.WriteAggregateAttribute;
            [System.AttributeUsage(System.AttributeTargets.Parameter)]
            public class ConsistentAggregateAttribute : Wolverine.Marten.ConsistentAggregateAttribute
            {
                public ConsistentAggregateAttribute() { }
                public ConsistentAggregateAttribute(string? routeOrParameterName) : base(routeOrParameterName) { }
            }
            public sealed class AggregateAttribute<T> : AggregateAttribute;
        }
        namespace Wolverine.Configuration
        {
            public interface IWolverineReturnType;
        }
        namespace Wolverine
        {
            public interface ISideEffect;
            public abstract class Saga;
        }
        namespace Wolverine.Persistence.EventSourcing
        {
            public class EventsToAppend : System.Collections.Generic.List<object>, Wolverine.Configuration.IWolverineReturnType
            {
                public EventsToAppend() { }
                public EventsToAppend(System.Collections.Generic.IEnumerable<object> collection) : base(collection) { }
                public static EventsToAppend operator +(EventsToAppend events, object @event) => events;
            }
        }
        namespace Wolverine.Persistence
        {
            public interface IStorageAction<T>;
        }
        namespace Wolverine.Marten
        {
            public sealed class UpdatedAggregate : Wolverine.Configuration.IWolverineReturnType;
            public class Events : System.Collections.Generic.List<object>, Wolverine.Configuration.IWolverineReturnType
            {
                public Events() { }
                public Events(System.Collections.Generic.IEnumerable<object> collection) : base(collection) { }
                public static Events operator +(Events events, object @event) => events;
            }
            public interface IMartenOp : Wolverine.ISideEffect;
        }
        """;

    protected const string AggregateEndpoints = """
        public sealed record Order(System.Guid Id);
        public sealed record Receipt(System.Guid Id);
        public sealed record ShipOrder(System.Guid OrderId);
        public sealed record CancelOrder(System.Guid OrderId);
        public sealed record PackOrder(System.Guid OrderId);
        public sealed record HoldOrder(System.Guid OrderId);
        public sealed record ReopenOrder(System.Guid OrderId);
        public sealed record ExpediteOrder(System.Guid OrderId);
        public sealed record InspectOrder(System.Guid OrderId);
        public sealed record OrderShipped(System.Guid Id);
        public sealed record OrderCancelled(System.Guid Id);
        public sealed record OrderPacked(System.Guid Id);
        public sealed record OrderHeld(System.Guid Id);
        public sealed record OrderArchived(System.Guid Id);
        public sealed record OrderReopened(System.Guid Id);
        public sealed record OrderExpedited(System.Guid Id);

        public static class ShipEndpoint
        {
            [Wolverine.Http.EmptyResponse, Wolverine.Http.WolverinePost("/ship")]
            public static OrderShipped Post(ShipOrder command, [Wolverine.Http.Marten.Aggregate] Order order) => new(order.Id);
        }
        [Wolverine.Http.EmptyResponse]
        public static class CancelEndpoint
        {
            [Wolverine.Http.WolverinePut("/cancel")]
            public static OrderCancelled Put(CancelOrder command, [Wolverine.Marten.WriteAggregate] Order order) => new(order.Id);
        }
        public static class PackEndpoint
        {
            [Wolverine.Http.WolverinePost("/pack")]
            public static (Receipt, OrderPacked) Post(PackOrder command, [Wolverine.Http.Marten.Aggregate] Order order) =>
                (new(order.Id), new(order.Id));
        }
        public static class HoldEndpoint
        {
            [Wolverine.Http.WolverinePost("/hold")]
            public static (Wolverine.Marten.UpdatedAggregate, OrderHeld) Post(HoldOrder command, [Wolverine.Http.Marten.Aggregate] Order order) =>
                (new(), new(order.Id));
        }
        public static class ArchiveEndpoint
        {
            [Wolverine.Http.EmptyResponse, Wolverine.Http.WolverineDelete("/orders/{orderId}")]
            public static OrderArchived Delete([Wolverine.Http.Marten.Aggregate] Order order) => new(order.Id);
        }
        public static class ReopenEndpoint
        {
            [Wolverine.Marten.AggregateHandler, Wolverine.Http.EmptyResponse, Wolverine.Http.WolverinePost("/reopen")]
            public static OrderReopened Post(ReopenOrder command, Order order) => new(order.Id);
        }
        [Wolverine.Marten.AggregateHandler]
        public static class ExpediteEndpoint
        {
            [Wolverine.Http.EmptyResponse, Wolverine.Http.WolverinePost("/expedite")]
            public static OrderExpedited Post(ExpediteOrder command, Order order) => new(order.Id);
        }
        public static class InspectEndpoint
        {
            [Wolverine.Http.WolverinePost("/inspect")]
            public static Receipt Post(InspectOrder command, [Wolverine.Marten.ReadAggregate] Order order) => new(order.Id);
        }
        """;

    protected static DotNetProjectCompilation EndpointProject(string application, params MetadataReference[] references) =>
        AggregateProject(application, EndpointFramework, references);

    protected static GeneratedScreenplayDefinition[] ComposeInEveryOrder(DotNetProjectCompilation project)
    {
        var marten = new MartenScreenplayAdapter();
        var wolverine = new WolverineScreenplayAdapter();
        var integration = new WolverineMartenScreenplayAdapter();
        IDotNetScreenplayAdapter[][] rosters =
        [
            [marten, wolverine, integration], [marten, integration, wolverine],
            [wolverine, marten, integration], [wolverine, integration, marten],
            [integration, marten, wolverine], [integration, wolverine, marten]
        ];
        return [.. rosters.Select(roster => new CritterStackScreenplayGenerator(roster).Generate([project], new() { Domain = "FactParity" }))];
    }

    protected static string[] ArtifactNames(GeneratedScreenplayDefinition result, ArtifactKind kind) =>
        [.. result.Graph.Artifacts.SelectMany(artifact => artifact.Variants).Select(variant => variant.Definition)
            .Where(definition => definition.Key.Kind == kind).Select(definition => definition.Name).Order(StringComparer.Ordinal)];
}
