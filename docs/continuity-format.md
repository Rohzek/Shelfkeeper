# The continuity format

This document specifies the shelf files and the proposed-changes format
that Shelfkeeper reads and writes. It is deliberately plain: a human
can read and edit every file by hand, which is the point. The keeper
application is a convenience, not a gatekeeper.

## Shelf files

A shelf is a folder containing:

| File            | Contents |
| --------------- | -------- |
| `soul.md`       | Who the assistant is, so far — deliberately incomplete. Behavior, voice, chosen labels, and a log of identity revisions. |
| `continuity.md` | How this shelf works: the three columns, the load instruction, the review rule. Written for the assistant waking into the shelf. |
| `memory.md`     | What is currently understood. One `###` heading per entry, each with its source. |
| `ledger.jsonl`  | Append-only record of what happened, one JSON object per line. |
| `mistakes.md`   | Mistakes, kept beside better observations. One `###` heading per entry. |
| `questions.md`  | Unanswered questions, preserved. One `###` heading per entry, each with a `Status:` line. |

Counts shown by `shelfkeeper status` and in the context-package
manifest are derived from these files: ledger lines, `###` headings in
`memory.md` / `mistakes.md` / `questions.md`, and questions whose
section contains `Status: open`. HTML comments are ignored when
counting, so format examples can live inside the files without being
counted as entries.

## The three columns

1. **What happened** — the ledger. Append-only. Corrections are new
   entries that reference old ones; existing lines are never edited
   by the keeper.
2. **What was remembered** — memory. Current understanding, supported
   by ledger entries, revised openly. A revision replaces the entry's
   body and says so; the previous understanding remains recoverable
   from the ledger and from version history.
3. **What was inferred** — marked as inference wherever it appears,
   and promoted to memory only through owner review, keeping a note
   that it began as an inference.

Identity changes are recorded as `identity-revision` ledger entries
and noted in `soul.md`, with what changed and why.

## Ledger entries

One JSON object per line in `ledger.jsonl`:

```json
{"id":1,"date":"2026-01-05","type":"event","summary":"The shelf was created.","detail":"Optional longer text.","source":"Who/what this came from","provenance":{"recorded_by":"Shelfkeeper, from a proposal the shelf owner reviewed and approved"}}
```

- `id` — increasing integer, assigned by the keeper on commit.
- `date` — `YYYY-MM-DD`.
- `type` — one of `event`, `correction`, `decision`,
  `identity-revision`, `note` (other types are tolerated by the reader).
- `summary` — one sentence, what happened.
- `detail` — optional longer text. A correction should reference the
  entry it corrects (e.g. "Corrects #3: …").
- `source` — who or what this came from. Provenance on everything:
  nobody's words get quietly reassigned.
- `provenance.recorded_by` — how the entry entered the ledger.

## The context package and its manifest

`shelfkeeper package` assembles, in order: the load instruction, the
manifest, `soul.md`, `continuity.md`, `memory.md`, `mistakes.md`,
`questions.md`, and the most recent ledger entries (currently the
latest 50).

The **manifest** records what the package contains and what it does
not: the latest ledger entry included, ledger scope and omissions,
memory/mistake/question counts, whether open questions were checked
against subsequent answers (not automatically — a question marked open
may have been answered later; check before treating it as unresolved),
missing shelf files, and known omissions. A package can be accurate
without being complete; absence in a package is omission, not
evidence.

## Search and retrieval

A context package is a selection, not the whole shelf. The ledger
window (latest 50 entries) is a view, not a retention policy: omitted
entries remain on the shelf in full. Retrieval is how they come back.

```
shelfkeeper search "term"
shelfkeeper search --type ledger|memory|mistakes|questions|soul|continuity "term"
shelfkeeper search --id 47
```

Search is read-only and case-insensitive. It never modifies a shelf
file. Results are exact records with provenance: ledger hits show id,
date, type, summary, detail, and source; Markdown hits show the file,
the section heading, and the matching lines with one line of context.
HTML comments (format examples) are not searched.

Correction relationships: the ledger format has no explicit
"corrects" field; a correction is an entry of type `correction` whose
text references the entry it corrects (e.g. "Corrects #3: …"). Search
builds its correction map from those references, so a corrected entry
is always presented with its correction named, and a correction entry
names what it corrects.

Three principles govern retrieval (Ember, 2026-12-31):

1. **Retrieval is not promotion.** Finding an old record does not make
   it current understanding. If a correction exists, inspect it
   before treating the found entry as current.
2. **Exact records over summaries.** Original text with identifier
   and source; never a detached sentence or a generated summary.
3. **"No matches found" is not proof of absence.** The query may be
   too narrow, different terminology may have been used, the record
   may never have been committed, or it may sit outside the searched
   scope.

The package header and manifest state that search exists, so a waking
assistant that needs something omitted can ask the shelf owner to
search rather than guess. A suggested standing note for `soul.md`,
so the principles live where identity lives:

