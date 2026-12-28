// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity;

public class when_session_writes_run_without_the_integration_adapter : given.a_session_write_application
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    void should_only_report_the_standalone_ownership_warning(bool http)
    {
        var result = Independent(Application(EntryPoint(http, Append + ExplicitSave)), integration: false);
        CommandNames(result).ShouldBeEmpty();
        DiagnosticJson(result, "WOLVERINE0033").Contains("belongs to the Wolverine-Marten adapter", StringComparison.Ordinal).ShouldBeTrue();
    }
}
