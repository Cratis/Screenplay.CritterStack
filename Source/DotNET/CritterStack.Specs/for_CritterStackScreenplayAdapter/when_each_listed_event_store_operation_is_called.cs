// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

public class when_each_listed_event_store_operation_is_called : given.an_unread_consequence_application
{
    DotNetProjectCompilation _project = null!;
    AdapterContribution _result = null!;

    void Establish() => _project = CreateApplication(
        Case("ArchiveStream", "session.Events.ArchiveStream(command.Id);"),
        Case("UnArchiveStream", "session.Events.UnArchiveStream(command.Id);"),
        Case("TombstoneStream", "session.Events.TombstoneStream(command.Id);"),
        Case("AppendExclusive", "session.Events.AppendExclusive(command.Id, command);"),
        Case("OverwriteEvent", "session.Events.OverwriteEvent(command);"),
        Case("CompletelyReplaceEvent", "session.Events.CompletelyReplaceEvent(1, command);"),
        Case("CompactStreamAsync", "session.Events.CompactStreamAsync<object>(command.Id);"),
        Case("AssignTagWhere", "session.Events.AssignTagWhere(command, command);"),
        Case("WriteToAggregateAction", "session.Events.WriteToAggregate<object>(command.Id, stream => stream.AppendOne(command));"),
        Case("WriteToAggregateFunc", "session.Events.WriteToAggregate<object>(command.Id, stream => { stream.AppendOne(command); return System.Threading.Tasks.Task.CompletedTask; });"),
        Case("WriteExclusivelyToAggregateAction", "session.Events.WriteExclusivelyToAggregate<object>(command.Id, stream => stream.AppendOne(command));"),
        Case("WriteExclusivelyToAggregateFunc", "session.Events.WriteExclusivelyToAggregate<object>(command.Id, stream => { stream.AppendOne(command); return System.Threading.Tasks.Task.CompletedTask; });"));

    void Because() => _result = new CritterStackScreenplayAdapter().Analyze(new([_project]), new());

    [Fact] void should_compile_the_input() => _project.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();

    [Theory]
    [InlineData("ArchiveStream")]
    [InlineData("UnArchiveStream")]
    [InlineData("TombstoneStream")]
    [InlineData("AppendExclusive")]
    [InlineData("OverwriteEvent")]
    [InlineData("CompletelyReplaceEvent")]
    [InlineData("CompactStreamAsync")]
    [InlineData("AssignTagWhere")]
    [InlineData("WriteToAggregateAction")]
    [InlineData("WriteToAggregateFunc")]
    [InlineData("WriteExclusivelyToAggregateAction")]
    [InlineData("WriteExclusivelyToAggregateFunc")]
    void should_report_the_operation_once(string name) =>
        _result.Diagnostics.Count(diagnostic => diagnostic.Code == WolverineDiagnosticCodes.EventStoreOperationOmitted && diagnostic.Source?.Path == $"Unread/{name}.cs").ShouldEqual(1);

    static (string Path, string Source) Case(string name, string body) => (
        $"Unread/{name}.cs",
        $$"""
        namespace Unread.{{name}}Case;
        public record Change(System.Guid Id);
        public static class ChangeHandler
        {
            public static void Handle(Change command, Marten.IDocumentSession session)
            {
                {{body}}
            }
        }
        """);
}
