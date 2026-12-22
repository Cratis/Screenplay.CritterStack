// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

public class when_returned_outgoing_messages_are_only_partly_read : given.an_unread_consequence_application
{
    DotNetProjectCompilation _project = null!;
    AdapterContribution _result = null!;

    void Establish() => _project = CreateApplication(
        Case("Added", "Wolverine.OutgoingMessages messages = [new Known(command.Id)]; messages.Add(new Later(command.Id)); return messages;"),
        Case("Spread", "object[] others = [command]; return [.. others];"),
        Case("Helper", "return Build();"),
        ("Unread/ValueTaskHelper.cs", ValueTaskHelper));

    void Because() => _result = new CritterStackScreenplayAdapter().Analyze(new([_project]), new());

    [Fact] void should_compile_the_input() => _project.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();

    [Theory]
    [InlineData("Unread/Added.cs")]
    [InlineData("Unread/Spread.cs")]
    [InlineData("Unread/Helper.cs")]
    [InlineData("Unread/ValueTaskHelper.cs")]
    void should_report_the_unread_messages_once(string path) =>
        _result.Diagnostics.Count(diagnostic => diagnostic.Code == WolverineDiagnosticCodes.OutgoingMessagesUnresolved && diagnostic.Source?.Path == path).ShouldEqual(1);

    [Fact] void should_keep_the_known_cascade() => _result.Facts.OfType<RelationshipFact>().Count(fact => fact.Definition.Key.Kind == RelationshipKind.Cascades).ShouldEqual(1);

    const string ValueTaskHelper =
        """
        namespace Unread.ValueTaskHelperCase;
        public record Change(System.Guid Id);
        public static class ChangeHandler
        {
            public static System.Threading.Tasks.ValueTask<Wolverine.OutgoingMessages> Handle(Change command) => new(Build());
            static Wolverine.OutgoingMessages Build() => [];
        }
        """;

    static (string Path, string Source) Case(string name, string body) => (
        $"Unread/{name}.cs",
        $$"""
        namespace Unread.{{name}}Case;
        public record Change(System.Guid Id);
        public record Known(System.Guid Id);
        public record Later(System.Guid Id);
        public static class ChangeHandler
        {
            public static Wolverine.OutgoingMessages Handle(Change command)
            {
                {{body}}
            }
            static Wolverine.OutgoingMessages Build() => [];
        }
        """);
}
