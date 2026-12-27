// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

public class when_a_failure_stage_has_an_unconventional_name : given.a_wolverine_attribute_middleware_application
{
    const string Source =
        """
        namespace Wolverine.Attributes
        {
            public class WolverineOnExceptionAttribute : ScopedMiddlewareAttribute;
        }
        namespace Failures
        {
            using Wolverine;
            using Wolverine.Attributes;
            public record ShipOrder;
            public record OrderFailed;
            public static class ShipOrderHandler
            {
                [WolverineOnException]
                public static OutgoingMessages Recover(System.InvalidOperationException exception, ShipOrder command) => [new OrderFailed()];
                public static void Handle(ShipOrder command, Marten.IDocumentSession session) => session.Store(command);
            }
        }
        """;

    DotNetProjectCompilation _project = null!;
    AdapterContribution _result = null!;

    void Establish() => _project = CreateProject(Source);

    void Because() => _result = Analyze(_project);

    [Fact] void should_compile() => _project.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(_ => _.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
    [Fact] void should_report_the_failure_stage() => _result.Diagnostics.Count(_ => _.Code == WolverineDiagnosticCodes.FailureStageConditionOmitted).ShouldEqual(1);
    [Fact] void should_not_list_the_message_as_sent() => _result.Facts.OfType<RelationshipFact>().Where(_ => _.Definition.Key.Kind == RelationshipKind.Cascades).ShouldBeEmpty();
}
