// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

/// <summary>Wolverine honors the delay on a message a before stage returns, which the model cannot show.</summary>
public class when_a_stage_delays_an_outgoing_message : given.an_unread_consequence_application
{
    const string Delayed = "[Wolverine.DeliveryMessageExtensions.DelayedFor(new OrderAudited(), System.TimeSpan.FromDays(1))]";
    const string Immediate = "[new OrderAudited()]";

    DotNetProjectCompilation _project = null!;
    AdapterContribution _result = null!;
    AdapterContribution _independent = null!;

    void Establish() => _project = CreateApplication(
        Case("Before", $"public static Wolverine.OutgoingMessages Before(Change command) => {Delayed};"),
        Case("Load", $"public static Wolverine.OutgoingMessages Load() => {Delayed};"),
        Case("Validate", $"public static Wolverine.OutgoingMessages Validate(Change command) => {Delayed};"),
        Case("SentNowByHandler", $"public static Wolverine.OutgoingMessages Before(Change command) => {Delayed};", handlerResult: Immediate),
        Case("Immediate", $"public static Wolverine.OutgoingMessages Before(Change command) => {Immediate};"),
        Case("After", $"public static Wolverine.OutgoingMessages After(Change command) => {Delayed};"));

    void Because()
    {
        _result = new CritterStackScreenplayAdapter().Analyze(new([_project]), new());
        _independent = new WolverineScreenplayAdapter().Analyze(new([_project]), new());
    }

    static int WarningsFor(AdapterContribution result, string name) =>
        result.Diagnostics.Count(diagnostic => diagnostic.Code == WolverineDiagnosticCodes.DelayedMessageOmitted && diagnostic.Source?.Path == $"Delayed/{name}.cs");

    [Fact] void should_compile_the_input() => _project.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();

    [Theory]
    [InlineData("Before", 1)]
    [InlineData("Load", 1)]
    [InlineData("Validate", 1)]
    [InlineData("SentNowByHandler", 1)]
    [InlineData("Immediate", 0)]
    [InlineData("After", 0)]
    void should_report_each_delayed_message_a_stage_sends(string name, int count) => WarningsFor(_result, name).ShouldEqual(count);

    [Theory]
    [InlineData("Before", 1)]
    [InlineData("Immediate", 0)]
    void should_report_delayed_stage_messages_from_the_independent_adapter(string name, int count) => WarningsFor(_independent, name).ShouldEqual(count);

    static (string Path, string Source) Case(string name, string stage, string handlerResult = "[]") => (
        $"Delayed/{name}.cs",
        $$"""
        namespace Delayed.{{name}}Case;
        public record Change(System.Guid Id);
        public record OrderAudited;
        public static class ChangeHandler
        {
            {{stage}}
            public static Wolverine.OutgoingMessages Handle(Change command) => {{handlerResult}};
        }
        """);
}
