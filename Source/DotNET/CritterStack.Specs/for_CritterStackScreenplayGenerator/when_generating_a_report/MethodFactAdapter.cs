// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayGenerator.when_generating_a_report;

sealed class MethodFactAdapter(string id, params (string Id, string Method)[] observations) : IDotNetScreenplayAdapter
{
    public AdapterIdentity Identity { get; } = new() { Id = id, Version = "1.0.0" };

    public IReadOnlyList<GenerationDiagnostic> Diagnostics { get; init; } = [];

    public string? SupportedCandidate { get; init; }

    public int AnalyzeCount { get; private set; }

    public bool CanAnalyze(DotNetAnalysisContext context) => true;

    public AdapterContribution Analyze(DotNetAnalysisContext context, DotNetAdapterOptions options)
    {
        AnalyzeCount++;
        return new() { Adapter = Identity, Facts = [.. observations.Select(CreateFact), .. CreateSupport()], Diagnostics = Diagnostics };
    }

    IEnumerable<GenerationFact> CreateSupport()
    {
        if (SupportedCandidate is null)
        {
            yield break;
        }

        var method = new SubjectId { Value = "App.Method" };
        yield return new MethodFactSupportFact
        {
            Id = new() { Value = $"{Identity.Id}:support" },
            Subject = method,
            Evidence = new() { Adapter = Identity, Strength = EvidenceStrength.Exact },
            Definition = new() { Candidate = new() { Value = SupportedCandidate }, Alternatives = [new() { Method = method }] }
        };
    }

    MethodExecutionClassificationFact CreateFact((string Id, string Method) observation)
    {
        var method = new SubjectId { Value = observation.Method };
        return new()
        {
            Id = new() { Value = observation.Id },
            Subject = method,
            Evidence = new() { Adapter = Identity, Strength = EvidenceStrength.Exact },
            Definition = new() { Method = method, Kind = MethodExecutionKind.Ordinary }
        };
    }
}
