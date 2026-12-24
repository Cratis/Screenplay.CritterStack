// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

public class when_matched_stages_publish_through_the_bus : given.a_wolverine_attribute_middleware_application
{
    const string Source =
        """
        namespace Wolverine { public interface IMessageContext : IMessageBus; }
        namespace Publishing
        {
            using Wolverine;
            using Wolverine.Attributes;
            public record Command;
            public record Request;
            public record FromBefore;
            public record FromValidate;
            public record FromAfter;
            public record FromFinally;
            public record FromMiddleware;
            public record FromMiddlewareValidate;
            public record FromHandlerAndStage;
            public record FromEndpointStage;
            public static class Audit
            {
                public static void Before(Command command, IMessageBus bus) => bus.PublishAsync(new FromMiddleware());
                public static void Validate(Command command, IMessageBus bus) => bus.PublishAsync(new FromMiddlewareValidate());
            }
            [Middleware(typeof(Audit))]
            public static class CommandHandler
            {
                public static void Before(Command command, IMessageBus bus) => bus.PublishAsync(new FromBefore());
                public static void Validate(Command command, IMessageContext context) => context.PublishAsync(new FromValidate());
                public static void After(Command command, Wolverine.Runtime.MessageContext context) => context.PublishAsync(new FromAfter());
                public static void Finally(Command command, IMessageBus bus)
                {
                    bus.PublishAsync(new FromFinally());
                    bus.PublishAsync(new FromHandlerAndStage());
                }
                public static void Handle(Command command, IMessageBus bus) => bus.PublishAsync(new FromHandlerAndStage());
            }
            public static class Endpoint
            {
                public static void Before(Request request, IMessageBus bus) => bus.PublishAsync(new FromEndpointStage());
                [Wolverine.Http.WolverinePost("/requests")]
                public static void Post(Request request) { }
            }
        }
        """;

    static readonly string[] _expected =
    [
        "Command>FromAfter", "Command>FromBefore", "Command>FromFinally", "Command>FromHandlerAndStage", "Command>FromMiddleware",
        "Command>FromMiddlewareValidate", "Command>FromValidate", "Request>FromEndpointStage"
    ];

    DotNetProjectCompilation _project = null!;
    AdapterContribution _combined = null!;
    AdapterContribution _independent = null!;

    void Establish() => _project = CreateProject(Source);

    void Because()
    {
        _combined = Analyze(_project);
        _independent = new WolverineScreenplayAdapter().Analyze(new DotNetAnalysisContext([_project]), new DotNetAdapterOptions());
    }

    static IEnumerable<string> Published(AdapterContribution result) => result.Facts.OfType<RelationshipFact>()
        .Where(_ => _.Definition.Key.Kind == RelationshipKind.Publishes)
        .Select(_ => $"{(_.Definition.Key.Source.Value.Contains("CommandHandler", StringComparison.Ordinal) ? "Command" : "Request")}>{_.Definition.Key.Target.Value.Split('.')[^1]}")
        .Order(StringComparer.Ordinal);

    [Fact] void should_compile() => _project.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(_ => _.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
    [Fact] void should_publish_each_message_once_from_the_combined_adapter() => Published(_combined).ShouldEqual(_expected);
    [Fact] void should_publish_each_message_once_from_the_independent_adapter() => Published(_independent).ShouldEqual(_expected);
}
