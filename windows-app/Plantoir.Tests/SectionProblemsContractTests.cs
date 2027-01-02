using System.Reflection;
using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// <c>contracts/shared-rules.json</c> → <c>sectionProblems</c> (#734, the mac's
/// #717): the three case lists run here as the mac runs them, and every list
/// and word this app retypes pinned key by key. The mac's twin is
/// <c>SectionProblemsTests.swift</c>. <c>rowCases</c> are the shared Python's
/// and run through <c>PythonToolchainTests</c>.
/// </summary>
public class SectionProblemsContractTests
{
    private static JsonNode Section() => ContractLoader.LoadJson("shared-rules.json")["sectionProblems"]!;

    private static SectionProblemsRecord Made(string builtAt, IReadOnlyList<SectionProblemRow> rows,
        IReadOnlyList<string>? pagesShown = null, bool siteSaidComplete = true, int section = 1,
        IReadOnlyList<string>? newIds = null, IReadOnlyList<string>? goneIds = null, string alertKey = "B") => new()
    {
        Course = "MPM2D", Section = section, BuildId = "B",
        BuiltAt = DateTimeOffset.Parse(builtAt, System.Globalization.CultureInfo.InvariantCulture),
        Rows = rows, PagesShown = pagesShown ?? Array.Empty<string>(), SiteSaidComplete = siteSaidComplete,
        NewIds = newIds ?? Array.Empty<string>(), GoneIds = goneIds ?? Array.Empty<string>(), AlertKey = alertKey,
    };

    public static IEnumerable<object[]> RowStateCaseNames() =>
        ContractLoader.LoadJson("shared-rules.json")["sectionProblems"]!["rowState"]!["cases"]!.AsArray()
            .Select(c => new object[] { c!["name"]!.ToString() });

    /// <summary>
    /// <c>rowState.cases</c>: a row is "fixed in the source" only when another
    /// section's LATER build shows the page with no problem of that kind on
    /// it — never for a link, a reason about the machine, a page that section
    /// does not show, an older build, or a site-said kind before that
    /// section's site has said.
    /// </summary>
    [Theory]
    [MemberData(nameof(RowStateCaseNames))]
    public void RowStateCases(string name)
    {
        var testCase = Section()["rowState"]!["cases"]!.AsArray().Single(c => c!["name"]!.ToString() == name)!;
        var row = new SectionProblemRow
        {
            Id = "here", Kind = testCase["kind"]!.ToString(), Page = testCase["page"]!.ToString(),
            Reason = testCase["reason"]?.ToString() ?? "",
        };
        var here = Made(testCase["builtAt"]!.ToString(), new[] { row });
        var others = testCase["others"]!.AsArray().Select(other => Made(
            other!["builtAt"]!.ToString(),
            (other["rows"]?.AsArray() ?? new JsonArray()).Select(r => new SectionProblemRow
                { Id = "there", Kind = r!["kind"]!.ToString(), Page = r["page"]!.ToString() }).ToList(),
            pagesShown: other["pagesShown"]!.AsArray().Select(p => p!.ToString()).ToList(),
            siteSaidComplete: other["siteSaidComplete"]?.GetValue<bool>() ?? false,
            section: 2)).ToList();
        Assert.Equal(testCase["expect"]!.ToString(), SectionProblemsRules.ContractName(SectionProblemsRules.State(row, here, others)));
    }

    [Fact]
    public void ThereAreTwelveRowStateCasesAtLeast() =>
        Assert.True(Section()["rowState"]!["cases"]!.AsArray().Count >= 12);

    /// <summary><c>sectionMarker.cases</c>: the warning stays while the section's OWN record has a row, fixed in the source or not.</summary>
    [Fact]
    public void SectionMarkerCases()
    {
        foreach (var testCase in Section()["sectionMarker"]!["cases"]!.AsArray())
        {
            SectionProblemsRecord? made = null;
            if (testCase!["rows"] is JsonArray states)
                made = Made("2026-11-01T09:00:00Z", states.Select((_, index) => new SectionProblemRow
                    { Id = $"row{index}", Kind = "figuresCouldNotBeDrawn", Page = "Unit 1/Graphs" }).ToList());
            Assert.True(SectionProblemsRules.HasMarker(made) == testCase["expect"]!.GetValue<bool>(), testCase["name"]!.ToString());
        }
    }

