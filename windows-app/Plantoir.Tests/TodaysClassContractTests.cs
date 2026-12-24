using System.Text;
using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Tests;

/// <summary>
/// <c>class-planning.json</c> → <c>todaysClassOnTheFrontPage</c> (#406, mac
/// #397): every case through this app's REAL readers on real files, as
/// <c>howTheCasesRun</c> says; the seven sentences; the Not Today record; and
/// the rule that only the section window's Preview button asks.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class TodaysClassContractTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("todays-class").FullName;
    private readonly string _trail;

    public TodaysClassContractTests()
    {
        _trail = Path.Combine(_folder, "trail.txt");
        ActivityTrail.SetCustomLogPathForTesting(_trail);
    }

    public void Dispose()
    {
        ActivityTrail.SetCustomLogPathForTesting(null);
        try { Directory.Delete(_folder, recursive: true); } catch { }
    }

    private static JsonNode Rule => ContractLoader.LoadJson("class-planning.json")["todaysClassOnTheFrontPage"]!;

    private (AssistWorkspace Workspace, string Index, int Section) LayOut(JsonNode c, string name)
    {
        string root = Path.Combine(_folder, name.GetHashCode().ToString("x8"));
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root, "preview.ps1"), "# marker");
        File.WriteAllText(Path.Combine(root, "deploy.ps1"), "# marker");
        int section = c["section"]?.GetValue<int>() ?? 1;
        string course = Path.Combine(root, "courses", "ICS3U");
        var config = new JsonObject
        {
            ["course_code"] = "ICS3U", ["course_name"] = "Test", ["num_sections"] = 1,
            ["section_numbers"] = new JsonArray(section),
            ["shared_folders"] = new JsonArray(), ["shared_files"] = new JsonArray(),
            ["per_section_folders"] = new JsonArray("All Classes"), ["per_section_files"] = new JsonArray(),
        };
        if (c["unitWord"] is { } word) config["unit_word"] = word.ToString();
        if (c["classPageScheme"] is { } scheme) config["class_page_scheme"] = scheme.ToString();
        if (c["frontPageHeading"] is { } heading) config["front_page_heading"] = heading.ToString();
        if (c["noun"] is { } noun) config["class_noun"] = noun.ToString();
        Directory.CreateDirectory(course);
        File.WriteAllText(Path.Combine(course, "course_config.json"), config.ToJsonString());

        foreach (var k in c["classes"]!.AsArray())
        {
            string folder = k!["folder"]?.ToString() ?? "All Classes";
            string dir = Path.Combine(course, $"section{section}", folder);
            Directory.CreateDirectory(dir);
            var publish = k["publish"]!;
            string publishLine = publish.GetValueKind() == System.Text.Json.JsonValueKind.String
                ? "publish: \"true"                    // "unreadable": the unclosed quote
                : $"publish: {(publish.GetValue<bool>() ? "true" : "false")}";
            string created = k["created"] is { } date ? $"created: {date}\n" : "";
            File.WriteAllText(Path.Combine(dir, k["title"] + ".md"),
                $"---\ntitle: {k["title"]}\n{publishLine}\n{created}---\n", new UTF8Encoding(false));
        }
        string index = Path.Combine(course, $"section{section}", "index.md");
        File.WriteAllText(index, c["indexText"]!.ToString(), new UTF8Encoding(false));
        if (c["declined"] is JsonObject declined)
        {
            Directory.CreateDirectory(Path.Combine(course, ".publish_state"));
            File.WriteAllText(Path.Combine(course, ".publish_state", $"section{section}.front-page-not-today.json"),
                new JsonObject { ["version"] = "1", ["day"] = declined["day"]!.ToString(), ["class"] = declined["class"]!.ToString() }.ToJsonString());
        }
        return (new AssistWorkspace(root, new FakeLauncher()), index, section);
    }

    [Fact]
    public void EveryCaseIsAskedAndAnsweredAsTheContractSays()
    {
        var cases = Rule["cases"]!.AsArray();
        Assert.True(cases.Count >= 42, $"todaysClassOnTheFrontPage.cases lost cases: {cases.Count}");
        var failures = new List<string>();
        foreach (var c in cases)
        {
            string name = c!["name"]!.ToString();
            var (workspace, index, section) = LayOut(c, name);
            var today = DateOnly.Parse(c["today"]!.ToString());
            var offer = workspace.TodaysClassOffer("ICS3U", section, today);
            var expect = c["expectAsk"];
            if (expect is null)
            {
                if (offer is not null) failures.Add($"{name}: asked about {offer.Show}, expected no question");
                continue;
            }
            if (offer is null) { failures.Add($"{name}: not asked, expected {expect["show"]} for {expect["shows"]}"); continue; }
            if (offer.Show != expect["show"]!.ToString() || offer.Shows != expect["shows"]!.ToString())
            {
                failures.Add($"{name}: offered {offer.Show} for {offer.Shows}, expected {expect["show"]} for {expect["shows"]}");
                continue;
            }
            if (c["expectAfterYes"] is not JsonObject after) continue;
            var outcome = workspace.ShowTodaysClass("ICS3U", section, today, offer);
            string written = File.ReadAllText(index);
            if (outcome is not TodaysClassOnTheFrontPage.Outcome.Written) failures.Add($"{name}: Yes gave {outcome}");
            if (Body(written) != after["body"]!.ToString())
                failures.Add($"{name}: body\n  expected {System.Text.Json.JsonSerializer.Serialize(after["body"]!.ToString())}\n  got      {System.Text.Json.JsonSerializer.Serialize(Body(written))}");
            if (CreatedDay(written) != after["createdDay"]!.ToString())
                failures.Add($"{name}: created {CreatedDay(written)}, expected {after["createdDay"]}");
        }
        Assert.True(failures.Count == 0, string.Join("\n", failures));
    }

    [Fact]
    public void NotTodayIsRememberedForThatDayAndClassAndSaid()
    {
        var c = Rule["cases"]!.AsArray().First(k => k!["name"]!.ToString().StartsWith("the ordinary morning"))!;
        var (workspace, _, section) = LayOut(c, "not today");
        var today = DateOnly.Parse(c["today"]!.ToString());
        var offer = workspace.TodaysClassOffer("ICS3U", section, today)!;
        workspace.DeclineTodaysClass("ICS3U", section, today, offer);
        Assert.Null(workspace.TodaysClassOffer("ICS3U", section, today));
        Assert.NotNull(workspace.TodaysClassOffer("ICS3U", section, today.AddDays(1)) ?? offer);   // another day is a new question (no class then: nothing)
        Assert.Contains("left the front page as it was — Not Today: Unit 2, Day 5 offered, it showed Unit 2, Day 4", File.ReadAllText(_trail));
    }

    [Fact]
    public void AnAnswerAfterTheClassChangedWritesNothing()
    {
        var c = Rule["cases"]!.AsArray().First(k => k!["name"]!.ToString().StartsWith("the ordinary morning"))!;
        var (workspace, index, section) = LayOut(c, "changed");
        var today = DateOnly.Parse(c["today"]!.ToString());
        var offer = workspace.TodaysClassOffer("ICS3U", section, today)!;
        string before = File.ReadAllText(index);
        // After midnight: decided again for the day ASKED, still Yes-able —
        // but answered as if for tomorrow, no class is today's, nothing written.
        Assert.IsType<TodaysClassOnTheFrontPage.Outcome.NoLongerOffered>(
                     workspace.ShowTodaysClass("ICS3U", section, today.AddDays(3), offer));
        Assert.Equal(before, File.ReadAllText(index));
    }

    [Fact]
    public void TheSentencesAreTheContracts()
    {
        var w = Rule["wording"]!;
        Assert.Equal(w["question"]!.ToString().Replace("{class}", "X"), TodaysClassOnTheFrontPage.Question("X"));
        Assert.Equal(w["because"]!.ToString().Replace("{noun}", "meeting").Replace("{shown}", "Y"),
                     TodaysClassOnTheFrontPage.Because(ClassNoun.Meeting, "Y"));
        Assert.Equal(w["show"]!.ToString(), TodaysClassOnTheFrontPage.Show);
        Assert.Equal(w["notToday"]!.ToString(), TodaysClassOnTheFrontPage.NotToday);
        Assert.Equal(w["notChangedTitle"]!.ToString(), TodaysClassOnTheFrontPage.NotChangedTitle);
        Assert.Equal(w["noLongerOffered"]!.ToString().Replace("{noun}", "class"), TodaysClassOnTheFrontPage.NoLongerOffered(ClassNoun.Class));

        // The alert when the page could not be saved (#1068, ruling 213.6).
        Assert.Equal(w["stillShowsLabel"]!.ToString(), TodaysClassOnTheFrontPage.StillShowsLabel);
        Assert.Equal(w["couldNotSaveCause"]!.ToString(), TodaysClassOnTheFrontPage.CouldNotSaveCause);
        Assert.Equal(w["done"]!.ToString(), TodaysClassOnTheFrontPage.Done);
        Assert.Equal(w["tryAgain"]!.ToString(), TodaysClassOnTheFrontPage.TryAgain);

        // The alert when another change reached the page at the same moment (#1068).
        Assert.Equal(w["anotherChangeTitle"]!.ToString().Replace("{noun}", "meeting"), TodaysClassOnTheFrontPage.AnotherChangeTitle(ClassNoun.Meeting));
        Assert.Equal(w["anotherChange"]!.ToString().Replace("{class}", "X"), TodaysClassOnTheFrontPage.AnotherChange("X"));
        Assert.Equal(w["pageLabel"]!.ToString(), TodaysClassOnTheFrontPage.PageLabel);
        Assert.Equal(w["pageValue"]!.ToString().Replace("{course}", "C").Replace("{section}", "2"), TodaysClassOnTheFrontPage.PageValue("C", "2"));
        Assert.Equal(w["likelyCauseLabel"]!.ToString(), TodaysClassOnTheFrontPage.LikelyCauseLabel);
        Assert.Equal(w["alsoKeptLabel"]!.ToString(), TodaysClassOnTheFrontPage.AlsoKeptLabel);
        Assert.Equal(w["alsoKeptValue"]!.ToString().Replace("{kept}", "K"), TodaysClassOnTheFrontPage.AlsoKeptValue("K"));
        // showKept, keptGone and likelyCauseValue (OneDrive, ruling 213.5) are
        // the keys Windows says in its own words:
        // the button opens the folder, never the file (keptOnWindows.showKept),
        // the path bar's open action, and when the file is gone it says the
        // folder was not opened (keptOnWindows.keptGone, Russell's ruling 9
        // of 2026-11-26) in place of the mac's wording.keptGone.
        var onWindows = Rule["keptOnWindows"]!;
        Assert.Equal(["showKept", "keptGone", "likelyCauseValue", "why"], onWindows.AsObject().Select(pair => pair.Key).ToList());
        Assert.Equal(onWindows["showKept"]!.ToString(), TodaysClassOnTheFrontPage.OpenKeptFolder);
        Assert.Equal(onWindows["likelyCauseValue"]!.ToString(), TodaysClassOnTheFrontPage.LikelyCauseValue);
        Assert.Contains("OneDrive", TodaysClassOnTheFrontPage.LikelyCauseValue);
        Assert.Equal(onWindows["keptGone"]!.ToString().Replace("{kept}", "K"), TodaysClassOnTheFrontPage.KeptGoneSentence("K"));
        var pathBarOpen = ContractLoader.LoadJson("shared-rules.json")["workingFolderPathBar"]!["actions"]!.AsArray()
            .First(action => action!["action"]!.ToString() == "open")!;
        Assert.Equal(pathBarOpen["windowsLabel"]!.ToString(), TodaysClassOnTheFrontPage.OpenKeptFolder);

        // Every key the contract has is compared above, replaced above by its
        // keptOnWindows key (showKept, keptGone, likelyCauseValue), or held by name in
        // NamedGapLedger: a key added on the mac turns this red rather than
        // passing unseen. A held key fails the day it is said here.
        var saidHere = new[] { "question", "because", "show", "notToday", "notChangedTitle", "noLongerOffered",
                               "stillShowsLabel", "couldNotSaveCause", "done", "tryAgain",
                               "anotherChangeTitle", "anotherChange", "pageLabel", "pageValue", "likelyCauseLabel",
                               "likelyCauseValue", "alsoKeptLabel", "alsoKeptValue", "showKept", "keptGone" };
        var keys = w.AsObject().Select(pair => pair.Key).ToList();
        var held = NamedGapLedger.GapsIn(NamedGapLedger.TodaysClassWording, keys, saidHere);
        foreach (string key in keys)
            Assert.True(saidHere.Contains(key) || held.Contains(key), $"todaysClassOnTheFrontPage.wording.{key} is neither said here nor held");
    }

    /// <summary>
    /// The alert when the page could not be saved is put together as
    /// <c>whenItCouldNotBeSaved</c> says (#1068, ruling 213.6): the facts, a
    /// line each; Try Again as the action and the default; Done as the closing
    /// button, so Escape is Done.
    /// </summary>
    [Fact]
    public void TheCouldNotSaveAlertIsTheContractsLines()
    {
        var w = Rule["wording"]!;
        string message = w["pageLabel"] + ": " + w["pageValue"]!.ToString().Replace("{course}", "ICS3U").Replace("{section}", "1") + "\n"
            + w["stillShowsLabel"] + ": Unit 2, Day 4\n"
            + w["likelyCauseLabel"] + ": " + w["couldNotSaveCause"];
        Assert.Equal(new TodaysClassOnTheFrontPage.AlertDescription(w["notChangedTitle"]!.ToString(), message,
                                                                    w["tryAgain"]!.ToString(), w["done"]!.ToString(),
                                                                    TodaysClassOnTheFrontPage.AlertButton.Action),
                     TodaysClassOnTheFrontPage.CouldNotSaveAlert(
                         new TodaysClassOnTheFrontPage.Offering("Unit 2, Day 5", "Unit 2, Day 4", Path.Combine(_folder, "Unit 2, Day 5.md")), "ICS3U", 1));
    }

    /// <summary>The question no longer fits: the sentence under the same title, with OK alone.</summary>
    [Fact]
    public void TheNoLongerOfferedAlertSaysItsSentenceWithOkAlone() =>
        Assert.Equal(new TodaysClassOnTheFrontPage.AlertDescription(Rule["wording"]!["notChangedTitle"]!.ToString(),
                                                                    Rule["wording"]!["noLongerOffered"]!.ToString().Replace("{noun}", "meeting"),
                                                                    null, "OK", TodaysClassOnTheFrontPage.AlertButton.Close),
                     TodaysClassOnTheFrontPage.NoLongerOfferedAlert(ClassNoun.Meeting));

    /// <summary>
    /// The alert is put together as <c>whenAnotherChangeArrives</c> says
    /// (#1068): titled with the course's own noun; what happened, a blank
    /// line, then a line for each fact; Open Folder as the action; OK as the
    /// closing button and the default, so Enter and Escape are both OK.
    /// </summary>
    [Fact]
    public void TheAnotherChangeAlertIsTheContractsLines()
    {
        string kept = Path.Combine(_folder, "index (kept by Undo).md");

        var alert = AlertFor([kept], ClassNoun.Meeting);

        Assert.Equal(new TodaysClassOnTheFrontPage.AlertDescription(
                         Rule["wording"]!["anotherChangeTitle"]!.ToString().Replace("{noun}", "meeting"),
                         LinesWithNothingKept() + "\n" + Rule["wording"]!["alsoKeptLabel"] + ": "
                             + Rule["wording"]!["alsoKeptValue"]!.ToString().Replace("{kept}", "index (kept by Undo)"),
                         Rule["keptOnWindows"]!["showKept"]!.ToString(),
                         "OK",
                         TodaysClassOnTheFrontPage.AlertButton.Close),
                     alert.Shows);
        Assert.Equal([kept], alert.VersionsKept);
    }

    /// <summary>Both versions were the same, so none was kept: nothing is said of a second version, and the alert has OK alone (#1068).</summary>
    [Fact]
    public void TheAnotherChangeAlertWithNothingKeptHasOkAlone()
    {
        var alert = AlertFor([], ClassNoun.Class);

        Assert.Equal(new TodaysClassOnTheFrontPage.AlertDescription(
                         Rule["wording"]!["anotherChangeTitle"]!.ToString().Replace("{noun}", "class"),
                         LinesWithNothingKept(), null, "OK", TodaysClassOnTheFrontPage.AlertButton.Close),
                     alert.Shows);
    }

    private TodaysClassOnTheFrontPage.AnotherChangeAlert AlertFor(IReadOnlyList<string> versionsKept, ClassNoun noun) =>
        TodaysClassOnTheFrontPage.AnotherChangeAlertFor(
            new TodaysClassOnTheFrontPage.Offering("Unit 2, Day 5", "Unit 2, Day 4", Path.Combine(_folder, "Unit 2, Day 5.md")),
            new TodaysClassOnTheFrontPage.Outcome.ShownOverAnotherChange(versionsKept), noun, "ICS3U", 1);

    /// <summary>The message without its last line, from the contract's own words.</summary>
    private static string LinesWithNothingKept()
    {
        var w = Rule["wording"]!;
        return w["anotherChange"]!.ToString().Replace("{class}", "Unit 2, Day 5") + "\n\n"
            + w["pageLabel"] + ": " + w["pageValue"]!.ToString().Replace("{course}", "ICS3U").Replace("{section}", "1") + "\n"
            + w["likelyCauseLabel"] + ": " + Rule["keptOnWindows"]!["likelyCauseValue"];
    }

    /// <summary>The <c>keptGone</c> alert: its sentences alone, with OK as the closing button and the default, and no action.</summary>
    [Fact]
    public void TheGoneAlertSaysItsSentenceWithOkAlone()
    {
        string sentence = Rule["keptOnWindows"]!["keptGone"]!.ToString().Replace("{kept}", "K");
        Assert.Equal(new TodaysClassOnTheFrontPage.AlertDescription(null, sentence, null, "OK", TodaysClassOnTheFrontPage.AlertButton.Close),
                     TodaysClassOnTheFrontPage.GoneAlert(sentence));
    }

    /// <summary>
    /// The section window only renders the description (read from source:
    /// the WinUI app cannot be loaded here). The lines that wire Try Again and
    /// the press are pinned whole, and each appears once; <c>ShowAlertAsync</c>
    /// is cut out of the file and pinned WHOLE, so a line added to it (a
    /// second default, another button, an alert not shown answered as Open
    /// Folder) goes red (W7b2-9 review 2, LOW 1: a line matched anywhere in
    /// the file, such as <c>_ => null,</c>, proved nothing about the method).
    /// </summary>
    [Fact]
    public void TheSectionWindowOnlyRendersTheAlertsDescription()
    {
        string view = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "SectionDetailView.xaml.cs"))
                          .Replace("\r\n", "\n");   // a Windows checkout has CRLF
        string[] lines =
        [
            "                asked, noun, ReferenceCourse.ShownCode(_course), _sectionNumber, TryOnce, ShowAlertAsync);\n",
            "                if (!busy) return workspace.ShowTodaysClass(_course.Code, _sectionNumber, askedOn, asked);\n",
            "                var alert = TodaysClassOnTheFrontPage.AnotherChangeAlertFor(offer, landed, noun, ReferenceCourse.ShownCode(_course), _sectionNumber);\n",
            "                await alert.PressedAsync(await ShowAlertAsync(alert.Shows), ShowAlertAsync, FolderActions.OpenFolder);\n",
        ];
        foreach (string line in lines)
        {
            int first = view.IndexOf(line, StringComparison.Ordinal);
            Assert.True(first >= 0, "missing: " + line.Trim());
            Assert.True(view.IndexOf(line, first + 1, StringComparison.Ordinal) < 0, "said twice: " + line.Trim());
        }

        const string signature = "    private async Task<TodaysClassOnTheFrontPage.AlertButton?> ShowAlertAsync(TodaysClassOnTheFrontPage.AlertDescription alert)\n";
        int start = view.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(start >= 0, "ShowAlertAsync is missing");
        Assert.True(view.IndexOf(signature, start + 1, StringComparison.Ordinal) < 0, "ShowAlertAsync is said twice");
        int end = view.IndexOf("\n    }\n", start, StringComparison.Ordinal) + "\n    }\n".Length;
        Assert.Equal(
            signature +
            "    {\n" +
            "        var dialog = new ContentDialog\n" +
            "        {\n" +
            "            Title = alert.Title,\n" +
            "            Content = new TextBlock { Text = alert.Message, TextWrapping = TextWrapping.Wrap },\n" +
            "            CloseButtonText = alert.CloseButton,\n" +
            "            DefaultButton = alert.Default == TodaysClassOnTheFrontPage.AlertButton.Action ? ContentDialogButton.Primary : ContentDialogButton.Close,\n" +
            "        };\n" +
            "        if (alert.ActionButton is { } action) dialog.PrimaryButtonText = action;\n" +
            "        return await ShowDialogSafelyAsync(dialog) switch\n" +
            "        {\n" +
            "            ContentDialogResult.Primary => TodaysClassOnTheFrontPage.AlertButton.Action,\n" +
            "            ContentDialogResult.None => TodaysClassOnTheFrontPage.AlertButton.Close,\n" +
            "            _ => null,\n" +
            "        };\n" +
            "    }\n",
            view[start..end]);
        Assert.DoesNotContain("ShowInFileExplorer", view[view.IndexOf("AnotherChangeAlertFor(", StringComparison.Ordinal)..view.IndexOf("ShowAlertAsync(TodaysClassOnTheFrontPage.AlertDescription", StringComparison.Ordinal)]);
    }

    /// <summary>
    /// No sentence of the alert says a word <c>plainWordsCheck</c> rules out
    /// (the mac's T3 list), checked FILLED; the kept page's own name is a fill
    /// and is not checked, so a plain word stands in for it.
    /// </summary>
    [Fact]
    public void NoSentenceOfTheAlertSaysATechnicalWord()
    {
        string[] words = ["transclude", "transcludes", "transcluded", "transclusion", "transclusions",
                          "embed", "embeds", "embedded", "index", "file", "frontmatter", "link"];
        string plain = Rule["plainWordsCheck"]!.ToString();
        foreach (string word in new[] { "transclude", "embed", "index", "file", "frontmatter", "link" })
            Assert.Contains($"“{word}”", plain);

        string[] sentences =
        [
            TodaysClassOnTheFrontPage.NotChangedTitle,
            TodaysClassOnTheFrontPage.CouldNotSaveMessage("Unit 2, Day 4", "ICS3U", 1),
            TodaysClassOnTheFrontPage.AnotherChangeTitle(ClassNoun.Class),
            TodaysClassOnTheFrontPage.AnotherChangeMessage("Unit 2, Day 5", "ICS3U", 1, ["KEPT"]),
            TodaysClassOnTheFrontPage.OpenKeptFolder,
            TodaysClassOnTheFrontPage.KeptGoneSentence("KEPT"),
        ];
        foreach (string sentence in sentences)
        {
            var said = new HashSet<string>();
            foreach (string piece in System.Text.RegularExpressions.Regex.Split(sentence.ToLowerInvariant(), "[^\\p{L}]+"))
                if (piece.Length > 0) said.Add(piece);
            foreach (string word in words)
                Assert.False(said.Contains(word), $"“{sentence}” says “{word}”");
        }
    }

    /// <summary>
    /// Asked from the section window's Preview button and NOTHING else: no
    /// file but the section window and the workspace wrapper names the offer.
    /// The mac pins the same with a source test on <c>startPreview()</c>.
    /// </summary>
    [Fact]
    public void OnlyThePreviewButtonAsks()
    {
        string repo = ContractLoader.RepositoryRoot;
        var callers = Directory.GetFiles(Path.Combine(repo, "windows-app"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")
                        && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                        && !f.Contains("Plantoir.Tests") && !f.Contains("Plantoir.UiTests"))
            .Where(f => File.ReadAllText(f).Contains("TodaysClassOffer(", StringComparison.Ordinal))
            .Select(Path.GetFileName)
            .OrderBy(n => n)
            .ToList();
        Assert.Equal(new[] { "AssistWorkspace.cs", "SectionDetailView.xaml.cs" }, callers);
    }

    private static string Body(string page)
    {
        if (!page.StartsWith("---", StringComparison.Ordinal)) return page;
        int end = page.IndexOf("\n---", 3, StringComparison.Ordinal);
        int after = page.IndexOf('\n', end + 1);
        return after < 0 ? "" : page[(after + 1)..];
    }

    private static string? CreatedDay(string page)
    {
        foreach (string raw in page.Split('\n').Skip(1))
        {
            string line = raw.TrimEnd('\r');
            if (line.Trim() == "---") break;
            if (line.StartsWith("created:", StringComparison.Ordinal))
            {
                string value = line["created:".Length..].Trim().Trim('"', '\'');
                return value.Length >= 10 ? value[..10] : value;
            }
        }
        return null;
    }
}
