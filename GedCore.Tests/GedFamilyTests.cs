using GedFire.Gen;

namespace GedCore.Tests;

public class GedFamilyTests
{
    [Fact]
    public void SpouseOf_ReturnsOtherSpouse()
    {
        var h   = new GedIndividual();
        var w   = new GedIndividual();
        var fam = new GedFamily { Husband = h, Wife = w };
        Assert.Equal(w, fam.SpouseOf(h));
        Assert.Equal(h, fam.SpouseOf(w));
    }

    [Fact]
    public void SpouseOf_NonMember_ReturnsNull()
    {
        var fam = new GedFamily
            { Husband = new GedIndividual(), Wife = new GedIndividual() };
        Assert.Null(fam.SpouseOf(new GedIndividual()));
    }
}
