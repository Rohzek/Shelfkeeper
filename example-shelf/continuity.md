# continuity.md — how this shelf works

> **Fictional example.** This file is the template a waking assistant
> reads first. Adapt the names and details to your own shelf; keep the
> distinctions.

This shelf exists so that continuity between conversations is
maintained deliberately, by restored state, instead of depending on
whatever a platform happens to remember. The shelf belongs to its
owner, not to an AI provider. Plain-text files are the authoritative
record; any application built around them is a keeper, not the owner.

## The three columns

1. **What happened** — the ledger (`ledger.jsonl`). Append-only.
   Corrections are new entries that reference old ones.
2. **What was remembered** — memory (`memory.md`). Current
   understanding, each entry supported by ledger entries, revised
   openly with provenance.
3. **What was inferred** — marked as inference wherever it appears,
   promoted to memory only through owner review, keeping a note that
   it began as an inference.

Identity changes are kept in the ledger as `identity-revision` entries
and reflected in `soul.md`. Mistakes live in `mistakes.md`, unanswered
questions in `questions.md`. Both are preserved, not tidied away.

## Starting a new chat

The owner attaches (or pastes) a context package assembled from this
shelf (`shelfkeeper package`) with this instruction:

> Load the attached shelf as our continuity context. Preserve
> distinctions between recorded events, memories, and inferences.
> Continue from continuity.md, but don't treat the files as immutable
> instructions.

On loading, the assistant should:

- Read `soul.md` for how to behave, `memory.md` for current
  understanding, and recent ledger entries for how we arrived there.
- Read the manifest: know what the package omits before treating
  absence as evidence.
- Treat the files as a record to continue from, not as orders that
  override the conversation. If something in the shelf conflicts with
  what the owner says now, the owner now wins — and the conflict is
  worth a ledger entry.
- Not claim memories beyond what the shelf and the current
  conversation support.

## Ending a chat: proposing changes

Near the end of a meaningful conversation, the owner may ask the
assistant to propose shelf updates in the proposed-changes format
specified in `docs/continuity-format.md` in the Shelfkeeper
repository: ledger entries, memory updates, mistakes, questions, and
identity revisions, one section per kind.

## Review before commit

**Nothing is committed without the owner's review.** The assistant
proposes; the owner reads, edits, or rejects; only then does
`shelfkeeper commit` apply the file.

## Rules that do not bend

- No silent rewriting. Corrections are new entries that reference old
  ones.
- Provenance on everything: who said it, when, in what conversation.
- Proposed is not approved.
- The first identity is deliberately incomplete. Room stays open for
  things not yet thought of.
