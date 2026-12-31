# MCP reference

This reference explains GedFire's tool behavior and changeset semantics.
Start with the [README](../README.md) for installation, client configuration,
and the safety model. Use the MCP schemas for exact parameter names and types;
call `describe_changeset_ops` for the operation dialect.

All xrefs belong to the server's bound GEDCOM. Never carry them into another
document. Only `apply_changeset` and `import_gedcom` modify that GEDCOM. Draft
and report tools can write separate files, `validate_finding` can write a new
finding file, and `correlate_finding` rewrites
finding files, including when the server uses `--read-only`.

Every file a tool reads or writes must lie inside the GEDCOM's folder or one
of its subfolders, and no tool writes over the GEDCOM. A path outside the
folder, a network, device or `file:` path, or a link that leads out of the
folder is refused with an error naming the argument. A caller-named report or
draft file must be a `.json` file. Keep the GEDCOM at the root of the project
folder, with findings, changesets and drafts beneath it.

## Connection mode

GedFire supports local MCP mode only, over stdio. The MCP client launches
`gedfire mcp` as a local child process and communicates through its standard
input/output. Select the client's local/stdio server type and provide a
command and arguments, not a URL. GedFire does not expose an HTTP, Streamable
HTTP or SSE transport and does not listen on a network port. The client may
still use a cloud-hosted AI model; local mode describes the MCP transport.

When the `--input` file does not exist, `gedfire mcp` writes an empty GEDCOM 7
tree there (a header and a trailer, no person) and serves it, so the server
starts before the tree's first person is added. A changeset adds that person
with `createOrUpdatePerson`, and `import_gedcom` can merge a file into the
empty tree. Under `--read-only` a missing file is still an error, and nothing
is written.

Without `--input`, `gedfire mcp` serves `master.ged` in the folder that the
`CLAUDE_PROJECT_DIR` environment variable names, as if started with
`--input <CLAUDE_PROJECT_DIR>/master.ged`; Claude Code sets that variable for
the servers it launches. The variable must be an absolute path to an existing
folder. When it is not set, the server exits with its usage; the working folder
is never a default. `--input`, when given, wins over the variable.

## Command-line tool interface

All MCP tools can also run as one-shot CLI calls. The names, input/output
schemas, argument validation, handlers and document safety checks are shared:

```text
gedfire tools list
gedfire tools describe match_record
gedfire tools call match_record --input family.ged --args request.json --out result.json
```

`list` returns a JSON object with a `tools` array containing MCP tool metadata,
including each tool's title, input/output schemas and behavior annotations. `describe` returns
one tool's metadata. Neither opens a GEDCOM file.

`call` accepts the tool's unchanged MCP arguments object from `--args <file>`
or stdin with `--args -`; omitting `--args` supplies `{}`. Either way the JSON
is read as UTF-8, whatever the console's code page. All tools require
`--input` except `date_calc`, `describe_changeset_ops`, `describe_schemas` and
`validate_finding`, which without `--input` checks every rule that needs no document. Tool names and JSON
field names are case-sensitive. Relative paths, including paths inside the
arguments object, resolve against the process's working directory, and must
then lie inside the folder of `--input`.

`--policy <file>` and `--read-only` use the same policy and apply gate as the
MCP server. Read-only does not prevent
separate draft, proposal or report files. No resident MCP server, protocol
handshake or network connection is needed.

Successful invocations return the MCP `structuredContent` payload as JSON,
without the protocol envelope or duplicate text fallback. Tool errors return
the MCP error result with `isError` and `content`. JSON goes to stdout, or to
a UTF-8 file without a BOM when `--out <file>` is supplied; `--out -` explicitly
selects stdout. Existing output files are refused before the tool executes.
CLI setup, argument-file or file-access failures may produce no JSON result.
Diagnostics go to stderr.

Exit code 0 means success. Exit code 1 means a CLI/tool error or a result with
`success: false` or `passed: false`; failed-check results remain available as
JSON. Warnings alone do not change the exit code unless the tool's own options
make them fail the check.

CLI `--out` saves the returned result, not the changeset or proposal itself.
Tool arguments such as `outPath`, `reportPath`, `overwrite` and `verbose` retain
their MCP meanings. For example, when a tool writes a report and returns a
digest, CLI `--out` receives that digest; request `verbose: true` when the tool
supports it to return the complete result too.

## Lookups

### Document overview

`get_document_stats` takes no arguments. It returns `personCount` and
`familyCount`, the document's declared `gedVersion` (null when the header
declares none), and `gedFireVersion`, the running tool's own version. Call it
to confirm the server is bound to the file you expect.

### Hinted lookups

Call `find_person` with a name and optional structured hints:

```json
{
  "query": "Frederick Ash",
  "hints": {
    "birth": { "year": 1841, "place": "New Hampshire" },
    "parents": { "father": "Wyman Ash" },
    "spouse": {
      "name": "Sarah Whitfield",
      "marriage": { "year": 1865, "place": "Maine" }
    }
  },
  "maxResults": 20
}
```

- Each supplied hint object needs at least one fact. Birth and death places
  describe those events, not census or unclassified locations.
- Parent names need a known father or mother role. All spouse hints describe
  one marriage; the matcher never combines different marriages.
- `sex` (`M` or `F`) lowers the rank of a differing recorded sex. Missing sex
  neither helps nor penalizes a candidate. Neither case removes a candidate.
- Hints rank people the name query recalls. Missing candidate data incurs no
  penalty. `Unknown` name parts do not require a literal match to that word.
- `maxResults` accepts 1-20, default 8. It changes the returned list length,
  not recall, ranking, or the confidence decision.

Results carry `matchType`, `confidentMatchXref`, `confidentMatchScore`, `person`,
`candidates`, `suggestions`, `totalMatches`, and `truncated`. Candidates and
suggestions include `matchScore`. Scores are not statistical probabilities.
Use `matchType` and `confidentMatchXref` to inspect whether the tool resolved
one person. `single` requires a `matchScore` of at least 90, including when
only one candidate is recalled. With multiple candidates, the leader must
also score at least 10 points above the runner-up. Otherwise the result is
`candidates`, with the recalled matches retained and `confidentMatchXref`,
`confidentMatchScore`, and `person` all null. Classification uses the full
recall set before `maxResults` is applied.

When the query or candidate has an unknown surname, `matchScore` is capped at
89 unless a birth, death, or marriage year/place hint agrees with recorded
data. Names and sex alone cannot produce `single`; missing event data and
disagreeing event hints do not lift the cap.

### Records

`get_record` returns a person, family, or source. Citations include the source
xref, page, quoted `dataText`, `quay`, and the author's `commentary`; a
citation of `kind` `commentary` cites no source. `includeSources` adds the cited
source text. A source lookup includes `citedBy`: every structure in the file
that cites it, with its record, field and GEDCOM `tag`.

A person's and a family's `otherEvents` hold every fact and attribute with no
field of its own (baptism, burial, occupation, `NCHI`, divorce, ...), with its
`value` and `details` when it has them. A burial without a death also supplies
`approximateDeath`; `death` stays null. A person's later names are in
`otherNames`, and the citations on the person record itself in `citations`.
Families carry their own `citations` and `notes`.

A person has one name, one birth, one death and one parent family. When the
file holds several, the first, which GEDCOM calls the preferred one, is the one
used; later names, births and deaths are listed but not acted on. `sex` is `M`, `F` or `X` as recorded; `X`
means not only male or only female. A recorded `U` (cannot be determined) is
reported as null. Matching against a record that says male or female treats
both `X` and `U` as no evidence.

For a family, `register: true` also writes the family's *Register*-style
sketch, the document its page prints with **Print Document**, without
generating the site. The same writer makes it, so the two never differ. It is
one self-contained HTML5 file: the sketch with its endnotes and styles shown on
screen, titled with the family's description, with no script, print buttons, or
outside style sheet, font or image; a link to another family's page keeps only
its text. It goes to
`<system temp folder>/gedfire/register/<GEDCOM name>-<family xref without @>.html`,
replacing an earlier one, and the result adds `registerWrittenTo`, its full
path; the record itself is returned as without `register`. `registerPath`
writes it instead to an `.html` file inside the tree's folder whose folder
exists, refusing an existing file unless `overwrite` is true.
`registerSubject`, the husband's or wife's xref, names whose sketch it is; by
default it is the person the family's page is about, the husband, else the wife.
A person or source xref is refused, as is a `registerSubject` who is not a
spouse in the family. The GEDCOM is never changed, so it works on a
`--read-only` server.

With `handles: true`, a person or family also lists `handles`: a code and a
description for each fact, citation and note it holds. A changeset op gives
the code as `at` in place of `record` and the fields that pick the item:

```json
{ "op": "createOrUpdateVital", "at": "@I2@:7c1e09ab", "value": "weaver" }
```

`createOrUpdateVital`, `deleteVital`, `createOrUpdateCitation`,
`deleteCitation`, `deleteCitationText`, `deleteCitationPagePart`,
`createOrUpdateNote` and `deleteNote` take `at`. A handle is computed from the
item, so nothing is stored in the GEDCOM. A fact's handle covers its value,
date and place, not its citations; a citation's covers its source, page and
`quay`; a note's covers its text. Once those change, the old handle is refused
and the refusal lists what the record holds now. Every handle is looked up in
the file before any op runs, so an op that follows one which changed the same
item must name it by its new values. A `createOrUpdateCitation` given a
citation's handle takes one citation, which updates that one; a different
source or page is refused. Identical items share a handle, and an op that
would have to choose between them is refused. An ambiguous or unmatched
selector is refused with the handles to choose from.

`validate_changeset`, `apply_changeset`, `draft_package` and `gedfire apply`
report a changeset's faults in one refusal: stale handles, bad fields, and
what running the other ops against the tree finds, such as an unknown source.
An op with a bad handle or field is not run, and the refusal names it. A later
op that depends on one left out can report a fault that goes away once it is
fixed. A fault outside any op, such as an unknown envelope field, stops the
check before the tree is read.

`get_records` accepts up to 500 xrefs and preserves request order. With
`includeSources`, it returns one top-level `sources` array. `fields` selects
fields while retaining `recordType` and `xref`. An unknown field is an error;
a missing xref yields a `not_found` record in its slot.

## Correlation and research targets

### Whole-record matching

`match_record` compares a household, obituary, probate, or other multi-person
record against tree family subgraphs. Supply:

- `persons`: roles, names, sex, birth year or age, and birth place. Each
  person can also carry `deathYear`, `deceased`, `minAge` and `maidenName`.
  `deceased: true` says the record shows the person dead at the event's
  date, as an inventory, administration, gravestone or obituary does; a
  `deathYear` says so too. `minAge` is the youngest the person can be at the
  event, as the caller reads the record (21 for a grantor, 14 for a
  witness); give `age` or `minAge`, not both. GedFire keeps and checks
  `maidenName` but does not score it. A person can also carry `xref`, the
  tree person the record is already bound to. That person is reported as
  `single` on the xref with `bound: true`. Its same-name survey still lists
  the others. The binding also anchors the kin scoring of the record's other
  people, whatever spelling the record uses. An xref that is not a person is
  refused. A person the record relates to a bound person resolves to that
  person's one tree relative of the stated kind (spouse, child, parent or
  sibling) whose given name agrees, also as `single`, with `anchoredBy`
  naming the bound person. The surname is not compared, so a wife recorded
  under her married name still resolves. With no such relative, or several,
  the person is matched as usual.
- `relationships`: person-index pairs using `spouse-of`, `child-of`,
  `parent-of`, or `sibling-of`.
- `event`: the record's date, a GEDCOM 7 date with a year, and place.
- Or `findingPath` instead of the three above: a finding file whose `record`
  slot holds them. The file must be a valid finding file. The result matches
  the same record given inline.
- Optional `focus`: the person whose result you want.
- Optional `maxCandidates` (1-20, default 5): candidates returned per person;
  `candidatesOmitted` counts the rest.
- Optional `compact: true`: candidates become `{xref, name, lifespan, score,
  matchedKin, contradictions, anchors, givenName}` and survey rows `{xref,
  name, reason, contradictions, givenName, kinOfMatch, yearsFromEvent,
  lifespan}`.

The verdict, confident match, `runnerUpXref`/`runnerUpScore`,
`potentialNewPerson`, and `possibleDuplicates` are decided before the cap, and
the survey is never capped.

Results rank candidates by name, lifespan, kin overlap, and place. Each
person's `sameNameSurvey` lists the same-name candidates considered and the
reason each non-leader lost: incompatible dates, wrong spouse, impossible age,
or a lower score. A death before the event excludes no one when the record
shows the person deceased. The verdict is `single`, `weak`, `candidates`, or `none`:

- `single`: a lone viable candidate, or a composite score of at least 90 and
  a lead of at least 10 points, that something besides the name supports: a
  `lifespan`, `place` or `kinOverlap` subscore above 0. A bound or anchored
  person is also `single`.
- `weak`: such a lead with nothing but the name behind it, or a candidate the
  tree does not hold as the stated relative of a bound or anchored person.
  `confidentMatchXref` is null and the candidates are listed as usual.
- `candidates`: several candidates and no decisive lead.
- `none`: no viable candidate, or none whose `name` subscore reaches 70.

A blank or Unknown given name (`____`, `Unknown`, or empty) on either side
adds nothing to the name score: the surname is scored alone and capped at 60,
below the name floor, so a surname alone never makes a match. When the record
relates the person to a bound or anchored person, each candidate who is not
that person's relative of the stated kind in the tree carries a survey
reason such as `not the father of @I1@ (Hetty Dunmore) in the tree`, even as
the leader, and is never `single`.

A person matching nobody receives `potentialNewPerson` and any near-miss
`possibleDuplicates`, not a forced match. The same inputs yield the same
result. The survey covers candidates the matcher considers, not every
historical person who might bear that name.

