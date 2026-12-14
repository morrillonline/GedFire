using GedFire.Correlation;

namespace GedCore.Tests;

public class NewPersonGroupsTests
{
    static NewPersonDeclaration Declared(string finding, string xref, string name, string? sex = "F") => new(finding, xref, name, sex, false);

    [Theory]
    [InlineData("Abigail /Quillfeather/", "A /Quilfeather/", true)]
    [InlineData("Abigail /Quillfeather/", "Abby /Quillfeather/", false)]
    [InlineData("Ann /Fox/", "Ann /Cox/", false)]
    [InlineData("Ann /Fox/", "Ann /Fox/", true)]
    public void LikelyOnePerson_SameFirstGivenOrInitial_AndASurnameAtMostOneEditApartOfFourLettersOrMore(string a, string b, bool likely) =>
        Assert.Equal(likely, NewPersonGroups.LikelyOnePerson(Declared("F-1", "@NewI_a@", a), Declared("F-2", "@NewI_b@", b)));

    [Fact]
    public void DifferentSexes_AreNeverOnePerson() =>
        Assert.False(NewPersonGroups.LikelyOnePerson(Declared("F-1", "@NewI_a@", "Ann /Fox/", "F"), Declared("F-2", "@NewI_b@", "Ann /Fox/", "M")));

    [Fact]
    public void AGroupOneFindingDeclaresTwoOf_IsAmbiguous_WithNoProposal()
    {
        var group = Assert.Single(NewPersonGroups.Find([
            Declared("F-1", "@NewI_a@", "Ann /Fox/"), Declared("F-1", "@NewI_b@", "A /Fox/"), Declared("F-2", "@NewI_c@", "Ann /Fox/")]));

        Assert.True(group.Ambiguous);
        Assert.Null(group.Placeholder);
    }

    [Fact]
    public void TheSamePlaceholderAndSpellingInTwoFindings_NeedsNoSettling() =>
        Assert.Empty(NewPersonGroups.Find([Declared("F-1", "@NewI_a@", "Ann /Fox/"), Declared("F-2", "@NewI_a@", "Ann /Fox/")]));
}
