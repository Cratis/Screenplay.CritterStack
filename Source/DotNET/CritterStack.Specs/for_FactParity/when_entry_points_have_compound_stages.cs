// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity;

/// <summary>Compound stages of handlers and endpoints cascade and report as on the compatibility path.</summary>
public class when_entry_points_have_compound_stages : given.a_native_http_command_comparison
{
    const string Application =
        """
        namespace FactParity
        {
            public sealed record Ship(string Code);
            public sealed record Pack(string Code);
            public sealed record Shipped(string Code);
            public sealed record Packed(string Code);
            public static class ShipHandler
            {
                public static void Handle(Ship message) { }
                public static System.Threading.Tasks.ValueTask After(Ship message, Wolverine.IMessageBus bus) => bus.PublishAsync(new Shipped(message.Code));
            }
            public static class PackEndpoint
            {
                [Wolverine.Http.WolverinePost("/pack")]
                public static void Post(Pack command) { }
                public static System.Threading.Tasks.ValueTask After(Pack command, Wolverine.IMessageBus bus) => bus.PublishAsync(new Packed(command.Code));
            }
        }
        """;

    void Because() => Compare(Application);

    [Fact] void should_publish_from_both_stages() => Native.Facts.OfType<RelationshipFact>().Count(_ => _.Definition.Key.Kind == RelationshipKind.Publishes).ShouldEqual(2);
    [Fact] void should_report_both_stages() => Native.Diagnostics.Count(_ => _.Code == WolverineDiagnosticCodes.CompoundStageOmitted).ShouldEqual(2);
    [Fact] void should_be_admitted_by_the_real_runner() => IsAdmitted.ShouldBeTrue();
    [Fact] void should_match_the_artifacts() => ArtifactsMatchWithOnlyTheDocumentedDelta().ShouldBeTrue();
    [Fact] void should_match_the_relationships() => Relationships(Public).ShouldEqual(Relationships(Expected));
    [Fact] void should_match_the_diagnostics() => Diagnostics(Public).ShouldEqual(Diagnostics(Expected));
    [Fact] void should_match_the_source() => Public.Source.ShouldEqual(Expected.Source);
}
