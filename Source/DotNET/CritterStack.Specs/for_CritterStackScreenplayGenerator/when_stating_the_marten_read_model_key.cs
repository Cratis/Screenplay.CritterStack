// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Diagnostics;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Serialization;
using Cratis.Screenplay.Syntax;

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayGenerator;

public class when_stating_the_marten_read_model_key : given.a_community_kitchen_application
{
    const string Domain = "Kitchen";
    const string IdentityMember = "public System.Guid CardKey { get; set; }";
    const string ConfiguredIdentity = "options.Schema.For<BatchCard>().Identity(card => card.CardKey);";
    const string RegisterProjection = "options.Projections.Add<BatchCardProjection>(JasperFx.Events.Projections.ProjectionLifecycle.Inline);";
    const string StoreRegistrationApi = """
        namespace Marten;

        public interface IDocumentStore;
        public static class MartenServiceCollectionExtensions
        {
            public static void AddMarten(this object services, System.Action<StoreOptions> configure) { }
            public static void AddMartenStore<T>(this object services, System.Action<StoreOptions> configure) where T : IDocumentStore { }
            public static void Include<T>(this MartenRegistry registry) where T : MartenRegistry, new() { }
        }
        """;

    [Theory]
    [InlineData("", "", "id")]
    [InlineData("[JasperFx.Identity] " + IdentityMember, "", "cardKey")]
    [InlineData(IdentityMember, ConfiguredIdentity, "cardKey")]
    [InlineData("", "options.Schema.For<BatchCard>().Identity(card => card.Id.ToString());", null)]
    [InlineData(IdentityMember, ConfiguredIdentity + " options.Schema.For<BatchCard>().Identity(card => card.Id);", null)]
    [InlineData("[JasperFx.Identity] public System.Guid CardKey;", "", null)]
    [InlineData("", "other.Schema.For<BatchCard>().Identity(card => card.Recipe);", "id")]
    void should_state_only_a_proven_representable_identity(string member, string configuration, string? key)
    {
        var project = Project(member, $$"""
            public static void Configure(Marten.StoreOptions options, Marten.StoreOptions other)
            {
                {{configuration}}
                {{RegisterProjection}}
            }
            """);
        foreach (var definition in Generate(project))
        {
            Assert.Equal(key, KeyOf(definition));
            if (key is not null) AssertCompiles(definition.Source);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    void should_omit_the_key_when_the_schema_helper_cannot_be_bound_to_the_projection_store(bool namedStore)
    {
        var addStore = namedStore ? "AddMartenStore<ICardStore>" : "AddMarten";
        var addProjection = namedStore ? RegisterProjection : "Projections(options);";
        var projectionHelper = namedStore ? "" : $"static void Projections(Marten.StoreOptions options) => {RegisterProjection}";
        var project = Project(IdentityMember, configuration: $$"""
            public interface ICardStore : Marten.IDocumentStore;
            public static void Configure(object services) => services.{{addStore}}(options =>
            {
                Schema(options);
                {{addProjection}}
            });
            static void Schema(Marten.StoreOptions options) => {{ConfiguredIdentity}}
            {{projectionHelper}}
            """);

        Generate(project).Select(KeyOf).ShouldEqual([null, null]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    void should_omit_the_key_when_a_registry_configures_the_model_in_one_of_several_stores(bool projectionInDefaultStore)
    {
        var project = Project(IdentityMember, configuration: $$"""
            public interface ICardStore : Marten.IDocumentStore;
            public class CardRegistry : Marten.MartenRegistry
            {
                public CardRegistry() => For<BatchCard>().Identity(card => card.CardKey);
            }
            public static void Configure(object services)
            {
                services.AddMarten(options => { {{(projectionInDefaultStore ? RegisterProjection : "")}} });
                services.AddMartenStore<ICardStore>(options =>
                {
                    options.Schema.Include<CardRegistry>();
                    {{(projectionInDefaultStore ? "" : RegisterProjection)}}
                });
            }
            """);

        Generate(project).Select(KeyOf).ShouldEqual([null, null]);
    }

    [Fact]
    void should_state_the_key_configured_on_the_options_of_the_projection_store()
    {
        var project = Project(IdentityMember, configuration: $$"""
            public interface ICardStore : Marten.IDocumentStore;
            public static void Configure(object services)
            {
                services.AddMarten(options => { });
                services.AddMartenStore<ICardStore>(options =>
                {
                    {{ConfiguredIdentity}}
                    {{RegisterProjection}}
                });
            }
            """);

        Generate(project).Select(KeyOf).ShouldEqual(["cardKey", "cardKey"]);
    }

    [Fact]
    void should_omit_the_key_when_another_project_configures_the_same_model()
    {
        var projection = Project(IdentityMember);
        using var image = new MemoryStream();
        projection.Compilation.Emit(image, cancellationToken: TestContext.Current.CancellationToken).Success.ShouldBeTrue();
        var tree = CSharpSyntaxTree.ParseText($$"""
            namespace Kitchen.Cards;

            public static class SchemaConfiguration
            {
                public static void Configure(Marten.StoreOptions options) => {{ConfiguredIdentity}}
            }
            """,
            path: "/workspace/Persistence/SchemaConfiguration.cs",
            cancellationToken: TestContext.Current.CancellationToken);
        var compilation = CSharpCompilation.Create(
            "Persistence",
            [tree],
            [.. projection.Compilation.References, MetadataReference.CreateFromImage(image.ToArray())],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        compilation.GetDiagnostics(TestContext.Current.CancellationToken)
            .Where(diagnostic => diagnostic.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error).ShouldBeEmpty();
        var configuration = new DotNetProjectCompilation
        {
            Name = "Persistence",
            ProjectPath = "/workspace/Persistence/Persistence.csproj",
            SourceRoot = "/workspace",
            Compilation = compilation,
            AuthoredSyntaxTrees = new HashSet<SyntaxTree> { tree },
            SourceContext = DotNetSourcePaths.Create(
                "Persistence/Persistence",
                new() { Version = 1, DisplayRoot = DotNetSourceDisplayRoot.Workspace, CasePolicy = DotNetSourcePathCasePolicy.Ordinal },
                [new() { SyntaxTree = tree, ProjectRelativePath = "SchemaConfiguration.cs", WorkspaceRelativePath = "Persistence/SchemaConfiguration.cs" }])
        };

        Generate(projection, configuration).Select(KeyOf).ShouldEqual([null, null]);
    }

    [Fact]
    void should_generate_the_same_source_and_diagnostics_with_a_report_for_a_keyed_model()
    {
        var project = Project();
        var generator = new CritterStackScreenplayGenerator();
        var options = new CritterStackScreenplayOptions { Domain = Domain };
        var definition = generator.Generate([project], options);
        var report = generator.GenerateReport([project], options);

        KeyOf(definition).ShouldEqual("id");
        report.Report.ShouldNotBeNull();
        report.Definition.Source.ShouldEqual(definition.Source);
        report.Definition.Diagnostics.SequenceEqual(definition.Diagnostics).ShouldBeTrue();
    }

    [Theory]
    [InlineData("id", false, "id")]
    [InlineData("recipe", false, null)]
    [InlineData("recipe", true, null)]
    [InlineData(null, true, "id")]
    void should_keep_the_lookup_and_only_state_a_compatible_key(string? by, bool list, string? key)
    {
        var parameter = by switch
        {
            "id" => "System.Guid id",
            null => "",
            _ => "System.Guid recipe"
        };
        var result = list ? "BatchCard[]" : "BatchCard?";
        var body = list ? "[]" : "null";

        // Wolverine does not expose primitive endpoint parameters as query members.
        var project = Project(recipeType: "System.Guid", endpoint: $$"""
            [Wolverine.Http.WolverineGet("/batches")]
            public static {{result}} Get({{parameter}}) => {{body}};
            """);

        foreach (var (definition, baseline) in Generate(project).Zip(WithoutFacadeKeys(project)))
        {
            var syntax = Observe(definition);
            var query = Assert.Single(syntax.Queries);
            Assert.Equal(by, query.By?.Name);
            Assert.Equal(list, query.ReturnType.IsCollection);
            Assert.Equal(key, KeyOf(definition));
            if (key is null) definition.Source.ShouldEqual(baseline.Source);
            if (!list)
            {
                AssertCompiles(definition.Source);
                CanonicalModel(definition.Source).SequenceEqual(CanonicalModel(baseline.Source)).ShouldBeTrue();
            }
            else if (by is null)
            {
                AssertCompiles(definition.Source);
            }
        }
    }

    [Fact]
    void should_leave_the_standalone_marten_adapter_without_a_key()
    {
        var contribution = new MartenScreenplayAdapter().Analyze(new DotNetAnalysisContext([Project()]), new());
        KeyOf(new ScreenplayDefinitionGenerator().Generate([contribution], new() { Domain = Domain })).ShouldBeNull();
    }

    static DotNetProjectCompilation Project(
        string member = "",
        string? configuration = null,
        string recipeType = "string",
        string endpoint = "") => CreateProject(
    [
        (StoreRegistrationApi, "MartenStoreRegistrationApi.cs"),
        ($$"""
        using Marten;

        namespace Kitchen.Cards;

        public record BatchPlanned(System.Guid Id, {{recipeType}} Recipe);
        public class BatchCard
        {
            public System.Guid Id { get; set; }
            public {{recipeType}} Recipe { get; set; } = default!;
            {{member}}
        }
        public class BatchCardProjection : Marten.Events.Aggregation.SingleStreamProjection<BatchCard, System.Guid>
        {
            public static BatchCard Create(BatchPlanned planned) => new() { Id = planned.Id, Recipe = planned.Recipe };
        }
        public static class Configuration
        {
            {{configuration ?? $"public static void Configure(Marten.StoreOptions options) => {RegisterProjection}"}}
        }
        public static class BatchCardEndpoint
        {
            {{endpoint}}
        }
        """, "Kitchen/Cards/BatchCard.cs")
    ]);

    static IEnumerable<GeneratedScreenplayDefinition> Generate(params DotNetProjectCompilation[] projects)
    {
        var options = new CritterStackScreenplayOptions { Domain = Domain };
        yield return new CritterStackScreenplayGenerator().Generate(projects, options);
        yield return new CritterStackScreenplayGenerator([new MartenScreenplayAdapter(), new WolverineScreenplayAdapter()]).Generate(projects, options);
    }

    static IEnumerable<GeneratedScreenplayDefinition> WithoutFacadeKeys(DotNetProjectCompilation project)
    {
        var context = new DotNetAnalysisContext([project]);
        var generator = new ScreenplayDefinitionGenerator();
        var options = new ScreenplayGenerationOptions { Domain = Domain };
        yield return generator.Generate([new CritterStackScreenplayAdapter().Analyze(context, new())], options);
        var snapshot = DotNetAdapterRunner.Run(
            [DotNetAdapterRegistration.For(new MartenScreenplayAdapter()), DotNetAdapterRegistration.For(new WolverineScreenplayAdapter())],
            context,
            new());
        yield return generator.Generate(snapshot, options);
    }

    static string? KeyOf(GeneratedScreenplayDefinition definition) =>
        Assert.Single(Observe(definition).Models).Properties.SingleOrDefault(property => property.IsKey)?.Name;

    static ModelSyntax Observe(GeneratedScreenplayDefinition definition)
    {
        var visitor = new ModelSyntax();
        visitor.VisitApplication(definition.Application);
        return visitor;
    }

    static byte[] CanonicalModel(string source) => SemanticModelSerializer.Serialize(AssertCompiles(source).Model);

    static SemanticCompilation AssertCompiles(string source)
    {
        var catalog = SemanticIdentityCatalog.Empty(ApplicationIdentity.Create(Domain));
        var document = SemanticSourceDocument.Create(catalog.ResolveDocument("model"), "model", "Model.play", source);
        var result = new SemanticModelCompiler().Compile(Domain, SemanticDocumentSet.Create([document], catalog));
        Assert.True(result.Success, source + "\n" + string.Join('\n', result.Diagnostics.Select(diagnostic => $"{diagnostic.Code}: {diagnostic.Message}")));
        return result.Value!;
    }

    sealed class ModelSyntax : ScreenplaySyntaxWalker
    {
        public List<ReadModelSyntax> Models { get; } = [];
        public List<QuerySyntax> Queries { get; } = [];

        public override void VisitReadModel(ReadModelSyntax syntax) => Models.Add(syntax);
        public override void VisitQuery(QuerySyntax syntax) => Queries.Add(syntax);
    }
}
