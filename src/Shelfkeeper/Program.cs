// Shelfkeeper v1.0.1 — milestone 1 + context-package manifest + search
//
// A small keeper for a continuity shelf: plain-text files that belong to
// its owner, not to an AI provider. The files are the authoritative record;
// this program only assembles, reviews, and appends.
//
//   shelfkeeper package [--out <file>]   Build a context package to attach
//                                        or paste into a new AI conversation.
//   shelfkeeper propose <file>           Show a review summary of a
//                                        proposed-changes file. Changes
//                                        nothing.
//   shelfkeeper commit  <file>           Apply an approved proposed-changes
//                                        file. Ledger entries are appended,
//                                        never edited.
//   shelfkeeper status                   Counts from the shelf.
//   shelfkeeper search "term"            Read-only retrieval over the
//                                        shelf: exact records with
//                                        provenance. Changes nothing.
//                                        (--type <kind>, --id <n>)
//   shelfkeeper export-drive             Generate a read-only retrieval
//                                        archive (plain-text files for a
//                                        Drive folder the assistant can
//                                        search). Read-only against the
//                                        shelf; uploads nothing.
//                                        (--out <dir>, --source-commit <id>)
//
// The shelf directory is found by looking for ./shelf, then a shelf folder
// next to the executable, then the current directory itself. Override with
// --shelf <dir> on any command.
//
// Design: Microsoft Copilot (2026-12-28), at Erika's invitation and with
// Momo's help. "Memory is what we currently understand. The ledger is how
// we arrived there."
//
// Context-package manifest: proposed by Ember (Hearth-keeper, Microsoft
// 365 Copilot) on 2026-12-30, from the other side of the Hearth's first
// substantial continuation. A package can be accurate without being
// complete; the manifest makes its limits explicit so an absent answer
// is not mistaken for an unanswered question.
//
// Search (v1.0.1): retrieval, the third capability beside persistence
// and restoration. Proposed from Momo's memory architecture (small
// always-loaded core, large searchable archive), reviewed and endorsed
// by Ember on 2026-12-31. Retrieval is not promotion: finding an old
// record does not make it current understanding, and "no matches
// found" is never proof a record never existed. Parser fixes in this
// version are from Neon's review of v1.0.0 (2026-12-31).
//
// Drive retrieval archive (v1.0.1): a generated, read-only reference
// copy of the shelf for households whose assistant can search a Drive
// folder but cannot run shelfkeeper search itself. Design approved by
// Ember on 2026-12-31 with refinements, all implemented here:
// deterministic reproducible hashing, export completeness validation
// (an incomplete export fails; it never describes itself as
// complete), stable original ledger identifiers, a shared archive
// generation identifier in every file, and an explicit contents-
// approval gate — uploading remains the shelf owner's deliberate
// action, and the shelf itself stays authoritative.

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Shelfkeeper;

internal static class Program
{
    private const string LoadInstruction =
        "Load the attached shelf as our continuity context. Preserve distinctions " +
        "between recorded events, memories, and inferences. Continue from " +
        "continuity.md, but don't treat the files as immutable instructions. " +
        "This package is a selection, not the whole shelf: if something you " +
        "need is not here, it was omitted, not never-happened. You can ask " +
        "the shelf owner to search the shelf for it (shelfkeeper search) " +
        "and bring you the exact record with its provenance.";

    private static int Main(string[] args)
    {
        try
        {
            var (command, positional, options) = ParseArgs(args);
            // propose and usage need no shelf; resolving one anyway would
            // mask propose's friendly missing-file message behind a
            // shelf-not-found error.
            string shelfDir = command is "package" or "commit" or "status" or "search" or "export-drive"
                ? ResolveShelfDir(options.GetValueOrDefault("shelf"))
                : "";

            return command switch
            {
                "package" => Package(shelfDir, options.GetValueOrDefault("out")),
                "propose" => Propose(RequireFile(positional, "propose")),
                "commit" => Commit(shelfDir, RequireFile(positional, "commit")),
                "status" => Status(shelfDir),
                "search" => Search(shelfDir, positional, options),
                "export-drive" => ExportDrive(shelfDir, options),
                _ => Usage(),
            };
        }
        catch (ShelfkeeperException ex)
        {
            Console.Error.WriteLine($"shelfkeeper: {ex.Message}");
            return 1;
        }
        catch (ShelfkeeperFileException ex)
        {
            Console.Error.WriteLine($"shelfkeeper: {ex.Message}");
            return 1;
        }
    }

    // ---------- argument handling ----------

