// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_MartenStoreIndex;

public class when_emitting_document_operations_on_keyed_sessions : given.a_marten_store_scope_application
{
    const string Source =
        """
        using Marten;
        using Microsoft.Extensions.DependencyInjection;
        namespace StoreScope;
        public interface IBilling : IDocumentStore;
        public record Account(System.Guid Id);
        public class Operations
        {
            public void Unkeyed(IDocumentSession session, Account account) => session.Store(account);
            [Wolverine.Marten.MartenStore(typeof(IBilling))]
            public void Selected(IDocumentSession session, Account account) => session.Store(account);
            public void Ancillary([FromKeyedServices("billing")] Marten.Ancillary.IDocumentSession<IBilling> session, Account account) => session.Store(account);
            public void KeyedParameter([FromKeyedServices("billing")] IDocumentSession session, Account account) => session.Store(account);
            public void KeyedConditional([FromKeyedServices("billing")] IDocumentSession? session, Account account) => session?.Store(account);
            public void KeyedLocal([FromKeyedServices("billing")] IDocumentSession session, Account account)
            {
                var alias = session;
                alias.Store(account);
            }
        }
        public class UnkeyedField(IDocumentSession session)
        {
            readonly IDocumentSession _session = session;
            public void UnkeyedInField(Account account) => _session.Store(account);
        }
        public class KeyedPrimaryConstructor([FromKeyedServices("billing")] IDocumentSession session)
        {
            public void KeyedCapture(Account account) => session.Store(account);
        }
        public class KeyedField
        {
            readonly IDocumentSession _session;
            public KeyedField([FromKeyedServices("billing")] IDocumentSession session) => _session = session;
            public void KeyedInField(Account account) => this._session.Store(account);
        }
        public static class Configuration
        {
            public static void Configure(IServiceCollection services)
            {
                services.AddMarten(options => options.EventModelName = "Main");
                services.AddMartenStore<IBilling>(options => options.EventModelName = "Billing");
            }
        }
        """;

    AdapterContribution _contribution = null!;
    string[] _handlers = [];

    void Because()
    {
        _contribution = Analyze(ProjectFor(Source));
        _handlers = [.. _contribution.Facts.OfType<ArtifactFact>()
            .Where(fact => fact.Definition.Key.Kind == ArtifactKind.Handler)
            .Select(fact => fact.Definition.Key.Subject.Value)];
    }

    [Fact] void should_keep_operations_on_sessions_with_a_known_store() => _handlers.Length.ShouldEqual(4);
    [Fact] void should_not_emit_operations_on_keyed_sessions() => _handlers.Any(handler => handler.Contains("Keyed", StringComparison.Ordinal) && !handler.Contains("Unkeyed", StringComparison.Ordinal)).ShouldBeFalse();
    [Fact] void should_report_each_keyed_operation_as_unknown_ownership() => _contribution.Diagnostics.Count(diagnostic => diagnostic.Code == GenerationDiagnosticCodes.UnknownBackendScope && diagnostic.Source is not null).ShouldEqual(5);
    [Fact] void should_use_compilable_operations() => ProjectFor(Source).Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
}
