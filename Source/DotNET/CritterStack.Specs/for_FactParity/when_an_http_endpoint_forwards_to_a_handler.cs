// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity;

/// <summary>A route that only forwards its command defers to a handler owning it, even one that cannot be emitted yet.</summary>
public class when_an_http_endpoint_forwards_to_a_handler : given.a_native_http_command_comparison
{
    const string Application =
        """
        namespace Wolverine.Persistence
        {
            public interface IStorageAction<T>;
        }
        namespace FactParity
        {
            public sealed record Account(int Id);
            public sealed record Close(int Id);
            public sealed record Ping(int Id);
            public sealed record Ponged(int Id);
            public static class CloseHandler
            {
                public static Wolverine.Persistence.IStorageAction<Account> Handle(Close command) => null!;
            }
            public static class PingHandler
            {
                public static Ponged Handle(Ping command) => new(command.Id);
            }
            public static class Endpoints
            {
                [Wolverine.Http.WolverinePost("/close")]
                public static System.Threading.Tasks.ValueTask Post(Close command, Wolverine.IMessageBus bus) => bus.PublishAsync(command);
                [Wolverine.Http.WolverinePost("/ping")]
                public static System.Threading.Tasks.ValueTask PostPing(Ping command, Wolverine.IMessageBus bus) => bus.PublishAsync(command);
            }
        }
        """;

    void Because() => Compare(Application);

    [Fact] void should_not_invent_the_persisting_command() => Commands(Public).Select(_ => _.Name).ToArray().ShouldEqual(["Ping"]);
    [Fact]
    void should_report_the_forwarding_route() =>
        Native.Diagnostics.Count(_ => _.Code == WolverineDiagnosticCodes.HttpMetadataOmitted && _.Message.Contains("forwards 'Close'")).ShouldEqual(1);
    [Fact]
    void should_report_the_persisting_handler_once() =>
        Native.Diagnostics.Count(_ => _.Code == WolverineFacts.NativeHttpCommandOmittedCode).ShouldEqual(1);
    [Fact] void should_be_admitted_by_the_real_runner() => IsAdmitted.ShouldBeTrue();
}
