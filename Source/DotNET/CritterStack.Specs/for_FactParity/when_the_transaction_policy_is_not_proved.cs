// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity;

public class when_the_transaction_policy_is_not_proved : given.a_session_write_application
{
    [Theory]
    [InlineData("if (System.Environment.TickCount == 0) " + Policy)]
    [InlineData("void Configure() { " + Policy + " } Configure();")]
    [InlineData(Policy + Policy)]
    [InlineData("options = new WolverineOptions(); " + Policy)]
    [InlineData("var policies = options.Policies; policies.AutoApplyTransactions();")]
    [InlineData("new WolverineOptions().Policies.AutoApplyTransactions();")]
    [InlineData("new ApplicationPolicies().AutoApplyTransactions();")]
    void should_refuse_unproved_registrations(string statement) => ShouldOmit(Independent(Application(
        EntryPoint(false, Append, returns: "void"),
        Host(statement),
        declarations: "public class ApplicationPolicies { public void AutoApplyTransactions() { } }")));

    [Fact]
    void should_refuse_multiple_options_lambdas() => ShouldOmit(Independent(Application(
        EntryPoint(true, Append, returns: "void"),
        Host(Policy) + Host(""))));

    [Theory]
    [InlineData("[Transactional]")]
    [InlineData("[NonTransactional]")]
    [InlineData("[CustomTransactional]")]
    void should_refuse_a_transaction_override(string attribute) => ShouldOmit(Independent(Application(
        EntryPoint(true, Store, attribute: attribute, returns: "void"),
        Host(Policy),
        declarations: "public sealed class CustomTransactionalAttribute : TransactionalAttribute;")));

    [Fact]
    void should_refuse_a_transaction_override_on_a_base_type() => ShouldOmit(Independent(Application(
        EntryPoint(true, Store, declaration: "class OrderHandler : BaseEndpoint", modifier: "", returns: "void"),
        Host(Policy),
        declarations: "[NonTransactional] public class BaseEndpoint;")));

    [Fact]
    void should_refuse_policy_registered_in_an_extension() => ShouldOmit(Independent(Application(
        EntryPoint(false, Append, returns: "void"),
        Host("new PolicyExtension().Configure(options);"),
        declarations: "public class PolicyExtension : IWolverineExtension { public void Configure(WolverineOptions options) { " + Policy + " } }")));

    [Fact]
    void should_refuse_policy_registered_in_another_project()
    {
        var external = External(
            "using Wolverine; public class OtherHost { public void Configure(Microsoft.Extensions.Hosting.IHostBuilder builder) { " + Host(Policy) + " } }",
            image: false);
        ShouldOmit(Independent(Application(EntryPoint(false, Append, returns: "void"), references: [external])));
    }

    [Fact]
    void should_refuse_policy_with_another_persistence_provider()
    {
        var external = External("namespace Wolverine.EntityFrameworkCore; public class EntityFrameworkCoreBackedPersistence;", image: true, name: "Wolverine.EntityFrameworkCore");
        ShouldOmit(Independent(Application(EntryPoint(true, Store, returns: "void"), Host(Policy), references: [external])));
    }

    static void ShouldOmit(GeneratedScreenplayDefinition result)
    {
        CommandNames(result).ShouldBeEmpty();
        DiagnosticJson(result, "WOLVERINE0040").ShouldNotEqual("[]");
    }
}
