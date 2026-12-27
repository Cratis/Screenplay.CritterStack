// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

public class when_stages_schedule_outgoing_messages_at_a_time : given.a_wolverine_attribute_middleware_application
{
    const string Source =
        """
        namespace Schedules
        {
            using Wolverine;
            public record ShipOrder;
            public record ReminderSent;
            public record InvoiceRequested;
            public static class ShipOrderHandler
            {
                public static OutgoingMessages Before(ShipOrder command) =>
                    [new ReminderSent().ScheduledAt(System.DateTimeOffset.UnixEpoch)];
                public static OutgoingMessages Handle(ShipOrder command) =>
                    [new InvoiceRequested().DelayedFor(System.TimeSpan.FromDays(1)).ScheduledAt(System.DateTimeOffset.UnixEpoch),
                     new ReminderSent().ScheduledAt(System.DateTimeOffset.UnixEpoch)];
            }
        }
        """;

    DotNetProjectCompilation _project = null!;
    AdapterContribution _result = null!;

    void Establish() => _project = CreateProject(Source);

    void Because() => _result = Analyze(_project);

    [Fact] void should_compile() => _project.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(_ => _.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
    [Fact]
    void should_list_the_scheduled_messages_as_delayed() => _result.Facts.OfType<RelationshipFact>()
        .Where(_ => _.Definition.Key.Kind == RelationshipKind.Cascades)
        .Select(_ => $"{_.Definition.Key.Target.Value.Split('.')[^1]}:{_.Definition.Key.Discriminator}")
        .Distinct()
        .Order(StringComparer.Ordinal)
        .ShouldEqual(["InvoiceRequested:delayed", "ReminderSent:delayed", "ReminderSent:stage:Before"]);

    [Fact] void should_report_the_omitted_schedule() => _result.Diagnostics.Select(_ => _.Code).ShouldContain(WolverineDiagnosticCodes.DelayedMessageOmitted);
}
