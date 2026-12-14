namespace GedFire.Mcp;

// ---------------------------------------------------------------------------
// The instructions the server states once at initialization: that xrefs
// belong only to the bound document, which tool is the write path, and
// whether --read-only or a policy file is in effect. Guidance specific to
// one tool stays on the tool.
// ---------------------------------------------------------------------------

public static class McpServerInstructions
{
    const string Base =
        "Every xref returned by a tool on this server (an individual or family reference such as \"@I123@\" " +
        "or \"@F45@\") belongs only to the single GEDCOM document this server was started against, and is " +
        "meaningless to any other document or provider.         date_calc, find_person, " +
                "get_document_stats, get_record, get_records, match_record, price_cards, research_brief, select_targets, " +
                "describe_changeset_ops, describe_schemas, draft_changeset, draft_correlation, correlate_finding, draft_package, strip_finding_quotations, validate_changeset, validate_document, validate_finding, and check_plausibility never modify " +
        "that file. apply_changeset and import_gedcom are the only tools that write to it, each only after " +
        "in-memory verification passes; call validate_changeset first with the same arguments to preview a " +
        "changeset without writing, and import_gedcom with dryRun to preview an import. check_plausibility runs that same preview and returns just the " +
        "chronological/biological plausibility findings it would introduce (a parent's age at a child's " +
        "birth, an event out of order, a possible duplicate, an ancestor cycle, a date or place replaced " +
        "with a less specific form of the held value), structured for a caller that " +
        "wants to route on severity rather than parse validate_changeset's log lines -- call it alongside " +
        "validate_changeset, not instead of it. validate_document checks the document itself for GEDCOM 7 " +
        "conformance problems (bad tag charset, broken level hierarchy, dangling pointers) independent of any " +
        "changeset -- run it to sanity-check a file before relying on it, not in place of validate_changeset. " +
        "Call describe_changeset_ops before composing a changeset from scratch -- it returns the full op " +
        "dialect, so there is no need to know the changeset format in advance or discover it by trial and " +
        "error.";

    const string ReadOnlyNotice =
        " This server was started with --read-only: every call to apply_changeset is refused, and import_gedcom " +
        "runs only with dryRun. validate_changeset remains available to preview changesets.";

    const string PolicyNotice =
        " This server was started with a policy file: validate_changeset reports every violation of it as an " +
        "error, and apply_changeset refuses a changeset that violates it, so fix violations at the dry run.";

    public static string Build(bool readOnly, bool hasPolicy = false)
    {
        string instructions = Base;
        if (hasPolicy) instructions += PolicyNotice;
        if (readOnly) instructions += ReadOnlyNotice;
        return instructions;
    }
}
