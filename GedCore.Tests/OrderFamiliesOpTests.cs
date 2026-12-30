namespace GedCore.Tests;

public class OrderFamiliesOpTests : ApplyTestBase
{
    private const string Reversed =
        """{ "items": [ { "item": 1, "ops": [ { "op": "orderFamilies", "person": "@I00001@", "families": [ "@F00003@", "@F00002@" ] } ] } ] }""";

    private IEnumerable<string> Families() => ReadDoc().ByXref["@I00001@"].ChildrenByTag("FAMS").Select(f => f.Value);

    [Fact]
    public void Order_RewritesTheFamilyLinksInPlace()
    {
        WriteBaseFile();

        RunExpectSuccess(Reversed);

        Assert.Equal(["@F00003@", "@F00002@"], Families());
        Assert.Equal(["NAME", "SEX", "BIRT", "FAMS", "FAMS", "FAMC", "CHAN"], ReadDoc().ByXref["@I00001@"].Children.Select(c => c.Tag));
    }

    [Fact]
    public void Order_RerunIsANoOp()
    {
        WriteBaseFile();
        RunExpectSuccess(Reversed);
        byte[] afterFirst = ReadBytes();

        var second = RunExpectSuccess(Reversed);

        Assert.Contains(second.Log, l => l.Contains("no-op (already in that order)"));
        Assert.Equal(afterFirst, ReadBytes());
    }

    [Theory]
    [InlineData("\"@F00002@\"")]
    [InlineData("\"@F00002@\", \"@F00003@\", \"@F00001@\"")]
    [InlineData("\"@F00002@\", \"@F00002@\"")]
    public void Order_ThatDoesNotNameEachFamilyOnce_IsRefused(string families)
    {
        WriteBaseFile();

        var result = Run($$"""{ "items": [ { "item": 1, "ops": [ { "op": "orderFamilies", "person": "@I00001@", "families": [ {{families}} ] } ] } ] }""");

        Assert.False(result.Success);
    }
}
