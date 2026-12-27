// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using static Cratis.CritterStack.Screenplay.for_FactParity.given.fact_vectors;

namespace Cratis.CritterStack.Screenplay.for_FactParity.given;

/// <summary>Session writes analyzed through the public adapters against a metadata reference matching the pinned API surface.</summary>
public abstract class a_session_write_application
{
    protected const string IntegratedStore = "builder.Services.AddMarten(\"Host=localhost\").IntegrateWithWolverine();";
    protected const string ExplicitSave = "await session.SaveChangesAsync();";
    protected const string Start = "session.Events.StartStream<Order>(command.Id, new OrderPlaced(command.Id));";
    protected const string Append = "session.Events.Append(command.Id, new OrderPlaced(command.Id));";
    protected const string Store = "session.Store(new Order(command.Id));";
    protected const string Policy = "options.Policies.AutoApplyTransactions();";
    protected const string PolicyWithIdempotency = "options.Policies.AutoApplyTransactions(Wolverine.Persistence.IdempotencyStyle.None);";

    const string Imports = """
        using Marten;
        using Microsoft.Extensions.DependencyInjection;
        using Wolverine;
        using Wolverine.Attributes;
        using Wolverine.Http;
        using Wolverine.Marten;
        using System.Threading.Tasks;
        """;

    const string Types = """
        public sealed record Order(System.Guid Id);
        public sealed record OrderPlaced(System.Guid Id);
        public readonly record struct OrderId(System.Guid Value)
        {
            public static implicit operator System.Guid(OrderId id) => id.Value;
        }
        """;

    static readonly CritterStackScreenplayOptions _options = new() { Domain = "FactParity" };
    static readonly Lazy<MetadataReference[]> _framework = new(() =>
    {
        var wolverine = Reference("Wolverine", session_write_framework.Wolverine, image: true);
        var marten = Reference("Marten", session_write_framework.Marten, image: true);
        var web = Reference("Microsoft.AspNetCore", session_write_framework.Web, image: true);
        return [wolverine, marten, web,
            Reference("Wolverine.Marten", session_write_framework.Integration, true, wolverine, marten),
            Reference("Wolverine.Http", session_write_framework.Http, true, web)];
    });

    protected static string Host(string setup) => $$"""
        builder.UseWolverine(options => { {{setup}} });
        """;

    protected static string EntryPoint(
        bool http,
        string body,
        string parameters = "Marten.IDocumentSession session",
        string members = "",
        string attribute = "",
        string declaration = "static class OrderHandler",
        string modifier = "static",
        string returns = "async Task") => $$"""
        public {{declaration}}
        {
            {{(http ? "[WolverinePost(\"/orders\")]" : "")}}
            {{attribute}}
            public {{modifier}} {{returns}} {{(http ? "Post" : "Handle")}}(PlaceOrder command, {{parameters}})
            {
                {{body}}
            }

            {{members}}
        }
        """;

    protected static DotNetProjectCompilation Application(
        string entryPoint,
        string setup = "",
        string request = "System.Guid Id",
        string declarations = "",
        string additionalSource = "",
        string requestBase = "",
        params MetadataReference[] references) => Project(
        [
            CSharpSyntaxTree.ParseText(
                $$"""
                {{Imports}}
                namespace FactParity;

                {{Types}}
                public sealed record PlaceOrder({{request}}){{requestBase}};
                {{declarations}}

                [WolverineIgnore]
                public static class Configuration
                {
                    public static void Configure(Microsoft.Extensions.Hosting.IHostBuilder builder)
                    {
                        new ServiceCollection().AddMarten("Host=localhost").IntegrateWithWolverine();
                        {{(setup.Length == 0 ? Host("") : setup)}}
                    }
                }

                {{entryPoint}}
                """,
                path: "/workspace/FactParity/Application.cs"),
            CSharpSyntaxTree.ParseText(additionalSource, path: "/workspace/FactParity/Additional.cs")
        ],
        [.. _framework.Value, .. references]);