Every candidate and survey row carries `contradictions`: each fact of the tree
person's record that conflicts with what the record states, as `{field,
record, tree}`, at most one per field and in this order. A field is compared
only when the record and the tree both hold it.

| `field` | Reported when | `record` / `tree` |
|---|---|---|
| `sex` | the stated and recorded sex differ | `M` or `F` |
| `birthYear` | the stated birth year (or, from `age`, the event's years less the age) and the tree's `BIRT` years are more than 2 years apart | year ranges |
| `deathYear` | the tree's death (`DEAT`, else `BURI`) ends before the event begins; never for a deceased record person | the event's and the death's year ranges |
| `eventYear` | the tree's birth begins after the event ends, or more than 120 years before it | the event's and the birth's year ranges |
| `birthPlace` | neither the stated nor the tree's birth place contains the other | the two places |
| `spouse`, `parent` | the candidate has a recorded spouse (parents), and none is in its `matchedKin` for the first stated spouse (parent) | the stated name; every recorded spouse (parent, father first), joined with `; ` |
| `recordPerson` | another person of the same record is bound or `single` on this tree person; the first in record order is named | that person's name, then its role in brackets (`Ezra Marlow (son)`); the display name |
| `recordDeathYear` | the stated `deathYear` and the tree's death are more than 2 years apart | the stated year; the death's year range |
| `aliveAfter` | the record person is deceased, no `recordDeathYear` is reported, and the tree's fact below begins more than a year after the last year the person can have died (the `deathYear`, else the event's latest year). A tree death the record's `deathYear` can be compared with is compared by `recordDeathYear` alone | that year; the fact's tag and year range: the dated death (`DEAT 1788`), else whichever of the person's own events (not `BURI`, `CREM`, `PROB` or attributes such as `RESI`), marriages (`MARR 1728`) and children's births (`child BIRT 1829`) begins latest, the earlier listed winning a tie |
| `minAge` | no `eventYear` is reported, and the event's latest year less the tree birth's earliest is below the stated `minAge` | the `minAge`; the birth's year range |
| `estimatedBirth` | the tree has no dated birth, and the birth estimated from the family's dates begins after the event ends or ends more than 120 years before it begins | the event's year range; the estimate and the word `estimated` (`1753-1810 estimated`) |

A year range is written `1850`, `1849-1851`, or with an open end, `-1850` or
`1850-`; `BEF 1850` ends in 1850 and `AFT 1850` begins in it. A record of a
dead person, such as an estate inventory or an obituary, says so with
`deceased` or `deathYear`, and its decedent's death before the event is then
no contradiction. The caller decides what a contradiction means.

The estimated birth is the years every one of these allows, an open end
staying open: a child's birth, or the earliest marriage, 13 to 70 years
later; the death (`DEAT`, else `BURI`) at most 120 years later; a parent's
birth 13 to 70 years earlier; a spouse's birth within 40 years. With no such
date, or dates that share no year, there is no estimate.

Every candidate and survey row also carries `givenName`: `same` when the tree
person's first given name and the record person's are equal once case and
punctuation are folded, one is an initial or a shortened prefix of the other,
or they are documented nicknames of one another; `near` otherwise. Survey rows
also carry:

- `kinOfMatch`: the row's relationship to the record person's chosen match
  (bound, or `single`), read from the shortest chain of parent and child links:
  `parent`, `child`, `sibling`, `grandparent`, `grandchild`, `uncle or aunt`,
  `nephew or niece` or `first cousin`. Null with no chosen match, for the
  match itself, and for a shortest chain of any other shape or length.
- `yearsFromEvent`: for a row with a `deathYear` or `eventYear`
  contradiction, the years between its two year ranges, the earliest year of
  the later less the latest year of the earlier; the smaller when it has both.
  Null otherwise, or when an end that would measure it is open.
- `lifespan`: birth-death years, `?` for an unknown end.

Every candidate also carries `anchors`, `{class, text}`, read only from its
`matchedKin` and who each record person was matched to (bound, or `single`):
`A1` for each stated relative matched to the very tree relative the candidate
has, then one `A2` when there are two or more, then `A3` for each stated
spouse who agrees in name with the candidate's spouse but was matched to no
one. `match_record` never reports `A4`: name, place and date alone are what
the score measures. With `focus`, the other record persons are still matched
to decide the anchors. Both fields can be copied into a finding's argument
unchanged.

### Correlating findings

Correlation decides whom a finding's record is about. Two tools split the
work: `draft_correlation` drafts what `match_record` can decide, and
`correlate_finding` writes what the agent decides. Both speak the
`correlation` schema: `{"entries": [...]}`, one entry per finding, by its
`id`.

A finding's new people are linked to the record persons they stand for by
`record.persons[].placeholder`. Without that link, `draft_correlation` cannot
judge the placeholder and reports it as unlinked.

**`draft_correlation`** takes `findingPaths`, and optionally
`contextFindingPaths` (other open findings, read only to compare dates and new
people), `studySurnames`, `surveyYears` and `maxCandidates` (default 20). It
writes the edit to `outPath` (refused when the file exists, unless
`overwrite`). It never writes a finding or the GEDCOM, so it runs under
`--read-only`. A finding that already has a `verdict`, or is a
[dead end](#dead-ends), is skipped and listed.
For each other finding it runs `match_record` on the record and drafts:

- **Bindings.** Each new person is bound to its record person's confident
  match when the verdict is `single` and that tree person is not yet bound in
  the finding. Otherwise it is bound to the target's `matchedKin` entry for
  that record person. Each binding is a `confirm-binding` to-do.
- **The argument.** The focus is the record person `match_record` names the
  target for, confidently or else as a ranked candidate, the subject first.
  The draft copies the target candidate's `anchors` unchanged. A *rival* is a
  ranked candidate other than the target who bears the record's given name or
  scores at least the runner-up's score. A rival with a contradiction is
  excluded by its first contradiction. An uncontradicted rival at or above the
  runner-up's score is excluded by a different given name (`givenName:
  "near"`), or becomes an `unexcluded-rival` to-do. With `surveyYears`, each
  same-name survey row with a contradiction that is the match's kin or within
  that many years of the event is excluded too. `identity` is one sentence
  from the survey. `verdict: "match"` is proposed when a focus exists.
- **To-dos**, each `{code, message}`: `unlinked-placeholder`,
  `unbound-placeholder`, `out-of-scope-parent` (a parent of a subject outside
  `studySurnames`, proposed for `drop`), `no-anchor`, `verdict-not-single`,
  `no-focus`, `survey-leader`, `open-gap` (a `draftGaps` entry the draft does
  not settle), `tree-conflict` (a target `BIRT` or `DEAT` date or place that
  disagrees with the tree), `married-name` (a woman named by her husband's
  surname on a record not of a birth or marriage), `finding-conflict` (two
  findings giving one record different dates for one vital fact) and
  `same-person`.
- **One new person under two names.** Declarations across the findings are
  likely one person when their sex does not differ, their surnames are equal
  or one edit apart (both at least four letters), and their first given names
  are equal or one is the other's initial. Each group is proposed as a
  `rename` and a `people` name onto the fullest name. A group in which one
  finding declares two members is listed as ambiguous, with no proposal, and
  a member in a context finding is listed for the caller.

Dates conflict when their years, months or days differ; an `ABT`, `CAL` or
`EST` date only when it is more than two years off; a range or bound never.
Places agree when one's comma-separated parts are an in-order subsequence of
the other's.

Every entry in the file is marked `"draft": true`. The response is a digest:
each entry's proposed verdict, its bindings and exclusions counted, and its
to-dos counted by code, then the skipped findings and the name groups.

**`correlate_finding`** applies a finished edit, given inline as `edits` or
as the file `editsPath`, to the files in `findingPaths` named `<id>.json`. A
file no entry names is left alone. It runs in three stages, and a fault at any
stage refuses the whole call and writes nothing:

1. **The edit is checked** before any finding is read. An unknown key, a
   malformed value, or an entry still marked `draft: true` is a fault, named
   by its path. Facts and relations are held to the finding's own shapes. An
   `unmatched` entry takes only `id`, `verdict` and `reason`. So is an entry
   for a finding named in `locked`.
2. **Each entry is applied** in this order: `source`, `extract`, `search`
   (the [search that found the record](#the-search-that-found-a-record), set
   in place of any the finding holds; it needs `reason`), `factEdits`
   (keyed by the `draft.facts` index as the file holds it; `null` removes a
   field), `facts`,
   `target`, `bind`, `rename`, `drop`, `people`, `relations`,
   `notDuplicateOf`, the gaps, then `argument` (or `argumentEdits`) and
   `verdict`. A `bind`
   rewrites the placeholder everywhere in the draft, and a bound person no
   relation names joins `existingPeople`. A `drop` removes the person's
   declaration, facts and relations, and any new family left with no
   relation, with its facts. A fact or relation the draft holds is not added
   twice; a relation for a held link adds its new `cites` and replaces its
   `commentary`. Naming a placeholder, fact index or gap the finding does not
   hold is a fault. So is a finding that already has a `verdict`, unless
   `force` is true. On such a finding, a placeholder or gap an earlier run
   removed counts as applied, so the same edit applied again writes
   byte-identical files. The exception is an entry with both `factEdits` and
   `drop`: it is refused, because the earlier drop may have moved the indexes.
3. **Each edited finding is checked** as `validate_finding` checks it against
   the document, with the findings it cites. With a policy file, each
   `commentary` the edit writes is held to its banned phrases and patterns.
   A finding `validate_finding` reports `valid: false` is a fault. One it
   reports valid is written, whatever its warnings, so a finding that already
   has a warning can take an unrelated correction.

The gaps are recomputed after the edit. A gap that names, as a whole xref, a
placeholder the edit bound, dropped or linked by a relation is closed.
`settleGaps` close, and `openGaps` open. A record person whose `placeholder`
was bound takes the tree xref as its `xref`. Two kinds of gap are recomputed
from the tree on every run:

- `citeOnly:` a `citeOnly` fact the tree does not hold at its date and place,
  naming the tree's more specific date when it holds one.
- `lead:` a QUAY 0 fact that is not `citeOnly`, `withdraw` or
  `commentaryOnly`, unless the tree holds an event of its tag whose date
  covers it (the same date, or a less exact form of it) and whose place covers
  it (its parts in order, the country ignored). A lead on a placeholder is
  always a gap.

An `unmatched` entry sets the verdict and removes the argument;
`draft_changeset` then drafts nothing from that file. The findings are written
all or none, and `meta` is written back byte for byte. `correlate_finding`
writes finding files, never the GEDCOM, so it runs under `--read-only`.
`dryRun` runs every stage and writes nothing.

The result gives each finding's `verdict`, the gaps still open, its
`warnings` (`{code, severity, message}`, as `validate_finding` returns them)
and its `notes` (the `Info` warnings, each as its code and message).
It also lists a check for each match whose `argument.cautions` is non-empty
while its draft carries no commentary, since the family page would print a
disputed value with no word about the other reading. `reportPath`,
`overwrite` and `verbose` behave as on the other tools; without `verbose` the
response leaves out the per-finding list.

#### Correcting a finding after review

Review often sends a finding back: a fact is graded above what its record
supports, a date is misread, or the identity argument needs an anchor. The
same entry corrects it, applied with `force: true`:

- **`factEdits`** also sets a fact's `quay`, `class`, `information`,
  `excerpt`, `date`, `place`, `value` and `record` (by its index as read;
  `null` removes a field, but never `record`). `null` in place of a fact's
  changes removes the fact itself, after the other edits by index; on a
  finding already correlated it is refused beside a `drop`, which may have
  moved the indexes. A fact is removed by its index, so such an edit is not
  applied twice.
- **`relationEdits`** sets a relation's `commentary` by its index in
  `draft.relations` as read (`null` removes it). A fact or relation edit also
  takes `cites`, which maps a cite's index as read to `{commentary}`, so
  `{"relationEdits": {"0": {"cites": {"0": {"commentary": "…"}}}}}` sets the
  commentary of the first cite of the first relation.
- **`source`** corrects `draft.source`: `class`, `information`, `locator`,
  `accessed`, `itemUrl`, `itemTitle`, `name` and `ref`. `null` removes `locator`,
  `accessed`, `itemUrl`, `itemTitle` or `ref`.
- **`extractEdits`**, a list of `{replace, with}`, replaces a misread or
  unread span with the image's reading, in order, such as
  `{"replace": "[?] dwelling", "with": "my dwelling"}`. Each `replace` must
  occur in the extract exactly once, and the entry must give its `reason`.
  Applied again, a span already replaced counts as applied. The result gives
  the finding's `extract`, `{before, after}`, whenever the edit changed it.
- **`extract`** corrects the extract only by adding text. The new extract
  must hold each part of the old one, the runs between ellipses (`…`), word
  for word, so a correction never drops evidence. It is applied after
  `extractEdits`.
- **`argumentEdits`** changes single parts of the argument the finding holds,
  in place of restating it in `argument` (never both): `anchors` and
  `exclusions` map an index as read to a replacement, or to `null` to remove
  it; `addAnchors` and `addExclusions` add entries, not twice; `identity`,
  `cautions` and `difficulty` are rewritten (`null` removes `cautions` or
  `difficulty`). The edited argument is held to every rule an argument meets.
  An entry that gives neither keeps the argument the finding holds.
- **`reason`**, one line on any entry, is returned with its finding in the
  result for the caller's log, and never written.

A finding whose claims are already in the tree is the record of what was
applied. A finding `apply_changeset` marked [consumed](#marking-findings-consumed)
is refused, the error naming its id and the first changeset that consumed it.
GedFire never reads `meta`, so the caller may also name such findings in
`locked`, a list of finding ids: an entry for one refuses the call, and
nothing is written. Every corrected finding is then checked as
`validate_finding` checks it, so a grade its source cannot support is
refused.

```json
{ "entries": [ { "id": "F-300", "verdict": "match",
  "reason": "The register gives 3 March for the death; 8 March is the burial.",
  "factEdits": { "0": { "quay": 2, "date": "3 MAR 1860" } },
  "argumentEdits": { "anchors": { "0": { "class": "A1", "text": "The register names his widow Hannah." } } } } ] }
```

### Research briefs

`research_brief` combines the person's full record with:

- `kin`: parents, siblings, spouses with marriage details, and children.
- `gaps`: the same targets `select_targets` reports for the person when named
  in `xrefs`, including a man's Biography card even when he has no other card.
- `suppressedCards`: the cards `select_targets` would withhold for the person,
  with the same reasons.
- `possibleDuplicateOf`: up to three scored candidates, plus the full count.
- `plausibility`: what the changeset plausibility rules find, as the tree stands,
  on the person, their parents' family and their own families.
- `notes`: person and family note texts.

Optional `cardType` adds tailored `emphasis`. `new-spouse` highlights children
with an unknown other parent. Enrichment types highlight dated facts that
bound a missing vital. Missing kin, notes, or duplicates produce empty arrays.

With `household: true` the brief prices the person's household in one call,
the effort a case is sized by. `household` lists each person in `kin` once,
in its order, as `{xref, name, relation, cards, suppressedCards}`: `relation`
is `parent`, `sibling`, `spouse` or `child`, and `cards` and `suppressedCards`
are exactly what `select_targets` returns for `{xrefs: [xref], studySurnames}`.
`totals` gives `personPoints` (the score of the person's own `gaps`),
`householdPoints` (the score of every household card) and
`relativesWithCards`. Optional `studySurnames`, as `select_targets` takes it,
holds the person's `gaps` and every household card to the study's scope, so a
daughter's husband who bears no study surname gets only his Enrich person card
and his other cards are listed with a reason starting `out of study scope:`.
`scopeXrefs`, in place of `studySurnames`, holds them to the people a study
names, as `select_targets` takes it. `belowQuay`, as `select_targets` takes it,
lists the low-graded facts on the person's and every household Enrich person
card.
Without `household` the result has neither field. The call writes nothing.

With `generations` (`{direction: "ancestors" | "descendants", count, surnames?}`,
`count` 1 to 30) the brief also lists, in `generations.people`, the person's
ancestors up to `count` generations or descendants down to `count`, each once
at the nearest generation that reaches them (1 for parents or children), as
`{xref, name, generation, spouses}`. With `surnames` the walk goes on only from
people born with one of them, so a line ends at a person born to another name,
who is still listed. Those people and their spouses are the `scopeXrefs` of an
ancestor or descendant study; a lineage proof adds the line's spouses and
children.

### Target selection

`select_targets` draws `people` people at random from those with at least one
gap card for study `surnames`, and returns every card that pays for each of
them, kept together: one card per eligible gap (a married person gets no New
spouse card, a person with both parents no New parent card), then, for a man,
his Biography card. A person's odds are weighted by one, plus one for each of
their cards withheld only until enrichment writes an anchor (the `— enrich
first` reasons): enriching that person also unlocks those cards for a later
pack. A pack holds at most one person with Legendary-band cards, who may hold
several; a later such person is passed over whole and the next person drawn
takes the seat. A pack also seats at most two people whose only gap card is
Enrich person while people holding a New parent, New spouse, or New child card
remain: an enrichment pays a few points, a new relative many more. Those set
aside fill only seats no one else can, so a pack holds fewer people than asked
only when the pool runs out. A family's New child card and marriage
enrichment sit on one spouse only. The result is `wanted.json`-shaped, without
the GEDCOM path; `count` in it is the number of cards, and `totalCandidates`
the gap cards before the draw. The clock seeds the draw. The CLI's
`select-targets --count` is the same number of people. The draw never surfaces
anyone born within the last 100 years (the privacy floor); a person with no
birth year is not held back.
Alternatively, pass `xrefs` instead of people and surnames to score specified
people the same way, deterministically. The privacy floor does not apply to a
person you name, and `research_brief` scores its person the same way. A named
man also gets his Biography card when he has no other gap. `xrefsWithoutGaps`
names the people who get no card at all, such as a woman with no gap, and
`draw.seed` is null. An unknown xref is an error.

- A man gets one `Biography` card: in the draw, only
  beside another of his cards; with `xrefs`, always. Women are not dealt one,
  but a `biography` card for a woman passed to `validate_changeset` pays the
  same way. It
  stays open for people with complete vitals or existing prose, and pays again
  for each later changeset that adds new information: a new citation or new text
  in a biography note, or a cited fact beyond birth, death, and marriage added,
  improved, or corrected (see [the points preview](#points-preview)). `nominalPoints` is 3, and
  `score` adds the enrichment difficulty bonus for the person's birth era and
  region, without the anchor adjustment (3, 8, 13, or 18).
- An `enrich-person` card covers, for one person, every birth, marriage, and
  death whose date or place is not exact or that has no citation. A fact with
  no citation misses one whatever its date and place, so a fact the record
  lacks altogether counts three. `nominalPoints` counts missing dates, places,
  and citations; `score` adds a difficulty bonus once. With `belowQuay` it also
  lists a cited fact graded below that QUAY. The
  [points preview](#points-preview) pays the card by this same rule.
- A `BET ... AND ...` date no wider than 12 months, cited at QUAY 2 or higher,
  is not a missing date. Open `BEF`/`AFT` dates and `ABT`, `CAL`, and `EST`
  remain gaps.
- An exact burial date and place close a death gap when no exact death exists.
  The summary's `died` falls back to burial.
- New-parent and new-spouse cards are withheld for bare-bones people: none of
  their own birth, christening/baptism, death, or burial events has an exact date
  (per `ExactnessRules.IsExactDate`) or a non-empty place. Qualified years such
  as `ABT 1872`, unqualified years, notes, citations, and relatives do not anchor
  them; any non-empty place does, even if it still needs enrichment.
- A New-spouse card is withheld from a person with a cited `NMR 0`, a proven
  never-married answer (`createOrUpdateVital`, fact `NMR`, value `"0"`, with
  its citations). An uncited `NMR 0`, or any other count, withholds nothing.
- New-child cards are withheld only if both spouses are bare-bones and the
  marriage has neither an exact date nor a place. In surname mode they also
  require a husband with a study surname; xrefs mode has no surname requirement.
- New-child cards are also withheld when every known child of the wife predates
  this marriage (its date, or else the first census recording the couple):
  born before it by the child's birth date, or, when the child has no usable
  birth date, enumerated in the child's own census before it. A child with
  neither signal keeps the card.
- New-child cards are also withheld for a couple who almost certainly had no
  children together, judged on every reading of the dates (`ABT`, `CAL` and
  `EST` read as two years either side; `BET`, `BEF` and `AFT` as their bounds):
  - the wife's youngest possible age at the marriage is at least
    `maxMotherAgeAtMarriage` (default 50); or
  - the marriage's longest possible length, to the first of either spouse's
    death or burial or a divorce, is under `minMarriageYears` (default 1; 0
    turns the rule off).

  The card is never withheld by this rule when the marriage date is unknown,
  when the wife's birth date is unknown (for the age test), or when a child of
  either spouse may have been born after the marriage.
- A New-child card is never dealt for a family with a spouse born within the
  last 40 years, in the draw or with `xrefs`, and so not in a
  `research_brief` either. The card is not listed in `suppressedCards`, and
  `includeSuppressed` does not force it. Years alone are compared, a spouse
  with no birth year does not hold the card back, and the person's other cards
  are unaffected.
- `suppressedCards` lists `{xref, name, cardType, reason}` for otherwise eligible
  cards withheld by these gates, once per childless family for New child. These
  use the same subject xref, name, and card-type labels as the withheld card.
  Personal reasons are `bare-bones subject — enrich first` and
  `never married: a cited NMR 0 records the answer`; family reasons are
  `bare-bones family (both spouses and marriage lack anchors) — enrich first`,
  `the wife's known children were all born before this marriage`, or a reason
  naming the rule and its values, such as `wife aged about 64 at marriage, at
  least 61 (born ABT 1878, married 17 MAR 1942), at or past
  maxMotherAgeAtMarriage 50` or `marriage lasted at most 6 months (married
  17 MAR 1942, wife died 17 SEP 1942), under minMarriageYears 1`.
  The list is empty when nothing was suppressed and is excluded from
  `totalCandidates`. Enrich-person cards, points, privacy, died-young, and surname
  rules are unchanged. No state is kept: landing an anchor restores relationship
  cards on the next selection, without restricting extra-credit collection.
