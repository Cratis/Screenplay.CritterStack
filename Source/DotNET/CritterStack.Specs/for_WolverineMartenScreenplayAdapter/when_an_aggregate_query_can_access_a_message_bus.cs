// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.for_FactParity.given;

namespace Cratis.CritterStack.Screenplay.for_WolverineMartenScreenplayAdapter;

public class when_an_aggregate_query_can_access_a_message_bus : a_marten_aggregate_query_workflow
{
    const string ResolveBus = "ServiceProviderServiceExtensions.GetRequiredService<Wolverine.IMessageBus>(services)";
    const string Services = """
        public static class ServiceProviderServiceExtensions
        {
            public static T GetRequiredService<T>(this System.IServiceProvider provider) where T : notnull => throw new System.NotImplementedException();
        }
        """;

    public static TheoryData<string, string> Cases => new()
    {
        {
            "captured endpoint constructor parameter",
            """
            public sealed class BookEndpoint(Wolverine.IMessageBus bus)
            {
                [Wolverine.Http.WolverineGet("/books/{bookId}")]
                public Book Get([Wolverine.Marten.ReadAggregate] Book book)
                {
                    _ = bus.InvokeForTenantAsync("tenant", book);
                    return book;
                }
            }
            """
        },
        {
            "bus resolved into a local",
            BookEndpoint(ReadBook(
                body: $"{{ var bus = {ResolveBus}; _ = bus.InvokeForTenantAsync(\"tenant\", book); return book; }}",
                parameters: $"{Read}, System.IServiceProvider services")) + Services
        },
        {
            "bus resolved in a chained call",
            BookEndpoint(ReadBook(
                body: $"{{ _ = {ResolveBus}.InvokeForTenantAsync(\"tenant\", book); return book; }}",
                parameters: $"{Read}, System.IServiceProvider services")) + Services
        },
        {
            "bus field in a matched stage",
            EndpointWithAudit("""
                public static class Audit
                {
                    static Wolverine.IMessageBus bus = null!;
                    public static void Before() => _ = bus.InvokeForTenantAsync("tenant", new object());
                }
                """)
        },
        {
            "bus property in an unmatched validation stage",
            EndpointWithAudit("""
                public static class Audit
                {
                    static Wolverine.IMessageBus Bus { get; } = null!;
                    public static void Validate() => _ = Bus.InvokeForTenantAsync("tenant", new object());
                }
                """)
        },
        {
            "captured constructor parameter in a stage",
            EndpointWithAudit("""
                public sealed class Audit(Wolverine.IMessageBus bus)
                {
                    public void Before() => _ = bus.InvokeForTenantAsync("tenant", new object());
                }
                """)
        },
        {
            "same-class helper using an inherited bus field",
            """
            public abstract class EndpointBase
            {
                protected Wolverine.IMessageBus Bus = null!;
            }
            public sealed class BookEndpoint : EndpointBase
            {
                [Wolverine.Http.WolverineGet("/books/{bookId}")]
                public Book Get([Wolverine.Marten.ReadAggregate] Book book)
                {
                    Notify(book);
                    return book;
                }
                void Notify(Book book) => _ = Bus.InvokeForTenantAsync("tenant", book);
            }
            """
        }
    };

    [Theory]
    [MemberData(nameof(Cases))]
    void should_omit_the_query_when_the_endpoint_or_a_stage_can_access_a_bus(string name, string application)
    {
        var result = Analyze(application);

        (name, result.Diagnostics.Count(diagnostic => diagnostic.Code == WolverineDiagnosticCodes.IntegrationEntryPointOmitted &&
            diagnostic.Subject!.Value.Contains("BookEndpoint", StringComparison.Ordinal))).ShouldEqual((name, 1));
        result.Facts.ShouldBeEmpty();
    }

    [Fact]
    void should_emit_the_query_with_an_unrelated_injected_service_and_helper()
    {
        var result = Analyze("""
            public interface IQueryLogger { void Record(string title); }
            public sealed class BookEndpoint(IQueryLogger logger)
            {
                [Wolverine.Http.WolverineGet("/books/{bookId}")]
                public Book Get([Wolverine.Marten.ReadAggregate] Book book)
                {
                    Record(book);
                    return book;
                }
                void Record(Book book) => logger.Record(book.Title);
            }
            """);

        result.Facts.OfType<ArtifactDeclarationFact>().Where(fact => fact.Definition.Artifact.Kind == ArtifactKind.Query)
            .Select(fact => fact.Definition.Name).ToArray().ShouldEqual(["Book"]);
        result.Diagnostics.Any(diagnostic => diagnostic.Code == WolverineDiagnosticCodes.IntegrationEntryPointOmitted).ShouldBeFalse();
    }

    static string EndpointWithAudit(string type) => BookEndpoint(ReadBook(), "[Wolverine.Attributes.Middleware(typeof(Audit))]") + type;

    static AdapterContribution Analyze(string application) => new WolverineMartenScreenplayAdapter().Analyze(new([QueryProject(application)]), new());
}