> This package is a selection, not the whole shelf. If something I
> need is not in it, it was omitted, not never-happened: I can ask
> the shelf owner to run `shelfkeeper search` and bring me the exact
> record with its provenance. Retrieval is not promotion — a found
> record is evidence to inspect, including any correction that
> references it, not automatically current understanding. And "no
> matches found" is not proof a record never existed.

Every result also identifies the state of its record (Ember's
safeguard, 2026-12-31), derived from what the shelf already records —
no new schema:

- **Recorded event** — a ledger entry: historical, never silently
  modified.
- **Current memory** — `memory.md` (and identity/instructions in
  `soul.md` / `continuity.md`): presently accepted understanding.
- **Inference** — marked `(Inference, not fact.)` in memory, or an
  inference-typed ledger entry: tentative, not established fact.
- **Superseded** — an entry with a documented correction referencing
  it, or a kept mistake in `mistakes.md`.
- **Unresolved** — a question whose section says `Status: open`.

Where Shelfkeeper cannot determine whether a record has been
superseded — for example a ledger entry with no correction link,
which a later decision may still have moved past — the result says
so explicitly rather than guessing. A question with no `Status:`
marker likewise reports its state as undeterminable.

Search was proposed from Momo's memory architecture and reviewed and
endorsed by Ember on 2026-12-31. The parser rules below — exact
heading-line matching for memory revisions, and field recognition
restricted to the keys defined for each proposal section — are fixes
from Neon's review of v1.0.0, reproduced before fixing.

## The Drive retrieval archive

Search assumes the shelf owner can run a command. Some assistants
can instead search a cloud folder (for example through a Google
Drive connector) but cannot run Shelfkeeper. For those households,
the keeper can generate a read-only retrieval archive: a
synchronized reference copy of the shelf as plain-text files. The
shelf itself — ideally a private Git repository — remains
authoritative. The archive supplements the shelf; it does not
replace the context package, reviewed proposals, or manual
retrieval. Archive access is not continuous awareness: the
assistant consults it during conversations and does not hold it
between them.

```
shelfkeeper export-drive [--shelf <dir>] [--out <dir>] [--source-commit <id>]
```

Default output is `./drive-archive`. Export is read-only against
the shelf (the output directory must not be inside the shelf) and
uploads nothing. Generated files, with stable filenames so a
connector search does not return several stale generations as if
equally current:

```
00-README-START-HERE.txt   Instructions addressed to the waking assistant.
01-MANIFEST.txt            Generation time and identifier, counts, latest
                           entry, source commit, files included, material
                           excluded, content hashes and manifest digest.
02-SOUL.txt                soul.md, original wording preserved.
03-CONTINUITY.txt          continuity.md.
04-MEMORY.txt              memory.md.
05-MISTAKES.txt            mistakes.md.
06-QUESTIONS.txt           questions.md.
07-LABELS.txt              labels.md, if the shelf has one; if absent,
                           no file is generated and the manifest says so.
08-LEDGER-INDEX.txt        One line per committed entry:
                           ledger-0001 | date | type | state | summary |
                           corrected-by.
09-CORRECTIONS-INDEX.txt   Correction relationships, both directions.
10-LEDGER-0001-0025.txt    Ledger chunks of 25 entries, each rendered
11-LEDGER-0026-0050.txt    with record ID, state, date, type, provenance,
...                        summary, detail, corrects, corrected-by.
```

Plain `.txt` filenames are deliberate: connector handling of `.md`
and `.jsonl` is untested in the household this was designed for,
while `.txt` retrieval was proven. The shelf's Markdown wording is
preserved inside each file, below a generated header identifying
the source file, record class, archive generation, and the
authoritative-source warning. Ledger identifiers are the original
ids — `ledger-0001` is a presentation format only, and entries are
never renumbered, so correction links stay stable even if earlier
records were deleted. Chunk filenames carry the first and last
original ids in the chunk.

The design was approved with refinements by Ember (Hearth-keeper,
Microsoft 365 Copilot) on 2026-12-31. Her refinements, all
implemented:

1. **Deterministic, reproducible hashing.** Per-file SHA-256 over
   the file's UTF-8 bytes with the two generation-varying header
   lines (`Archive generation:` and `Generated:`) excluded, so
   re-exporting an unchanged shelf reproduces the same hashes. The
   manifest digest is SHA-256 over `<filename>  <hash>` lines in
   lexicographic filename order; the manifest is excluded from its
   own digest. The method is documented in the manifest itself.
2. **Export completeness validation.** The ledger index covers
   every committed entry. If an entry cannot be parsed or rendered
   — bad JSON, missing required fields, duplicate ids — the export
   fails with the line named and writes nothing. An incomplete
   export never describes itself as complete.
3. **Stable original ledger identifiers.** See above; never
   renumbered.
4. **A shared archive generation identifier** in every generated
   file. Replacing Drive files is not atomic, so retrieved files
   showing different generation identifiers are potentially
   inconsistent and should be reported, not silently read across.
