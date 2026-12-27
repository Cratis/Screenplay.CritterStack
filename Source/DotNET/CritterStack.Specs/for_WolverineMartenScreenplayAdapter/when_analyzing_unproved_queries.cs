// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.for_FactParity.given;

namespace Cratis.CritterStack.Screenplay.for_WolverineMartenScreenplayAdapter;

public class when_analyzing_unproved_queries : a_marten_aggregate_query_workflow
{
    const string BusParameter = Read + ", Wolverine.IMessageBus bus";
    const string InvokeInTenant = "{ bus.InvokeForTenantAsync(\"tenant\", new BookRegistered(book.Id, book.Title)); return book; }";
    const string OwnOrderKey = """
        public sealed record Order(System.Guid Id, [property: JasperFx.Events.Aggregation.NaturalKey] OrderCode Code);
        """;
    const string InheritedOrderKey = """
        public abstract record OrderIdentity([property: JasperFx.Events.Aggregation.NaturalKey] OrderCode Code);
        public sealed record Order(System.Guid Id, OrderCode Code) : OrderIdentity(Code);
        """;

    public static TheoryData<string, string> Cases => new()
    {
        { "wrapped task", BookEndpoint(ReadBook("System.Threading.Tasks.Task<Book>", "=> System.Threading.Tasks.Task.FromResult(book);")) },
        { "helper call", BookEndpoint(ReadBook(body: "=> Pass(book);") + "static Book Pass(Book value) => value;") },
        { "with expression", BookEndpoint(ReadBook(body: "=> book with { Title = \"other\" };")) },
        { "new instance", BookEndpoint(ReadBook(body: "=> new(book.Id, book.Title);")) },
        { "local alias", BookEndpoint(ReadBook(body: "{ var value = book; return value; }")) },
        { "reassigned local", BookEndpoint(ReadBook(body: "{ var value = book; value = new(book.Id, book.Title); return (value); }")) },
        { "reassigned parameter", BookEndpoint(ReadBook(body: "{ book = new(book.Id, book.Title); return book; }")) },
        { "null for a non-nullable return", BookEndpoint(ReadBook(body: "=> null;")) },
        { "only null", BookEndpoint(ReadBook("Book?", "=> null;")) },
        { "implicit conversion", BookEndpoint(ReadBook(body: "=> new BookEnvelope(book);")) },
        { "parenthesized implicit conversion", BookEndpoint(ReadBook(body: "=> ((new BookEnvelope(book)));")) },
        { "implicit conversion in conditional", BookEndpoint(ReadBook(body: "=> book.Id == System.Guid.Empty ? book : (new BookEnvelope(book));")) },
        { "IResult", BookEndpoint(ReadBook("Wolverine.Http.IResult", "=> Wolverine.Http.Results.Ok(book);")) },
        { "tuple", BookEndpoint(ReadBook("(Book, bool)", "=> (book, true);")) },
        { "collection", BookEndpoint(ReadBook("Book[]", "=> [book];")) },
        { "different type", BookEndpoint(ReadBook("BookSummary", "=> new(book.Title);")) },
        { "generic read aggregate", BookEndpoint(ReadBook(parameters: "[Wolverine.Marten.ReadAggregate<BookKey>] Book book")) },
        { "named natural key", BookEndpoint(ReadBook(parameters: "[Wolverine.Marten.ReadAggregate(NaturalKey = typeof(BookKey))] Book book")) },
        { "natural key by route convention", ReadByNaturalKey("/orders/{code}", "[Wolverine.Marten.ReadAggregate]") },
        { "natural key with named route argument", ReadByNaturalKey("/orders/{code}", "[Wolverine.Marten.ReadAggregate(\"code\")]") },
        { "natural key with named query string argument", ReadByNaturalKey("/orders", "[Wolverine.Marten.ReadAggregate(\"code\")]") },
        { "inherited natural key by route convention", ReadByNaturalKey("/orders/{code}", "[Wolverine.Marten.ReadAggregate]", inherited: true) },
        { "custom read aggregate", BookEndpoint(ReadBook(parameters: "[CustomRead] Book book")) },
        { "generic HTTP aggregate", BookEndpoint(ReadBook(parameters: "[Wolverine.Http.Marten.Aggregate<BookKey>] Book book")) },
        { "HTTP aggregate", BookEndpoint(ReadBook(parameters: "[Wolverine.Http.Marten.Aggregate] Book book")) },
        { "write aggregate", BookEndpoint(ReadBook(parameters: "[Wolverine.Marten.WriteAggregate] Book book")) },
        { "consistent HTTP aggregate", BookEndpoint(ReadBook(parameters: "[Wolverine.Http.Marten.ConsistentAggregate] Book book")) },
        { "consistent Marten aggregate", BookEndpoint(ReadBook(parameters: "[Wolverine.Marten.ConsistentAggregate] Book book")) },
        { "aggregate handler", BookEndpoint(ReadBook(), "[Wolverine.Marten.AggregateHandler]") },
        { "two aggregates", BookEndpoint(ReadBook(parameters: $"{Read}, [Wolverine.Marten.ReadAggregate] Book other")) },
        { "second read model", BookEndpoint(ReadBook(parameters: $"{Read}, [Wolverine.Persistence.EventSourcing.ReadModel] Book other")) },
        { "entity", BookEndpoint(ReadBook(parameters: $"{Read}, [Wolverine.Persistence.Entity] Book other")) },
        { "two endpoint attributes", BookEndpoint(ReadBook().Replace(Get, $"{Get} [Wolverine.Http.WolverineQuery(\"/other\")]", StringComparison.Ordinal)) },
        { "QUERY verb", BookEndpoint("[Wolverine.Http.WolverineQuery(\"/books\")] public static Book Get(" + Read + ") => book;") },
        { "partial endpoint", BookEndpoint($"{Get} public static partial Book Get({Read}); public static partial Book Get(Book book) => book;") },
        { "named store", BookEndpoint(ReadBook(), "[Wolverine.Marten.MartenStore(typeof(IBookStore))]") },
        { "session load", BookEndpoint(ReadBook(body: "{ session.Load<Book>(book.Id); return book; }", parameters: $"{Read}, Marten.IQuerySession session")) },
        { "bus publish", BookEndpoint(ReadBook(body: "{ bus.PublishAsync(new BookRegistered(book.Id, book.Title)); return book; }", parameters: $"{Read}, Wolverine.IMessageBus bus")) },
        { "tenant bus invocation", BookEndpoint(ReadBook(body: InvokeInTenant, parameters: BusParameter)) },
        {
            "bus passed to a helper",
            BookEndpoint(ReadBook(body: "{ Forward(bus, book); return book; }", parameters: BusParameter) + """
                static void Forward(Wolverine.IMessageBus bus, Book book) =>
                    bus.InvokeForTenantAsync("tenant", new BookRegistered(book.Id, book.Title));
                """)
        },
        { "bus in a field", BookEndpoint(ReadBook(body: InvokeInTenant) + "static Wolverine.IMessageBus bus = null!;") },
        { "bus in a property", BookEndpoint(ReadBook(body: InvokeInTenant) + "static Wolverine.IMessageBus bus { get; } = null!;") },
        {
            "bus in middleware stage",
            BookEndpoint(ReadBook(), "[Wolverine.Attributes.Middleware(typeof(Audit))]") + """
                public static class Audit
                {
                    public static void Before(Wolverine.IMessageBus bus) => bus.InvokeForTenantAsync("tenant", new object());
                }
                """
        },
        { "Marten operation", BookEndpoint(ReadBook(body: "{ Wolverine.Marten.MartenOps.Store(book); return book; }")) },
        { "stream operation", BookEndpoint(ReadBook(body: "{ session.Events.ArchiveStream(book.Id); return book; }", parameters: $"{Read}, Marten.IDocumentSession session")) },
        { "stage loading state", BookEndpoint(ReadBook() + "public static Book? Load(Marten.IQuerySession session) => session.Load<Book>(System.Guid.Empty);") },
        { "stage writing state", BookEndpoint(ReadBook() + "public static void Before(Marten.IDocumentSession session) => session.Events.ArchiveStream(System.Guid.Empty);") },
        { "stage publishing", BookEndpoint(ReadBook() + "public static System.Threading.Tasks.ValueTask Before(Wolverine.IMessageBus bus) => bus.PublishAsync(new BookRegistered(System.Guid.Empty, \"\"));") },
        { "stage without a body", BookEndpoint(ReadBook() + "public static extern void Before();") },
        { "unresolved middleware", BookEndpoint(ReadBook(), "[Wolverine.Attributes.Middleware(typeof(External.Audit))]") }
    };

    [Theory]
    [MemberData(nameof(Cases))]
    void should_report_only_the_unproved_workflow_without_query_facts(string name, string application)
    {
        var project = QueryProject(application, ExternalMiddleware());

        var result = new WolverineMartenScreenplayAdapter().Analyze(new([project]), new());

        (name, result.Diagnostics.Count(diagnostic => diagnostic.Code == WolverineDiagnosticCodes.IntegrationEntryPointOmitted &&
            diagnostic.Subject!.Value.Contains("BookEndpoint", StringComparison.Ordinal))).ShouldEqual((name, 1));
        result.Facts.ShouldBeEmpty();
    }

    static string ReadByNaturalKey(string route, string attribute, bool inherited = false) => $$"""
        public readonly record struct OrderCode(string Value);
        {{(inherited ? InheritedOrderKey : OwnOrderKey)}}

        public static class BookEndpoint
        {
            [Wolverine.Http.WolverineGet("{{route}}")]
            public static Order Get({{attribute}} Order order) => order;
        }
        """;
}
