using Plantoir.Core.Assist;
using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// "Duplicate Unit 3, Day 2 as my next class" — a sentence the prompt shelf
/// OFFERS and the contract pins, which until 2026-09-18 made a blank page.
///
/// <para>The argument was dropped by the MCP binder because
/// <c>add_next_class</c> did not declare it, so the request ran as though the
/// teacher had said "add the next class": an empty skeleton where they asked
/// for a copy of a lesson, and nothing anywhere reporting a fault. Issue
/// #149.</para>
///
/// <para>Two things are worth stating before reading the cases. The copy
/// becomes the SOURCE'S next day rather than landing after the last class of
/// the course — everything from there on shuffles, which is
/// <c>PlanInsertClasses</c>' job. And it starts HIDDEN however the source was,
/// because a page made by duplicating a published lesson is a draft of next
/// week's.</para>
/// </summary>
public sealed class DuplicateClassTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(),
        "plantoir-duplicate-" + Guid.NewGuid().ToString("N"));
    private readonly FakeLauncher _launcher = new();
    private readonly UndoHistory _history = new();

    public DuplicateClassTests()
    {
        Directory.CreateDirectory(Path.Combine(_folder, "courses", "ICS3U", "section1", "All Classes"));
        File.WriteAllText(Path.Combine(_folder, "preview.ps1"), "# marker");
        File.WriteAllText(Path.Combine(_folder, "deploy.ps1"), "# marker");
        File.WriteAllText(Path.Combine(_folder, "courses", "ICS3U", "course_config.json"),
            """
            {
              "course_code": "ICS3U",
              "course_name": "Computer Science",
              "deploy_target": "netlify",
              "num_sections": 1,
              "per_section_folders": ["All Classes"],
              "per_section_files": [],
              "section_numbers": [1]
            }
            """);

        TimetableMemory.Write(_folder, "ICS3U", 1,
            Enumerable.Range(0, 12).Select(i => new DateOnly(2026, 9, 8).AddDays(i * 2)),
            "block H", new DateOnly(2026, 8, 14));
    }

    public void Dispose()
    {
        try { Directory.Delete(_folder, recursive: true); } catch { }
    }

    private AssistWorkspace Open() => new(_folder, _launcher, undo: _history);

    private string ClassPath(string title) =>
        Path.Combine(_folder, "courses", "ICS3U", "section1", "All Classes", title + ".md");

    private void Write(string title, string text) => File.WriteAllText(ClassPath(title), text);

    /// <summary>A published lesson with real content in it.</summary>
    private void Lesson(string title, string date, string body = "The lesson.\n") =>
        Write(title, $"---\ntitle: {title}\npublish: true\ncreated: {date}T07:00:00.000-0400\n" +
                     $"tags:\n  - unit-1\n---\n\n{body}");

    /// <summary>Four classes: Unit 1 Days 1–2, Unit 2 Days 1–2, on consecutive meeting days.</summary>
    private void FourClasses()
    {
        var dates = new[] { "2026-09-08", "2026-09-10", "2026-09-12", "2026-09-14" };
        string[] titles = ["Unit 1, Day 1", "Unit 1, Day 2", "Unit 2, Day 1", "Unit 2, Day 2"];
        for (int i = 0; i < titles.Length; i++) Lesson(titles[i], dates[i], $"Body of {titles[i]}.\n");
    }

    // ---- Where the copy lands ---------------------------------------------

    [Fact]
    public void TheCopyBecomesTheSourcesOwnNextDay()
    {
        // NOT a page after the last class of the course. "Duplicate Unit 1,
        // Day 1 as my next class" means tomorrow's lesson is a copy of that
        // one, so it becomes Unit 1, Day 2 and everything from there shuffles.
        FourClasses();
        var workspace = Open();

        var plan = workspace.PlanDuplicateClass("ICS3U", 1, "Unit 1, Day 1");

        Assert.Equal("Unit 1, Day 2", plan.NewTitle);
        Assert.Equal(new DateOnly(2026, 9, 10), plan.NewDate);
        Assert.Equal(new[] { "Unit 1, Day 2 → Unit 1, Day 3" },
                     plan.Insertion.Renames.Select(r => $"{r.From} → {r.To}"));
    }

    [Fact]
    public void TheBodyIsCopiedWordForWordUnderTheNewTitleAndDate()
    {
        FourClasses();
        Lesson("Unit 2, Day 2", "2026-09-14", "## Agenda\n\n1. The thing we did.\n\nSee [[Unit 1, Day 1]].\n");
        var workspace = Open();

        workspace.ApplyDuplicateClass(workspace.PlanDuplicateClass("ICS3U", 1, "Unit 2, Day 2"));

        string copy = File.ReadAllText(ClassPath("Unit 2, Day 3"));
        Assert.Contains("1. The thing we did.", copy);
        Assert.Contains("See [[Unit 1, Day 1]].", copy);
        Assert.Contains("title: Unit 2, Day 3", copy);
        Assert.Contains("created: 2026-09-16", copy);
        // The source is untouched — it is still there, still published.
        Assert.Contains("publish: true", File.ReadAllText(ClassPath("Unit 2, Day 2")));
    }

    // ---- Hidden, however the source was ------------------------------------

    [Fact]
    public void ACopyOfAPublishedLessonStartsHidden()
    {
        FourClasses();
        var workspace = Open();

        workspace.ApplyDuplicateClass(workspace.PlanDuplicateClass("ICS3U", 1, "Unit 2, Day 2"));

        string copy = File.ReadAllText(ClassPath("Unit 2, Day 3"));
        Assert.True(PageFrontmatter.IsDraft(copy, 1));
        // The KEY, not only the answer. The per-section guard below would
        // hide the page even with this write missing, by adding a
        // publishForSection1 that a section-local page has no business
        // carrying — so asserting only "is it hidden" leaves the ordinary
        // path untested, which a mutation run proved.
        Assert.Contains("publish: false", copy);
        Assert.DoesNotContain("publishForSection1", copy);
    }

    [Fact]
    public void ASourceWithTheLegacyDraftKeyGivesAHiddenCopy()
    {
        // draft: false is the old spelling of publish: true, read but never
        // written. The copy migrates to the new key AND is hidden.
        FourClasses();
        Write("Unit 2, Day 2",
              "---\ntitle: Unit 2, Day 2\ndraft: false\ncreated: 2026-09-14T07:00:00.000-0400\n---\nOld page.\n");
        var workspace = Open();

        workspace.ApplyDuplicateClass(workspace.PlanDuplicateClass("ICS3U", 1, "Unit 2, Day 2"));

        string copy = File.ReadAllText(ClassPath("Unit 2, Day 3"));
        Assert.True(PageFrontmatter.IsDraft(copy, 1));
        Assert.Contains("publish: false", copy);
        Assert.DoesNotContain("draft:", copy);
    }

    [Fact]
    public void ASourceWithNoFrontmatterAtAllGivesAHiddenCopy()
    {
        FourClasses();
        Write("Unit 2, Day 2", "Just words, no frontmatter at all.\n");
        var workspace = Open();

        workspace.ApplyDuplicateClass(workspace.PlanDuplicateClass("ICS3U", 1, "Unit 2, Day 2"));

        string copy = File.ReadAllText(ClassPath("Unit 2, Day 3"));
        Assert.True(PageFrontmatter.IsDraft(copy, 1));
        Assert.Contains("Just words, no frontmatter at all.", copy);
    }

    [Fact]
    public void ASourceWrittenWithWindowsLineEndingsKeepsThem()
    {
        FourClasses();
        Write("Unit 2, Day 2",
              "---\r\ntitle: Unit 2, Day 2\r\npublish: true\r\ncreated: 2026-09-14T07:00:00.000-0400\r\n---\r\nBody.\r\n");
        var workspace = Open();

        workspace.ApplyDuplicateClass(workspace.PlanDuplicateClass("ICS3U", 1, "Unit 2, Day 2"));

        string copy = File.ReadAllText(ClassPath("Unit 2, Day 3"));
        Assert.True(PageFrontmatter.IsDraft(copy, 1));
        Assert.Contains("publish: false\r\n", copy);
        Assert.Contains("title: Unit 2, Day 3\r\n", copy);
    }

    [Fact]
    public void APerSectionPublishKeyRidingAlongCannotMakeTheCopyVisible()
    {
        // The hole worth guarding. A page carrying publishForSection1: true
        // beats the plain publish: false the copy is given
        // (PageFrontmatter.IsDraft reads the per-section key FIRST), so a copy
        // of a page that had one would appear on the site the instant it was
        // made — the one thing duplicating must never do.
        FourClasses();
        Write("Unit 2, Day 2",
              "---\ntitle: Unit 2, Day 2\npublishForSection1: true\ncreated: 2026-09-14T07:00:00.000-0400\n---\nShared.\n");
        var workspace = Open();

        workspace.ApplyDuplicateClass(workspace.PlanDuplicateClass("ICS3U", 1, "Unit 2, Day 2"));

        string copy = File.ReadAllText(ClassPath("Unit 2, Day 3"));
        Assert.True(PageFrontmatter.IsDraft(copy, 1));
        // #200 B: the inherited per-section key is REMOVED, never overridden
        // with a publishForSection1: false — which the plain publish: a later
        // publish writes can never beat, so the copy could never be published.
        Assert.DoesNotContain("publishForSection1", copy);

        // And the proof: publishing it afterwards, the way the publish path
        // does (the plain key, because the copy is section-local), shows it.
        string published = PageFrontmatter.SetDraft(copy, "publish", draft: false, 1).Text;
        Assert.False(PageFrontmatter.IsDraft(published, 1));
    }

    [Fact]
    public void AQuotedPerSectionKeyIsStrippedToo()
    {
        // Bundle 2 review, finding 1: `"publishForSection1": false` is the
        // same key to YAML and to the reader, and left on the copy it beats
        // every later plain publish — #200 B again, for one spelling.
        FourClasses();
        Write("Unit 2, Day 2",
              "---\ntitle: Unit 2, Day 2\n\"publishForSection1\": false\npublish: true\ncreated: 2026-09-14T07:00:00.000-0400\n---\nShared.\n");
        var workspace = Open();

        workspace.ApplyDuplicateClass(workspace.PlanDuplicateClass("ICS3U", 1, "Unit 2, Day 2"));

        string copy = File.ReadAllText(ClassPath("Unit 2, Day 3"));
        Assert.DoesNotContain("publishForSection1", copy);
        Assert.True(PageFrontmatter.IsDraft(copy, 1));
        string published = PageFrontmatter.SetDraft(copy, "publish", draft: false, 1).Text;
        Assert.False(PageFrontmatter.IsDraft(published, 1));
    }

    [Fact]
    public void AnInheritedPerSectionDateGoesTooSoTheSiteShowsTheCopysOwnDay()
    {
        FourClasses();
        Write("Unit 2, Day 2",
              "---\ntitle: Unit 2, Day 2\npublish: true\ncreatedSection1: 2026-09-14T07:00:00.000-0400\n" +
              "draftSection1: >-\n  false\n---\nShared.\n");
        var workspace = Open();

        workspace.ApplyDuplicateClass(workspace.PlanDuplicateClass("ICS3U", 1, "Unit 2, Day 2"));

        string copy = File.ReadAllText(ClassPath("Unit 2, Day 3"));
        Assert.DoesNotContain("createdSection1", copy);
        Assert.DoesNotContain("draftSection1", copy);
        Assert.DoesNotContain("  false", copy);
        Assert.True(PageFrontmatter.IsDraft(copy, 1));
    }

    [Fact]
    public void ASourceThisAppCannotReadIsNotCopiedAtAll()
    {
        // #200 B's abandon: a TAB used as indentation makes the block
        // unreadable to the build and to the reader, and nothing written to
        // the copy can mend it — so the copy is refused, the blank the
        // insertion wrote stays (hidden), and no undo entry is left.
        FourClasses();
        Write("Unit 2, Day 2",
              "---\ntitle: Unit 2, Day 2\npublish: true\ncreated: 2026-09-14T07:00:00.000-0400\ntags:\n\t- a\n---\nThe secret.\n");
        var workspace = Open();

        var refusal = Assert.Throws<AssistRefusal>(() =>
            workspace.ApplyDuplicateClass(workspace.PlanDuplicateClass("ICS3U", 1, "Unit 2, Day 2")));

        Assert.Equal(ClassChangeWording.TheCopyCouldNotBeMadeHidden("Unit 2, Day 2", "Unit 2, Day 3",
            workspace.ConversationBackupPath), refusal.Message);
        string standing = File.ReadAllText(ClassPath("Unit 2, Day 3"));
        Assert.DoesNotContain("The secret.", standing);
        Assert.True(PageFrontmatter.IsDraft(standing, 1));
        Assert.Empty(_history.Entries);
    }

    [Fact]
    public void ALinkRewrittenInsideTheLessonCannotFoolTheGuard()
    {
        // #200 A: Unit 1 Days 1-4 and 6 (no Day 5), duplicate Day 2, so the
        // copy is to become Day 3 — a real lesson linking to Day 6. The plan
        // renames 6 -> 7, 4 -> 5 and 3 -> 4. A page of the teacher's own takes
        // Day 5 after the plan, so 4 -> 5 and 3 -> 4 are skipped and 6 -> 7 is
        // the only rename; the link pass then rewrites [[Unit 1, Day 6]] inside
        // Day 3, and the old text comparison read the lesson as "not the same
        // page". (Before #899 W7b2-2 a FOLDER at Day 5 skipped the rename, the
        // mac's construction with an unreadable page; a page that cannot be
        // written refuses the whole step, changing nothing.)
        var dates = new[] { "2026-09-08", "2026-09-10", "2026-09-12", "2026-09-14", "2026-09-18" };
        int[] days = [1, 2, 3, 4, 6];
        for (int index = 0; index < days.Length; index++)
            Lesson($"Unit 1, Day {days[index]}", dates[index],
                   days[index] == 3 ? "The real Day 3. See [[Unit 1, Day 6]].\n" : $"Body of day {days[index]}.\n");
        var workspace = Open();
        var plan = workspace.PlanDuplicateClass("ICS3U", 1, "Unit 1, Day 2");

        Lesson("Unit 1, Day 5", "2026-09-16", "A lesson written in Obsidian just now.\n");
        var refusal = Assert.Throws<AssistRefusal>(() => workspace.ApplyDuplicateClass(plan));

        Assert.StartsWith("“Unit 1, Day 3” is still there", refusal.Message);
        string standing = File.ReadAllText(ClassPath("Unit 1, Day 3"));
        Assert.Contains("The real Day 3.", standing);
        Assert.Contains("[[Unit 1, Day 7]]", standing);
        Assert.True(File.Exists(ClassPath("Unit 1, Day 7")), "the room alone is made");
    }

    /// <summary>
    /// The class standing where the copy is to go cannot be read, so it cannot
    /// be renamed: it is kept, the room alone is made, and the refusal says it
    /// is still there, as on the mac (Make Room's own rule, shared).
    /// </summary>
    [Fact]
    public void AClassThatCannotBeReadWhereTheCopyIsToGoIsKept()
    {
        var dates = new[] { "2026-09-08", "2026-09-10", "2026-09-12", "2026-09-14" };
        for (int index = 0; index < dates.Length; index++)
            Lesson($"Unit 1, Day {index + 1}", dates[index], $"Body of day {index + 1}.\n");
        var workspace = Open();
        var plan = workspace.PlanDuplicateClass("ICS3U", 1, "Unit 1, Day 2");
        string words = File.ReadAllText(ClassPath("Unit 1, Day 3"));

        FileStream? hold = null;
        AssistRefusal refusal;
        try
        {
            // Held once the backup is made, which reads every file.
            refusal = Assert.Throws<AssistRefusal>(() => workspace.ApplyDuplicateClass(plan, new AtTheRenames(
                () => hold = new FileStream(ClassPath("Unit 1, Day 3"), FileMode.Open, FileAccess.Read, FileShare.None))));
        }
        finally { hold?.Dispose(); }

        Assert.NotNull(hold);
        Assert.StartsWith("“Unit 1, Day 3” is still there", refusal.Message);
        Assert.Equal(words, File.ReadAllText(ClassPath("Unit 1, Day 3")));
        Assert.True(File.Exists(ClassPath("Unit 1, Day 5")), "the room alone is made");
    }

    /// <summary>
    /// Ruling 223.11: Duplicate makes room with the same planner, so a later
    /// class that cannot be read, and so keeps its old day, is named in its
    /// answer too.
    /// </summary>
    [Fact]
    public void AClassThatKeptItsOldDayIsNamedInTheAnswer()
    {
        FourClasses();
        var workspace = Open();
        var plan = workspace.PlanDuplicateClass("ICS3U", 1, "Unit 1, Day 1");
        string words = File.ReadAllText(ClassPath("Unit 2, Day 1"));

        FileStream? hold = null;
        string answered;
        try
        {
            // Held once the backup is made, which reads every file.
            answered = workspace.ApplyDuplicateClass(plan, new AtTheRenames(
                () => hold = new FileStream(ClassPath("Unit 2, Day 1"), FileMode.Open, FileAccess.Read, FileShare.None))).Message;
        }
        finally { hold?.Dispose(); }

        Assert.NotNull(hold);
        Assert.Contains(AssistWording.PagesAChangeCouldNotFinish(new[] { "Unit 2, Day 1" }), answered, StringComparison.Ordinal);
        Assert.Equal(words, File.ReadAllText(ClassPath("Unit 2, Day 1")));
        Assert.True(File.Exists(ClassPath("Unit 1, Day 3")), "the rest is made");
    }

    /// <summary>
    /// Ruling 223.11: the line the assistant's window shows for a Duplicate
    /// names a class that did not get its new day, not only the model's copy.
    /// Here one whose settings have no place for a date, which needs no other
    /// program to hold it.
    /// </summary>
    [Fact]
    public void TheLineTheWindowShowsNamesAClassLeftOnItsOldDay()
    {
        FourClasses();
        Write("Unit 2, Day 1", "---\n  a: 1\n---\nBody.\n");

        var answer = new Plantoir.Mcp.PlantoirTools(Open()).AddNextClass("ICS3U", 1, duplicate: "Unit 1, Day 1");

        Assert.Equal(
            ClassChangeWording.Duplicated("Unit 1, Day 1", "Unit 1, Day 2") + " "
            + AssistWording.PagesWhoseNewDatesCouldNotBeSet(new[] { "Unit 2, Day 1" }),
            answer.Meta?[AssistToolAnswer.TeacherSummaryKey]?.GetValue<string>());
    }

    /// <summary>
    /// The same for a class that cannot be read: the teacher's line of the
    /// answer the tool shows.
    /// </summary>
    [Fact]
    public void TheTeachersLineNamesAClassThatCouldNotBeRead()
    {
        FourClasses();
        var workspace = Open();
        var plan = workspace.PlanDuplicateClass("ICS3U", 1, "Unit 1, Day 1");
        FileStream? hold = null;
        AssistResult answered;
        try
        {
            answered = workspace.ApplyDuplicateClass(plan, new AtTheRenames(
                () => hold = new FileStream(ClassPath("Unit 2, Day 1"), FileMode.Open, FileAccess.Read, FileShare.None)));
        }
        finally { hold?.Dispose(); }

        Assert.NotNull(hold);
        Assert.Equal(
            ClassChangeWording.Duplicated("Unit 1, Day 1", "Unit 1, Day 2") + " "
            + AssistWording.PagesAChangeCouldNotFinish(new[] { "Unit 2, Day 1" }),
            answered.ForTheTeacher);
    }

    /// <summary>
    /// Ruling 223.11: the copy refused once the room is made, because it could
    /// not be made certainly hidden, still names a class that kept its old day,
    /// to the teacher and to the model.
    /// </summary>
    [Fact]
    public void ARefusedCopyStillNamesAClassThatKeptItsOldDay()
    {
        FourClasses();
        Write("Unit 1, Day 1", "---\ntitle: Unit 1, Day 1\ntags:\n\t- a\npublish: true\ncreated: 2026-09-08T07:00:00.000-0400\n---\nBody.\n");
        var workspace = Open();
        var plan = workspace.PlanDuplicateClass("ICS3U", 1, "Unit 1, Day 1");
        FileStream? hold = null;
        AssistRefusal refusal;
        try
        {
            refusal = Assert.Throws<AssistRefusal>(() => workspace.ApplyDuplicateClass(plan, new AtTheRenames(
                () => hold = new FileStream(ClassPath("Unit 2, Day 1"), FileMode.Open, FileAccess.Read, FileShare.None))));
        }
        finally { hold?.Dispose(); }

        Assert.NotNull(hold);
        string named = " " + AssistWording.PagesAChangeCouldNotFinish(new[] { "Unit 2, Day 1" });
        Assert.Equal(ClassChangeWording.TheCopyCouldNotBeMadeHidden("Unit 1, Day 1", "Unit 1, Day 2", workspace.ConversationBackupPath) + named,
                     refusal.Message);
        Assert.EndsWith(named, refusal.ForTheTeacher, StringComparison.Ordinal);
    }

    private sealed class AtTheRenames(Action then) : IProgress<string>
    {
        public void Report(string value) { if (value.StartsWith("Renaming the classes", StringComparison.Ordinal)) then(); }
    }

    // ---- Undo, and when it is deliberately not offered ---------------------

    [Fact]
    public void DuplicatingTheLastClassOfTheCourseCanBeUndone()
    {
        // Nothing else moves, so taking it back is whole rather than partial.
        FourClasses();
        var workspace = Open();

        var result = workspace.ApplyDuplicateClass(
            workspace.PlanDuplicateClass("ICS3U", 1, "Unit 2, Day 2"));

        var entry = Assert.Single(_history.Entries);
        Assert.Equal("duplicated “Unit 2, Day 2” as “Unit 2, Day 3”", entry.Description);
        Assert.Contains(AssistWording.ACreatedPageCanBeTakenBack, result.Message);

        var undone = _history.Undo();

        Assert.True(undone.Succeeded);
        Assert.Empty(undone.Skipped);
        Assert.False(File.Exists(ClassPath("Unit 2, Day 3")));
    }

    [Fact]
    public void ALaterUnitMovingItsDatesIsEnoughToWithholdTheUndo()
    {
        // THE case the mac gets wrong. Duplicating the last day of a unit
        // renames NOTHING — renames happen only within the unit being changed
        // — while every class of every later unit is re-dated. The mac keys
        // its undo on `renames.isEmpty` alone, so it offers an undo that takes
        // back the copy and leaves the rest of the year moved. Windows counts
        // date moves too.
        FourClasses();
        var workspace = Open();

        var plan = workspace.PlanDuplicateClass("ICS3U", 1, "Unit 1, Day 2");

        Assert.Empty(plan.Insertion.Renames);
        Assert.NotEmpty(plan.Insertion.Moves);
        Assert.True(plan.MovesOtherClasses);

        var result = workspace.ApplyDuplicateClass(plan);

        Assert.Empty(_history.Entries);
        Assert.Contains(ClassChangeWording.OtherClassesMoved(result.BackupPath), result.Message);
        Assert.DoesNotContain(AssistWording.ACreatedPageCanBeTakenBack, result.Message);
    }

    [Fact]
    public void WhenClassesAreRenamedTheUndoIsWithheldAndTheBackupIsNamed()
    {
        FourClasses();
        var workspace = Open();

        var result = workspace.ApplyDuplicateClass(
            workspace.PlanDuplicateClass("ICS3U", 1, "Unit 2, Day 1"));

        Assert.Empty(_history.Entries);
        Assert.True(File.Exists(ClassPath("Unit 2, Day 3")));     // the old Day 2, renamed
        Assert.Contains(ClassChangeWording.OtherClassesMoved(result.BackupPath), result.Message);
    }

    /// <summary>Round 37 number 5: after Duplicate Class moves other classes, "“Undo that” will not take this back." is not said. MUST FAIL with the sentence back.</summary>
    [Fact]
    public void AfterOtherClassesMoveTheReplyDoesNotSayUndoWillNotTakeItBack()
    {
        FourClasses();
        var workspace = Open();

        var result = workspace.ApplyDuplicateClass(
            workspace.PlanDuplicateClass("ICS3U", 1, "Unit 2, Day 1"));

        Assert.DoesNotContain("will not take this back", result.Message);
        Assert.Contains("in Plantoir's Backups list.", result.Message);
    }

    // ---- Refusals ----------------------------------------------------------

    [Fact]
    public void APageThatIsNotANumberedClassCannotBecomeTheNextDay()
    {
        FourClasses();
        Lesson("Field Trip", "2026-09-16", "Out for the day.\n");

        var refusal = Assert.Throws<AssistRefusal>(
            () => Open().PlanDuplicateClass("ICS3U", 1, "Field Trip"));

        Assert.Equal(ClassChangeWording.NotANumberedClassPage("Field Trip"), refusal.Message);
    }

    [Fact]
    public void APageThatIsNotThereIsRefusedInTheWordsEveryOtherToolUses()
    {
        FourClasses();

        var refusal = Assert.Throws<AssistRefusal>(
            () => Open().PlanDuplicateClass("ICS3U", 1, "Unit 9, Day 9"));

        // The SAME sentence AssistWorkspace.Page gives everywhere else. A
        // second phrasing for one fact is how two wordings for one thing
        // start.
        Assert.Contains("No page in ICS3U Section 1 is called “Unit 9, Day 9”.", refusal.Message);
    }

    [Fact]
    public void ATimetableWithNoDayLeftRefusesRatherThanInventingOne()
    {
        FourClasses();
        TimetableMemory.Write(_folder, "ICS3U", 1,
            new[] { "2026-09-08", "2026-09-10", "2026-09-12", "2026-09-14" }.Select(DateOnly.Parse),
            "block H", new DateOnly(2026, 8, 14));

        var refusal = Assert.Throws<AssistRefusal>(
            () => Open().PlanDuplicateClass("ICS3U", 1, "Unit 2, Day 2"));

        Assert.Contains("class date", refusal.Message);
    }

    [Fact]
    public void WithoutATimetableItAsksForTheClassDates()
    {
        FourClasses();
        File.Delete(Path.Combine(_folder, "courses", "ICS3U", ".internal", "timetable", "section1.json"));

        var refusal = Assert.Throws<AssistRefusal>(
            () => Open().PlanDuplicateClass("ICS3U", 1, "Unit 2, Day 2"));

        Assert.Contains("remember_timetable", refusal.Message);
    }

    [Fact]
    public void ALessonStillSittingWhereTheCopyWouldGoIsNeverWrittenOver()
    {
        // ApplyInsertClasses SKIPS a rename whose destination already exists
        // rather than overwriting it — right in itself, but it leaves the page
        // the copy was meant to become holding a real class. The plan may be
        // minutes old and Obsidian is open in the other window, so this is
        // reachable rather than theoretical, and writing the copy there would
        // destroy a lesson.
        FourClasses();
        var workspace = Open();
        var plan = workspace.PlanDuplicateClass("ICS3U", 1, "Unit 2, Day 1");

        // Between the plan and the apply, the teacher makes Unit 2, Day 3 —
        // so the rename that was to vacate Unit 2, Day 2 cannot happen.
        Lesson("Unit 2, Day 3", "2026-09-16", "A lesson written in Obsidian just now.\n");

        var refusal = Assert.Throws<AssistRefusal>(() => workspace.ApplyDuplicateClass(plan));

        Assert.Equal(
            ClassChangeWording.ThePlaceForTheCopyIsStillTaken("Unit 2, Day 2", workspace.ConversationBackupPath),
            refusal.Message);
        Assert.Contains("Body of Unit 2, Day 2.", File.ReadAllText(ClassPath("Unit 2, Day 2")));
        Assert.Contains("written in Obsidian just now", File.ReadAllText(ClassPath("Unit 2, Day 3")));
        // And nothing half-recorded is left open to swallow the next change.
        Assert.Empty(_history.Entries);
    }

    // ---- What the teacher agrees to, and what they are told afterwards -----

    [Fact]
    public void ThePlanNamesThePageTheTitleTheDateAndThatItStartsHidden()
    {
        FourClasses();

        string described = Open().PlanDuplicateClass("ICS3U", 1, "Unit 2, Day 2").Describe();

        Assert.Contains(
            ClassChangeWording.WouldBeCopiedTo("Unit 2, Day 2", "Unit 2, Day 3", new DateOnly(2026, 9, 16)),
            described);
        Assert.Contains(ClassChangeWording.TheCopyStartsHidden, described);
        // Duplicating the course's last class moves nothing, so the undo is
        // offered and the card must NOT warn (#346, duplication.undoRule).
        Assert.DoesNotContain("will not take this back afterwards", described);
    }

    [Fact]
    public void APlanThatMovesOtherClassesWarnsTheUndoWillNotHelp()
    {
        // #346 (the mac's #185): exactly the condition that withholds the undo.
        FourClasses();
        var plan = Open().PlanDuplicateClass("ICS3U", 1, "Unit 1, Day 1");
        Assert.True(plan.MovesOtherClasses);
        // Round 34 number 2 (#949 E3d): the sentence that it cannot be taken back is dropped, for a class and a meeting.
        Assert.DoesNotContain("will not take this back afterwards", plan.Describe());
        Assert.DoesNotContain("will not take this back afterwards", plan.Describe(ClassNoun.Meeting));
    }

    [Fact]
    public void ThePlanSaysHowManyClassesMoveEvenWhenNothingIsRenamed()
    {
        // The half the mac's plan is silent about: duplicating the last day of
        // a unit renames nothing and re-dates every later unit, so a teacher
        // reading "renames: none" would agree to a plan much smaller than what
        // runs.
        FourClasses();

        var plan = Open().PlanDuplicateClass("ICS3U", 1, "Unit 1, Day 2");
        string described = plan.Describe();

        Assert.Empty(plan.Insertion.Renames);
        Assert.Equal(2, plan.OtherClassesMoving);
        Assert.Contains(ClassChangeWording.OtherClassesWouldMove(2, renaming: 0), described);
    }

    [Fact]
    public void ThePlanSaysTheLinksAreFollowedWhenPagesAreRenamed()
    {
        FourClasses();

        var plan = Open().PlanDuplicateClass("ICS3U", 1, "Unit 2, Day 1");

        Assert.NotEmpty(plan.Insertion.Renames);
        Assert.Contains(
            ClassChangeWording.OtherClassesWouldMove(plan.OtherClassesMoving, plan.Insertion.Renames.Count),
            plan.Describe());
    }

    [Fact]
    public void TheReplySaysWhatWasCopiedWhereAndThatNobodyCanSeeItYet()
    {
        FourClasses();
        var workspace = Open();

        var result = workspace.ApplyDuplicateClass(
            workspace.PlanDuplicateClass("ICS3U", 1, "Unit 2, Day 2"));

        Assert.StartsWith(
            ClassChangeWording.CopiedTo("Unit 2, Day 2", "Unit 2, Day 3", new DateOnly(2026, 9, 16)),
            result.Message);
    }

    /// <summary>
    /// Ruling 222.16: a copy that room was made for is said once to be hidden.
    /// The words are the ruling's own. Make Room's own answer keeps its
    /// sentence (<c>InsertClassesTests.MakingRoomSaysANewPageIsHiddenUntilYouPublishIt</c>).
    /// </summary>
    [Fact]
    public void ACopyThatMadeRoomSaysItIsHiddenOnce()
    {
        FourClasses();
        var workspace = Open();

        string answered = workspace.ApplyDuplicateClass(
            workspace.PlanDuplicateClass("ICS3U", 1, "Unit 2, Day 1")).Message;

        Assert.StartsWith(
            "“Unit 2, Day 1” was copied to “Unit 2, Day 2”, dated 2026-09-14. It is hidden, so nothing changed on the site " +
            "— write it, then publish when it is ready.\n\nMade room for 1 class at Unit 2, Day 2. Renamed ",
            answered, StringComparison.Ordinal);
        Assert.Contains(". " + AssistWording.LookTheSectionOverBeforePublishing, answered, StringComparison.Ordinal);
        Assert.Equal(2, answered.Split("hidden").Length);
    }

    // ---- Through the tool the card actually calls --------------------------

    [Fact]
    public void TheFixedPhrasingFillsTheArgumentAndBothHalvesOfTheToolTakeIt()
    {
        // The defect in one line: the card sets `duplicate`, and before this
        // the binder dropped it because neither half declared it.
        var matched = AssistCardCommand.Matching("Duplicate Unit 3, Day 2 as my next class.");

        Assert.NotNull(matched);
        Assert.Equal("add_next_class", matched.ToolName);
        Assert.Equal("Unit 3, Day 2", matched.Arguments["duplicate"]);

        foreach (string tool in new[] { "AddNextClass", "PlanAddNextClass" })
            Assert.Contains(typeof(Plantoir.Mcp.PlantoirTools).GetMethod(tool)!.GetParameters(),
                            p => p.Name == "duplicate");
    }

    [Fact]
    public void ThePlanTwinProposesTheCopyRatherThanAnOrdinaryNextClass()
    {
        // Plan mode is ON unless a teacher turned it off, so the card's
        // arguments reach the TWIN first. A twin that could not see
        // `duplicate` would propose "Unit 2, Day 3, a blank page" and the
        // teacher would press Go on something other than what runs.
        FourClasses();

        var proposed = new Plantoir.Mcp.PlantoirTools(Open())
            .PlanAddNextClass("ICS3U", 1, duplicate: "Unit 2, Day 2");

        Assert.Equal(true, proposed.Meta?[AssistToolAnswer.IsPlanKey]?.GetValue<bool>());
        Assert.Contains(
            ClassChangeWording.WouldBeCopiedTo("Unit 2, Day 2", "Unit 2, Day 3", new DateOnly(2026, 9, 16)),
            proposed.Summary());
        // Nothing was written.
        Assert.False(File.Exists(ClassPath("Unit 2, Day 3")));
    }

    [Fact]
    public void TheToolMakesTheCopyAndSaysSoInOneLine()
    {
        FourClasses();

        var answer = new Plantoir.Mcp.PlantoirTools(Open())
            .AddNextClass("ICS3U", 1, duplicate: "Unit 2, Day 2");

        Assert.Equal(ClassChangeWording.Duplicated("Unit 2, Day 2", "Unit 2, Day 3"), answer.Summary());
        Assert.Contains("Body of Unit 2, Day 2.", File.ReadAllText(ClassPath("Unit 2, Day 3")));
    }

    [Fact]
    public void ARefusalFromTheTwinIsAnAnswerAndIsNeverOfferedForApproval()
    {
        FourClasses();

        var refused = new Plantoir.Mcp.PlantoirTools(Open())
            .PlanAddNextClass("ICS3U", 1, duplicate: "Unit 9, Day 9");

        Assert.Null(refused.Meta?[AssistToolAnswer.IsPlanKey]);
        Assert.Contains("No page in ICS3U Section 1 is called", refused.Summary());
    }

    [Fact]
    public void WithoutTheArgumentTheToolStillAddsAnOrdinaryBlankNextClass()
    {
        // The branch must not swallow the tool's original job.
        FourClasses();

        new Plantoir.Mcp.PlantoirTools(Open()).AddNextClass("ICS3U", 1);

        string created = File.ReadAllText(ClassPath("Unit 2, Day 3"));
        Assert.Contains("## Agenda", created);
        Assert.DoesNotContain("Body of Unit 2, Day 2.", created);
    }
}
