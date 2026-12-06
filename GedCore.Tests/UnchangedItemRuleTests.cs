using GedCore.Validate.Evidence;
using static GedCore.Tests.EvidenceTestRun;

namespace GedCore.Tests;

/// <summary>GEN605 (UnchangedItemRule), driven through <see cref="EvidenceChecker.Check"/>.</summary>
public class UnchangedItemRuleTests
{
    const string Birth = "1 BIRT\n2 DATE 1850";

    [Fact]
    public void AnItemTheDocumentAlreadyHolds_IsWarned() =>
        Assert.Contains("item 1 changes nothing", Single(Check(Document(Birth), Changeset(Vital("BIRT", "\"date\": \"1850\"", ""))), "GEN605").Message);

    [Fact]
    public void AnItemThatWrites_IsNotWarned() => None(Check(Document(Birth), Changeset(Vital("BIRT", "\"date\": \"1851\"", ""))), "GEN605");
}
