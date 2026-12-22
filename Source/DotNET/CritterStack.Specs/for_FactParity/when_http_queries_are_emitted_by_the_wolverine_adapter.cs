// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity;

/// <summary>Queries without persistence reads match the compatibility path when two of them return one model.</summary>
public class when_http_queries_are_emitted_by_the_wolverine_adapter : given.a_native_http_command_comparison
{
    const string Application =
        """
        namespace Wolverine.Http
        {
            public sealed class WolverineGetAttribute(string route) : System.Attribute;
        }
        namespace FactParity
        {
            public sealed record Item(int Id, string Name);
            public static class Endpoints
            {
                [Wolverine.Http.WolverineGet("/items")]
                public static System.Collections.Generic.IReadOnlyList<Item> List() => [];
                [Wolverine.Http.WolverineGet("/items/{id}")]
                public static Item? Find(int id) => null;
            }
        }
        """;

    void Because() => Compare(Application);

    [Fact] void should_be_admitted_by_the_real_runner() => IsAdmitted.ShouldBeTrue();
    [Fact] void should_match_the_artifacts() => ArtifactsMatchWithOnlyTheDocumentedDelta().ShouldBeTrue();
    [Fact] void should_match_the_relationships() => Relationships(Public).ShouldEqual(Relationships(Expected));
    [Fact] void should_match_the_diagnostics() => Diagnostics(Public).ShouldEqual(Diagnostics(Expected));
    [Fact] void should_match_the_source() => Public.Source.ShouldEqual(Expected.Source);
}
