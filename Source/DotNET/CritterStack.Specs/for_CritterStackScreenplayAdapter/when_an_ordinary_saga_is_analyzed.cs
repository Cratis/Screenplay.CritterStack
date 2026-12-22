// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

public class when_an_ordinary_saga_is_analyzed : given.an_unread_consequence_application
{
    const string Application =
        """
        namespace Unread.Ordering;
        public record BeginOrder(System.Guid Id);
        public record ProceedOrder(System.Guid Id);
        public record OrderStarted(System.Guid Id);
        public record OrderNote(System.Guid Id);
        public class OrderSaga : Wolverine.Saga
        {
            public System.Guid Id { get; set; }

            public static (OrderSaga, Wolverine.OutgoingMessages) Start(BeginOrder command) =>
                (new OrderSaga { Id = command.Id }, [new OrderStarted(command.Id)]);

            public void Handle(ProceedOrder command, Marten.IDocumentSession session)
            {
                session.Store(new OrderNote(command.Id));
                MarkCompleted();
            }
        }
        """;

    DotNetProjectCompilation _project = null!;
    AdapterContribution _result = null!;

    void Establish() => _project = CreateApplication(("Unread/Ordering.cs", Application));

    void Because() => _result = new CritterStackScreenplayAdapter().Analyze(new([_project]), new());

    [Fact] void should_compile_the_input() => _project.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
    [Fact] void should_not_report_unread_consequences() => _result.Diagnostics.Where(diagnostic => diagnostic.Code is "WOLVERINE0035" or "WOLVERINE0036" or "WOLVERINE0037" or "WOLVERINE0038").ShouldBeEmpty();
}
