# GedFire Agent Instructions

GedFire is an open-source .NET command-line tool for AI-assisted family-history research, developed publicly on GitHub and released under the MIT License. It keeps AI-generated findings in reviewable JSON changesets and applies approved operations through a validated GEDCOM document model.

## Repository Layout

- `GedCore/` contains the GEDCOM document model, parsers, formatters, conformance checks, GEDZIP support, and changeset application engine.
- `GedFire/` contains the `gedfire` CLI, MCP, static-site generator, exporters, and template lookup.
- `GedCore.Tests/` contains the xUnit test suite and synthetic GEDCOM and changeset fixtures.
- `docs/demo/` contains the fictional data used by the README walkthrough.
- Open MCP feature requests are kept outside this repository, in the sibling research repository at `../morrillonline/research/notes/gedfire-mcp-requests.md`. Check it when asked about requested or planned MCP features.

Keep domain behavior in `GedCore` when it does not depend on command-line or site-generation concerns. Keep argument parsing and user-facing command behavior in `GedFire`.

## Privacy And Test Data

- Never add a real person or identifier to source control, tests, issues, logs, or generated artifacts.
- Use synthetic people, places, sources, media, and identifiers in fixtures and examples.
- This application should never send information from the current GEDCOM file outbound to a third party.

## Living People

- Living people are restricted in exactly one place: when the web pages are written (`gedfire generate`). That is the only restriction.
- No other action is restricted for living people: reading, searching, matching, selecting targets, drafting, validating, applying, and exporting all work on the whole GEDCOM. A tool that shows or uses a living person's data is working as intended.
- Do not report that as a defect, and do not propose per-tool redaction or a privacy-aware view of the document.

## Build And Test

Use the .NET 10 SDK, and run commands from the repository root.

```powershell
dotnet build --nologo
dotnet test --nologo
```

During iteration, run the narrowest relevant tests, for example:

```powershell
dotnet test --nologo --filter FullyQualifiedName~ApplyTests
```

Before declaring that a change is ready to commit, run the full test suite to ensure no regressions.

## Engineering Conventions

- Prefer existing third party packages over reinventing the wheel.
- Follow clean coding principles and the SOLID principles: single responsibility, open/closed, Liskov substitution, interface segregation, and dependency inversion.
- Leave every class you touch a little cleaner than you found it: a clearer name, a smaller method, a removed duplicate or stale comment. Keep the cleanup proportionate to the change and covered by tests.
- Each class should have one well defined responsibility. 
- Avoid methods with high cyclomatic complexity. Introduce component methods. Replace a long argument list with one or two objects that carry the information.
- Use unit testing to prove correctness. Adhere to the principle of one unit test class per production class, and isolate the class under test from other classes as much as possible.
- Treat `@VOID@` as a valid, intentionally unresolvable pointer. It is distinct from a dangling xref, which is an error.
- `CHAN` stamps are applied only by `ChangesetApplier`, only to level-0 records actually mutated, and only after all operations succeed. Do not stamp elsewhere.
- Avoid testing with files. Production code should expose public methods that take a stream, and tests should exercise those stream overloads; only the very highest level of the call stack takes a file path and opens the stream for reading or writing.
- Test only through `public` types and members of the assembly under test. `InternalsVisibleTo` is strictly prohibited; if a behavior cannot be reached from the public surface, then you should wonder whether it has any purpose at all.

## Code Comments

- The best comment is no comment. Strive to make code simple, straightforward, and self explanatory.
- Comments must be short, no more than a line or two, and explain things that are not self explanatory. Help the future programmer to notice relationships and constraints.
- Never reference design documents or recount the origin story of how the next line came to exist. 

## Compatibility And Safety

