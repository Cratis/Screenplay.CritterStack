// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

public class when_registered_middleware_validates_with_unread_messages : given.a_wolverine_attribute_middleware_application
{
    [Theory]
    [InlineData("", 1)]
    [InlineData("public static void Finally() { }", 0)]
    void should_report_only_messages_that_are_sent(string finallyMethod, int count)
    {
        var project = CreateProject($$"""
            namespace Registered
            {
                using Wolverine;
                public record ShipOrder;
                public record OrderAudited;
                public static class ShipOrderHandler { public static void Handle(ShipOrder command) { } }
                public sealed class Audit
                {
                    public static OutgoingMessages Validate() => Build();
                    {{finallyMethod}}
                    static OutgoingMessages Build()
                    {
                        var messages = new OutgoingMessages();
                        messages.Add(new OrderAudited());
                        return messages;
                    }
                }
                public static class Configuration
                {
                    public static void Configure(WolverineOptions options) => options.Policies.AddMiddleware(typeof(Audit));
                }
            }
            """);
        project.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(_ => _.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();

        var result = Analyze(project);

        result.Diagnostics.Count(_ => _.Code == WolverineDiagnosticCodes.OutgoingMessagesUnresolved).ShouldEqual(count);
    }
}
