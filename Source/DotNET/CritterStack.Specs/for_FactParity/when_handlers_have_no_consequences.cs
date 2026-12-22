// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity;

/// <summary>A handler without consequences contributes nothing and is not reported as omitted.</summary>
public class when_handlers_have_no_consequences : given.a_native_http_command_comparison
{
    const string Application =
        """
        namespace FactParity
        {
            [Wolverine.WolverineIgnore]
            public sealed class Ignored;
            public sealed record Ping(string Code);
            public static class PingHandler
            {
                public static void Handle(Ping message) { }
            }
        }
        """;

    void Because() => Compare(Application);

    [Fact] void should_emit_no_facts() => Native.Facts.ShouldBeEmpty();
    [Fact] void should_not_report_an_omission() => Native.Diagnostics.Any(_ => _.Code == WolverineDiagnosticCodes.NativeEntryPointOmitted).ShouldBeFalse();
    [Fact] void should_be_admitted_by_the_real_runner() => IsAdmitted.ShouldBeTrue();
}
