// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

public class when_message_type_middleware_validates_before_finally : given.a_wolverine_attribute_middleware_application
{
    const string Source =
        """
        namespace ValidatingMiddleware;
        public record Command;
        public record Other;
        public record FinallyNotice;
        public record NeverNotice;
        public static class CommandHandler { public static void Handle(Command message) { } }
        public sealed class Audit
        {
            public static void Validate(Command message) { }
            static Wolverine.IMessageBus Bus => null!;
            public static System.Threading.Tasks.Task Finally() => Bus.PublishAsync(new FinallyNotice());
        }
        public sealed class UnmatchedAudit
        {
            public static void Validate(Other message) { }
            public static System.Threading.Tasks.Task Finally(Command message, Wolverine.IMessageBus bus) => bus.PublishAsync(new NeverNotice());
        }
        public static class Configuration
        {
            public static void Configure(Wolverine.WolverineOptions options)
            {
                options.Policies.ForMessagesOfType<Command>().AddMiddleware<Audit>();
                options.Policies.ForMessagesOfType<Command>().AddMiddleware<UnmatchedAudit>();
            }
        }
        """;

    DotNetProjectCompilation _project = null!;
    AdapterContribution _result = null!;

    void Establish() => _project = CreateProject(Source);

    void Because() => _result = Analyze(_project);

    [Fact]
    void should_run_finally_only_after_a_matching_validation() => _result.Facts.OfType<RelationshipFact>()
        .Where(_ => _.Definition.Key.Kind is RelationshipKind.Cascades or RelationshipKind.Publishes)
        .Select(_ => _.Definition.Key.Target.Value.Split('.')[^1])
        .ShouldContainOnly("FinallyNotice");
}
