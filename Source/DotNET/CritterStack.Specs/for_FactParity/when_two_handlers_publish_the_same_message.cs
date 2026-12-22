// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity;

/// <summary>A message shared by several handlers is declared once and keeps every relationship.</summary>
public class when_two_handlers_publish_the_same_message : given.a_native_http_command_comparison
{
    const string Application =
        """
        namespace FactParity
        {
            [Wolverine.WolverineIgnore]
            public sealed class Ignored;
            public sealed record First(string Code);
            public sealed record Second(string Code);
            public sealed record Shared(string Code);
            public static class FirstHandler
            {
                public static Shared Handle(First message) => new(message.Code);
            }
            public static class SecondHandler
            {
                public static Shared Handle(Second message) => new(message.Code);
            }
        }
        """;

    void Because() => Compare(Application);

    [Fact] void should_be_admitted_by_the_real_runner() => IsAdmitted.ShouldBeTrue();
    [Fact]
    void should_declare_the_shared_message_once() =>
        Public.Graph.Artifacts.SelectMany(_ => _.Variants).Count(_ => _.Definition.Name == "Shared").ShouldEqual(1);
    [Fact] void should_keep_both_relationships() => Native.Facts.OfType<RelationshipFact>().Count(_ => _.Definition.Key.Kind == RelationshipKind.Cascades).ShouldEqual(2);
    [Fact] void should_match_the_relationships() => Relationships(Public).ShouldEqual(Relationships(Expected));
    [Fact] void should_match_the_source() => Public.Source.ShouldEqual(Expected.Source);
}