    /// <summary>
    /// <c>band.cases</c>, through the answers FILE: "answered" is read back
    /// from disk, as a relaunch (or a second marker of the same build) reads it.
    /// </summary>
    [Fact]
    public void BandCases()
    {
        string workingFolder = Path.Combine(Path.GetTempPath(), "plantoir-alert-cases-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(workingFolder);
        try
        {
            foreach (var testCase in Section()["band"]!["cases"]!.AsArray())
            {
                string name = testCase!["name"]!.ToString();
                int newCount = testCase["new"]!.GetValue<int>(), goneCount = testCase["gone"]!.GetValue<int>();
                var made = Made("2026-11-01T09:00:00Z",
                    Enumerable.Range(0, newCount).Select(i => new SectionProblemRow { Id = $"figuresCouldNotBeDrawn|p|tikz|k{i}", Kind = "figuresCouldNotBeDrawn" }).ToList(),
                    newIds: Enumerable.Range(0, newCount).Select(i => $"figuresCouldNotBeDrawn|p|tikz|k{i}").ToList(),
                    goneIds: Enumerable.Range(0, goneCount).Select(i => $"quizzesNotReady|p|{i}").ToList(),
                    alertKey: "key-" + name);
                IReadOnlySet<string> answered = new HashSet<string>();
                if (testCase["answered"]?.GetValue<bool>() == true)
                {
                    var kept = ProblemsAcknowledgements.Read(workingFolder);
                    kept.RememberAnswered(made.AlertKey, "MPM2D", 1);
                    kept.Write(workingFolder);
                    answered = ProblemsAcknowledgements.Read(workingFolder).Answered("mpm2d", 1);
                }
                Assert.True(SectionProblemsRules.UnansweredIds(made, answered, new HashSet<string>()).Count > 0 == testCase["expect"]!.GetValue<bool>(), name);
            }
        }
        finally { try { File.Delete(ProblemsAcknowledgements.PathFor(workingFolder)); Directory.Delete(workingFolder, true); } catch { } }
    }

    /// <summary>The lists retyped in <see cref="SectionProblemsRules"/> and the record's constants are the contract's.</summary>
    [Fact]
    public void TheRulesAreTheContracts()
    {
        var problems = Section();
        var rule = problems["rowState"]!;
        // A kind this app has no label for yet is held open by name in every list here that names it.
        var heldKinds = HeldKinds();
        Assert.Equal(rule["clearsAcrossSections"]!.AsArray().Select(k => k!.ToString()).Where(k => !heldKinds.Contains(k)).ToHashSet(),
                     SectionProblemsRules.ClearsAcrossSections.ToHashSet());
        var machine = rule["notAboutThePage"]!.AsObject();
        Assert.Equal(machine.Select(p => p.Key).ToHashSet(), SectionProblemsRules.NotAboutThePage.Keys.ToHashSet());
        foreach (var (kind, reasons) in machine)
            Assert.Equal(reasons!.AsArray().Select(r => r!.ToString()).ToHashSet(), SectionProblemsRules.NotAboutThePage[kind].ToHashSet());
        var kinds = problems["kinds"]!.AsArray();
        Assert.Equal(kinds.Where(k => k!["from"]!.ToString() == "site").Select(k => k!["kind"]!.ToString()).Where(k => !heldKinds.Contains(k)).ToHashSet(),
                     SectionProblemsRules.SaidByTheSite.ToHashSet());
        foreach (string kind in heldKinds)
        {
            Assert.False(SectionProblemsRules.ClearsAcrossSections.Contains(kind), $"{kind} is held as no kind here, and SectionProblemsRules.ClearsAcrossSections names it");
            Assert.False(SectionProblemsRules.SaidByTheSite.Contains(kind), $"{kind} is held as no kind here, and SectionProblemsRules.SaidByTheSite names it");
            Assert.False(SectionProblemsRules.NotAboutThePage.ContainsKey(kind), $"{kind} is held as no kind here, and SectionProblemsRules.NotAboutThePage names it");
        }
        Assert.Equal(problems["marker"]!["prefix"]!.ToString(), SectionProblemsMarker.Prefix);
        Assert.Equal(problems["band"]!["acknowledgedKept"]!.GetValue<int>(), ProblemsAcknowledgements.Kept);
        Assert.Equal(problems["file"]!["name"]!.ToString(), SectionProblemsRecord.FileName);
        Assert.Equal(problems["file"]!["version"]!.GetValue<int>(), SectionProblemsRecord.Version);
    }

    /// <summary>Each kind's label and scope, key by key, and no more.</summary>
    [Fact]
    public void KindsAndScopesAreTheContracts()
    {
        var all = Section()["kinds"]!.AsArray();
        var heldKinds = HeldKinds();
        var kinds = all.Where(k => !heldKinds.Contains(k!["kind"]!.ToString())).ToList();
        // Thirty-two kinds this app has (twelve of them the website check's,
        // #1233), whatever is held: a held kind cannot take a real one's place in the count.
        Assert.Equal(32, kinds.Count);
        Assert.Equal(kinds.ToDictionary(k => k!["kind"]!.ToString(), k => k!["label"]!.ToString()),
                     SectionProblemsWording.KindLabels.ToDictionary(p => p.Key, p => p.Value));
        Assert.Equal(kinds.ToDictionary(k => k!["kind"]!.ToString(), k => k!["scope"]!.ToString()),
                     SectionProblemsWording.KindScopes.ToDictionary(p => p.Key, p => p.Value));
        foreach (string kind in heldKinds)
            Assert.False(SectionProblemsWording.KindScopes.ContainsKey(kind), $"{kind} is held as no kind here, and SectionProblemsWording.KindScopes names it");
    }

    /// <summary>
    /// The kinds <see cref="NamedGapLedger.SectionProblemKinds"/> holds open,
    /// checked both ways: closed the day <c>SectionProblemsWording.KindLabels</c>
    /// names one, withdrawn the day the contract's <c>kinds</c> no longer does.
    /// </summary>
    private static IReadOnlyCollection<string> HeldKinds() =>
        NamedGapLedger.GapsIn(NamedGapLedger.SectionProblemKinds,
            Section()["kinds"]!.AsArray().Select(k => k!["kind"]!.ToString()),
            SectionProblemsWording.KindLabels.Keys);

    /// <summary>Every word, key by key, one constant each, its name the key with a capital — and no more.</summary>
    [Fact]
    public void WordsAreTheContracts()
    {
        // Last found is no column any more (ruling 306.3), on either platform.
        var words = Section()["words"]!.AsObject().Where(word => word.Key != "columnLastFound").ToList();
        var members = typeof(SectionProblemsWording).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral && f.FieldType == typeof(string))
            .ToDictionary(f => f.Name, f => (string)f.GetValue(null)!);
        // Said under the list and never as a word of the table (#1235): problemParts' own.
        var parts = Section()["problemParts"]!;
        Assert.Equal(parts["lastFound"]!.ToString(), members[nameof(SectionProblemsWording.LastFound)]);
        Assert.Equal(parts["line"]!["line"]!.ToString(), members[nameof(SectionProblemsWording.NameWithItsLine)]);
        members.Remove(nameof(SectionProblemsWording.LastFound));
        members.Remove(nameof(SectionProblemsWording.NameWithItsLine));
        Assert.Equal(16, words.Count);
        foreach (var (key, value) in words)
        {
            string name = char.ToUpperInvariant(key[0]) + key[1..];
            Assert.True(members.ContainsKey(name), $"sectionProblems.words.{key} has no constant here.");
            Assert.Equal(value!.ToString(), members[name]);
        }
        Assert.Equal(words.Count, members.Count);
    }

