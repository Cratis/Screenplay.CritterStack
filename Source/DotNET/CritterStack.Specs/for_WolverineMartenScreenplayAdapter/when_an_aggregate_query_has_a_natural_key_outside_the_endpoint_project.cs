// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.for_FactParity.given;

namespace Cratis.CritterStack.Screenplay.for_WolverineMartenScreenplayAdapter;

public class when_an_aggregate_query_has_a_natural_key_outside_the_endpoint_project : a_marten_aggregate_query_workflow
{
    const string KeyTypes = """
        namespace JasperFx.Events.Aggregation
        {
            [System.AttributeUsage(System.AttributeTargets.Property)]
            public class NaturalKeyAttribute : System.Attribute;
        }

        namespace Library
        {
            public sealed class OrderKeyAttribute : JasperFx.Events.Aggregation.NaturalKeyAttribute;
            public readonly record struct OrderCode(string Value);
        }
        """;

    const string Endpoint = """
        public static class OrderEndpoint
        {
            [Wolverine.Http.WolverineGet("/orders/{code}")]
            public static Order Get([Wolverine.Marten.ReadAggregate] Order order) => order;
        }
        """;

    [Fact]
    void should_omit_a_query_when_the_referenced_aggregate_declares_a_derived_key_attribute()
    {
        var library = KeyLibrary("""
            namespace FactParity
            {
                public sealed record Order(System.Guid Id, [property: Library.OrderKey] Library.OrderCode Code);
            }
            """);

        ShouldOmitQuery(QueryProject(Endpoint, library.Compilation.ToMetadataReference()), library);
    }

    [Fact]
    void should_omit_a_query_when_the_aggregate_inherits_a_key_from_a_metadata_base_type()
    {
        var library = KeyLibrary("""
            namespace Library
            {
                public abstract record OrderIdentity([property: JasperFx.Events.Aggregation.NaturalKey] OrderCode Code);
            }
            """);
        using var image = new MemoryStream();
        library.Compilation.Emit(image, cancellationToken: TestContext.Current.CancellationToken).Success.ShouldBeTrue();

        ShouldOmitQuery(QueryProject(
            "public sealed record Order(System.Guid Id, Library.OrderCode Code) : Library.OrderIdentity(Code);" + Endpoint,
            MetadataReference.CreateFromImage(image.ToArray())));
    }

    static DotNetProjectCompilation KeyLibrary(string types)
    {
        var tree = CSharpSyntaxTree.ParseText(KeyTypes + types, path: "/workspace/OrderKeyLibrary/OrderKeys.cs");
        return new()
        {
            Name = "OrderKeyLibrary",
            ProjectPath = "/workspace/OrderKeyLibrary/OrderKeyLibrary.csproj",
            SourceRoot = "/workspace",
            AuthoredSyntaxTrees = new HashSet<SyntaxTree> { tree },
            Compilation = CSharpCompilation.Create(
                "OrderKeyLibrary",
                [tree],
                SharedPlatformReferences.All,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary))
        };
    }

    static void ShouldOmitQuery(DotNetProjectCompilation project, params DotNetProjectCompilation[] referencedProjects)
    {
        var result = new WolverineMartenScreenplayAdapter().Analyze(new([project, .. referencedProjects]), new());

        result.Diagnostics.Count(diagnostic => diagnostic.Code == WolverineDiagnosticCodes.IntegrationEntryPointOmitted &&
            diagnostic.Subject!.Value.Contains("OrderEndpoint", StringComparison.Ordinal)).ShouldEqual(1);
        result.Diagnostics.Any(diagnostic => diagnostic.Code == WolverineDiagnosticCodes.NaturalKeyIdentityOmitted).ShouldBeFalse();
        result.Facts.ShouldBeEmpty();
    }
}
