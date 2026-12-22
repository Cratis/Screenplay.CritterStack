// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

public class when_a_compound_stage_returns_a_side_effect : given.an_unread_consequence_application
{
    DotNetProjectCompilation _project = null!;
    AdapterContribution _result = null!;

    void Establish() => _project = CreateApplication(
        Case("Before", "Before(Change command)"),
        Case("Validate", "Validate(Change command)"),
        Case("After", "After(Change command)"),
        Case("OnException", "OnException(System.InvalidOperationException exception, Change command)"));

    void Because() => _result = new CritterStackScreenplayAdapter().Analyze(new([_project]), new());

    [Fact] void should_compile_the_input() => _project.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
    [Fact] void should_not_report_a_side_effect() => _result.Diagnostics.Where(diagnostic => diagnostic.Code == WolverineDiagnosticCodes.SideEffectOmitted).ShouldBeEmpty();

    static (string Path, string Source) Case(string name, string signature) => (
        $"Unread/{name}.cs",
        $$"""
        namespace Unread.{{name}}Case;
        public record Change(System.Guid Id);
        public class Audit : Wolverine.ISideEffect;
        public static class ChangeHandler
        {
            public static Audit {{signature}} => new();

            public static void Handle(Change command) { }
        }
        """);
}