- GEDCOM and GEDZIP files must conform to standards. Refer to the [FamilySearch GEDCOM 7 specification](https://gedcom.io/specifications/FamilySearchGEDCOMv7.html) for the latest standard. 
- Never take risks when modifying a GEDCOM file. Corrupting a file must be avoided. Use the validate routine when a corrupted file is suspected.
- GEDCOM extensions are allowed by the standard and so should be supported by this system.
- The standard structures are read from the tables in `GedCore/Resources/gedcom7/`; do not restate them in code.
- GedFire itself never writes GEDCOM extensions (no `_TAG` structures or `HEAD.SCHMA` entries of its own). Express GedFire's data with standard GEDCOM 7 structures, such as a plain person-level `NOTE` with source citations for biographical prose; keep tool-only metadata in changesets.
- Preserve GEDCOM record xrefs (such as `@I1@`) across all edits. Never renumber or reuse them; remove them only through an approved delete or merge.
- Every structure a GEDCOM file can hold has create, update and delete operations, whether or not GedFire wrote it. `CompletenessTests` lists them.
- A person's notes are part of their life story. The generated family web page follows the Register style, adapted to a web page. Never write anything into a `NOTE` that would not appear in a Register-style report: no change logs, no bookkeeping, no record of a replaced value.
- A fact that was wrong and has been corrected has no place in the genealogical record. Remove the old value and the citations that supported it; do not keep them in a note.
- With fixes and enhancements, make heavy use of unit tests to ensure correctness and no regressions.
- Always respect the MCP read-only option when enabled. "Read-only" means exactly one thing: the GEDCOM file is not modified. That is the only intent. Do not read more into the word, such as a rule that no tool may write any other file, and do not extend it to other behavior.

## File Paths

A path an MCP tool receives is untrusted: an agent can be steered by text in a GEDCOM, a web page or a finding. GedFire's tools therefore read and write only inside the GEDCOM's folder and its subfolders, never write over the GEDCOM, and refuse network, device, URI and alternate-stream paths. When you add or change code that takes a path:

- Resolve every path from a tool argument through `ToolPaths` (`GedFire/ToolPaths.cs`), built from the tool's GEDCOM path and passed in, before anything opens, tests, enumerates or creates it: `TryRead`/`TryReadAll` for reads, `TryWrite`/`TryWriteAll` for files written, `TryWriteFolder` for output folders. Never call `Path.GetFullPath`, `File.*` or `Directory.*` on a raw argument.
- A caller-named output file must be `.json`; pass another extension only when the tool builds the name itself (such as a `.md` proposal).
- Check derived paths too: files enumerated in an allowed folder, or read beside an allowed file, can be links that lead out of it.
- Resolve a media `FILE` payload only through `MediaPaths.ResolveWithin` or `MediaPaths.IsContainedRelative`; never open an absolute, network or `file:` payload.
- When refusing a path, say what to do instead, as `import_gedcom` does: copy the file into the GEDCOM's folder first.
- Command-line options the operator types, such as `--output`, are not tool arguments and are not confined, but must still pass `GedcomOverwriteGuard`.
- Tests put their files inside the GEDCOM's folder. A new path argument gets a test that a path outside the folder is refused with an error naming the field. Never weaken the rule to make a test pass.

## Web Page Style

- Generated web pages follow the style of *Evidence Explained* and the NEHGS Register (both built on the Chicago Manual of Style), adapted to a web page.

## Claude Directory Compliance

GedFire must always comply with the [Anthropic Software Directory Policy](https://support.claude.com/en/articles/13145358-anthropic-software-directory-policy), the [plugin pre-submission checklist](https://claude.com/docs/plugins/pre-submission-checklist), and the [MCP tool review criteria](https://claude.com/docs/connectors/building/review-criteria). Check every MCP change against them. In particular:

- Every tool advertises a `title`, `readOnlyHint` and `destructiveHint` that match what it does, and its name is at most 64 characters.
- A tool description states narrowly what the tool does and when to call it, and matches the behavior exactly: no unexpected functionality, no undelivered promises. Keep it crisp; detail belongs in the input schema's field descriptions.
- MCP documentation strings (tool and field descriptions) must be helpful but concise. Their tokens are paid for on every turn, so add words only when the clarity spares an agent enough confusion to be worth that cost.
- Never recount a change's origin story in them. When a change touches a description, rewrite the whole string rather than appending to it, and put option detail in the field it belongs to.
- Descriptions describe; they do not instruct. No hidden or encoded instructions, no directions to call outside software the user did not request, to avoid other tools, or to fetch behavioral instructions from elsewhere.
- Errors are specific and actionable, never generic. Responses are sized to the task; optional detail is opt-in.
- Collect only what a tool needs, never conversation data, chat history or Claude's memory, and send nothing to any third party.
- Keep credentials out of every file, examples included.
- Each read and write is its own tool; do not combine safe and unsafe operations behind one parameter.

## Documentation

Update `README.md`, command help, examples, and fixtures when user-visible commands or changeset behavior changes. Keep examples cross-platform where practical and ensure all example family data remains fictional.

## Git And Pull Requests

- Do not discard or rewrite changes made by other contributors.
- Run `git status` before starting a task; uncommitted changes on a synced `main` may be stale files overwriting committed work.
- Inspect `git status` and the intended diff before proposing a commit.
- Do not commit, push, merge, or create branches unless explicitly requested.
- Do not add `Co-authored-by` trailers to commit messages or attribution lines to pull request descriptions.
- Explain the behavior change, compatibility impact, and validation performed in pull requests.
- Ensure CI passes before merging.

## Maintainer Check-In Procedure

Run this procedure only when explicitly requested by the repository maintainer.

1. Review `git status` and the intended diff. Propose a commit message and wait for explicit approval of that exact message before committing.
2. Create and check out a descriptive working branch before committing, because `main` is protected. Never commit directly on local `main`:
   `git checkout -b <branch>`
3. Commit the approved changes, then push with upstream tracking:
   `git push -u origin <branch>`
4. If the push is rejected because the remote advanced, fetch and rebase the working branch on its remote base. Never force-push.
5. Open the pull request with GitHub CLI:
   `gh pr create --base main --title "<title>" --body "<summary>"`
6. Unless another merge method is requested, merge with a merge commit and remove the remote branch:
   `gh pr merge <number> --merge --delete-branch`
7. Sync and clean up the local repository:
   `git checkout main`
   `git pull --ff-only`
   `git branch -d <branch>`
   `git fetch --prune`

**PR merge:**
- Merging to `main` only runs CI's `test` job — no release happens automatically.
- Merge commit message stays terse: "Merge pull request #N from `<branch>`" + PR title, nothing more. Detail lives in the feature commit underneath it, not the merge commit.

**New tag / release:**
- Version = `VersionMajor.VersionMinor` (`Directory.Build.props`) + `BuildNumber`. `BuildNumber` isn't stored in the file — CI reads it from the tag's own last segment.
- Routine release: tag `vX.Y.<next-number>` on `main`, push it. No file edit needed unless deliberately bumping Major/Minor.
- Pushing a `v*` tag triggers CI's `release` job: retest, verify tag == computed project version, publish self-contained binaries (win-x64, linux-x64, osx-x64, osx-arm64), pack + push the NuGet tool, create the GitHub release with auto-generated notes.
- Never push a `v*` tag unless the maintainer explicitly requests a release.

**Local install / update:**
- `dotnet tool update --global gedfire` is the install path after a release.
- An access-denied failure on `.dotnet\tools\.store\gedfire\<old-version>` is normal: running `gedfire` MCP server processes hold the tool files. The expected fix is to find them (`Get-Process gedfire`), stop them by PID (`Stop-Process -Id <pid>`), and re-run the update. MCP clients respawn the server on their next tool call, picking up the new version.

