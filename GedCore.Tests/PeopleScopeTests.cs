using GedFire.Gen;
using GedFire.TargetSelection;

namespace GedCore.Tests;

public class PeopleScopeTests
{
    static readonly GedModel Tree = MatchTestModels.Build("""
        0 HEAD
        1 GEDC
        2 VERS 7.0
        0 @I1@ INDI
        1 NAME Sarah /Ashby/
        0 @I2@ INDI
        1 NAME Eli /Pike/
        0 TRLR
        """);

    static readonly PeopleScope Scope = new(["@I1@"]);

    [Theory]
    [InlineData(CardType.NewParent)]
    [InlineData(CardType.NewChild)]
    [InlineData(CardType.Biography)]
    public void AListedPerson_GetsEveryCard(CardType cardType) =>
        Assert.Null(Scope.WithheldReason(Tree.Individuals["@I1@"], cardType));

    [Fact]
    public void AnyoneElse_GetsNone_WithTheScopesReason() =>
        Assert.Equal(ICardScope.ReasonPrefix + "not one of the study's people",
            Scope.WithheldReason(Tree.Individuals["@I2@"], CardType.EnrichPerson));
}
