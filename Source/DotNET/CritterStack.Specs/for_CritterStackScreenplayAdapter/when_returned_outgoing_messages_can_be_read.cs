// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

public class when_returned_outgoing_messages_can_be_read : given.an_unread_consequence_application
{
    DotNetProjectCompilation _project = null!;
    AdapterContribution _result = null!;

    void Establish() => _project = CreateApplication(
        Case("Collection", "Wolverine.OutgoingMessages", "[new Changed(command.Id)]"),
        Case("Delayed", "Wolverine.OutgoingMessages", "[Wolverine.DeliveryMessageExtensions.DelayedFor(new Changed(command.Id), System.TimeSpan.Zero)]"),
        Case("EmptyCollection", "Wolverine.OutgoingMessages", "[]"),
        Case("EmptyCreation", "Wolverine.OutgoingMessages", "new Wolverine.OutgoingMessages()"),
        Case("Null", "Wolverine.OutgoingMessages?", "null"),
        Case("Default", "(Changed?, Wolverine.OutgoingMessages?)", "default"),
        Case("NullForgiving", "Wolverine.OutgoingMessages", "null!"),
        Case("ValueTaskOfEmpty", "System.Threading.Tasks.ValueTask<Wolverine.OutgoingMessages>", "new(new Wolverine.OutgoingMessages())"),
        Case("ExplicitValueTaskOfEmpty", "System.Threading.Tasks.ValueTask<Wolverine.OutgoingMessages>", "new System.Threading.Tasks.ValueTask<Wolverine.OutgoingMessages>(new Wolverine.OutgoingMessages())"),
        Block("NullForgivingLocal", "Wolverine.OutgoingMessages", "Wolverine.OutgoingMessages messages = null!; return messages;"),
        Block("ValueTaskOfEmptyLocal", "System.Threading.Tasks.ValueTask<Wolverine.OutgoingMessages>", "var messages = new System.Threading.Tasks.ValueTask<Wolverine.OutgoingMessages>(new Wolverine.OutgoingMessages()); return messages;"),
        Case("Conditional", "Wolverine.OutgoingMessages", "command.Id == System.Guid.Empty ? [new Changed(command.Id)] : [new Other(command.Id)]"),
        Case("Tuple", "(Changed, System.Guid)", "(new Changed(command.Id), command.Id)"),
        Block("EmptyLocal", "Wolverine.OutgoingMessages", "var messages = new Wolverine.OutgoingMessages(); return messages;"),
        Block("CollectionLocal", "Wolverine.OutgoingMessages", "Wolverine.OutgoingMessages messages = [new Changed(command.Id)]; return messages;"),
        Block("PublishOnly", "System.Threading.Tasks.ValueTask", "return bus.PublishAsync(new Changed(command.Id));"));

    void Because() => _result = new CritterStackScreenplayAdapter().Analyze(new([_project]), new());

    [Fact] void should_compile_the_input() => _project.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
    [Fact] void should_not_report_unread_messages() => _result.Diagnostics.Where(diagnostic => diagnostic.Code == WolverineDiagnosticCodes.OutgoingMessagesUnresolved).Select(diagnostic => diagnostic.Source?.Path).ShouldBeEmpty();

    static (string Path, string Source) Case(string name, string returns, string value) => Block(name, returns, $"return {value};");

    static (string Path, string Source) Block(string name, string returns, string body) => (
        $"Unread/{name}.cs",
        $$"""
        namespace Unread.{{name}}Case;
        public record Change(System.Guid Id);
        public record Changed(System.Guid Id);
        public record Other(System.Guid Id);
        public static class ChangeHandler
        {
            public static {{returns}} Handle(Change command, Wolverine.IMessageBus bus)
            {
                {{body}}
            }
        }
        """);
}
