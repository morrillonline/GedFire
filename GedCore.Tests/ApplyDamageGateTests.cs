namespace GedCore.Tests;

/// <summary>Apply refuses a changeset that would leave an empty structure, and tolerates one already there.</summary>
public class ApplyDamageGateTests : ApplyTestBase
{
    [Fact]
    public void AnOpThatLeavesAFactEmpty_IsRefused()
    {
        WriteFile([.. BaseLines.SelectMany(l => l == "1 SEX M" ? new[] { l, "1 RESI", "2 SOUR @S00001@" } : [l])]);

        var result = Run("""
            { "items": [ { "item": 1, "ops": [
              { "op": "deleteCitation", "record": "@I00001@", "fact": "RESI", "source": "@S00001@" } ] } ] }
            """, items: [1]);

        Assert.False(result.Success);
        Assert.Contains(result.Errors, e => e.Contains("GED018") && e.Contains("RESI"));
    }

    [Fact]
    public void DamageTheFileAlreadyHolds_DoesNotBlockOtherWork()
    {
        WriteFile([.. BaseLines.SelectMany(l => l == "1 SEX M" ? new[] { l, "1 RESI" } : [l])]);

        RunExpectSuccess("""
            { "items": [ { "item": 1, "ops": [
              { "op": "createOrUpdateVital", "record": "@I00001@", "fact": "OCCU", "value": "cooper" } ] } ] }
            """);
    }
}
