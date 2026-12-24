namespace GedCore.Tests;

public class RepeatedSourceInPageTests
{
    [Theory]
    [InlineData("Annals of Vale, p. 668", "Annals of Vale", null)]
    [InlineData("see the ANNALS of  Vale 668", "Annals of Vale", null)]
    [InlineData("Vale, John, p. 4", "A Sketch", "Vale, John")]
    public void APageThatRepeatsTheSource_IsFaulted(string page, string title, string? author) =>
        Assert.NotNull(RepeatedSourceInPage.Fault(page, title, author));

    [Theory]
    [InlineData("Leeds County, p. 4", "A Sketch", "Lee")]
    [InlineData("Deeds 52: 430", "Deeds", null)]
    [InlineData("https://example.test/find-a-grave/1", "Find a Grave", null)]
    [InlineData("entry by Ann Author, p. 2", "A Sketch", "Ann Author")]
    public void APageThatOnlySaysWhereToLook_IsNot(string page, string title, string? author) =>
        Assert.Null(RepeatedSourceInPage.Fault(page, title, author));
}
