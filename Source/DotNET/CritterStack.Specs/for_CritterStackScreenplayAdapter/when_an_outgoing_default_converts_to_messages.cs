// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

public class when_an_outgoing_default_converts_to_messages : given.an_unread_consequence_application
{
    DotNetProjectCompilation _project = null!;
    AdapterContribution _result = null!;

    void Establish() => _project = CreateApplication(
        Case("Converted", "Wolverine.OutgoingMessages", "default(Source)"),
        Case("ValueTaskOfConverted", "System.Threading.Tasks.ValueTask<Wolverine.OutgoingMessages>", "new System.Threading.Tasks.ValueTask<Wolverine.OutgoingMessages>(default(Source))"),
        Case("DefaultLiteral", "Wolverine.OutgoingMessages", "default"),
        Case("NullLiteral", "Wolverine.OutgoingMessages", "null"),
        Case("DefaultOfMessages", "Wolverine.OutgoingMessages", "default(Wolverine.OutgoingMessages)"));

    void Because() => _result = new CritterStackScreenplayAdapter().Analyze(new([_project]), new());

    [Fact] void should_compile_the_input() => _project.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();

    [Theory]
    [InlineData("Converted", 1)]
    [InlineData("ValueTaskOfConverted", 1)]
    [InlineData("DefaultLiteral", 0)]
    [InlineData("NullLiteral", 0)]
    [InlineData("DefaultOfMessages", 0)]
    void should_report_only_converted_values(string name, int count) =>
        _result.Diagnostics.Count(diagnostic => diagnostic.Code == WolverineDiagnosticCodes.OutgoingMessagesUnresolved && diagnostic.Source?.Path == $"Unread/{name}.cs").ShouldEqual(count);

    static (string Path, string Source) Case(string name, string returns, string value) => (
        $"Unread/{name}.cs",
        $$"""
        namespace Unread.{{name}}Case;
        public record Change(System.Guid Id);
        public readonly record struct Source
        {
            public static implicit operator Wolverine.OutgoingMessages(Source source) => new();
        }
        public static class ChangeHandler
        {
            public static {{returns}} Handle(Change command) => {{value}};
        }
        """);
}
