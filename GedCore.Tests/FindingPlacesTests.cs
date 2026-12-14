using GedCore.Correlation;

namespace GedCore.Tests;

public class FindingPlacesTests
{
    [Theory]
    [InlineData("Boscawen, Merrimack, New Hampshire", "Boscawen, New Hampshire", true)]
    [InlineData("Boscawen, New Hampshire", "Boscawen, Merrimack, New Hampshire", true)]
    [InlineData("Gilford, New Hampshire", "Boscawen, New Hampshire", false)]
    [InlineData("larkspur,  fictional county", "Larkspur, Fictional County", true)]
    public void Agree_WhenOnesPartsAreAnInOrderSubsequenceOfTheOthers(string a, string b, bool agree) =>
        Assert.Equal(agree, FindingPlaces.Agree(a, b));

    [Theory]
    [InlineData("Chattanooga, Hamilton, Tennessee", "Tennessee", true)]
    [InlineData("Chattanooga, Hamilton, Tennessee", "Chattanooga, Tennessee, USA", true)]
    [InlineData("Tennessee", "Chattanooga, Tennessee", false)]
    public void Covers_WhenTheStatedPartsAppearInTheHeldPlaceInOrder_TheCountryIgnored(string held, string stated, bool covers) =>
        Assert.Equal(covers, FindingPlaces.Covers(held, stated));
}
