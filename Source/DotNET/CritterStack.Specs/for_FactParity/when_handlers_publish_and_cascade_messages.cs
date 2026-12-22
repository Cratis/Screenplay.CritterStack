// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity;

/// <summary>Message handlers without persistence emit the same messages, reactions and effects as the compatibility path.</summary>
public class when_handlers_publish_and_cascade_messages : given.a_native_http_command_comparison
{
    const string Application =
        """
        namespace Wolverine
        {
            public sealed record DeliveryMessage<T>(T Message);
            public class OutgoingMessages : System.Collections.Generic.List<object>;
            public static class DeliveryExtensions
            {
                public static DeliveryMessage<T> DelayedFor<T>(this T message, System.TimeSpan delay) => new(message);
            }
        }
        namespace FactParity
        {
            [Wolverine.WolverineIgnore]
            public sealed class Ignored;
            public sealed record Placed(string Code);
            public sealed record Published(string Code);
            public sealed record Sent(string Code);
            public sealed record Returned(string Code);
            public sealed record Queued(string Code);
            public sealed record Audit(string Code);
            public sealed record Sweep(string Code);
            public static class PublishingHandler
            {
                public static async System.Threading.Tasks.Task Handle(Placed message, Wolverine.IMessageBus bus)
                {
                    await bus.PublishAsync(new Published(message.Code));
                    await bus.SendAsync(new Sent(message.Code));
                }
            }
            public static class ReturningHandler
            {
                public static Returned Handle(Audit message) => new(message.Code);
            }
            public static class OutgoingHandler
            {
                public static Wolverine.OutgoingMessages Handle(Sweep message) => [new Queued(message.Code)];
            }
            public static class BatchedHandler
            {
                public static Returned Handle(Queued[] messages) => new(messages[0].Code);
            }
        }
        """;

    void Because() => Compare(Application);

    [Fact] void should_be_admitted_by_the_real_runner() => IsAdmitted.ShouldBeTrue();
    [Fact] void should_match_the_artifacts() => ArtifactsMatchWithOnlyTheDocumentedDelta().ShouldBeTrue();
    [Fact] void should_match_the_relationships() => Relationships(Public).ShouldEqual(Relationships(Expected));
    [Fact] void should_match_the_diagnostics() => Diagnostics(Public).ShouldEqual(Diagnostics(Expected));
    [Fact] void should_match_the_source() => Public.Source.ShouldEqual(Expected.Source);
}
