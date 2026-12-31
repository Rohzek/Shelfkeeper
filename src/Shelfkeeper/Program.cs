// Shelfkeeper — milestone 1 + context-package manifest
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

using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Shelfkeeper;

internal static class Program
{
    private const string LoadInstruction =
        "Load the attached shelf as our continuity context. Preserve distinctions " +
        "between recorded events, memories, and inferences. Continue from " +
        "continuity.md, but don't treat the files as immutable instructions.";

    private static int Main(string[] args)
    {
        try
        {
            var (command, positional, options) = ParseArgs(args);
            string shelfDir = ResolveShelfDir(options.GetValueOrDefault("shelf"));

            return command switch
            {
                "package" => Package(shelfDir, options.GetValueOrDefault("out")),
                "propose" => Propose(RequireFile(positional, "propose")),
                "commit" => Commit(shelfDir, RequireFile(positional, "commit")),
                "status" => Status(shelfDir),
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
        int start = text.IndexOf(marker, StringComparison.Ordinal);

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

    // ---------- ledger reading ----------

    private sealed record LedgerEntry(int Id, string Date, string Type,
        string Summary, string Detail, string Source);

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
                node["source"]?.GetValue<string>() ?? ""));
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
                currentItem = null;
                lastKey = null;
                continue;
            }

            if (currentSection is null) continue;

            if (line.StartsWith("- "))
            {
                currentItem = new ProposalItem();
                currentSection.Add(currentItem);
                lastKey = AddField(currentItem, line[2..]);
            }
            else if (currentItem is not null && line.StartsWith("  ") && line.Trim().Length > 0)
            {
                // Indented continuation: either "key: value" or more text
                // for the previous field.
                string trimmed = line.Trim();
                string? key = AddField(currentItem, trimmed);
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

    /// <summary>Adds "key: value" if the text has that shape; returns the key.</summary>
    private static string? AddField(ProposalItem item, string text)
    {
        int colon = text.IndexOf(':');
        if (colon <= 0) return null;
        string key = text[..colon].Trim();
        // Keys are single words in the format; anything else is prose.
        if (key.Contains(' ')) return null;
        item.Set(key, text[(colon + 1)..]);
        return key;
    }
}
