using System.Text;
using System.Text.Json.Nodes;
using Plantoir.Core.Assist;

namespace Plantoir.Tests;

/// <summary>
/// What Undo Last Change does with each file a change touched, and when the
/// change comes off the list (#564, the mac's #555 and its
/// <c>UndoFilesContractTests</c>). Every row is read from
/// <c>contracts/assist-cases.json</c> → <c>undoFiles</c> and driven through
/// the real <see cref="UndoHistory"/> against real files in a temporary
/// folder; nothing typed here could disagree with the rows.
/// </summary>
public sealed class UndoFilesContractTests : IDisposable
{
    private readonly List<string> _folders = new();

    public void Dispose()
    {
        foreach (string folder in _folders)
            try { Directory.Delete(folder, recursive: true); } catch { }
    }

    private static JsonObject Family => ContractLoader.LoadJson("assist-cases.json")["undoFiles"]!.AsObject();

    /// <summary>Every <c>files</c> row: one saved file, one press, one verdict, and the disk afterwards.</summary>
    [Fact]
    public void EveryFileRowGetsItsVerdict()
    {
        Assert.NotNull(Family["note"]);
        var rows = Family["files"]!.AsArray();
        Assert.True(rows.Count >= 14, "files rows have gone missing");
        var seen = new HashSet<string>();
        foreach (var row in rows)
        {
            string name = row!["name"]!.ToString();
            Assert.True(row["why"] is not null, $"{name} has no stated reason");
            string expect = row["expect"]!.ToString();
            seen.Add(expect);
            string folder = MakeFolder();
            string path = Path.Combine(folder, "page.md");
            string? before = row["before"]?.GetValue<string>();
            string? after = row["after"]?.GetValue<string>();
            Lay(row.AsObject(), path);
            byte[]? laidOut = File.Exists(path) ? File.ReadAllBytes(path) : null;

            var state = new UndoHistory.FileState(before, after);
            Assert.True(expect == Camel(UndoVerdict.Of(path, state)), $"{name}: verdict before the press");

            var history = new UndoHistory();
            history.Remember(Change(new Dictionary<string, UndoHistory.FileState> { [path] = state }));
            var result = history.Undo();
            string verdict = result.Restored.Contains(path) ? "putBack"
                           : result.AlreadyBack.Contains(path) ? "alreadyBack" : "leftAlone";
            Assert.True(expect == verdict, $"{name}: {verdict}");
            Assert.True((history.Entries.Count == 0) == (expect != "leftAlone"), $"{name}: whether the change came off the list");

            if (expect == "putBack")
            {
                if (before is not null) Assert.True(before == File.ReadAllText(path), $"{name}: not put back");
                else Assert.False(File.Exists(path), $"{name}: not removed");
            }
            else
            {
                Assert.True(Untouched(path, laidOut, row.AsObject()), $"{name}: the file was changed");
            }
        }
        Assert.Equal(new HashSet<string> { "putBack", "alreadyBack", "leftAlone" }, seen);
    }

