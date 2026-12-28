using System.Text.Json.Nodes;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;
using Plantoir.Mcp;

namespace Plantoir.Tests;

/// <summary>
/// A change of several pages that could not be saved (#1068, places 4, 5, 6
/// and 8; page four, drawings 25 and 26): every page is as it was, and the
/// teacher is told what was not done and which page stood in the way, with
/// Try Again. The words and cases are <c>shared-rules.json</c> →
/// <c>undo.savesOfSeveralPages</c>.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class SaveThatStoppedTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private const string Code = "ICS3U";

    /// <summary>Tries that do not make a test wait three seconds.</summary>
    private static readonly SavePatience Brief = new(TimeSpan.FromMilliseconds(60), TimeSpan.FromMilliseconds(10));

    private readonly string _folder = Directory.CreateTempSubdirectory("plantoir-1068b").FullName;

    // ---- Computed properties -------------------------------------------------------

    private static JsonNode Rule => ContractLoader.LoadJson("shared-rules.json")["undo"]!["savesOfSeveralPages"]!;
    private string CourseFolder => Path.Combine(_folder, "courses", Code);

    /// <summary>The teacher's pages: Plantoir's own records of a press lie elsewhere in the course.</summary>
    private string SectionFolder => Path.Combine(CourseFolder, "section1");

    // ---- Initializer ---------------------------------------------------------------

    public SaveThatStoppedTests()
    {
        CourseActivity.Reset();
        Directory.CreateDirectory(CourseFolder);
        File.WriteAllText(Path.Combine(_folder, Workspace.MarkerLauncher), "# marker");
        File.WriteAllText(Path.Combine(_folder, "deploy.ps1"), "# marker");
        File.WriteAllText(Path.Combine(CourseFolder, "course_config.json"), """
            {"course_code": "ICS3U", "course_name": "A course", "num_sections": 1, "section_numbers": [1],
             "per_section_folders": ["All Classes"], "per_section_files": [], "unit_word": "Unit",
             "deploy_target": "netlify", "deploy_folder_path": ""}
            """);
        Directory.CreateDirectory(Path.GetDirectoryName(Class("Unit 1, Day 1"))!);
        // No two bodies alike: classes that differ in nothing but their day change
        // no file when room is made among them, and a held one is never met.
        for (int day = 1; day <= 3; day++)
        {
            File.WriteAllText(Class($"Unit 1, Day {day}"),
                $"---\npublish: false\ncreated: 2026-09-{6 + day * 2:00}T07:00:00.000-0400\n---\nBody of day {day}.\n");
        }
        var dates = new List<DateOnly>();
        for (int day = 0; day < 8; day++) dates.Add(new DateOnly(2026, 9, 8).AddDays(day * 2));
        TimetableMemory.Write(_folder, Code, 1, dates.ToArray(), "typed in by hand", new DateOnly(2026, 9, 8));
    }

    public void Dispose()
    {
        CourseActivity.Reset();
        try { Directory.Delete(_folder, recursive: true); } catch (IOException) { }
    }

    // ---- Functions: the contract -----------------------------------------------------

    [Fact]
    public void TheWordingIsTheContracts()
    {
        var said = new Dictionary<string, string>
        {
            ["onePublished"] = SaveThatStopped.OnePublished, ["severalPublished"] = SaveThatStopped.SeveralPublished,
            ["oneHidden"] = SaveThatStopped.OneHidden, ["severalHidden"] = SaveThatStopped.SeveralHidden,
            ["pagesYouTicked"] = SaveThatStopped.PagesYouTicked, ["pagesYouNamed"] = SaveThatStopped.PagesYouNamed,
            ["classesYouUnticked"] = SaveThatStopped.ClassesYouUnticked,
            ["duplicated"] = SaveThatStopped.NotDuplicated, ["madeRoom"] = SaveThatStopped.RoomNotMade,
            ["reDated"] = SaveThatStopped.NotReDated, ["added"] = SaveThatStopped.NotAdded,
            ["severalAdded"] = SaveThatStopped.SeveralNotAdded,
            ["madeReady"] = SaveThatStopped.NotMadeReady, ["nothingChanged"] = SaveThatStopped.NothingChanged,
            ["inUse"] = SaveThatStopped.InUse, ["inUseBy"] = SaveThatStopped.InUseBy,
            ["couldNotBeSaved"] = SaveThatStopped.CouldNotBeSaved, ["frontPage"] = SaveThatStopped.FrontPage,
            ["cancelButton"] = SaveThatStopped.CancelButton, ["tryAgainButton"] = SaveThatStopped.TryAgainButton,
            // Its shape is pinned by sentenceCases.
            ["asSentences"] = "{title} {nothingChanged} {label}: {value}.",
        };
        JsonObject wording = Rule["wording"]!.AsObject();
        Assert.Equal(wording.Count, said.Count);
        foreach ((string key, JsonNode? words) in wording) Assert.Equal(words!.ToString(), said[key]);
    }

    [Fact]
    public void EveryTitleNamesWhatWasAskedFor()
    {
        var classes = new Dictionary<string, int?>(StringComparer.OrdinalIgnoreCase)
        {
            [Class("Unit 3, Day 1")] = 3, [Class("Unit 3, Day 2")] = 3, [Class("Unit 3, Day 3")] = 3, [Class("Unit 4, Day 1")] = 4,
        };
        // A numbered course: every page of it reads as unit 1 inside Plantoir.
        var numbered = new ClassPageNaming("Meeting", ClassPageScheme.Numbered);
        var meetings = new Dictionary<string, int?>(StringComparer.OrdinalIgnoreCase);
        for (int number = 1; number <= 3; number++)
        {
            meetings[Class($"Meeting {number}")] = SaveThatStopped.UnitOf(numbered, $"Meeting {number}");
        }
        Assert.Equal(3, SaveThatStopped.UnitOf(new ClassPageNaming("Unit", ClassPageScheme.UnitDay), "Unit 3, Day 2"));
        JsonArray cases = Rule["whatCases"]!.AsArray();
        Assert.True(cases.Count >= 13, "the contract's cases are missing");
        int numberedCases = 0;
        foreach (JsonNode? each in cases)
        {
            bool isNumbered = each!["numbered"]?.GetValue<bool>() ?? false;
            if (isNumbered) numberedCases++;
            var pages = new List<string>();
            foreach (JsonNode? title in each!["pages"]!.AsArray()) pages.Add(Class(title!.ToString()));
            string from = each["from"]!.ToString();
            SaveThatStopped.WhatWasAsked asked =
                SaveThatStopped.WhatWasAskedFor(pages, isNumbered ? meetings : classes, isNumbered ? "Meeting" : "Unit", fromASheet: from is "sheet" or "deploy",
                                                untickedAtDeploy: from == "deploy", noun: ClassPageSchemes.NounReading(each["noun"]?.ToString()));
            Assert.Equal((each["expect"]!.ToString(), each["several"]!.GetValue<bool>()), (asked.What, asked.IsSeveral));
        }
        Assert.True(numberedCases > 0, "no numbered course among the cases");
    }

    [Fact]
    public void TheRowNamesAPageAndNeverAHiddenFile()
    {
        Assert.NotEmpty(Rule["rowCases"]!.AsArray());
        foreach (JsonNode? each in Rule["rowCases"]!.AsArray())
        {
            FactsQuestionRow? row = SaveThatStopped.RowFor(each!["path"]!.ToString(), each["program"]?.ToString());
            Assert.Equal((each["expect"]?["label"]?.ToString(), each["expect"]?["value"]?.ToString()), (row?.Label, row?.Value));
        }
    }

    [Fact]
    public void AnAssistantSaysTheSameFacts()
    {
        Assert.NotEmpty(Rule["sentenceCases"]!.AsArray());
        foreach (JsonNode? each in Rule["sentenceCases"]!.AsArray())
        {
            FactsQuestionRow? row = each!["label"] is { } label ? new FactsQuestionRow(label.ToString(), each["value"]!.ToString()) : null;
            var stopped = new SaveThatStopped(each["title"]!.ToString(), row);
            Assert.Equal(each["expect"]!.ToString(), stopped.AsSentences);
            // And whole across to the window.
            Assert.Equal(stopped, SaveThatStopped.FromJson(JsonNode.Parse(stopped.ToJson().ToJsonString())));
        }
    }

    [Fact]
    public void WhatIsTriedAgainIsTheContracts()
    {
        JsonNode retry = Rule["retry"]!;
        Assert.Equal(TimeSpan.FromSeconds(retry["forSeconds"]!.GetValue<int>()), SavePatience.AFewSeconds.TryFor);
        Assert.Equal(TimeSpan.FromMilliseconds(retry["everyMilliseconds"]!.GetValue<int>()), SavePatience.AFewSeconds.Between);
        Assert.Equal(SavePatience.AFewSeconds, new AssistWorkspace(_folder, new FakeLauncher()).Patience);
        JsonArray cases = retry["cases"]!.AsArray();
        Assert.True(cases.Count >= 9, "the contract's cases are missing");
        File.WriteAllText(Path.Combine(_folder, "a.md"), "Body.");
        string readOnly = Path.Combine(_folder, "read-only.md");
        File.WriteAllText(readOnly, "Body.");
        File.SetAttributes(readOnly, FileAttributes.ReadOnly);
        try
        {
            foreach (JsonNode? each in cases)
            {
                // Locked in the Finder: a Mac's alone. Another change: AnotherChangeIsNotTriedAgain.
                if (each!["onlyOn"]?.ToString() == "macOS" || each["refusal"]!.ToString() == "anotherChange") continue;
                var kind = Enum.Parse<UndoRefusalKind>(each["refusal"]!.ToString(), ignoreCase: true);
                string path = each["because"]?.ToString() == "readOnly" ? "read-only.md" : "a.md";
                var refusal = new UndoRefusal(kind, path) { DiskIsFull = each["diskIsFull"]?.GetValue<bool>() ?? false };
                Assert.True(each["triedAgain"]!.GetValue<bool>() == SavePatience.MayPassByItself(refusal, _folder), each.ToJsonString());
            }
        }
        finally { File.SetAttributes(readOnly, FileAttributes.Normal); }
        Assert.False(SavePatience.MayPassByItself(new UndoRefusal(UndoRefusalKind.CouldNotWrite)), "the list itself could not be written");
    }

    /// <summary>One class or several, in the course's own word (ruling 220.3). MUST FAIL with "The class was not added." for two.</summary>
    [Fact]
    public void SeveralClassesNotAddedAreCalledClasses()
    {
        JsonArray cases = Rule["addedCases"]!.AsArray();
        Assert.True(cases.Count >= 4, "the contract's cases are missing");
        foreach (JsonNode? each in cases)
        {
            ClassNoun noun = each!["noun"]!.ToString() == "meeting" ? ClassNoun.Meeting : ClassNoun.Class;
            Assert.Equal(each["expect"]!.ToString(), new SaveThatStopped.Change.Added(each["count"]!.GetValue<int>()).TitleFor(noun));
        }
    }

    // ---- Functions: another change still being made (ruling 220.2) ----------------------

    /// <summary>
    /// Every sentence of the contract, then the wait, and nothing else, whole
    /// across to the window. MUST FAIL with any of the seven said as its title,
    /// or with a busy list naming the course.
    /// </summary>
    [Fact]
    public void AnotherChangeStillBeingMadeSaysItsOwnSentence()
    {
        JsonArray cases = Rule["anotherChange"]!["cases"]!.AsArray();
        Assert.True(cases.Count >= 24, "the contract's cases are missing");
        foreach (JsonNode? each in cases)
        {
            var asked = new SaveThatStopped.WhatWasAsked(each!["what"]?.ToString() ?? "", each["several"]?.GetValue<bool>() ?? false);
            SaveThatStopped.Change change = each["change"]!.ToString() switch
            {
                "published" => new SaveThatStopped.Change.Published(asked),
                "hidden" => new SaveThatStopped.Change.Hidden(asked),
                "duplicated" => new SaveThatStopped.Change.Duplicated(),
                "madeReady" => new SaveThatStopped.Change.MadeReady(Code, 1),
                "madeRoom" => new SaveThatStopped.Change.MadeRoom(1),
                "reDated" => new SaveThatStopped.Change.ReDated(1),
                "added" => new SaveThatStopped.Change.Added(each["count"]!.GetValue<int>()),
                string other => throw new Xunit.Sdk.XunitException("a change this test does not know: " + other),
            };
            var error = new UndoStepAnotherChangeException(each["listIsBusy"]!.GetValue<bool>());
            SaveThatStopped said = Assert.IsType<SaveThatStopped>(SaveThatStopped.For(
                error, change, each["noun"]?.ToString() == "meeting" ? ClassNoun.Meeting : ClassNoun.Class, Code, _folder));
            string expected = each["expect"]!.ToString();
            const string wait = "Wait a moment for it to finish, then try again.";
            Assert.Equal(expected + "\n\n" + wait, said.AsSentences);
            Assert.Equal((expected, wait), (said.AsQuestion.Title, said.AsQuestion.Message));
            Assert.Empty(said.AsQuestion.Rows);
            Assert.Equal(("Try Again", "Cancel"), (said.AsQuestion.Action, said.AsQuestion.Cancel));
            Assert.Equal(said, SaveThatStopped.FromJson(JsonNode.Parse(said.ToJson().ToJsonString())));
        }
    }

    /// <summary>
    /// Publish, hide, the whole unit, the copy, and since ruling 223.10 Add
    /// Class, Re-date Classes and Make Room, with the list held by another
    /// change: the sentence, no page changed, and Try Again goes in once the
    /// list is let go. MUST FAIL with "Nothing was changed." said, and with no Try Again.
    /// </summary>
    [Theory]
    [InlineData("publishUnit", "Unit 1 could not be published")]
    [InlineData("publishTwo", "The pages you ticked could not be published")]
    [InlineData("hideTwo", "The pages you ticked could not be hidden")]
    [InlineData("wholeUnit", "Unit 1 could not be published")]
    [InlineData("duplicate", "The page could not be duplicated")]
    [InlineData("addClass", "The class could not be added")]
    [InlineData("reDate", "The classes in Section 1 could not be re-dated")]
    [InlineData("makeRoom", "Room for new classes could not be made in Section 1")]
    public async Task ABusyListSaysTheChangesOwnSentence(string change, string first)
    {
        if (change == "hideTwo") PublishEveryClass();
        var list = new UndoForThisProcess(Path.Combine(_folder, "state", "undo"), null);
        var workspace = new AssistWorkspace(_folder, new FakeLauncher())
        {
            Surface = AssistSurface.Menu, Patience = Brief, ProgramsOfATest = new Says(null), UndoList = list,
        };
        Func<Task> make = Change(workspace, change);
        var before = SectionSwapFixture.Snapshot(SectionFolder);

        AssistRefusal refusal;
        Directory.CreateDirectory(Path.GetDirectoryName(list.Journal.LockPath)!);
        using (UndoLock.Take(list.Journal.LockPath, UndoJournal.LiveWait, new UndoProcessMemory()))
            refusal = await Assert.ThrowsAsync<AssistRefusal>(make);

        SaveThatStopped said = Assert.IsType<SaveThatStopped>(refusal.SaveStopped);
        Assert.True(said.IsForAnotherChange);
        Assert.Equal(first + " because another change is still being made.", said.Title);
        Assert.Equal(said.AsSentences, refusal.Message);
        Assert.DoesNotContain("Nothing was changed", refusal.Message, StringComparison.Ordinal);
        Assert.Equal(before, SectionSwapFixture.Snapshot(SectionFolder));

        await Change(workspace, change)();
        Assert.NotEqual(before, SectionSwapFixture.Snapshot(SectionFolder));
    }

    /// <summary>
    /// Try Again at once on the menu's dialog (ruling 223.10): the facts of a
    /// stopped Make Room and Add Class reach it from the menu's server, the
    /// assistant gets the words alone, and the change is made once by the next
    /// call. MUST FAIL with Done alone.
    /// </summary>
    [Theory]
    [InlineData(AssistSurface.Menu)]
    [InlineData(AssistSurface.LocalWindow)]
    public void ABusyListReachesTheWindowWithTryAgain(AssistSurface surface)
    {
        var list = new UndoForThisProcess(Path.Combine(_folder, "state", "undo"), null);
        var tools = new PlantoirTools(new AssistWorkspace(_folder, new FakeLauncher())
        {
            Surface = surface, Patience = Brief, ProgramsOfATest = new Says(null), UndoList = list,
        });
        int before = Directory.GetFiles(Path.GetDirectoryName(Class("Unit 1, Day 1"))!).Length;
        CallToolResult result;
        Directory.CreateDirectory(Path.GetDirectoryName(list.Journal.LockPath)!);
        using (UndoLock.Take(list.Journal.LockPath, UndoJournal.LiveWait, new UndoProcessMemory()))
            result = tools.MakeRoomForClasses(Code, 1, unit: 1, atDay: 2);
        string text = string.Join("\n", result.Content.OfType<TextContentBlock>().Select(block => block.Text));
        AssistToolAnswer answer = AssistToolAnswer.FromResult(text, result.Meta);
        const string sentence = "Room for new classes could not be made in Section 1 because another change is still being made.";
        Assert.Equal(sentence + "\n\nWait a moment for it to finish, then try again.", answer.Summary);
        if (surface == AssistSurface.Menu) Assert.Equal(sentence, Assert.IsType<SaveThatStopped>(answer.SaveStopped).Title);
        else Assert.Null(answer.SaveStopped);

        tools.MakeRoomForClasses(Code, 1, unit: 1, atDay: 2);
        Assert.Equal(before + 1, Directory.GetFiles(Path.GetDirectoryName(Class("Unit 1, Day 1"))!).Length);
    }

    /// <summary>
    /// The menu's dialog on a stopped plan and on a stop for another change:
    /// the plan made again and shown unless it was read, and a copy saved
    /// afresh. Read from source: the app cannot be loaded here.
    /// </summary>
    [Fact]
    public void AStopAtThePlanHasTryAgainToo()
    {
        string dialog = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "SectionVerbDialog.cs"));
        Assert.Contains("ShowThatTheSaveStopped(save, change: null);", dialog, StringComparison.Ordinal);
        Assert.Contains("_planAsked is { } asked) await RunPlan(asked, alreadyRead: _planRead);", dialog, StringComparison.Ordinal);
        Assert.Contains(": _stoppedForAnotherChange ? AssistWorkspace.TryingAgainWithANewCopy", dialog, StringComparison.Ordinal);
        Assert.Contains("string? tryingAgain = !_hasSavedACopy ? null", dialog, StringComparison.Ordinal);
        Assert.Contains("_stoppedForAnotherChange = stopped.IsForAnotherChange;", dialog, StringComparison.Ordinal);
    }

    // ---- Functions: a full disk (ruling 220.1) -------------------------------------------

    /// <summary>
    /// Both cases of the contract, through a real publish: the disk full at a
    /// page, and at the Undo list, which is written before any page, when
    /// there is no page to name. The sentence crosses to the window in both.
    /// MUST FAIL with the row kept, on the sheet or from an assistant, and with the list's reason not carried.
    /// </summary>
    [Fact]
    public async Task AFullDiskSaysSoInPlaceOfTheRow()
    {
        JsonNode rule = Rule["aFullDisk"]!;
        string sentence = rule["sentences"]!["windows"]!.ToString();
        Assert.Equal(rule["asAnAssistant"]!["windows"]!.ToString(), SaveThatStopped.TheDiskIsFullAskAgain);
        var casesRun = new List<string>();
        foreach (JsonNode? each in rule["cases"]!.AsArray())
        {
            string stoppedBy = each!["stoppedBy"]!.ToString();
            casesRun.Add(stoppedBy);
            bool isFull = true;
            var seams = stoppedBy == "page"
                ? new UndoSeams { StagingWriteFailsAt = index => isFull && index == 1 }
                : new UndoSeams { AsTheBeginIsWritten = () => { if (isFull) throw new IOException("what Windows says", unchecked((int)0x80070070)); } };
            var workspace = new AssistWorkspace(_folder, new FakeLauncher())
            {
                Surface = AssistSurface.Menu, Patience = Brief, ProgramsOfATest = new Says(null),
                UndoList = new UndoForThisProcess(Path.Combine(_folder, "state", stoppedBy), null), UndoSeams = seams,
            };
            var before = SectionSwapFixture.Snapshot(SectionFolder);

            AssistRefusal refusal = await Assert.ThrowsAsync<AssistRefusal>(Change(workspace, "publishTwo"));

            SaveThatStopped said = Assert.IsType<SaveThatStopped>(refusal.SaveStopped);
            Assert.Equal("The pages you ticked were not published.", said.Title);
            Assert.Equal(sentence, said.HowToPutItRight);
            Assert.Equal("Nothing was changed.\n\n" + sentence, said.AsQuestion.Message);
            Assert.Empty(said.AsQuestion.Rows);
            Assert.True(each["row"]!.GetValue<bool>() == said.Row is not null, stoppedBy);
            // An assistant has no Try Again: its own sentence, never the row.
            Assert.Equal("The pages you ticked were not published. Nothing was changed. " + AskAgainWhenTheDiskIsFull, refusal.Message);
            Assert.Equal(said, SaveThatStopped.FromJson(JsonNode.Parse(said.ToJson().ToJsonString())));
            Assert.Equal(before, SectionSwapFixture.Snapshot(SectionFolder));

            // Room made: Try Again goes in. The pages are hidden again for the next case.
            isFull = false;
            await Change(workspace, "publishTwo")();
            Assert.NotEqual(before, SectionSwapFixture.Snapshot(SectionFolder));
            foreach (int day in new[] { 1, 2, 3 })
                File.WriteAllText(Class($"Unit 1, Day {day}"), File.ReadAllText(Class($"Unit 1, Day {day}")).Replace("publish: true", "publish: false"));
        }
        Assert.Equal(["page", "theList"], casesRun);
    }

    // ---- Functions: tried again by itself -----------------------------------------------

    /// <summary>A page held for two tries and then let go: the step goes in, and nothing is said. MUST FAIL with one try.</summary>
    [Fact]
    public void AStepIsMadeAgainUntilThePageIsLetGo()
    {
        int tries = 0;
        new SavePatience(TimeSpan.FromSeconds(20), TimeSpan.FromMilliseconds(1)).Make(() =>
        {
            tries++;
            if (tries <= 2) throw new UndoStepRefusedException(new UndoRefusal(UndoRefusalKind.FileIsInUse, "a.md"), "held");
        });
        Assert.Equal(3, tries);
    }

    [Fact]
    public void AStepThatCannotPassByItselfIsTriedOnce()
    {
        int tries = 0;
        Assert.Throws<UndoStepRefusedException>(() => SavePatience.AFewSeconds.Make(() =>
        {
            tries++;
            throw new UndoStepRefusedException(new UndoRefusal(UndoRefusalKind.ChangedSince, "a.md"), "changed");
        }));
        Assert.Equal(1, tries);
    }

    /// <summary>The list held by another change was waited for already. MUST FAIL when that refusal is made again as a file in use.</summary>
    [Fact]
    public void AnotherChangeIsNotTriedAgain()
    {
        int tries = 0;
        Assert.Throws<UndoStepAnotherChangeException>(() => Brief.Make(() =>
        {
            tries++;
            throw new UndoStepAnotherChangeException(listIsBusy: true);
        }));
        Assert.Equal(1, tries);
    }

    // ---- Functions: one copy of the course for a chain of attempts ----------------------

    /// <summary>
    /// Try Again uses the copy the stopped attempt saved; a change begun
    /// afresh saves its own, and so does Try Again when that copy has gone.
    /// </summary>
    [Fact]
    public async Task TryAgainFromTheMenuSavesNoSecondCopy()
    {
        var workspace = new AssistWorkspace(_folder, new FakeLauncher())
        {
            Surface = AssistSurface.Menu, Patience = Brief, ProgramsOfATest = new Says(null),
        };
        using (new FileStream(Class("Unit 1, Day 2"), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            await Assert.ThrowsAsync<AssistRefusal>(Change(workspace, "publishTwo"));
            Assert.Single(Copies());
            workspace.IsTryingAgain = true;
            await Assert.ThrowsAsync<AssistRefusal>(Change(workspace, "publishTwo"));
            Assert.Single(Copies());
            workspace.IsTryingAgain = false;
            await Assert.ThrowsAsync<AssistRefusal>(Change(workspace, "publishTwo"));
            Assert.Equal(2, Copies().Count);
        }
        foreach (string copy in Copies()) File.Delete(copy);
        workspace.IsTryingAgain = true;
        await Change(workspace, "publishTwo")();
        Assert.Single(Copies());
    }

    /// <summary>The contract's refusals of one change by <paramref name="stoppedBy"/>, each with whether the one copy left is the first one saved.</summary>
    internal static List<(int Times, bool TheFirstOne)> RefusalsBy(string stoppedBy)
    {
        JsonArray cases = Rule["theCopyOfTheCourse"]!["cases"]!.AsArray();
        Assert.Equal(3, cases.Count);
        var found = new List<(int Times, bool TheFirstOne)>();
        foreach (JsonNode? each in cases)
        {
            Assert.Equal(1, each!["expectCopies"]!.GetValue<int>());
            if (each["stoppedBy"]!.ToString() == stoppedBy)
                found.Add((each["refusedTimes"]!.GetValue<int>(), each["expectTheFirstOne"]!.GetValue<bool>()));
        }
        Assert.NotEmpty(found);
        return found;
    }

    /// <summary>
    /// Each menu change refused because another change was still being made, as
    /// often as the contract says, then made: ONE copy belongs to it, the newest,
    /// and it pushes out one earlier copy, as any change does. MUST FAIL with the
    /// first used again, or left beside the new one.
    /// </summary>
    [Theory]
    [InlineData("publishTwo")]
    [InlineData("hideTwo")]
    [InlineData("wholeUnit")]
    [InlineData("duplicate")]
    [InlineData("addClass")]
    [InlineData("reDate")]
    [InlineData("makeRoom")]
    public async Task OneCopyBelongsToAChangeHoweverOftenItIsRefused(string change)
    {
        Assert.Equal((1, true), Assert.Single(RefusalsBy("aPageInUse")));   // TryAgainFromTheMenuSavesNoSecondCopy
        if (change == "hideTwo") PublishEveryClass();
        (int times, bool theFirstOne) = RefusalsBy("anotherChange").MaxBy(refusal => refusal.Times);
        Assert.Equal(2, times);
        var list = new UndoForThisProcess(Path.Combine(_folder, "state", "undo"), null);
        var workspace = new AssistWorkspace(_folder, new FakeLauncher())
        {
            Surface = AssistSurface.Menu, Patience = Brief, ProgramsOfATest = new Says(null), UndoList = list,
        };
        string backups = CourseArchiver.BackupsDirectory(Path.Combine(_folder, "courses"), Code);
        Directory.CreateDirectory(backups);
        var earlier = new List<string>();
        for (int day = 1; day <= 5; day++)
        {
            string name = CourseArchiver.BackupName(Code, $"2026-09-0{day}_120000",
                                                    new BackupOccasion.Menu(1, SubjectMenuLayout.Menu.Section), backups);
            string path = Path.Combine(backups, name);
            File.WriteAllText(path, "an earlier copy");
            earlier.Add(path);
        }
        List<string> OfThisChange() => Copies().Where(copy => !earlier.Contains(copy, StringComparer.OrdinalIgnoreCase)).ToList();
        int EarlierStillThere() => earlier.Count(copy => File.Exists(copy));

        Directory.CreateDirectory(Path.GetDirectoryName(list.Journal.LockPath)!);
        string? first = null;
        using (UndoLock.Take(list.Journal.LockPath, UndoJournal.LiveWait, new UndoProcessMemory()))
        {
            for (int attempt = 1; attempt <= times; attempt++)
            {
                workspace.IsTryingAgain = attempt > 1;
                await Assert.ThrowsAsync<AssistRefusal>(Change(workspace, change));
                string now = Assert.Single(OfThisChange());
                first ??= now;
                Assert.Equal(attempt == 1, now == first);
                Assert.Equal(4, EarlierStillThere());
            }
        }

        workspace.IsTryingAgain = true;
        await Change(workspace, change)();

        Assert.Equal(theFirstOne, Assert.Single(OfThisChange()) == first);
        Assert.Equal(4, EarlierStillThere());
        Assert.Null(workspace.TakeTheCopyTheAppIsToRemove());
    }

    /// <summary>
    /// A new copy that cannot be saved leaves the old one, which the next Try
    /// Again replaces; a change begun afresh leaves an earlier change's alone.
    /// MUST FAIL with the old one forgotten, or deleted first.
    /// </summary>
    [Fact]
    public async Task TheOldCopyStaysUntilANewOneIsSaved()
    {
        var list = new UndoForThisProcess(Path.Combine(_folder, "state", "undo"), null);
        var workspace = new AssistWorkspace(_folder, new FakeLauncher())
        {
            Surface = AssistSurface.Menu, Patience = Brief, ProgramsOfATest = new Says(null), UndoList = list,
        };
        Directory.CreateDirectory(Path.GetDirectoryName(list.Journal.LockPath)!);
        using (UndoLock.Take(list.Journal.LockPath, UndoJournal.LiveWait, new UndoProcessMemory()))
            await Assert.ThrowsAsync<AssistRefusal>(Change(workspace, "publishTwo"));
        string first = Assert.Single(Copies());

        workspace.IsTryingAgain = true;
        CourseArchiver.StoreForTesting.Value = _ => throw new IOException("no room");
        try { await Assert.ThrowsAsync<AssistRefusal>(Change(workspace, "publishTwo")); }
        finally { CourseArchiver.StoreForTesting.Value = null; }
        Assert.Equal(first, Assert.Single(Copies()));

        await Change(workspace, "publishTwo")();
        string second = Assert.Single(Copies());
        Assert.NotEqual(first, second);

        workspace.IsTryingAgain = false;
        await Change(workspace, "hideTwo")();
        Assert.Equal(2, Copies().Count);
        Assert.Contains(second, Copies());
    }

    /// <summary>
    /// The menus' own server deletes no backup: it names the one its new copy took
    /// the place of, once, and the app deletes it when the call has ended. MUST
    /// FAIL with the server silent, or the app leaving it.
    /// </summary>
    [Fact]
    public async Task TheMenusServerNamesTheCopyAndTheAppDeletesIt()
    {
        string courses = Path.Combine(_folder, "courses");
        var list = new UndoForThisProcess(Path.Combine(_folder, "state", "undo"), null);
        var workspace = new AssistWorkspace(_folder, new FakeLauncher())
        {
            Surface = AssistSurface.Menu, Patience = Brief, ProgramsOfATest = new Says(null), UndoList = list,
        };
        string? replaced;
        string first;
        BackupSpaceKeeper.ServesAnAssistantInATest.Value = true;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(list.Journal.LockPath)!);
            using (UndoLock.Take(list.Journal.LockPath, UndoJournal.LiveWait, new UndoProcessMemory()))
                await Assert.ThrowsAsync<AssistRefusal>(Change(workspace, "publishTwo"));
            first = Assert.Single(Copies());
            Assert.Null(workspace.TakeTheCopyTheAppIsToRemove());
            workspace.IsTryingAgain = true;
            await Change(workspace, "publishTwo")();
            Assert.Equal(2, Copies().Count);
            replaced = workspace.TakeTheCopyTheAppIsToRemove();
            Assert.Null(workspace.TakeTheCopyTheAppIsToRemove());
        }
        finally { BackupSpaceKeeper.ServesAnAssistantInATest.Value = null; }
        Assert.Equal(first, replaced);

        BackupSpaceKeeper.CopiesSavedByAServer.Before(courses).StartTheirPasses(replaced);

        Assert.DoesNotContain(first, Copies());
        Assert.Single(Copies());
    }

    /// <summary>A copy waiting for its own space pass can be replaced; one a Restore question is about cannot. MUST FAIL with either rule lost.</summary>
    [Fact]
    public void ACopySomethingStillNeedsIsNotReplaced()
    {
        string courses = Path.Combine(_folder, "courses");
        string backups = CourseArchiver.BackupsDirectory(courses, Code);
        Directory.CreateDirectory(backups);
        string copy = Path.Combine(backups, CourseArchiver.BackupName(Code, "2026-09-01_120000",
                                                                      new BackupOccasion.Menu(1, SubjectMenuLayout.Menu.Section), backups));
        File.WriteAllText(copy, "a copy");
        using (BackupHolds.HoldUntilItsPass(copy))
        {
            using (BackupHolds.Hold(copy)) Assert.False(CourseArchiver.RemoveTheReplaced(copy, courses));
            Assert.True(File.Exists(copy));
            Assert.True(CourseArchiver.RemoveTheReplaced(copy, courses));
        }
        Assert.False(File.Exists(copy));
    }

    /// <summary>Several classes asked for at once are "The classes" (ruling 220.3). MUST FAIL with the count dropped.</summary>
    [Fact]
    public void SeveralClassesWaitingAreCalledClasses()
    {
        var list = new UndoForThisProcess(Path.Combine(_folder, "state", "undo"), null);
        var workspace = new AssistWorkspace(_folder, new FakeLauncher()) { Surface = AssistSurface.LocalWindow, Patience = Brief, UndoList = list };
        NewClassesPlan plan = workspace.PlanAddClasses(Code, 1, 1, 4, 2);
        Directory.CreateDirectory(Path.GetDirectoryName(list.Journal.LockPath)!);
        AssistRefusal refusal;
        using (UndoLock.Take(list.Journal.LockPath, UndoJournal.LiveWait, new UndoProcessMemory()))
            refusal = Assert.Throws<AssistRefusal>(() => workspace.ApplyAddClasses(plan));
        Assert.Equal("The classes could not be added because another change is still being made.\n\nWait a moment for it to finish, then try again.",
                     refusal.Message);
    }

    /// <summary>Try Again is told to the menu's server in the call, and the server forgets it after the call. Read from source.</summary>
    [Fact]
    public void TryAgainIsToldToTheMenusServer()
    {
        string windowsApp = Path.Combine(ContractLoader.RepositoryRoot, "windows-app");
        string client = File.ReadAllText(Path.Combine(windowsApp, "Plantoir", "Services", "McpClient.cs"));
        Assert.Contains("meta[Plantoir.Core.Assist.AssistWorkspace.TryingAgainMetaKey] = again;", client, StringComparison.Ordinal);
        string server = File.ReadAllText(Path.Combine(windowsApp, "Plantoir.Mcp", "Program.cs"));
        Assert.Contains("copies.StartTheirPasses(replaced)", client, StringComparison.Ordinal);
        Assert.Contains("AssistWorkspace.MetaText(context.Params?.Meta, AssistWorkspace.TryingAgainMetaKey);", server, StringComparison.Ordinal);
        Assert.Contains("if (tryingAgain == AssistWorkspace.TryingAgainWithANewCopy) workspace.TheStoppedCopyMissesAChange();", server, StringComparison.Ordinal);
        Assert.Contains("workspace.IsTryingAgain = false;", server, StringComparison.Ordinal);
        string dialog = File.ReadAllText(Path.Combine(windowsApp, "Plantoir", "Views", "SectionVerbDialog.cs"));
        Assert.Contains("}), tryingAgain: tryingAgain);", dialog, StringComparison.Ordinal);
        string checklist = File.ReadAllText(Path.Combine(windowsApp, "Plantoir", "Views", "LinksChecklistDialog.cs"));
        Assert.Contains("workspace.IsTryingAgain = ui._beforeItStopped is not null;", checklist, StringComparison.Ordinal);
        string getReady = File.ReadAllText(Path.Combine(windowsApp, "Plantoir", "Views", "StartOfYearDialog.cs")).Replace("\r\n", "\n");
        Assert.Contains("new BackupOccasion.BeforeAnAction(), copyForTryAgain, copyToReplace);", getReady, StringComparison.Ordinal);
        // Try Again with a section changed meanwhile shows the list as it stands now, with the copy to replace
        // (StartOfYearTests.TheListShownAgainStillKnowsTheCopyToReplace), and its Go is given it.
        Assert.Contains("string? copyToReplace = list.CopyToReplace;", getReady, StringComparison.Ordinal);
        string shownAgain = getReady[getReady.IndexOf("        if (changedSinceShown)\n", StringComparison.Ordinal)..];
        shownAgain = shownAgain[..shownAgain.IndexOf(';')];
        Assert.Contains("rememberTheFrontPage, list.Again(copyToReplace),", shownAgain, StringComparison.Ordinal);
    }

    /// <summary>A whole numbered course is never "Unit 1": it has no unit to name.</summary>
    [Fact]
    public async Task EveryPageOfANumberedCourseIsNeverCalledAUnit()
    {
        string settings = Path.Combine(CourseFolder, "course_config.json");
        File.WriteAllText(settings, File.ReadAllText(settings).Replace("\"unit_word\": \"Unit\"",
            "\"unit_word\": \"Meeting\", \"class_page_scheme\": \"numbered\""));
        for (int number = 1; number <= 3; number++) File.Move(Class($"Unit 1, Day {number}"), Class($"Meeting {number}"));
        var workspace = new AssistWorkspace(_folder, new FakeLauncher())
        {
            Surface = AssistSurface.Menu, Patience = Brief, ProgramsOfATest = new Says(null),
        };
        PublishPlan every = workspace.PlanPublish(Code, 1, ["Meeting 1", "Meeting 2", "Meeting 3"], draft: false);
        AssistRefusal refusal;
        using (new FileStream(Class("Meeting 2"), FileMode.Open, FileAccess.Read, FileShare.Read))
            refusal = await Assert.ThrowsAsync<AssistRefusal>(() => workspace.Apply(every, preview: false));
        Assert.Equal("The pages you ticked were not published.", Assert.IsType<SaveThatStopped>(refusal.SaveStopped).Title);
    }

    // ---- Functions: each place, with a page that is never let go ---------------------------

    /// <summary>
    /// The page in the way is really held by an open handle, and said to be
    /// OneDrive's: every page is as it was, the title is the change's own, and
    /// the same change goes in once the page is let go.
    /// </summary>
    [Theory]
    [InlineData("publishUnit", "Unit 1 was not published.")]
    [InlineData("publishTwo", "The pages you ticked were not published.")]
    [InlineData("hideTwo", "The pages you ticked were not hidden.")]
    [InlineData("wholeUnit", "Unit 1 was not published.")]
    [InlineData("makeRoom", "Room was not made for classes.")]
    [InlineData("reDate", "The classes were not re-dated.")]
    [InlineData("duplicate", "The page was not duplicated.")]
    public async Task EachPlaceSaysWhatWasNotDone(string change, string title)
    {
        if (change == "hideTwo")
        {
            foreach (int day in new[] { 1, 2, 3 })
                File.WriteAllText(Class($"Unit 1, Day {day}"), File.ReadAllText(Class($"Unit 1, Day {day}")).Replace("publish: false", "publish: true"));
        }
        var workspace = new AssistWorkspace(_folder, new FakeLauncher())
        {
            Surface = AssistSurface.Menu, Patience = Brief, ProgramsOfATest = new Says("Microsoft OneDrive"),
        };
        Func<Task> make = Change(workspace, change);
        var before = SectionSwapFixture.Snapshot(SectionFolder);

        AssistRefusal refusal;
        // Held for reading, shared for reading: planned and backed up, never written.
        using (new FileStream(Class("Unit 1, Day 2"), FileMode.Open, FileAccess.Read, FileShare.Read))
            refusal = await Assert.ThrowsAsync<AssistRefusal>(make);

        SaveThatStopped said = Assert.IsType<SaveThatStopped>(refusal.SaveStopped);
        Assert.Equal(title, said.Title);
        // Making room renames pages too, so the page it names may be the new name of the held one.
        if (change is "makeRoom" or "duplicate") Assert.NotNull(said.Row);
        else Assert.Equal(new FactsQuestionRow("In use", "Unit 1, Day 2, by Microsoft OneDrive"), said.Row);
        Assert.Equal(said.AsSentences, refusal.Message);
        Assert.Equal(before, SectionSwapFixture.Snapshot(SectionFolder));

        // Try Again, the page let go.
        await Change(workspace, change)();
        Assert.NotEqual(before, SectionSwapFixture.Snapshot(SectionFolder));
    }

    private static Func<Task> Change(AssistWorkspace workspace, string change)
    {
        switch (change)
        {
            case "publishUnit":
                PublishPlan three = workspace.PlanPublish(Code, 1, ["Unit 1, Day 1", "Unit 1, Day 2", "Unit 1, Day 3"], draft: false);
                return () => workspace.Apply(three, preview: false);
            case "publishTwo":
                PublishPlan two = workspace.PlanPublish(Code, 1, ["Unit 1, Day 1", "Unit 1, Day 2"], draft: false);
                return () => workspace.Apply(two, preview: false);
            case "hideTwo":
                PublishPlan hiding = workspace.PlanPublish(Code, 1, ["Unit 1, Day 2", "Unit 1, Day 3"], draft: true);
                return () => workspace.Apply(hiding, preview: false);
            case "wholeUnit":
                return () => workspace.ApplyWholeUnit(Code, 1, unit: 1, publishing: true, preview: false);
            case "makeRoom":
                InsertPlan room = workspace.PlanInsertClasses(Code, 1, unit: 1, atDay: 2, count: 1);
                return () => Task.Run(() => workspace.ApplyInsertClasses(room));
            case "reDate":
                var moved = new PlannedDate("Unit 1, Day 2", "courses/ICS3U/section1/All Classes/Unit 1, Day 2.md", "created",
                                            new DateOnly(2026, 9, 10), new DateOnly(2026, 9, 12), 2);
                var dates = new ReDatePlan
                {
                    CourseCode = Code, SectionNumber = 1, Block = "", Dates = [moved], Materials = [], Problems = [],
                    NonTeachingDays = [], UnusedMeetings = 0,
                };
                return () => Task.Run(() => workspace.ApplyReDate(dates));
            case "addClass":
                NewClassesPlan next = workspace.PlanAddNextClass(Code, 1);
                return () => Task.Run(() => workspace.ApplyAddClasses(next, actionKey: "addNextClass"));
            default:
                DuplicateClassPlan copy = workspace.PlanDuplicateClass(Code, 1, "Unit 1, Day 1");
                return () => Task.Run(() => workspace.ApplyDuplicateClass(copy));
        }
    }

    /// <summary>
    /// A page that is itself read-only (ruling 216), in every place: the sheet
    /// says so and how to put it right in place of the row, an assistant says
    /// the same ending "ask again", and with the checkbox cleared Try Again goes in. MUST FAIL
    /// with the cause not told.
    /// </summary>
    [Theory]
    [InlineData("publishUnit")]
    [InlineData("publishTwo")]
    [InlineData("hideTwo")]
    [InlineData("wholeUnit")]
    [InlineData("reDate")]
    public async Task AReadOnlyPageSaysSoAndHowToPutItRight(string change)
    {
        Assert.NotNull(Rule["aPageLockedOrReadOnly"]);
        if (change == "hideTwo")
        {
            foreach (int day in new[] { 1, 2, 3 })
                File.WriteAllText(Class($"Unit 1, Day {day}"), File.ReadAllText(Class($"Unit 1, Day {day}")).Replace("publish: false", "publish: true"));
        }
        var workspace = new AssistWorkspace(_folder, new FakeLauncher())
        {
            Surface = AssistSurface.Menu, Patience = Brief, ProgramsOfATest = new Says("Microsoft OneDrive"),
        };
        Func<Task> make = Change(workspace, change);
        var before = SectionSwapFixture.Snapshot(SectionFolder);

        AssistRefusal refusal;
        string page = Class("Unit 1, Day 2");
        File.SetAttributes(page, File.GetAttributes(page) | FileAttributes.ReadOnly);
        try { refusal = await Assert.ThrowsAsync<AssistRefusal>(make); }
        finally { File.SetAttributes(page, File.GetAttributes(page) & ~FileAttributes.ReadOnly); }

        SaveThatStopped said = Assert.IsType<SaveThatStopped>(refusal.SaveStopped);
        JsonNode sheet = ContractLoader.LoadJson("shared-rules.json")["subjectMenus"]!["rollOverSheet"]!["whenItCannotFinish"]!["aPageLockedOrReadOnly"]!;
        string key = sheet["sentences"]!["readOnly"]!["windows"]!.ToString();
        string sentence = ContractLoader.LoadJson("assist-wording.json")["wording"]![key]!.ToString().Replace("{page}", "Unit 1, Day 2");
        Assert.Equal(sentence, said.HowToPutItRight);
        Assert.Equal("Nothing was changed.\n\n" + sentence, said.AsQuestion.Message);
        Assert.Empty(said.AsQuestion.Rows);
        Assert.Equal(said.Title + " Nothing was changed. " + AskAgainWhenReadOnly("Unit 1, Day 2"), refusal.Message);
        Assert.Equal(said, SaveThatStopped.FromJson(JsonNode.Parse(said.ToJson().ToJsonString())));
        Assert.Equal(before, SectionSwapFixture.Snapshot(SectionFolder));

        await Change(workspace, change)();
        Assert.NotEqual(before, SectionSwapFixture.Snapshot(SectionFolder));
    }

    /// <summary>
    /// Every case of the contract, on a page really made read-only (rulings
    /// 221.6 and 221.7), whole across to the window: the section's front page
    /// is named as File Explorer shows it, a page the teacher named Front page
    /// as itself, and an assistant is told to ask again, never to choose Try
    /// Again. MUST FAIL with the front page told by its words, with the fact
    /// left out of the JSON, or with one ending said in both places.
    /// </summary>
    [Fact]
    public void APageIsNamedAsFileExplorerShowsItAndAnAssistantSaysWhatToDo()
    {
        JsonNode rule = Rule["aPageLockedOrReadOnly"]!;
        JsonArray cases = rule["cases"]!.AsArray();
        Assert.True(cases.Count >= 4, "the contract's cases are missing");
        int frontPages = 0;
        foreach (JsonNode? each in cases)
        {
            string path = each!["path"]!.ToString(), says = each["says"]!.ToString(), name = each["page"]?.ToString() ?? "";
            if (says == "theFrontPage") frontPages++;
            string page = Path.Combine(_folder, path.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(page)!);
            File.WriteAllText(page, "Body.");
            File.SetAttributes(page, FileAttributes.ReadOnly);
            SaveThatStopped said;
            try
            {
                said = SaveThatStopped.For(new UndoStepRefusedException(new UndoRefusal(UndoRefusalKind.CouldNotWrite, path), "refused"),
                    new SaveThatStopped.Change.Published(new SaveThatStopped.WhatWasAsked("Unit 3", false)), ClassNoun.Class, Code, _folder, new Says(null))!;
            }
            finally { File.SetAttributes(page, FileAttributes.Normal); }

            string onTheSheet = says == "theFrontPage" ? rule["theFrontPage"]!["readOnly"]!["windows"]!.ToString()
                : AssistWording.RollOverPageReadOnlyOnWindows(name);
            string fromAnAssistant = "Unit 3 was not published. Nothing was changed. "
                + rule["asAnAssistant"]![says]!["readOnly"]!["windows"]!.ToString().Replace("{page}", name);
            Assert.Equal((onTheSheet, fromAnAssistant), (said.HowToPutItRight, said.AsSentences));
            // What the window draws is what came through the JSON.
            SaveThatStopped shown = Assert.IsType<SaveThatStopped>(SaveThatStopped.FromJson(JsonNode.Parse(said.ToJson().ToJsonString())));
            Assert.Equal(said, shown);
            Assert.Equal((onTheSheet, fromAnAssistant), (shown.HowToPutItRight, shown.AsSentences));
            Assert.Equal("Nothing was changed.\n\n" + onTheSheet, shown.AsQuestion.Message);
        }
        Assert.True(frontPages > 0, "no front page among the cases");
    }

    /// <summary>
    /// The section's own index.md, really read-only, met by making room,
    /// which follows the class the front page shows to its new name: from the menu and from the assistant's window,
    /// the model and the teacher told alike; and with the checkbox cleared the
    /// same request goes in.
    /// </summary>
    [Theory]
    [InlineData(AssistSurface.Menu)]
    [InlineData(AssistSurface.LocalWindow)]
    public async Task AReadOnlyFrontPageIsNamedAsItsFile(AssistSurface surface)
    {
        string index = Path.Combine(SectionFolder, "index.md");
        File.WriteAllText(index, "---\ntitle: Section 1\npublish: true\ncreated: 2026-09-08T07:00:00.000-0400\n---\n![[Unit 1, Day 3]]\n");
        var workspace = new AssistWorkspace(_folder, new FakeLauncher()) { Surface = surface, Patience = Brief, ProgramsOfATest = new Says(null) };
        Func<Task> make = Change(workspace, "makeRoom");
        var before = SectionSwapFixture.Snapshot(SectionFolder);

        AssistRefusal refusal;
        File.SetAttributes(index, File.GetAttributes(index) | FileAttributes.ReadOnly);
        try { refusal = await Assert.ThrowsAsync<AssistRefusal>(make); }
        finally { File.SetAttributes(index, File.GetAttributes(index) & ~FileAttributes.ReadOnly); }

        SaveThatStopped said = Assert.IsType<SaveThatStopped>(refusal.SaveStopped);
        JsonNode rule = Rule["aPageLockedOrReadOnly"]!;
        Assert.Equal(rule["theFrontPage"]!["readOnly"]!["windows"]!.ToString(), said.HowToPutItRight);
        string sentences = "Room was not made for classes. Nothing was changed. " + rule["asAnAssistant"]!["theFrontPage"]!["readOnly"]!["windows"]!;
        Assert.Equal((sentences, sentences), (refusal.Message, said.AsSentences));
        Assert.Equal(before, SectionSwapFixture.Snapshot(SectionFolder));

        await Change(workspace, "makeRoom")();
        Assert.NotEqual(before, SectionSwapFixture.Snapshot(SectionFolder));
    }

    /// <summary>
    /// A change with no sheet of its own that Windows refuses for want of
    /// permission says the contract's sentence (ruling 221.12), as every other
    /// write does. MUST FAIL with "change one of them" back.
    /// </summary>
    [Fact]
    public void NoPermissionSaysOneOfThisCoursesFiles()
    {
        string sentence = Rule["aFileWithNoPermission"]!["sentences"]!["windows"]!.ToString();
        Assert.Equal(sentence, UndoActionStep.NoPermissionToChangeAFile);
        Assert.Equal(sentence, AssistWorkspace.ReasonItStopped(new UnauthorizedAccessException("what Windows says")));
    }

    /// <summary>A file in use keeps the row, though the page is read-only too; so does access denied to one that is not. A full disk is said before Read-only.</summary>
    [Fact]
    public void AnyOtherCauseKeepsTheRow()
    {
        string path = "courses/ICS3U/section1/All Classes/Unit 1, Day 2.md";
        SaveThatStopped Said(UndoRefusal refusal) => SaveThatStopped.For(new UndoStepRefusedException(refusal, "refused"),
            new SaveThatStopped.Change.Duplicated(), ClassNoun.Class, Code, _folder, new Says(null))!;
        string page = Class("Unit 1, Day 2");
        Assert.Null(Said(new UndoRefusal(UndoRefusalKind.CouldNotWrite, path)).HowToPutItRight);
        Assert.Equal("The page was not duplicated. Nothing was changed. Could not be saved: Unit 1, Day 2.",
                     Said(new UndoRefusal(UndoRefusalKind.CouldNotWrite, path)).AsSentences);
        File.SetAttributes(page, FileAttributes.ReadOnly);
        try
        {
            Assert.NotNull(Said(new UndoRefusal(UndoRefusalKind.CouldNotWrite, path)).HowToPutItRight);
            Assert.Null(Said(new UndoRefusal(UndoRefusalKind.FileIsInUse, path)).HowToPutItRight);
            Assert.Equal(SaveThatStopped.TheDiskIsFull, Said(new UndoRefusal(UndoRefusalKind.CouldNotWrite, path) { DiskIsFull = true }).HowToPutItRight);
        }
        finally { File.SetAttributes(page, FileAttributes.Normal); }
    }

    /// <summary>The model reads the class form, the teacher the course's own word.</summary>
    [Fact]
    public void AClubSaysItsOwnWord()
    {
        Assert.Equal("Room was not made for meetings.", new SaveThatStopped.Change.MadeRoom(1).TitleFor(ClassNoun.Meeting));
        Assert.Equal("The meetings were not re-dated.", new SaveThatStopped.Change.ReDated(1).TitleFor(ClassNoun.Meeting));
        Assert.Equal("The meeting was not added.", new SaveThatStopped.Change.Added(1).TitleFor(ClassNoun.Meeting));
        Assert.Equal("The class was not added.", new SaveThatStopped.Change.Added(1).TitleFor(ClassNoun.Class));
    }

    /// <summary>Left part way, a page does hold the new content: never said here.</summary>
    [Fact]
    public void AStepLeftPartWayIsNeverSaidAsNothingChanged()
    {
        var partWay = new UndoStepLeftPartWayException(new UndoRefusal(UndoRefusalKind.FileIsInUse, "a.md"), [], "part way");
        Assert.Null(SaveThatStopped.For(partWay, new SaveThatStopped.Change.Added(1), ClassNoun.Class, Code, _folder));
        Assert.Null(SaveThatStopped.For(new IOException("another"), new SaveThatStopped.Change.Added(1), ClassNoun.Class, Code, _folder));
    }

    // ---- Functions: from the menu's server to the window ---------------------------------

    /// <summary>From the menu the facts travel to the window beside the same words; an assistant gets the words alone.</summary>
    [Theory]
    [InlineData(AssistSurface.Menu)]
    [InlineData(AssistSurface.LocalWindow)]
    public async Task AHeldPageReachesTheWindowAsFacts(AssistSurface surface)
    {
        var tools = new PlantoirTools(new AssistWorkspace(_folder, new FakeLauncher())
        {
            Surface = surface, Patience = Brief, ProgramsOfATest = new Says(null),
        });
        CallToolResult result;
        using (new FileStream(Class("Unit 1, Day 2"), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            result = await tools.PublishPages(Code, 1, new Progress<ProgressNotificationValue>(_ => { }), default,
                                              new[] { "Unit 1, Day 1", "Unit 1, Day 2" }, preview: false);
        }
        string text = string.Join("\n", result.Content.OfType<TextContentBlock>().Select(block => block.Text));
        AssistToolAnswer answer = AssistToolAnswer.FromResult(text, result.Meta);
        string title = surface == AssistSurface.Menu ? "The pages you ticked were not published." : "The pages you named were not published.";
        Assert.Equal(title + " Nothing was changed. Could not be saved: Unit 1, Day 2.", answer.Summary);
        if (surface == AssistSurface.Menu) Assert.Equal(title, Assert.IsType<SaveThatStopped>(answer.SaveStopped).Title);
        else Assert.Null(answer.SaveStopped);
    }

    /// <summary>The three sheets show the standard facts with Try Again. Read from source: the app cannot be loaded here.</summary>
    [Theory]
    [InlineData("SectionVerbDialog.cs", "else if (answer.SaveStopped is { } save) ShowThatTheSaveStopped(save, call);")]
    [InlineData("LinksChecklistDialog.cs", "ui.ShowThatTheSaveStopped(stopped);")]
    [InlineData("StartOfYearDialog.cs", "else if (notSaved is not null) ShowThatTheSaveStopped(dialog, notSaved);")]
    public void EachSheetOffersTryAgain(string file, string shows)
    {
        string dialog = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", file));
        Assert.Contains(shows, dialog, StringComparison.Ordinal);
        Assert.Contains("FactsQuestionDialog.Body(stopped.AsQuestion, ", dialog, StringComparison.Ordinal);
        Assert.Contains("PrimaryButtonText = SaveThatStopped.TryAgainButton;", dialog, StringComparison.Ordinal);
        Assert.Contains("CloseButtonText = SaveThatStopped.CancelButton;", dialog, StringComparison.Ordinal);
    }

    // ---- Helpers ---------------------------------------------------------------------------

    /// <summary>What an assistant says after "Nothing was changed." for a read-only page, from the contract (ruling 221.7).</summary>
    internal static string AskAgainWhenReadOnly(string page) =>
        Rule["aPageLockedOrReadOnly"]!["asAnAssistant"]!["aPage"]!["readOnly"]!["windows"]!.ToString().Replace("{page}", page);

    /// <summary>The same for a full disk.</summary>
    internal static string AskAgainWhenTheDiskIsFull => Rule["aFullDisk"]!["asAnAssistant"]!["windows"]!.ToString();

    private void PublishEveryClass()
    {
        foreach (int day in new[] { 1, 2, 3 })
            File.WriteAllText(Class($"Unit 1, Day {day}"), File.ReadAllText(Class($"Unit 1, Day {day}")).Replace("publish: false", "publish: true"));
    }

    /// <summary>The copies of the course in Backups.</summary>
    private List<string> Copies()
    {
        string backups = CourseArchiver.BackupsDirectory(Path.Combine(_folder, "courses"), Code);
        return Directory.Exists(backups) ? [.. Directory.EnumerateFiles(backups, "*.zip")] : [];
    }

    private string Class(string title) => Path.Combine(CourseFolder, "section1", "All Classes", title + ".md");

    /// <summary>Windows names this program, or cannot name one.</summary>
    private sealed class Says(string? program) : IProgramUsingAFile
    {
        public FileHolders WhoHolds(string fullPath) =>
            program is null ? FileHolders.NoneOrCannotTell : new FileHolders(FileHoldersKind.OneName, program);
    }
}
