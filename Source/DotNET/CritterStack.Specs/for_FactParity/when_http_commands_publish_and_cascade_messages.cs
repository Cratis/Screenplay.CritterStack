// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity;

/// <summary>HTTP commands with message effects match the compatibility path, including two routes sharing one request type.</summary>
public class when_http_commands_publish_and_cascade_messages : given.a_native_http_command_comparison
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
            public sealed record Register(string Code);
            public sealed record Notify(string Code);
            public sealed record Registered(string Code);
            public sealed record Notified(string Code);
            public static class Endpoints
            {
                [Wolverine.Http.WolverinePost("/register")]
                public static System.Threading.Tasks.ValueTask Post(Register command, Wolverine.IMessageBus bus) => bus.PublishAsync(new Registered(command.Code));
                [Wolverine.Http.WolverinePut("/register")]
                public static (string, Registered) Put(Register command) => (command.Code, new Registered(command.Code));
                [Wolverine.Http.WolverinePost("/notify")]
                public static (string, Wolverine.OutgoingMessages) PostNotify(Notify command) => (command.Code, [new Notified(command.Code)]);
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
