// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

public class when_an_unread_event_store_operation_sits_in_a_nested_function : given.an_unread_consequence_application
{
    DotNetProjectCompilation _project = null!;
    AdapterContribution _result = null!;

    void Establish() => _project = CreateApplication(
        Case("Unreferenced", "void Archive() => session.Events.ArchiveStream(command.Id);"),
        Case("SelfReferenced", "void Archive(int times) { session.Events.ArchiveStream(command.Id); if (times > 0) Archive(times - 1); }"),
        Case("ReferencedByUnreferenced", "void Outer() => Archive(); void Archive() => session.Events.ArchiveStream(command.Id);"),
        Case("Called", "Archive(); void Archive() => session.Events.ArchiveStream(command.Id);"),
        Case("CalledThroughAnother", "Outer(); void Outer() => Archive(); void Archive() => session.Events.ArchiveStream(command.Id);"),
        Case("MethodGroup", "System.Action archive = Archive; archive(); void Archive() => session.Events.ArchiveStream(command.Id);"),
        Case("Lambda", "new System.Collections.Generic.List<System.Guid> { command.Id }.ForEach(id => session.Events.ArchiveStream(id));"));

    void Because() => _result = new CritterStackScreenplayAdapter().Analyze(new([_project]), new());

    [Fact] void should_compile_the_input() => _project.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();

    [Theory]
    [InlineData("Unreferenced", 0)]
    [InlineData("SelfReferenced", 0)]
    [InlineData("ReferencedByUnreferenced", 0)]
    [InlineData("Called", 1)]
    [InlineData("CalledThroughAnother", 1)]
    [InlineData("MethodGroup", 1)]
    [InlineData("Lambda", 1)]
    void should_report_only_reachable_writes(string name, int count) =>
        _result.Diagnostics.Count(diagnostic => diagnostic.Code == WolverineDiagnosticCodes.EventStoreOperationOmitted && diagnostic.Source?.Path == $"Unread/{name}.cs").ShouldEqual(count);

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
