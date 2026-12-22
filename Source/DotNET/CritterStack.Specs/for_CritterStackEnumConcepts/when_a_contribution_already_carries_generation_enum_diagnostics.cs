// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_CritterStackEnumConcepts;

/// <summary>
/// Preserves independently reported Generation diagnostics while translating CritterStack's new enum omissions.
/// </summary>
public class when_a_contribution_already_carries_generation_enum_diagnostics : given.an_enum_application
{
    DotNetAnalysisContext _context = null!;
    AdapterContribution _contribution = null!;
    AdapterContribution _result = null!;

    void Establish()
    {
        var project = CreateProject(declaration: "[System.Flags] public enum Priority { First = 1, Second = 2 }");
        _context = new DotNetAnalysisContext([project]);
        var adapter = new AdapterIdentity { Id = "independent-enum-adapter", Version = "1.0.0" };
        var command = project.Compilation.GetTypeByMetadataName("Ordering.PlaceOrder.PlaceOrder")!;
        var key = new ArtifactKey { Subject = project.SubjectForType(command), Kind = ArtifactKind.Command };
        _contribution = new AdapterContribution
        {
            Adapter = adapter,
            Facts = DotNetTypeUseFacts.Emit(command, key, _context, new Evidence { Adapter = adapter, Strength = EvidenceStrength.Exact }),
            Diagnostics =
            [
                new GenerationDiagnostic
                {
                    Code = DotNetEnumDiagnosticCodes.EnumConceptNameConflict,
                    Severity = GenerationDiagnosticSeverity.Warning,
                    Outcome = GenerationDiagnosticOutcome.Conflict,
                    Message = "Enum 'Status' shares its name with another concept"
                }
            ]
        };
    }

    void Because() => _result = CritterStackEnumConcepts.AddTo(_context, _contribution);

    [Fact] void should_keep_the_existing_generation_code() => _result.Diagnostics.Select(_ => _.Code).ShouldContain("DOTNETENUM0003");
    [Fact] void should_report_the_new_omission_as_critterstack0001() => _result.Diagnostics.Select(_ => _.Code).ShouldContain("CRITTERSTACK0001");
}
