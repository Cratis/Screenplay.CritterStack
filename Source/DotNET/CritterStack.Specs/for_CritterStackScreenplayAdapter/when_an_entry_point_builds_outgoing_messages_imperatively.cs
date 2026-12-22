// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

public class when_an_entry_point_builds_outgoing_messages_imperatively : given.an_unread_consequence_application
{
    const string Handler =
        """
        namespace Unread.Handling;
        public record DispatchOrder(System.Guid Id);
        public record OrderDispatched(System.Guid Id);
        public static class DispatchOrderHandler
        {
            public static Wolverine.OutgoingMessages Handle(DispatchOrder command)
            {
                var messages = new Wolverine.OutgoingMessages();
                messages.Add(new OrderDispatched(command.Id));
                return messages;
            }
        }
        """;

    const string Endpoint =
        """
        namespace Unread.Posting;
        public record DispatchInvoice(System.Guid Id);
        public record InvoiceDispatched(System.Guid Id);
        public static class DispatchInvoiceEndpoint
        {
            [Wolverine.Http.WolverinePost("/invoices/dispatch")]
            public static Wolverine.OutgoingMessages Post(DispatchInvoice command)
            {
                var messages = new Wolverine.OutgoingMessages();
                messages.Add(new InvoiceDispatched(command.Id));
                return messages;
            }
        }
        """;

    DotNetProjectCompilation _project = null!;
    AdapterContribution _result = null!;

    void Establish() => _project = CreateApplication(("Unread/Handler.cs", Handler), ("Unread/Endpoint.cs", Endpoint));

    void Because() => _result = new CritterStackScreenplayAdapter().Analyze(new([_project]), new());

    [Fact] void should_compile_the_input() => _project.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();

    [Theory]
    [InlineData("Unread/Handler.cs")]
    [InlineData("Unread/Endpoint.cs")]
    void should_report_the_unread_messages_once(string path) =>
        _result.Diagnostics.Count(diagnostic => diagnostic.Code == WolverineDiagnosticCodes.OutgoingMessagesUnresolved && diagnostic.Source?.Path == path).ShouldEqual(1);

    [Fact] void should_create_a_command_only_for_the_endpoint() => Names(ArtifactKind.Command).ShouldContainOnly("DispatchInvoice");
    [Fact] void should_not_create_a_reaction_for_the_handler() => Names(ArtifactKind.Reaction).ShouldBeEmpty();
    [Fact] void should_not_create_a_cascade() => _result.Facts.OfType<RelationshipFact>().Where(fact => fact.Definition.Key.Kind == RelationshipKind.Cascades).ShouldBeEmpty();
    [Fact] void should_keep_reporting_the_omitted_http_metadata() => _result.Diagnostics.Count(diagnostic => diagnostic.Code == "WOLVERINE0002" && diagnostic.Source?.Path == "Unread/Endpoint.cs").ShouldEqual(1);

    IEnumerable<string> Names(ArtifactKind kind) =>
        _result.Facts.OfType<ArtifactFact>().Where(fact => fact.Definition.Key.Kind == kind).Select(fact => fact.Definition.Name);
}
