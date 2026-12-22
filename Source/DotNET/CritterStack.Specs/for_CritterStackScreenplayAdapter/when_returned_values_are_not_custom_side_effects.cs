// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

public class when_returned_values_are_not_custom_side_effects : given.an_unread_consequence_application
{
    DotNetProjectCompilation _project = null!;
    AdapterContribution _result = null!;

    void Establish() => _project = CreateApplication(
        Case("StartStream", "Wolverine.Marten.IStartStream", "Wolverine.Marten.MartenOps.StartStream<Changed>(command.Id, new Changed(command.Id))"),
        Case("Store", "Wolverine.Marten.IMartenOp", "Wolverine.Marten.MartenOps.Store(new Changed(command.Id))"),
        Case("AuthoredMartenOp", "AuthoredOp", "new()"),
        Case("StorageAction", "Wolverine.Persistence.IStorageAction<Changed>", "new Wolverine.Persistence.Insert<Changed>()"),
        Case("Insert", "Wolverine.Persistence.Insert<Changed>", "new()"),
        Case("UnitOfWork", "Wolverine.Persistence.UnitOfWork<Changed>", "new()"),
        Case("UpdatedAggregate", "Wolverine.Marten.UpdatedAggregate", "new()"),
        Case("Events", "Wolverine.Marten.Events", "[]"),
        Case("OutgoingMessages", "Wolverine.OutgoingMessages", "[]"),
        Case("Cascade", "Changed", "new(command.Id)"),
        ("Unread/Response.cs", Response));

    void Because() => _result = new CritterStackScreenplayAdapter().Analyze(new([_project]), new());

    [Fact] void should_compile_the_input() => _project.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
    [Fact] void should_not_report_an_omitted_side_effect() => _result.Diagnostics.Where(diagnostic => diagnostic.Code == WolverineDiagnosticCodes.SideEffectOmitted).Select(diagnostic => diagnostic.Source?.Path).ShouldBeEmpty();

    const string Response =
        """
        namespace Unread.ResponseCase;
        public record Ask(System.Guid Id);
        public record Answer(System.Guid Id);
        public static class AskEndpoint
        {
            [Wolverine.Http.WolverinePost("/ask")]
            public static Answer Post(Ask command) => new(command.Id);
        }
        """;

    static (string Path, string Source) Case(string name, string returns, string value) => (
        $"Unread/{name}.cs",
        $$"""
        namespace Unread.{{name}}Case;
        public record Change(System.Guid Id);
        public record Changed(System.Guid Id);
        public class AuthoredOp : Wolverine.Marten.IMartenOp;
        public static class ChangeHandler
        {
            public static {{returns}} Handle(Change command) => {{value}};
        }
        """);
}
