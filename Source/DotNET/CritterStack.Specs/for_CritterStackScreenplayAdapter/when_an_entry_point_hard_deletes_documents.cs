// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

public class when_an_entry_point_hard_deletes_documents : given.an_unread_consequence_application
{
    const string Handler =
        """
        namespace Unread.PurgeHandling;
        public record PurgeOrder(System.Guid Id);
        public record Order(System.Guid Id);
        public static class PurgeOrderHandler
        {
            public static void Handle(PurgeOrder command, Marten.IDocumentSession session) =>
                session.HardDelete(new Order(command.Id));
        }
        """;

    const string Endpoint =
        """
        namespace Unread.PurgePosting;
        public record PurgeInvoice(System.Guid Id);
        public record Invoice(System.Guid Id);
        public static class PurgeInvoiceEndpoint
        {
            [Wolverine.Http.WolverinePost("/invoices/purge")]
            public static void Post(PurgeInvoice command, Marten.IDocumentSession session) =>
                session.HardDelete(new Invoice(command.Id));
        }
        """;

    const string Predicate =
        """
        namespace Unread.PurgeMatching;
        public record PurgeDrafts(System.Guid Id);
        public record Draft(System.Guid Id);
        public static class PurgeDraftsHandler
        {
            public static void Handle(PurgeDrafts command, Marten.IDocumentSession session) =>
                session.HardDeleteWhere<Draft>(draft => draft.Id == command.Id);
        }
        """;

    DotNetProjectCompilation _project = null!;
    AdapterContribution _result = null!;

    void Establish() => _project = CreateApplication(
        ("Unread/Handler.cs", Handler),
        ("Unread/Endpoint.cs", Endpoint),
        ("Unread/Predicate.cs", Predicate));

    void Because() => _result = new CritterStackScreenplayAdapter().Analyze(new([_project]), new());

    [Fact] void should_compile_the_input() => _project.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();

    [Theory]
    [InlineData("Unread/Handler.cs", 7)]
    [InlineData("Unread/Endpoint.cs", 8)]
    [InlineData("Unread/Predicate.cs", 7)]
    void should_report_the_hard_delete_once_at_the_call(string path, int line)
    {
        var diagnostics = _result.Diagnostics.Where(diagnostic => diagnostic.Code == WolverineDiagnosticCodes.DocumentDeleteOmitted && diagnostic.Source?.Path == path).ToArray();
        diagnostics.Length.ShouldEqual(1);
        diagnostics[0].Source!.StartLine.ShouldEqual(line);
    }

    [Fact] void should_not_create_a_deletes_relationship() => _result.Facts.OfType<RelationshipFact>().Where(fact => fact.Definition.Key.Kind == RelationshipKind.Deletes).ShouldBeEmpty();
}
