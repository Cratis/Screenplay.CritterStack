// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity;

/// <summary>Unsupported event workflows remain visible without contributing part of a command or event graph.</summary>
public class when_event_sourcing_lacks_generic_source_proof : given.a_wolverine_event_sourcing_comparison
{
    const string Application =
        """
        namespace Wolverine.Http
        {
            public sealed class WolverineFakeAttribute(string route) : System.Attribute;
        }
        namespace Wolverine.Marten
        {
            public class AggregateHandlerAttribute : Wolverine.Persistence.EventSourcing.DeciderFunctionAttribute;
            public class BoundaryModelAttribute : Wolverine.Persistence.EventSourcing.DcbModelAttribute;
        }
        namespace Wolverine.Http.Marten
        {
            public class AggregateAttribute : Wolverine.Persistence.EventSourcing.WriteModelAttribute;
        }
        namespace Marten.Events.Aggregation
        {
            public interface IEventStream<T>
            {
                void AppendOne(object value);
            }
        }
        namespace JasperFx.Events
        {
            public interface IEventStoreOperations
            {
                System.Threading.Tasks.Task<System.Collections.Generic.IReadOnlyList<IEventStream<T>>> FetchManyForWriting<T>(System.Collections.Generic.IReadOnlyList<System.Guid> ids, System.Threading.CancellationToken cancellation = default) where T : class;
            }
        }
        namespace JasperFx.Events.Aggregation
        {
            public class BoundaryAggregateAttribute : System.Attribute;
        }
        namespace FactParity
        {
            using JasperFx.Events;
            using JasperFx.Events.Tags;
            using Wolverine.Persistence.EventSourcing;

            public sealed record Request(System.Guid Id);
            public sealed record State(System.Guid Id);
            public sealed record OtherState(System.Guid Id);
            public sealed record Changed(System.Guid Id);
            [JasperFx.Events.Aggregation.BoundaryAggregate]
            public sealed record StandaloneState(System.Guid Id);

            public static class LegacyHandler
            {
                [Wolverine.Marten.AggregateHandler]
                public static Changed Handle(Request command, State state) => new(command.Id);
            }
            public static class AmbiguousHandler
            {
                [DeciderFunction]
                public static Changed Handle(Request command, State state, OtherState other) => new(command.Id);
            }
            public static class LookalikeEndpoints
            {
                [Wolverine.Http.WolverineFake("/fake")]
                public static Changed Post(Request command, [WriteModel] State state) => new(command.Id);
            }
            public static class MartenEndpoints
            {
                [Wolverine.Http.WolverinePost("/marten")]
                public static Changed Post(Request command, [Wolverine.Http.Marten.Aggregate] State state) => new(command.Id);
            }
            public static class BareHandler
            {
                public static void Handle(Request command, IEventStream<State> stream) => stream.AppendOne(new Changed(command.Id));
            }
            public static class MixedHandler
            {
                public static void Handle(Request command, [WriteModel] IEventStream<State> stream, [WriteModel] Marten.Events.Aggregation.IEventStream<State> second) =>
                    stream.AppendOne(new Changed(command.Id));
            }
            public static class MartenStreamHandler
            {
                public static void Handle(Request command, [WriteModel] Marten.Events.Aggregation.IEventStream<State> stream) =>
                    stream.AppendOne(new Changed(command.Id));
            }
            public static class FetchedHandler
            {
                public static async System.Threading.Tasks.Task Handle(Request command, IEventStoreOperations events)
                {
                    var streams = await events.FetchManyForWriting<State>([command.Id]);
                    foreach (var stream in streams)
                    {
                        stream.AppendOne(new Changed(command.Id));
                    }
                }
            }
            public static class OpaqueHandler
            {
                public static void Handle(Request command, [WriteModel] IEventStream<State> stream) => stream.AppendOne(Unresolved());
                static object Unresolved() => new object();
            }
            public static class BoundaryHandler
            {
                public static EventTagQuery Load(Request command) => EventTagQuery.For(command.Id);
                public static void Handle(Request command, [DcbModel] IEventBoundary<State> boundary) => boundary.AppendOne(new Changed(command.Id));
            }
            public static class LegacyBoundaryHandler
            {
                public static EventTagQuery Load(Request command) => EventTagQuery.For(command.Id);
                public static Changed Handle(Request command, [Wolverine.Marten.BoundaryModel] State state) => new(command.Id);
            }
            public static class MissingQueryHandler
            {
                public static Changed Handle(Request command, [DcbModel] State state) => new(command.Id);
            }
            public static class StandaloneBoundaryHandler
            {
                public static void Handle(Request command, StandaloneState state) { }
            }
            public static class YieldHandler
            {
                [DeciderFunction]
                public static System.Collections.Generic.IEnumerable<Changed> Handle(Request command, State state)
                {
                    yield return new Changed(command.Id);
                }
            }
        }
        """;

    void Because() => Compare($"{EventFramework}\n{Application}");

    [Fact] void should_report_each_unsupported_entry_point_once() => Omissions.Count().ShouldEqual(14);
    [Fact] void should_report_distinct_subjects() => Omissions.Select(_ => _.Subject).Distinct().Count().ShouldEqual(14);
    [Fact] void should_locate_every_omission() => Omissions.All(_ => _.Source is not null).ShouldBeTrue();
    [Fact] void should_not_emit_partial_facts() => Native.Facts.ShouldBeEmpty();
    [Fact] void should_be_admitted_by_the_real_runner() => IsAdmitted.ShouldBeTrue();
}
