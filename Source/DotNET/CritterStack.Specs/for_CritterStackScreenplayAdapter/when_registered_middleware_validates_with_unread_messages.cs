// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

public class when_registered_middleware_validates_with_unread_messages : given.a_wolverine_attribute_middleware_application
{
    DotNetProjectCompilation _project = null!;
    DotNetProjectCompilation _wrapped = null!;
    AdapterContribution _result = null!;
    AdapterContribution _wrappedResult = null!;

    void Establish()
    {
        _project = Application("");
        _wrapped = Application("public static void Finally() { }");
    }

    void Because()
    {
        _result = Analyze(_project);
        _wrappedResult = Analyze(_wrapped);
    }

    [Fact] void should_compile_the_input() => Errors(_project).ShouldBeEmpty();
    [Fact] void should_compile_the_input_with_a_finally_method() => Errors(_wrapped).ShouldBeEmpty();
    [Fact] void should_report_messages_that_are_sent() => Unresolved(_result).ShouldEqual(1);
    [Fact] void should_not_report_messages_a_finally_method_keeps_from_being_sent() => Unresolved(_wrappedResult).ShouldEqual(0);

    static IEnumerable<Diagnostic> Errors(DotNetProjectCompilation project) =>
        project.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(_ => _.Severity == DiagnosticSeverity.Error);

    static int Unresolved(AdapterContribution result) =>
        result.Diagnostics.Count(_ => _.Code == WolverineDiagnosticCodes.OutgoingMessagesUnresolved);

    static DotNetProjectCompilation Application(string finallyMethod) => CreateProject($$"""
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
}
