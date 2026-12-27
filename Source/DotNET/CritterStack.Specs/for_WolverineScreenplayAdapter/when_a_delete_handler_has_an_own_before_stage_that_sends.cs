// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.given;

namespace Cratis.CritterStack.Screenplay.for_WolverineScreenplayAdapter;

public class when_a_delete_handler_has_an_own_before_stage_that_sends : a_returned_event_collection_application
{
    const string Outgoing = "namespace Wolverine { public class OutgoingMessages : System.Collections.Generic.List<object>; }";
    const string Sends = "public static Wolverine.OutgoingMessages Before() => [new OrderPacked(System.Guid.Empty)];";

    AdapterContribution _silent = null!;
    AdapterContribution _sending = null!;

    void Because()
    {
        _silent = DeleteHandler("");
        _sending = DeleteHandler(Sends);
    }

    [Fact] void should_emit_a_delete_only_command_when_it_sends_nothing() => Commands(_silent).ShouldEqual(1);
    [Fact] void should_not_emit_a_delete_only_command_when_it_sends() => Commands(_sending).ShouldEqual(0);

    static int Commands(AdapterContribution result) =>
        result.Facts.OfType<ArtifactDeclarationFact>().Count(fact => fact.Definition.Artifact.Kind == ArtifactKind.Command);

    static AdapterContribution DeleteHandler(string before)
    {
        var source = $$"""
            public static class ShipOrderHandler
            {
                {{before}}
                public static void Handle(ShipOrder command, Marten.IDocumentSession session) => session.Delete<Order>(command.OrderId);
            }
            """;
        var project = AggregateProject(Types + source, EndpointFramework + Outgoing);

        return new WolverineScreenplayAdapter().Analyze(new([project]), new());
    }
}
