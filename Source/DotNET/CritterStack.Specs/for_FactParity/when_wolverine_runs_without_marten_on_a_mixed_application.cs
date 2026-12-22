// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity;

public class when_wolverine_runs_without_marten_on_a_mixed_application : given.a_native_http_command_comparison
{
    const string Application = """
        namespace FactParity
        {
            public sealed record Document(int Id);
            public static class Configuration
            {
                public static void Configure(Marten.StoreOptions options) => options.Schema.For<Document>().Identity(document => document.Id + 1);
            }
            public sealed record Notify(string Text);
            public sealed record Notified(string Text);
            public static class NotifyHandler
            {
                public static System.Threading.Tasks.ValueTask Handle(Notify message, Wolverine.IMessageBus bus) => bus.PublishAsync(new Notified(message.Text));
            }
        }
        """;

    void Because() => Compare($"{MartenFramework}\n{Application}");

    [Fact] void should_not_declare_marten_documents() => Public.Graph.Artifacts.ShouldNotContain(_ => _.Key.Kind == ArtifactKind.Document);
    [Fact] void should_leave_marten_configuration_reporting_to_marten()
    {
        Expected.Diagnostics.ShouldContain(_ => _.Code == MartenDiagnosticCodes.DocumentIdentityUnresolved);
        Public.Diagnostics.ShouldNotContain(_ => _.Code.StartsWith("MARTEN", StringComparison.Ordinal));
    }
    [Fact] void should_still_emit_the_wolverine_message() => Public.Graph.Artifacts.ShouldContain(_ => _.Key.Kind == ArtifactKind.Message && _.Variants.Single().Definition.Name == "Notified");
    [Fact] void should_admit_wolverine() => IsAdmitted.ShouldBeTrue();
}