    /// <summary>The fillers say the contract's words with their values in, in one pass.</summary>
    [Fact]
    public void TheFillersSayTheContractsWords()
    {
        var words = Section()["words"]!;
        Assert.Null(SectionProblemsWording.BandLine(0, "MPM2D", 1));
        Assert.Equal(words["bandOne"]!.ToString().Replace("{course}", "MPM2D").Replace("{section}", "1"),
                     SectionProblemsWording.BandLine(1, "MPM2D", 1));
        Assert.Equal(words["bandSeveral"]!.ToString().Replace("{count}", "3").Replace("{course}", "MPM2D").Replace("{section}", "2"),
                     SectionProblemsWording.BandLine(3, "MPM2D", 2));
        // One pass: a brace inside a VALUE is never read as a placeholder.
        Assert.Equal(words["intro"]!.ToString().Replace("{section}", "4").Replace("{course}", "A{section}B"),
                     SectionProblemsWording.IntroFor("A{section}B", 4));
    }

    /// <summary>
    /// The app's read stands in a launcher's way as little as Windows allows
    /// (#734 review, finding 2). MEASURED on this PC: os.replace (and .NET's
    /// overwriting move) is refused while ANY handle has the file open, delete
    /// sharing or not — so sharing cannot fix it, and the shared Python
    /// retries a refused replace instead (<c>section_problems._write</c>,
    /// <c>test_a_record_a_reader_holds_open_is_replaced_once_the_reader_lets_go</c>).
    /// What the app owes, pinned here: its open shares DELETE, so an archive
    /// or a discarded build can remove the section's folder under a read; and
    /// a read has let go of the file by the time it returns.
    /// </summary>
    [Fact]
    public void TheAppsReadSharesDeleteAndLetsGoBeforeItReturns()
    {
        string folder = Path.Combine(Path.GetTempPath(), "plantoir-record-share-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(folder);
        try
        {
            string path = Path.Combine(folder, SectionProblemsRecord.FileName);
            File.WriteAllText(path, RecordJson);
            using (SectionProblemsRecord.OpenShared(path))
                File.Delete(path);   // refused with read-only sharing
            File.WriteAllText(path, RecordJson);
            Assert.NotNull(SectionProblemsRecord.Read(path));
            string script = Path.Combine(folder, "replace.py");
            File.WriteAllText(script, "import os, sys\nopen(sys.argv[1] + '.py', 'w').write('{}')\nos.replace(sys.argv[1] + '.py', sys.argv[1])\n");
            var python = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("python", $"\"{script}\" \"{path}\"")
                { UseShellExecute = false, RedirectStandardError = true, CreateNoWindow = true })!;
            string error = python.StandardError.ReadToEnd();
            python.WaitForExit(30000);
            Assert.True(python.ExitCode == 0, "os.replace was refused after the app's read returned: " + error);
            Assert.Equal("{}", File.ReadAllText(path));
        }
        finally { try { Directory.Delete(folder, true); } catch { } }
    }

    /// <summary>Rule 1: nothing the tab, the marker or the alert says names the machinery.</summary>
    [Fact]
    public void NoWordNamesTheMachinery()
    {
        var texts = Section()["words"]!.AsObject().Select(p => p.Value!.ToString())
            .Concat(SectionProblemsWording.KindLabels.Values);
        foreach (string text in texts)
            foreach (string word in new[] { "script", "Docker", "container", "toolchain", "Python", "JSON", "marker", "record", "launcher" })
                Assert.False(text.Contains(word, StringComparison.OrdinalIgnoreCase), $"{word} in: {text}");
    }

    /// <summary>The trail's line names kinds once each, in the order met, and never a page.</summary>
    [Fact]
    public void TheTrailLineNamesKindsOnceAndNeverAPage()
    {
        var read = SectionProblemsRecord.Parse(RecordJson)!;
        string line = SectionProblemsRules.TrailLine(read);
        Assert.Equal("the preview found 1 new and 1 fewer problems (new: figuresCouldNotBeDrawn; gone: quizzesNotReady)", line);
        Assert.DoesNotContain("Unit 1", line);
        Assert.Equal("figuresCouldNotBeDrawn, quizzesNotReady",
                     SectionProblemsRules.KindsNamed(new[] { "figuresCouldNotBeDrawn|a", "quizzesNotReady|b|#2", "figuresCouldNotBeDrawn|c" }));
        Assert.Equal("none", SectionProblemsRules.KindsNamed(Array.Empty<string>()));
        Assert.Equal("answered the line about new problems: Dismiss", SectionProblemsRules.AnswerLine(SectionProblemsRules.AnsweredDismiss));
        // The contract's line template, with its {course}/{section} · front
        // that ActivityTrail.Note writes on every line here.
        string template = ContractLoader.LoadJson("shared-rules.json")["activityTrail"]!["mustRecord"]!.AsArray()
            .Single(e => e!["event"]!.ToString() == ActivityTrail.KeyFor(ActivityTrail.Event.ProblemsChanged))!["line"]!.ToString();
        Assert.StartsWith("{course}/{section} · the {occasion} found {new} new and {gone} fewer problems (new: {kinds}; gone: {kinds})", template);
    }