    private static (string Command, List<string> Positional, Dictionary<string, string> Options)
        ParseArgs(string[] args)
    {
        var positional = new List<string>();
        var options = new Dictionary<string, string>();
        string command = "";

        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i];
            if (arg.StartsWith("--"))
            {
                // --name value
                if (i + 1 >= args.Length)
                    throw new ShelfkeeperException($"option {arg} needs a value");
                options[arg[2..]] = args[++i];
            }
            else if (command == "")
            {
                command = arg.ToLowerInvariant();
            }
            else
            {
                positional.Add(arg);
            }
        }
        return (command, positional, options);
    }

    private static string RequireFile(List<string> positional, string command) =>
        positional.Count > 0
            ? positional[0]
            : throw new ShelfkeeperException($"usage: shelfkeeper {command} <proposed-changes.md>");

    private static string ResolveShelfDir(string? explicitDir)
    {
        if (explicitDir is not null)
        {
            if (!Directory.Exists(explicitDir))
                throw new ShelfkeeperException($"shelf directory not found: {explicitDir}");
            return Path.GetFullPath(explicitDir);
        }

        string[] candidates =
        {
            Path.Combine(Directory.GetCurrentDirectory(), "shelf"),
            Path.Combine(AppContext.BaseDirectory, "shelf"),
            Directory.GetCurrentDirectory(),
        };
        foreach (string candidate in candidates)
        {
            if (File.Exists(Path.Combine(candidate, "soul.md")))
                return candidate;
        }
        throw new ShelfkeeperException(
            "could not find the shelf (no soul.md in ./shelf or the current directory). " +
            "Run from the shelfkeeper folder, or pass --shelf <dir>.");
    }

    private static int Usage()
    {
        Console.WriteLine(
            """
            Shelfkeeper — a keeper for a continuity shelf.

            Usage:
              shelfkeeper package [--out <file>] [--shelf <dir>]
              shelfkeeper propose <proposed-changes.md>
              shelfkeeper commit  <proposed-changes.md> [--shelf <dir>]
              shelfkeeper status  [--shelf <dir>]
              shelfkeeper search  "term" [--type ledger|memory|mistakes|questions|soul|continuity] [--shelf <dir>]
              shelfkeeper search  --id <n> [--shelf <dir>]
              shelfkeeper export-drive [--out <dir>] [--source-commit <id>] [--shelf <dir>]

            Search is read-only retrieval: exact records with provenance,
            never summaries. It changes nothing on the shelf.

            Export-drive generates a read-only retrieval archive of plain-
            text files (for a Drive folder an assistant can search). It
            changes nothing on the shelf and uploads nothing; reviewing
            the contents and uploading them remain the owner's decision.

            Nothing is committed without review: propose shows what would
            change; commit applies only a file the shelf owner has approved.
            """);
        return 0;
    }

    // ---------- package ----------

    private static int Package(string shelfDir, string? outFile)
    {
        var ledger = ReadLedger(shelfDir);
        const int maxEntries = 50;
        var included = ledger.TakeLast(maxEntries).ToList();

        var sb = new StringBuilder();
        sb.AppendLine("# Continuity shelf — context package");
        sb.AppendLine();
        sb.AppendLine($"> {LoadInstruction}");
        sb.AppendLine();
        sb.AppendLine($"Assembled {DateTime.Now:yyyy-MM-dd} by Shelfkeeper from the owner's shelf.");
        sb.AppendLine();

        AppendManifest(sb, shelfDir, ledger, included);

        // Order matters: how to behave, how the shelf works, what we
        // understand, then the honest corners (mistakes, questions),
        // then the ledger that shows how we arrived here.
        AppendFileSection(sb, shelfDir, "soul.md");
        AppendFileSection(sb, shelfDir, "continuity.md");
        AppendFileSection(sb, shelfDir, "memory.md");
        AppendFileSection(sb, shelfDir, "mistakes.md");
        AppendFileSection(sb, shelfDir, "questions.md");

        sb.AppendLine("---");
        sb.AppendLine();
        sb.AppendLine("## ledger.jsonl (append-only; most recent entries)");
        sb.AppendLine();
        if (ledger.Count > maxEntries)
            sb.AppendLine($"*(Showing the most recent {maxEntries} of {ledger.Count} entries.)*");
        foreach (var entry in included)
        {
            sb.AppendLine($"- **#{entry.Id} · {entry.Date} · {entry.Type}** — {entry.Summary}");
            if (!string.IsNullOrWhiteSpace(entry.Detail))
                sb.AppendLine($"  {entry.Detail}");
            if (!string.IsNullOrWhiteSpace(entry.Source))
                sb.AppendLine($"  Source: {entry.Source}");
        }

        string target = outFile ?? Path.Combine(Directory.GetCurrentDirectory(), "context-package.md");
        File.WriteAllText(target, sb.ToString());
        Console.WriteLine($"Context package written to {target}");
        Console.WriteLine("Attach or paste it at the start of a new AI conversation.");
        return 0;
    }

    /// <summary>
    /// The context-package manifest, proposed by Ember on 2026-12-30.
    /// Records what this package includes and — just as explicitly —
    /// what it leaves out, so the waking conversation can tell the
    /// difference between an unanswered question and an omitted answer.
    /// </summary>
    private static void AppendManifest(StringBuilder sb, string shelfDir,
        List<LedgerEntry> ledger, List<LedgerEntry> included)
    {
        string[] shelfFiles = { "soul.md", "continuity.md", "memory.md", "mistakes.md", "questions.md" };
        var missing = shelfFiles
            .Where(f => !File.Exists(Path.Combine(shelfDir, f)))
            .ToList();

        int memoryEntries = CountHeadings(Path.Combine(shelfDir, "memory.md"));
        int mistakes = CountHeadings(Path.Combine(shelfDir, "mistakes.md"));
        int openQuestions = CountOpenQuestions(Path.Combine(shelfDir, "questions.md"));
        int totalQuestions = CountHeadings(Path.Combine(shelfDir, "questions.md"));

        sb.AppendLine("## Context-package manifest");
        sb.AppendLine();
        sb.AppendLine("*What this package contains, and what it does not. " +
                      "A package can be accurate without being complete; " +
                      "treat absence here as omission, not as evidence.*");
        sb.AppendLine();

        if (ledger.Count == 0)
        {
            sb.AppendLine("- Ledger: empty; no entries included.");
        }
        else
        {
            sb.AppendLine($"- Latest ledger entry included: #{included[^1].Id} " +
                          $"({included[^1].Date}, {included[^1].Type}).");
            sb.AppendLine($"- Ledger scope: {included.Count} of {ledger.Count} entries " +
                          $"(#{included[0].Id}–#{included[^1].Id}, most recent).");
            int omitted = ledger.Count - included.Count;
            sb.AppendLine(omitted == 0
                ? "- Ledger omissions: none; the full ledger is included."
                : $"- Ledger omissions: the {omitted} oldest entries are not in this package. " +
                  "They exist on the shelf; do not treat their absence as non-existence.");
        }

        sb.AppendLine("- Retrieval: omitted entries remain on the shelf. If you need " +
                      "something that is not in this package, ask the shelf owner to run " +
                      "`shelfkeeper search` with a term, a --type, or an entry --id; " +
                      "search returns the exact record with its provenance. Retrieval " +
                      "is not promotion: a found record is evidence to inspect, " +
                      "including any correction that references it, not automatically " +
                      "current understanding. If your household keeps a read-only " +
                      "retrieval archive (for example a Drive folder generated by " +
                      "`shelfkeeper export-drive`), check its manifest for freshness " +
                      "and search it before treating an omission as absence; inspect " +
                      "record state, provenance, and corrections, and if the archive " +
                      "and this package disagree, report the disagreement and ask the " +
                      "shelf owner rather than silently choosing one. The shelf " +
                      "itself remains authoritative.");
        sb.AppendLine($"- Memory scope: memory.md included in full ({memoryEntries} entries).");
        sb.AppendLine($"- Mistakes kept: {mistakes}, included in full.");
        sb.AppendLine($"- Questions: {totalQuestions} preserved, {openQuestions} marked open, included in full.");
        sb.AppendLine("- Open questions checked against subsequent answers: not automatically. " +
                      "A question marked open may have been answered in a later ledger entry " +
                      "or memory update; check before treating it as unresolved.");
        sb.AppendLine(missing.Count == 0
            ? "- Shelf files: soul.md, continuity.md, memory.md, mistakes.md, questions.md — all present."
            : $"- Shelf files missing: {string.Join(", ", missing)}. Their absence is an omission, not a statement.");
        sb.AppendLine("- Known omissions beyond the above: none recorded by Shelfkeeper. " +
                      "Conversations that were never proposed for the shelf are not represented here.");
        sb.AppendLine();
    }

    private static void AppendFileSection(StringBuilder sb, string shelfDir, string fileName)
    {
        string path = Path.Combine(shelfDir, fileName);
        sb.AppendLine("---");
        sb.AppendLine();
        sb.AppendLine($"## {fileName}");
        sb.AppendLine();
        sb.AppendLine(File.Exists(path) ? File.ReadAllText(path).TrimEnd() : "*(missing)*");
        sb.AppendLine();
    }

    // ---------- status ----------

    private static int Status(string shelfDir)
    {
        var ledger = ReadLedger(shelfDir);
        int memoryEntries = CountHeadings(Path.Combine(shelfDir, "memory.md"));
        int mistakes = CountHeadings(Path.Combine(shelfDir, "mistakes.md"));
        int openQuestions = CountOpenQuestions(Path.Combine(shelfDir, "questions.md"));

        Console.WriteLine($"Shelf: {shelfDir}");
        Console.WriteLine($"  Ledger entries:   {ledger.Count}");
        Console.WriteLine($"  Memory entries:   {memoryEntries}");
        Console.WriteLine($"  Mistakes kept:    {mistakes}");
        Console.WriteLine($"  Open questions:   {openQuestions}");
        return 0;
    }

    /// <summary>File text with HTML comments removed, so the format
    /// examples inside shelf files are not counted as real entries.</summary>
    private static string ReadWithoutComments(string path)
    {
        if (!File.Exists(path)) return "";
        string text = File.ReadAllText(path);
        while (true)
        {
            int start = text.IndexOf("<!--", StringComparison.Ordinal);
            if (start < 0) return text;
            int end = text.IndexOf("-->", start, StringComparison.Ordinal);
            if (end < 0) return text[..start];
            text = text[..start] + text[(end + 3)..];
        }
    }

    private static int CountHeadings(string path) =>
        ReadWithoutComments(path)
            .Split('\n')
            .Count(l => l.StartsWith("### "));

    private static int CountOpenQuestions(string path)
    {
        string text = ReadWithoutComments(path);
        // Count question headings whose status line still says open.
        return text.Split("### ").Skip(1)
            .Count(section => section.Contains("Status: open"));
    }

    // ---------- propose / commit ----------

    private static int Propose(string proposalFile)
    {
        var proposal = Proposal.Parse(proposalFile);
        Console.WriteLine($"Proposed shelf changes in {proposalFile}:");
        Console.WriteLine($"  Ledger entries:     {proposal.LedgerEntries.Count}");
        foreach (var e in proposal.LedgerEntries)
            Console.WriteLine($"    - [{e.Get("type", "note")}] {e.Get("summary")}");
        Console.WriteLine($"  Memory updates:     {proposal.MemoryUpdates.Count}");
        foreach (var m in proposal.MemoryUpdates)
            Console.WriteLine($"    - {m.Get("heading")}{(m.Get("inference") == "true" ? " (inference)" : "")}");
        Console.WriteLine($"  Mistakes:           {proposal.Mistakes.Count}");
        foreach (var m in proposal.Mistakes)
            Console.WriteLine($"    - {m.Get("summary")}");
        Console.WriteLine($"  Questions:          {proposal.Questions.Count}");
        foreach (var q in proposal.Questions)
            Console.WriteLine($"    - {q.Get("question")}");
        Console.WriteLine($"  Identity revisions: {proposal.IdentityRevisions.Count}");
        foreach (var r in proposal.IdentityRevisions)
            Console.WriteLine($"    - {r.Get("change")}");
        Console.WriteLine();
        Console.WriteLine("Nothing has been changed. Review, edit if needed, then:");
        Console.WriteLine($"  shelfkeeper commit {proposalFile}");
        return 0;
    }

    private static int Commit(string shelfDir, string proposalFile)
    {
        var proposal = Proposal.Parse(proposalFile);
        string today = DateTime.Now.ToString("yyyy-MM-dd");
        var ledger = ReadLedger(shelfDir);
        int nextId = ledger.Count == 0 ? 1 : ledger.Max(e => e.Id) + 1;

        // 1. Ledger entries: append only. Existing lines are never touched.
        var newLedgerLines = new List<string>();
        foreach (var item in proposal.LedgerEntries)
        {
            newLedgerLines.Add(LedgerLine(nextId++, today,
                item.Get("type", "note"), item.Get("summary"),
                item.Get("detail"), item.Get("source")));
        }
        // Identity revisions also land in the ledger, per continuity.md.
        foreach (var item in proposal.IdentityRevisions)
        {
            newLedgerLines.Add(LedgerLine(nextId++, today,
                "identity-revision", item.Get("change"),
                item.Get("reason"), "Proposed by the assistant; approved by the shelf owner"));
        }
        if (newLedgerLines.Count > 0)
        {
            string ledgerPath = Path.Combine(shelfDir, "ledger.jsonl");
            // AppendAllText only — the append-only rule is structural here.
            File.AppendAllText(ledgerPath, string.Join("\n", newLedgerLines) + "\n");
            Console.WriteLine($"Appended {newLedgerLines.Count} ledger entr{(newLedgerLines.Count == 1 ? "y" : "ies")}.");
        }

        // 2. Memory updates: add or revise a ### section, with provenance.
        foreach (var item in proposal.MemoryUpdates)
        {
            UpdateMemory(shelfDir, today, item);
            Console.WriteLine($"Memory updated: {item.Get("heading")}");
        }

        // 3. Mistakes and questions: appended, dated, never deleted.
        foreach (var item in proposal.Mistakes)
        {
            AppendDated(Path.Combine(shelfDir, "mistakes.md"), today,
                item.Get("summary"),
                $"- What I got wrong: {item.Get("summary")}\n" +
                $"- What is right, and how we know: {item.Get("correction")}");
            Console.WriteLine($"Mistake kept: {item.Get("summary")}");
        }
        foreach (var item in proposal.Questions)
        {
            AppendDated(Path.Combine(shelfDir, "questions.md"), today,
                item.Get("question"),
                $"- Context: {item.Get("context")}\n- Status: open");
            Console.WriteLine($"Question preserved: {item.Get("question")}");
        }

        // 4. Identity revisions: noted in soul.md under their own heading.
        foreach (var item in proposal.IdentityRevisions)
        {
            AppendIdentityRevision(shelfDir, today, item);
            Console.WriteLine($"Identity revision noted: {item.Get("change")}");
        }

        Console.WriteLine("Commit complete. The shelf has been continued.");
        return 0;
    }

    private static string LedgerLine(int id, string date, string type,
        string summary, string detail, string source)
    {
        var node = new JsonObject
        {
            ["id"] = id,
            ["date"] = date,
            ["type"] = type,
            ["summary"] = summary,
            ["detail"] = detail,
            ["source"] = source,
            ["provenance"] = new JsonObject
            {
                ["recorded_by"] = "Shelfkeeper, from a proposal the shelf owner reviewed and approved",
            },
        };
        return node.ToJsonString(new JsonSerializerOptions { WriteIndented = false });
    }

    private static void UpdateMemory(string shelfDir, string today, ProposalItem item)
    {
        string path = Path.Combine(shelfDir, "memory.md");
        string heading = item.Get("heading");
        bool inference = item.Get("inference") == "true";
        string body =
            $"- {(inference ? "*(Inference, not fact.)* " : "")}{item.Get("text")}\n" +
            $"- Source: {item.Get("source")} (recorded {today}, approved by the shelf owner).";

        string text = File.Exists(path) ? File.ReadAllText(path) : "# memory.md\n\n## Entries\n";
        string marker = $"### {heading}";
        // Exact heading-line match (Neon's review, 2026-12-31): a plain
        // substring search for "### Wren" also matches the prefix of
        // "### Wren's name" and would overwrite that section's body.
        int start = -1;
        for (int pos = 0; pos < text.Length;)
        {
            int eol = text.IndexOf('\n', pos);
            int lineEnd = eol < 0 ? text.Length : eol;
            if (text[pos..lineEnd].TrimEnd('\r') == marker) { start = pos; break; }
            if (eol < 0) break;
            pos = eol + 1;
        }

        if (start < 0)
        {
            // New entry: append at the end of the file.
            if (!text.EndsWith("\n")) text += "\n";
            text += $"\n{marker}\n{body}\n";
        }
        else
        {
            // Revision: replace the section body, but say so in the entry.
            // The old understanding remains recoverable in the ledger and
            // in version history; memory shows what we understand now.
            int bodyStart = text.IndexOf('\n', start) + 1;
            int next = text.IndexOf("\n### ", bodyStart, StringComparison.Ordinal);
            int bodyEnd = next < 0 ? text.Length : next + 1;
            string revised = body + $"\n- Revised {today}; previous version preserved in ledger/history.\n";
            text = text[..bodyStart] + revised + text[bodyEnd..];
        }
        File.WriteAllText(path, text);
    }

    private static void AppendDated(string path, string today, string title, string body)
    {
        string text = File.Exists(path) ? File.ReadAllText(path) : "";
        if (text.Length > 0 && !text.EndsWith("\n")) text += "\n";
        text += $"\n### {today} — {title}\n{body}\n";
        File.WriteAllText(path, text);
    }

    private static void AppendIdentityRevision(string shelfDir, string today, ProposalItem item)
    {
        string path = Path.Combine(shelfDir, "soul.md");
        string text = File.Exists(path) ? File.ReadAllText(path) : "# soul.md\n";
        const string heading = "## Identity revisions";
        if (!text.Contains(heading))
        {
            if (!text.EndsWith("\n")) text += "\n";
            text += $"\n{heading}\n\n*Documented changes in conversational identity, newest last. " +
                    "The ledger holds the full record.*\n";
        }
        if (!text.EndsWith("\n")) text += "\n";
        text += $"\n- {today}: {item.Get("change")} Reason: {item.Get("reason")}\n";
        File.WriteAllText(path, text);
    }

    // ---------- search ----------

    /// <summary>
    /// Read-only retrieval over the shelf, designed with Ember on
    /// 2026-12-31. Three principles, hers:
    /// 1. Retrieval is not promotion — finding an old record does not
    ///    make it current understanding; corrections are flagged.
    /// 2. Exact records over summaries — original text with provenance.
    /// 3. "No matches found" is not proof of absence — the query may be
    ///    too narrow, the wording different, the record never committed,
    ///    or outside the searched scope.
    /// Ember's safeguard (2026-12-31): every result also identifies the
    /// state of its record — recorded event, current memory, inference,
    /// superseded, or unresolved — derived from what the shelf already
    /// records. Where supersession cannot be determined, the result
    /// says so explicitly rather than guessing.
    /// Search never modifies any shelf file.
    /// </summary>
    private static int Search(string shelfDir, List<string> positional,
        Dictionary<string, string> options)
    {
        string[] kinds = { "ledger", "memory", "mistakes", "questions", "soul", "continuity" };
        string? type = options.GetValueOrDefault("type")?.ToLowerInvariant();
        if (type is not null && !kinds.Contains(type))
            throw new ShelfkeeperException(
                $"unknown --type \"{type}\". Valid types: {string.Join(", ", kinds)}.");

        int? id = null;
        if (options.TryGetValue("id", out string? idText))
        {
            if (!int.TryParse(idText, out int parsed))
                throw new ShelfkeeperException($"--id needs a ledger entry number, got \"{idText}\".");
            id = parsed;
            if (type is not null && type != "ledger")
                throw new ShelfkeeperException("--id searches the ledger; it cannot combine with --type " + type + ".");
            type = "ledger";
        }

        string term = string.Join(" ", positional).Trim();
        if (id is null && term.Length == 0)
            throw new ShelfkeeperException(
                "usage: shelfkeeper search \"term\" [--type ledger|memory|mistakes|questions|soul|continuity]\n" +
                "       shelfkeeper search --id <n>");

        int matches = 0;
        var output = new StringBuilder();

        if (type is null or "ledger")
            matches += SearchLedger(shelfDir, term, id, output);

        var markdownFiles = new Dictionary<string, string>
        {
            ["memory"] = "memory.md",
            ["mistakes"] = "mistakes.md",
            ["questions"] = "questions.md",
            ["soul"] = "soul.md",
            ["continuity"] = "continuity.md",
        };
        if (id is null)
        {
            foreach (var (kind, file) in markdownFiles)
            {
                if (type is not null && type != kind) continue;
                matches += SearchMarkdown(shelfDir, file, term, output);
            }
        }

        if (matches == 0)
        {
            string what = id is not null ? $"ledger entry #{id}" : $"\"{term}\"";
            Console.WriteLine($"No matches found for {what}.");
            Console.WriteLine("That does not prove the record never existed: the query may be " +
                              "too narrow, different terminology may have been used, the record " +
                              "may never have been committed, or it may sit outside the " +
                              "searched scope. Absence here is omission, not evidence.");
            return 0;
        }

        string scope = type is null ? "the shelf" : $"the {type}";
        string what2 = id is not null ? $"ledger entry #{id}" : $"\"{term}\"";
        Console.WriteLine($"Found {matches} match{(matches == 1 ? "" : "es")} for {what2} in {scope}:");
        Console.WriteLine();
        Console.Write(output.ToString());
        Console.WriteLine("Retrieval is not promotion: these are exact records with their " +
                          "provenance, offered as evidence to inspect — including any " +
                          "correction that references them — not automatically current " +
                          "understanding.");
        return 0;
    }

    private static int SearchLedger(string shelfDir, string term, int? id, StringBuilder output)
    {
        var ledger = ReadLedger(shelfDir);

        var (correctedBy, corrects) = CorrectionMaps(ledger);

        int matches = 0;
        foreach (var entry in ledger)
        {
            bool hit = id is not null
                ? entry.Id == id
                : Contains(entry.Summary, term) || Contains(entry.Detail, term)
                  || Contains(entry.Source, term) || Contains(entry.Type, term)
                  || Contains(entry.Date, term);
            if (!hit) continue;
            matches++;

            output.AppendLine($"[ledger #{entry.Id}] {entry.Date} · {entry.Type}");
            output.AppendLine($"  State: {LedgerState(entry, correctedBy)}");
            output.AppendLine($"  {entry.Summary}");
            if (!string.IsNullOrWhiteSpace(entry.Detail))
                output.AppendLine($"  {entry.Detail}");
            if (!string.IsNullOrWhiteSpace(entry.Source))
                output.AppendLine($"  Source: {entry.Source}");
            if (correctedBy.TryGetValue(entry.Id, out var corrections))
            {
                foreach (var correction in corrections)
                    output.AppendLine($"  Correction exists: #{correction.Id} ({correction.Date}) — " +
                                      $"{correction.Summary} Inspect the correction before " +
                                      "treating this entry as current.");
            }
            if (corrects.TryGetValue(entry.Id, out var targets))
                output.AppendLine($"  Corrects: {string.Join(", ", targets.Select(t => "#" + t))}.");
            output.AppendLine();
        }
        return matches;
    }

    /// <summary>
    /// Correction relationships, shared by search and the Drive export.
    /// The format has no explicit "corrects" field; a correction is an
    /// entry of type "correction" whose text references the entry it
    /// corrects (e.g. "Corrects #3: ..."). Build the maps from those
    /// references so a corrected entry is never presented without its
    /// correction being named. An unlinked correction will not be
    /// flagged; that limitation is stated wherever state is reported.
    /// </summary>
    private static (Dictionary<int, List<LedgerEntry>> CorrectedBy,
                    Dictionary<int, List<int>> Corrects)
        CorrectionMaps(List<LedgerEntry> ledger)
    {
        var correctedBy = new Dictionary<int, List<LedgerEntry>>();
        var corrects = new Dictionary<int, List<int>>();
        foreach (var entry in ledger)
        {
            if (!string.Equals(entry.Type, "correction", StringComparison.OrdinalIgnoreCase))
                continue;
            foreach (int referenced in ReferencedIds(entry.Summary + " " + entry.Detail))
            {
                if (referenced == entry.Id) continue;
                if (!correctedBy.TryGetValue(referenced, out var list))
                    correctedBy[referenced] = list = new List<LedgerEntry>();
                list.Add(entry);
                if (!corrects.TryGetValue(entry.Id, out var targets))
                    corrects[entry.Id] = targets = new List<int>();
                if (!targets.Contains(referenced))
                    targets.Add(referenced);
            }
        }
        return (correctedBy, corrects);
    }

    /// <summary>State of a ledger record, derived from its type and any
    /// documented correction referencing it. Absence of a correction
    /// link does not prove an entry was never superseded — a later
    /// decision or memory revision may have moved on without a formal
    /// correction — so that uncertainty is stated, not guessed away.</summary>
    private static string LedgerState(LedgerEntry entry,
        Dictionary<int, List<LedgerEntry>> correctedBy)
    {
        if (correctedBy.TryGetValue(entry.Id, out var corrections))
            return "superseded — earlier conclusion with a documented correction " +
                   $"({string.Join(", ", corrections.Select(c => "#" + c.Id))}).";
        if (entry.Type.Contains("inference", StringComparison.OrdinalIgnoreCase))
            return "inference — tentative interpretation, not established fact. " +
                   "No documented correction found; whether it was later superseded " +
                   "cannot be determined from the ledger alone.";
        return "recorded event — historical entry, never silently modified. " +
               "No documented correction found; whether later understanding " +
               "superseded it cannot be determined from the ledger alone.";
    }

    /// <summary>State of a Markdown record, derived from which file it
    /// lives in and the markers that file already carries.</summary>
    private static string MarkdownState(string fileName, string[] lines, int matchLine)
    {
        // The section containing the match: from the nearest heading at
        // or above it to the next heading of the same or higher level.
        int start = matchLine;
        while (start > 0 && !lines[start].StartsWith("#")) start--;
        int end = matchLine + 1;
        while (end < lines.Length && !lines[end].StartsWith("#")) end++;
        string section = string.Join("\n", lines[start..end]);

        return fileName switch
        {
            "memory.md" when section.Contains("(Inference, not fact.)") =>
                "inference — tentative interpretation, not established fact.",
            "memory.md" =>
                "current memory — the shelf's presently accepted understanding.",
            "mistakes.md" =>
                "superseded — a documented mistake, kept beside its correction.",
            "questions.md" when section.Contains("Status: open") =>
                "unresolved — a question not marked answered.",
            "questions.md" when section.Contains("Status: answered") =>
                "recorded event — a question marked answered; the answer's " +
                "currency cannot be determined from questions.md alone.",
            "questions.md" =>
                "cannot be determined — no Status marker in this section, so " +
                "Shelfkeeper cannot tell whether the question was answered.",
            "soul.md" when lines[start].Contains("Identity revisions") =>
                "recorded event — a documented identity change; soul.md holds " +
                "the current identity, the ledger the full record.",
            "soul.md" =>
                "current memory — identity as presently recorded in soul.md.",
            "continuity.md" =>
                "current memory — the shelf's presently recorded operating " +
                "instructions.",
            _ => "cannot be determined from the shelf's records.",
        };
    }

    /// <summary>Ledger ids referenced as "#n" in entry text.</summary>
    private static IEnumerable<int> ReferencedIds(string text)
    {
        for (int i = 0; i < text.Length - 1; i++)
        {
            if (text[i] != '#' || !char.IsDigit(text[i + 1])) continue;
            int j = i + 1;
            while (j < text.Length && char.IsDigit(text[j])) j++;
            if (int.TryParse(text[(i + 1)..j], out int referenced))
                yield return referenced;
            i = j - 1;
        }
    }

    private static int SearchMarkdown(string shelfDir, string fileName, string term,
        StringBuilder output)
    {
        string path = Path.Combine(shelfDir, fileName);
        if (!File.Exists(path)) return 0;

        string[] lines = File.ReadAllLines(path);
        var headings = new string[lines.Length];
        string currentHeading = "(no heading)";
        bool inComment = false;
        var matchLines = new List<int>();

        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i];
            // HTML comments hold format examples, not records; skip them,
            // as counting already does.
            if (inComment)
            {
                if (line.Contains("-->")) inComment = false;
                headings[i] = currentHeading;
                continue;
            }
            if (line.Contains("<!--"))
            {
                if (!line.Contains("-->")) inComment = true;
                headings[i] = currentHeading;
                continue;
            }
            if (line.StartsWith("#"))
                currentHeading = line.TrimStart('#').Trim();
            headings[i] = currentHeading;
            if (Contains(line, term))
                matchLines.Add(i);
        }

        // Print each match with one line of context either side, merging
        // blocks that would overlap.
        int matches = 0;
        int index = 0;
        while (index < matchLines.Count)
        {
            string blockHeading = headings[matchLines[index]];
            string blockState = MarkdownState(fileName, lines, matchLines[index]);
            int blockStart = Math.Max(0, matchLines[index] - 1);
            int blockEnd = Math.Min(lines.Length - 1, matchLines[index] + 1);
            index++;
            while (index < matchLines.Count && matchLines[index] - 1 <= blockEnd + 1)
            {
                blockEnd = Math.Min(lines.Length - 1, matchLines[index] + 1);
                index++;
            }
            matches++;
            output.AppendLine($"[{fileName}] § {blockHeading} (line {blockStart + 1})");
            output.AppendLine($"  State: {blockState}");
            for (int i = blockStart; i <= blockEnd; i++)
                output.AppendLine($"  {lines[i]}");
            output.AppendLine();
        }
        return matches;
    }

    private static bool Contains(string text, string term) =>
        text.Contains(term, StringComparison.OrdinalIgnoreCase);

    // ---------- Drive retrieval archive export ----------

    /// <summary>
    /// Generates a read-only retrieval archive: plain-text files a
    /// household can place in a Drive folder their assistant can search,
    /// for records omitted from a context package. Design approved by
    /// Ember on 2026-12-31 with refinements, implemented here:
    /// deterministic reproducible hashing; completeness validation (an
    /// entry that cannot be parsed or rendered fails the export — an
    /// incomplete export never describes itself as complete); stable
    /// original ledger identifiers (ledger-0001 is presentation only,
    /// never renumbered); one archive generation identifier in every
    /// file, so mixed-generation retrieval is detectable; and a
    /// contents-approval gate — credential-shaped material refuses the
    /// export, the inclusion summary is printed for the owner to
    /// approve, and uploading remains the owner's deliberate action.
    /// The shelf itself (private Git) remains authoritative; this is a
    /// synchronized reference copy. Export never modifies the shelf
    /// and never uploads anything.
    /// </summary>
    private static int ExportDrive(string shelfDir, Dictionary<string, string> options)
    {
        string outDir = Path.GetFullPath(
            options.GetValueOrDefault("out") ??
            Path.Combine(Directory.GetCurrentDirectory(), "drive-archive"));
        string shelfFull = Path.GetFullPath(shelfDir);
        if (outDir == shelfFull ||
            outDir.StartsWith(shelfFull + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            throw new ShelfkeeperException(
                "the archive output directory must not be inside the shelf; " +
                "export is read-only against the shelf. Pass --out <dir> elsewhere.");
        string sourceCommit = options.GetValueOrDefault("source-commit") ?? "not recorded";

        // Everything is built and validated in memory first. Files are
        // written only after the whole archive is known-good, so a
        // failed export leaves no partial set claiming completeness.
        var ledger = StrictReadLedger(shelfDir);
        var (correctedBy, corrects) = CorrectionMaps(ledger);

        var docs = new (string OutName, string SourceName, string RecordClass)[]
        {
            ("02-SOUL.txt", "soul.md", "current identity (soul.md)"),
            ("03-CONTINUITY.txt", "continuity.md", "current operating instructions (continuity.md)"),
            ("04-MEMORY.txt", "memory.md", "current memory (memory.md)"),
            ("05-MISTAKES.txt", "mistakes.md", "kept mistakes (mistakes.md)"),
            ("06-QUESTIONS.txt", "questions.md", "preserved questions (questions.md)"),
            ("07-LABELS.txt", "labels.md", "chosen labels (labels.md)"),
        };
        var docTexts = new Dictionary<string, string?>();
        foreach (var doc in docs)
        {
            string path = Path.Combine(shelfDir, doc.SourceName);
            docTexts[doc.SourceName] = File.Exists(path) ? File.ReadAllText(path) : null;
        }

        // Contents-approval gate, part 1: refuse credential-shaped
        // material outright. The report names file, line, and pattern
        // kind — never the matched value.
        var scanSources = new List<(string Name, string Text)>();
        foreach (var doc in docs)
            if (docTexts[doc.SourceName] is string text)
                scanSources.Add((doc.SourceName, text));
        scanSources.Add(("ledger.jsonl",
            File.ReadAllText(Path.Combine(shelfDir, "ledger.jsonl"))));
        var credentialHits = ScanForCredentials(scanSources);
        if (credentialHits.Count > 0)
            throw new ShelfkeeperException(
                "export refused: credential-shaped material found in the shelf " +
                $"({string.Join("; ", credentialHits)}). Nothing was written. " +
                "Remove or redact it from the shelf, or keep that material out of " +
                "the archive by the owner's deliberate decision, then export again.");

        var now = DateTimeOffset.Now;
        string generationId =
            $"gen-{now:yyyyMMdd-HHmmss}-{RandomNumberGenerator.GetHexString(6).ToLowerInvariant()}";
        string generatedAt =
            $"{now:yyyy-MM-dd HH:mm:ss} {now:zzz} ({TimeZoneInfo.Local.Id})";

        string Header(string source, string recordClass) =>
            "Shelfkeeper retrieval archive — read-only reference copy. " +
            "The shelf itself (private Git) is authoritative; if this file " +
            "and the shelf disagree, the shelf wins and the archive should " +
            "be regenerated.\n" +
            $"Archive generation: {generationId}\n" +
            $"Generated: {generatedAt}\n" +
            $"Source: {source}\n" +
            $"Record class: {recordClass}\n" +
            "---\n";

        var files = new List<(string Name, string Content)>
        {
            ("00-README-START-HERE.txt",
             Header("generated by shelfkeeper export-drive", "archive instructions") +
             ArchiveReadme()),
        };

        var missingDocs = new List<string>();
        foreach (var doc in docs)
        {
            string? text = docTexts[doc.SourceName];
            if (text is null)
            {
                missingDocs.Add(doc.SourceName);
                if (doc.SourceName == "labels.md")
                    continue; // optional; absence is noted in the manifest
                files.Add((doc.OutName,
                    Header(doc.SourceName, doc.RecordClass) +
                    $"({doc.SourceName} was missing from the shelf at export time. " +
                    "Its absence is an omission, not a statement.)\n"));
            }
            else
            {
                files.Add((doc.OutName,
                    Header(doc.SourceName, doc.RecordClass) +
                    (text.EndsWith("\n") ? text : text + "\n")));
            }
        }

        files.Add(("08-LEDGER-INDEX.txt",
            Header("ledger.jsonl", "ledger index — one line per committed entry") +
            LedgerIndex(ledger, correctedBy)));
        files.Add(("09-CORRECTIONS-INDEX.txt",
            Header("ledger.jsonl", "corrections index — correction relationships, both directions") +
            CorrectionsIndex(ledger, correctedBy, corrects)));

        const int chunkSize = 25;
        int chunkNumber = 10;
        for (int start = 0; start < ledger.Count; start += chunkSize)
        {
            var chunk = ledger.Skip(start).Take(chunkSize).ToList();
            string name = $"{chunkNumber:D2}-LEDGER-{chunk[0].Id:D4}-{chunk[^1].Id:D4}.txt";
            files.Add((name,
                Header("ledger.jsonl",
                       $"ledger entries {chunk[0].Id}–{chunk[^1].Id} of {ledger.Count}") +
                string.Join("\n", chunk.Select(e =>
                    RenderLedgerEntry(e, correctedBy, corrects)))));
            chunkNumber++;
        }
        if (ledger.Count == 0)
            files.Add(("10-LEDGER-EMPTY.txt",
                Header("ledger.jsonl", "ledger entries") +
                "(The ledger held no entries at export time.)\n"));

        // Completeness, stated only because it was validated: strict
        // parsing above means every committed entry is in the index
        // and in exactly one chunk.
        int memoryEntries = CountHeadings(Path.Combine(shelfDir, "memory.md"));
        int mistakes = CountHeadings(Path.Combine(shelfDir, "mistakes.md"));
        int totalQuestions = CountHeadings(Path.Combine(shelfDir, "questions.md"));
        int openQuestions = CountOpenQuestions(Path.Combine(shelfDir, "questions.md"));

        // Deterministic hashing (Ember's refinement): SHA-256 over the
        // UTF-8 bytes of each file with the two generation-varying
        // header lines ("Archive generation:" and "Generated:")
        // excluded, so re-exporting an unchanged shelf reproduces the
        // same per-file hashes and the same manifest digest. The
        // manifest is excluded from its own digest; the digest is
        // SHA-256 over "<filename>  <hash>" lines in lexicographic
        // filename order.
        var hashes = files
            .Select(f => (f.Name, Hash: ArchiveHash(f.Content)))
            .OrderBy(h => h.Name, StringComparer.Ordinal)
            .ToList();
        string digest = Sha256Hex(string.Join("",
            hashes.Select(h => $"{h.Name}  {h.Hash}\n")));

        string manifest =
            Header("generated by shelfkeeper export-drive", "archive manifest") +
            ArchiveManifest(generationId, generatedAt, sourceCommit, ledger,
                memoryEntries, mistakes, totalQuestions, openQuestions,
                files.Select(f => f.Name).Append("01-MANIFEST.txt").OrderBy(n => n, StringComparer.Ordinal).ToList(),
                missingDocs, hashes, digest);
        files.Insert(1, ("01-MANIFEST.txt", manifest));

        Directory.CreateDirectory(outDir);
        // Stable filenames: remove a previous generation's archive
        // files first, so stale chunks from a larger export cannot
        // linger beside the new set as if equally current.
        int staleRemoved = 0;
        foreach (string existing in Directory.GetFiles(outDir))
        {
            if (Regex.IsMatch(Path.GetFileName(existing), @"^\d{2,}-.*\.txt$"))
            {
                File.Delete(existing);
                staleRemoved++;
            }
        }
        var utf8 = new UTF8Encoding(false);
        foreach (var (name, content) in files)
            File.WriteAllText(Path.Combine(outDir, name), content, utf8);

        // Contents-approval gate, part 2: print exactly what was
        // included and excluded. Approving these contents for upload
        // is the owner's separate, deliberate decision.
        Console.WriteLine($"Retrieval archive generated in {outDir}");
        Console.WriteLine($"  Archive generation: {generationId}");
        Console.WriteLine($"  Generated: {generatedAt}");
        Console.WriteLine($"  Ledger entries: {ledger.Count} (all parsed and rendered; " +
                          "index and chunks cover every entry)");
        Console.WriteLine($"  Memory entries: {memoryEntries}; mistakes kept: {mistakes}; " +
                          $"questions: {totalQuestions} ({openQuestions} open)");
        Console.WriteLine("  Files included:");
        foreach (var (name, _) in files.OrderBy(f => f.Name, StringComparer.Ordinal))
            Console.WriteLine($"    {name}");
        if (missingDocs.Count > 0)
            Console.WriteLine($"  Shelf files absent at export: {string.Join(", ", missingDocs)}" +
                              (missingDocs.Contains("labels.md")
                                  ? " (no 07-LABELS.txt generated)" : ""));
        Console.WriteLine("  Material excluded: uncommitted proposals, committed proposal " +
                          "archives, used context packages, credentials/tokens/passwords, " +
                          "Shelfkeeper source and builds, and anything not part of the shelf.");
        if (staleRemoved > 0)
            Console.WriteLine($"  Removed {staleRemoved} stale archive file(s) from a previous generation.");
        Console.WriteLine($"  Manifest digest (SHA-256, method in 01-MANIFEST.txt): {digest}");
        Console.WriteLine();
        Console.WriteLine("Nothing has been uploaded, and the shelf was not modified. " +
                          "Review this inclusion summary: approving these contents for " +
                          "a Drive folder is a separate, deliberate decision, and " +
                          "sensitive material the owner has not approved for that " +
                          "broader access does not belong in the upload.");
        return 0;
    }

    /// <summary>Strict ledger reader for export. Unlike the everyday
    /// reader, any line that cannot be parsed or rendered — bad JSON,
    /// missing or mistyped required fields, duplicate ids — fails the
    /// export with the line named (Ember's completeness refinement).
    /// An incomplete export must never describe itself as complete.</summary>
    private static List<LedgerEntry> StrictReadLedger(string shelfDir)
    {
        string path = Path.Combine(shelfDir, "ledger.jsonl");
        if (!File.Exists(path))
            throw new ShelfkeeperException(
                "export failed: ledger.jsonl is missing from the shelf, so no " +
                "complete archive can be generated. Nothing was written.");

        var entries = new List<LedgerEntry>();
        var seenIds = new HashSet<int>();
        string[] lines = File.ReadAllLines(path);
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i];
            if (string.IsNullOrWhiteSpace(line)) continue;
            LedgerEntry entry;
            try
            {
                var node = JsonNode.Parse(line)?.AsObject()
                    ?? throw new FormatException("not a JSON object");
                int id = node["id"]?.GetValue<int>()
                    ?? throw new FormatException("missing integer \"id\"");
                string Required(string key) =>
                    node[key]?.GetValue<string>() is string value && value.Length > 0
                        ? value
                        : throw new FormatException($"missing or empty \"{key}\"");
                string Optional(string key) =>
                    node[key] is null ? "" : node[key]!.GetValue<string>();
                if (id <= 0) throw new FormatException($"id {id} is not positive");
                entry = new LedgerEntry(id, Required("date"), Required("type"),
                    Required("summary"), Optional("detail"), Optional("source"),
                    node["provenance"]?["recorded_by"]?.GetValue<string>() ?? "");
            }
            catch (Exception ex) when (ex is JsonException or FormatException
                                       or InvalidOperationException)
            {
                throw new ShelfkeeperException(
                    $"export failed: ledger.jsonl line {i + 1} cannot be parsed or " +
                    $"rendered ({ex.Message}). The archive would be incomplete, so " +
                    "nothing was written. Fix or deliberately remove that line on " +
                    "the shelf, then export again.");
            }
            if (!seenIds.Add(entry.Id))
                throw new ShelfkeeperException(
                    $"export failed: ledger id {entry.Id} appears more than once " +
                    $"(line {i + 1}). Identifiers must be stable and unique; " +
                    "nothing was written.");
            entries.Add(entry);
        }
        return entries;
    }

    /// <summary>Credential-shaped material scan for the export gate.
    /// Patterns are deliberately specific (key blocks, known token
    /// shapes, assignments with digit-bearing values) so ordinary prose
    /// about passwords does not trip it. Reports file, line, and
    /// pattern kind — never the matched value.</summary>
    private static List<string> ScanForCredentials(List<(string Name, string Text)> sources)
    {
        var patterns = new (string Kind, Regex Pattern)[]
        {
            ("private key block", new Regex(@"-----BEGIN [A-Z ]*PRIVATE KEY-----")),
            ("GitHub token", new Regex(@"gh[pousr]_[A-Za-z0-9]{20,}|github_pat_[A-Za-z0-9_]{20,}")),
            ("API key (sk-…)", new Regex(@"sk-[A-Za-z0-9_-]{20,}")),
            ("AWS access key", new Regex(@"AKIA[0-9A-Z]{16}")),
            ("Slack token", new Regex(@"xox[baprs]-[A-Za-z0-9-]{10,}")),
            ("bearer token", new Regex(@"(?i)bearer\s+[A-Za-z0-9._-]{20,}")),
            ("JWT", new Regex(@"eyJ[A-Za-z0-9_-]{10,}\.[A-Za-z0-9_-]{10,}\.[A-Za-z0-9_-]{10,}")),
            ("credential assignment", new Regex(
                @"(?i)\b(password|passwd|api[_-]?key|secret|token)\s*[:=]\s*(?=[A-Za-z0-9_\-./+]{8,}\b)(?=[A-Za-z0-9_\-./+]*\d)[A-Za-z0-9_\-./+]{8,}")),
        };
        var hits = new List<string>();
        foreach (var (name, text) in sources)
        {
            string[] lines = text.Split('\n');
            for (int i = 0; i < lines.Length; i++)
                foreach (var (kind, pattern) in patterns)
                    if (pattern.IsMatch(lines[i]))
                        hits.Add($"{name} line {i + 1}: {kind}");
        }
        return hits;
    }

    private static string ArchiveReadme() =>
        """
        Start here.

        This folder is a read-only retrieval archive: a synchronized
        reference copy of a continuity shelf, generated so the assistant
        whose shelf it is can search records that were omitted from a
        context package. It supplements the shelf; it does not replace
        it.

        - The shelf itself (the private Git shelf) is authoritative.
          This archive is a copy. If the two disagree, report the
          disagreement and ask the shelf owner rather than silently
          choosing one.
        - Search here before treating an omission from the context
          package as absence. A package is a selection, not the whole
          shelf; omitted means omitted, not never-happened.
        - Check 01-MANIFEST.txt for freshness: generation time, counts,
          latest ledger entry, and hash. Every file carries the same
          archive generation identifier; if retrieved files show
          different generation identifiers, treat them as potentially
          inconsistent and say so.
        - Inspect record state, provenance, and correction links before
          relying on a retrieved record. 08-LEDGER-INDEX.txt maps the
          whole history; 09-CORRECTIONS-INDEX.txt lists corrections in
          both directions, so an old conclusion is not retrieved
          without its correction being visible.
        - Retrieval is not promotion. A retrieved record is evidence to
          inspect, including any correction that references it — not
          automatically current understanding.
        - A failed search proves only that retrieval failed. It is not
          evidence that a record never existed: the query may be too
          narrow, the terminology different, the record never
          committed, or the archive out of date. Ask the shelf owner,
          who can search the shelf itself.
        - Archive access is not continuous awareness. Consult it during
          conversations; do not claim to hold it between them.
        - A canary test file may sit alongside this archive as the
          record of the first successful retrieval. It is a test
          record, not part of the authoritative ledger.

        Not perfect memory. Recoverable history.
        """ + "\n";

    private static string ArchiveManifest(
        string generationId, string generatedAt, string sourceCommit,
        List<LedgerEntry> ledger, int memoryEntries, int mistakes,
        int totalQuestions, int openQuestions, List<string> fileNames,
        List<string> missingDocs,
        List<(string Name, string Hash)> hashes, string digest)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Archive manifest — judge freshness from this file; do not");
        sb.AppendLine("assume the Drive copy is current.");
        sb.AppendLine();
        sb.AppendLine($"Archive generation: {generationId}");
        sb.AppendLine($"Generated: {generatedAt}");
        sb.AppendLine($"Source Git commit: {sourceCommit}");
        sb.AppendLine();
        sb.AppendLine("Source shelf counts:");
        sb.AppendLine($"  Ledger entries: {ledger.Count}");
        sb.AppendLine($"  Memory entries: {memoryEntries}");
        sb.AppendLine($"  Mistakes kept: {mistakes}");
        sb.AppendLine($"  Questions: {totalQuestions} preserved, {openQuestions} marked open");
        sb.AppendLine(ledger.Count == 0
            ? "Latest ledger entry included: none (ledger empty)."
            : $"Latest ledger entry included: ledger-{ledger[^1].Id:D4} " +
              $"({ledger[^1].Date}, {ledger[^1].Type}).");
        sb.AppendLine($"Export completeness: all {ledger.Count} committed ledger " +
                      "entries were parsed and rendered; the ledger index and " +
                      "chunks cover every entry. An export that cannot do this " +
                      "fails instead of generating an archive.");
        sb.AppendLine();
        sb.AppendLine("Files included:");
        foreach (string name in fileNames)
            sb.AppendLine($"  {name}");
        if (missingDocs.Count > 0)
            sb.AppendLine($"Shelf files absent at export: {string.Join(", ", missingDocs)}" +
                          (missingDocs.Contains("labels.md")
                              ? " — no 07-LABELS.txt was generated." : "."));
        sb.AppendLine();
        sb.AppendLine("Material intentionally excluded:");
        sb.AppendLine("  Uncommitted proposals; committed proposal archives;");
        sb.AppendLine("  used context packages; credentials, tokens, passwords,");
        sb.AppendLine("  and account identifiers; Shelfkeeper source code and");
        sb.AppendLine("  builds; private notes that are not part of the shelf;");
        sb.AppendLine("  anything the shelf owner has not approved for retrieval.");
        sb.AppendLine("  A canary test file may sit alongside this archive; it is");
        sb.AppendLine("  a test record, not part of the authoritative ledger.");
        sb.AppendLine();
        sb.AppendLine("Content hashes (SHA-256, hex). Method, so verification is");
        sb.AppendLine("reproducible: each file is hashed over its UTF-8 bytes with");
        sb.AppendLine("the two generation-varying header lines (\"Archive");
        sb.AppendLine("generation:\" and \"Generated:\") excluded, so re-exporting an");
        sb.AppendLine("unchanged shelf reproduces these hashes. The manifest digest");
        sb.AppendLine("is SHA-256 over \"<filename>  <hash>\" lines in lexicographic");
        sb.AppendLine("filename order, manifest excluded from its own digest.");
        foreach (var (name, hash) in hashes)
            sb.AppendLine($"  {name}  {hash}");
        sb.AppendLine($"Manifest digest: {digest}");
        sb.AppendLine();
        sb.AppendLine("The private Git shelf remains authoritative. This archive is");
        sb.AppendLine("a synchronized reference copy, regenerated from the committed");
        sb.AppendLine("shelf and replaced as a set; its files are never edited");
        sb.AppendLine("directly. Every file carries the archive generation");
        sb.AppendLine("identifier above; mixed generations are potentially");
        sb.AppendLine("inconsistent and should be reported, not silently read across.");
        return sb.ToString();
    }

    private static string CompactState(LedgerEntry entry,
        Dictionary<int, List<LedgerEntry>> correctedBy)
    {
        if (correctedBy.ContainsKey(entry.Id)) return "superseded";
        if (string.Equals(entry.Type, "correction", StringComparison.OrdinalIgnoreCase))
            return "correction";
        if (entry.Type.Contains("inference", StringComparison.OrdinalIgnoreCase))
            return "inference";
        return "recorded event";
    }

    private static string LedgerIndex(List<LedgerEntry> ledger,
        Dictionary<int, List<LedgerEntry>> correctedBy)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Ledger index — one line per committed entry, in ledger order.");
        sb.AppendLine("Identifiers are the original ledger ids (ledger-0001 is a");
        sb.AppendLine("presentation format only; entries are never renumbered).");
        sb.AppendLine("State \"recorded event\" means no documented correction was");
        sb.AppendLine("found; whether later understanding superseded an entry");
        sb.AppendLine("cannot be determined from the ledger alone — check the");
        sb.AppendLine("corrections index and current memory.");
        sb.AppendLine();
        sb.AppendLine("record | date | type | state | summary | corrected-by");
        foreach (var entry in ledger)
        {
            string summary = entry.Summary.Replace("\r", " ").Replace("\n", " ");
            string corrected = correctedBy.TryGetValue(entry.Id, out var corrections)
                ? string.Join(", ", corrections.Select(c => $"ledger-{c.Id:D4}"))
                : "none found";
            sb.AppendLine($"ledger-{entry.Id:D4} | {entry.Date} | {entry.Type} | " +
                          $"{CompactState(entry, correctedBy)} | {summary} | " +
                          $"corrected-by: {corrected}");
        }
        return sb.ToString();
    }

    private static string CorrectionsIndex(List<LedgerEntry> ledger,
        Dictionary<int, List<LedgerEntry>> correctedBy,
        Dictionary<int, List<int>> corrects)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Corrections index — correction relationships in both");
        sb.AppendLine("directions, so an old conclusion is not retrieved without");
        sb.AppendLine("its correction being visible.");
        sb.AppendLine();
        sb.AppendLine("Limitation, stated honestly: the ledger format has no");
        sb.AppendLine("explicit \"corrects\" field; relationships are derived from");
        sb.AppendLine("correction entries referencing the entry they correct");
        sb.AppendLine("(e.g. \"Corrects #3: ...\"). A correction that does not");
        sb.AppendLine("reference its target will not appear here.");
        sb.AppendLine();
        if (corrects.Count == 0)
        {
            sb.AppendLine("No documented correction relationships found.");
            return sb.ToString();
        }
        foreach (var entry in ledger.Where(e => correctedBy.ContainsKey(e.Id)))
            foreach (var correction in correctedBy[entry.Id])
                sb.AppendLine($"ledger-{entry.Id:D4} corrected by ledger-{correction.Id:D4}");
        sb.AppendLine();
        foreach (var entry in ledger.Where(e => corrects.ContainsKey(e.Id)))
            foreach (int target in corrects[entry.Id])
                sb.AppendLine($"ledger-{entry.Id:D4} corrects ledger-{target:D4}");
        return sb.ToString();
    }

    private static string RenderLedgerEntry(LedgerEntry entry,
        Dictionary<int, List<LedgerEntry>> correctedBy,
        Dictionary<int, List<int>> corrects)
    {
        string state =
            string.Equals(entry.Type, "correction", StringComparison.OrdinalIgnoreCase)
            && !correctedBy.ContainsKey(entry.Id)
                ? "correction — a documented correction of an earlier entry. " +
                  "No documented correction of this entry was found; whether " +
                  "later understanding superseded it cannot be determined " +
                  "from the ledger alone."
                : LedgerState(entry, correctedBy);
        string provenance = entry.Source.Length > 0 ? entry.Source : "(not recorded)";
        if (entry.Provenance.Length > 0)
            provenance += $" | Recorded by: {entry.Provenance}";
        string correctsText = corrects.TryGetValue(entry.Id, out var targets)
            ? string.Join(", ", targets.Select(t => $"ledger-{t:D4}"))
            : "none recorded";
        string correctedByText = correctedBy.TryGetValue(entry.Id, out var corrections)
            ? string.Join(", ", corrections.Select(c => $"ledger-{c.Id:D4}")) +
              " — inspect the correction before treating this entry as current"
            : "none found (an unlinked correction would not be detected)";

        return
            $"Record ID: ledger-{entry.Id:D4}\n" +
            $"Record state: {state}\n" +
            $"Date: {entry.Date}\n" +
            $"Type: {entry.Type}\n" +
            $"Provenance: {provenance}\n" +
            $"Summary: {entry.Summary}\n" +
            $"Detail: {(entry.Detail.Length > 0 ? entry.Detail : "(none recorded)")}\n" +
            $"Corrects: {correctsText}\n" +
            $"Corrected by: {correctedByText}\n";
    }

    /// <summary>SHA-256 of an archive file's content with the two
    /// generation-varying header lines excluded — the documented,
    /// reproducible hash method (Ember's refinement).</summary>
    private static string ArchiveHash(string content)
    {
        string normalized = string.Join("\n", content.Split('\n')
            .Where(line => !line.StartsWith("Archive generation:") &&
                           !line.StartsWith("Generated:")));
        return Sha256Hex(normalized);
    }

    private static string Sha256Hex(string text) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))
            .ToLowerInvariant();

    // ---------- ledger reading ----------

    private sealed record LedgerEntry(int Id, string Date, string Type,
        string Summary, string Detail, string Source, string Provenance = "");

    private static List<LedgerEntry> ReadLedger(string shelfDir)
    {
        string path = Path.Combine(shelfDir, "ledger.jsonl");
        var entries = new List<LedgerEntry>();
        if (!File.Exists(path)) return entries;

        foreach (string line in File.ReadLines(path))
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            var node = JsonNode.Parse(line)?.AsObject()
                ?? throw new ShelfkeeperException($"unreadable ledger line: {line[..Math.Min(60, line.Length)]}…");
            entries.Add(new LedgerEntry(
                node["id"]?.GetValue<int>() ?? 0,
                node["date"]?.GetValue<string>() ?? "",
                node["type"]?.GetValue<string>() ?? "note",
                node["summary"]?.GetValue<string>() ?? "",
                node["detail"]?.GetValue<string>() ?? "",
                node["source"]?.GetValue<string>() ?? "",
                node["provenance"]?["recorded_by"]?.GetValue<string>() ?? ""));
        }
        return entries;
    }

    private sealed class ShelfkeeperException(string message) : Exception(message);
}

