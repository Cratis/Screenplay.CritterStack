// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

public class when_an_entry_point_returns_a_side_effect_next_to_a_cascade : given.an_unread_consequence_application
{
    const string Handler =
        """
        namespace Unread.Starting;
        public record Start(System.Guid Id);
        public record Started(System.Guid Id);
        public record WriteFile(string Path) : Wolverine.ISideEffect;
        public static class StartHandler
        {
            public static (Started, WriteFile) Handle(Start command) => (new(command.Id), new(command.Id.ToString()));
        }
        """;

    DotNetProjectCompilation _project = null!;
    AdapterContribution _result = null!;

    void Establish() => _project = CreateApplication(("Unread/Start.cs", Handler));

    void Because() => _result = new CritterStackScreenplayAdapter().Analyze(new([_project]), new());

    [Fact] void should_compile_the_input() => _project.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
    [Fact] void should_keep_the_cascade() => _result.Facts.OfType<RelationshipFact>().Count(fact => fact.Definition.Key.Kind == RelationshipKind.Cascades).ShouldEqual(1);
    [Fact] void should_report_the_omitted_side_effect_once() => _result.Diagnostics.Count(diagnostic => diagnostic.Code == WolverineDiagnosticCodes.SideEffectOmitted).ShouldEqual(1);
}
