# GedFire

<!-- mcp-name: io.github.morrillonline/gedfire -->

[![CI](https://github.com/morrillonline/GedFire/actions/workflows/ci.yml/badge.svg)](https://github.com/morrillonline/GedFire/actions/workflows/ci.yml)
[![License: MIT](https://img.shields.io/badge/License-MIT-2e7d32.svg)](LICENSE)
[![.NET 10](https://img.shields.io/badge/.NET-10-512bd4.svg)](https://dotnet.microsoft.com/)

**Give an AI agent genealogy tools, not a text editor for your GEDCOM.**

GedFire is a local [Model Context Protocol](https://modelcontextprotocol.io/)
(MCP) server and command-line tool. It helps an agent find people, compare
records, draft cited changes, and validate them before writing your family
history. It also generates static family-page websites from the same data.

GedFire supports **local MCP mode only**, using stdio (standard input/output).
Your MCP client launches the installed executable as a local process. There
is no remote HTTP, Streamable HTTP or SSE transport, server URL, or listening
port. This describes the MCP connection, not where your client's AI model runs.

```text
historical records -> findings -> changesets -> review -> GEDCOM -> website
```

A *finding* is what one source says. A *changeset* is a reviewable set of typed
edits drafted from findings.

GedFire handles the mechanics. You and your reviewer judge the evidence.
The server exposes twenty-three typed tools; only `apply_changeset` and
`import_gedcom` can modify the bound GEDCOM. Other tools can write drafts and
reports to separate files, `validate_finding` can write a new finding file,
`correlate_finding` rewrites finding files, and `apply_changeset` marks the
drafted finding files it is given as consumed.
[Review and permission limits](#safety-and-review) matter: GedFire validates
changes, but it does not collect or authenticate your approval.

## Quick start

Install with one line; .NET is not needed. On Windows, in PowerShell:

```powershell
irm https://raw.githubusercontent.com/morrillonline/GedFire/main/install.ps1 | iex
```

On Linux or macOS:

```sh
curl -fsSL https://raw.githubusercontent.com/morrillonline/GedFire/main/install.sh | sh
```

Then check it with `gedfire --version`. With the .NET 10 SDK you can run
`dotnet tool install --global GedFire` instead; see [Installation](#installation).

Start with a copy of your GEDCOM. Configure your
[MCP client](#connect-an-ai-client) to launch:

```powershell
gedfire mcp --input "C:\Genealogy\family.ged" --read-only
```

Replace the input path with your file's absolute path. Let the client launch
the local stdio server rather than running a second copy in a terminal; it
communicates through the process streams, not a network connection.
Under Claude Code, `gedfire mcp` without `--input` serves `master.ged` in the
project folder named by `CLAUDE_PROJECT_DIR`.

GedFire's tools read and write files only inside the folder that holds the
GEDCOM and its subfolders. Place the GEDCOM at the root of your project
folder, with your research notes, findings and drafts beneath it.

Ask your agent: **"How many people and families are in this file?"**
It should call `get_document_stats` and report both counts.

Keep `--read-only` until you understand the [safety limits](#safety-and-review).

## Try the fictional demo

[Browse the generated family pages](https://morrillonline.github.io/GedFire/).
CI rebuilds this site from the fictional Ash family whenever the demo or the code changes on `main`. Each page
ends with its sources; click a footnote number to jump to one, or hover over it for a preview. A footnote that cites one
source several times names it once and joins its pages; a later note uses the source's abbreviation (`ABBR`), or the
author's surname and a short title. A full note ends with the web address a citation links. A publication such as
`Vale Series 30; Vale: Ames Press, 1910` names the series outside the parentheses. Each family page
has two print buttons: **Print Page** prints the page as it looks, and **Print Document** prints the family as a
sketch in the style of the NEHGS *Register*, with its own endnotes. An agent can also write one family's sketch on its
own, as an HTML file, with the MCP tool `get_record` and `register: true`.

To run the demo yourself, download or clone this repository. From its root:

```powershell
Copy-Item docs\demo\ash-whitfield.ged family.ged
gedfire apply --input family.ged --changes docs\demo\proposed-findings.json --items all --dry-run
gedfire apply --input family.ged --changes docs\demo\proposed-findings.json --items all
gedfire generate --input family.ged --output-dir site --template docs\demo\template.html
```

The first apply only previews the changes. The second writes them to the copy.
Open `site/index.html` to browse the result. All people, records, places, and
sources in the demo are fictional. On Linux or macOS, use `cp` and `/` paths.

## Why GedFire?

Online trees offer leads, not proof. Repeated claims can spread an error
without adding evidence. GedFire supports a different workflow: capture what
a record says, identify whom it concerns, then propose a cited change.

- **Typed changes, not raw text edits.** GedFire applies operations to a
  parsed GEDCOM document. It checks structure, pointers, and record-count
  changes before writing.
- **Citations travel with facts.** Findings carry verbatim extracts, source
  details, and quality grades. Drafted changes and generated pages retain them.
- **Deterministic mechanics.** Tools rank identity candidates, reconcile
  compatible findings, reuse sources, and flag disagreements. The agent
  supplies the evidence and judgment.
- **Rules you control.** A policy file can reject banned prose and demand
  evidence for a death place.
- **Local processing.** GedFire makes no network requests and sends no
  telemetry. Your MCP client controls where tool results go.
- **One publishing source.** Generate family pages directly from the reviewed
  GEDCOM rather than maintaining a separate copy of its facts.

Agents exchange compact findings and operations instead of rewriting whole
records.

GedFire is not a graphical tree editor, record provider, or hosted genealogy
service. It cannot establish that a quotation is genuine or an identification
is correct.

## Connect an AI client

Choose **local** or **stdio** if your client asks for the MCP server type.

### VS Code / GitHub Copilot

Add this to `.vscode/mcp.json` in your workspace:

```json
{
  "servers": {
    "gedfire": {
      "type": "stdio",
      "command": "gedfire",
      "args": [
        "mcp", "--input", "C:\\Genealogy\\family.ged",
        "--read-only"
      ]
    }
  }
}
```

Replace the input path, start the server from VS Code's MCP controls, and
approve trust when prompted. Enable its tools in chat. See the
[VS Code MCP guide](https://code.visualstudio.com/docs/agent-customization/mcp-servers)
for user-level configuration and tool permissions.

### Claude Desktop, Claude Code, Cursor, Windsurf, and Gemini CLI

These clients use an `mcpServers` entry:

```json
{
  "mcpServers": {
    "gedfire": {
      "command": "gedfire",
      "args": [
        "mcp", "--input", "C:\\Genealogy\\family.ged",
        "--read-only"
      ]
    }
  }
}
```

| Client | Configuration file |
|---|---|
| Claude Desktop | Open **Settings > Developer > Edit Config** to edit `claude_desktop_config.json`. |
| Claude Code | `.mcp.json` in the project root. |
| Cursor | `.cursor/mcp.json` in the project, or the client's global `mcp.json`. |
| Windsurf | `~/.codeium/windsurf/mcp_config.json`. |
| Gemini CLI | `.gemini/settings.json` in the project, or `~/.gemini/settings.json`. |

### Codex

Add this to `.codex/config.toml` in the project or `~/.codex/config.toml`:

```toml
[mcp_servers.gedfire]
command = "gedfire"
args = ["mcp", "--input", "C:\\Genealogy\\family.ged", "--read-only"]
```

### Options and troubleshooting

All examples use Windows paths. On Linux or macOS, replace the input with an
absolute path such as `/home/me/genealogy/family.ged`. JSON and TOML
double-quoted strings require escaped backslashes on Windows.

| Option | Effect |
|---|---|
| `--read-only` | Refuse every `apply_changeset` call and every `import_gedcom` call but a dry run. Leave all other tools available, including draft and report output. |
| `--policy <json>` | Enforce editorial rules during changeset validation and apply. See the [example policy](docs/policy.example.json) and [policy reference](docs/mcp-reference.md#changeset-policy-file). |

Restart or reload your client after changing its configuration. A GEDCOM
path that does not exist yet starts the server on a new, empty tree written
there, so a new project can add its first person by changeset; under
`--read-only` a missing file is an error instead. If startup fails, check:

1. `gedfire --version` works in a new terminal.
2. The GEDCOM path is absolute, and its folder exists (the file itself must
   exist under `--read-only`).
3. The client's MCP log shows no startup error.
4. `command` names an absolute executable path if the client cannot find
   `gedfire` on its inherited `PATH`.

GedFire needs no API keys, credentials, or environment variables.

## The tools

The server binds to one GEDCOM and reloads it when the file changes on disk.
Every returned xref (a record ID such as `@I1@`) belongs to that document only; never reuse it against a
different file or provider.

Use the advertised MCP schemas for exact parameters and the
[MCP reference](docs/mcp-reference.md) for behavior and examples.
Every tool rejects missing required parameters and unrecognized parameters.
The error names the offending fields and lists the accepted ones.

### Tools for reading

These tools never change the GEDCOM. To identify a person, use `find_person`
for a hinted name lookup or `match_record` for a household, obituary, or other
multi-person record. `match_record` calls a match `single` only when lifespan,
place, or kin support it beyond the name; its score is not a probability or a
proof.

| Tool | Purpose |
|---|---|
| `get_document_stats` | Report person and family counts, GEDCOM version, and GedFire version. |
| `find_person` | Rank name matches with optional birth, death, parent, and marriage hints. |
| `get_record` | Fetch a person, family, or source with citations and optional source text; `handles` lists a code for each fact, citation and note for a changeset to name it by. |
| `get_records` | Fetch several records at once, optionally selecting fields. |
| `match_record` | Compare a multi-person record with tree families, survey same-name rivals, and report each candidate's contradictions and anchors. |
| `research_brief` | Summarize a person's facts, kin, gaps, notes, duplicates, and what the plausibility rules find in the person and their families; with `household`, price each relative's cards and the household's points. |
| `validate_document` | Check the whole document for GEDCOM 7 conformance. |
| `date_calc` | Normalize dual dates, add or subtract ages, or calculate elapsed time. |
| `describe_changeset_ops` | Return the changeset contract: envelope, structures, operations, and worked examples; `ops` picks some. |
| `describe_schemas` | Return the versioned JSON Schemas of the finding-file and changeset contracts, cards, and saved reports. |

### Tools for writing

These tools turn findings into reviewed changes; only `apply_changeset`
writes the GEDCOM. The work runs in four steps:

1. **Record findings.** A finding is what one source says: a verbatim
   extract, the source and locator, its source and information classes, the
   facts it claims, and their grades. Keep conflicting findings rather than
   merging them. A finding matched to a tree person carries an identity
   argument: anchors, the survey, and what excludes each rival, which
   `match_record` reports ready to copy. `draft_correlation` turns
   `match_record`'s result into a draft of that argument and the finding's
   bindings, with a to-do for each decision only you can make;
   `correlate_finding` writes the finished decision into the finding files,
   and later corrects a finding after review: its grades, values, source,
   single anchors, a misread span of its extract, a fact it should not hold,
   and the commentary of a fact, relation or cite, each with a reason. A
   finding an apply has consumed is closed to correction.
   `validate_finding` checks saved findings (`gedfire schema finding-file`)
   before drafting.
2. **Draft a changeset.** `draft_changeset` compiles findings into typed edits
   under the changeset contract (`gedfire schema changeset`, with
   `describe_changeset_ops` as its guide). It merges facts that agree, keeps
   their citations, and leaves disagreements as `open` decisions. A citation
   gives the source, page, grade and commentary; the finding's extract stays
   in the changeset's findings table for the reviewer and is not copied into
   the tree. A person's biography is given beside the findings as notes the
   author writes, each citing the findings that support it; a note can be
   placed after another, rewritten, or retracted by quoting the start of its
   text. Any paragraph the biography area prints is retracted the same way,
   wherever the file holds it. Media entries create, update and link media objects and mark an
   image as its person's portrait. With `outFolder` it writes one changeset per
   person in one call, setting aside a finding that is not ready and briefing
   each biography still owed; with `check: true` it also validates and checks
   each changeset and returns the hashes a review lock compares. When
   validation finds a defect, fix the finding and draft again.
3. **Package it for review.** Run `validate_changeset` and
   `check_plausibility`, both of which accept `after`, the changesets approved
   ahead of this one. Give `check_plausibility` the finding files as
   `findingPaths` too, so it compares each write with what its records state.
   (`draft_changeset` with `check: true` does both.) Then `draft_package`
   writes the reviewer's proposal from the exact changesets it hashes: each
   person's entry, the notes as the family page prints them, the claims, the
   identity argument, and every record once. Given the denied proposal as
   `replaces`, it writes a fix pass that shows only what changed. Given
   `after`, a case's earlier changesets, it checks and presents each changeset
   against the tree they will leave.
4. **Apply what review accepts.** `apply_changeset` validates and verifies the
   selected items again before writing. Its `plan` applies a list of approved
   changesets in order and writes the GEDCOM once, or nothing if one fails; its
   `findingPaths` mark each drafted finding of a changeset consumed, so it is
   not corrected or drafted again. A new citation page that repeats its source's author or title is refused. `gedfire generate` then publishes
   family pages showing every fact a changeset can write, with its citations.
   An image whose medium is `_PORTRAIT` shows on its person's card; every other
   media object prints in the biography section, a landscape image at its full
   width and a tall one narrower and centered.

Source and information classes cap a citation's grade; they do not prove a
claim. The [drafting reference](docs/mcp-reference.md#drafting-a-changeset)
covers QUAY ceilings, name corrections, and the full contract.

| Tool | Purpose |
|---|---|
| `draft_correlation` | Draft each finding's identity decision from `match_record`: bindings, anchors, exclusions and a coded to-do for what only the agent can decide. Writes only the draft edit. See [correlating findings](docs/mcp-reference.md#correlating-findings). |
| `correlate_finding` | Apply a finished correlation edit to finding files: verdict, argument, bindings and gaps, checked as `validate_finding` checks them before any file is written. Also corrects a finding after review. |
| `validate_finding` | Check finding files for shape, readiness, and xref bindings without drafting, with the evidence warnings a finding alone decides. With `write`, writes a new finding file under the id its record decides, only when valid; a [dead end](docs/mcp-reference.md#dead-ends) records a search that found nothing, and any other finding may record [the search that found its record](docs/mcp-reference.md#the-search-that-found-a-record). |
| `draft_changeset` | Compile findings, biography notes and media into cited changesets, one per person with `outFolder`, and report unresolved decisions; `check` validates each too. |
| `draft_package` | Write the reviewer's proposal from finished changesets, or a fix pass of a denied one, showing the search that found each record and listing the searches that found nothing apart. |
| `validate_changeset` | Preview selected edits, optionally after earlier changesets, and enforce policy. |
| `check_plausibility` | Report chronological and biological issues the edits would introduce, and check each write against the text and records it cites (pass `findingPaths`), optionally after earlier changesets. |
| `apply_changeset` | Validate, apply, and verify selected items, or a plan of several changesets, then write the GEDCOM; mark the applied findings consumed. |
| `import_gedcom` | Merge a GEDCOM or GEDZIP export into the GEDCOM, matching the people already there, adding only what is missing, reporting conflicts and copying its media into `media/`. A repeat import writes nothing. Copy the file to import into the GEDCOM's folder first: a GEDZIP, or the GEDCOM with its media beside it. See [importing a tree](docs/mcp-reference.md#importing-a-tree). |
| `strip_finding_quotations` | Draft the one-time removal of the record text earlier drafts quoted in citations, with a report of every citation stripped or left alone. |
| `strip_page_paths` | Draft the removal of local paths the policy bans (such as a cache path) from citation pages, with a report of every page rewritten or left alone. |

### Tools for keeping score

An AI agent making genealogical discoveries works better when it can measure
its progress and knows that some work is worth more than other work. Points
give it both: finding a missing parent is worth more than tidying a date, and
a hard, early, or overseas line is worth more than an easy one. With that
scale the agent can choose which task to take on next, and it can tell
progress from effort, noticing when a session has added little to the tree.

A research card is one unit of work on one person in the tree, with the points
it pays. Each card names a gap and the person it belongs to:

| Card | The work it asks for |
|---|---|
| New parent | Find a parent the tree does not record. |
| New spouse | Find a spouse for a person with none recorded. |
| New child | Find a child of a couple with none recorded. |
| Enrich person | Make a birth, marriage, or death date or place exact, or cite it. |
| Biography | Add cited facts beyond birth, marriage, and death, or cited biographical prose. Repeatable; dealt only for men, but pays for anyone. |

A card pays its points plus a difficulty bonus for how hard the person is to
research, judged from the era and place of their records and, for a new
relative, how exact the person's birth is. An Enrich person card pays its points for each listed gap a changeset
fills, with the bonus added once; a Biography card pays at most once per person
per changeset. `select_targets` deals cards for a few people at a time, and
`validate_changeset` with `cards` shows which cards a changeset closes and what
they earn.

These tools deal research cards and tally the points a changeset earns.

| Tool | Purpose |
|---|---|
| `select_targets` | Draw people with research gaps for given surnames, or score named people, and return every card that pays for each. |
| `validate_changeset` | With `cards`, preview which cards the selected edits close and the points they earn, priced as `select_targets` dealt them. |
| `price_cards` | Without a changeset, report which cards a surname study's scope withholds, with the reason `validate_changeset` gives. |

## Safety and review

### What GedFire enforces

- Dry-run and apply use the same validation. If an operation fails validation,
  GedFire writes nothing.
- Apply takes a machine-wide write lock on the GEDCOM from the initial read
  through the write, so competing GedFire writers run one at a time and each
  builds on the one before it. The new file is written to a temporary copy
  and swapped in whole, so an interrupted write leaves the GEDCOM exactly as
  it was. A writer that cannot get the lock fails and writes nothing. The
  lock leaves no file behind.
- Before creating a person, validation rejects high-confidence duplicates
  among existing and planned people. Ambiguous candidates do not block creation.
- A new parent, spouse, or child is refused when the person it attaches to
  already has a parent in that role, or a spouse or child of an agreeing name,
  unless the relation lists that relative in `notDuplicateOf`.
- Before writing, GedFire checks a byte-stable reparse/format round trip,
  pointer resolution, and expected record-count changes.
- `--read-only` refuses apply calls, and imports other than a dry run, even if
  the client approves them.
- A draft, report, index, or archive is never written over the GEDCOM itself.
  An output path that names it is refused, with or without `--read-only`.
- Every file a tool reads or writes (findings, changesets, drafts, reports,
  import sources) must lie inside the GEDCOM's folder or one of its
  subfolders, so keep the GEDCOM at the root of your project folder. Network
  paths, links that lead out of the folder, and report or draft paths that
  are not `.json` files are refused. An import copies media only from the
  imported file's own folder or GEDZIP archive.
- A configured policy can reject a changeset at both preview and apply.

Keep backups or version history. Structural validation cannot catch every
genealogical mistake.

### What you and your client control

**GedFire does not authenticate reviewer approval.** `apply_changeset` accepts
the caller's selected items; it does not verify that a human or independent
reviewer approved them. A proposal supports consent but does not enforce it.

Use your MCP client's tool permissions to control apply access. For a hard
GEDCOM write block, keep `--read-only`. Remove it only when you intend to allow
writes. Decide explicitly whether a human must approve each change or whether
you authorize an automated review workflow. GedFire does not require a human
gate; an independent model can review every item.

Validation checks the edits, not the truth of the evidence. Review quotations,
identity arguments, source independence, and unresolved conflicts yourself or
through a reviewer you trust.

### Privacy

GedFire makes no network requests and sends no telemetry. Your chosen client
may send tool results to a model provider; local processing does not make the
whole conversation local.

MCP tools work on the whole GEDCOM, living people included, with three
exceptions. A `select_targets` surname draw skips anyone born within the last
100 years; naming a person by xref, or asking for a `research_brief`, is not
limited that way. A New child card is never dealt, in a draw or to a named
person, for a family with a spouse born within the last 40 years. And the
family pages `gedfire generate` writes mask living people.
There,
individuals with `RESN CONFIDENTIAL` or `RESN PRIVACY`, plus plausibly living
people (no death-class fact and a birth within the last 100 years), become
`Living <Surname>` placeholders without dates, places, notes, or media, and
the facts of their families are withheld.

The filter uses recorded facts, not verified living status. Placeholders still
reveal surnames. Without a birth year or explicit restriction, the age
heuristic does not mask a person. Inspect your data and your client's privacy
settings before sharing results.

## Installation

### Install with one line

The install scripts need no .NET. Each downloads the latest self-contained
release from [GitHub Releases](https://github.com/morrillonline/GedFire/releases),
installs `gedfire` for the current user, and puts it on your `PATH`.

On Windows, in PowerShell:

```powershell
irm https://raw.githubusercontent.com/morrillonline/GedFire/main/install.ps1 | iex
```

On Linux (x64) or macOS:

```sh
curl -fsSL https://raw.githubusercontent.com/morrillonline/GedFire/main/install.sh | sh
```

| | Windows | Linux and macOS |
|---|---|---|
| Installed to | `%LOCALAPPDATA%\Programs\GedFire\gedfire.exe` | `~/.local/bin/gedfire` |
| `PATH` | Added to your user `PATH` | Added to your shell profile when it is missing |

Open a new terminal, then run `gedfire --version`. To update, run the same
line again; a running MCP server keeps the previous version until it restarts.
To uninstall, delete the installed file.

Set these environment variables first to change what the line does
(`$env:NAME = 'value'` in PowerShell, `export NAME=value` in a shell):

- `GEDFIRE_VERSION` installs one release, such as `4.2.13`, instead of the latest.
- `GEDFIRE_INSTALL_DIR` installs to another folder.
- `GEDFIRE_NO_MODIFY_PATH=1` leaves your `PATH` alone.

### Install as a .NET tool

Requires the .NET 10 SDK:

```powershell
dotnet tool install --global GedFire
gedfire --version
```

To update: `dotnet tool update --global GedFire`.

### Download a release

The scripts install the same archives you can download yourself. Download your
platform's archive from
[GitHub Releases](https://github.com/morrillonline/GedFire/releases) and
extract it. These self-contained binaries do not require a separate .NET install.

On Windows, run `.\GedFire.exe help`. On Linux or macOS, run `./GedFire help`.
To use a release with an MCP client, set `command` to the full path of the
extracted `GedFire` executable.

## The command line

The CLI uses the same engine as the MCP server.

| Command | Purpose |
|---|---|
| `create` | Create a seeded GEDCOM 7 document. |
| `upgrade` / `downgrade` | Convert between GEDCOM 5.5 and 7. |
| `validate` | Check GEDCOM 7 conformance. |
| `apply` | Preview or apply selected changeset items; use `--dry-run` to preview. |
| `cleanup strip-finding-quotations` | Draft a changeset removing the quoted text findings put into citations, and report what it strips and leaves alone. |
| `cleanup strip-page-paths` | Draft a changeset removing the local paths a policy bans from citation pages, and report what it rewrites and leaves alone. |
| `generate` | Generate static family pages, copying referenced media from the GEDCOM's folder; `--template` sets the page template. |
| `export-index` | Export a JSON person-name index. |
| `select-targets` | Draw `--count` people with research gaps among those who bear, or married someone who bears, one of `--surnames`, and write every card that pays for each to `--output`; `--study-surnames` limits the cards to a surname study's scope. |
| `date-calc` | Normalize dual dates or calculate dates and ages. |
| `find-person` / `get-record` / `get-document-stats` | Run one lookup and print JSON without starting a server. |
| `schema` | Print a versioned JSON Schema of a GedFire file contract (`finding`, `finding-file`, `record`, `argument`, `changeset`, `cards`, `changeset-report`, `draft-report`). |
| `pack` / `unpack` | Create or extract a GEDZIP archive. `pack` bundles only media under `--media-dir`; a `FILE` path outside it stops the pack. |
| `mcp` | Start the local-only stdio MCP server; no HTTP or remote transport. |
| `tools list` / `tools describe` / `tools call` | Discover or invoke any MCP tool directly using the same JSON schemas and handlers. |

Run `gedfire help` for command syntax. See the [MCP reference](docs/mcp-reference.md)
for changeset semantics and date-arithmetic examples.

### Use tools from scripts

Every MCP tool is also available as a one-shot command, without a server or AI client:

```text
gedfire tools list
gedfire tools describe find_person
gedfire tools call find_person --input family.ged --args request.json --out result.json
```

The arguments file contains exactly the MCP tool's arguments object, for example:

```json
{"query":"Mara Example","maxResults":8}
```

Use `--args -` to read JSON from stdin, or omit `--args` for `{}`. Input JSON is
read as UTF-8, whatever the console's code page. Results are
JSON on stdout unless `--out` names a new file (`--overwrite` replaces one); existing output files are
refused. Diagnostics go to stderr. The exit code is 0 on success and 1 on
errors or failed validation/plausibility checks.

`--policy` and `--read-only` work as they do on `mcp`.
Discovery needs no GEDCOM. Calls to `date_calc`, `describe_changeset_ops` and
`describe_schemas` need no `--input`. Without `--input`, `validate_finding`
checks every rule that needs no document. See the
[script interface](docs/mcp-reference.md#command-line-tool-interface) for output details.

## Building from source

Requires the .NET 10 SDK:

```powershell
git clone https://github.com/morrillonline/GedFire.git
cd GedFire
dotnet build --nologo
dotnet test --nologo
.\GedFire\bin\Debug\net10.0\GedFire.exe help
```

The solution contains `GedCore` (engine), `GedFire` (CLI, MCP server, and site
generator), and `GedCore.Tests`.

Versions follow `VersionMajor.VersionMinor.BuildNumber`.
[`Directory.Build.props`](Directory.Build.props) defines major/minor
(currently `4.2`). Local builds default to build number `1`; CI supplies its
workflow run number, and release builds use the final segment of a
`v<major>.<minor>.<build>` tag. Set `-p:BuildNumber=<build>` on `dotnet build`,
`test`, or `publish` to reproduce a build number locally.

## Standards and contributing

GedFire independently implements
[FamilySearch GEDCOM 7](https://gedcom.io/). It has no affiliation with or
endorsement from FamilySearch or The Church of Jesus Christ of Latter-day Saints.
See the [official specification repository](https://github.com/FamilySearch/GEDCOM)
and [registries](https://github.com/FamilySearch/GEDCOM-registries) for standards
and extensions.

Bug reports, pull requests, and synthetic edge-case fixtures are welcome.
Never include private family data in an issue, fixture, or pull request.
Run `dotnet test --nologo` before opening a PR.

## License

[MIT](LICENSE).