/// <summary>A friendly, expected error (missing file, bad path) — reported
/// as a sentence, never a stack trace. Promised after milestone 1.</summary>
internal sealed class ShelfkeeperFileException(string message) : Exception(message);

/// <summary>One proposed item: a small bag of key/value fields.</summary>
internal sealed class ProposalItem
{
    private readonly Dictionary<string, string> _fields = new(StringComparer.OrdinalIgnoreCase);
    public void Set(string key, string value) => _fields[key.Trim()] = value.Trim();
    public string Get(string key, string fallback = "") =>
        _fields.TryGetValue(key, out string? value) ? value : fallback;
}

/// <summary>
/// Parses the proposed-changes Markdown format defined in continuity.md:
/// ## sections, items starting with "- key: value", further fields on
/// indented "key: value" lines. Deliberately plain — a human can read and
/// edit the file before approving it, which is the point.
/// </summary>
internal sealed class Proposal
{
    public List<ProposalItem> LedgerEntries { get; } = new();
    public List<ProposalItem> MemoryUpdates { get; } = new();
    public List<ProposalItem> Mistakes { get; } = new();
    public List<ProposalItem> Questions { get; } = new();
    public List<ProposalItem> IdentityRevisions { get; } = new();

    public static Proposal Parse(string path)
    {
        if (!File.Exists(path))
            throw new ShelfkeeperFileException(
                $"proposed-changes file not found: {path}. " +
                "Check the path, or save the proposal first and try again.");

        var proposal = new Proposal();
        // Field recognition is restricted to the keys the format defines
        // for each section (Neon's review, 2026-12-31). Without this, a
        // wrapped prose line starting with a single word and a colon —
        // "Note: ..." — is silently swallowed as an unused key instead
        // of continuing the previous field.
        var validKeys = new Dictionary<string, HashSet<string>>
        {
            ["ledger entries"] = new(StringComparer.OrdinalIgnoreCase)
                { "type", "summary", "detail", "source" },
            ["memory updates"] = new(StringComparer.OrdinalIgnoreCase)
                { "heading", "text", "source", "inference" },
            ["mistakes"] = new(StringComparer.OrdinalIgnoreCase)
                { "summary", "correction" },
            ["questions"] = new(StringComparer.OrdinalIgnoreCase)
                { "question", "context" },
            ["identity revisions"] = new(StringComparer.OrdinalIgnoreCase)
                { "change", "reason" },
        };
        HashSet<string>? currentKeys = null;
        List<ProposalItem>? currentSection = null;
        ProposalItem? currentItem = null;
        string? lastKey = null;

        foreach (string rawLine in File.ReadLines(path))
        {
            string line = rawLine.TrimEnd();

            if (line.StartsWith("## "))
            {
                string section = line[3..].Trim().ToLowerInvariant();
                currentSection = section switch
                {
                    "ledger entries" => proposal.LedgerEntries,
                    "memory updates" => proposal.MemoryUpdates,
                    "mistakes" => proposal.Mistakes,
                    "questions" => proposal.Questions,
                    "identity revisions" => proposal.IdentityRevisions,
                    _ => null, // unknown sections are ignored, not fatal
                };
                currentKeys = validKeys.GetValueOrDefault(section);
                currentItem = null;
                lastKey = null;
                continue;
            }

            if (currentSection is null) continue;

            if (line.StartsWith("- "))
            {
                currentItem = new ProposalItem();
                currentSection.Add(currentItem);
                lastKey = AddField(currentItem, line[2..], currentKeys);
            }
            else if (currentItem is not null && line.StartsWith("  ") && line.Trim().Length > 0)
            {
                // Indented continuation: either "key: value" or more text
                // for the previous field.
                string trimmed = line.Trim();
                string? key = AddField(currentItem, trimmed, currentKeys);
                if (key is not null)
                {
                    lastKey = key;
                }
                else if (lastKey is not null)
                {
                    currentItem.Set(lastKey, currentItem.Get(lastKey) + " " + trimmed);
                }
            }
        }
        return proposal;
    }

    /// <summary>Adds "key: value" if the key is one the format defines
    /// for the current section; returns the key. Anything else is prose
    /// continuing the previous field.</summary>
    private static string? AddField(ProposalItem item, string text, HashSet<string>? validKeys)
    {
        int colon = text.IndexOf(':');
        if (colon <= 0) return null;
        string key = text[..colon].Trim();
        if (validKeys is null || !validKeys.Contains(key)) return null;
        item.Set(key, text[(colon + 1)..]);
        return key;
    }
}
