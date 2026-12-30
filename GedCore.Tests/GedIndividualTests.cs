using GedFire.Gen;

namespace GedCore.Tests;

public class GedIndividualTests
{
    [Fact]
    public void Husbandname_Basic()
        => Assert.Equal("John Smith",
            new GedIndividual { FirstName = "John", LastNameRaw = "Smith" }.Husbandname());

    [Fact]
    public void Husbandname_WithMiddleName()
        => Assert.Equal("John Robert Smith",
            new GedIndividual { FirstName = "John", MiddleName = "Robert", LastNameRaw = "Smith" }.Husbandname());

    [Fact]
    public void Husbandname_WithTitle()
        => Assert.Equal("Dr. John Smith",
            new GedIndividual { FirstName = "John", LastNameRaw = "Smith", Title = "Dr." }.Husbandname());

    [Fact]
    public void LastName_UnknownNormalisesToPlaceholder()
    {
        Assert.Equal(GedIndividual.UnknownString,
            new GedIndividual { LastNameRaw = "unknown" }.LastName);
        Assert.Equal(GedIndividual.UnknownString,
            new GedIndividual { LastNameRaw = "UNKNOWN" }.LastName);
    }

    [Fact]
    public void FirstMiddle_UnknownNormalisesToPlaceholder()
        => Assert.Equal(GedIndividual.UnknownString,
            new GedIndividual { FirstName = "unknown" }.FirstMiddle());

    [Fact]
    public void Wifename_TakesEarlierNamesByMarriageDate_NotFamsOrder()
    {
        var w = new GedIndividual { FirstName = "Mary", LastNameRaw = "Jones", IsMale = false };
        var later = new GedIndividual { FirstName = "Second", LastNameRaw = "Smith" };
        var earlier = new GedIndividual { FirstName = "First", LastNameRaw = "Brown" };
        w.FamSpouse.Add(new GedFamily { Husband = later, Wife = w, Marriage = new GedEvent { Date = "1850" } });
        w.FamSpouse.Add(new GedFamily { Husband = earlier, Wife = w, Marriage = new GedEvent { Date = "1840" } });

        Assert.Equal("Mary (Jones) Brown", w.Wifename(later));
        Assert.Equal("Mary Jones", w.Wifename(earlier));
    }

    [Fact]
    public void Wifename_NoMarriages_ReturnsMaidenName()
    {
        var w = new GedIndividual { FirstName = "Mary", LastNameRaw = "Jones", IsMale = false };
        Assert.Equal("Mary Jones", w.Wifename(null));
    }

    [Fact]
    public void Wifename_FirstMarriage_ReturnsMaidenName()
    {
        var w = new GedIndividual { FirstName = "Mary", LastNameRaw = "Jones", IsMale = false };
        var h = new GedIndividual { FirstName = "John", LastNameRaw = "Smith" };
        var fam = new GedFamily { Husband = h, Wife = w };
        w.FamSpouse.Add(fam);
        // First marriage: maiden name with no prior married name
        Assert.Equal("Mary Jones", w.Wifename(h));
    }

    [Fact]
    public void Wifename_SecondMarriage_ShowsMaidenInParens()
    {
        var w  = new GedIndividual { FirstName = "Mary", LastNameRaw = "Jones", IsMale = false };
        var h1 = new GedIndividual { FirstName = "First",  LastNameRaw = "Brown" };
        var h2 = new GedIndividual { FirstName = "Second", LastNameRaw = "Smith" };
        var fam1 = new GedFamily { Husband = h1, Wife = w };
        var fam2 = new GedFamily { Husband = h2, Wife = w };
        w.FamSpouse.Add(fam1);
        w.FamSpouse.Add(fam2);
        // Name relative to second husband: "Mary (Jones) Brown"
        string name = w.Wifename(h2);
        Assert.Contains("(Jones)", name);
        Assert.Contains("Brown", name);
    }

    [Fact]
    public void IsChildless_NoFamilies_True()
        => Assert.True(new GedIndividual().IsChildless());

    [Fact]
    public void IsChildless_FamilyWithNoChildren_True()
    {
        var i = new GedIndividual();
        i.FamSpouse.Add(new GedFamily());
        Assert.True(i.IsChildless());
    }

    [Fact]
    public void IsChildless_FamilyWithChild_False()
    {
        var i   = new GedIndividual();
        var fam = new GedFamily();
        fam.Children.Add(new GedIndividual());
        i.FamSpouse.Add(fam);
        Assert.False(i.IsChildless());
    }
}
