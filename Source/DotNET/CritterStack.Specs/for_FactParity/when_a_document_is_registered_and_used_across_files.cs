// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;

namespace Cratis.CritterStack.Screenplay.for_FactParity;

public class when_a_document_is_registered_and_used_across_files : given.a_native_http_command_comparison
{
    const string Types = """
        namespace FactParity
        {
            public sealed record Document(System.Guid Id);
            public sealed record Ping(int Number);
            public sealed record Pong(int Number);
            public static class PingHandler
            {
                public static System.Threading.Tasks.ValueTask Handle(Ping ping, Wolverine.IMessageBus bus) => bus.PublishAsync(new Pong(ping.Number));
            }
        }
        """;

    const string Writes = """
        namespace FactParity
        {
            public static class Writes
            {
                public static void Register(Marten.StoreOptions options) => options.Schema.For<Document>();
                public static void Save(Marten.IDocumentSession session, Document document) => session.Store(document);
            }
        }
        """;

    const string Reads = """
        namespace FactParity
        {
            public static class Reads
            {
                public static void Register(Marten.StoreOptions options) => options.Schema.For<Document>();
                public static Document? Load(Marten.IQuerySession session, System.Guid id) => session.Load<Document>(id);
            }
        }
        """;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    void should_use_the_document_declaration_file_with_or_without_wolverine(bool readsFirst)
    {
        (string Source, string Path) writes = (Writes, "/workspace/FactParity/Writes.cs");
        (string Source, string Path) reads = (Reads, "/workspace/FactParity/Reads.cs");
        CompareWithMartenFiles(
            readsFirst ? reads : writes,
            readsFirst ? writes : reads,
            (Types, "/workspace/FactParity/Document.cs"));
        var martenOnly = new CritterStackScreenplayGenerator([new MartenScreenplayAdapter()]).Generate([ComparedProject], new() { Domain = "FactParity" });
        var results = new[] { martenOnly, PublicComposed, PublicComposedReverse };
        results.ShouldEachConformTo(_ => _.IsSuccess);
        new[] { PublicComposed, PublicComposedReverse }.ShouldEachConformTo(Admitted);
        var documents = results.Select(Definition).ToArray();
        documents.Select(_ => _.File).ShouldEachConformTo(_ => _ == "FactParity/Document.cs");
        documents.Select(_ => JsonSerializer.Serialize(_)).Distinct().Count().ShouldEqual(1);
    }

    static ArtifactDefinition Definition(GeneratedScreenplayDefinition result) =>
        result.Graph.Artifacts.Single(_ => _.Key.Kind == ArtifactKind.Document).Variants.Single().Definition;
}
