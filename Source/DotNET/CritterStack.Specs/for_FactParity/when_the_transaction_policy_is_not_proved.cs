// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity;

public class when_the_transaction_policy_is_not_proved : given.a_session_write_application
{
    [Theory]
    [InlineData(false, Append, Policy)]
    [InlineData(true, Store, PolicyWithIdempotency)]
    void should_refuse_a_policy_without_an_explicit_save(bool http, string write, string policy) => ShouldOmit(Independent(Application(
        EntryPoint(http, write, returns: "void"),
        Host(policy))));

    static void ShouldOmit(GeneratedScreenplayDefinition result)
    {
        CommandNames(result).ShouldBeEmpty();
        DiagnosticJson(result, "WOLVERINE0040").ShouldNotEqual("[]");
    }
}
