// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity;

public class when_native_handlers_return_unproved_consequences : given.a_native_http_command_comparison
{
    [Theory]
    [InlineData("WriteFile", "new WriteFile()")]
    [InlineData("(Started, WriteFile)", "(new Started(command.Id), new WriteFile())")]
    [InlineData("(Started, object)", "(new Started(command.Id), new WriteFile())")]
    void should_omit_the_entire_handler(string type, string value)
    {
        Compare(Application(type, value));

        Native.Diagnostics.Count(_ => _.Code == "WOLVERINE0033").ShouldEqual(1);
        Native.Facts.ShouldBeEmpty();
    }

    [Fact]
    void should_emit_a_concrete_cascade()
    {
        Compare(Application("Started", "new Started(command.Id)"));

        Native.Diagnostics.ShouldNotContain(_ => _.Code == "WOLVERINE0033");
        Native.Facts.OfType<RelationshipFact>().Count(_ => _.Definition.Key.Kind == RelationshipKind.Cascades).ShouldEqual(1);
    }

    static string Application(string type, string value) => $$"""
        namespace Wolverine
        {
            public interface ISideEffect;
        }
        namespace FactParity
        {
            public sealed record Start(System.Guid Id);
            public sealed record Started(System.Guid Id);
            public sealed class WriteFile : Wolverine.ISideEffect
            {
                public void Execute() { }
            }
            public static class StartHandler
            {
                public static {{type}} Handle(Start command) => {{value}};
            }
        }
        """;
}