    /// <summary>Each line's Dismiss is named with the button's own word first, then its line (#991): two can show at once.</summary>
    [Fact]
    public void EachDismissSaysWhichLineItAnswers()
    {
        string problems = SectionProblemsWording.BandLine(2, "MPM2D", 1)!;
        string hiddenPages = Plantoir.Core.Assist.LinksChecklistWording.BandLine(2)!;
        string word = Section()["words"]!["dismiss"]!.ToString();
        Assert.Equal($"{word}: {problems}", SectionProblemsWording.DismissNamed(problems));
        Assert.Equal($"{word}: {hiddenPages}", SectionProblemsWording.DismissNamed(hiddenPages));
        string view = System.IO.File.ReadAllText(System.IO.Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "SectionDetailView.xaml.cs"));
        Assert.Contains("AutomationProperties.SetName(dismiss, SectionProblemsWording.DismissNamed(sentence));", view);
        Assert.Contains("ShowALine(NewProblemsLine, NewProblemsText, NewProblemsDismiss, problems,", view);
        Assert.Contains("ShowALine(HiddenPagesLine, HiddenPagesText, HiddenPagesDismiss, hiddenPages,", view);
    }

    /// <summary>The marker the contract's example prints, read from its prefix onward — glued behind half a line too — and kept out of the console.</summary>
    [Fact]
    public void TheMarkerIsReadFromItsPrefixOnward()
    {
        string example = Section()["marker"]!["examples"]!.AsArray()[0]!.ToString();
        var read = SectionProblemsMarker.Parse("Building…" + example);
        Assert.NotNull(read);
        Assert.Equal(("MPM2D", 1, 3, 1, 0), (read!.Course, read.Section, read.Rows, read.New, read.Gone));
        Assert.Equal("20261101T130000Z-1a2b3c4d", read.AlertKey);
        Assert.True(TranscriptBuilder.IsMachineLine(example), "the marker is kept out of the console");
        var dispatched = BuildMachineLines.Record(example);
        Assert.True(dispatched.WasMachineLine);
        Assert.Equal(read, dispatched.Problems);
        Assert.Null(SectionProblemsMarker.Parse("PLANTOIR_PROBLEMS: {not json"));
        Assert.Null(SectionProblemsMarker.Parse("PLANTOIR_PROBLEMS: {\"course\": \"X\"}"));
    }

    /// <summary>A record in the shape <c>scripts/section_problems.py</c> writes is read whole; another version, or nonsense, is no record.</summary>
    [Fact]
    public void TheRecordIsReadAsTheBuildWritesIt()
    {
        var read = SectionProblemsRecord.Parse(RecordJson)!;
        Assert.Equal(("MPM2D", 1, "preview", 2), (read.Course, read.Section, read.Occasion, read.Rows.Count));
        Assert.Equal("figuresCouldNotBeDrawn", read.Rows[0].Kind);
        Assert.Equal("Unit 1/Graphs", read.Rows[0].Page);
        Assert.Equal("deploy", read.Rows[1].From);
        Assert.True(read.Rows[1].Carried);
        Assert.NotNull(read.Rows[0].FirstSeen);
        Assert.Equal(new[] { "figuresCouldNotBeDrawn|Unit 1/Graphs|tikz|k1" }, read.NewIds);
        Assert.Equal("B2", read.AlertKey);
        Assert.Equal(SectionProblemsWording.WholeSection, SectionProblemsWording.PageColumn(read.Rows[1], read.Section));
        Assert.Equal(SectionProblemsWording.WholeCourse, SectionProblemsWording.PageColumn(new SectionProblemRow { Id = "mediaFolderMissing", Kind = "mediaFolderMissing" }, 1));
        Assert.Null(SectionProblemsRecord.Parse(RecordJson.Replace("\"version\": 1", "\"version\": 2")));
        Assert.Null(SectionProblemsRecord.Parse("{not"));
        Assert.Null(SectionProblemsRecord.Parse(""));
        Assert.Equal("quizzesNotReady", SectionProblemsRecord.KindOfId("quizzesNotReady|Unit 1/Quiz|#2"));
        Assert.Equal("mediaFolderMissing", SectionProblemsRecord.KindOfId("mediaFolderMissing"));
    }

    /// <summary>The record of one row whose parts are <paramref name="words"/>, read as the app reads it.</summary>
    private static SectionProblemRow RowSaying(string kind, string page, JsonObject words)
    {
        var row = new JsonObject
        {
            ["id"] = kind + "|" + page, ["kind"] = kind, ["page"] = page, ["reason"] = "r", ["item"] = "the item", ["sentence"] = "the sentence",
            ["detail"] = "the detail", ["fixable"] = false, ["prompt"] = "the prompt", ["from"] = "build",
        };
        foreach (var (part, text) in words) if (text is not null) row[part] = text.ToString();
        return SectionProblemsRecord.Parse(new JsonObject
        {
            ["version"] = 1, ["course"] = "MPM2D", ["section"] = 1, ["buildId"] = "B",
            ["builtAt"] = "2026-12-30T21:10:00Z", ["occasion"] = "preview", ["rows"] = new JsonArray(row),
        }.ToJsonString())!.Rows.Single();
    }

    /// <summary>
    /// Every problem the contract has words for (<c>problemParts.kinds</c>, a
    /// plot's <c>plotRows</c>, and a 3D model's and a circuit's own) goes from
    /// the record to the tab as written: its short name in the Problem column,
    /// and below the list what went wrong, the place, and its paragraphs, the
    /// likely cause left out when there is none (#1235, rulings 306 and 313.4).
    /// </summary>
    [Fact]
    public void EveryProblemIsNamedInTheListAndExplainedBelowIt()
    {
        var rules = ContractLoader.LoadJson("shared-rules.json");
        var parts = rules["sectionProblems"]!["problemParts"]!;
        var all = new List<(string Kind, JsonObject Words)>();
        foreach (var (kind, entry) in parts["kinds"]!.AsObject())
            foreach (string table in new[] { "rows", "plotRows", "rowsWhenNothingWasSaid", "rowsWhenNotKnown" })
                foreach (var (_, words) in entry![table]?.AsObject() ?? new JsonObject())
                    foreach (var one in words is JsonArray several ? several.AsEnumerable() : new[] { words })
                        all.Add((kind, one!.AsObject()));
        foreach (string kind in new[] { "modelsNotReady", "circuitsNotReady" })
        {
            var elsewhere = parts["elsewhere"]![kind]!;
            JsonNode held = rules;
            foreach (string key in elsewhere["rows"]!.ToString().Split('.')) held = held[key]!;
            foreach (var (_, words) in held.AsObject())
            {
                var made = new JsonObject();
                foreach (var (part, key) in elsewhere["parts"]!.AsObject()) made[part] = words![key!.ToString()]?.ToString();
                all.Add((kind, made));
            }
        }
        Assert.True(all.Count >= 150, $"only {all.Count} problems");

        foreach (var (kind, words) in all)
        {
            string name = words["name"]!.ToString(), wentWrong = words["whatWentWrong"]!.ToString(), whatToDo = words["whatToDo"]!.ToString();
            string? cause = words["likelyCause"]?.ToString();
            var row = RowSaying(kind, "Unit 1/Graphs", new JsonObject
                { ["name"] = name, ["place"] = "Unit 1/Graphs, line 7", ["whatWentWrong"] = wentWrong, ["likelyCause"] = cause, ["whatToDo"] = whatToDo });
            Assert.Equal(name, SectionProblemsWording.ProblemColumn(row, SectionProblemsRules.RowState.Current));
            var explained = SectionProblemsWording.ExplanationOf(row, 1);
            Assert.Equal((wentWrong, "Unit 1/Graphs, line 7"), (explained.WhatWentWrong, explained.Place));
            Assert.Equal(cause is null ? new[] { whatToDo } : new[] { cause, whatToDo }, explained.Paragraphs);
        }
    }

    /// <summary><c>problemParts.cases</c>, the first seven ruling 313.4's own: the row, the bold sentence and the paragraphs.</summary>
    [Fact]
    public void TheRuledProblemsAreShownWordForWord()
    {
        var cases = Section()["problemParts"]!["cases"]!.AsArray();
        Assert.True(cases.Count >= 15, $"only {cases.Count} cases");
        foreach (var testCase in cases)
        {
            var paragraphs = testCase!["paragraphs"]!.AsArray().Select(one => one!.ToString()).ToList();
            var row = RowSaying(testCase["kind"]!.ToString(), "Unit 1/Graphs", new JsonObject
            {
                ["name"] = testCase["row"]!.ToString(), ["place"] = "Unit 1/Graphs", ["whatWentWrong"] = testCase["whatWentWrong"]!.ToString(),
                ["likelyCause"] = paragraphs.Count > 1 ? paragraphs[0] : null, ["whatToDo"] = paragraphs[^1],
            });
            Assert.Equal(testCase["row"]!.ToString(), SectionProblemsWording.ProblemColumn(row, SectionProblemsRules.RowState.Current));
            var explained = SectionProblemsWording.ExplanationOf(row, 1);
            Assert.Equal(testCase["whatWentWrong"]!.ToString(), explained.WhatWentWrong);
            Assert.Equal(paragraphs, explained.Paragraphs);
        }
    }

    /// <summary>A row an earlier Plantoir wrote has no parts: its item names it, and its sentence and detail explain it (<c>problemParts.note</c>).</summary>
    [Fact]
    public void ARowWithNoPartsIsNamedByItsItemAndExplainedByItsSentence()
    {
        var page = RowSaying("pageSettingsUnreadable", "section1/index", new JsonObject());
        Assert.Equal("the item", SectionProblemsWording.ProblemColumn(page, SectionProblemsRules.RowState.Current));
        var explained = SectionProblemsWording.ExplanationOf(page, 1);
        Assert.Equal(("the sentence", "Front page"), (explained.WhatWentWrong, explained.Place));
        Assert.Equal(new[] { "the detail" }, explained.Paragraphs);
        var course = new SectionProblemRow { Id = "mediaFolderMissing", Kind = "mediaFolderMissing", Sentence = "The Media folder is missing." };
        Assert.Equal("The Media folder is missing.", SectionProblemsWording.ProblemColumn(course, SectionProblemsRules.RowState.Current));
    }

    /// <summary>A row fixed on the page says so in the list, and is explained like the others (page forty-two).</summary>
    [Fact]
    public void ARowFixedOnThePageIsStillExplained()
    {
        var row = RowSaying("quizzesNotReady", "Unit 1/Quiz", new JsonObject
            { ["name"] = "No right answer marked, line 14", ["place"] = "Unit 1/Quiz, question 2, line 14", ["whatWentWrong"] = "w", ["whatToDo"] = "d" });
        Assert.Equal(SectionProblemsWording.FixedInTheSource, SectionProblemsWording.ProblemColumn(row, SectionProblemsRules.RowState.FixedInTheSource));
        Assert.Equal("w", SectionProblemsWording.ExplanationOf(row, 1).WhatWentWrong);
    }

    /// <summary><c>problemParts.copied.cases</c> (ruling 306.4): what Edit ▸ Copy copies of a row.</summary>
    [Fact]
    public void CopyCopiesThePlaceAndEveryParagraph()
    {
        var cases = Section()["problemParts"]!["copied"]!["cases"]!.AsArray();
        Assert.True(cases.Count >= 2, $"only {cases.Count} cases");
        foreach (var testCase in cases)
        {
            var words = new JsonObject { ["name"] = "never copied" };
            foreach (string part in new[] { "place", "whatWentWrong", "likelyCause", "whatToDo" }) words[part] = testCase![part]?.ToString();
            Assert.Equal(testCase!["text"]!.ToString(), SectionProblemsWording.Copied(RowSaying("circuitsNotReady", "Unit 2/Capacitors", words), 1));
        }
    }

    /// <summary>What Narrator reads of the explanation: every line of it, in the order shown, each ending as a sentence does.</summary>
    [Fact]
    public void TheExplanationIsReadAloudInTheOrderShown()
    {
        var explained = new SectionProblemsWording.Explanation("“RC charging.txt” could not be found.", "Unit 2/Capacitors, circuit 1, line 12",
                                                               new[] { "It may have been renamed or moved.", "Put it in Media." });
        Assert.Equal("“RC charging.txt” could not be found. Unit 2/Capacitors, circuit 1, line 12. It may have been renamed or moved. Put it in Media. "
                     + "Last found 28 Dec 2026, 3:14 PM.",
                     SectionProblemsWording.SpokenExplanation(explained, "28 Dec 2026, 3:14 PM"));
    }

    /// <summary>Two rows of one kind on one page with one short name: their boxes and buttons are still told apart, by the place.</summary>
    [Fact]
    public void RowsWithTheSameShortNameAreToldApart()
    {
        SectionProblemRow Sketch(int number) => RowSaying("sketchNotOpenOnTheWebsite", "Unit 1/Circles", new JsonObject
            { ["name"] = "Did not open on the website", ["place"] = $"Unit 1/Circles, sketch {number}", ["whatWentWrong"] = "w", ["whatToDo"] = "d" });
        string Named(int number, bool another) =>
            SectionProblemsWording.NameOfTheRow(Sketch(number), SectionProblemsRules.RowState.Current, 1, another);
        Assert.Equal("GeoGebra sketch, Unit 1/Circles, sketch 1, Did not open on the website", Named(1, another: true));
        Assert.NotEqual(Named(1, another: true), Named(2, another: true));
        Assert.Equal("GeoGebra sketch, Unit 1/Circles", Named(1, another: false));
    }

    /// <summary>
    /// #1271: no two rows of one list have one name, for the row or for its box
    /// and button. Two sketches with one short name; a sketch of another KIND
    /// with the same label on the same page; two files too large, which have no
    /// page; two videos that did not load; and a row alone on its page, whose
    /// names stay short.
    /// </summary>
    [Fact]
    public void NoTwoRowsOfAListShareAName()
    {
        static SectionProblemRow Problem(string kind, string page, string name, string place, string wentWrong) => RowSaying(kind, page, new JsonObject
            { ["name"] = name, ["place"] = place, ["whatWentWrong"] = wentWrong, ["whatToDo"] = "d" });
        var rows = new[]
        {
            Problem("sketchNotOpenOnTheWebsite", "Unit 1/Circles", "Did not open on the website", "Unit 1/Circles, sketch 1", "w"),
            Problem("sketchNotOpenOnTheWebsite", "Unit 1/Circles", "Did not open on the website", "Unit 1/Circles, sketch 2", "w"),
            Problem("geogebraSketchesNotReady", "Unit 1/Circles", "Sketch not found, line 9", "Unit 1/Circles, sketch 3, line 9", "w"),
            Problem("geogebraSketchesNotReady", "Unit 1/Angles", "File not found", "Unit 1/Angles, sketch 1", "w"),
            Problem("sketchNotOpenOnTheWebsite", "Unit 1/Angles", "Did not open on the website", "Unit 1/Angles, sketch 2", "w"),
            Problem("filesTooLargeForCloudflare", "", "Too large for Cloudflare Pages", SectionProblemsWording.WholeSection, "“one.mp4” is too large."),
            Problem("filesTooLargeForCloudflare", "", "Too large for Cloudflare Pages", SectionProblemsWording.WholeSection, "“two.mp4” is too large."),
            Problem("videoNotLoadedOnTheWebsite", "Unit 1/Lesson", "Did not load on the website", "Unit 1/Lesson, video 1", "A YouTube video did not load."),
            Problem("videoNotLoadedOnTheWebsite", "Unit 1/Lesson", "Did not load on the website", "Unit 1/Lesson, video 2", "A YouTube video did not load."),
            Problem("quizzesNotReady", "Unit 1/Quiz", "No right answer marked", "Unit 1/Quiz, question 2", "w"),
        };
        var states = rows.Select(_ => SectionProblemsRules.RowState.Current).ToList();
        var names = SectionProblemsWording.NamesOfTheRows(rows, states, 1);

        Assert.Equal(rows.Length, names.Count);
        Assert.Equal(names.Count, names.Select(name => name.Row).Distinct().Count());
        Assert.Equal(names.Count, names.Select(name => name.Controls).Distinct().Count());
        Assert.Equal("GeoGebra sketch, Circles, Did not open on the website, Unit 1/Circles, sketch 2", names[1].Row);
        Assert.Equal("GeoGebra sketch, Unit 1/Circles, sketch 2, Did not open on the website", names[1].Controls);
        Assert.Equal("GeoGebra sketch, Unit 1/Angles, sketch 1, File not found", names[3].Controls);
        Assert.Equal("GeoGebra sketch, Circles, Sketch not found, line 9, Unit 1/Circles, sketch 3, line 9", names[2].Row);
        Assert.Equal("File too large, Whole section, Too large for Cloudflare Pages, “two.mp4” is too large.", names[6].Row);
        Assert.Equal("File too large, Whole section, Too large for Cloudflare Pages, “two.mp4” is too large.", names[6].Controls);
        Assert.Equal("Video, Lesson, Did not load on the website, Unit 1/Lesson, video 2", names[8].Row);
        Assert.Equal("Video, Unit 1/Lesson, video 2, Did not load on the website", names[8].Controls);
        Assert.Equal("Self-check question, Quiz, No right answer marked, Unit 1/Quiz", names[9].Row);
        Assert.Equal("Self-check question, Unit 1/Quiz", names[9].Controls);
        EveryBoxIsCalledWhatTheContractSays();
    }

    /// <summary>
    /// <c>sectionProblems.spokenNames.cases</c>: a row's box and its repair
    /// button have the contract's <c>boxName</c>, with nothing before it (the
    /// Mac adds its column's name). A row's OWN name is Windows' alone, so it
    /// is only held to be unlike the others'.
    /// </summary>
    private static void EveryBoxIsCalledWhatTheContractSays()
    {
        var cases = Section()["spokenNames"]!["cases"]!.AsArray();
        Assert.True(cases.Count >= 2, $"only {cases.Count} cases");
        foreach (var testCase in cases)
        {
            string name = testCase!["name"]!.ToString();
            var given = testCase["rows"]!.AsArray();
            var rows = given.Select(row => RowSaying(row!["kind"]!.ToString(), row["page"]!.ToString(), new JsonObject
            {
                ["name"] = row["name"]!.ToString(), ["place"] = row["place"]!.ToString(),
                ["whatWentWrong"] = row["whatWentWrong"]!.ToString(), ["whatToDo"] = "d",
            })).ToList();
            var states = rows.Select(_ => SectionProblemsRules.RowState.Current).ToList();
            var names = SectionProblemsWording.NamesOfTheRows(rows, states, testCase["section"]!.GetValue<int>());

            Assert.Equal(given.Select(row => row!["boxName"]!.ToString()), names.Select(one => one.Controls));
            Assert.True(names.Select(one => one.Controls).Distinct().Count() == rows.Count, "two boxes are called the same: " + name);
            Assert.True(names.Select(one => one.Row).Distinct().Count() == rows.Count, "two rows are called the same: " + name);
        }
    }

    /// <summary>
    /// The page and course names a teacher can type are shown as written: a
    /// cmd metacharacter, a quote or a newline in a page's place reaches the
    /// table's columns unchanged (review change 8; handing such text to a
    /// terminal is #736's).
    /// </summary>
    [Fact]
    public void AnAwkwardPageNameIsShownAsWritten()
    {
        string awkward = "Unit 1/50% & more | <yes> ^ \"quoted\"; x\ny";
        var row = new SectionProblemRow { Id = "pageSettingsUnreadable|" + awkward, Kind = "pageSettingsUnreadable", Page = awkward, Name = "“" + awkward + "”" };
        Assert.Equal(awkward, SectionProblemsWording.PageColumn(row, 1));
        Assert.Equal("“" + awkward + "”", SectionProblemsWording.ProblemColumn(row, SectionProblemsRules.RowState.Current));
        Assert.Contains("50% & more Section 1", SectionProblemsWording.IntroFor("50% & more", 1));
    }

    /// <summary>
    /// #777, as ruled: a row's spoken name is the kind, the page's title, what
    /// is wrong, and the page's path LAST and once.
    /// </summary>
    [Theory]
    [InlineData("Unit 1/Graphs", "Can’t be read", "Graphs, Can’t be read, Unit 1/Graphs")]
    [InlineData("Unit 1/Graphs", "Can’t be read, near line 4", "Graphs, Can’t be read, near line 4, Unit 1/Graphs")]
    [InlineData("Graphs", "Can’t be read, near line 4", "Graphs, Can’t be read, near line 4")]
    [InlineData("Unit 1/Day 3", "Leads to Unit 1/Day 30", "Day 3, Leads to Unit 1/Day 30, Unit 1/Day 3")]
    public void ARowsSpokenNameHasItsPathLast(string page, string name, string expected)
    {
        var row = new SectionProblemRow { Id = "x", Kind = "pageSettingsUnreadable", Page = page, Name = name };
        string kind = SectionProblemsWording.LabelOfKind(row.Kind);
        Assert.Equal($"{kind}, {expected}", SectionProblemsWording.SpokenName(row, SectionProblemsRules.RowState.Current, 1));
    }

    /// <summary>
    /// <c>theFrontPage.cases</c> (ruling 274.5): the Page column calls the
    /// section's own front page "Front page"; an index inside a folder keeps
    /// its place, and the row keeps its page.
    /// </summary>
    [Fact]
    public void ThePageColumnCallsTheFrontPageByItsName()
    {
        var cases = Section()["theFrontPage"]!["cases"]!.AsArray();
        Assert.True(cases.Count >= 5, $"only {cases.Count} cases");
        foreach (var testCase in cases)
        {
            string name = testCase!["name"]!.ToString(), page = testCase["page"]!.ToString();
            int section = testCase["section"]!.GetValue<int>();
            var row = new SectionProblemRow { Id = "pageSettingsUnreadable|" + page, Kind = "pageSettingsUnreadable", Page = page, Item = "i" };
            string shown = SectionProblemsWording.PageColumn(row, section);
            Assert.True(testCase["shows"]!.ToString() == shown, $"{name}: {shown}");
            Assert.Equal(page, row.Page);
        }
    }

    /// <summary>The front page by ear (ruling 274.5, in #777's order): "Front page" and never "index", once, and its place last.</summary>
    [Theory]
    [InlineData("Can’t be read, near line 3", "Front page, Can’t be read, near line 3, section1/index")]
    [InlineData("Leads to Unit 3/Day 4", "Front page, Leads to Unit 3/Day 4, section1/index")]
    public void TheFrontPagesSpokenNameSaysItOnce(string name, string expected)
    {
        var row = new SectionProblemRow { Id = "x", Kind = "pageSettingsUnreadable", Page = "section1/index", Name = name };
        string kind = SectionProblemsWording.LabelOfKind(row.Kind);
        Assert.Equal($"{kind}, {expected}", SectionProblemsWording.SpokenName(row, SectionProblemsRules.RowState.Current, 1));
        Assert.Equal($"{kind}, Front page, {SectionProblemsWording.FixedInTheSource}, section1/index",
                     SectionProblemsWording.SpokenName(row, SectionProblemsRules.RowState.FixedInTheSource, 1));
    }

    /// <summary>The table shows and says a row with its record's own section (the window, read as source: this suite cannot open it).</summary>
    [Fact]
    public void TheTableNamesTheFrontPageOfItsOwnSection()
    {
        string view = System.IO.File.ReadAllText(System.IO.Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "SectionProblemsView.cs"));
        Assert.Contains("string page = SectionProblemsWording.PageColumn(problem, record.Section);", view);
        Assert.Contains("var names = SectionProblemsWording.NamesOfTheRows(record.Rows, states, record.Section);", view);
        Assert.Contains("AutomationProperties.SetName(item, names.Row);", view);
        Assert.Contains("AutomationProperties.SetName(box, $\"{SectionProblemsWording.ColumnIncluded}: {names.Controls}\");", view);
        Assert.Contains("AutomationProperties.SetName(repair, $\"{title}: {names.Controls}\");", view);
    }

    /// <summary>#777: a row fixed in the source says so before its path, and a row with no page says what it is about.</summary>
    [Fact]
    public void ASpokenNameSaysFixedInTheSource_AndWholeCourse()
    {
        var page = new SectionProblemRow { Id = "x", Kind = "pageSettingsUnreadable", Page = "Unit 1/Graphs", Name = "Can’t be read" };
        Assert.Equal($"{SectionProblemsWording.LabelOfKind(page.Kind)}, Graphs, {SectionProblemsWording.FixedInTheSource}, Unit 1/Graphs",
                     SectionProblemsWording.SpokenName(page, SectionProblemsRules.RowState.FixedInTheSource, 1));
        var course = new SectionProblemRow { Id = "mediaFolderMissing", Kind = "mediaFolderMissing", Name = "Media folder missing" };
        Assert.Equal($"{SectionProblemsWording.LabelOfKind(course.Kind)}, {SectionProblemsWording.WholeCourse}, Media folder missing",
                     SectionProblemsWording.SpokenName(course, SectionProblemsRules.RowState.Current, 1));
    }

    internal const string RecordJson = """
    {"version": 1, "course": "MPM2D", "section": 1, "buildId": "B2", "builtAt": "2026-11-01T13:00:00Z",
     "occasion": "preview", "pagesShown": ["Unit 1/Graphs"], "before": ["quizzesNotReady|Unit 1/Quiz|"],
     "siteSaidComplete": true, "alertKey": "B2",
     "changed": {"new": ["figuresCouldNotBeDrawn|Unit 1/Graphs|tikz|k1"], "gone": ["quizzesNotReady|Unit 1/Quiz|"]},
     "rows": [
      {"id": "figuresCouldNotBeDrawn|Unit 1/Graphs|tikz|k1", "kind": "figuresCouldNotBeDrawn", "page": "Unit 1/Graphs",
       "reason": "undefinedCommand", "item": "“Unit 1/Graphs”, diagram 2, line 14: \\foo isn't a command LaTeX knows here",
       "sentence": "A diagram, graph or plot on “Unit 1/Graphs” in MPM2D Section 1 could not be drawn.", "detail": "d",
       "fixable": false, "prompt": "p", "from": "build", "firstSeen": "2026-11-01T13:00:00Z", "lastSeen": "2026-11-01T13:00:00Z"},
      {"id": "filesTooLargeForCloudflare|Media/talk.mp4", "kind": "filesTooLargeForCloudflare", "page": "",
       "reason": "", "item": "Media/talk.mp4 (40.0 MB)", "sentence": "s", "detail": "d", "fixable": false, "prompt": "p",
       "from": "deploy", "carried": true, "firstSeen": "2026-10-30T08:00:00Z", "lastSeen": "2026-10-30T08:00:00Z"}
     ]}
    """;
}
