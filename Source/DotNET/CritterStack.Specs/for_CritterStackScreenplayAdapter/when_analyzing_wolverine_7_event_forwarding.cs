// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

public class when_analyzing_wolverine_7_event_forwarding : given.a_wolverine_7_event_forwarding_application
{
    string[] _messages = [];

    void Because() => _messages = [.. Contribution.Diagnostics.Where(_ => _.Code == "WOLVERINE0027").Select(_ => _.Message)];

    [Fact] void should_compile_the_fixture() => Project.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(_ => _.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
    [Fact] void should_report_each_subscription_once() => _messages.Length.ShouldEqual(3);
    [Fact] void should_name_the_transformation_from_the_integration() => _messages.ShouldContain(_ => _.Contains("TransformedTo: Forwarding.IncidentCategorised' to 'Forwarding.TryAssignPriority", StringComparison.Ordinal));
    [Fact] void should_name_the_transformation_from_the_core_interface() => _messages.ShouldContain(_ => _.Contains("TransformedTo: Forwarding.IncidentClosed' to 'Forwarding.NotifyReporter", StringComparison.Ordinal));
    [Fact] void should_report_only_the_bare_subscription_as_uncompleted() => _messages.Single(_ => _.Contains("uncompleted", StringComparison.Ordinal)).ShouldContain("Forwarding.IncidentReopened");
}
