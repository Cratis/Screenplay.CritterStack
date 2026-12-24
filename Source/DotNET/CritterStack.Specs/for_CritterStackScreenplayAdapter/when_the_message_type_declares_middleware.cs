// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

public class when_the_message_type_declares_middleware : given.a_wolverine_attribute_middleware_application
{
    const string Source =
        """
        namespace MessageTypeAttributes;
        using Wolverine.Attributes;
        public record OwnNotice;
        public record InheritedNotice;
        public sealed class Own { public static Wolverine.OutgoingMessages Before() => [new OwnNotice()]; }
        public sealed class Inherited { public static Wolverine.OutgoingMessages Before() => [new InheritedNotice()]; }
        [Middleware(typeof(Own))] public record Command;
        [Middleware(typeof(Inherited))] public record Base;
        public record Derived : Base;
        [Middleware(typeof(Own))] public record Request;
        public static class CommandHandler { public static void Handle(Command message) { } }
        public static class DerivedHandler { public static void Handle(Derived message) { } }
        public static class Endpoint { [Wolverine.Http.WolverinePost("/requests")] public static void Post(Request request, Marten.IDocumentSession session) => session.Store(request); }
        """;

    DotNetProjectCompilation _project = null!;
    AdapterContribution _result = null!;

    void Establish() => _project = CreateProject(Source);

    void Because() => _result = Analyze(_project);

    [Fact]
    void should_apply_to_handlers_of_the_message_type_only() => _result.Facts.OfType<RelationshipFact>()
        .Where(_ => _.Definition.Key.Kind == RelationshipKind.Cascades)
        .Select(_ => $"{(_.Definition.Key.Source.Value.Contains("DerivedHandler", StringComparison.Ordinal) ? "Derived" : "Command")}>{_.Definition.Key.Target.Value.Split('.')[^1]}")
        .Order(StringComparer.Ordinal)
        .ShouldEqual(["Command>OwnNotice", "Derived>InheritedNotice"]);
}