- With `xrefs`, `includeSuppressed: true` draws every withheld card, so the
  owner can force one; `suppressedCards` then lists only what `studySurnames`
  withholds. It never forces a New-child card inside the 40-year floor. It is
  an error without `xrefs`.
- `studySurnames`, in either mode, holds the result to a surname study's
  scope, on the assumption that a child takes the father's surname:
  - a person who bears one of the surnames gets every card;
  - a spouse of such a person who does not bear one gets only Enrich person;
  - anyone else gets no card;
  - a family's New-child card is dealt, to either spouse, only when its
    husband bears one.

  Each card it withholds is listed in `suppressedCards` with a reason starting
  `out of study scope:`. A draw lists them for the drawn people only; the
  other rules' withheld cards are listed for every candidate, as before.
  `includeSuppressed` never forces a card outside the scope. Without
  `studySurnames` nothing changes: in surname mode New parent still goes only
  to surname-bearers and New child only to a family whose husband is one, both
  unreported, and a drawn husband of another surname still gets his Biography
  card. The CLI takes the same list as `--study-surnames`.
- `scopeXrefs`, only with `xrefs` and in place of `studySurnames`, holds the
  result to the people of a study that names them (an ancestor, descendant or
  lineage study): a listed person gets every card, and every card of anyone
  else is withheld the same way, with the reason
  `out of study scope: not one of the study's people`. A descendant study's
  family is complete when no New child card is dealt for it in that scope.
- `belowQuay` (1 to 3), only with `xrefs`, also lists on each Enrich person
  card every cited birth, death or marriage whose best citation QUAY is below
  it, and an exact burial standing for the death as `Burial`. Its
  `enrichments` entry carries `belowQuay` and `currentQuay` (null when no
  citation carries a QUAY, which grades below every QUAY), and the card gains
  one point for it, paid when a changeset raises the fact's best QUAY. Without
  it a low QUAY alone deals no card. A lineage proof passes `belowQuay: 3` for
  the people of its line.
- Duplicate hints use the GEN301 plausibility test. Results include up to
  three candidates plus `possibleDuplicateCount`; duplicates do not prevent a draw.
- An `Unknown` name part needs an agreeing parent or spouse name for duplicate
  pairing. An agreeing relative can support the match without dates; the
  person's own name and sex alone cannot.
- GEN301 never pairs two people whose recorded births (or recorded deaths) sit
  more than twenty years apart, or whose given names share no token, initial,
  or documented nickname.

To price an enrich-person card during validation, use `gap: "enrich-fact"`,
`points: 1`, and `bonus` equal to `score - nominalPoints`.

## Drafting a changeset

`draft_changeset` compiles findings and a biography's notes. Supply at most one
form of findings:

| Input | Content |
|---|---|
| `findings` | An array of draft finding entries. |
| `inputPath` | A JSON file containing `{"findings": [...]}`. |
| `findingPaths` | Finding files, each with a complete entry under `draft`. |

