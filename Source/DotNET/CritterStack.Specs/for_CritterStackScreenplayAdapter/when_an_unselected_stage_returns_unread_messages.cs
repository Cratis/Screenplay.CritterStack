// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

/// <summary>Wolverine runs and captures from stages that neither take the message nor feed the handler.</summary>
public class when_an_unselected_stage_returns_unread_messages : given.an_unread_consequence_application
{
    DotNetProjectCompilation _project = null!;
    AdapterContribution _result = null!;

    void Establish() => _project = CreateApplication(
        ("Attributes.cs", "namespace Wolverine.Attributes { public class WolverineBeforeAttribute : System.Attribute; }"),
        Case("Load", "public static Wolverine.OutgoingMessages Load()", Unreadable),
        Case("LoadTuple", "public static (State, Wolverine.OutgoingMessages) Load(Change command)", "(new State(), Build())"),
        Case("Validate", "public static Wolverine.OutgoingMessages Validate()", Unreadable),
        Case("Before", "public static Wolverine.OutgoingMessages Before()", Unreadable),
        Case("AttributedBefore", "[Wolverine.Attributes.WolverineBefore] public static Wolverine.OutgoingMessages Prepare()", Unreadable),
        Case("Middleware", "", Unreadable, "Load"),
        Case("Discarded", "", Unreadable, "Load", "public static void Finally() { }"),
        Case("After", "public static Wolverine.OutgoingMessages After()", Unreadable),
        Case("Empty", "public static Wolverine.OutgoingMessages Load()", "new Wolverine.OutgoingMessages()"));

    void Because() => _result = new CritterStackScreenplayAdapter().Analyze(new([_project]), new());

    [Fact] void should_compile_the_input() => _project.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();

    [Theory]
    [InlineData("Load", 1)]
    [InlineData("LoadTuple", 1)]
    [InlineData("Validate", 1)]
    [InlineData("Before", 1)]
    [InlineData("AttributedBefore", 1)]
    [InlineData("Middleware", 1)]
    [InlineData("Discarded", 0)]
    [InlineData("After", 0)]
    [InlineData("Empty", 0)]
    void should_report_only_messages_that_are_sent(string name, int count) =>
        _result.Diagnostics.Count(diagnostic => diagnostic.Code == WolverineDiagnosticCodes.OutgoingMessagesUnresolved && diagnostic.Source?.Path == $"Unread/{name}.cs").ShouldEqual(count);

    const string Unreadable = "Build()";

    static (string Path, string Source) Case(string name, string signature, string value, string middlewareStage = "", string finallyMethod = "")
    {
        const string Builder = """
            static Wolverine.OutgoingMessages Build()
            {
                var messages = new Wolverine.OutgoingMessages();
                messages.Add(new OrderAudited());
                return messages;
            }
            """;
        var stage = middlewareStage.Length == 0 ? $"{signature} => {value};\n{Builder}" : string.Empty;
        var attribute = middlewareStage.Length == 0 ? string.Empty : "[Wolverine.Attributes.Middleware(typeof(Audit))]";
        var middleware = middlewareStage.Length == 0
            ? string.Empty
            : $"public sealed class Audit {{ public static Wolverine.OutgoingMessages {middlewareStage}() => {value}; {finallyMethod} {Builder} }}";
        return (
            $"Unread/{name}.cs",
            $$"""
            namespace Unread.{{name}}Case;
            public record Change(System.Guid Id);
            public record OrderAudited;
            public record State;
            {{middleware}}
            {{attribute}}
            public static class ChangeHandler
            {
                {{stage}}

                public static void Handle(Change command) { }
            }
            """);
    }
}
