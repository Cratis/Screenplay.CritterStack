// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.given;

namespace Cratis.CritterStack.Screenplay.for_FactParity;

public class when_document_operations_run_with_all_adapters : a_proved_document_operation
{
    const string OtherEntryPoints = """

        public sealed record RemoveOrder(System.Guid Id);
        public static class RemoveOrderHandler
        {
            public static IMartenOp Handle(RemoveOrder command) => MartenOps.Delete<Order>(command.Id);
        }

        public sealed record ImportOrder(System.Guid Id);
        public static class ImportOrderEndpoint
        {
            [Wolverine.Http.WolverinePost("/orders/import")]
            public static IMartenOp Post(ImportOrder command) => MartenOps.Store(new Order(command.Id));
        }

        public sealed record PurgeOrder(System.Guid Id);
        public static class PurgeOrderEndpoint
        {
            [Wolverine.Http.WolverineDelete("/orders/purge")]
            public static void Delete(PurgeOrder command, Marten.IDocumentSession session) => session.Delete<Order>(command.Id);
        }
        """;

    GeneratedScreenplayDefinition[] _results = null!;

    void Because()
    {
        var project = StreamProject(Handlers(Case("store").Members) + OtherEntryPoints);
        CompilationErrors(project).ShouldBeEmpty();
        _results = ComposeInEveryOrder(project);
    }

    [Fact]
    void should_declare_each_command_once_in_every_order() => _results.All(result => ArtifactNames(result, ArtifactKind.Command)
        .SequenceEqual(["ImportOrder", "PlaceOrder", "PurgeOrder", "RemoveOrder"])).ShouldBeTrue();

    [Fact]
    void should_have_one_order_read_model_in_every_order() => _results.All(result => ArtifactNames(result, ArtifactKind.ReadModel)
        .SequenceEqual(["Order"])).ShouldBeTrue();
}
