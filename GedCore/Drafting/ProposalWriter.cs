using System.Text;
using System.Text.Json;
using GedCore.Proposals;

namespace GedCore.Drafting;

/// <summary>A finished changeset as the proposal presents it: where it came from, the hash of its bytes, and its JSON.</summary>
public sealed record ProposalChangeset(string Name, string Sha256, string Json)
{
    /// <summary>The family page lines the changeset adds or rewords; null when the pages were not compared.</summary>
    public IReadOnlyList<PrintedBlock>? Printed { get; init; }

    /// <summary>What the changeset removes or changes of what the tree holds; empty when the trees were not compared.</summary>
    public IReadOnlyList<TreeLoss> Losses { get; init; } = [];
}

/// <summary>
/// The proposal a fix pass answers: its name, its markdown (whose Adjudication section holds the ruling on each changeset,
/// one line each, such as "- **deny 2** the death date is the burial's"), and its changesets, numbered as it numbered them.
/// </summary>
public sealed record DeniedProposal(string Name, string Markdown, IReadOnlyList<ProposalChangeset> Changesets);

/// <summary>The proposal document, or why it could not be written; a changeset the writer cannot present is an error, never skipped.</summary>
public sealed record ProposalDocument(string? Markdown, IReadOnlyList<string> Errors)
{
    public bool Success => Errors.Count == 0;
}

/// <summary>
/// Writes the proposal the reviewer reads, from the exact changesets it presents: one numbered section per changeset, in the
/// order given, each with its entry (R1), its notes and commentary as the family page prints them (R2), its claims (R3), its
/// identity argument (R4) and the records it cites (R5); then every record once, with its verbatim extract, and an empty
/// Adjudication for the reviewer. Against a denied proposal (R6), each changeset that replaces a denied one opens with the
/// denial and shows in full only the claims the fix changed or added. Dead ends, searches that found nothing, are listed
/// after the records, outside every changeset. Adds nothing to a changeset and compiles nothing.
/// </summary>
public static class ProposalWriter
{
    /// <param name="tree">The tree the changesets are applied to, so each entry shows what it already holds; null shows only what they write.</param>
    /// <param name="replaces">The denied proposal this one is a fix pass of; null for a first review.</param>
    /// <param name="deadEnds">The searches that found nothing to show the reviewer; none, or null, leaves their section out.</param>
    public static ProposalDocument Write(
        string proposal, IReadOnlyList<ProposalChangeset> changesets, IProposalTree? tree = null, DeniedProposal? replaces = null,
        IReadOnlyList<DraftFinding>? deadEnds = null)
    {
        var errors = new List<string>();
        var parsed = changesets.Select(c => ParsedChangeset.Read(c, errors)).ToList();
        var denied = Denied(replaces, errors);
        if (errors.Count > 0) return new ProposalDocument(null, errors);

        var markdown = new StringBuilder();
        var records = new RecordIndex();
        var names = new ProposalNames(tree);
        markdown.AppendLine($"# Proposal: {proposal}").AppendLine();
        markdown.AppendLine($"This proposal presents {changesets.Count} changeset(s). Rule on each changeset on its own: approve or deny the exact file " +
            "named in its section. Records are listed once, under Records, and cited as R1, R2 ….");
        if (replaces is not null)
            markdown.AppendLine($"This is a fix pass of {replaces.Name}: each changeset that replaces a denied one opens with what changed since the review that denied it.");
        markdown.AppendLine();

        foreach (var (changeset, number) in parsed.Select((c, i) => (c!, i + 1)))
            WriteChangeset(number, changeset, denied, records, names, markdown);

        RecordsSection.WriteAll(records, markdown);
        if (replaces is not null) markdown.AppendLine("Records cited only by unchanged claims are not repeated; the denied proposal lists them.").AppendLine();
        DeadEndsSection.Write(deadEnds ?? [], markdown);
        markdown.AppendLine("## Adjudication").AppendLine();
        return new ProposalDocument(markdown.ToString(), []);
    }

    static List<DeniedChangeset> Denied(DeniedProposal? replaces, List<string> errors)
    {
        if (replaces is null) return [];
        var verdicts = ReReview.Verdicts(replaces.Markdown);
        var denied = new List<DeniedChangeset>();
        foreach (var (changeset, number) in replaces.Changesets.Select((c, i) => (c, i + 1)))
        {
            var readErrors = new List<string>();
            if (ParsedChangeset.Read(changeset, readErrors) is { } parsed)
                denied.Add(new DeniedChangeset(number, replaces.Name, verdicts.GetValueOrDefault(number, "(no ruling found)"), parsed));
            errors.AddRange(readErrors.Select(e => $"replaces: {e}"));
        }
        return denied;
    }

    static void WriteChangeset(
        int number, ParsedChangeset changeset, IReadOnlyList<DeniedChangeset> denied, RecordIndex records, ProposalNames names, StringBuilder markdown)
    {
        var origin = ReReview.Origin(changeset, denied);
        var diff = origin is null ? null : ClaimDiff.Of(origin.Changeset.Claims, changeset.Claims);
        var context = new SectionContext(changeset, records, names, diff?.Shown ?? changeset.Claims.ToHashSet(), heldContext: diff is null);

        markdown.AppendLine($"## Changeset {number}: {Path.GetFileName(changeset.Name)}").AppendLine();
        markdown.AppendLine($"- File: `{changeset.Name}`");
        markdown.AppendLine($"- SHA-256: `{changeset.Sha256}`");
        markdown.AppendLine($"- Items: {changeset.ItemCount}");
        if (changeset.Findings.Count == 0)
            markdown.AppendLine("- Findings: none. No record or identity argument backs these changes; rule on the operations listed under Claims.");
        markdown.AppendLine();

        if (origin is not null) ReReview.Write(context, origin, diff!, markdown);
        markdown.AppendLine(diff is null ? "### Entry" : "### Entry (changed parts only)").AppendLine();
        EntrySection.Write(context, markdown);
        RemovalsSection.Write(context, changeset.Losses, markdown);
        markdown.AppendLine("### As the family page prints it").AppendLine();
        PrintedPageSection.Write(context, markdown);
        markdown.AppendLine("### Claims").AppendLine();
        ClaimsSection.Write(context, markdown, diff?.Unchanged ?? []);
        markdown.AppendLine("### Identity").AppendLine();
        WriteIdentity(context, origin, markdown);
        markdown.AppendLine("### Records").AppendLine();
        RecordsSection.WriteCited(context, markdown);
    }

    // A fix pass restates only the arguments the fix changed; the denied review accepted the rest.
    static void WriteIdentity(SectionContext context, DeniedChangeset? origin, StringBuilder markdown)
    {
        var rows = context.Changeset.Drafted.Where(row => origin is null || ArgumentChanged(row, origin)).ToList();
        if (context.Changeset.Findings.Count == 0) markdown.AppendLine("(no findings)").AppendLine();
        else if (origin is not null && rows.Count == 0) markdown.AppendLine("Unchanged since the denied review, which accepted it.").AppendLine();
        else IdentitySection.Write(context, rows, markdown);
    }

    static bool ArgumentChanged(JsonElement row, DeniedChangeset origin) =>
        !origin.Changeset.Findings.TryGetValue(Proposals.Json.Text(row, "id")!, out var prior)
        || Proposals.Json.Canonical(Proposals.Json.Object(prior, "argument")) != Proposals.Json.Canonical(Proposals.Json.Object(row, "argument"));
}