    protected static DotNetProjectCompilation HostedApplication(
        string entryPoint, string store = IntegratedStore, string additionalStartup = "", params MetadataReference[] references)
    {
        var startup = CSharpSyntaxTree.ParseText(
            $$"""
            {{Imports}}
            using Microsoft.AspNetCore.Builder;
            using Microsoft.Extensions.DependencyInjection.Extensions;

            var builder = WebApplication.CreateBuilder();
            {{store}}
            builder.Host.UseWolverine(discovery: ExtensionDiscovery.ManualOnly);
            {{additionalStartup}}
            builder.Services.AddWolverineHttp();
            var app = builder.Build();
            app.MapWolverineEndpoints();
            app.Run();
            """,
            path: "/workspace/FactParity/Program.cs");
        var application = CSharpSyntaxTree.ParseText(
            $$"""
            {{Imports}}
            namespace FactParity;

            {{Types}}
            public sealed record PlaceOrder(System.Guid Id);
            public sealed record OrderNotice(System.Guid Id);
            {{entryPoint}}
            """,
            path: "/workspace/FactParity/Application.cs");
        SyntaxTree[] trees = [startup, application];
        var compilation = CSharpCompilation.Create(
            "FactParity",
            trees,
            [.. SharedPlatformReferences.All, .. _framework.Value, .. references],
            new CSharpCompilationOptions(OutputKind.ConsoleApplication));
        compilation.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
        return new()
        {
            Name = "FactParity",
            ProjectPath = "/workspace/FactParity/FactParity.csproj",
            SourceRoot = "/workspace",
            SourceContext = DotNetSourcePaths.Create(
                "FactParity/FactParity",
                new() { Version = 1, DisplayRoot = DotNetSourceDisplayRoot.Workspace, CasePolicy = DotNetSourcePathCasePolicy.Ordinal },
                [.. trees.Select(tree => new DotNetSourceDocument
                {
                    SyntaxTree = tree,
                    ProjectRelativePath = Path.GetFileName(tree.FilePath),
                    WorkspaceRelativePath = $"FactParity/{Path.GetFileName(tree.FilePath)}"
                })]),
            Compilation = compilation,
            AuthoredSyntaxTrees = trees.ToHashSet()
        };
    }

    protected static GeneratedScreenplayDefinition Combined(DotNetProjectCompilation project) =>
        new CritterStackScreenplayGenerator().Generate([project], _options);

    protected static GeneratedScreenplayDefinition Independent(DotNetProjectCompilation project, bool integration = true) =>
        new CritterStackScreenplayGenerator(integration
            ? [new MartenScreenplayAdapter(), new WolverineScreenplayAdapter(), new WolverineMartenScreenplayAdapter()]
            : [new MartenScreenplayAdapter(), new WolverineScreenplayAdapter()]).Generate([project], _options);

    protected static string[] CommandNames(GeneratedScreenplayDefinition result) =>
    [
        .. result.Graph.Artifacts.Where(artifact => artifact.Key.Kind == ArtifactKind.Command)
            .SelectMany(artifact => artifact.Variants).Select(variant => variant.Definition.Name)
    ];

    protected static string ProductionJson(GeneratedScreenplayDefinition result) => JsonSerializer.Serialize(result.Graph.Relationships
        .SelectMany(relationship => relationship.Definitions).Where(definition => definition.Key.Kind == RelationshipKind.Produces)
        .Select(definition => definition.Key));

    protected static string[] ProducedEvents(GeneratedScreenplayDefinition result) =>
    [
        .. result.Graph.Relationships.SelectMany(relationship => relationship.Definitions)
            .Where(definition => definition.Key.Kind == RelationshipKind.Produces)
            .Select(definition => result.Graph.Artifacts.Single(artifact => artifact.Key.Subject == definition.Key.Target &&
                artifact.Key.Kind == ArtifactKind.Event).Variants.Single().Definition.Name)
    ];

    protected static string DiagnosticJson(GeneratedScreenplayDefinition result, string code) =>
        JsonSerializer.Serialize(result.Diagnostics.Where(diagnostic => diagnostic.Code == code));

    protected static MetadataReference External(string source, bool image, string name = "External") =>
        Reference(name, source, image, _framework.Value);

    static MetadataReference Reference(string name, string source, bool image, params MetadataReference[] references)
    {
        var compilation = CSharpCompilation.Create(
            name,
            [CSharpSyntaxTree.ParseText(source)],
            [.. SharedPlatformReferences.All, .. references],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        if (!image)
        {
            return compilation.ToMetadataReference();
        }

        using var stream = new MemoryStream();
        compilation.Emit(stream, cancellationToken: TestContext.Current.CancellationToken).Success.ShouldBeTrue();
        return MetadataReference.CreateFromImage(stream.ToArray());
    }
}
