// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity;

/// <summary>Every entry point needing persistence is reported once, with a source location and no partial facts.</summary>
public class when_wolverine_entry_points_need_persistence : given.a_native_http_command_comparison
{
    const string Application =
        """
        namespace Wolverine
        {
            public abstract class Saga;
        }
        namespace Wolverine.Persistence
        {
            public interface IStorageAction<T>;
            [System.AttributeUsage(System.AttributeTargets.Parameter)]
            public sealed class EntityAttribute : System.Attribute;
        }
        namespace Wolverine.Http
        {
            public sealed class WolverineGetAttribute(string route) : System.Attribute;
        }
        namespace Marten
        {
            public static class CompiledQueries
            {
                public static System.Threading.Tasks.Task<T?> QueryAsync<T>(IQuerySession session) => throw new System.NotSupportedException();
            }
        }
        namespace FactParity
        {
            [Wolverine.WolverineIgnore]
            public sealed class Ignored;
            public sealed record Account(System.Guid Id);
            public sealed record StartOrder(System.Guid Id);
            public sealed record Touch(System.Guid AccountId);
            public sealed record Remove(System.Guid Id);
            public sealed record Open(System.Guid Id);
            public sealed record Append(System.Guid Id);
            public sealed record Recorded(System.Guid Id);
            public sealed class OrderSaga : Wolverine.Saga
            {
                public System.Guid Id { get; set; }
                public void Start(StartOrder command) => Id = command.Id;
            }
            public static class TouchHandler
            {
                public static void Handle(Touch command, [Wolverine.Persistence.Entity] Account account) { }
            }
            public static class RemoveHandler
            {
                public static Wolverine.Persistence.IStorageAction<Account> Handle(Remove command) => null!;
            }
            public static class AccountAggregateHandler
            {
                public static Recorded Handle(Open command, Account account) => new(command.Id);
            }
            public static class RecordHandler
            {
                public static void Handle(Append command, Marten.IDocumentSession session) => session.Events.Append(command.Id, new Recorded(command.Id));
            }
            public static class Endpoints
            {
                [Wolverine.Http.WolverineGet("/accounts")]
                public static System.Threading.Tasks.Task<Account?> Get(Marten.IQuerySession session) => Marten.CompiledQueries.QueryAsync<Account>(session);
            }
        }
        """;

    void Because() => Compare($"{MartenFramework}\n{Application}");

    IEnumerable<GenerationDiagnostic> Omissions => Native.Diagnostics.Where(_ => _.Code == WolverineFacts.NativeHttpCommandOmittedCode);

    [Fact] void should_report_each_entry_point_once() => Omissions.Count().ShouldEqual(6);
    [Fact] void should_report_distinct_subjects() => Omissions.Select(_ => _.Subject).Distinct().Count().ShouldEqual(6);
    [Fact] void should_locate_every_omission() => Omissions.All(_ => _.Source is not null).ShouldBeTrue();
    [Fact] void should_emit_no_partial_facts() => Native.Facts.ShouldBeEmpty();
    [Fact] void should_be_admitted_by_the_real_runner() => IsAdmitted.ShouldBeTrue();
}
