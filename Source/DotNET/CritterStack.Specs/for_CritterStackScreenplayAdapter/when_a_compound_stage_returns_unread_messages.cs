// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

public class when_a_compound_stage_returns_unread_messages : given.an_unread_consequence_application
{
    DotNetProjectCompilation _project = null!;
    AdapterContribution _result = null!;
    AdapterContribution _independent = null!;

    void Establish() => _project = CreateApplication(
        Case("Before", "public static Wolverine.OutgoingMessages Before(Change command)", "messages"),
        Case("Load", "public static (State, Wolverine.OutgoingMessages) Load(Change command)", "(new State(), messages)", ", State state"),
        Case("Validate", "public static Wolverine.OutgoingMessages Validate(Change command)", "messages"),
        Case("OnException", "public static Wolverine.OutgoingMessages OnException(System.InvalidOperationException exception, Change command)", "messages"),
        Case("After", "public static Wolverine.OutgoingMessages After(Change command)", "messages"),
        Case("AfterCommit", "public static Wolverine.OutgoingMessages AfterCommit(Change command)", "messages"),
        Case("Finally", "public static Wolverine.OutgoingMessages Finally(Change command)", "messages"));

    void Because()
    {
        _result = new CritterStackScreenplayAdapter().Analyze(new([_project]), new());
        _independent = new WolverineScreenplayAdapter().Analyze(new([_project]), new());
    }

    [Fact] void should_compile_the_input() => _project.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();

    [Theory]
    [InlineData("Before", 1)]
    [InlineData("Load", 1)]
    [InlineData("Validate", 1)]
    [InlineData("OnException", 1)]
    [InlineData("After", 0)]
    [InlineData("AfterCommit", 0)]
    [InlineData("Finally", 0)]
    void should_report_only_messages_that_are_sent(string name, int count) =>
        _result.Diagnostics.Count(diagnostic => diagnostic.Code == WolverineDiagnosticCodes.OutgoingMessagesUnresolved && diagnostic.Source?.Path == $"Unread/{name}.cs").ShouldEqual(count);

    [Fact] void should_not_change_the_independent_adapter() => _independent.Diagnostics.Where(diagnostic => diagnostic.Code == WolverineDiagnosticCodes.OutgoingMessagesUnresolved).ShouldBeEmpty();

    static (string Path, string Source) Case(string name, string signature, string value, string extraParameters = "") => (
        $"Unread/{name}.cs",
        $$"""
        namespace Unread.{{name}}Case;
        public record Change(System.Guid Id);
        public record Changed(System.Guid Id);
        public record State;
        public static class ChangeHandler
        {
            {{signature}}
            {
                var messages = new Wolverine.OutgoingMessages();
                messages.Add(new Changed(command.Id));
                return {{value}};
            }

            public static void Handle(Change command{{extraParameters}}) { }
        }
        """);
}
