// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

public class when_ordinary_code_resembles_an_unread_event_store_operation : given.an_unread_consequence_application
{
    DotNetProjectCompilation _project = null!;
    AdapterContribution _result = null!;

    void Establish() => _project = CreateApplication(
        Case("Append", "session.Events.Append(command.Id, command)"),
        Case("StartStream", "session.Events.StartStream(command.Id, command)"),
        Case("AppendOptimistic", "session.Events.AppendOptimistic(command.Id, command)"),
        Case("AppendOne", "session.Events.FetchForWriting<object>(command.Id).Result.AppendOne(command)"),
        Case("AppendMany", "session.Events.FetchForWriting<object>(command.Id).Result.AppendMany(command)"),
        Case("FetchForExclusiveWriting", "session.Events.FetchForExclusiveWriting<object>(command.Id)"),
        Case("FetchManyForWriting", "session.Events.FetchManyForWriting<object>(command.Id)"),
        Case("FetchLatest", "session.Events.FetchLatest<object>(command.Id)"),
        Case("AggregateStreamAsync", "session.Events.AggregateStreamAsync<object>(command.Id)"),
        Case("LoadAsync", "session.Events.LoadAsync(command.Id)"),
        Case("FetchStreamAsync", "session.Events.FetchStreamAsync(command.Id)"),
        Case("SaveChangesAsync", "session.SaveChangesAsync()"),
        Case("Store", "session.Store(command)"),
        Case("Delete", "session.Delete(command)"),
        Case("AuthoredMethod", "ArchiveStream(command.Id)"),
        Case("NameOf", "System.Console.WriteLine(nameof(session.Events.ArchiveStream))"),
        Case("AuthoredHardDelete", "HardDelete(command.Id)"),
        Case("DocumentDelete", "session.Delete(new Record(command.Id))"));

    void Because() => _result = new CritterStackScreenplayAdapter().Analyze(new([_project]), new());

    [Fact] void should_compile_the_input() => _project.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
    [Fact] void should_not_report_an_unread_operation() => _result.Diagnostics.Where(diagnostic => diagnostic.Code == WolverineDiagnosticCodes.EventStoreOperationOmitted).Select(diagnostic => diagnostic.Source?.Path).ShouldBeEmpty();

    [Fact] void should_not_report_a_hard_delete() => _result.Diagnostics.Where(diagnostic => diagnostic.Code == WolverineDiagnosticCodes.DocumentDeleteOmitted).Select(diagnostic => diagnostic.Source?.Path).ShouldBeEmpty();
    [Fact] void should_keep_the_deletes_relationship() => _result.Facts.OfType<RelationshipFact>().Count(fact => fact.Definition.Key.Kind == RelationshipKind.Deletes).ShouldEqual(1);

    static (string Path, string Source) Case(string name, string body) => (
        $"Unread/{name}.cs",
        $$"""
        namespace Unread.{{name}}Case;
        public record Change(System.Guid Id);
        public record Record(System.Guid Id);
        public static class ChangeHandler
        {
            public static void Handle(Change command, Marten.IDocumentSession session) => {{body}};
            static void ArchiveStream(System.Guid id) { }
            static void HardDelete(System.Guid id) { }
        }
        """);
}
