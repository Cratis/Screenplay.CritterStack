// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

public class when_an_entry_point_archives_next_to_recognized_work : given.an_unread_consequence_application
{
    const string AppendAndArchive =
        """
        namespace Unread.Closing;
        public record CloseOrder(System.Guid Id);
        public record OrderClosed(System.Guid Id);
        public static class CloseOrderHandler
        {
            public static void Handle(CloseOrder command, Marten.IDocumentSession session)
            {
                session.Events.Append(command.Id, new OrderClosed(command.Id));
                session.Events.ArchiveStream(command.Id);
            }
        }
        """;

    const string ArchiveTwice =
        """
        namespace Unread.Purging;
        public record PurgeOrder(System.Guid Id, System.Guid Other);
        public static class PurgeOrderHandler
        {
            public static void Handle(PurgeOrder command, Marten.IDocumentSession session)
            {
                session.Events.ArchiveStream(command.Id);
                session.Events.ArchiveStream(command.Other);
            }
        }
        """;

    DotNetProjectCompilation _project = null!;
    AdapterContribution _result = null!;
    AdapterContribution _independent = null!;

    void Establish() => _project = CreateApplication(("Unread/Close.cs", AppendAndArchive), ("Unread/Purge.cs", ArchiveTwice));

    void Because()
    {
        _result = new CritterStackScreenplayAdapter().Analyze(new([_project]), new());
        _independent = new WolverineScreenplayAdapter().Analyze(new([_project]), new());
    }

    [Fact] void should_compile_the_input() => _project.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
    [Fact] void should_keep_the_command() => Names(ArtifactKind.Command).ShouldContain("CloseOrder");
    [Fact] void should_keep_the_produced_event() => Names(ArtifactKind.Event).ShouldContain("OrderClosed");

    [Theory]
    [InlineData("Unread/Close.cs")]
    [InlineData("Unread/Purge.cs")]
    void should_report_the_unread_operation_once(string path) =>
        _result.Diagnostics.Count(diagnostic => diagnostic.Code == WolverineDiagnosticCodes.EventStoreOperationOmitted && diagnostic.Source?.Path == path).ShouldEqual(1);

    [Fact] void should_not_change_the_independent_adapter() => _independent.Diagnostics.Where(diagnostic => diagnostic.Code == WolverineDiagnosticCodes.EventStoreOperationOmitted).ShouldBeEmpty();

    IEnumerable<string> Names(ArtifactKind kind) =>
        _result.Facts.OfType<ArtifactFact>().Where(fact => fact.Definition.Key.Kind == kind).Select(fact => fact.Definition.Name);
}
