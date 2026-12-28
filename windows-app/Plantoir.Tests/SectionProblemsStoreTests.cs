using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// The Problems store (#734): read through the builds root the launchers
/// wrote to, keyed by <see cref="SectionKey"/>, a course read whole, one
/// alert per alert key still answered after a relaunch, one trail line per
/// alert key, ticks and the tab in memory. Process-wide state, so serialised.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class SectionProblemsStoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "plantoir-problems-" + Guid.NewGuid().ToString("N")[..8]);
    private readonly string _folder;
    private readonly string _builds;
    private readonly string _trail;
    private readonly Func<string, string> _previousRoot;

    public SectionProblemsStoreTests()
    {
        _folder = Path.Combine(_root, "Work");
        _builds = Path.Combine(_root, "builds");
        _trail = Path.Combine(_root, "state", "activity.txt");
        Directory.CreateDirectory(Path.Combine(_folder, "courses", "MPM2D"));
        Directory.CreateDirectory(Path.GetDirectoryName(_trail)!);
        File.WriteAllText(Path.Combine(_folder, "courses", "MPM2D", "course_config.json"),
            """{"course_code": "MPM2D", "course_name": "Maths", "section_numbers": [1, 2], "num_sections": 2}""");
        _previousRoot = SectionProblems.BuildsRootFor;
        SectionProblems.BuildsRootFor = _ => _builds;
        SectionProblems.Reset();
        ActivityTrail.SetCustomLogPathForTesting(_trail);
    }

    public void Dispose()
    {
        SectionProblems.BuildsRootFor = _previousRoot;
        SectionProblems.Reset();
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        try { File.Delete(ProblemsAcknowledgements.PathFor(_folder)); } catch { }
        try { Directory.Delete(_root, true); } catch { }
    }

    private Course Course() => new("MPM2D", Path.Combine(_folder, "courses", "MPM2D"),
        CourseConfiguration.Load(Path.Combine(_folder, "courses", "MPM2D", "course_config.json")));

    private void WriteRecord(int section, string json)
    {
        string path = SectionProblemsRecord.PathFor(_builds, "MPM2D", section);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, json);
        // A later write than the last one, whatever the clock's grain.
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddSeconds(section + File.ReadAllText(path).Length % 7));
    }

    private string TrailText() => File.Exists(_trail) ? File.ReadAllText(_trail) : "";

    [Fact]
    public void TheKeyIsCanonical_AndACourseIsReadWhole()
    {
        WriteRecord(1, SectionProblemsContractTests.RecordJson);
        Assert.True(SectionProblems.Reload(_folder, Course()));

        Assert.True(SectionProblems.HasMarker(_folder, "MPM2D", 1));
        Assert.False(SectionProblems.HasMarker(_folder, "MPM2D", 2));
        Assert.True(SectionProblems.HasMarker(_folder.ToUpperInvariant() + "\\", "mpm2d", 1),
            "a folder typed two ways and a course however it is cased are one section");
        Assert.NotNull(SectionProblems.Record(_folder, "MPM2D", 1));
        Assert.Empty(SectionProblems.OtherRecords(_folder, Course(), 1));
        Assert.Single(SectionProblems.OtherRecords(_folder, Course(), 2));
    }

    [Fact]
    public void ARecordReadAgainUnchangedRaisesNothing_AndAChangedOneRaisesChanged()
    {
        int changed = 0;
        void Count(string folder, string course) => changed++;
        SectionProblems.Changed += Count;
        try
        {
            WriteRecord(1, SectionProblemsContractTests.RecordJson);
            Assert.True(SectionProblems.Reload(_folder, Course()));
            Assert.False(SectionProblems.Reload(_folder, Course()), "nothing moved on disk, so nothing is re-read or raised");
            Assert.Equal(1, changed);
            // A clean build rewrites the record: the marker goes.
            WriteRecord(1, """{"version": 1, "course": "MPM2D", "section": 1, "buildId": "B3", "builtAt": "2026-11-01T14:00:00Z", "rows": [], "changed": {"new": [], "gone": ["figuresCouldNotBeDrawn|Unit 1/Graphs|tikz|k1"]}, "alertKey": "B3"}""");
            Assert.True(SectionProblems.Reload(_folder, Course()));
            Assert.False(SectionProblems.HasMarker(_folder, "MPM2D", 1));
            Assert.Equal(2, changed);
        }
        finally { SectionProblems.Changed -= Count; }
    }

    // ---- A page hidden since the build (#1222) ----------------------------------

    /// <summary>A record of one row, new in that build or found before.</summary>
    private static string RecordOfOneRow(int section, string kind, string page, string buildId = "B1", bool isNew = true) => new System.Text.Json.Nodes.JsonObject
    {
        ["version"] = 1, ["course"] = "MPM2D", ["section"] = section, ["buildId"] = buildId, ["builtAt"] = "2026-11-01T13:00:00Z",
        ["occasion"] = "preview", ["alertKey"] = buildId,
        ["changed"] = new System.Text.Json.Nodes.JsonObject
        {
            ["new"] = isNew ? new System.Text.Json.Nodes.JsonArray($"{kind}|{page}|k1") : new System.Text.Json.Nodes.JsonArray(), ["gone"] = new System.Text.Json.Nodes.JsonArray(),
        },
        ["rows"] = new System.Text.Json.Nodes.JsonArray(new System.Text.Json.Nodes.JsonObject
        {
            ["id"] = $"{kind}|{page}|k1", ["kind"] = kind, ["page"] = page, ["sentence"] = "s", ["detail"] = "d", ["from"] = "build",
        }),
    }.ToJsonString();

    private string PageFile(string place) =>
        Path.Combine(_folder, "courses", "MPM2D", place.Replace('/', Path.DirectorySeparatorChar) + ".md");

    private void WritePage(string place, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(PageFile(place))!);
        File.WriteAllText(PageFile(place), text);
    }

    /// <summary><c>sectionProblems.hiddenSince</c>: the contract's kinds, and its cases through the record and the page on disk.</summary>
    [Fact]
    public void HiddenSinceCases()
    {
        var rule = ContractLoader.LoadJson("shared-rules.json")["sectionProblems"]!["hiddenSince"]!;
        Assert.Equal(rule["kinds"]!.AsArray().Select(kind => kind!.ToString()).Order(StringComparer.Ordinal),
                     SectionProblemsRules.GoesWhenItsPageIsHidden.Order(StringComparer.Ordinal));
        var cases = rule["cases"]!.AsArray();
        Assert.NotEmpty(cases);
        foreach (var one in cases)
        {
            string name = one!["name"]!.ToString();
            string page = one["page"]!.ToString();
            int section = one["section"]!.GetValue<int>();
            bool isListed = one["listed"]!.GetValue<bool>();
            if (File.Exists(PageFile(page))) File.Delete(PageFile(page));
            if (one["pageText"] is { } text) WritePage(page, text.ToString());
            SectionProblems.Reset();
            WriteRecord(section, RecordOfOneRow(section, one["kind"]!.ToString(), page));
            SectionProblems.Reload(_folder, Course());

            var record = SectionProblems.Record(_folder, "MPM2D", section);
            Assert.True(record is not null, name);
            Assert.True(isListed == (record.Rows.Count == 1), name);
            Assert.True(isListed == SectionProblems.HasMarker(_folder, "MPM2D", section), name);
            Assert.True(isListed == (SectionProblems.UnansweredCount(_folder, "MPM2D", section) == 1), name);
        }
    }

    /// <summary>With no build, hiding the page takes the row and says so once; shown again, the row is back and still answered.</summary>
    [Fact]
    public void ARowBackFromAHiddenPageIsStillAnswered()
    {
        const string page = "Exercises/Solving by Factoring";
        WritePage(page, "---\npublishForSection1: true\n---\nBody.\n");
        WriteRecord(1, RecordOfOneRow(1, "linksIntoHiddenPages", page));
        SectionProblems.Reload(_folder, Course());
        Assert.Equal(1, Waiting());
        SectionProblems.Answer(SectionProblemsRules.AnsweredShow, _folder, "MPM2D", 1);
        // A later build finds the same link, nothing new; then the page is hidden.
        WriteRecord(1, RecordOfOneRow(1, "linksIntoHiddenPages", page, buildId: "B2", isNew: false));
        SectionProblems.Reload(_folder, Course());
        Assert.Equal(0, Waiting());

        int changed = 0;
        void Count(string folder, string course) => changed++;
        SectionProblems.Changed += Count;
        try
        {
            WritePage(page, "---\npublishForSection1: false\n---\nBody.\n");
            Assert.True(SectionProblems.Reload(_folder, Course()), "the page is hidden, so its row goes with no build");
            Assert.False(SectionProblems.HasMarker(_folder, "MPM2D", 1));
            Assert.False(SectionProblems.Reload(_folder, Course()), "nothing moved since");
            Assert.Equal(1, changed);

            WritePage(page, "---\npublishForSection1: true\n---\nBody.\n");
            Assert.True(SectionProblems.Reload(_folder, Course()));
            Assert.True(SectionProblems.HasMarker(_folder, "MPM2D", 1));
            Assert.Equal(0, Waiting());
        }
        finally { SectionProblems.Changed -= Count; }
    }

    [Fact]
    public void AMissingOrBrokenRecordIsNoRecord()
    {
        Assert.False(SectionProblems.Reload(_folder, Course()));
        Assert.Null(SectionProblems.Record(_folder, "MPM2D", 1));
        WriteRecord(1, "{broken");
        SectionProblems.Reload(_folder, Course());
        Assert.Null(SectionProblems.Record(_folder, "MPM2D", 1));
        Assert.False(SectionProblems.HasMarker(_folder, "MPM2D", 1));
    }

    [Fact]
    public void AnAnsweredLineDoesNotComeBack_EvenAfterARelaunch()
    {
        WriteRecord(1, SectionProblemsContractTests.RecordJson);
        SectionProblems.Reload(_folder, Course());
        Assert.True(Waiting() > 0);
        int said = 0;
        void Count(string folder, string course) => said++;
        SectionProblems.Changed += Count;
        try { SectionProblems.Answer(SectionProblemsRules.AnsweredShow, _folder, "MPM2D", 1); }
        finally { SectionProblems.Changed -= Count; }
        Assert.Equal(1, said);   // a second window on the section loses the line at once
        Assert.Equal(0, Waiting());

        SectionProblems.Reset();   // a relaunch: memory gone, the file stays
        SectionProblems.Reload(_folder, Course());
        Assert.Equal(0, Waiting());
        Assert.Contains("MPM2D/1 · answered the line about new problems: Show", TrailText());
    }

    /// <summary>
    /// An answer the file could not keep (a replace refused by a scanner, seen
    /// once in the full UI run) still holds while the app is open; only a
    /// relaunch reads the file alone.
    /// </summary>
    [Fact]
    public void AnAnswerHoldsForTheSessionEvenWhenTheFileLostIt()
    {
        WriteRecord(1, SectionProblemsContractTests.RecordJson);
        SectionProblems.Reload(_folder, Course());
        SectionProblems.Answer(SectionProblemsRules.AnsweredDismiss, _folder, "MPM2D", 1);
        File.Delete(ProblemsAcknowledgements.PathFor(_folder));
        Assert.Equal(0, Waiting());
        SectionProblems.Reset();
        SectionProblems.Reload(_folder, Course());
        Assert.True(Waiting() > 0);
    }

    private int Waiting() => SectionProblems.UnansweredCount(_folder, "MPM2D", 1);

    public static IEnumerable<object[]> Sequences() =>
        ContractLoader.LoadJson("shared-rules.json")["sectionProblems"]!["band"]!["sequences"]!.AsArray()
            .Select(c => new object[] { c!["name"]!.ToString() });

    /// <summary><c>sectionProblems.band.sequences</c> (#991), run through the store, the record on disk and the answers file.</summary>
    [Theory]
    [MemberData(nameof(Sequences))]
    public void SequenceMatchesTheContract(string name)
    {
        var sequence = ContractLoader.LoadJson("shared-rules.json")["sectionProblems"]!["band"]!["sequences"]!.AsArray()
            .First(c => c!["name"]!.ToString() == name)!;
        int number = 0;
        foreach (var step in sequence["steps"]!.AsArray())
        {
            number++;
            if (step!["build"] is { } build)
            {
                var record = new System.Text.Json.Nodes.JsonObject
                {
                    ["version"] = 1, ["course"] = "MPM2D", ["section"] = 1, ["buildId"] = build.ToString(),
                    ["builtAt"] = "2026-11-01T14:00:00Z", ["occasion"] = "preview", ["alertKey"] = build.ToString(),
                    ["changed"] = new System.Text.Json.Nodes.JsonObject { ["new"] = step["new"]!.DeepClone(), ["gone"] = new System.Text.Json.Nodes.JsonArray() },
                    ["rows"] = new System.Text.Json.Nodes.JsonArray(step["rows"]!.AsArray().Select(id =>
                        (System.Text.Json.Nodes.JsonNode)new System.Text.Json.Nodes.JsonObject { ["id"] = id!.ToString(), ["kind"] = "figuresCouldNotBeDrawn", ["page"] = "p", ["sentence"] = "s" }).ToArray()),
                };
                WriteRecord(1, record.ToJsonString());
                File.SetLastWriteTimeUtc(SectionProblemsRecord.PathFor(_builds, "MPM2D", 1), new DateTime(2026, 11, 1, 14, number, 0, DateTimeKind.Utc));
            }
            else if (step["press"] is { } press) SectionProblems.Answer(press.ToString(), _folder, "MPM2D", 1);
            else SectionProblems.Reset();
            SectionProblems.Reload(_folder, Course());
            Assert.True(step["shows"]!.GetValue<int>() == Waiting(), $"{name}, step {number}: {Waiting()}");
        }
    }

    /// <summary>
    /// Narrator hears a line once: not when the section is opened again, nor
    /// for a second window; again when its words change or it comes back
    /// (#991, point 9). The page reports "no line" only when there is none in
    /// the store, which outlives it.
    /// </summary>
    [Fact]
    public void NarratorHearsALineOnce()
    {
        bool New(string? sentence, string line = "hidden pages") => SectionProblems.IsNewToNarrator(sentence, line, _folder, "MPM2D", 1);
        Assert.False(New(null));
        Assert.True(New("two"));
        Assert.False(New("two"));
        Assert.True(New("two", "problems"));
        Assert.True(New("three"));
        Assert.False(New(null));
        Assert.True(New("three"));
    }

    /// <summary>The hidden pages' line comes from the offer on disk, says when it moved, and outlives the page showing it.</summary>
    [Fact]
    public void TheHiddenPagesLineIsReadFromTheOffer()
    {
        var course = Course();
        string offer = Plantoir.Core.Assist.LinksChecklistOffer.PathFor(course.DirectoryPath, 1);
        Directory.CreateDirectory(Path.GetDirectoryName(offer)!);
        File.WriteAllText(offer, """{"version": 1, "course": "MPM2D", "section": 1, "buildId": "b", "pages": [{"place": "A", "group": "fromAClass", "ticked": true, "dependsOn": []}, {"place": "B", "group": "class", "ticked": false, "dependsOn": []}]}""");
        int said = 0;
        void Count(string folder, string code) => said++;
        SectionProblems.Changed += Count;
        try
        {
            SectionProblems.ReloadTheHiddenPages(_folder, course, 1);
            SectionProblems.ReloadTheHiddenPages(_folder, course, 1);
            Assert.Equal((2, 1), (SectionProblems.HiddenPagesCount(_folder, "mpm2d", 1), said));
            Assert.Equal(0, SectionProblems.HiddenPagesCount(_folder, "MPM2D", 2));

            // What a page draws, asked as it asks. A page made again draws once
            // BEFORE its first read, and that is not "no line": Narrator is not told again.
            bool Said() => SectionProblems.IsNewToNarrator(
                Plantoir.Core.Assist.LinksChecklistWording.BandLine(SectionProblems.HiddenPagesCount(_folder, "MPM2D", 1)), "hidden pages", _folder, "MPM2D", 1);
            Assert.True(Said());
            Assert.False(Said());
            SectionProblems.ReloadTheHiddenPages(_folder, course, 1);
            Assert.False(Said());

            File.Delete(offer);   // a build that writes no offer
            SectionProblems.ReloadTheHiddenPages(_folder, course, 1);
            Assert.Equal((0, 2), (SectionProblems.HiddenPagesCount(_folder, "MPM2D", 1), said));
        }
        finally { SectionProblems.Changed -= Count; }
    }

    /// <summary>
    /// Ruling 225.5 (#1068): the line stays while the folder is not there to be
    /// read, as on a drive that has gone, and is read again once it is back.
    /// </summary>
    [Fact]
    public async Task TheHiddenPagesLineStaysWhileTheFolderIsGone()
    {
        var course = Course();
        AnOfferAnswered(course);
        await SectionProblems.ReadTheHiddenPages(_folder, course, 1);
        Assert.Equal(1, SectionProblems.HiddenPagesCount(_folder, "MPM2D", 1));

        string elsewhere = Path.Combine(_root, "Unplugged");
        Directory.Move(_folder, elsewhere);
        await SectionProblems.ReadTheHiddenPages(_folder, course, 1);
        Assert.Equal(1, SectionProblems.HiddenPagesCount(_folder, "MPM2D", 1));

        Directory.Move(elsewhere, _folder);
        File.Delete(Plantoir.Core.Assist.LinksChecklistOffer.PathFor(course.DirectoryPath, 1));   // a build that writes no offer
        await SectionProblems.ReadTheHiddenPages(_folder, course, 1);
        Assert.Equal(0, SectionProblems.HiddenPagesCount(_folder, "MPM2D", 1));
    }

    /// <summary>An offer of one page, and the teacher's answer to <paramref name="answered"/>; gives the answer's path.</summary>
    private string AnOfferAnswered(Course course, params string[] answered)
    {
        string offer = Plantoir.Core.Assist.LinksChecklistOffer.PathFor(course.DirectoryPath, 1);
        Directory.CreateDirectory(Path.GetDirectoryName(offer)!);
        File.WriteAllText(offer, """{"version": 1, "course": "MPM2D", "section": 1, "buildId": "b", "pages": [{"place": "A", "group": "fromAClass", "ticked": true, "dependsOn": []}]}""");
        string answer = Plantoir.Core.Assist.LinksChecklist.AnsweredPathFor(course.DirectoryPath, 1);
        File.WriteAllText(answer, System.Text.Json.JsonSerializer.Serialize(new { version = 1, offered = answered, leftUnticked = Array.Empty<string>() }));
        return answer;
    }

    /// <summary>
    /// #1037: a section opened while another program holds the teacher's
    /// answer never waits on the thread that asked. The answer is read on a
    /// worker and kept when it arrives, and the answered line never shows.
    /// </summary>
    [Fact]
    public async Task AHeldAnswerIsWaitedForOffTheThreadThatAsked()
    {
        var course = Course();
        string answer = AnOfferAnswered(course, "A");
        using var isTheCaller = new ThreadLocal<bool>();
        bool theCallerWaited = false;
        int waits = 0, said = 0;
        void Count(string folder, string code) => said++;
        SectionProblems.Changed += Count;
        try
        {
            using var holder = new FileStream(answer, FileMode.Open, FileAccess.Read, FileShare.None);
            using var pausing = HeldFiles.PausingWith(_ =>
            {
                waits++;
                if (isTheCaller.Value) theCallerWaited = true;
                holder.Dispose();
            });
            isTheCaller.Value = true;
            Task read = SectionProblems.ReadTheHiddenPages(_folder, course, 1);
            isTheCaller.Value = false;
            await read;

            Assert.False(theCallerWaited, "the thread that asked waited for the file");
            Assert.Equal(1, waits);
            Assert.Equal((0, 0), (SectionProblems.HiddenPagesCount(_folder, "MPM2D", 1), said));
        }
        finally { SectionProblems.Changed -= Count; }
    }

    /// <summary>#1037: a read that waited for its file is not kept over a newer one that did not have to.</summary>
    [Fact]
    public async Task AReadThatWaitedIsNotKeptOverANewerOne()
    {
        var course = Course();
        string answer = AnOfferAnswered(course);   // nothing answered: this read alone would show the line
        using var newerIsKept = new ManualResetEventSlim();
        using var holder = new FileStream(answer, FileMode.Open, FileAccess.Read, FileShare.None);
        using var pausing = HeldFiles.PausingWith(_ =>
        {
            newerIsKept.Wait(TimeSpan.FromSeconds(30));
            holder.Dispose();
        });
        Task older = SectionProblems.ReadTheHiddenPages(_folder, course, 1);
        Assert.False(older.IsCompleted, "the held answer was not waited for");

        File.Delete(Plantoir.Core.Assist.LinksChecklistOffer.PathFor(course.DirectoryPath, 1));   // a build that writes no offer
        await SectionProblems.ReadTheHiddenPages(_folder, course, 1);
        newerIsKept.Set();
        await older;

        Assert.Equal(0, SectionProblems.HiddenPagesCount(_folder, "MPM2D", 1));
    }

    [Fact]
    public void TheTrailLineIsWrittenOncePerAlertKey_NotAgainAfterARelaunch()
    {
        WriteRecord(1, SectionProblemsContractTests.RecordJson);
        SectionProblems.Reload(_folder, Course());
        SectionProblems.Reset();
        SectionProblems.Reload(_folder, Course());
        string line = "MPM2D/1 · the preview found 1 new and 1 fewer problems (new: figuresCouldNotBeDrawn; gone: quizzesNotReady)";
        Assert.Equal(1, TrailText().Split(line).Length - 1);
        Assert.Equal(new[] { "B2" }, ProblemsAcknowledgements.Read(_folder).Noted("MPM2D", 1));
        Assert.DoesNotContain("Unit 1", TrailText());
    }

    [Fact]
    public void ARecordWhoseSetDidNotChangeWritesNoLine()
    {
        WriteRecord(1, SectionProblemsContractTests.RecordJson
            .Replace("\"new\": [\"figuresCouldNotBeDrawn|Unit 1/Graphs|tikz|k1\"]", "\"new\": []")
            .Replace("\"gone\": [\"quizzesNotReady|Unit 1/Quiz|\"]", "\"gone\": []"));
        SectionProblems.Reload(_folder, Course());
        Assert.DoesNotContain("problems", TrailText());
        Assert.True(SectionProblems.HasMarker(_folder, "MPM2D", 1), "the marker stays while the record has rows");
    }

    [Fact]
    public void TwentyAreKeptPerSection()
    {
        IReadOnlyList<string> many = Array.Empty<string>();
        for (int index = 0; index < 30; index++) many = ProblemsAcknowledgements.Adding("k" + index, many);
        Assert.Equal(ProblemsAcknowledgements.Kept, many.Count);
        Assert.Equal("k29", many[^1]);
        Assert.Equal("k10", many[0]);
        Assert.Equal(new[] { "a", "b" }, ProblemsAcknowledgements.Adding("b", new[] { "b", "a" }));

        var kept = ProblemsAcknowledgements.Read(_folder);
        for (int index = 0; index < 25; index++) kept.RememberAnswered("k" + index, "MPM2D", 1);
        kept.Write(_folder);
        Assert.Equal(20, ProblemsAcknowledgements.Read(_folder).Answered("MPM2D", 1).Count);
        Assert.Empty(ProblemsAcknowledgements.Read(_folder).Answered("MPM2D", 2));
    }

    /// <summary>#1037: answers whose file was held at the first look are asked for again at the next, and what was answered meanwhile is kept with them.</summary>
    [Fact]
    public void AnswersThatCouldNotBeReadAreAskedForAgainAtTheNextLook()
    {
        ProblemsAcknowledgements before = ProblemsAcknowledgements.Read(_folder);
        before.RememberAnswered("earlier", "MPM2D", 1);
        before.Write(_folder);
        SectionProblems.Reset();
        WriteRecord(1, SectionProblemsContractTests.RecordJson);

        using (new FileStream(ProblemsAcknowledgements.PathFor(_folder), FileMode.Open, FileAccess.Read, FileShare.None))
        using (HeldFiles.PausingWith(_ => { }))
        {
            SectionProblems.Reload(_folder, Course());
            SectionProblems.Answer(SectionProblemsRules.AnsweredDismiss, _folder, "MPM2D", 1);
        }
        Assert.Equal(new[] { "earlier" }, ProblemsAcknowledgements.Read(_folder).Answered("MPM2D", 1));

        SectionProblems.Reload(_folder, Course());
        SectionProblems.Answer(SectionProblemsRules.AnsweredDismiss, _folder, "MPM2D", 1);

        IReadOnlySet<string> answered = ProblemsAcknowledgements.Read(_folder).Answered("MPM2D", 1);
        Assert.True(answered.Contains("earlier"), "the answer given before was lost");
        Assert.True(answered.Contains("B2"), "the answer given now was not written");
        Assert.Equal(0, Waiting());
    }

    [Fact]
    public void TicksAndTheTabAreKeptInMemory_AndProblemsNeedsProblems()
    {
        WriteRecord(1, SectionProblemsContractTests.RecordJson);
        SectionProblems.Reload(_folder, Course());
        const string row = "figuresCouldNotBeDrawn|Unit 1/Graphs|tikz|k1";
        Assert.True(SectionProblems.IsTicked(row, _folder, "MPM2D", 1), "ticked means included, and every row starts ticked");
        SectionProblems.SetTicked(false, row, _folder, "mpm2d", 1);
        Assert.False(SectionProblems.IsTicked(row, _folder, "MPM2D", 1));

        Assert.Equal(SectionProblems.Tab.Website, SectionProblems.TabFor(_folder, "MPM2D", 1));
        SectionProblems.Show(SectionProblems.Tab.Problems, _folder, "MPM2D", 1);
        Assert.Equal(SectionProblems.Tab.Problems, SectionProblems.TabFor(_folder, "MPM2D", 1));
        SectionProblems.Show(SectionProblems.Tab.Problems, _folder, "MPM2D", 2);
        Assert.Equal(SectionProblems.Tab.Website, SectionProblems.TabFor(_folder, "MPM2D", 2));
    }

    /// <summary>
    /// The store reads where the LAUNCHERS build (#664): the real
    /// <c>LOCALAPPDATA</c>, never <see cref="AppDataRoot"/> (redirected under
    /// this suite, as under <c>--state-dir</c>) and never
    /// <c>PLANTOIR_BUILD_ROOT</c>, which every launcher overwrites.
    /// </summary>
    [Fact]
    public void TheRecordsAreWhereTheLaunchersBuild()
    {
        Assert.Equal((Func<string, string>)BuildOutputLocation.WhereTheLaunchersBuild, _previousRoot);
        string? before = Environment.GetEnvironmentVariable("PLANTOIR_BUILD_ROOT");
        Environment.SetEnvironmentVariable("PLANTOIR_BUILD_ROOT", Path.Combine(_root, "ignored"));
        try
        {
            string where = BuildOutputLocation.WhereTheLaunchersBuild(_folder);
            string expected = Path.Combine(Environment.GetEnvironmentVariable("LOCALAPPDATA")!, "Plantoir", "builds",
                                           FolderContainers.FolderIdentifier(_folder));
            Assert.Equal(expected, where);
            Assert.DoesNotContain(AppDataRoot.Current, where, StringComparison.OrdinalIgnoreCase);
            Assert.NotEqual(BuildOutputLocation.BuildsRootFor(_folder), where);
        }
        finally { Environment.SetEnvironmentVariable("PLANTOIR_BUILD_ROOT", before); }
        // And the launcher really writes there: the same expression, in each of them.
        foreach (string launcher in new[] { "preview.ps1", "deploy.ps1", "setup.ps1" })
            Assert.Contains("Join-Path $env:LOCALAPPDATA ('Plantoir\\builds\\' + $WORKDIR_ID)",
                            File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, launcher)));
    }

    [Fact]
    public void AReadOffTheInterfaceThreadKeepsWhatItRead()
    {
        WriteRecord(2, SectionProblemsContractTests.RecordJson.Replace("\"section\": 1", "\"section\": 2"));
        Assert.True(SectionProblems.ReloadAsync(_folder, "MPM2D", new[] { 1, 2 }).GetAwaiter().GetResult());
        Assert.True(SectionProblems.HasMarker(_folder, "MPM2D", 2));
    }
}
