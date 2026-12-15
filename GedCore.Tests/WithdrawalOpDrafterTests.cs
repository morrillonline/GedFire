using System.Text;
using System.Text.Json;
using GedCore.Apply;
using GedCore.Drafting;
using static GedCore.Tests.DraftTestSupport;

namespace GedCore.Tests;

/// <summary>
/// WithdrawalOpDrafter, driven through ChangesetDrafter: a fact withdrawn drafts a deleteVital for the instance the
/// record holds.
/// </summary>
public class WithdrawalOpDrafterTests
{
    const string FactDocument = """
        0 HEAD
        1 GEDC
        2 VERS 7.0
        0 @I1@ INDI
        1 NAME Micajah /Test/
        1 SEX M
        1 BIRT
        2 DATE ABT 1755
        2 SOUR @S1@
        3 PAGE p. 0
        0 @S1@ SOUR
        1 TITL Old Tree
        0 TRLR
        """;

    static string? Str(JsonElement op, string name) => op.TryGetProperty(name, out var value) ? value.GetString() : null;

    static FakeLookup HoldingBirth(string date, params int?[] citationGrades) =>
        new(facts: new()
        {
            ["@I1@|BIRT"] = [new ExistingFact(date, null, [.. citationGrades.Select((q, i) => new ExistingCitation($"@S{i + 1}@", $"p. {i}", null, q))])],
        });

    static DraftFinding WithdrawingBirth(string? date, string reason) =>
        new("F-1", new DraftSource("Probate Records", null, null, "Case F-1", null, "original", "primary"), "extract F-1",
            new DraftTarget("@I1@", "enrich", null),
            [new DraftFact("@I1@", "BIRT", date, null, 2, null, null, null) { Withdraw = reason }]);

    [Fact]
    public void Withdraw_DeletesTheSelectedFactAndAsksForNoNote()
    {
        var result = new ChangesetDrafter(HoldingBirth("ABT 1755", 0)).Draft([WithdrawingBirth("ABT 1755", "she bore children 1735-1739")]);

        var delete = Assert.Single(OpsOf(result, "deleteVital"));
        Assert.Equal("BIRT", Str(delete, "fact"));
        Assert.Equal("ABT 1755", delete.GetProperty("match").GetProperty("date").GetString());
        Assert.Null(Str(delete, "deletedCitations"));
        Assert.Empty(OpsOf(result, "createOrUpdateVital"));
        Assert.Contains(result.Decisions, d => d.Kind == "resolved" && d.Detail.Contains("withdrawn: BIRT on @I1@ (ABT 1755), she bore children 1735-1739"));
        Assert.DoesNotContain(result.Decisions, d => d.Kind == "open");
    }

    [Fact]
    public void WithdrawingWhatTheRecordDoesNotHold_DraftsNothing()
    {
        var result = new ChangesetDrafter(HoldingBirth("ABT 1755")).Draft([WithdrawingBirth("1760", "wrong")]);

        Assert.Empty(OpsOf(result, "deleteVital"));
        Assert.Contains("holds no BIRT (1760) to withdraw", Assert.Single(result.Decisions, d => d.Kind == "open").Detail);
    }

    [Fact]
    public void AWithdrawal_IsAcceptedByTheApplier()
    {
        var result = new ChangesetDrafter(HoldingBirth("ABT 1755", 0)).Draft([WithdrawingBirth(null, "she bore children 1735-1739")]);

        var applied = ChangesetApplier.Run(Encoding.UTF8.GetBytes(FactDocument), Changeset.Parse(result.Changeset!.ToJsonString()), [1], dryRun: true);

        Assert.True(applied.Success, string.Join("; ", applied.Errors));
        Assert.Contains(applied.Log, line => line.Contains("deleteVital BIRT on @I1@: deleted (1 citation(s) dropped)"));
    }

    [Fact]
    public void OneOfTwoUndatedOccupations_IsWithdrawnByItsValue()
    {
        const string undated = "0 HEAD\n1 GEDC\n2 VERS 7.0\n0 @I1@ INDI\n1 NAME Micajah /Test/\n1 OCCU yeoman\n1 OCCU husbandman\n0 TRLR\n";
        var lookup = new FakeLookup(facts: new() { ["@I1@|OCCU"] = [new ExistingFact(null, null, [], "yeoman"), new ExistingFact(null, null, [], "husbandman")] });
        var finding = WithdrawingBirth(null, "another man's deed");
        finding = finding with { Facts = [finding.Facts[0] with { Tag = "OCCU", Value = "Husbandman" }] };

        var result = new ChangesetDrafter(lookup).Draft([finding]);
        var applied = ChangesetApplier.Run(Encoding.UTF8.GetBytes(undated), Changeset.Parse(result.Changeset!.ToJsonString()), [1], dryRun: false);

        Assert.Equal("husbandman", Assert.Single(OpsOf(result, "deleteVital")).GetProperty("match").GetProperty("value").GetString());
        Assert.True(applied.Success, string.Join("; ", applied.Errors));
        var left = GedCore.Ged70.Ged70Parser.Read(new MemoryStream(applied.OutputBytes!)).ByXref["@I1@"].ChildrenByTag("OCCU");
        Assert.Equal(["yeoman"], left.Select(o => o.Value));
    }
}
