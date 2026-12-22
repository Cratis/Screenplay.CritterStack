// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

public class when_ordinary_compound_stages_are_analyzed : given.an_unread_consequence_application
{
    const string Application =
        """
        namespace Unread.Ordinary;
        public record Change(System.Guid Id);
        public record Changed(System.Guid Id);
        public record State(System.Guid Id);
        public static class ChangeHandler
        {
            public static System.Threading.Tasks.Task<State> LoadAsync(Change command, Marten.IDocumentSession session) =>
                session.Events.FetchLatest<State>(command.Id);

            public static Wolverine.OutgoingMessages Before(Change command) => [new Changed(command.Id)];

            [Wolverine.WolverineIgnore]
            public static void Before(Change command, Marten.IDocumentSession session) => session.HardDelete(command);

            [Wolverine.WolverineIgnore]
            public static void Validate(Change command, Marten.IDocumentSession session) => session.HardDelete(command);

            public static void Handle(Change command, State state) { }
        }
        public record Replace(System.Guid Id);
        public abstract class ReplaceStages
        {
            [Wolverine.WolverineIgnore]
            public virtual void Before(Replace command, Marten.IDocumentSession session) { }
        }
        public class ReplaceHandler : ReplaceStages
        {
            public override void Before(Replace command, Marten.IDocumentSession session) => session.HardDelete(command);

            public void Handle(Replace command) { }
        }
        """;

    DotNetProjectCompilation _project = null!;
    AdapterContribution _result = null!;

    void Establish() => _project = CreateApplication(("Unread/Ordinary.cs", Application));

    void Because() => _result = new CritterStackScreenplayAdapter().Analyze(new([_project]), new());

    [Fact] void should_compile_the_input() => _project.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
    [Fact] void should_not_report_unread_consequences() => _result.Diagnostics.Where(diagnostic => UnreadConsequenceCodes.Contains(diagnostic.Code, StringComparer.Ordinal)).ShouldBeEmpty();
}
