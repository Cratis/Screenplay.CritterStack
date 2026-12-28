// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity;

public class when_session_write_message_binding_is_unproved : given.a_session_write_application
{
    const string Enroll = "bus.Enroll(session);";
    const string Publish = "await bus.PublishAsync(new OrderNotice(command.Id));";

    [Theory]
    [InlineData("", "")]
    [InlineData("builder.Services.AddMarten(\"Host=localhost\");", "")]
    [InlineData("builder.Services.AddMarten(\"Host=localhost\").IntegrateWithWolverine(_ => { });", "")]
    [InlineData("if (System.Environment.UserInteractive) { " + IntegratedStore + " }", "")]
    [InlineData(IntegratedStore, "new ServiceCollection().AddMarten(\"Host=localhost\").IntegrateWithWolverine();")]
    [InlineData(IntegratedStore, "builder.Services.Replace(ServiceDescriptor.Scoped<IMartenOutbox>(_ => null!));")]
    [InlineData(IntegratedStore, "builder.Services.Replace(ServiceDescriptor.Scoped<IDocumentSession>(_ => null!));")]
    [InlineData(IntegratedStore, "builder.Services.RemoveAll<Wolverine.Runtime.IWolverineRuntime>();")]
    [InlineData(IntegratedStore, "builder.Services.Replace(ServiceDescriptor.Singleton<Wolverine.Persistence.Durability.IMessageStore>(_ => null!));")]
    void should_omit_an_outbox_without_a_proved_runtime_binding(string store, string additionalStartup) => ShouldOmit(
        HostedApplication(EntryPoint(false, Append + Enroll + Publish + ExplicitSave, "IDocumentSession session, IMartenOutbox bus"), store, additionalStartup));

    [Theory]
    [InlineData(Publish + ExplicitSave, "")]
    [InlineData(Enroll + Enroll + Publish + ExplicitSave, "")]
    [InlineData(Publish + Enroll + ExplicitSave, "")]
    [InlineData(Enroll + ExplicitSave + Publish, "")]
    [InlineData(Enroll + Publish, "")]
    [InlineData(Enroll + Publish + "_ = session.SaveChangesAsync();", "")]
    [InlineData("var alias = session; bus.Enroll(alias);" + Publish + ExplicitSave, "")]
    [InlineData("bus.Enroll(other);" + Publish + ExplicitSave, ", IDocumentSession other")]
    [InlineData("other.Enroll(session);" + Publish + ExplicitSave, ", IMartenOutbox other")]
    [InlineData(Enroll + "await direct.PublishAsync(new OrderNotice(command.Id));" + ExplicitSave, ", IMessageBus direct")]
    void should_omit_an_outbox_without_the_enrolled_send_and_save_sequence(string body, string otherParameters) => ShouldOmit(
        HostedApplication(EntryPoint(false, Append + body, "IDocumentSession session, IMartenOutbox bus" + otherParameters)));

    public static TheoryData<string, string, string> HiddenEffects => new()
    {
        { "_ = bus.PublishAsync(new OrderNotice(command.Id));", "", "async Task" },
        { "if (command.Id != default) { " + Publish + " }", "", "async Task" },
        { "if (command.Id == default) return; " + Publish, "", "async Task" },
        { "System.Func<Task> deferred = async () => { " + Publish + " };", "", "async Task" },
        { "var alias = bus; await alias.PublishAsync(new OrderNotice(command.Id));", "", "async Task" },
        { "System.Func<OrderNotice, DeliveryOptions, ValueTask> deferred = bus.PublishAsync<OrderNotice>;", "", "async Task" },
        { "await Relay(bus, new OrderNotice(command.Id));", "static ValueTask Relay(IMessageBus bus, OrderNotice notice) => bus.PublishAsync(notice);", "async Task" },
        { "await bus.PublishAsync(System.Activator.CreateInstance<OrderNotice>());", "", "async Task" },
        { "await bus.PublishAsync(new OrderNotice(command.Id), new DeliveryOptions { ScheduleDelay = System.TimeSpan.FromMinutes(1) });", "", "async Task" },
        { "await bus.InvokeAsync(new OrderNotice(command.Id));", "", "async Task" },
        { Publish, "public static void Before(PlaceOrder command) => System.GC.KeepAlive(command);", "async Task" },
        { Publish, "public static void Before(string unmatched) => System.GC.KeepAlive(unmatched);", "async Task" },
        { Publish + ExplicitSave + "return new OrderNotice(command.Id);", "", "async Task<OrderNotice>" }
    };

    [Theory]
    [MemberData(nameof(HiddenEffects))]
    void should_omit_unbounded_effects_for_both_receiver_types(string body, string members, string returns)
    {
        var save = returns == "async Task" ? ExplicitSave : "";
        foreach (var receiver in new[] { "IMessageBus", "IMartenOutbox" })
        {
            var enrollment = receiver == "IMartenOutbox" ? Enroll : "";
            ShouldOmit(HostedApplication(EntryPoint(false, Append + enrollment + body + save, $"IDocumentSession session, {receiver} bus", members: members, returns: returns)));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    void should_omit_an_opaque_effect_even_beside_an_awaited_send(bool outbox)
    {
        var external = External("public static class ExternalEffects { public static void Record() { } }", image: true);
        var enrollment = outbox ? Enroll : "";
        var body = Append + enrollment + Publish + "ExternalEffects.Record();" + ExplicitSave;
        ShouldOmit(HostedApplication(
            EntryPoint(false, body, $"IDocumentSession session, {(outbox ? "IMartenOutbox" : "IMessageBus")} bus"), references: [external]));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    void should_omit_an_opaque_property_access_outside_the_message_and_write_operands(bool outbox)
    {
        var external = External(
            """
            using System.Threading.Tasks;

            public static class ExternalEffects
            {
                public static ValueTask Notify
                {
                    get
                    {
                        System.Console.WriteLine("Order notice prepared");
                        return default;
                    }
                }
            }
            """,
            image: true);
        var enrollment = outbox ? Enroll : "";
        var body = Append + enrollment + Publish + "await ExternalEffects.Notify;" + ExplicitSave;
        ShouldOmit(HostedApplication(
            EntryPoint(false, body, $"IDocumentSession session, {(outbox ? "IMartenOutbox" : "IMessageBus")} bus"), references: [external]));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    void should_omit_a_backward_jump_that_repeats_the_write_send_and_save(bool outbox)
    {
        var enrollment = outbox ? Enroll : "";
        var body = "var firstPass = true; repeat: ;" + enrollment + Append + Publish + ExplicitSave +
            "if (firstPass) { firstPass = false; goto repeat; }";
        ShouldOmit(HostedApplication(EntryPoint(false, body, $"IDocumentSession session, {(outbox ? "IMartenOutbox" : "IMessageBus")} bus")));
    }

    static void ShouldOmit(DotNetProjectCompilation project)
    {
        var result = Independent(project);
        result.Diagnostics.ShouldContain(diagnostic => diagnostic.Code == "WOLVERINE0040");
        result.Graph.Artifacts.ShouldNotContain(artifact => artifact.Key.Kind is ArtifactKind.Command or ArtifactKind.Message);
        result.Graph.Relationships.ShouldNotContain(relationship => relationship.Key.Kind is RelationshipKind.Publishes or RelationshipKind.Produces);
    }
}
