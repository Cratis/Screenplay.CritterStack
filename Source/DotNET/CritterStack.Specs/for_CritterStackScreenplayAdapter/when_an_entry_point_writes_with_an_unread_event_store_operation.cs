// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

public class when_an_entry_point_writes_with_an_unread_event_store_operation : given.an_unread_consequence_application
{
    const string ArchiveHandler =
        """
        namespace Unread.ArchiveHandling;
        public record ArchiveOrder(System.Guid Id);
        public static class ArchiveOrderHandler
        {
            public static void Handle(ArchiveOrder command, Marten.IDocumentSession session) =>
                session.Events.ArchiveStream(command.Id);
        }
        """;

    const string ArchiveEndpoint =
        """
        namespace Unread.ArchivePosting;
        public record ArchiveInvoice(System.Guid Id);
        public static class ArchiveInvoiceEndpoint
        {
            [Wolverine.Http.WolverinePost("/invoices/archive")]
            public static void Post(ArchiveInvoice command, Marten.IDocumentSession session) =>
                session.Events.ArchiveStream(command.Id);
        }
        """;

    const string AppendHandler =
        """
        namespace Unread.AppendHandling;
        public record LockOrder(System.Guid Id);
        public record OrderLocked(System.Guid Id);
        public static class LockOrderHandler
        {
            public static System.Threading.Tasks.Task Handle(LockOrder command, Marten.IDocumentSession session) =>
                session.Events.AppendExclusive(command.Id, new OrderLocked(command.Id));
        }
        """;

    const string AppendEndpoint =
        """
        namespace Unread.AppendPosting;
        public record LockInvoice(System.Guid Id);
        public record InvoiceLocked(System.Guid Id);
        public static class LockInvoiceEndpoint
        {
            [Wolverine.Http.WolverinePost("/invoices/lock")]
            public static System.Threading.Tasks.Task Post(LockInvoice command, Marten.IDocumentSession session) =>
                session.Events.AppendExclusive(command.Id, new InvoiceLocked(command.Id));
        }
        """;

    DotNetProjectCompilation _project = null!;
    AdapterContribution _result = null!;

    void Establish() => _project = CreateApplication(
        ("Unread/ArchiveHandler.cs", ArchiveHandler),
        ("Unread/ArchiveEndpoint.cs", ArchiveEndpoint),
        ("Unread/AppendHandler.cs", AppendHandler),
        ("Unread/AppendEndpoint.cs", AppendEndpoint));

    void Because() => _result = new CritterStackScreenplayAdapter().Analyze(new([_project]), new());

    [Fact] void should_compile_the_input() => _project.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();

    [Theory]
    [InlineData("Unread/ArchiveHandler.cs", 6)]
    [InlineData("Unread/ArchiveEndpoint.cs", 7)]
    [InlineData("Unread/AppendHandler.cs", 7)]
    [InlineData("Unread/AppendEndpoint.cs", 8)]
    void should_report_the_unread_operation_once_at_the_call(string path, int line)
    {
        var diagnostics = _result.Diagnostics.Where(diagnostic => diagnostic.Code == WolverineDiagnosticCodes.EventStoreOperationOmitted && diagnostic.Source?.Path == path).ToArray();
        diagnostics.Length.ShouldEqual(1);
        diagnostics[0].Source!.StartLine.ShouldEqual(line);
    }

    [Fact] void should_not_create_a_command_for_a_handler() => Names(ArtifactKind.Command).ShouldContainOnly("ArchiveInvoice", "LockInvoice");
    [Fact] void should_not_create_a_reaction_for_a_handler() => Names(ArtifactKind.Reaction).ShouldBeEmpty();
    [Fact] void should_not_create_a_cascade() => _result.Facts.OfType<RelationshipFact>().Where(fact => fact.Definition.Key.Kind == RelationshipKind.Cascades).ShouldBeEmpty();

    [Theory]
    [InlineData("Unread/ArchiveEndpoint.cs")]
    [InlineData("Unread/AppendEndpoint.cs")]
    void should_keep_reporting_the_omitted_http_metadata(string path) =>
        _result.Diagnostics.Count(diagnostic => diagnostic.Code == "WOLVERINE0002" && diagnostic.Source?.Path == path).ShouldEqual(1);

    IEnumerable<string> Names(ArtifactKind kind) =>
        _result.Facts.OfType<ArtifactFact>().Where(fact => fact.Definition.Key.Kind == kind).Select(fact => fact.Definition.Name);
}
