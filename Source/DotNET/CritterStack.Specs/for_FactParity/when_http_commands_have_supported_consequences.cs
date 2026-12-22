// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity;

/// <summary>HTTP commands preserve ordinary, bus and read-only model consequences.</summary>
public class when_http_commands_have_supported_consequences : given.a_native_http_command_comparison
{
    const string Application =
        """
        namespace FactParity
        {
            public sealed record Simple(string Name);
            public sealed record WithBus(string Name);
            public sealed record Notified(string Name);
            public sealed record Touch(string Note);
            public sealed record Account(System.Guid Id, string Name);
            public static class Endpoints
            {
                [Wolverine.Http.WolverinePost("/simple")]
                public static void Post(Simple command) { }
                [Wolverine.Http.WolverinePost("/bus")]
                public static System.Threading.Tasks.ValueTask PostBus(WithBus command, Wolverine.IMessageBus bus) => bus.PublishAsync(new Notified(command.Name));
                [Wolverine.Http.WolverinePost("/state")]
                public static void PostState(Touch command, [Wolverine.Persistence.EventSourcing.ReadModel] Account account) { }
            }
        }
        """;

    void Because() => Compare(Application);

    [Fact] void should_emit_all_three_commands() => Commands(Public).Select(_ => _.Name).Order(StringComparer.Ordinal).ToArray().ShouldEqual(["Simple", "Touch", "WithBus"]);
    [Fact] void should_emit_the_read() => Native.Facts.OfType<RelationshipFact>().Count(_ => _.Definition.Key.Kind == RelationshipKind.Reads).ShouldEqual(1);
    [Fact] void should_not_report_an_omission() => Native.Diagnostics.ShouldNotContain(_ => _.Code == WolverineDiagnosticCodes.NativeEntryPointOmitted);
    [Fact] void should_be_admitted_by_the_real_runner() => IsAdmitted.ShouldBeTrue();
    [Fact] void should_match_the_artifacts() => ArtifactsMatchWithOnlyTheDocumentedDelta().ShouldBeTrue();
    [Fact] void should_match_the_relationships() => Relationships(Public).ShouldEqual(Relationships(Expected));
    [Fact] void should_match_the_diagnostics() => Diagnostics(Public).ShouldEqual(Diagnostics(Expected));
    [Fact] void should_match_the_source() => Public.Source.ShouldEqual(Expected.Source);
}
