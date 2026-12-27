// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity.given;

/// <summary>An aggregate workflow used through the combined and independent public rosters.</summary>
public abstract class a_marten_aggregate_workflow : a_native_http_command_comparison
{
    protected const string IntegrationFramework = """
        namespace Wolverine.Persistence.EventSourcing
        {
            public class DeciderFunctionAttribute : System.Attribute
            {
                public bool AlwaysEnforceConsistency { get; set; }
            }
            public class WriteModelAttribute : System.Attribute
            {
                public System.Type? NaturalKey { get; set; }
                public bool AlwaysEnforceConsistency { get; set; }
                protected System.Type? NaturalKeyTypeArgument { get; set; }
                public WriteModelAttribute() { }
                public WriteModelAttribute(string? routeOrParameterName) { }
            }
        }
        namespace Wolverine.Marten
        {
            public enum ConcurrencyStyle { Optimistic, Exclusive }
            [System.AttributeUsage(System.AttributeTargets.Class | System.AttributeTargets.Method)]
            public class AggregateHandlerAttribute : Wolverine.Persistence.EventSourcing.DeciderFunctionAttribute
            {
                public AggregateHandlerAttribute() { }
                public AggregateHandlerAttribute(ConcurrencyStyle loadStyle) { }
            }
            [System.AttributeUsage(System.AttributeTargets.Class | System.AttributeTargets.Method)]
            public class ConsistentAggregateHandlerAttribute : AggregateHandlerAttribute
            {
                public ConsistentAggregateHandlerAttribute() : this(ConcurrencyStyle.Optimistic) { }
                public ConsistentAggregateHandlerAttribute(ConcurrencyStyle loadStyle) : base(loadStyle) => AlwaysEnforceConsistency = true;
            }
            [System.AttributeUsage(System.AttributeTargets.Parameter)]
            public class WriteAggregateAttribute : Wolverine.Persistence.EventSourcing.WriteModelAttribute
            {
                public WriteAggregateAttribute() { }
                public WriteAggregateAttribute(string? routeOrParameterName) : base(routeOrParameterName) { }
            }
            [System.AttributeUsage(System.AttributeTargets.Parameter)]
            public class ConsistentAggregateAttribute : WriteAggregateAttribute
            {
                public ConsistentAggregateAttribute() => AlwaysEnforceConsistency = true;
                public ConsistentAggregateAttribute(string? routeOrParameterName) : base(routeOrParameterName) => AlwaysEnforceConsistency = true;
            }
            [System.AttributeUsage(System.AttributeTargets.Parameter)]
            public class WriteAggregateAttribute<TNaturalKey> : WriteAggregateAttribute where TNaturalKey : notnull
            {
                public WriteAggregateAttribute() => NaturalKeyTypeArgument = typeof(TNaturalKey);
                public WriteAggregateAttribute(string? routeOrParameterName) : base(routeOrParameterName) => NaturalKeyTypeArgument = typeof(TNaturalKey);
            }
            public class ReadAggregateAttribute : Wolverine.Persistence.EventSourcing.ReadModelAttribute
            {
                public ReadAggregateAttribute() { }
                public ReadAggregateAttribute(string argumentName) : base(argumentName) { }
            }
            public class ReadAggregateAttribute<TNaturalKey> : ReadAggregateAttribute where TNaturalKey : notnull
            {
                public ReadAggregateAttribute() => NaturalKeyTypeArgument = typeof(TNaturalKey);
                public ReadAggregateAttribute(string argumentName) : base(argumentName) => NaturalKeyTypeArgument = typeof(TNaturalKey);
            }
            public interface IMartenOutbox : Wolverine.IMessageBus
            {
                global::Marten.IDocumentSession? Session { get; }
                void Enroll(global::Marten.IDocumentSession session);
            }
        }
        """;

    protected const string AggregateHandlers = """
        public sealed record OpenAccount(System.Guid Id);
        public sealed record UpdateAccount(System.Guid Id);
        public sealed record AccountOpened(System.Guid Id);
        public sealed record AccountUpdated(System.Guid Id);
        public sealed record Account(System.Guid Id);
        public sealed record AccountPolicy(System.Guid Id);
        public sealed record ReviewAccount(System.Guid Id);

        [Wolverine.Marten.AggregateHandler]
        public static class OpenAccountHandler
        {
            public static AccountOpened Handle(OpenAccount command, Account account) => new(command.Id);
        }

        public static class UpdateAccountHandler
        {
            public static AccountUpdated Handle(UpdateAccount command, [Wolverine.Marten.WriteAggregate] Account account,
                [Wolverine.Marten.ReadAggregate] AccountPolicy policy) => new(command.Id);
        }

        public static class ReviewAccountHandler
        {
            public static void Handle(ReviewAccount message, [Wolverine.Marten.ReadAggregate] AccountPolicy policy) { }
        }
        """;

    const string ProbeEvidence = """
        [Wolverine.WolverineIgnore]
        public static class Configuration
        {
            public static object? Read(Marten.IQuerySession session, System.Guid id) => session.Load<object>(id);
        }
        """;

    protected static DotNetProjectCompilation AggregateProject(string application, string extraFramework = "", params MetadataReference[] references) => fact_vectors.Project(
        [
            CSharpSyntaxTree.ParseText($"{Framework}\n{MartenFramework}\n{IntegrationFramework}\n{extraFramework}", path: "/workspace/FactParity/Framework.cs"),
            CSharpSyntaxTree.ParseText($"namespace FactParity;\n{ProbeEvidence}\n{application}", path: "/workspace/FactParity/Application.cs")
        ],
        references);

    /// <summary>An assembly outside the analyzed source that declares a middleware type.</summary>
    protected static MetadataReference ExternalMiddleware()
    {
        var compilation = CSharpCompilation.Create(
            "External",
            [CSharpSyntaxTree.ParseText("namespace External; public sealed class Audit { public static void Before() { } }")],
            SharedPlatformReferences.All,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var image = new MemoryStream();
        compilation.Emit(image).Success.ShouldBeTrue();
        return MetadataReference.CreateFromImage(image.ToArray());
    }
}
