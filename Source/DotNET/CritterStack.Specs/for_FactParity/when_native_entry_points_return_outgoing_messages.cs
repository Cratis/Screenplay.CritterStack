// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity;

public class when_native_entry_points_return_outgoing_messages : given.a_native_saga_comparison
{
    const string OutgoingFramework =
        """
        namespace Wolverine
        {
            public class OutgoingMessages : System.Collections.Generic.List<object>
            {
                public void Delay<T>(T message, System.TimeSpan delay) => Add(message!);
                public void Schedule<T>(T message, System.DateTimeOffset time) => Add(message!);
                public void RespondToSender(object response) => Add(response);
            }
        }
        """;

    [Theory]
    [InlineData("var messages = new Wolverine.OutgoingMessages(); messages.Add(new Started(command.Id));", "messages")]
    [InlineData("var messages = new Wolverine.OutgoingMessages(); messages.Delay(new Started(command.Id), System.TimeSpan.Zero);", "messages")]
    [InlineData("var messages = new Wolverine.OutgoingMessages(); messages.Schedule(new Started(command.Id), default);", "messages")]
    [InlineData("var messages = new Wolverine.OutgoingMessages(); messages.RespondToSender(new Started(command.Id));", "messages")]
    [InlineData("", "[new Started(command.Id), .. new[] { new Started(command.Id) }]")]
    [InlineData("", "[new Started(command.Id), (IMessage)new Started(command.Id)]")]
    [InlineData("", "[new Started(command.Id), (object)new Started(command.Id)]")]
    [InlineData("", "[new Started(command.Id), null]")]
    [InlineData("Wolverine.OutgoingMessages messages = [new Started(command.Id)]; messages.RespondToSender(new Started(command.Id));", "messages")]
    [InlineData("Wolverine.OutgoingMessages messages = [new Started(command.Id)]; messages = [];", "messages")]
    [InlineData("Wolverine.OutgoingMessages messages = [new Started(command.Id)]; var alias = messages; alias.Clear();", "messages")]
    void should_omit_both_entry_points_if_any_outgoing_message_is_unproved(string setup, string returned)
    {
        Compare(Application(setup, returned));

        Omissions.Select(_ => _.Subject).Distinct().Count().ShouldEqual(2);
        Native.Facts.ShouldBeEmpty();
        Commands(Expected).Select(_ => _.Name).ShouldContainOnly("Start");
    }

    [Theory]
    [InlineData("", "[new Started(command.Id)]")]
    [InlineData("", "command.Id == default ? [new Started(command.Id)] : []")]
    [InlineData("", "command.Id switch { var id when id == default => [new Started(id)], _ => [] }")]
    [InlineData("", "command.Id == default ? [new Started(command.Id)] : throw new System.InvalidOperationException()")]
    [InlineData("Wolverine.OutgoingMessages messages = [new Started(command.Id)];", "messages")]
    void should_emit_handler_and_tuple_endpoint_with_resolved_messages(string setup, string returned)
    {
        Compare(Application(setup, returned));

        Omissions.ShouldBeEmpty();
        NativeRelationships(RelationshipKind.Cascades).Count().ShouldEqual(2);
        Commands(Public).Select(_ => _.Name).ShouldContainOnly("Start");
    }

    [Theory]
    [InlineData("var messages = new Wolverine.OutgoingMessages(); messages.Add(new Started(command.Id));", "messages", false)]
    [InlineData("", "[new Started(command.Id)]", true)]
    void should_emit_the_saga_role_only_when_its_messages_are_resolved(string setup, string returned, bool supported)
    {
        Compare($$"""
            {{SagaFramework}}
            {{OutgoingFramework}}
            namespace FactParity
            {
                public sealed record Start(System.Guid OrderSagaId)
                {
                    public System.Guid Id => OrderSagaId;
                }
                public sealed record Started(System.Guid Id);
                public sealed class OrderSaga : Wolverine.Saga
                {
                    public System.Guid Id { get; set; }
                    public (OrderSaga, Wolverine.OutgoingMessages) Start(FactParity.Start command)
                    {
                        {{setup}}
                        return (this, {{returned}});
                    }
                }
            }
            """);

        Omissions.Count().ShouldEqual(supported ? 0 : 1);
        NativeRelationships(RelationshipKind.Handles).Count().ShouldEqual(supported ? 1 : 0);
        NativeRelationships(RelationshipKind.Cascades).Count().ShouldEqual(supported ? 1 : 0);
        if (!supported)
        {
            Native.Facts.OfType<ArtifactDeclarationFact>().Select(_ => _.Definition.Name).ShouldContainOnly("OrderSaga");
        }
    }

    [Fact]
    void should_omit_an_entry_point_whose_compound_stage_has_unproved_messages()
    {
        Compare($$"""
            {{OutgoingFramework}}
            namespace FactParity
            {
                public sealed record Start(System.Guid Id);
                public sealed record Started(System.Guid Id);
                public static class StartHandler
                {
                    public static Started Handle(Start command) => new(command.Id);
                    public static Wolverine.OutgoingMessages After(Start command)
                    {
                        var messages = new Wolverine.OutgoingMessages();
                        messages.Add(new Started(command.Id));
                        return messages;
                    }
                }
            }
            """);

        Omissions.Count().ShouldEqual(1);
        Native.Facts.ShouldBeEmpty();
    }

    static string Application(string setup, string returned) => $$"""
        {{OutgoingFramework}}
        namespace FactParity
        {
            public sealed record Start(System.Guid Id);
            public interface IMessage;
            public sealed record Started(System.Guid Id) : IMessage;
            public static class StartHandler
            {
                public static Wolverine.OutgoingMessages Handle(Start command)
                {
                    {{setup}}
                    return {{returned}};
                }
            }
            public static class Endpoint
            {
                [Wolverine.Http.WolverinePost("/start")]
                public static (string, Wolverine.OutgoingMessages) Post(Start command)
                {
                    {{setup}}
                    return ("ok", {{returned}});
                }
            }
        }
        """;
}
