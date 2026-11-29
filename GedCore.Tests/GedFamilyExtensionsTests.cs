using GedFire.Gen;

namespace GedCore.Tests;

public class GedFamilyExtensionsTests
{
    [Fact]
    public void FamilyDescription_HusbandAndWife()
    {
        var h   = new GedIndividual { FirstName = "John", LastNameRaw = "Smith",
                                      Fullname = "John Smith" };
        var w   = new GedIndividual { FirstName = "Mary", LastNameRaw = "Jones", IsMale = false };
        var fam = new GedFamily { Husband = h, Wife = w };
        w.FamSpouse.Add(fam);
        string desc = fam.Description();
        Assert.Contains("John Smith", desc);
        Assert.Contains("Mary", desc);
    }

    [Fact]
    public void FamilyDescription_HusbandOnly()
    {
        var h   = new GedIndividual { Fullname = "John Smith" };
        var fam = new GedFamily { Husband = h };
        Assert.Equal("John Smith", fam.Description());
    }

    [Fact]
    public void FamilyPhrase_NamesBothSpousesWithTheWifesMaidenSurname()
    {
        var h   = new GedIndividual { FirstName = "John", LastNameRaw = "Smith" };
        var w   = new GedIndividual { FirstName = "Mary", LastNameRaw = "Jones" };
        var fam = new GedFamily { Husband = h, Wife = w };
        Assert.Equal("John and Mary (Jones) Smith", fam.FamilyPhrase());
    }

    [Fact]
    public void FamilyPhrase_OmitsAnUnknownMaidenSurname()
    {
        var h   = new GedIndividual { FirstName = "John", LastNameRaw = "Smith" };
        var w   = new GedIndividual { FirstName = "Mary", LastNameRaw = "Unknown" };
        var fam = new GedFamily { Husband = h, Wife = w };
        Assert.Equal("John and Mary Smith", fam.FamilyPhrase());
    }

    [Fact]
    public void FamilyPhrase_OmitsAMaidenSurnameWrittenAsThePlaceholder()
    {
        var h   = new GedIndividual { FirstName = "John", LastNameRaw = "Smith" };
        var w   = new GedIndividual { FirstName = "Mary", LastNameRaw = "____" };
        var fam = new GedFamily { Husband = h, Wife = w };
        Assert.Equal("John and Mary Smith", fam.FamilyPhrase());
    }
}
