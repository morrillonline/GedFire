namespace GedFire.Cli;

public static class HelpText
{
    public const string Text = """
        GedFire -- GEDCOM processor and site generator

        Commands:
          create    --output <ged70> --name <gedcom-name> [--xref @I00001@] [--sex M|F|X|U]
                        Create a new GEDCOM 7 document seeded with one named person.

          upgrade   --input <ged55> --output <ged70>
                        Upgrade a GEDCOM 5.5 file to GEDCOM 7.0.

          downgrade --input <ged70> --output <ged55>
                        Write a GEDCOM 7.0 file in GEDCOM 5.5 format.

          generate  --input <ged> --output-dir <dir> [--format html] [--template <file>] [--media-base-url <url>]
                        Generate the family pages and index from a GEDCOM file.

          export-index  --input <ged> --output <json>
                        Export the research person index (one JSON entry per
                        individual: xref, normalized name, birth/death, parents,
                        marriages with spouse and children xrefs).

          select-targets --input <ged> --output <wanted.json> --count <N> --surnames <list> [--study-surnames <list>]
                        Detect eligible research gaps for the given surnames
                        (New parent/spouse/child, Enrich person), score each
                        by nominal points and GED-only difficulty, and draw
                        <N> of them at random (one Legendary-band person per
                        pack, the next person drawn taking a passed-over seat;
                        at most two people with only an Enrich person card while
                        others remain; people whose enrichment would unlock
                        withheld cards are weighted up) into a self-contained
                        wanted.json.
                        Unanchored relationship gaps wait for enrichment, and a
                        New child card is withheld when the wife was 50 or older
                        at marriage or the marriage lasted under a year;
                        suppressedCards lists the withheld cards and reasons.
                        A family with a spouse born in the last 40 years never
                        gets a New child card.
                        --study-surnames holds the pack to a surname study's
                        scope: a spouse who does not bear one of them gets only
                        Enrich person, and a family's New child card needs a
                        husband who bears one.

          apply     --input <ged> --changes <json> --items all|1,3 [--dry-run]
                        Apply approved research-proposal changeset items to the
                        GEDCOM. Validates every op first; writes the file only
                        after in-memory verification (byte-stable round-trip,
                        pointer resolution, record-count deltas) passes.

          validate  <file> [--warnings-as-errors]
                        Run GEDCOM 7 conformance checks (GED001-GED019) and
                        print one diagnostic per line, sorted by severity then
                        code. Exits 1 if any Error is present (or any Warning
                        too, with --warnings-as-errors); 0 otherwise.

          cleanup strip-finding-quotations --input <ged> --findings <dir> --out <changeset.json>
                  [--report <report.json>] [--min-length <n>]
                        Draft a changeset that removes the quoted text (DATA.TEXT)
                        of every citation whose text was copied from the extract
                        of a finding under <dir>: one of its source and page, one
                        of its page under another title, or, for a text of at
                        least 40 characters, any finding. Each citation keeps
                        its source, page, grade and commentary; citations whose
                        text is in no finding, and those of the Personal note
                        source, are left alone. --report writes every citation
                        stripped or left alone, with the reason. Review,
                        validate and apply the changeset like any other; the
                        GEDCOM is not touched.

          cleanup strip-page-paths --input <ged> --policy <json> --out <changeset.json>
                  [--report <report.json>]
                        Draft a changeset that removes from each citation page
                        a local path (such as a cache path) holding text the
                        policy's bannedPatterns match, with its separator, and
                        nothing else; banned text in no path is left alone.
                        --report writes every page rewritten or
                        left alone, with the reason. Validation reports the
                        changeset as pageOnly; the GEDCOM is not touched.

          pack      --input <ged> --media-dir <dir> --output <gdz>
                        Bundle a GEDCOM file and its referenced media into a
                        GEDZIP (.gdz) archive.

          unpack    --input <gdz> --output-dir <dir>
                        Extract a GEDZIP archive's gedcom.ged and media files
                        into a directory.

          mcp       [--input <ged>] [--policy <json>] [--read-only]
                        Start a local-only stdio Model Context Protocol server
                        exposing this GEDCOM to MCP-compatible agent clients.
                        Without --input, serves master.ged in the folder named
                        by the CLAUDE_PROJECT_DIR environment variable.
                        The client launches GedFire as a local child process.
                        No HTTP, Streamable HTTP or SSE transport is supported;
                        there is no server URL or listening network port. Resident
                        process: stays running until stdin closes. Every tool
                        except apply_changeset and import_gedcom is read-only;
                        those two are the only ones that write, after
                        in-memory verification passes.
                        Watches the input file and reloads automatically if
                        it changes on disk.
                          --read-only        Disable apply_changeset and
                                              import_gedcom: every call is
                                              refused but an import's dry run.
                                              validate_changeset and every
                                              read-only tool stay available.

          tools list
          tools describe <tool>
          tools call <tool> [--input <ged>] [--args <json|->] [--out <json|->]
                        Run any MCP tool once without a server, using the same
                        name, JSON argument schema, handler and result schema.
                        list/describe return the MCP tool metadata and schemas.
                        --args - reads stdin; omitted --args supplies {}.
                        Results go to stdout unless --out names a new file;
                        an existing file is refused unless --overwrite is given.
                        Diagnostics go to stderr.
                        Exit 1 on errors or failed checks; 0 on success.
                        Also accepts --policy <json> and --read-only with
                        the same meaning as mcp.
                        date_calc, describe_changeset_ops and describe_schemas
                        need no --input; validate_finding
                        without --input checks every rule that needs no
                        document.

          schema    <finding|finding-file|record|argument|changeset|cards|changeset-report|draft-report> [--out <json>]
                        Print a versioned JSON Schema (draft 2020-12) of the
                        finding-file or changeset contract, the cards file or a
                        saved report, or write it to a new file.

          date-calc --op normalize|add|sub|diff
                        Genealogical date arithmetic using GedCore's GEDCOM
                        date grammar -- no GEDCOM file read or required.
                          normalize --date <d>            resolve a dual-dated year
                          add|sub   --date <d> --age <y/m/d>   date +/- age
                          diff      --from <d> --to <d>    elapsed y/m/d between two dates
                        Dates are exact Gregorian "D MON YYYY"; --age is
                        e.g. "63y 4m 2d". See README/AGENTS.md for details.

          find-person --input <ged> --query <name>
                        One-shot mirror of the mcp server's find_person tool:
                        same matcher, same JSON result, no protocol needed.
                          [--max-results N]                 1-20, default 8
                          [--sex M|F]                       ranks a differing recorded sex lower
                          [--birth-year Y] [--birth-place P]
                          [--death-year Y] [--death-place P]
                          [--father NAME] [--mother NAME]
                          [--spouse-name NAME] [--marriage-year Y] [--marriage-place P]

          get-record --input <ged> --xref <@I1@>
                        One-shot mirror of the mcp server's get_record tool.

          get-document-stats --input <ged>
                        One-shot mirror of the mcp server's get_document_stats
                        tool: person/family counts, GEDCOM version, and the
                        running gedfire version.

        Options:
          --help, -h       Show this help message.
          --version, -v    Show the GedFire version.
        """;
}
