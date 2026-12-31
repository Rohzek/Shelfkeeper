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
