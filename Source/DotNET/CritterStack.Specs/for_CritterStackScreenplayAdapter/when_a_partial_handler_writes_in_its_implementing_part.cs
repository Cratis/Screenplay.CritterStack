// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

public class when_a_partial_handler_writes_in_its_implementing_part : given.an_unread_consequence_application
{
    const string Definition =
        """
        namespace Unread.Partial;
        public record Change(System.Guid Id);
        public static partial class ChangeHandler
        {
            public static partial void Handle(Change command, Marten.IDocumentSession session);
        }
        """;

    const string Implementation =
        """
        namespace Unread.Partial;
        public static partial class ChangeHandler
        {
            public static partial void Handle(Change command, Marten.IDocumentSession session) =>
                session.Events.ArchiveStream(command.Id);
        }
        """;

    DotNetProjectCompilation _project = null!;
    AdapterContribution _result = null!;

    void Establish() => _project = CreateApplication(("Unread/Definition.cs", Definition), ("Unread/Implementation.cs", Implementation));

    void Because() => _result = new CritterStackScreenplayAdapter().Analyze(new([_project]), new());

    [Fact] void should_compile_the_input() => _project.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
    [Fact] void should_report_once_in_the_implementing_part() => _result.Diagnostics.Where(diagnostic => diagnostic.Code == WolverineDiagnosticCodes.EventStoreOperationOmitted).Select(diagnostic => diagnostic.Source?.Path).ShouldContainOnly("Unread/Implementation.cs");
}