    /// <summary>
    /// Every <c>presses</c> row, pressed through the REAL tool —
    /// <c>PlantoirTools.UndoLastChange</c>, as an outside assistant runs it
    /// (the Section menu has no undo of its own, #949 E10) — with the counts,
    /// the change left on the list and the sentence the teacher reads.
    /// </summary>
    [Fact]
    public async Task EveryPressRowEndsAsTheContractSays()
    {
        var rows = Family["presses"]!.AsArray();
        Assert.True(rows.Count >= 3, "presses rows have gone missing");
        foreach (var row in rows)
        {
            string name = row!["name"]!.ToString();
            Assert.True(row["why"] is not null, $"{name} has no stated reason");
            string folder = MakeFolder();
            File.WriteAllText(Path.Combine(folder, "preview.ps1"), "# marker");
            File.WriteAllText(Path.Combine(folder, "deploy.ps1"), "# marker");
            var files = new Dictionary<string, UndoHistory.FileState>(StringComparer.OrdinalIgnoreCase);
            foreach (var fileRow in row["files"]!.AsArray())
            {
                string path = Path.Combine(folder, fileRow!["name"]!.ToString());
                Lay(fileRow.AsObject(), path);
                files[path] = new UndoHistory.FileState(fileRow["before"]?.GetValue<string>(), fileRow["after"]?.GetValue<string>());
            }
            var history = new UndoHistory();
            var entry = Change(files);
            history.Remember(entry);
            var tools = new AssistScenarioTests.RealTools(
                new AssistWorkspace(folder, new FakeLauncher(), undo: history));

            int index = 0;
            foreach (var step in row["steps"]!.AsArray())
            {
                string label = $"{name}, press {++index}";
                if (step!["edit"] is JsonObject edits)
                {
                    foreach (var (fileName, text) in edits)
                    {
                        string path = Path.Combine(folder, fileName);
                        if (text is null) File.Delete(path);
                        else File.WriteAllText(path, text.GetValue<string>());
                    }
                }
                // What this press will find, by the undo's own rule, before it runs.
                var found = history.Entries.Count == 0 ? new List<(string Path, UndoHistory.FileState State, UndoVerdict.Kind Verdict)>()
                    : history.Entries[^1].Files.Select(f => (Path: f.Key, State: f.Value, Verdict: UndoVerdict.Of(f.Key, f.Value))).ToList();
                var verdicts = found.Select(f => f.Verdict).ToList();

                var answer = await tools.CallTool("undo_last_change", new JsonObject());

                Assert.True(step["expectPutBack"]!.GetValue<int>() == verdicts.Count(v => v == UndoVerdict.Kind.PutBack), $"{label}: put back");
                Assert.True(step["expectAlreadyBack"]!.GetValue<int>() == verdicts.Count(v => v == UndoVerdict.Kind.AlreadyBack), $"{label}: already back");
                int leftAlone = verdicts.Count(v => v == UndoVerdict.Kind.LeftAlone);
                Assert.True(step["expectLeftAlone"]!.GetValue<int>() == leftAlone, $"{label}: left alone");
                Assert.True(step["expectEntriesLeft"]!.GetValue<int>() == history.Entries.Count, $"{label}: changes left {history.Entries.Count}");

                // On disk: every file to be put back now holds BEFORE (or is
                // gone), so a tool that answers right without writing fails.
                foreach (var (path, state, verdict) in found.Where(f => f.Verdict == UndoVerdict.Kind.PutBack))
                {
                    if (state.Before is null) Assert.False(File.Exists(path), $"{label}: {Path.GetFileName(path)} not removed");
                    else Assert.True(File.Exists(path) && File.ReadAllText(path) == state.Before, $"{label}: {Path.GetFileName(path)} not put back");
                }

                string sentence = step["expectSentence"]!.ToString();
                string description = entry.Description;
                switch (sentence)
                {
                    case "undid": Assert.Equal(AssistWording.Undid(description), answer.Summary); break;
                    case "undidPartly": Assert.Equal(AssistWording.UndidPartly(description, leftAlone), answer.Summary); break;
                    case "couldNotUndo": Assert.StartsWith(AssistWording.CouldNotUndo(description, leftAlone), answer.Summary); break;
                    case "nothingToUndo": Assert.Equal(AssistWording.NothingToUndo, answer.Summary); break;
                    default: Assert.Fail($"{label}: unknown sentence {sentence}"); break;
                }

                Assert.True(step["expectEnding"] is null, $"{label}: expectEnding left the contract with the menu's undo (u7-27)");
            }
        }
    }

    /// <summary>
    /// Every <c>websiteGivenUp</c> row (#959, Round 42 number 13): a
    /// rollover's website records, undone once through the real tool, as an
    /// outside assistant runs it. MUST FAIL with a record changed since
    /// holding the change on the list.
    /// </summary>
    [Fact]
    public async Task EveryWebsiteGivenUpRowEndsAsTheContractSays()
    {
        var rows = Family["websiteGivenUp"]!["cases"]!.AsArray();
        Assert.True(rows.Count >= 5, "websiteGivenUp rows have gone missing");
        foreach (var row in rows)
        {
            string name = row!["name"]!.ToString();
            Assert.True(row["why"] is not null, $"{name} has no stated reason");
            string folder = MakeFolder();
            File.WriteAllText(Path.Combine(folder, "preview.ps1"), "# marker");
            File.WriteAllText(Path.Combine(folder, "deploy.ps1"), "# marker");
            var files = new Dictionary<string, UndoHistory.FileState>(StringComparer.OrdinalIgnoreCase);
            foreach (var fileRow in row["files"]!.AsArray())
            {
                string host = fileRow!["host"]?.ToString() ?? "netlify";
                Assert.True(host is "netlify" or "cloudflare_pages", $"{name}: unknown host {host}");
                string place = Path.Combine(folder, "courses", "ICS3U", host == "netlify" ? ".netlify_sites" : ".cloudflare_sites");
                Directory.CreateDirectory(place);
                string path = Path.Combine(place, fileRow["name"]!.ToString());
                Lay(fileRow.AsObject(), path);
                UndoHistory.StandsApart apart = fileRow["record"]!.ToString() switch
                {
                    "website" => UndoHistory.StandsApart.Website,
                    "noDeployReads" => UndoHistory.StandsApart.NoDeployReads,
                    string other => throw new InvalidOperationException($"{name}: unknown record {other}"),
                };
                files[path] = new UndoHistory.FileState(fileRow["before"]?.GetValue<string>(), fileRow["after"]?.GetValue<string>(), Apart: apart);
            }

            // The rule itself, on a history of its own: the counts.
            var before = files.Keys.ToDictionary(path => path, path => File.Exists(path) ? File.ReadAllText(path) : null);
            var judged = new UndoHistory();
            judged.Remember(Change(files));
            UndoResult result = judged.Undo();
            Assert.True(row["expectPutBack"]!.GetValue<int>() == result.Restored.Count, $"{name}: put back {result.Restored.Count}");
            Assert.True(row["expectLeftApart"]!.GetValue<int>() == result.LeftApart.Count, $"{name}: left apart {result.LeftApart.Count}");
            Assert.True(result.Skipped.Count == 0, $"{name}: something holds the change");
            Assert.True(row["expectEntriesLeft"]!.GetValue<int>() == judged.Entries.Count, $"{name}: changes left {judged.Entries.Count}");
            foreach (string path in result.LeftApart)
                Assert.True(before[path] == (File.Exists(path) ? File.ReadAllText(path) : null), $"{name}: a record left apart was changed");
            foreach (string path in result.Restored)
                Assert.True(files[path].Before == File.ReadAllText(path), $"{name}: not put back");

            // The same press through the tool, from the same disk: the words.
            foreach (var (path, text) in before)
            {
                if (text is null) File.Delete(path);
                else File.WriteAllText(path, text);
            }
            var history = new UndoHistory();
            UndoHistory.Entry entry = Change(files);
            history.Remember(entry);
            var tools = new AssistScenarioTests.RealTools(new AssistWorkspace(folder, new FakeLauncher(), undo: history));
            var answer = await tools.CallTool("undo_last_change", new JsonObject());
            Assert.True(row["expectEntriesLeft"]!.GetValue<int>() == history.Entries.Count, $"{name}: changes left after the tool");
            if (row["expectSays"] is { } says)
            {
                Assert.Equal(UndoAnswer.GaveUpOnTheWebsite, result.Answer);
                Assert.Equal(says.ToString(), answer.Summary);
                Assert.DoesNotContain(AssistWording.UndoIsStillAvailable, answer.Detail);
                continue;
            }
            string sentence = row["expectSentence"]!.ToString();
            Assert.True(sentence == Camel(result.Answer), $"{name}: {result.Answer}");
            string expected = sentence switch
            {
                "undid" => AssistWording.Undid(entry.Description),
                "couldNotUndo" => AssistWording.CouldNotUndo(entry.Description, result.LeftApart.Count),
                _ => throw new InvalidOperationException($"{name}: unknown sentence {sentence}"),
            };
            Assert.StartsWith(expected, answer.Summary);
            Assert.DoesNotContain(AssistWording.UndoIsStillAvailable, answer.Detail);
        }
    }

