// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity;

public class when_session_writes_emit_messages : given.a_session_write_application
{
    const string Session = "IDocumentSession session";
    const string Enroll = "bus.Enroll(session);";
    const string Publish = "await bus.PublishAsync(new OrderNotice(command.Id));";
    const string Send = "await bus.SendAsync(new OrderNotice(command.Id));";
    const string AppendLocal = "var placed = new OrderPlaced(command.Id);session.Events.Append(command.Id, placed);";

    [Theory]
    [InlineData(false, true, Enroll + Append + Publish + ExplicitSave, "publish")]
    [InlineData(true, true, Store + Enroll + Send + ExplicitSave, "send")]
    [InlineData(false, false, AppendLocal + Publish + ExplicitSave, "publish")]
    [InlineData(true, false, Store + ExplicitSave + Send, "send")]
    void should_preserve_the_combined_command_write_and_message_intent(bool http, bool outbox, string body, string discriminator)
    {
        // An authored integration call activates the adapter, but a callback disqualifies the outbox binding proof.
        var project = HostedApplication(EntryPoint(http, body, $"{Session}, {(outbox ? "IMartenOutbox" : "IMessageBus")} bus"),
            store: outbox ? IntegratedStore : "builder.Services.AddMarten(\"Host=localhost\").IntegrateWithWolverine(_ => { });");
        var combined = Combined(project);
        var composed = Independent(project);
        var pair = Independent(project, integration: false);

        CommandNames(combined).ShouldEqual(["PlaceOrder"]);
        ProducedEvents(combined).ShouldEqual(http ? [] : ["OrderPlaced"]);
        var message = combined.Graph.Artifacts.Single(artifact => artifact.Key.Kind == ArtifactKind.Message);
        message.Variants.Single().Definition.Name.ShouldEqual("OrderNotice");
        MessageAndWriteKeys(combined).Single(key => key.Kind == RelationshipKind.Publishes).Discriminator.ShouldEqual(discriminator);
        combined.Diagnostics.ShouldContain(diagnostic => diagnostic.Code == "WOLVERINE0006");

        CommandNames(composed).ShouldEqual(CommandNames(combined));
        composed.Graph.Artifacts.Where(artifact => artifact.Key.Kind == ArtifactKind.Command || artifact.Key.Kind == ArtifactKind.Message)
            .Select(artifact => artifact.Key).ShouldEqual(combined.Graph.Artifacts
                .Where(artifact => artifact.Key.Kind == ArtifactKind.Command || artifact.Key.Kind == ArtifactKind.Message).Select(artifact => artifact.Key));
        MessageAndWriteKeys(composed).ShouldEqual(MessageAndWriteKeys(combined));
        composed.Diagnostics.ShouldContain(diagnostic => diagnostic.Code == "WOLVERINE0006");
        composed.Diagnostics.ShouldNotContain(diagnostic => diagnostic.Code == "WOLVERINE0040");

        CommandNames(pair).ShouldBeEmpty();
        MessageAndWriteKeys(pair).ShouldBeEmpty();
        pair.Diagnostics.ShouldContain(diagnostic => diagnostic.Code == "WOLVERINE0033");
    }

    static RelationshipKey[] MessageAndWriteKeys(GeneratedScreenplayDefinition result) =>
    [
        .. result.Graph.Relationships.Select(relationship => relationship.Key)
            .Where(key => key.Kind is RelationshipKind.Publishes or RelationshipKind.Produces)
            .OrderBy(key => key.Kind).ThenBy(key => key.Discriminator, StringComparer.Ordinal)
    ];
}