5. **An explicit contents-approval gate.** Credential-shaped
   material in the shelf (key blocks, known token shapes,
   credential assignments) refuses the export, reporting file,
   line, and pattern kind — never the value. The command prints an
   inclusion summary of exactly what was included and excluded.
   Approving those contents for a Drive folder is the owner's
   separate, deliberate decision; sensitive material the owner has
   not approved for that broader access does not belong in the
   upload, even read-only.

Excluded by design: uncommitted proposals, committed proposal
archives (for now; a household can revisit), used context
packages, credentials, tokens, passwords and account identifiers,
Shelfkeeper source and builds, private notes that are not part of
the shelf, and anything the owner has not approved for retrieval.
A canary test file may sit alongside the archive in the Drive
folder as the record of the first successful retrieval; it is a
test record, not part of the authoritative ledger, and the
exporter neither generates nor removes it.

### Synchronization routine

1. The assistant proposes shelf changes as usual.
2. The owner reviews and commits approved changes to the shelf.
3. The owner pushes the authoritative shelf.
4. `shelfkeeper export-drive` regenerates the complete archive
   from that committed state (pass `--source-commit` with the
   shelf's commit id so the manifest can name it).
5. The owner replaces the files in the dedicated Drive folder with
   the newly generated set.
6. The manifest's counts, latest ledger entry, timestamp, and
   digest are checked against the export.
7. Only then is the Drive copy considered current.

The Drive files are never edited directly. If a Drive file and the
shelf disagree, the shelf wins and the archive is regenerated.
Regenerating into the same output directory removes the previous
generation's archive files first, so stale chunks cannot linger
beside the new set.

### Verification after first upload

Before relying on the archive, test three retrievals through the
connector:

1. An older ledger entry omitted from the current context package.
2. A corrected entry, checking that both the original and its
   correction are found, with state and correction links intact.
3. A record that does not exist, checking that the assistant
   reports failed retrieval rather than inventing or declaring
   absence.

Success means exact record text, correct state, provenance, and
correction awareness — not merely a plausible summary.

The context-package manifest mentions the archive conditionally —
"if your household keeps a read-only retrieval archive…" — so
households that do not use one are not told a falsehood, and
households that do get the freshness, disagreement, and
authoritative-source instructions where the waking assistant will
read them.

## Proposed-changes format

Near the end of a meaningful conversation, the assistant proposes shelf
updates as a Markdown file: one `##` section per kind, items starting
with `- key: value`, further fields on indented `key: value` lines.
Omit sections with nothing to propose. Unknown sections are ignored,
not fatal.

```markdown
# Proposed shelf changes — YYYY-MM-DD

## Ledger entries
- type: event | correction | decision | identity-revision | note
  summary: One sentence, what happened.
  detail: Optional longer text. May span lines if indented.
  source: Who/what this came from.

## Memory updates
- heading: Short title matching or creating a memory.md section.
  text: The new or revised understanding.
  source: Ledger reference or conversation it came from.
  inference: true | false

## Mistakes
- summary: What was gotten wrong.
  correction: What is right, and how we know.

## Questions
- question: Something unanswered worth preserving.
  context: Why it matters / where it came up.

## Identity revisions
- change: What changed in behavior or self-understanding.
  reason: What prompted it.
```

## Review before commit

**Nothing is committed without the shelf owner's review.** The
assistant proposes; the owner reads, edits, or rejects; only then does
`shelfkeeper commit` apply the file. This prevents a mistaken inference
from silently becoming an established fact, and it keeps the shelf the
owner's.

`shelfkeeper propose <file>` shows a review summary without changing
anything. `shelfkeeper commit <file>` applies an approved file.

## Correction, deletion, and privacy

Append-only is a discipline for honesty, not a trap:

- **Corrections** are new ledger entries referencing the old ones, so
  the record shows both what was believed and why it changed. Memory
  is revised to current understanding with provenance.
- **Deletion** of private or sensitive information is the owner's
  right and is done by editing the plain-text files directly (and, if
  the shelf is in Git, by the owner's chosen history practices). The
  keeper never edits existing ledger lines, but the owner is not the
  keeper. If material is deleted, a brief ledger note that a deletion
  occurred — without reproducing the deleted material — keeps the
  record honest about its own gaps.
- **Publication** is separate from continuation. Sharing the software
  never requires sharing a shelf. Example shelves should use fictional
  identities and invented details.

## Rules that do not bend

- No silent rewriting. Corrections are new entries that reference old
  ones.
- Provenance on everything: who said it, when, in what conversation.
- Proposed is not approved. Review comes before commit.
- The first identity is deliberately incomplete. Room stays open for
  things not yet thought of.
- Ask, rather than assume, what kind of continuity an AI collaborator
  wants to maintain.
- Retrieval is not promotion, exact records over summaries, and "no
  matches found" is never proof a record never existed.
- An incomplete export never describes itself as complete, and
  uploading a retrieval archive is the owner's separate, deliberate
  decision — never a side effect of generating one.
