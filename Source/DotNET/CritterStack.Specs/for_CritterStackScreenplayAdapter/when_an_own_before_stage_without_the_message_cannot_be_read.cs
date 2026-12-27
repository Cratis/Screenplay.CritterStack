// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

public class when_an_own_before_stage_without_the_message_cannot_be_read : given.a_wolverine_attribute_middleware_application
{
    const string Source =
        """
        namespace Own
        {
            using Wolverine;
            public record ShipOrder;
            public record OrderAudited;
            public static class ShipOrderHandler
            {
                public static OutgoingMessages Before() => Build();
                public static OutgoingMessages Load() => [new OrderAudited()];
                public static void Handle(ShipOrder command) { }
                static OutgoingMessages Build()
                {
                    var messages = new OutgoingMessages();
                    messages.Add(new OrderAudited());
                    return messages;
                }
            }
        }
        """;

    AdapterContribution _combined = null!;
    AdapterContribution _independent = null!;

    void Because()
    {
        var project = CreateProject(Source);
        _combined = Analyze(project);
        _independent = new WolverineScreenplayAdapter().Analyze(new DotNetAnalysisContext([project]), new DotNetAdapterOptions());
    }

    [Fact] void should_report_the_unread_messages_once_in_the_combined_adapter() => _combined.Diagnostics.Count(_ => _.Code == WolverineDiagnosticCodes.OutgoingMessagesUnresolved).ShouldEqual(1);
    [Fact] void should_report_the_handler_as_omitted_in_the_independent_adapter() => _independent.Diagnostics.Count(_ => _.Code == WolverineDiagnosticCodes.NativeEntryPointOmitted).ShouldEqual(1);
    [Fact] void should_not_emit_a_partial_handler_in_the_independent_adapter() => _independent.Facts.OfType<RelationshipFact>().ShouldBeEmpty();
}
