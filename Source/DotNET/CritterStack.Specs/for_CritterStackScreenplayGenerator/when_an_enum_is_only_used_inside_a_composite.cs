// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayGenerator;

public class when_an_enum_is_only_used_inside_a_composite : given.an_enum_application
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    void should_declare_the_enum_and_the_composite(bool martenOnly, bool composed)
    {
        var result = Generate(martenOnly, composed, EnumDeclaration);
        result.IsSuccess.ShouldBeTrue();
        result.Source.ShouldContain("concept Priority : Enum");
        result.Source.ShouldContain("type Contact");
        result.Source.ShouldContain("priority Priority");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    void should_keep_unsupported_enum_fields_without_declaring_a_concept(bool martenOnly)
    {
        var result = Generate(martenOnly, composed: false, "[System.Flags] public enum Priority { First = 1, Second = 2 }");
        result.IsSuccess.ShouldBeTrue();
        result.Source.ShouldContain("type Contact");
        result.Source.ShouldContain("priority Priority");
        result.Source.ShouldNotContain("concept Priority");
        result.Diagnostics.Count(diagnostic => diagnostic.Code == CritterStackDiagnosticCodes.FlagsEnumOmitted).ShouldEqual(1);
    }

    static GeneratedScreenplayDefinition Generate(bool martenOnly, bool composed, string declaration)
    {
        var project = CreateProject(declaration: $"{declaration}\npublic sealed record Contact(Priority Priority);", propertyType: "Contact");
        IDotNetScreenplayAdapter adapter = martenOnly ? new MartenScreenplayAdapter() : new CritterStackScreenplayAdapter();
        return composed
            ? new CritterStackScreenplayGenerator([adapter]).Generate([project], new() { Domain = "Ordering" })
            : new ScreenplayDefinitionGenerator().Generate([adapter.Analyze(new([project]), new())], new() { Domain = "Ordering" });
    }
}