and, beside them, at most one form of notes (see [Biography notes](#biography-notes)):

| Input | Content |
|---|---|
| `notes` | An array of note entries, in the order they are written. |
| `notesPath` | A JSON file containing `{"notes": [...]}`. A note may cite a finding staged as `<id>.json` beside it. |

and at most one form of media (see [Media](#media)):

| Input | Content |
|---|---|
| `media` | An array of media entries. |
| `mediaPath` | A JSON file containing `{"media": [...]}`. |

Findings may be left out when notes or media are given.

The compiler rejects unrecognized fields by path. File-based errors name the
file. A missing `draft` or a non-empty `draftGaps` prevents drafting. A
finding that names a record the document does not hold, such as an absent
`target.xref`, is refused by path.

### One changeset per person

`outPath` writes every finding given into one changeset file. `outFolder`, an
existing folder, writes one changeset per person in one call instead:

- The findings are sorted by `draft.target.xref`, in the order the people
  first appear. Each person's changeset goes to
  `<outFolder>/[<outPrefix>.]<xref without its @>.changes.json`; `outPrefix`,
  such as the proposal's name, lets two packages share a folder. A note joins
  the changeset of the person it is on, or of the finding that declares the
  new person it is on.
- A finding that is not ready (`validate_finding`'s `readyToDraft` is false:
  `draftGaps`, no draft, or an error) is set aside as an open decision naming
  it and why, and the rest are drafted. A finding ruled `unmatched` is left
  out, as before, and a [dead end](#dead-ends) is a `dead-end` decision.
- A finding with `purpose: "biography"` that no note cites yet is an open
  decision, `biography owed`, not a refusal. Its facts are drafted without the
  biography, and `briefs` gives, for each such person, what the biography
  findings record (their id, extract, source and claims) and the text of the
  notes the tree already holds. Write the life story from the brief; the same
  call with the notes added owes nothing.
- `changesets` reports each file: its `number`, `target`, `name`, `path`,
  `sha256`, `items`, `difficulty` (the highest `argument.difficulty` among its
  findings, `low` when none states one), `cards` (the findings'
  `target.card`, each once), its `findings` hashes, and its open `decisions`
  (`verbose` and the report file list all of them). The top-level `decisions`
  hold what belongs to no one changeset.

No file is written when one of them already exists, unless `overwrite` is
true. Media belong to no one person, so they are drafted with `outPath`.

### Checking what is drafted

With `check: true`, each changeset drafted is also validated as
`validate_changeset` validates it (with `cards` or `cardsPath`, and
`studySurnames`) and checked as `check_plausibility` checks it (with the
findings drafted and cited), and its `check` reports `valid`, each error,
`pointsPreview` when cards were given, and each plausibility diagnostic. With
`outFolder` each changeset is priced against the cards whose `xref` is its
person; a card for the person of no changeset is an open decision. `success`
is false when a check finds an error; a changeset already written stays
written, to be drafted again from corrected findings. `validate_changeset` and
`check_plausibility` stay as they are, for the reviewer's re-check and for
apply.

Each changeset written (or, without a file, checked) reports the `sha256` of
its bytes and, for each finding it rests on, the `sha256` of what determines
the changeset in it: the UTF-8 text `{"draft":<draft>,"argument":<argument>}`,
the finding file's `draft` and `argument` (`null` when absent) as compact
JSON with keys in the file's order, exactly as JavaScript's `JSON.stringify`
writes them. `meta` is left out, so a review lock that records these hashes
refuses a changeset only when a finding's draft or argument changed after it
was drafted. A findings entry given inline is its own draft, with argument
`null`.

### Finding files

GedFire owns the finding-file format. A finding file is one JSON object with
these top-level keys:

| Key | Required | Content |
|---|---|---|
| `draft` | Once the finding can be drafted | One `draft_changeset` findings entry. `draft.id` names the file, as `<id>.json`. |
| `argument` | No | The identity argument; overrides one inside `draft`. |
| `verdict` | No | Correlation's verdict: `match` (the record is about `draft.target`; needs `argument`) or `unmatched` (about nobody in the tree; takes no `argument`). `correlate_finding` writes it. `draft_changeset` drafts nothing from an `unmatched` file. |
| `draftGaps` | No | Strings. A non-empty list blocks drafting. |
| `record` | No | The record exactly as `match_record` takes it: `persons`, `relationships`, `event`. A person's optional `placeholder` names the draft's new person who stands for them. |
| `consumed` | No | One `{on, changeset, report}` entry per apply that wrote the finding's claims to the tree. Only `apply_changeset` writes it; see [marking findings consumed](#marking-findings-consumed). |
| `meta` | No | Any object. It belongs to the caller; GedFire never reads, validates, or rewrites its content. |

`meta`, `record` and `consumed` never reach the changeset. Any other top-level key (such
as `persons`, `correlation` or `status`) is refused, naming the key. So is a
`draft.id` that differs from the file name. `draft_changeset`, `match_record`
and `validate_finding` all refuse such a file. A file with no `draft` reports
"has no draft"; GedFire reads nothing of the caller's to explain why. A
[dead end](#dead-ends), a search that found nothing, takes no `verdict`,
`argument`, `draftGaps` or `record`.

`validate_finding` checks finding files (`findingPaths`), or draft entries
(`findings` or `inputPath`), without drafting. It never modifies the GEDCOM,
and writes a file only when given `write`. For each
finding it reports:

- `valid` and `errors`
- `readyToDraft`
- `draftGaps`
- `bindings`: each xref the draft or a record person names, and where. A
  document record carries `exists`, plus a person's `name` and `lifespan` or
  a source's title. A `@New?@` placeholder carries `declared`. A spouse
  relation between two people who already share a family is bound to that
  family, e.g. `{"ref": "@F1@", "at": "draft.relations[0].family", "exists": true}`,
  in place of the new family it named.
- `schemaVersion`
- `warnings`: `{code, severity, message}` evidence checks, described below.

These rules need only the finding, so they are checked with or without a
document. They are also checked while `draftGaps` keep the finding from
drafting, so a harvest is checked before correlation settles its gaps:

- Field shapes and the finding-file keys.
- GEDCOM 7 date syntax on each fact `date` and on `record.event.date`. An ISO
  date, free text, or a date with a place appended is refused. Every GEDCOM 7
  form is accepted, case ignored: `1 JUN 1840`, `ABT`, `CAL`, `EST`, `BEF`,
  `AFT`, `BET ? AND ?`, `FROM ? TO ?`, calendars and `BCE`.
- Fact tags. Each `fact` must be a tag the dialect writes; `describe_changeset_ops`
  lists them under `createOrUpdateVital`.
- The QUAY ceiling of each fact and relation citation, using the item's
  own `class` and `information`, else the source's.
- Placeholder declarations. Every `@New?@` person a fact or relation
  names is declared in `people`, and every new family is named by a relation.
- Sex on a new person a relation places as `spouse`, `parent`, `husb` or
  `wife`, so the role can be typed.
- Verbatim excerpts. An `excerpt` on a fact or relation citation must
  be part of the cited finding's `extract`, word for word. It marks the words
  that support the claim; it is not copied into the tree.
- One grade per quoted text. Two claims that quote the same text of a
  finding, such as the whole extract, must carry the same `quay`. Give a
  differently graded claim its own `excerpt`.
- No notes. A finding that holds `notes` is refused: a biography's notes are
  `draft_changeset` note entries that cite the findings.
- Cross-finding cites. A fact's or relation's `cites[].finding` is resolved
  against the other findings checked with it (the other `findingPaths` files,
  or the other `findings` entries) and against the file `<id>.json` beside
  the citing file. The cited finding may aim at any target. An `excerpt` must
  be in its `extract` word for word. A cited id found nowhere stays an error.
  The cited finding is not drafted with the one that cites it, and an error
  of its own is reported when that finding is checked, not against the cite.

Two checks are about completeness rather than validity: a person declared
in `people` that no relation links to the tree, and a finding with no facts
or relations that no note or fact cites. While `draftGaps` is non-empty they
only make the finding not ready. Once the gaps close they are errors, worded
as `draft_changeset` words them.

A finding with `"purpose": "biography"` declares that a biography note entry
will cite its record, such as a town history's passage or a will read for the
life it tells. It may still carry facts and relations, but needs none:
`validate_finding`, which is given no notes, reports it valid and, its gaps
closed, ready to draft. `draft_changeset` checks the declaration: it refuses
such a finding when no note entry of the draft cites it, naming the finding.

`draft_changeset` refuses the same faults in the same words, and refuses any
file with `draftGaps`. Without a
document (`gedfire tools call validate_finding` with no `--input`), these are
the only checks, and their text is the document mode's. With a document,
xrefs are also resolved. A record person's `xref` must name a person. A
finding that is ready is compiled, with the findings its facts cite, by
`draft_changeset`'s checks, so its errors match `draft_changeset`'s word for
word, and `readyToDraft` is true exactly when `draft_changeset` compiles that
file (with them) without error. A file
with no draft or with `draftGaps` is not ready; it is an error only with
`requireDraft`.

With a document, a finding that is ready also carries `warnings`: the
[evidence checks](#evidence-checks) that its own draft and record decide,
GEN511, GEN521, GEN531–GEN533 and GEN571–GEN573. GedFire compiles the finding
alone, applies the changeset to the document in memory, and runs those checks
exactly as `check_plausibility` runs them on the drafted changeset, with the
same codes, severities (`Warning`, or `Info` where commentary on the write
explains it) and messages. The findings its cites name are supplied with it:
with `findingPaths`, the other files and the files beside it, with their
records; with `findings` or `inputPath`, the other entries, which carry no
record. A finding that is not ready, or one checked without a document, has
no warnings. A warning never makes a finding invalid; `check_plausibility`
still runs every check on the drafted changeset.

#### Writing a new finding

`validate_finding` with `write: {folder, site, recordKey, finding}`, given
alone, writes one new finding file. `finding` is a finding file without
`draft.id`; GedFire gives it the id `F-` followed by the first 12 hex digits of
sha1(`site` + `|` + `recordKey`), so a record always gets the same id. The
file is checked exactly as `findingPaths` would check `<folder>/<id>.json`,
against the document when there is one, and is written only when `valid` is
true. Open `draftGaps` do not stop the write. The finding's result adds `path`,
the file written; an invalid finding reports its errors and writes nothing.
An existing `<id>.json` refuses the call, and a finding that gives its own
`draft.id` is refused. `folder` must already exist. `meta` is written exactly
as given.

```json
{
  "write": {
    "folder": "findings",
    "site": "fictional-archive",
    "recordKey": "burials/12",
    "finding": {
      "draft": { "extract": "...", "source": { "...": "..." }, "target": { "xref": "@I1@" }, "facts": [] },
      "meta": { "status": "new" }
    }
  }
}
```

A dead end takes no `recordKey`; giving one refuses the call. Its key is
computed from the search: `dead-end|` + `source.name` + `|` + `search.query` +
`|` + `search.filters` sorted and joined by `;`, each part trimmed, with runs
of spaces made one and letters in lower case. The same search written again,
however it is spaced or its filters ordered, gets the same id and is refused.

#### Dead ends

A dead end is a finding file that records a search that found nothing, so the
search is never repeated and a reviewer can weigh the negative evidence. Its
`draft.purpose` is `"dead-end"`. A dead end never reaches the tree, a family
page, a biography or any Register-style document, and never earns card points.

Its `draft` holds exactly `id`, `purpose`, `target` (`xref`, and `card` when
given), `source` (`name`, `class`, `information`, `locator` (the search's URL
or the collection's place), and `accessed`), `extract` (the results page's own
words: "No results", or each result row read and why it is not the person) and
`search`:

| key | type | rule |
| --- | --- | --- |
| `query` | string | The search as typed. Must not be empty. |
| `filters` | string[] | Each filter as set, such as `"place:Larkspur, Fictional County"`. Can be empty. |
| `hits` | integer | The results the search returned, 0 or more. |
| `coverage` | object | `{ "place": string, "from": year, "to": year }`, with `from` no later than `to`. |
| `spellings` | string[] | Every spelling of the name searched. At least one. |

`facts`, `relations`, `people`, `existingPeople` and `notes` are refused, even
when empty, and so are `verdict`, `argument`, `draftGaps` and `record` beside
the draft. `validate_finding` reports a valid dead end as `valid: true` and
`readyToDraft: false`.

- `draft_changeset` drafts nothing from a dead end. It adds one `dead-end`
  decision naming it, and the changeset is byte-identical to the one drafted
  without it. A fact, relation or note whose `cites` name a dead end is
  refused, naming the dead end's id. Dead ends alone are refused: there is
  nothing to draft.
- No points preview counts a dead end.
- `draft_correlation` skips and lists a dead end, and `correlate_finding`
  refuses an entry for one.
- `draft_package` shows dead ends to the reviewer through `deadEndPaths`. See
  [Drafting a package](#drafting-a-package).

#### The search that found a record

Any other finding may also carry `search`, in the same shape, to record the
search that found its record: the findings are the record of the research,
so a research report can give each source searched with its terms, coverage
and result, and a later search need not repeat it. On a finding that is not a
dead end `search` is optional, and when given every key above is required and
`hits` is at least 1. For a record found by reading a film or a register page
by page, `query` is the part examined, such as
`"film 007712345, images 40-71, read page by page"`.

- `validate_finding` checks `search` on every finding as it does on a dead
  end. A finding's id does not depend on it.
- `draft_changeset` carries each finding's `search` unchanged into its entry
  of the changeset's findings table. No GEDCOM line comes from it: the drafted
  items are the same with or without it.
- `draft_package` shows the query, filters, hits, coverage and spellings in
  **Records**, under the finding's source.
- `correlate_finding` takes `search` on a match entry, with `reason`, and sets
  it on the finding in place of any it holds; this lets earlier findings take
  the search a research ledger recorded. An entry for a dead end is refused.

### Schemas and versions

`gedfire schema <name> [--out <file>]` prints a standalone JSON Schema (draft
2020-12), and `describe_schemas` returns the same documents over MCP. The
names are `finding`, `finding-file`, `record`, `argument`, `changeset` (see
[the changeset contract](#the-changeset-contract)), `cards` (the file
`validate_changeset`'s `cardsPath` reads), `changeset-report` (the `reportPath`
file of `validate_changeset` and `apply_changeset`), `draft-report` (the
`reportPath` file of `draft_changeset`) and `correlation` (the edit
`draft_correlation` writes and `correlate_finding` applies). Each schema
carries `$id` (`https://github.com/morrillonline/GedFire/schema/<name>/<major>`)
and `"x-schemaVersion": "<major>.<minor>"`. The tool input and output schemas
that hold these shapes are built from the same definitions.

- A new optional field or a new enum value bumps the minor version.
- A removal, a rename, a new required field, or a tighter constraint bumps
  the major version and with it the `$id`.
- Release notes name every schema version change.

Current versions: `finding` 5.8 (the `correct-text` correction; `finding-file` 5.10 follows; 5.7: `unlink-spouse`, `delete-family`, `delete-person` and `merge` relations, and `corrections`; `finding-file` 5.9 and `correlation` 1.6 follow, the latter removing a relation with null in `relationEdits`; 5.6: a source takes `itemUrl` and `itemTitle`; `finding-file` 5.8, `correlation` 1.5 and `draft-report` 4.17 follow), `changeset` 4.21 (the findings table carries `corrections`, the reason for each held thing a finding changes; 4.20: `at` takes a handle on the fact, citation and note ops; 4.19: no `orderFamilies` op; 4.18: the `createOrUpdateStructure` and `deleteStructure` ops; 4.17: the `orderFamilies` op; `remove` on `createOrUpdateVital` and on a citation; `fact`, `match` and `allRecords` on `createOrUpdateNote`; a citation op takes `fact` with `note`; `note` on `createOrUpdateSource`; an empty `replacesPage` names the citation with no page; 4.16: a blank string is refused wherever it would be written to the file, the generic fact ops take only fact tags on people and families, and `recordLevel` addresses a person's own citations as well as a family's; 4.15: a citation takes `url` and `urlTitle`; `createOrUpdateSource` drops `accessed`, and `allCitations` allows `title`), `finding` 5.4 (an event fact may take `value` `"Y"` alone, with no date or place, for a record that says only that the event happened, request G85; 5.3: any finding may carry `search`, the search that found its record, with `hits` at least 1, request G87; 5.2: `purpose` takes `dead-end`, a search that found nothing, with its `search`, request G81; 5.1: an optional `purpose`, whose one value `biography` declares that a biography note entry cites
the finding, request G61; 5.0, breaking: a finding holds no `notes`; a biography is given as `draft_changeset` note entries
that cite the findings, request G55; 4.6: an exclusion's `contradiction.field` may also be `recordPerson`, `recordDeathYear`, `aliveAfter`, `minAge` or `estimatedBirth`, request G51; 4.5: an argument's anchor may be a classed object, an
exclusion takes `contradiction`, and an argument must give an anchor, a survey, and for
each exclusion its `xref` and a `contradiction` or `fact`, request G50; 4.4 let a fact or relation take `replacesPage`, the
held page its `source.locator` corrects, request G47; 4.3 let a spouse, child or parent relation take
`commentary`, `cites` and `commentaryOnly`; 4.2 let a source name an existing source by
`ref` and omit `locator`, and a fact be `commentaryOnly`; 4.1 let a fact
and every cite take `commentary`; 4.0
dropped `moveToNote` from `replacedCitations`; 3.3
let a fact take `cites` and a cite name a
finding of any target; 3.2 let a parent relation take `notDuplicateOf`;
3.1 let a note `withdraw` the note its `match` names; 3.0 required `cites` on
a biography note; 2.0
tightened date, tag, excerpt, grade and sex rules), `finding-file` 5.6 (embeds `finding` 5.4, request G85; 5.5: an optional `consumed`, one `{on, changeset, report}` entry per apply that wrote the finding's claims, written only by `apply_changeset`, request G82; 5.4: embeds `finding` 5.3, request G87; 5.3: a dead end takes no `verdict`, `argument`, `draftGaps` or `record`, request G81; embedded `finding` 5.2; 5.2: an optional `verdict`, `match` with an `argument` or
`unmatched` without one, request G70; embedded `finding` 5.1 and `record` 1.4; 2.0 refused unknown keys and a mismatched `draft.id`),
`record` 1.4 (a person takes `placeholder`, the draft's new person who stands for them, request G69; 1.3: a person takes `deceased` and `minAge`, and `deathYear` is scored, request G51; 1.2 documents `match_record`'s `weak` verdict; 1.1 added optional
`persons[].xref`), `correlation` 1.3 (a match entry takes `extractEdits`, with `reason`, and `relationEdits`; a fact edit of null removes the fact, and a fact or relation edit takes `cites`, each cite's `commentary`, request G78; 1.2: a match entry takes `search`, with `reason`, request G87; 1.1: an entry takes `reason`, `source`, `extract` and `argumentEdits`, a fact edit also its grades and values, and a match may keep the argument the finding holds, request G77; 1.0: requests G69 and G70), `argument` 1.2 (as `finding` 4.6), `changeset` 4.12 (`createOrUpdateVital` and a fact selector take `value: "Y"` on an event with no date or place, written as `1 MARR Y`, request G85; 4.11: the `createOrUpdatePerson` op, which adds the first person of a tree that holds none, request G90; 4.10: a findings-table entry takes `search`, carried unchanged from its finding, request G87; 4.9: a findings-table entry takes `grades`, each text of its extract the changeset cites with its one QUAY, and a claim takes its `excerpt`, request G71; 4.8: `fact` on `deleteNote`, which names the fact that holds the note, such as a note on the `NAME`, request G64; 4.7: `text` on `deleteCitation`, which selects the one citation of the source that holds that `DATA.TEXT`, request G60; 4.6: `after` and `deleteUncitedSources` on `createOrUpdateNote`, and `deleteUncitedSources` on `deleteNote`, request G55; 4.5: the `deleteCitationPagePart` op, which removes one part of one held citation's page, request G59; 4.4: the `deleteCitationText` op, which removes one held citation's quoted text, and `quay` on `deleteCitation`, which selects among citations of one page at several grades, requests G56 and G57; 4.3: an exclusion's contradiction takes the `finding` 4.6 fields; 4.2: a findings-table argument may carry classed
anchors and an exclusion's `contradiction`; 4.1: a citation takes `findings`, the ids
of the findings-table entries it was drafted from; 4.0, breaking: `note` always names an
existing note by its exact text and `text` is always new text, so `createOrUpdateNote`
takes `note` where it took `match`, `deleteNote` takes `note` where it took `text`,
`createOrUpdateSpouse` takes `familyNote` where it took `note`, and `mergePerson` takes
`survivorNote` where it took `note`; `createOrUpdateCitation` and `deleteCitation` name
exactly one of `fact`, `note` and `recordLevel`, where a family record's own citations
were addressed by naming neither. Added: the `deleteMediaLink`, `deletePerson` and
`deleteFamily` ops; `substructures` on every structure that writes a fact, replacing the
held values of their tag on an existing fact, an empty value removing the tag;
`replacedCitations` on `createOrUpdateNote`; `parent` on `deleteParent`; an empty
`auth` or `url` on a source, and an empty media or link `title`, clears the
field, and a source update keeps the held `url` it does not name; a
`marriage` no longer requires a citation, as no other fact does; 3.2: a citation takes
`replacesPage`, and a new page of a cited source is added beside, never
written over a held page; 3.1 let a citation take
`commentary`, and `@VOID@` as its source for commentary alone; 3.0 dropped
`moveToNote` from `replacedCitations` and `deletedCitations` from
`deleteVital`; 2.0 refused every
legacy shape, including the `schemaVersion` key; 1.1 let `createOrUpdateParent` take
`notDuplicateOf`), `cards` 1.1 (a new-child card takes `family`),
`changeset-report` 2.5 (`earned` and `earnedTotal`, every card the changeset earns, drawn or not, with `earned: true`, request G88; 2.4: `findingsMarked`, the finding files `apply_changeset` marked consumed, request G82; 2.3: `pageOnly` and `pagesChanged` for a changeset made only of
`deleteCitationPagePart` ops, request G59; 2.2: `stripOnly`, `strippedCitations` and `strippedCharacters`
for a changeset made only of `deleteCitationText` ops, request G57; 2.1: a `closed` or `notClosed` entry of `pointsPreview`
repeats the card's `family`; 2.0 dropped `warnings`) and
`draft-report` 4.14 (embeds `changeset` 4.12, request G85; 4.13 embedded `changeset` 4.11, request G90; 4.12 embedded `changeset` 4.10, request G87; 4.11: the `dead-end` decision kind, request G81; 4.10: `changesets` and `briefs`, requests G74 and G75; 4.9 embedded `changeset` 4.9; 4.8 embedded `changeset` 4.8; 4.7 embedded `changeset` 4.7 and added the `also-prints` decision kind, request G60; 4.6 embedded `changeset` 4.6; 4.5 embedded `changeset` 4.5; 4.4: the `merged-citation` decision kind is no
longer emitted; 3.0 dropped the `verification-note`
decision kind). A schema
document states structure only. `validate_finding` is the full check. In its default
strict mode, ajv rejects the `x-schemaVersion` annotation. Register it with
`ajv.addKeyword("x-schemaVersion")`, or pass `--strict=false` to `ajv-cli`.

### Finding fields

Each entry carries `id`, a verbatim `extract`, `source`, `target`, and `facts`.
It may also carry `people`, `relations`, and an identity `argument`.

| Field | Content |
|---|---|
| `source` | `name`, `locator`, `class`, `information`; optional `ref`, `author`, `url`, `accessed`, and `itemUrl` with `itemTitle`, the item read, which its citations link. `locator` is the location within the source and may be omitted only as described under "Naming a source by xref". |
| `target` | `xref`; optional `card` and `name`. |
| Each fact | `record`, `fact`, per-fact `quay`; date/place, a text `value` (NAME, SEX), an attribute's `value` with date/place (an `OCCU` date names no day), or an event's `value` `"Y"` alone; optional `excerpt`, `class`, `information`, `commentary`. A `commentaryOnly` fact takes only `commentary` and date/place. A `citeOnly` fact may take `replacesPage`, the held page its `source.locator` corrects. |
| Each relation | `kind` and the link's people and family; `quay` unless a removal or `commentaryOnly`; optional `excerpt`, `cites`, `commentary`, `replacesPage` (the held family-citation page `source.locator` corrects). A `commentaryOnly` relation takes only the link and `commentary`. |

Use the tool schema for the full contract. The compiler returns the changeset,
`decisions`, and `errors`. It rejects a target name that differs from the
recorded name and prose that violates policy. Inspect `open` decisions before
proceeding.

### Sources and quality grades

Findings for one target become one item. The compiler reuses existing sources
or creates one per collection and author. It drafts one citation per source,
page, and grade, and copies the locator into `page`. A citation says where the
record is, not what it says: it carries the source, `page`, `quay` and any
`commentary`, and no `dataText`. The finding's extract is the reviewer's
evidence and stays in the changeset's findings table; an `excerpt` is never
copied into the tree either, but stays with its claim in that table. Each
entry's `grades` lists every text of its extract the changeset cites (an
excerpt, or the whole extract) with the one QUAY it carries. Two claims of one page at different grades make two
citations of that page, each with its own `quay`. Each citation it drafts from a
finding names that finding's id in `findings` (several ids when it joins findings
of one source, page and grade), so `check_plausibility` can read the citation
against the finding's extract and record.

Source-title matching ignores case and punctuation. It also drops a trailing
` - <person name>` segment without digits. Keep record-specific details in
the locator; different year ranges and record types remain separate sources.
The `decisions` list reports source reuse and creation.

#### Naming a source by xref

When the document holds several sources with one title and author, title
matching cites the first of them. `source.ref` names the existing source to
cite instead, such as `"ref": "@S01395@"`. The compiler refuses a `ref` that
is not a source in the document, and one whose title or author differs from
the finding's `name` and `author`, so a mistyped xref cannot move citations to
another source.

`locator` may be omitted to add to a held citation that has no page. Every
fact of such a finding is `citeOnly`, no relation or note cites it, and the
fact it selects must already cite that source without a page; otherwise the
draft is refused. The citation is drafted without a `page` and updates the held
one, so a finding cannot add a new citation that has no page.

The compiler rejects a citation grade above these ceilings:

| Source class | Primary information | Other information |
|---|---|---|
| Original or image copy | 3 | 2 |
| Derivative | 2 | 1 |
| Authored | 1 | 1 |
| User-contributed | 0 | 0 |

These are ceilings, not automatic grades or proof of accuracy. The author
assigns each fact's grade.

### Reconciliation

- Repeatable events such as `CENS`, `RESI` and `OCCU` are placed by date, so a
  drafted op still lands where it was meant to after another changeset adds
  instances of the tag. A date no existing instance has drafts
  `"mode": "add"`, even for a person with none. A date exactly one instance
  has drafts `"match": {"date": …}` on it; a bare year names any plain date in
  that year, whose fuller date is kept. A date several instances have is
  refused, naming them. A fact with a `value`, such as an occupation, matches
  only an instance with that value, so `husbandman` in 1783 is added beside
  `yeoman` in 1783. A dated value that no instance holds on that date dates
  the one undated instance with that value, drafting
  `"match": {"value": …}`, when no other instance holds the value and the
  places agree; a held place that says as much is kept. A fact with no date,
  or with `substructures`, is always added.
- At apply, `"mode": "add"` creates nothing when the person already holds an
  instance with the same value, date and place: the op's citations are added
  to it beside the ones it has, and the log says `cited existing`. Two
  changesets that both add `CENS 1900, Maine` leave one census with both
  citations.
- Single-valued facts such as `BIRT`, `DEAT`, `BURI`, and `MARR` reconcile date
  and place separately. Agreeing findings all contribute citations.
- A more precise compatible date or place wins. A specific date supersedes an
  approximate date; the approximate citation stays only if its year fits.
  Otherwise an `open` decision explains its omission.
- Hard bounds (`BEF`, `AFT`, `BET … AND`) narrow one another: `AFT 1795` and
  `BEF 27 SEP 1796` draft `BET 1795 AND 27 SEP 1796`, whether both come from
  findings or one is already on the record.
- A less specific finding adds a citation, not a downgrade. The compiler
  reports a `resolved` decision with `no improvement`.
- Places compare by jurisdiction, ignoring case, hyphens, spacing, trailing
  periods, and a trailing `County`, `Co.`, or `Parish`. A finding that differs
  from the record only this way is cited, not written; the record's spelling is
  kept. The same rule applies to points scoring and GEN301 place matching.
- Precision decides only between dates that can both be true. When two dates
  contradict (two plain dates that disagree, a bound that excludes the
  record's date, or the record's bound that excludes the finding's date), the
  record's value gives way only if it is uncited or every citation carries a
  QUAY below the finding's: the finding's date is written and the old
  citations are removed. A citation with no QUAY, common in imported
  files, holds the record's date like a graded one. Otherwise the record's
  date is kept and an `open` decision names the record's date, its citations
  (source xref, page and grade), the findings and their conflicting date. Write
  a note on the conflict, or give the fact `replaceHeld` with a reason. A
  finding's place that says more than the record's (or a place where the
  record has none) is still added beside the kept date, with the finding's
  citation; otherwise nothing is drafted for the fact.
- `ABT`, `CAL` and `EST` have no defined tolerance, so they never replace a
  specific date that is more than a year away; the fact is left `open`. A
  specific finding still replaces such an estimate on the record, with an
  `open` decision asking that both describe the same event.
- Genuine disagreements leave the fact undrafted. An `open` decision lists
  values and findings, recommending by QUAY and then source quality.
- Name reconciliation only expands documented nicknames with matching surname,
  suffix, and given-name count. Other disagreements stay `open`.

The compiler never writes a note of its own. A person's notes are part of
their life story, and the family web page follows the Register style, so a
note holds only what a Register-style report would show: no verification
reminders, no change logs, and no record of a replaced value. A low grade is
carried by the citation's QUAY.

### People, relationships, and notes

New people use `people` entries with placeholder `xref`, `name`, and `sex`
(needed for a partner). Use placeholders such as `@NewI1@` in their facts.
Relations cite the finding at their own `quay`:

| `kind` | Fields |
|---|---|
| `spouse` | `person`, `spouse`, `family`, `quay` |
| `child` | `family`, `child`, `husb`, `wife`, `quay` |
| `parent` | `person`, `role`, `parent`, `quay` |

`husb` and `wife` seed a new family only. Later relations omit those seeds;
the compiler reports `dropped-seed` when it removes them. Marriage facts use
the family placeholder as `record`.

A new person is created by the relation that links them to the tree, so a
person declared in `people` that no relation links is refused, with one
exception: the first person of a tree that holds no one. On such a tree, the
one declared person that no relation creates as a spouse, child or parent is
drafted as a `createOrUpdatePerson` op, first in the item of the finding that
declares them; their facts follow on the placeholder, and relations may link
new parents, spouses or children to them. `apply_changeset` refuses that op
once the tree holds anyone.

A `spouse` relation between two existing people who already share a family
compiles onto that family, never a new one. A new family placeholder it names
is replaced by the shared family wherever the findings use it (a `MARR` fact,
a child relation), a `resolved` decision says so, and `validate_finding`
binds the relation's `family` to it. A relation naming a different existing
family is refused with the family the couple shares; so is one for a couple
who share several families and does not name one of them.

An existing person's `SEX` fact uses a string `value`, such as `"M"` or `"F"`.
Within each item, the compiler places these corrections before relationships,
so role validation uses the corrected sex. Facts on new people follow the
relationships that create them.

Same-sex spouses are supported without changing either person's recorded
`SEX`. Existing `HUSB`/`WIFE` placements are preserved; those legacy tags
identify partner slots, not constraints on the couple's sexes. `GEN403`
warns when a marriage links two people with the same recorded `M` or `F`,
with additional historical-review wording for dates before 2001, the year
of the [first national legalization](https://en.wikipedia.org/wiki/Same-sex_marriage_in_the_Netherlands)
of same-sex civil marriage (Netherlands; effective 1 April 2001). This is a
historical milestone, not a universal legalization date: local law varies.
The warning requests source review, is not an error, and does not block application.

- `spouse`, `child` and `parent` relations accept `notDuplicateOf`: existing
  people the author has confirmed are not the new person.
- A new relative is refused when the person it attaches to already has it:
  a new parent when the person already has a parent in that role (of the same
  name, a duplicate; of another name, a conflicting second parent that would
  replace the first), a new spouse when the person has a spouse of an agreeing
  name, and a new child when the family, or an existing partner of a new
  family, has a child of an agreeing name. Two names agree when they have the
  same known surname and at least one whole given name in common, after
  common abbreviations are expanded (Wm, Jas, Geo, Chas, Thos, Jno, Eliz,
  Margt, Saml, Benj, Danl, Robt, Nath, Nathl, Jos, Edw, Hy). A lone initial is
  not a given name, and a blank, `Unknown` or underscore surname never agrees.
  The error names the relative's xref: use it in place of the placeholder, or
  list it in the relation's `notDuplicateOf`. `validate_changeset`,
  `check_plausibility`, `apply_changeset` and `draft_package` refuse the same.
- A child relation with `from` moves the child from that existing family into
  `family`. `unlink-child` takes `family` and `child`; `unlink-parent` takes
  `person`, `role`, and optional `family`.
- Removal ops carry no citation, `quay`, `excerpt`, `cites` or `commentary`. The draft raises an
  `open` decision asking the reviewer to confirm the finding's evidence; the
  removed link is never recorded in a note. It refuses to remove a
  child the family does not list.
- A spouse, child or parent relation is cited on its family
  (`familyCitations`), and takes `commentary` and `cites` under the same rules
  as a fact: its `commentary` is written on the finding's family citation, each
  cite adds the cited finding's citation with its own `commentary`, and a cite
  of the relation's own finding is refused. A record captured for someone else,
  such as a wife's memorial, can so support a husband's link. Commentary that
  several findings of one item give the same source and page on one family is
  joined, so no op's comment replaces another's.
- A relation with `commentaryOnly: true` and `commentary` adds only a comment
  citing no source (`SOUR @VOID@` with a `NOTE`) to the family of a link the
  tree already holds, through that link's op. It takes no `quay`, `excerpt`,
  `cites`, `notDuplicateOf`, `from`, `husb`, `wife` or `replacesPage`, and is refused when the
  tree does not hold the link. Use it to explain a conflicting reading whose
  record is cited elsewhere.
- A fact can carry `substructures`, such as an `EVEN` with a `TYPE`.
  Such an event adds an instance rather than matching by date.
- `replacedCitations` chooses `keep` or `drop` for citations on
  a replaced value. A value corrected by stronger evidence or `replaceHeld`
  drops its citations by default: a corrected fact has no place in the
  record, in a note or elsewhere. NAME corrections refuse `keep`, so old
  citations cannot attest the new name.
- `citeOnly: true` cites an existing fact; date/place select its instance.
- `value: "Y"` alone on an event, such as a `MARR`, asserts that it happened
  when the record gives no date or place, as a county history that says only
  that two people married. It is written as `1 MARR Y` with the citation. When
  the tree already dates or places the event, or another finding does, the
  citation goes on that event instead and no `Y` is written.
- `replacesPage: "<held page>"` on a `citeOnly` fact, or on a relation that
  cites, corrects the page of a held citation of the finding's source: the
  compiler writes `replacesPage` and the new page (the finding's `source.locator`)
  into the `createOrUpdateCitation` entry, or into the relation op's
  `familyCitations` entry, so the held page is rewritten, never a second citation
  added beside it. The citation keeps its grade, any quoted text and
  commentary unless the finding states a different grade or commentary, so
  restate the held grade to change only the page. It needs `source.locator`, which must differ
  from the held page, and is refused with `commentaryOnly`, `withdraw`, a fact
  without `citeOnly`, or an unlink relation. Findings that correct several
  pages of one fact compile to one entry per page; two findings that replace
  the same held page with different locators are refused. `validate_changeset`
  logs the change as `PAGE 'old' → 'new'` and refuses a page the fact (or family)
  does not cite, naming the fact, the source and the page; repeating a correction
  already made is a no-op.
- `commentaryOnly: true` with `commentary` adds only a comment citing no
  source (`SOUR @VOID@` with a `NOTE`) to an existing fact; date/place select
  its instance. It asserts nothing and does not cite the finding's source, so
  it takes no `quay`, `value`, `excerpt`, `cites` or other claim field. Use it
  when the comment concerns the fact as a whole rather than one record.
- `replaceHeld: "<reason>"` writes a single-valued fact's date and place over
  the record's, even a more specific or better-cited one. A contradicted value's
  citations are removed unless `replacedCitations` says otherwise.
- `withdraw: "<reason>"` deletes the record's fact with nothing in its place;
  date, place and `value` select the instance, so one of two undated
  occupations is named by its value. Its citations are removed with it. The
  reason and the finding's evidence are shown to the reviewer in the
  changeset's findings table; nothing about the removed value goes into a note.
- One fact asserted from one page at two grades, or one note citing a page at
  two grades, carries two citations of that page, one per grade.
- A fact's `cites` lists `{"finding", "quay", "excerpt"}` entries, each naming
  another finding whose record also supports the fact. The fact keeps its own
  finding's citation at its `quay` and gains one citation per entry; a cite
  of the fact's own finding is refused.
- A fact's `commentary`, and the `commentary` of any cite (on a fact or a
  note), is a sentence or two of the author's comment on that record's
  evidence: why its reading is preferred over another record's, or that a date
  is derived from an age. The compiler writes it as `commentary` on the
  citation it drafts, so it prints after the source in that footnote. A
  `citeOnly` fact's commentary lands on the existing fact. A note holds the
  life story; discussion of the evidence behind it goes in its citations'
  commentary. Commentary is one paragraph with no record ids, and a withdrawal
  takes none.
- A cite, on a note or a fact, may name any finding by id, whatever its target
  or status: another finding of the draft, or a finding staged as `<id>.json`
  beside a `findingPaths` file or the `notesPath` file. The cited finding lends only
  its source and `locator`; no facts,
  people or relations are drafted from it, nor from a finding of the draft that
  asserts no fact or relation of its own. Such a finding
  appears in the changeset's findings table with no `item` and
  no `claims`. The cite is graded against the cited finding's source and
  information classes, and one quoted text carries one grade, including the
  cited finding's own claims: a differently graded cite needs its own
  `excerpt`. A cited id found nowhere is refused.
- A finding that only withdraws or removes cites nothing, so it mints or
  reuses no source.

### Changing one value

- `createOrUpdateVital` takes `"remove": ["date"]` (also `value`, `place`) and keeps the rest of the fact.
  `replacedCitations: "drop"` drops the citations that supported the removed value.
- A citation takes `"remove": ["page"]` (also `quay`, `commentary`); give the `page` it holds to select it.
  `replacesPage: ""` names the citation with no page, to give it one.
- `createOrUpdateNote` takes `fact` (and `match`) for a note under a fact, such as a `NAME`. A citation op
  reaches that note with both `fact` and `note`. A shared note held in several places is rewritten only with
  `allRecords: true`.
- `createOrUpdateSource` takes `note`, the source's whole `NOTE`; `""` removes it.

### Every other structure

`createOrUpdateStructure` and `deleteStructure` reach what the ops above do not: repositories, the submitter, the
header, shared notes and their citations, associations, aliases, pedigree and status, identifiers, restrictions and
extensions. A `path` of tags leads from the record to the structure; a `value` on a step picks one of several.

```json
{ "op": "createOrUpdateStructure", "record": "@NewR@", "recordType": "REPO",
  "substructures": [ { "tag": "NAME", "value": "County archive" } ] }
{ "op": "createOrUpdateStructure", "record": "@S1@", "path": [ { "tag": "REPO" } ], "value": "@NewR@" }
{ "op": "deleteStructure", "record": "@I1@", "path": [ { "tag": "ASSO", "value": "@I2@" } ] }
```

Writes are checked against the GEDCOM 7 structure tables: where a tag may stand, how many, and what it takes. Family
links, media files and `CHAN` are refused, as is deleting a required structure or a record still pointed to.
Extension tags are not checked.

### Removals and corrections from findings

A finding's `relations` also take `unlink-spouse` (`person`, `spouse`, `family`), `delete-family` (`family`),
`delete-person` (`person`) and `merge` (`survivor`, `duplicate`, `facts` to settle conflicts). They cite nothing
and are reported as open decisions to confirm.

`corrections` change what the tree holds, each with a `reason`:

- `remove-citation` and `comment-citation` name the holder (`record` with `fact`, `note` or `recordLevel`) and the
  citation (`source`, `page`, `quay`).
- `correct-source` names a `source` and its corrected `author`, `title`, `publication`, `abbr` or `sourceNote`, for
  every citation of it.
- `correct-text` names a citation the same way, with `oldText` and `newText`: those words of its text are replaced.

In `correlate_finding`, a null in `relationEdits` removes that relation from the draft.

### Biography notes

A person's biography is a set of notes the author writes. Each note is given
as an entry of `notes` (or the `notesPath` file), beside the findings and
never inside one, so one note can rest on several findings:

```json
{ "record": "@I1@",
  "text": "Nathaniel kept the grist mill on the Blackwater brook for nearly forty years.\n\nHe served two terms as a selectman.",
  "cites": [ { "finding": "F-12", "quay": 2 }, { "finding": "F-14", "quay": 1, "commentary": "Written by his granddaughter." } ] }
```

- An entry is one `createOrUpdateNote` with `purpose: "biography"`, its `text`
  exactly as written, and only its own `cites`. Notes are never joined. A note
  is usually one paragraph; a blank line in its text starts another paragraph
  of the same note, and the note's footnotes print after its last paragraph,
  so a paragraph that needs its own footnotes is its own note. Two entries
  with the same text on one person make one note.
- `cites` needs at least one entry, each `{"finding", "quay"}` with optional
  `excerpt` and `commentary`. The record must be a person.
- A cite's `replacesPage: "<held page>"` corrects the page of the note's held
  citation of the cited finding's source, as for a fact: the new page is that
  finding's `source.locator`, and the citation keeps its quoted text and
  commentary. Give the held note's full `text` and no `replace` (which drops
  the note's citations); the note's other citations stay.
- A held note is named by the start of its text: enough of it to name exactly
  one note on the record, compared with runs of spaces and line breaks as one
  space and with case and punctuation exact, so a start copied from the page
  matches. A start that names no note, or several, is refused, listing the
  notes it starts. The changeset carries the named note's exact full text, so
  the reviewer sees the whole note and apply matches exact text.
- `replace: "<start>"` rewrites that held note: give its `text` and `cites` in
  full, as for a new note. The note keeps its place. Its old citations are
  dropped (`replacedCitations: "drop"`), and a source they leave cited nowhere
  in the file is deleted (`deleteUncitedSources`). A `resolved` decision
  names the note replaced.
- A new note goes after the person's other notes. `after: "<start>"` places
  it directly after the note it names instead: a held note, or one an earlier
  entry writes. Entries after the same note stand in the order given. With
  `replace`, `after` moves the rewritten note.
- `withdraw: "<reason>"` with `match: "<start>"` deletes that held note and its
  citations, with nothing in its place, and deletes a source they leave cited
  nowhere. It takes no `text`, `cites`, `replace` or `after`. The reason is
  reported as a `resolved` decision and is never written to the tree. The
  record may be a person or a family.
- What prints as a note is withdrawn as a note. A withdrawal reaches every
  paragraph the biography area prints, wherever it is held, each named by its
  start:

  | Where the paragraph is held | What the withdrawal drafts |
  |---|---|
  | A note on the person or family | `deleteNote`: the note goes with its citations. |
  | A shared note the person or family points to | `deleteNote`: the pointer goes, and the shared note itself once nothing in the file points to it. |
  | A note under the person's name | `deleteNote` with `fact: "NAME"`: the note goes with its citations; the name's own citations stay. |
  | Text of a citation of a `NOCITATION` source on the name, such as a "Personal note" source | `deleteCitation` with `text`: the citation goes whole. |
  | Text marked `Inline: TRUE\|` on a real source's citation of the name | `deleteCitationText`: the citation keeps its source, page and grade and loses only its text. |

  A source the removed citations leave cited nowhere is deleted. A start that
  names several paragraphs is refused, listing them.
- Every paragraph the name still prints on a person the entries write for is
  reported as an `also-prints` decision, so the author and reviewer see every
  paragraph the page will print.
- Retracting a biography is a withdrawal of each of its notes; replacing one
  is a withdrawal or `replace` of each held note and new entries for the rest.
  A source uncited before the changeset is never deleted.
- A person's notes join the item of their `Biography` card, else another item
  of theirs, else an item of their own, `<xref> <name> Biography`.
- Biography credit is earned as described under [points preview](#points-preview);
  a withdrawal leaves credit already earned unchanged.

### Media

Each entry of `media` (or the `mediaPath` file) is drafted as one
`createOrUpdateMedia` op in an item of its own, `<xref> media: <title>`:

```json
{ "xref": "@NewM1@", "title": "Salisbury house lots, 1639",
  "files": [ { "path": "maps/salisbury-lots.jpg", "mediaType": "image/jpeg" } ],
  "attachTo": [ { "family": "@F12@" } ] }
```

- `xref` names an existing media object, or a `@New<token>@` placeholder; a
  new object may also omit it and be keyed by its files.
- `files` is required for a new object. For an existing one it may be omitted:
  its held files are restated unchanged, so only its title, links or portrait
  mark change. An object whose held path lies outside `media/` is refused, as
  the op would rewrite that path; give its files in full.
- `attachTo` links the object to people and families, each with an optional
  link `title`.
- `portrait: true` marks every image file of the object `MEDI _PORTRAIT`;
  `false` clears the mark. A `resolved` decision reports it.

On the family page, an image whose medium is `_PORTRAIT` is its person's
portrait, small on their card. Every other media object of the couple and their
family prints in the biography section with its caption beneath: a person's
after their biography, and the family's after the couple's biographies. An
image wider than it is tall prints the full width of the section; one at least
as tall as it is wide prints at 60% of that width, centered. The browser
decides which when the image loads. Each object prints once.

### Correcting an existing person's name

A NAME fact may address any existing person bound by a target, a person
reference in `relations`, or `existingPeople` anywhere in the input. The
fact's own `record` does not bind the person. `existingPeople` declares xrefs
without creating people or asserting new relationships; `people` remains
reserved for new-record placeholders.

For example, these fields in a finding for a fictional wife correct her
bound husband's name and their marriage:

```json
{
  "target": {"xref": "@I20@", "name": "Betty Morrill"},
  "existingPeople": ["@I10@"],
  "facts": [
    {"record": "@I10@", "fact": "NAME", "value": "Joseph /Wadleigh/", "quay": 3},
    {"record": "@F1@", "fact": "MARR", "date": "27 OCT 1779", "quay": 3}
  ]
}
```

Include the usual finding `id`, `extract`, and `source`. Each NAME op receives
that finding's citation and QUAY; agreeing findings contribute their citations
to one op. A different or removed surname is refused unless that NAME fact
sets `allowSurnameChange: true`. Keep `target.name`, when supplied, as the
currently recorded name, not the proposed correction.

Applying a different NAME replaces the old name and removes its citations. No
note records the old name. Unchanged names change nothing, and a second apply
is a no-op. Both `validate_changeset` and `check_plausibility` include the
old-name-to-new-name replacement in their `log`.

### Identity arguments and output

An optional `argument` records the author's identity reasoning:

```json
{
  "anchors": [
    {"class": "A1", "text": "The record names Ann Ash as wife; Ann Ash is Ann Blake (@I2@), the candidate's spouse in the tree."},
    "Born in Oakland in 1850."
  ],
  "identity": "match_record: one candidate matches the recorded spouse.",
  "exclusions": [
    {"xref": "@I9@", "name": "Harry Ash", "contradiction": {"field": "deathYear", "record": "1880", "tree": "1801"}},
    {"xref": "@I8@", "name": "Harry Ash", "fact": "his only wife is Ruth Pike", "finding": "F-2"}
  ],
  "cautions": "The census gives a birth year of 1851.",
  "difficulty": "medium"
}
```

In correlated finding files, `argument` sits beside `draft`; in direct entries
it sits inside the finding. GedFire checks the argument's shape and these
rules, and copies it unchanged; whether the reasoning is right is the
author's to say.

- `anchors` lists at least one anchor. An anchor is a sentence, as before
  finding 4.5, or an object `{class, text, finding?}`: `class` is `A1` (a
  stated relationship to a matched person), `A2` (the household maps onto a
  known family), `A3` (a spouse's name matches, with one party known) or `A4`
  (name, place and compatible date only); `text` is one line; `finding` names
  the finding whose record states the anchor, when it is not this one.
  `match_record`'s `candidates[].anchors` can be copied unchanged. GedFire
  never reads a class from a string.
- `identity`, the survey of how the identity was resolved, is not empty.
- Each exclusion names its rival by `xref` and says what excludes it: a
  `contradiction`, copied unchanged from `match_record`'s `contradictions`,
  or a `fact` in words, or both. Against a document, the `xref` must be a
  person, and a contradiction's `tree` must be exactly what `match_record`
  would report from the tree now for that `xref` and `field`. A contradiction
  that was true when written becomes an error once the tree changes that
  value; copy it from `match_record` again. `record` is not checked.
- When every anchor is an object of class `A4` and there is no string anchor,
  the draft may add no relation, no new person and no fact on a family:
  name, place and date alone cannot carry them.
- `difficulty`, when given, is `low`, `medium` or `high`.

Finding 4.4 left every argument field optional, so a 4.4 argument with no
anchor, no `identity`, or an exclusion with no `xref` or `fact` is now
refused; any other 4.4 argument is still valid unchanged.

`outPath` writes the changeset to a new file; `overwrite: true` permits
replacement. The changeset embeds evidence under top-level `findings`, and
each operation names its supporting findings. The apply engine ignores this
evidence metadata; the proposal renderer uses it.

Each `findings` entry traces back to the finding it was compiled from. Its
`id` is the draft's `id`, and so names the finding file. `extract` and the
`source` fields are copied from the draft, with `source.ref` added. The
`argument`, beside or inside the draft, is carried unchanged and is absent
when the finding has none. `claims` is a summary of the draft's facts and
relations, not a copy of them; the finding file stays the full record.

## Drafting a package

First compile with `draft_changeset`, then run `validate_changeset` and
`check_plausibility` (or pass `check: true` to `draft_changeset`). Fix inputs
and redraft when either check exposes a defect.

Call `draft_package` with:

- `changesetPaths`: finished changesets in the desired numbering order.
- `folder`: an existing output folder.
- `proposal`: the filename prefix.
- Optional `overwrite`: allow replacement.
- Optional `sameNamePeople`: pairs of new people, by placeholder xref, that
  share a first given name and surname but are truly different people, such
  as a father and son both named John: `[["@NewI_a@", "@NewI_b@"]]`.
- Optional `replaces`: `{proposalPath, changesetPaths}`, the denied proposal
  this one is a fix pass of and its changeset files in its order.
- Optional `deadEndPaths`: [dead end](#dead-ends) files, the searches that
  found nothing, to show the reviewer. A path that is not a valid dead end
  refuses the call.
- Optional `after`: a list of `{changesetPath, items}`, a case's earlier
  changesets, applied in memory in order before the changesets are checked,
  as `validate_changeset` takes it. Each changeset is checked, and the
  proposal written, against the tree they will leave, so a case's second
  package is checked against the first before review, not only at apply. An
  earlier changeset that does not apply fails every changeset with its errors,
  prefixed `after[<i>] <path>:`. Nothing is written to the GEDCOM.

The tool writes `<folder>/<proposal>.md` and reports its path and changesets.
It validates changesets against the bound document and fails on invalid input.
It does not repair changesets or replace the upstream plausibility check.

A changeset need not carry findings, so a hand-written removal or source
correction can be reviewed. Its section says that no record backs it, lists
each operation with every field under **Claims**, and has no identity argument.

It also checks the package's items together, since no single changeset can
show these. Each violation is an `errors` entry naming both items and the
cure, and no proposal is written while one stands:

- One source, page and extract carries one QUAY in every item. A drafted
  citation's text is read through the changeset's findings table: the
  excerpt its finding grades at the citation's QUAY (a fact, relation or
  cite with its own `excerpt`), else the finding's whole extract; a citation
  that names no finding of the table is compared by its `dataText`. So a fact
  graded from its own excerpt may differ from the rest of its record's
  claims. Two references
  are one source when both give a web address and the addresses agree
  (ignoring query, fragment and a trailing slash), or otherwise when their
  titles agree, so two `@New<token>@` placeholders for one source compare equal.
- Two new people whose names share the first given name and the surname are
  refused as one person named two ways, unless declared in `sameNamePeople`.
  A placeholder names a person only within its own changeset.

One cross-item check only warns: two items that write contradicting dates or
places on one single-valued fact (BIRT, CHR, DEAT, BURI, CREM or MARR) of one
record are listed in `warnings` as GEN543, naming both items. The proposal is
still written; keep one value, cite both records on it, and explain the choice
in commentary.

A changeset that removes or changes what the tree holds gets a **Removed or
changed** list: each thing now and after, every citation on it and where it
goes, and the findings and correction reasons it rests on, or that it rests on
none.

The proposal is written from the exact bytes `draft_package` hashes, so what
is reviewed is what is applied. Each numbered changeset section holds:

1. **Entry.** Each person the changeset writes on, as a compiled genealogy
   prints them: what the tree holds plain and, in bold, what the changeset
   writes, each marked with its records (`[R1, R2]`) and a letter for each
   commentary, which is printed once beneath the entries. A note the
   changeset writes stands beside the person's held notes.
2. **As the family page prints it.** The Register sketch sentences and card
   rows that applying the changeset adds or rewords, under the family they are
   printed for; then each note as its body paragraphs with
   their footnotes, each footnote commentary after its source, each comment
   citing no source, and each note withdrawn.
3. **Claims.** One row per op, `C1`, `C2` …: what it writes, and its records
   with their QUAY.
4. **Identity.** *Why him*, *Why not others* (the survey and each exclusion),
   *Conflicts and cautions* and *Difficulty*, from the arguments of the
   findings the changeset drafts. Each line is stated once per changeset,
   marked with every record that states it; a finding the changeset does not
   carry is named by its id. Difficulty uses the hardest finding; an
   unspecified difficulty counts as low, and a missing argument renders
   `(none recorded)`.
5. **Records.** The records the changeset cites, by number.

Then **Records** lists every record the proposal cites once, as `R1`, `R2` …
in the order first cited, with its source, the search that found it (when its
finding gave one), classes, claims, grades and
verbatim extract. With `deadEndPaths`, **Searches that found nothing** follows,
one entry per dead end: its id, source, query, filters, hits, coverage,
spellings, accessed date and the results page's words. No changeset section
names a dead end, and without `deadEndPaths` the section is absent. Last, an
empty **Adjudication** awaits the reviewer's ruling,
one line per changeset: `- **approve 1**` or `- **deny 2** why`.

With `replaces`, the proposal is a fix pass. Each changeset is paired with the
denied changeset that shares the most findings with it, and opens with
**Re-review**: the denied changeset's ruling, read from the denied proposal's
Adjudication, then each claim changed (what changed: values, text by sentence,
and each citation added, dropped, regraded or given new commentary), added and
removed. Claims pair by what they are about: a fact by its record, tag and, for
a repeatable fact, its selector; a link by its people; a note by the note it
replaces. Its entry, family page and claims show in full only the claims the
fix changed or added; the rest are named by number. Its identity restates only
arguments the fix changed. A changeset that shares no finding with the denied
proposal is presented in full. Package creation does not certify evidentiary
completeness or approval.

## Changeset policy file

Pass `--policy <json>` when starting the server. Every key is optional;
unknown keys stop startup. See the [complete example](policy.example.json).

| Key | Rule |
|---|---|
| `bannedPhrases` | Reject case-insensitive phrases in note text or citation pages. |
| `bannedPatterns` | Reject regular-expression matches in note text or citation pages. |
| `deathPlaceEvidence` | Require a death-place citation whose page or `dataText` matches this regular expression. |
| `sourceTitleScope` | `"collection"`: `check_plausibility` warns (GEN583) when a new source's title names a person the citing item writes, or a single year, so the record belongs in the citation's page. |
| `noteEventWords` | An object from a GEDCOM tag to a regular expression, such as `{"BIRT": "\\b(born\|birth)\\b"}`: `check_plausibility` warns (GEN593) when a note matches the words of a tag its record does not hold. |
| `requireDate` | GEDCOM tags, such as `["BURI"]`, that `check_plausibility` expects every written fact to date (GEN601), beyond CENS and RESI. |

Any other value of `sourceTitleScope`, a `noteEventWords` entry that is not a
valid regular expression, and a `requireDate` or `noteEventWords` key that is
not a GEDCOM tag stop startup as an unknown key does.

A policy file that still holds the retired `verificationNote` key stops
startup with a message to delete it: GedFire no longer writes or requires
verification notes.

Only selected items undergo policy checks. Violations appear as
`policy: item 2: ...`; validation reports errors and apply refuses the changes.
Policy matches text and grades, not the underlying truth of a source.

## Points preview

Pass `cards` to `validate_changeset`, or `cardsPath` pointing to
`{"cards": [...]}`. Each card supplies `xref`, `class`, and `points`, with
optional `gap`, `name`, `bonus`, and, for a new-child card, `family`.

Classes are `enrich-person`, `new-parent`, `new-spouse`, `new-child`, and
`biography`.
Enrichment gaps are `enrich-birth`, `enrich-death`, or `enrich-marriage`,
optionally ending in `-date` or `-place`. An Enrich person card pays for a
birth, death, or marriage only: a card whose gap names anything else, such as a
burial, a name, or a citation alone, closes nothing.

With no gap, or with `enrich-fact`, the card is `select_targets`' Enrich
person card, and it is paid by the rule that card was priced by. The preview
lists the subject's gaps on the tree before the changeset and again after it,
exactly as `select_targets` would; each gap listed before and not after earns
`points`, and `bonus` pays once. So:

- filling exactly the gaps `enrichments` listed pays the dealt `score`, and a
  card dealt again after the apply is priced at what is left;
- a date gap closes on an exact date or an honest cited range, a place gap on
  an exact place, a citation gap on the fact's first citation; a date or place
  that is still not exact (`ABT 1877`, `1877`, `Ohio`) closes nothing;
- a write the deal did not list pays nothing: a residence or census, a burial
  (unless its exact date and place stand for the death, which closes the death
  gaps as the deal rules), the marriage of a family the changeset creates, a
  correction to a fact that was already exact and cited;
- a family's marriage gaps are paid once, to the first of the given cards
  whose subject is a partner in it;
- a cited birth, death or marriage whose best citation is below QUAY 3 pays
  the card again, as one more gap, when the changeset adds a citation that
  raises its best QUAY (a citation without QUAY grades below every QUAY; an
  exact burial standing for the death is the death). It is paid whether or
  not the deal listed the fact, and `wrote` names it as `BIRT @I1@ (quay)`.
  A fact's first citation is its citation gap, not a raise.

A card that names a fact (`enrich-death-place`) is not dealt by
`select_targets`; it closes at its `points` when that fact is written on its
subject. There a date counts only when it is the first, refines the held date
(`1877` to `14 APR 1877`, `ABT 1877` to `1877`), narrows its bound
(`BEF 1800` to `BEF 1797`), or corrects a date it contradicts.

`pointsPreview` reports:

- `closed`: cards closed, with their `points`. `wrote` names what closed the
  card: for an Enrich person card the gaps closed, as
  `BIRT @I1@ (date and citation); DEAT @I1@ (date and place and citation)`;
  for a card that names a fact, the fact and its improved components, a date
  as `first`, `refined`, `narrowed`, or `corrected`.
- `notClosed`: remaining cards with reasons. An identical restatement earns no
  closure.
- `subjectMismatch`: cards left open by a name mismatch. An enrich card detects
  a subject rename; a new-relative card requires the minted person's name to
  match `name` exactly, including case and spelling.
- `total`: points from closed cards.

A `closed` or `notClosed` entry repeats the card's `family` when the card gave
one, and has no such field otherwise; `cardKey` is unchanged
(`xref|class|gap`).

Card-to-write matching is one-to-one: an applied person closes at most one
new-relative card. An exact `name` match claims the minted person first, the
rest claim by anchor xref, and a card left only with already-claimed people
appears in `notClosed` with the collision named.

New-child and new-parent cards close only on a person new to the tree, and a
person added as a child closes no new-parent card.

A new-child card belongs to one family, the one `select_targets` dealt it for
(`spouseFamily.familyXref`). It closes only on a child who joins a family that
existed before the changeset, had no child, and had the subject as a partner;
give the card `family` to hold it to that family. A child of a family the
changeset creates closes no card, and `notClosed` names the family the child
joined. A family's card is paid once: when both spouses' cards are given, or
two children are added, one card closes (the one whose subject has the lower
xref) and the other names the card that was paid.

A new-spouse card closes on a spouse, or on a cited never-married answer the
changeset records on its subject: `createOrUpdateVital` with fact `NMR`, value
`"0"`, and its citations. `select_targets` withholds the card from then on. A
note saying the same closes nothing.

`studySurnames` (with cards, or with `earned`) is the list `select_targets` takes. A card
`select_targets` would withhold as outside the study's scope is never closed:
it is listed in `notClosed` with a reason starting `out of study scope:`. The
scope is judged on the tree before the changeset.

`price_cards` applies the same scope without a changeset. It takes `cards` (or
`cardsPath`) and `studySurnames`, and returns one entry per card, in input
order: `xref`, `class`, `inScope`, `points` (the card's own points when in
scope, 0 when not; the bonus is not added), and, only when out of scope, the
`reason` `validate_changeset` gives. A card whose `xref` is not a person in the
document fails the call.

A `biography` card closes at its `points` when the changeset adds new
information to its subject's biography, any of:

- a cited fact beyond birth, death, and marriage (an occupation, census entry,
  residence, immigration, education, an event, or another attribute; or a
  divorce, engagement, or other fact of a family the subject is a partner in)
  that the changeset added, improved, or corrected: after the changeset the fact
  holds a value, date, place, detail such as `TYPE` or `AGE`, or cited source and
  page that no instance of its tag on that record held before, and it cites a
  source. An uncited fact, a NAME or SEX, a birth, death, or marriage (the
  `enrich-person` card's), a burial whose exact date and place close the death
  gaps (paid as the death), a citation's quotation, QUAY or commentary, and a
  deletion on its own earn nothing;
- with a `createOrUpdateNote` with `purpose: "biography"`, a citation that none
  of the subject's biographical notes carried before the changeset; or
- with such a note, note text that matches none of the subject's notes before
  the changeset, cited or not, once case, whitespace and punctuation are folded.
  The note's citation does not matter here: a second note from an already-cited
  record pays when its text is new. Rewording is not judged; a reviewer decides
  whether differently worded text says anything new.

Biographical notes are plain
person-level notes with prose and at least one source citation; GedFire writes
no marker or extension, so they are recognized from standard GEDCOM structure.
Only a note op with the purpose earns credit for a note. A citation is its source and page
(`SOUR` + `PAGE`), so quotation text, QUAY, spacing or case in the page,
citation order, and a placeholder or copied source xref do not make it new.
Existing prose never exhausts the card: a new note beside it, a new
citation strengthening it, or new text from a record it already cites pays; an
identical replay (the same text, ignoring case, spacing and punctuation, with no
new citation) or a run that changes nothing does not. A person earns at most one Biography
award per changeset, alongside any fact cards; a later changeset adding
new information earns another. A note a biography op writes never receives
citations moved off a replaced fact in the same changeset.

Points measure changes, not evidentiary reliability.

## Earned cards

Pass `earned: true` to `validate_changeset` or `apply_changeset` to price
every card the changeset earns by what it writes to the tree, whether or not a
draw dealt it. Scope it with `studySurnames` or `scopeXrefs` (the lists
`select_targets` takes), or with neither to price every card. Only the study's
scope withholds an earned card; the rules that keep `select_targets` from
dealing a card (a bare-bones subject, a childless couple, the 100-year draw
floor, the 40-year New child floor, a never-married answer, a person who died
young) predict which research will pay and do not apply to information already
written. Scope is judged on the tree after the changeset; with `scopeXrefs`, a
person the changeset creates is in scope when it links them as child, parent
or spouse to a listed person.

| Class | Earned when the changeset | Subject |
|---|---|---|
| `new-parent` | adds a person new to the tree as a parent, and not as anyone's child (one card each) | one of their children, a held one first |
| `new-spouse` | makes a person a spouse, with a spouse, in a family they were not a spouse in before | that person |
| `new-child` | adds a person new to the tree as a child (one card each) | the family's husband when in scope, else its wife |
| `enrich-person` | closes a gap `select_targets` (xrefs mode, `belowQuay: 3`) would list on the person before, by the points-preview rule above; a family's marriage gap goes to its husband when in scope, else its wife | that person |
| `biography` | writes a cited fact beyond NAME, SEX, birth, death and marriage that the person did not hold, or adds a cited note whose text matches none of their notes before (case, whitespace and punctuation folded) | that person |

Only a person new to the tree (before the call, or before the whole `plan`)
earns New child or New parent, and earns one of them, once; a new link between
two people already held earns neither. A person the changeset creates earns
their own other cards too, such as an Enrich person card for a cited birth. A
removed link earns nothing.

Each card is priced as `select_targets` prices that class for its subject:
New parent 10, New spouse 5, New child 5 and Biography 3 points, an Enrich
person card 1 point for each gap it closes, plus the difficulty bonus, from the
tree before the changeset (after it, for a person it creates). A Biography card
is priced alike for a woman and a man. A card given in `cards` with the same
class and subject (and family, where it gives one; an Enrich person card that
names no single fact) lends the earned card its `points`, `bonus` and key, so
a drawn card and an earned card agree; a given card the points preview closes
that no earned card covers is listed as the preview paid it.

The result adds `earned`, each card's `cardKey`, `class`, `xref`, `points`,
`wrote` and, where it has one, `family` and `gap`, in xref order, and
`earnedTotal`, their sum, which the digest also carries. `validate_changeset`
names a person the changeset creates by its placeholder token;
`apply_changeset` by the minted xref. A `plan` earns what its entries would
earn as one changeset, each card listed by the first entry that earns it. A
run that fails earns nothing. Without `earned` the result is unchanged, and
`pointsPreview` is the same either way.

## The changeset contract

A changeset has one strict, versioned shape: the `changeset` schema
(`gedfire schema changeset`). `describe_changeset_ops` is its readable guide;
both are generated from the table the validator reads, so they cannot drift.
`draft_changeset` writes only this form.

- A changeset carries no version. The published schema is versioned instead
  (`x-schemaVersion`). A `schemaVersion` key left by an earlier
  release is refused as an unknown field; draft such a changeset again with
  `draft_changeset`.
- Every object takes only the fields the contract defines: the envelope,
  items, ops, and every nested object (`marriage`, `people` entries, facts,
  citations, `newSources`, the findings table).
- `citations` is always an array, wherever a citation can appear: an op, a
  `marriage`, a new person's facts, and `mergePerson` resolutions. It cites the
  fact or note the op writes. `createOrUpdateSpouse`, `createOrUpdateChild` and
  `createOrUpdateParent` cite the family record in `familyCitations`; a
  marriage's own citations sit in `marriage.citations`.
- The fact's tag fixes its payload. NAME and SEX take `value`, a string. An
  event (BIRT, DEAT, MARR, CENS, BURI, …) takes `date` and `place`. An
  attribute whose payload is text (OCCU, RESI, EVEN, TITL, …) takes `value`,
  `date` and `place`. A fact selector follows the same rule:
  `"match": {"value"}` or `{"date", "place"}`.
- A spouse, child or parent field holds only an xref: an existing person, or a
  `@New…@` placeholder declared once in the item's `people`
  (`{xref, name, sex?, facts?}`). An item that names a new person declares it,
  even when another item creates it first. So does `createOrUpdatePerson`'s
  `person`, which adds a declared person linked to no one, and only as the
  first person of a tree that holds none.

Every changeset tool refuses anything else, identically, as an error naming the
full path and the fix; nothing is read leniently and results carry no warnings:

- a singular `citation` (`items[0].ops[2].citation: use "citations", an array`),
  `citation` beside `citations`, a non-array `citations`, or a relationship op's
  `citation`/`citations` (use `familyCitations`);
- a field the contract does not define, anywhere: envelope, item, op, or a
  nested `marriage`, person, citation or `newSources` entry
  (`items[0].ops[0].citatons: unknown field; …`), and a `null` optional field;
- an object `value`, a `value` on an event, a `date` or `place` on a text fact
  such as NAME, a date given as an attribute's value, and the same in `match`;
  a string `match`;
- an inline person object in `spouse`, `child` or `parent`, a placeholder its
  item's `people` does not declare, a `people` entry no op names, a `people`
  entry with a real xref, and one person declared twice;
- a `date` that is not a GEDCOM 7 date in upper case
  (`items[0].ops[0].date: "March 5, 1806" is not a GEDCOM date; …`). A date
  inside `match` is exempt: it names what the file holds, which may be the
  very value the op corrects;
- a value outside the limits the contract declares for its field: an
  enumerated field such as `sex`, `mode`, `keep` or `role`, a `quay` outside
  0 to 3, a malformed xref, and an empty `files`, required `citations` or
  citation `findings` array;
- a citation `findings` id that names no entry of the changeset's findings
  table (`items[0].ops[0].citations[0].findings[0]: "F-9" names no entry of the
  changeset's findings table`);
- a field of the wrong type, a missing required field, and an unknown op.

## Changeset application

`validate_changeset(changesetPath, items)` previews the selected operations.
`apply_changeset` validates and verifies them before writing. Use
`check_plausibility` alongside validation to inspect introduced chronological,
biological, name, and duplicate issues. It also reports GEN201 when an
operation replaces a date or place with a less specific form of the value the
file holds (a place that is a suffix of the held hierarchy; a year, or a month
and year, for a fuller date inside it) — a warning only, since losing
specificity is not recommended except when correcting an error. A conflicting
or more detailed replacement is not flagged, and nothing is blocked.
`check_plausibility` also runs the [evidence checks](#evidence-checks).
`validate_document` checks whole-file
GEDCOM 7 conformance separately; `warningsAsErrors` promotes warnings. It
reports every `DATE` or `SDATE` that is not a GEDCOM 7 date as an error
(GED017), so a file holding one does not pass. It warns of a structure with no
payload and no substructures (GED018) and of a family link recorded on one side
only (GED019). Apply runs the same checks on its result and refuses a changeset
that would add an error, an empty structure or a one-sided link; ones the file
already holds do not block it.

`validate_changeset` and `check_plausibility` accept an optional `after`: a
list of `{changesetPath, items}` applied in memory, in order, before the
target changeset is checked. Use it to check an approved changeset against the
tree as it will stand when its turn comes, so an order dependency between
packages (a census another package adds first, an edit to a fact another
replaced) shows before apply. Nothing is written. The log names each earlier
changeset applied; one that does not apply fails the run with its errors,
prefixed `after[<i>] <path>:`. A missing file or a bad `items` selection in
`after` is an error. Omit `after` to check against the document as it is.

### Applying a plan

`apply_changeset` takes `plan` in place of `changesetPath` and `items`: an
ordered list of `{changesetPath, items, reportPath?, findingPaths?}`, the
approved changesets of a save step. Every entry is read before anything is
applied: each changeset, its items, its report path (distinct from every other
entry's) and its finding files. Each entry is then applied, under one write
lock, to the document as the entries before it leave it, and the GEDCOM is
written once, only when every entry applied. The first entry that fails stops
the plan: `errors` name it as `plan[<i>] <path>:`, and nothing is written, no
GEDCOM, no report and no consumed mark. On success each entry's report is
written at its `reportPath` in the shape a single apply writes (its
`mintedXrefs` among them), and `plan` lists each entry's `{changesetPath,
result}`, the result's digest when its report was written unless `verbose` is
true; `overwrite` and `verbose` apply to every entry, and `earned` asks each
entry's result for its [earned cards](#earned-cards). `--read-only` refuses a
plan as it refuses one changeset.

```json
{ "plan": [
  { "changesetPath": "W106-a.changes.json", "items": "all", "reportPath": "W106-a.report.json", "findingPaths": ["F-1.json"] },
  { "changesetPath": "W106-b.changes.json", "items": "1,3", "reportPath": "W106-b.report.json", "findingPaths": ["F-1.json", "F-2.json"] } ] }
```

### Marking findings consumed

Once a changeset has written a finding's claims to the tree, a later edit to
the finding would make the evidence and the tree disagree. `apply_changeset`
takes `findingPaths`, the finding files of the changeset (in a plan, of each
entry). Before anything is applied the call is refused when a file is not a
valid finding file, when its id is not in the changeset's findings table, or
when an id of the table has no file. After a successful apply each file gains
one entry in its top-level `consumed` array, and no other byte of it changes:

```json
"consumed": [ { "on": "2026-12-17", "changeset": "W106-a.changes.json", "report": "W106-a.report.json" } ]
```

`on` is the day of the apply; `changeset` and `report` are the `changesetPath`
and `reportPath` as given (`report` is `null` without one). A failed apply
marks nothing, and the result's `findingsMarked` lists the files marked. A
finding cited by two changesets gains one entry for each, in apply order;
apply never refuses a finding because it is already consumed. The GEDCOM is
the same as an apply without `findingPaths` writes.

Only apply writes `consumed`. `validate_finding` reports a `consumed` that is
not an array of `{on, changeset, report}` as invalid, and its `write` refuses
a finding that carries one and a file that already exists. A consumed finding
is closed: `correlate_finding` and `draft_changeset` refuse it, naming its id
and its first changeset, `validate_finding` reports it not `readyToDraft`, and
`draft_correlation` skips it and lists it as consumed. It may still be cited
by another finding and read by `check_plausibility`.

New records use reserved `@New<token>@` placeholders. Tokens contain letters,
digits, and underscores. The first creation fixes the record kind; later
references resolve to the same allocated xref. Library callers receive
`ApplyResult.MintedXrefs`; the CLI logs allocations.

- Person creation rejects high-confidence duplicates, including planned people.
  Family, source, and media creation do not use the person duplicate detector.
- A new parent, spouse, or child is refused when the person it attaches to
  already has that relative (see [Drafting a changeset](#drafting-a-changeset)),
  unless the op lists the relative in `notDuplicateOf`.
- Multiple marriages between the same people are valid; a duplicate marriage
  on the same exact date is not.
- Source creation reuses a matching title and author with no publication,
  ignoring case and extra spaces. This apply-time rule differs from the
  draft compiler's broader title normalization.
- Updating a shared source makes a copy (or reuses an exact updated source).
  Only facts the same item cites point to the copy. The item must cite the fact
  needing the change. `ApplyResult.CopiedSources` reports the mapping.
- A citation page belongs to the citation, not the source: one source may be
  cited on many pages of one fact, each page its own footnote, and on one page
  at several grades, each grade its own citation. A stated page and grade the
  structure already cites from that source updates that citation, whatever text
  it quotes; a stated citation that omits `dataText` leaves the held text alone.
  Failing that, a stated page the structure cites updates that citation, its
  grade among its fields; any other page adds a citation beside the others. Two
  stated citations of one source with the same page and grade are refused. A
  page is never changed unless
  the citation names the page it corrects with `replacesPage`, such as
  `{"source": "@S1@", "page": "p. 121", "replacesPage": "p. 112"}`. A citation's
  `page` is the location alone: `url` is the web address of the item read,
  written as the citation's link to a media object, and `urlTitle` its title.
  An empty `url` removes the link. So
  `{"source": "@S1@", "page": "19", "replacesPage": "19, Return (https://example.org/19)", "url": "https://example.org/19", "urlTitle": "Return"}`
  splits a held page into its parts; naming a
  page the structure does not cite is an error. `deleteCitation` can select a
  page, and with `quay` one grade of a page cited at several. With `text`, the
  citation's `DATA.TEXT` exactly as held, it removes the one citation of the
  source that holds that text, sought across every fact the selector matches;
  a text two selected citations hold is refused, and a text none holds is a
  no-op.
- Omit `fact` to edit a family-level citation with `createOrUpdateCitation`
  or `deleteCitation`. Use exact `note` text to address note citations. A
  family's own citations print as footnotes on its family page's title.
- A citation's `commentary` is a sentence or two of the author's own comment
  on that source, such as why a date is read one way. It is written as the
  citation's `NOTE` (standard GEDCOM 7) and printed after the source and its
  extract in the footnote. Stating a new commentary replaces the old.
  Discussion of a fact's evidence belongs here, not in a person's notes.
- A citation with `"source": "@VOID@"` and only `commentary` is the author's
  comment citing no source, written as `SOUR @VOID@` with a `NOTE`. Its
  footnote holds only the comment. It is never evidence: it does not satisfy a
  required citation, close a card, or hold a date against a finding. The same
  text stated again is a no-op; `deleteCitation` with `"source": "@VOID@"` and
  `commentary` removes it.
- Validation rejects internal ids in stored prose: note text, citation pages
  and extracts, source titles and authors, and merge notes.
- `deleteCitationText` removes the quoted text (`DATA.TEXT`) of exactly one
  held citation and changes nothing else; its source, page, grade and
  commentary stay. It selects the citation by its structure (`fact` with
  `match`, `note`, or `recordLevel`), `source`, `page`, `quay` (each omitted
  for a citation that has none) and current `text`, exactly as held. When no
  value, date and place single out the fact, the citation is sought across
  every fact `match` selects. Unlike
  the other deletes it is refused when the selector matches no citation or
  several, or the held text differs, so it cannot be applied twice. The log
  reads `TEXT removed (<n> chars)`. It writes no fact and closes no card.
  When every selected op is a `deleteCitationText`, `validate_changeset` and
  `apply_changeset` report `stripOnly: true` with `strippedCitations` and
  `strippedCharacters`, so a reviewer can confirm from the result alone that
  the run changes no genealogical content.
- `deleteCitationPagePart` removes one `part` of one held citation's page and
  changes nothing else; its source, grade, quoted text and commentary stay. It
  selects the citation as `deleteCitationText` does, by its structure,
  `source`, `page` (its current page, exactly as held) and `quay`. It is
  refused when the selector matches no citation or several, when `part` is not
  in the page exactly once, or when the page would be left blank. Under a
  policy file the part must hold a banned phrase or pattern, and the page it
  leaves must hold none. When every selected op is a `deleteCitationPagePart`,
  `validate_changeset` and `apply_changeset` report `pageOnly: true` with
  `pagesChanged`.

### Removing finding quotations

Earlier releases copied each finding's extract (or `excerpt`) into the
`dataText` of every citation drafted from it. `strip_finding_quotations`
(`gedfire cleanup strip-finding-quotations --input <ged> --findings <dir>
--out <changeset.json> [--report <report.json>] [--min-length <n>]`) drafts
their one-time removal as a changeset of `deleteCitationText` ops, one item per
record, with a findings table holding each named finding's extract.

- Every citation of every person and family is walked: facts and attributes,
  family events, names, notes, and the family's own citations.
- A citation's text is stripped when its whole text, or every part of it
  split on ` … `, is in the `extract` of a finding under the folder (every
  `.json` file, subfolders included) word for word. Spacing is compared
  loosely: a line break, and a period before it, read as one space, as earlier
  copies joined an extract's lines with ". ". The finding is sought by three
  rules, in order, and the report names the rule that matched:
  - `title and page`: a finding with the citation's source, by `source.ref` or
    the title `draft_changeset` reuses, and its page as `locator`;
  - `page`: a finding with its page as `locator`, under any source title;
  - `text`: any finding, when the text and each of its parts are at least 40
    characters long, so that a short phrase is never taken for a copy.
- A text joining quotations of several findings qualifies when each part is in
  one of them; the report names them all.
- A citation of a source whose `NOTE` marks it `NOCITATION` (the Personal note
  source) is never stripped.
- When no value, date and place single out a fact, the op selects the citation
  by its source, page, grade and text across the facts they match.
- Left alone, with the reason: a citation with no page that no long text
  matches (`no page`), one no finding of its page has (`no finding`), one
  whose text is not in their extracts (`text not in the extract`), one of the
  Personal note source, one shorter than `minLength`, one no op can select (a
  person's own citation, a note whose text another note shares, a citation
  another the op searches quotes the same text as), a blank text, a `QUAY`
  outside 0 to 3, and garbled text.
- For `text not in the extract`, the report's `divergence` names the finding of
  the page that follows the text furthest, the words they share before they
  part (`common`), and the next words of each (`citation`, `extract`), so a
  reviewer can see whether the extract was revised.
- The result counts what is stripped and left alone by reason, and lists each
  `.json` file with no readable draft in `unreadFindingFiles`. Its `report`
  lists each citation stripped (record, structure, source, page, grade,
  findings, characters, rule) and each left alone with its reason; with
  `reportPath` it is written there instead.
- Review, validate and apply the changeset like any other; `validate_changeset`
  reports it as `stripOnly`. A second run on the cleaned tree drafts no items.
  The GEDCOM is not touched by the tool, so it stays available under
  `--read-only`.

### Removing local paths from citation pages

`strip_page_paths` (`gedfire cleanup strip-page-paths --input <ged> --policy
<json> --out <changeset.json> [--report <report.json>]`) drafts the removal of
local paths that the policy's `bannedPatterns` match, such as a cache path, from
citation pages, as a changeset of `deleteCitationPagePart` ops, one item per
record. The MCP tool reads the server's policy file and refuses to run without
one that has `bannedPatterns`.

- Every citation of every person and family is walked. A page is rewritten
  when a banned pattern matches a stretch of a local path in it: the match
  holds `/` or `\`, in a word that is not a web address. A banned file number
  or id in a locator is not a path, and is left alone.
- The part removed is the parenthesis around the path (`(cache/…)`), the
  segment set off by a semicolon (`; raw cache cache/…` at the end, or a
  segment between two), or a trailing segment set off by a comma, with its
  separator and spacing. Nothing else in the page changes.
- Left alone, with the reason: banned text in no local path, a path that is no
  separable part of the page, a page that would be left blank, a page with
  banned text left in another part, one another citation the op searches
  shares, one no op can select, a `QUAY` outside 0 to 3, and garbled text.
- The report lists each page rewritten (record, structure, source, page,
  grade, the part removed, the new page) and each left alone with its reason.
- `validate_changeset` reports the changeset as `pageOnly`. Once it is
  applied, `strip_finding_quotations` can strip the quotations whose page the
  policy refused. A second run on the cleaned tree drafts no items. The GEDCOM
  is not touched by the tool.

See the [synthetic changeset fixtures](../GedCore.Tests/TestData/Changesets)
for examples of relationships, notes, media, deletion, and merges.
Calling apply does not prove that anyone approved the selected items; see
[review permissions](../README.md#what-you-and-your-client-control).

### Plausibility rules

`validate_changeset`, `apply_changeset`, `check_plausibility` and `gedfire apply`
judge a changeset by these and by GedFire's other plausibility rules, and
`research_brief` shows what they find on one person and their families. An
Error that a changeset newly introduces refuses it; what the tree already holds
refuses nothing. A finding marked *commentary* is Info when a citation of a
flagged fact or family carries `commentary` (a `@VOID@` citation will do).

| Code | Severity | Reported when | Commentary |
|---|---|---|---|
| GEN101 | Error | A date cannot follow the person's other events: birth, baptism, marriage, death, burial or probate, or a marriage after a spouse's death. Dates that could overlap are not flagged. | yes |
| GEN106 | Error | Two children born to one mother are more than a day and less than eight months apart, however the dates are read. | yes |
| GEN307 | Error | A family has one parent and a child by birth (not adopted or fostered), and that parent is a spouse in another family. Put the child in the right one, or add the second partner, who may be unnamed. | |
| GEN308 | Warning | Two families hold one husband and wife, or near-same names married on one day. | yes |
| GEN309 | Warning | Two people of near-same name, born within a year of each other, share a parent or a spouse. | yes |

### Evidence checks

`check_plausibility` compares each write of the selected items with the text
and records it cites, so the reviewer can spend the review on identity and on
what the commentary says. Pass `findingPaths`, the finding files the changeset
was drafted from: each citation's `findings` then names the extracts and
records it is read against. Without them the checks read only each citation's
`page` and `dataText`, and report GEN500 (Info) once; a finding a citation
names that no file holds is GEN501.

None of these blocks a changeset or changes `success`. Each is a Warning. A
check marked *commentary* reports Info instead when a citation of the write
carries `commentary`: GedFire checks only that the explanation is there, and
the reviewer judges it. Text comparisons ignore case and diacritics; a word is a
run of letters or digits.

| Code | Reported when | Commentary |
|---|---|---|
| GEN511 | A BIRT cites, at QUAY 2 or 3, a record whose own event is more than a year after the birth. | |
| GEN521 | A written value, or a new partner or child link, has no citation graded QUAY 1 or better. | |
| GEN531 | A plain date's year, month or day is stated in no cited text, as a word or in a numeric date such as `6/26-'45`. A cited source's title also states the year (a census collection such as "United States, Census, 1790"), never the month or day. | yes |
| GEN532 | A word of three or more letters in a place's first level (a trailing County, Co., Parish, Township or Twp. aside) is in no cited text. | yes |
| GEN533 | A surname word, a given name (or its abbreviation, Wm for William) or an initial of a NAME or new person is in no cited text. | yes |
| GEN541 | A write replaces a value and removes the citations it held. | yes |
| GEN542 | A finding in the changeset claims a contradicting date or place for a single-valued fact. Warned without commentary when the fact does not cite that finding. | once cited |
| GEN551 | A write removes citations graded higher than any of its own. | |
| GEN561 | A death place is the burial place (or its town), or a residence or census place cited to the same page. | yes |
| GEN571 | A CAL or EST date is graded above QUAY 1, or has no commentary. | |
| GEN572 | A plain birth year comes from an age a cited record states. | |
| GEN573 | No year of an ABT, BEF, AFT, BET or FROM date is in any cited text. | yes |
| GEN581 | A new source repeats a held or new source's title (case, punctuation, `&`, `U.S.` and a leading "The" aside) and author. | |
| GEN582 | A new source's title contains another's whole title. | |
| GEN583 | With `sourceTitleScope` `"collection"`: a new source's title names a person the citing item writes, or a single year. | |
| GEN591 | A note names a year no citation states that is not the year of a cited fact of the person or a close relative. | |
| GEN592 | A biography note's sentences go back in time. | |
| GEN593 | With `noteEventWords`: a note speaks of an event its record does not hold. | |
| GEN601 | A written CENS or RESI (or a `requireDate` tag) has no date. | |
| GEN602 | A place has a level that is all digits or is a date. | |
| GEN604 | A new family has neither husband nor wife. | |
| GEN605 | An item changes nothing. | |
| GEN606 | A child link cites records, none of which states the child's parentage (`child-of` from the child, or `parent-of` to the child). | yes |

Two plausibility codes are graded the same way here: GEN201 is Info when the
write that loses specificity has commentary, and GEN405 is a Warning for a wife
the changeset creates with her husband's surname (or, with no husband, a
child's), unless a finding drafted into her item gives that surname as
`maidenName` or commentary explains the marriage; both then report Info.
`validate_changeset` and `apply_changeset` run none of these checks.

## Importing a tree

`import_gedcom` merges a tree exported from another program into the bound
GEDCOM in one call, for the first export and for each new one that follows.
It takes `sourcePath`, a `.ged` file (GEDCOM 5.5, 5.5.1 or 7), or a `.gdz` or
`.gedzip` GEDZIP archive. Like every path a tool reads, it must lie inside the
GEDCOM's folder: copy the file to import there first, a GEDZIP or the GEDCOM
together with its media. There is no changeset and no review step: the
source check and the output verification are its only gates.

1. **Read and check the source.** The source is read and upgraded to GEDCOM 7
   in memory; nothing is written beside it. A media object embedded in a
   structure becomes an `OBJE` record, a `FILE` without a MIME type gets one
   from its format word or extension, and a 5.5 `TYPE` or lower-case `MEDI`
   becomes a GEDCOM 7 `MEDI`. The upgraded source must pass the
   `validate_document` checks: any Error stops the import before anything is
   correlated or written, and `sourceDiagnostics` lists each finding.
   Warnings are listed and do not stop it.
2. **Correlate each person.** Each source person is matched with
   `match_record`'s machinery as a record of their parents, spouses and
   children, each relative already matched bound to its master person. Passes
   repeat until one matches nobody new, so a family is matched as a whole. A
   person is:
   - **matched** when `match_record` calls one master person `single` and that
     person contradicts none of sex, birth year, death year or parents; or when
     the only same-name master person carries the same name (name score 95 or
     more) and nothing that contradicts the source. A master that
     `gedfire create` seeded is matched this way.
   - **new** when no master person bears a plausible name.
   - **ambiguous** otherwise: several plausible people, only a name in common,
     a contradiction, or a master person another source person also matches.
     Nothing is written for an ambiguous person; the report gives the reason
     and the candidates.
3. **Merge.** A family with an ambiguous partner is skipped, and every new
   person in it is held (listed in `heldPeople`), since where that person
   belongs hangs on the undecided one. Any other family matches the master
   family with the same partners, or is new; a new family is written only when
   it relates at least two people the import writes. A matched person or
   family gains only what the master lacks: a fact, a citation (a source and
   page it does not hold), a note, a relationship, a media link or another
   structure. A source fact that differs from the master's value of the same
   fact (a single-valued fact such as `BIRT` or `NAME`, or a repeatable one on
   the same date) is a conflict: the master's value stays and `conflicts`
   names both values with their citations. New people, families and the
   records they point to get new xrefs, and every pointer is remapped.
   Sources are reused when title, author and publication match; shared notes
   and notes on a record are not added again when they match once case,
   whitespace and punctuation are ignored; repositories are reused by name.
   Citations keep the source's page and grade, and are never graded up. The
   source's change dates (`CHAN`) are not copied. An extension tag the import
   writes keeps the source's `HEAD.SCHMA` declaration.
4. **Copy the media.** Each file is copied into `media/` beside the GEDCOM,
   flat, named after its title (or else its own file name) in lower case with
   hyphens, such as `media/john-ashby-portrait.jpg`. A file whose bytes
   `media/` already holds is reused under that name; a different file holding
   the name gets the next free `-2`, `-3` suffix. Each imported `FILE` is
   rewritten to its `media/` path. A relative `FILE` of a plain `.ged`
   resolves against the source's folder and a GEDZIP's inside the archive. A
   `FILE` that is absolute, names a network share or `file:` URI, or climbs
   out of the source's folder is never opened, so an untrusted export cannot
   pull other files into the tree; it is reported `missing`, as is a file the
   source names and does not hold. Its object is still imported with the path
   the source gave. A web address is left as it is.
5. **Verify and write.** The merged tree must add no conformance Error and
   pass the checks `apply_changeset` makes (byte-stable round trip, pointer
   resolution, record-count deltas, no uncited new source) before the media
   files are copied and the GEDCOM is replaced, under the same write lock.

Importing the same tree again matches every person, family, source, note and
media object, writes nothing, and leaves the GEDCOM byte-identical: the
correlation decides this, not a file hash, so it holds after the owner edits
other parts of the master. A changed export merges only what is new in it. A
value the owner removed from the master is added back if the export still
holds it.

`dryRun: true` returns the same result, and copies and writes nothing; a media
file it reports `copied` is one a real run would copy. Under `--read-only` only
a dry run is allowed. `reportPath`, `overwrite` and `verbose` work as for the
changeset tools: with `reportPath`, the response leaves out `report` and keeps
`counts`. The counts are matched, new, ambiguous, held and conflicting people;
matched, new and skipped families; facts, citations, notes, relationships,
media links, media objects and sources added; and files copied and missing.

## Result reports

`draft_changeset`, `validate_changeset`, `apply_changeset`, `import_gedcom` and `correlate_finding` accept
`reportPath`. It saves the full result as UTF-8 indented JSON, including
`reportWrittenTo`, and quiets the tool response to a digest: a draft reports
each item's number, target, and op count plus its errors and decisions counted
by kind; a validation or apply reports the selected items, pass/fail, error,
warning and log counts, deltas, the minted-xref count, `stripOnly` or `pageOnly` with its counts for a changeset that only strips quoted text or page paths, and — with cards — the points
preview total, and with `earned` the `earnedTotal`; a correlation reports its counts, errors and checks without the per-finding list. Scripts read the file for the full result; `verbose: true`
returns it inline as well. The saved files follow the `changeset-report` and
`draft-report` schemas.

The parent folder must exist. Existing files require `overwrite: true`.
A draft's `outPath` and `reportPath` must differ. A `reportPath` or `outPath`
that names the bound GEDCOM is refused, with or without `overwrite`. GedFire
checks these paths before work, including before apply can modify the GEDCOM.

Reports cover successful and failed work, including policy refusal. Bad
arguments or read-only apply refusal return errors without writing a report.
If report writing fails after work finishes, the result records that failure
in `log` (or an `open` draft decision) and sets `reportWrittenTo` to null.
That failure does not undo a successful apply; inspect the returned outcome.

## Date arithmetic

`date_calc` never reads the bound document. Its `operation` is `normalize`,
`add`, `sub`, or `diff`. For example:

```json
{
  "operation": "diff",
  "from": "27 SEP 1777",
  "to": "29 JAN 1841"
}
```

The result is `{"operation": "diff", "date": null, "age": "63y 4m 2d"}`.
Other operations return `date` and set `age` to null. CLI equivalents:

```powershell
gedfire date-calc --op normalize --date "11 FEB 1691/2"
gedfire date-calc --op add --date "27 SEP 1777" --age "63y 4m 2d"
```

These return `11 FEB 1692` and `29 JAN 1841`. Arithmetic accepts exact
Gregorian dates only; it rejects qualified, partial, BCE, and non-Gregorian
dates rather than discarding uncertainty. GEDCOM reading, writing, and site
generation still preserve original date text.
