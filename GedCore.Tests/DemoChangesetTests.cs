using GedCore.Apply;

namespace GedCore.Tests;

/// <summary>The README walkthrough and the Pages build apply the demo changeset to the demo tree.</summary>
public class DemoChangesetTests
{
    [Fact]
    public void TheDemoChangeset_AppliesToTheDemoTree()
    {
        var changeset = Changeset.Read(System.Text.Encoding.UTF8.GetString(Demo("demo-changeset.json"))).Changeset!;

        var result = ChangesetApplier.Run(Demo("demo.ged"), changeset, [.. changeset.Items.Select(i => i.Number)], dryRun: false);

        Assert.Empty(result.Errors);
        Assert.NotNull(result.OutputBytes);
    }

    static byte[] Demo(string name)
    {
        using var resource = typeof(DemoChangesetTests).Assembly.GetManifestResourceStream(name)!;
        using var bytes = new MemoryStream();
        resource.CopyTo(bytes);
        return bytes.ToArray();
    }
}
