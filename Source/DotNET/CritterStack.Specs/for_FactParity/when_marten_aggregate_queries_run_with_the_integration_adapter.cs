// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity;

public class when_marten_aggregate_queries_run_with_the_integration_adapter : given.a_marten_aggregate_query_workflow
{
    const string DefaultStore = """
        public static class Setup
        {
            public static void Configure(Microsoft.Extensions.DependencyInjection.IServiceCollection services) =>
                Marten.DefaultStoreRegistration.AddMarten(services, options => options.EventModelName = "Library");
        }
        """;

    const string Projection = """
        public static class Setup
        {
            public static void Configure(Microsoft.Extensions.DependencyInjection.IServiceCollection services) =>
                Marten.DefaultStoreRegistration.AddMarten(services, options => options.Projections.Snapshot<Book>());
        }
        """;

    const string PlainQueries = """
        public static class PlainEndpoint
        {
            [Wolverine.Http.WolverineGet("/plain")]
            public static BookSummary Get() => new("plain");
        }
        public static class PlainReadEndpoint
        {
            [Wolverine.Http.WolverineGet("/plain-read")]
            public static BookSummary Get([Wolverine.Persistence.EventSourcing.ReadModel] BookSummary summary) => summary;
        }
        """;

    public static TheoryData<string, string> Cases => new()
    {
        { "direct", BookEndpoint(ReadBook()) },
        { "async", BookEndpoint(ReadBook("async System.Threading.Tasks.Task<Book>", "{ await System.Threading.Tasks.Task.Yield(); return book; }")) },
        { "nullable", BookEndpoint(ReadBook("Book?", "{ if (book.Id == System.Guid.Empty) return null; return book; }")) },
        { "parentheses", BookEndpoint(ReadBook(body: "=> ((book));")) },
        { "nullable conditional", BookEndpoint(ReadBook("Book?", "=> book.Id == System.Guid.Empty ? (null) : ((book));")) },
        { "nested returns", BookEndpoint(ReadBook(body: "{ Book Other() { return new(System.Guid.Empty, \"local\"); } System.Func<Book> copy = () => { return Other(); }; return book; }")) },
        { "explicit route argument", BookEndpoint(ReadBook(parameters: "[Wolverine.Marten.ReadAggregate(\"bookId\")] Book book")) },
        { "missing stream policy", BookEndpoint(ReadBook(parameters: "[Wolverine.Marten.ReadAggregate(Required = false, OnMissing = Wolverine.Persistence.OnMissing.EmptyContentWith204)] Book book")) },
        { "explicit Guid parameter", BookEndpoint(ReadBook(parameters: $"System.Guid bookId, {Read}")) },
        { "Marten projection", BookEndpoint(ReadBook()) + Projection },
        { "configured default store", BookEndpoint(ReadBook()) + DefaultStore },
        { "harmless stage", BookEndpoint(ReadBook() + "public static void Before() { }") },
        { "resolved middleware", BookEndpoint(ReadBook(), "[Wolverine.Attributes.Middleware(typeof(Audit))]") + "public static class Audit { public static void Before() { } }" }
    };

    [Theory]
    [MemberData(nameof(Cases))]
    void should_compose_one_query_and_result_like_the_combined_adapter_in_every_order(string name, string application)
    {
        var project = QueryProject(application);
        var combined = new CritterStackScreenplayGenerator().Generate([project], new() { Domain = "FactParity" });

        var composed = ComposeInEveryOrder(project);

        foreach (var result in composed)
        {
            (name, ArtifactNames(result, ArtifactKind.Query).SingleOrDefault()).ShouldEqual((name, "Book"));
            ArtifactNames(result, ArtifactKind.ReadModel).ShouldEqual(["Book"]);
            ArtifactsMatchWithOnlyTheDocumentedDelta(result, combined).ShouldBeTrue();
            Relationships(result).ShouldEqual(Relationships(combined));
            result.Diagnostics.Any(diagnostic => diagnostic.Code == WolverineDiagnosticCodes.IntegrationEntryPointOmitted).ShouldBeFalse();
            System.Text.Json.JsonSerializer.Serialize(result.Diagnostics).ShouldEqual(System.Text.Json.JsonSerializer.Serialize(composed[0].Diagnostics));
        }
    }

    [Fact]
    void should_leave_an_aggregate_query_to_the_integration_adapter()
    {
        var context = new DotNetAnalysisContext([QueryProject(BookEndpoint(ReadBook()) + PlainQueries)]);

        var standalone = new WolverineScreenplayAdapter().Analyze(context, new());
        var integration = new WolverineMartenScreenplayAdapter().Analyze(context, new());

        standalone.Diagnostics.Count(diagnostic => diagnostic.Code == "WOLVERINE0033" &&
            diagnostic.Subject!.Value.Contains("BookEndpoint", StringComparison.Ordinal) &&
            diagnostic.Message.Contains("WolverineMartenScreenplayAdapter", StringComparison.Ordinal)).ShouldEqual(1);
        QueryNames(standalone).ShouldEqual(["Plain"]);
        QueryNames(integration).ShouldEqual(["Book"]);
    }

    static string[] QueryNames(AdapterContribution contribution) => [.. contribution.Facts.OfType<ArtifactDeclarationFact>()
        .Where(fact => fact.Definition.Artifact.Kind == ArtifactKind.Query).Select(fact => fact.Definition.Name)];
}