    /// <summary>Each sentence a press can be answered with is a real wording key, but the website given up, whose words are the question's (#959).</summary>
    [Fact]
    public void EverySentenceNamedIsAWordingKey()
    {
        var wording = ContractLoader.LoadJson("assist-wording.json")["wording"]!.AsObject();
        foreach (var answer in Enum.GetValues<UndoAnswer>())
            if (answer != UndoAnswer.GaveUpOnTheWebsite)
                Assert.True(wording.ContainsKey(Camel(answer)), $"{Camel(answer)} is not a wording key");
    }

    /// <summary>A page saved with a byte-order mark is the same page: the copies were read without it (the plan review's B1).</summary>
    [Fact]
    public void APageWithAByteOrderMarkStillMatchesItsCopy()
    {
        string path = Path.Combine(MakeFolder(), "page.md");
        File.WriteAllText(path, "the page as the change left it", new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        Assert.Equal(0xEF, File.ReadAllBytes(path)[0]);
        Assert.Equal(UndoVerdict.Kind.PutBack,
                     UndoVerdict.Of(path, new UndoHistory.FileState("the page before the change", "the page as the change left it")));

        File.WriteAllBytes(path, new byte[] { 0xEF, 0xBB, 0xBF, 0xFF, 0xFE });
        Assert.Equal(UndoVerdict.Kind.LeftAlone,
                     UndoVerdict.Of(path, new UndoHistory.FileState(null, "the page as the change left it")));
    }

    private static UndoHistory.Entry Change(Dictionary<string, UndoHistory.FileState> files) =>
        new("published 2 pages", DateTime.Now, files);

    private string MakeFolder()
    {
        string folder = Directory.CreateTempSubdirectory("plantoir-undo-files-").FullName;
        _folders.Add(folder);
        return folder;
    }

    private static string Camel<T>(T value) where T : Enum
    {
        string name = value.ToString();
        return char.ToLowerInvariant(name[0]) + name[1..];
    }

    /// <summary>Put at the path what the row says is there now.</summary>
    private static void Lay(JsonObject row, string path)
    {
        string? kind = row["currentKind"]?.ToString();
        if (kind == "folder") { Directory.CreateDirectory(path); return; }
        if (kind == "notUTF8") { File.WriteAllBytes(path, new byte[] { 0xFF, 0xFE, 0x00, 0xC3, 0x28 }); return; }
        Assert.Null(kind);
        if (row["current"]?.GetValue<string>() is { } current) File.WriteAllText(path, current);
    }

    private static bool Untouched(string path, byte[]? laidOut, JsonObject row)
    {
        if (row["currentKind"]?.ToString() == "folder") return Directory.Exists(path);
        if (laidOut is null) return !File.Exists(path) && !Directory.Exists(path);
        return File.Exists(path) && File.ReadAllBytes(path).AsSpan().SequenceEqual(laidOut);
    }
}
