using System.Text;
using GedCore.Apply;
using GedCore.Ged70;

namespace GedCore.Tests;

public class HandlesTests
{
    private const string Tree =
        "0 HEAD\n1 GEDC\n2 VERS 7.0\n" +
        "0 @I1@ INDI\n1 NAME Mercy /Ash/\n1 OCCU weaver\n1 OCCU weaver\n2 DATE 1820\n" +
        "1 DEAT\n2 DATE 19 JAN 1870\n2 SOUR @S1@\n3 PAGE p. 1\n3 QUAY 3\n2 SOUR @S1@\n3 PAGE p. 1\n3 QUAY 1\n2 SOUR @S1@\n" +
        "1 NOTE Kept the mill.\n" +
        "0 @S1@ SOUR\n1 TITL Town book\n0 TRLR\n";

    private static GedDocument Parse(string text = Tree) => Ged70Parser.Parse(text);

    private static string Handle(string item, string text = Tree) => Handles.Of(Parse(text).ByXref["@I1@"]).Single(h => h.Item == item).Handle;

    private static (HandleExpansion Expansion, ApplyResult? Result) Run(string op)
    {
        var expansion = Handles.Expand($$"""{ "items": [ { "item": 1, "ops": [ {{op}} ] } ] }""", () => Parse());
        return expansion.Errors.Count > 0 ? (expansion, null)
            : (expansion, ChangesetApplier.Run(Encoding.UTF8.GetBytes(Tree), Changeset.Parse(expansion.Json), [1], dryRun: false));
    }

    private static GedRecord Person(ApplyResult? result)
    {
        Assert.True(result!.Success, string.Join("; ", result.Errors));
        return Ged70Parser.Read(new MemoryStream(result.OutputBytes!)).ByXref["@I1@"];
    }

    [Fact]
    public void AnUndatedFact_IsNamedApartFromADatedOneWithTheSameValue()
    {
        var (_, result) = Run($$"""{ "op": "createOrUpdateVital", "at": "{{Handle("OCCU weaver")}}", "value": "spinner" }""");

        Assert.Equal(["spinner", "weaver"], Person(result).ChildrenByTag("OCCU").Select(o => o.Value).Order());
        Assert.Equal("weaver", Person(result).ChildrenByTag("OCCU").Single(o => o.FirstChild("DATE") is not null).Value);
    }

    [Theory]
    [InlineData("cites @S1@ \"p. 1\" QUAY 1", 2)]
    [InlineData("cites @S1@", 2)]
    public void ACitation_IsRemovedByItsHandle(string item, int left)
    {
        var handle = Handles.Of(Parse().ByXref["@I1@"]).Single(h => h.Item == item).Handle;

        var (_, result) = Run($$"""{ "op": "deleteCitation", "at": "{{handle}}" }""");

        Assert.Equal(left, Person(result).FirstChild("DEAT")!.ChildrenByTag("SOUR").Count());
    }

    [Fact]
    public void ANote_IsDeletedByItsHandle()
    {
        var (_, result) = Run($$"""{ "op": "deleteNote", "at": "{{Handle("note \"Kept the mill.\"")}}" }""");

        Assert.Null(Person(result).FirstChild("NOTE"));
    }

    [Fact]
    public void AFactsHandle_SurvivesANewCitation_AndNotAChangedDate()
    {
        const string death = "DEAT 19 JAN 1870";

        Assert.Equal(Handle(death), Handle(death, Tree.Replace("3 QUAY 1\n", "3 QUAY 1\n2 SOUR @S1@\n3 PAGE p. 9\n")));
        Assert.NotEqual(Handle(death), Handle("DEAT 20 JAN 1870", Tree.Replace("19 JAN", "20 JAN")));
    }

    [Theory]
    [InlineData("""{ "op": "deleteVital", "at": "@I1@:00000000" }""", "matches nothing")]
    [InlineData("""{ "op": "deleteVital", "at": "@I9@:00000000" }""", "names no record")]
    public void AHandleTheTreeDoesNotHold_IsRefused_AndTheRefusalSaysWhatIsHeld(string op, string why)
    {
        var (expansion, _) = Run(op);

        Assert.Contains(why, Assert.Single(expansion.Errors));
    }

    [Fact]
    public void AFieldThatContradictsTheHandle_IsRefused()
    {
        var (expansion, _) = Run($$"""{ "op": "deleteVital", "at": "{{Handle("OCCU weaver")}}", "fact": "DEAT" }""");

        Assert.Contains("\"fact\" differs", Assert.Single(expansion.Errors));
    }

    [Theory]
    [InlineData("\"quay\": 2", null)]
    [InlineData("\"page\": \"p. 2\"", "another page")]
    public void AnUpdateThroughACitationsHandle_ChangesThatCitation_AndNeverAddsOne(string given, string? refusal)
    {
        var handle = Handles.Of(Parse().ByXref["@I1@"]).Single(h => h.Item == "cites @S1@ \"p. 1\" QUAY 1").Handle;

        var expansion = Handles.Expand(
            $$"""{ "items": [ { "item": 1, "ops": [ { "op": "createOrUpdateCitation", "at": "{{handle}}", "citations": [ { {{given}} } ] } ] } ] }""",
            () => Parse());

        if (refusal is null) Assert.Empty(expansion.Errors);
        else Assert.Contains(refusal, Assert.Single(expansion.Errors));
    }

    [Fact]
    public void AnAmbiguousSelector_IsRefusedWithTheHandlesToChooseFrom()
    {
        var (_, result) = Run("""{ "op": "deleteVital", "record": "@I1@", "fact": "OCCU" }""");

        Assert.Contains(Handle("OCCU weaver 1820"), Assert.Single(result!.Errors));
    }

    [Fact]
    public void AnUnresolvedHandle_NeverReachesAnOp()
    {
        var reading = Changeset.Read("""{ "items": [ { "item": 1, "ops": [ { "op": "deleteVital", "record": "@I1@", "fact": "OCCU", "at": "@I1@:00000000" } ] } ] }""");

        Assert.Null(reading.Changeset);
    }
}
