// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

public class when_publishing_through_a_message_context : given.a_wolverine_attribute_middleware_application
{
    const string Source =
        """
        namespace ContextPublication;
        public record Command;
        public record FromBody;
        public static class CommandHandler
        {
            public static void Handle(Command message, Wolverine.Runtime.MessageContext context) => _ = context.SendAsync(new FromBody());
        }
        """;

    DotNetProjectCompilation _project = null!;
    AdapterContribution _result = null!;

    void Establish() => _project = CreateProject(Source);

    void Because() => _result = Analyze(_project);

    [Fact] void should_compile() => _project.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(_ => _.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();

    [Fact]
    void should_cascade_the_published_messages() => _result.Facts.OfType<RelationshipFact>()
        .Where(_ => _.Definition.Key.Kind == RelationshipKind.Publishes)
        .Select(_ => _.Definition.Key.Target.Value.Split('.')[^1])
        .Distinct()
        .ShouldContainOnly("FromBody");
}
