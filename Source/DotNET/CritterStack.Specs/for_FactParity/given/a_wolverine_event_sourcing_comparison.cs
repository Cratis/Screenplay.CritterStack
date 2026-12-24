// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity.given;

/// <summary>Generic state contracts and authored entry points for the native event-sourcing parity specs.</summary>
public abstract class a_wolverine_event_sourcing_comparison : a_wolverine_persistence_comparison
{
    protected const string EventFramework =
        """
        namespace Wolverine.Http
        {
            public sealed class EmptyResponseAttribute : System.Attribute;
        }
        namespace Wolverine.Persistence.EventSourcing
        {
            public class DeciderFunctionAttribute : System.Attribute;
            public class DcbModelAttribute : System.Attribute;
            public class WriteModelAttribute(string? identity = null) : System.Attribute;
            public class EventsToAppend : System.Collections.Generic.List<object>;
        }
        namespace JasperFx.Events
        {
            public interface IEventStream<T>
            {
                void AppendOne(object value);
                void AppendMany(params object[] values);
            }
        }
        namespace JasperFx.Events.Tags
        {
            public sealed class EventTagQuery
            {
                public static EventTagQuery For<T>(T value) => new();
                public EventTagQuery AndEventsOfType<T>() => this;
            }
            public interface IEventBoundary<T>
            {
                void AppendOne(object value);
            }
        }
        """;

    protected const string EventSourcingApplication =
        """
        namespace FactParity
        {
            using Wolverine.Http;
            using Wolverine.Persistence;
            using Wolverine.Persistence.EventSourcing;
            using JasperFx.Events;
            using JasperFx.Events.Tags;

            public sealed record Account(System.Guid Id);
            public sealed record Wallet(System.Guid Id);
            public sealed record StoreAccount(System.Guid Id);
            public sealed record Review(System.Guid Id);
            public sealed record Confirm(System.Guid WalletId);
            public sealed record Transfer(System.Guid WalletId);
            public sealed record Transferred(System.Guid Id);
            public sealed record Reconcile(System.Guid AccountId, System.Guid OtherAccountId, int Version);
            public sealed record Audit(System.Guid AccountId);
            public sealed record UpdateBalance(System.Guid AccountId);
            public sealed record Rename(string Name);
            public sealed record Reviewed(System.Guid Id);
            public sealed record Confirmed(System.Guid Id);
            public sealed record Reconciled(System.Guid Id);
            public sealed record Audited(System.Guid Id);
            public sealed record Historical(System.Guid Id);
            public sealed record BalanceUpdated(System.Guid Id);
            public sealed record Renamed(string Name);
            public sealed record ReconciliationNotice(System.Guid Id);

            public static class ReviewHandler
            {
                [DeciderFunction]
                public static Reviewed Handle(Review command, Account account) => new(account.Id);
            }
            [DeciderFunction]
            public static class ConfirmHandler
            {
                public static Confirmed Handle(Confirm command, [WriteModel] Wallet wallet) => new(wallet.Id);
            }
            public static class StoreAccountHandler
            {
                public static IStorageAction<Account> Handle(StoreAccount command) => Storage.Insert(new Account(command.Id));
            }
            public static class TransferHandler
            {
                public static void Handle(Transfer command, [WriteModel] IEventStream<Wallet> wallet) =>
                    wallet.AppendOne(new Transferred(command.WalletId));
            }
            public static class ReconcileHandler
            {
                public static ReconciliationNotice Handle(
                    Reconcile command,
                    [WriteModel("AccountId")] IEventStream<Account> first,
                    [WriteModel("OtherAccountId")] IEventStream<Account> second)
                {
                    first.AppendOne(new Reconciled(command.AccountId));
                    second.AppendMany(new Reconciled(command.OtherAccountId));
                    return new(command.AccountId);
                }
            }
            public static class AuditHandler
            {
                public static EventTagQuery Load(Audit command) => EventTagQuery.For(command.AccountId).AndEventsOfType<Historical>();
                public static Audited Handle(Audit command, [DcbModel] Account account) => new(account.Id);
            }
            public static class AccountEndpoints
            {
                [WolverinePost("/account/{accountId}/balance")]
                [EmptyResponse]
                public static BalanceUpdated Post(UpdateBalance command, [WriteModel] Account account) => new(account.Id);
                [WolverinePut("/account/{id}/name")]
                [EmptyResponse]
                public static Renamed Put(Rename command, System.Guid id, [WriteModel] Account account) => new(command.Name);
            }
        }
        """;

    protected IEnumerable<RelationshipDefinition> NativeRelationships => Native.Facts.OfType<RelationshipFact>().Select(_ => _.Definition);
}
