using Plantoir.Core.Assist;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// The operations an assistant is allowed to ask for. These are the tests that
/// stand in for the safety argument: a plan that reads honestly, a refusal
/// that never guesses, and a write that cannot happen without a backup.
/// </summary>
public class AssistWorkspaceTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("plantoir-assist").FullName;
    private readonly FakeLauncher _launcher = new();

    public AssistWorkspaceTests()
    {
        File.WriteAllText(Path.Combine(_folder, "preview.ps1"), "# marker");
        File.WriteAllText(Path.Combine(_folder, "deploy.ps1"), "# marker");
        AddCourse("ICS3U", "Introduction to Computer Science", 1, 2);
    }

    public void Dispose()
    {
        try { Directory.Delete(_folder, recursive: true); } catch { }
        GC.SuppressFinalize(this);
    }

    private AssistWorkspace Open() => new(_folder, _launcher);

    // ---- Refusals name what exists --------------------------------------

    [Fact]
    public void AnUnknownFolderIsRefusedWithTheReasonAndTheFix()
    {
        string empty = Directory.CreateTempSubdirectory("plantoir-empty").FullName;
        var refusal = Assert.Throws<AssistRefusal>(() => new AssistWorkspace(empty, _launcher));
        Assert.Contains("isn’t a Plantoir working folder", refusal.Message);
        Directory.Delete(empty, recursive: true);
    }

    [Fact]
    public void AnInventedCourseCodeIsRefusedAndTheRealOnesAreNamed()
    {
        // The measured failure this defends against: asked to "clean up my
        // course", the small model proposed backing up MCV4U — a code it made
        // up, for a request naming no course at all.
        var refusal = Assert.Throws<AssistRefusal>(() => Open().Course("MCV4U"));
        Assert.Equal("There is no course called “MCV4U” in this working folder. The only course here is ICS3U.",
            refusal.Message);
    }

    [Fact]
    public void ACourseCodeIsMatchedWhateverTheCasing()
    {
        Assert.Equal("ICS3U", Open().Course("ics3u").Code);
    }

    [Fact]
    public void AnUnknownSectionIsRefusedAndTheRealOnesAreNamed()
    {
        var workspace = Open();
        var refusal = Assert.Throws<AssistRefusal>(() => workspace.Section(workspace.Course("ICS3U"), 9));
        Assert.Equal("There’s no section 9 in ICS3U. ICS3U has sections 1 and 2.", refusal.Message);
    }

    [Fact]
    public void ATitleMatchingTwoPagesIsRefusedRatherThanPicked()
    {
        // Publishing the wrong page is the failure the whole design exists to
        // avoid, so an ambiguous title is never resolved by choosing.
        Page("ICS3U", "Concepts/Review.md", draftSection1: true);
        Page("ICS3U", "Exercises/Review.md", draftSection1: true);

        var workspace = Open();
        var refusal = Assert.Throws<AssistRefusal>(
            () => workspace.Page(workspace.Course("ICS3U"), 1, "Review"));
        Assert.Contains("has 2 pages called “Review”", refusal.Message);
        Assert.Contains("Say which one you mean.", refusal.Message);
    }

    // ---- The plan --------------------------------------------------------

    [Fact]
    public void ThePlanPicksTheRightKeyForSharedAndSectionLocalPages()
    {
        // The single most error-prone thing in the whole feature, and the one
        // no model should ever be asked to decide.
        Page("ICS3U", "Concepts/Ohm's Law.md", draftSection1: true);
        Page("ICS3U", "section1/All Classes/Unit 2, Day 3.md", draft: true,
             body: "Concept: [[Ohm's Law]]");

        var plan = Open().PlanPublish("ICS3U", 1, new[] { "Unit 2, Day 3" });

        Assert.Equal("publish", Assert.Single(plan.Named).FrontmatterKey);
        Assert.Equal("publishForSection1", Assert.Single(plan.Linked).FrontmatterKey);
    }

    [Fact]
    public void ThePlanReadsAsASentenceATeacherCanCheck()
    {
        Page("ICS3U", "Concepts/Ohm's Law.md", draftSection1: true);
        Page("ICS3U", "section1/All Classes/Unit 2, Day 3.md", draft: true,
             body: "Concept: [[Ohm's Law]]");

        var plan = Open().PlanPublish("ICS3U", 1, new[] { "Unit 2, Day 3" });

        // Every changing page names its display title and transition.
        Assert.Equal(
            "ICS3U Section 1: publishing.\n\n" +
            "2 pages would change:\n" +
            "“Unit 2, Day 3” will be published.\n" +
            "“Ohm's Law” will be published.",
            plan.Describe());
    }

    [Fact]
    public void APlanThatWouldChangeNothingSaysSoAndCountsTheLinksItFollowed()
    {
        Page("ICS3U", "Concepts/Ohm's Law.md", draftSection1: false);
        Page("ICS3U", "section1/All Classes/Unit 2, Day 3.md", draft: false,
             body: "Concept: [[Ohm's Law]]");

        var plan = Open().PlanPublish("ICS3U", 1, new[] { "Unit 2, Day 3" });

        Assert.True(plan.ChangesNothing);
        Assert.Contains("No page would change.", plan.Describe());
        Assert.Contains("2 pages are already published.", plan.Describe());
    }

    [Fact]
    public void TheLinkCountAndTheChangeCountAreNeverTheSamePhrase()
    {
        Page("ICS3U", "Concepts/Ohm's Law.md", draftSection1: true);
        Page("ICS3U", "Exercises/Ohm's Law Practice.md", draftSection1: false);
        Page("ICS3U", "section1/All Classes/Unit 4, Day 5.md", draft: false,
             body: "[[Ohm's Law]] and [[Ohm's Law Practice]]");

        string description = Open()
            .PlanPublish("ICS3U", 1, new[] { "Unit 4, Day 5" }).Describe();

        Assert.Contains("1 page would change:\n“Ohm's Law” will be published.", description);
        Assert.Contains("2 pages are already published.", description);
    }

    [Fact]
    public void AnUnresolvableLinkIsReportedRatherThanDroppedQuietly()
    {
        Page("ICS3U", "section1/All Classes/Unit 2, Day 3.md", draft: true,
             body: "Concept: [[A Page That Does Not Exist]]");

        var plan = Open().PlanPublish("ICS3U", 1, new[] { "Unit 2, Day 3" });

        Assert.Equal("“A Page That Does Not Exist” doesn’t match any page in this section.",
            Assert.Single(plan.Problems));
        Assert.Contains("1 page would change:\n“Unit 2, Day 3” will be published.", plan.Describe());
    }

    [Fact]
    public void HidingIsPlannedWithTheOppositePolarity()
    {
        Page("ICS3U", "section1/All Classes/Unit 2, Day 3.md", draft: false);
        var plan = Open().PlanPublish("ICS3U", 1, new[] { "Unit 2, Day 3" }, draft: true);
        Assert.StartsWith("ICS3U Section 1: hiding.", plan.Describe());
        Assert.Contains("“Unit 2, Day 3” will be hidden.", plan.Describe());
        Assert.True(Assert.Single(plan.Named).WillChange);
    }

    // ---- What the single-page surface could not express -------------------

    [Fact]
    public void SeveralPagesArePlannedAsOneChange()
    {
        // 25 classes used to mean 25 calls and 25 deploys.
        for (int day = 2; day <= 5; day++)
            Page("ICS3U", $"section1/All Classes/Unit 1, Day {day}.md", draft: false);

        var plan = Open().PlanPublish("ICS3U", 1,
            new[] { "Unit 1, Day 2", "Unit 1, Day 3", "Unit 1, Day 4", "Unit 1, Day 5" },
            draft: true);

        Assert.Equal(4, plan.Named.Count());
        Assert.StartsWith("ICS3U Section 1: hiding.\n\n4 pages would change:", plan.Describe());
    }


    [Fact]
    public void ACourseLevelPageCanBeNamedDirectly()
    {
        // The Safety Contract case: a page linked from a class that must stay
        // up AND one that must come down. Naming it directly is the only way
        // to express "leave this one alone" — with class-page-only tools the
        // constraint was unsatisfiable.
        Page("ICS3U", "Setup/Safety Contract.md", draftSection1: true);

        var plan = Open().PlanPublish("ICS3U", 1, new[] { "Safety Contract" });

        var page = Assert.Single(plan.Named);
        Assert.Equal("publishForSection1", page.FrontmatterKey);
        Assert.True(page.WillChange);
    }

    [Fact]
    public void APageReachedFromTwoClassesIsCountedOnce()
    {
        Page("ICS3U", "Setup/Safety Contract.md", draftSection1: false);
        Page("ICS3U", "section1/All Classes/Unit 1, Day 2.md", draft: false, body: "[[Safety Contract]]");
        Page("ICS3U", "section1/All Classes/Unit 1, Day 3.md", draft: false, body: "[[Safety Contract]]");

        var plan = Open().PlanPublish("ICS3U", 1,
            new[] { "Unit 1, Day 2", "Unit 1, Day 3" }, draft: true);

        Assert.Single(plan.Linked);
        Assert.Equal(3, plan.Pages.Count);
    }

    // ---- "Oops" ------------------------------------------------------------

    [Fact]
    public async Task TheWrongClassPublishedInAHurryCanBeTakenBack()
    {
        var history = new UndoHistory();
        var workspace = new AssistWorkspace(_folder, _launcher, undo: history);
        Page("ICS3U", "section1/All Classes/Unit 1, Day 2.md", draft: true, body: "[[Ohm's Law]]");
        Page("ICS3U", "Concepts/Ohm's Law.md", draftSection1: true);
        string page = Path.Combine(_folder, "courses", "ICS3U", "section1", "All Classes", "Unit 1, Day 2.md");
        string concept = Path.Combine(_folder, "courses", "ICS3U", "Concepts", "Ohm's Law.md");

        await workspace.Apply(workspace.PlanPublish("ICS3U", 1, new[] { "Unit 1, Day 2" },
            publishes: false));
        Assert.Contains("publish: true", File.ReadAllText(page));
        Assert.Contains("publishForSection1: true", File.ReadAllText(concept));

        var result = history.Undo();

        Assert.True(result.Succeeded);
        Assert.Empty(result.Skipped);
        Assert.Contains("publish: false", File.ReadAllText(page));
        Assert.Contains("publishForSection1: false", File.ReadAllText(concept));
        // PAST TENSE. This clause is read back inside AssistWording.Undid —
        // "Earlier, you {change}." — so a gerund makes a broken sentence.
        Assert.Contains("published “Unit 1, Day 2”", result.Description);
        Assert.StartsWith("Earlier, you published “Unit 1, Day 2”",
                          AssistWording.Undid(result.Description));
    }

    [Fact]
    public async Task UndoingRefusesToOverwriteWorkSomebodyElseDidSince()
    {
        // The teacher edited the page in Obsidian after publishing. Our copy
        // of "before" is stale, and writing it back would throw their work
        // away — so that file is named and left alone.
        var history = new UndoHistory();
        var workspace = new AssistWorkspace(_folder, _launcher, undo: history);
        Page("ICS3U", "section1/All Classes/Unit 1, Day 2.md", draft: true);
        string page = Path.Combine(_folder, "courses", "ICS3U", "section1", "All Classes", "Unit 1, Day 2.md");

        await workspace.Apply(workspace.PlanPublish("ICS3U", 1, new[] { "Unit 1, Day 2" },
            publishes: false));
        File.AppendAllText(page, "\nA sentence the teacher typed afterwards.\n");

        var result = history.Undo();

        Assert.Empty(result.Restored);
        Assert.Single(result.Skipped);
        Assert.Contains("A sentence the teacher typed afterwards.", File.ReadAllText(page));
        // Still on the list, so it can be retried.
        Assert.Single(history.Entries);
    }

    [Fact]
    public async Task UndoStepsBackThroughSeveralChanges()
    {
        var history = new UndoHistory();
        var workspace = new AssistWorkspace(_folder, _launcher, undo: history);
        Page("ICS3U", "section1/All Classes/Unit 1, Day 1.md", draft: true);
        Page("ICS3U", "section1/All Classes/Unit 1, Day 2.md", draft: true);

        await workspace.Apply(workspace.PlanPublish("ICS3U", 1, new[] { "Unit 1, Day 1" },
            publishes: false));
        await workspace.Apply(workspace.PlanPublish("ICS3U", 1, new[] { "Unit 1, Day 2" },
            publishes: false));
        Assert.Equal(2, history.Entries.Count);

        history.Undo();
        Assert.Contains("publish: false", File.ReadAllText(Path.Combine(
            _folder, "courses", "ICS3U", "section1", "All Classes", "Unit 1, Day 2.md")));
        Assert.Contains("publish: true", File.ReadAllText(Path.Combine(
            _folder, "courses", "ICS3U", "section1", "All Classes", "Unit 1, Day 1.md")));

        history.Undo();
        Assert.Contains("publish: false", File.ReadAllText(Path.Combine(
            _folder, "courses", "ICS3U", "section1", "All Classes", "Unit 1, Day 1.md")));
        Assert.Empty(history.Entries);
    }

    [Fact]
    public void UndoingWithNothingToUndoSaysSoPlainly()
    {
        var history = new UndoHistory();
        var result = history.Undo();
        Assert.False(result.Succeeded);
        Assert.Equal("This conversation hasn’t changed anything yet.", result.Description);
    }

    [Fact]
    public async Task AnOperationThatChangedNothingIsNotRememberedAsUndoable()
    {
        // Otherwise "undo" would burn a step doing nothing, and the teacher
        // would have to ask twice to reach the change they meant.
        var history = new UndoHistory();
        var workspace = new AssistWorkspace(_folder, _launcher, undo: history);
        Page("ICS3U", "section1/All Classes/Unit 1, Day 2.md", draft: false);

        await workspace.Apply(workspace.PlanPublish("ICS3U", 1, new[] { "Unit 1, Day 2" },
            publishes: false));

        Assert.Empty(history.Entries);
    }

    // ---- Hiding: safe, not a mirror ----------------------------------------

    [Fact]
    public void HidingLeavesAPageAnotherVisibleClassStillUses()
    {
        // The Safety Contract case. Publishing leaves no record of who
        // published what, so hiding cannot be a true inverse — but it can
        // refuse to take down anything still in use, which is the half that
        // matters.
        Page("ICS3U", "section1/All Classes/Unit 1, Day 1.md", draft: false,
             body: "Setup: [[Safety Contract]]");
        Page("ICS3U", "section1/All Classes/Unit 1, Day 2.md", draft: false,
             body: "Also: [[Safety Contract]] and [[Just Mine]]");
        Page("ICS3U", "Setup/Safety Contract.md", draftSection1: false);
        Page("ICS3U", "Concepts/Just Mine.md", draftSection1: false);

        var plan = Open().PlanPublish("ICS3U", 1, new[] { "Unit 1, Day 2" },
            draft: true);

        Assert.DoesNotContain(plan.Pages, p => p.Title == "Safety Contract");
        Assert.Contains(plan.Pages, p => p.Title == "Just Mine");
        var kept = Assert.Single(plan.Kept);
        Assert.Equal("Safety Contract", kept.Page.Title);
        Assert.Equal("“Unit 1, Day 1” still links to it.", kept.Reason);
        Assert.Empty(plan.Dangling);
    }

    [Fact]
    public void APageOnlyHiddenClassesUseComesDown()
    {
        // The other side of the same rule: nothing visible reaches it, so
        // there is nothing to break.
        Page("ICS3U", "section1/All Classes/Unit 1, Day 1.md", draft: true,
             body: "Setup: [[Shared Only With Hidden]]");
        Page("ICS3U", "section1/All Classes/Unit 1, Day 2.md", draft: false,
             body: "Also: [[Shared Only With Hidden]]");
        Page("ICS3U", "Setup/Shared Only With Hidden.md", draftSection1: false);

        var plan = Open().PlanPublish("ICS3U", 1, new[] { "Unit 1, Day 2" },
            draft: true);

        Assert.Contains(plan.Pages, p => p.Title == "Shared Only With Hidden");
    }

    [Fact]
    public void HidingSeveralClassesAtOnceDoesNotCountThemAsStillUsingAPage()
    {
        // Both classes are on their way out, so the page they share comes
        // down with them.
        Page("ICS3U", "section1/All Classes/Unit 1, Day 1.md", draft: false, body: "[[Shared]]");
        Page("ICS3U", "section1/All Classes/Unit 1, Day 2.md", draft: false, body: "[[Shared]]");
        Page("ICS3U", "Concepts/Shared.md", draftSection1: false);

        var plan = Open().PlanPublish("ICS3U", 1,
            new[] { "Unit 1, Day 1", "Unit 1, Day 2" }, draft: true);

        Assert.Contains(plan.Pages, p => p.Title == "Shared");
    }

    [Fact]
    public void CurriculumIsNeverHidden()
    {
        Page("ICS3U", "section1/All Classes/Unit 1, Day 2.md", draft: false,
             body: "Expectation: [[B2.1]]");
        Page("ICS3U", "Ontario Curriculum/B2.1.md", draftSection1: false);

        var plan = Open().PlanPublish("ICS3U", 1, new[] { "Unit 1, Day 2" },
            draft: true);

        Assert.DoesNotContain(plan.Pages, p => p.Title == "B2.1");
        Assert.Contains(plan.Problems, p => p.Contains("the curriculum"));
    }

    // ---- Two hops out ------------------------------------------------------

    [Fact]
    public void PublishingFollowsASecondHopSoNoVisiblePagePointsAtAHiddenOne()
    {
        // A class links to a concept; the concept links to the expectations
        // behind it. One hop leaves a visible page pointing at a hidden one.
        Page("ICS3U", "section1/All Classes/Unit 2, Day 3.md", draft: true, body: "Concept: [[Recursion]]");
        Page("ICS3U", "Concepts/Recursion.md", draftSection1: true, body: "See [[E2.6]] and [[E2.2]].");
        Page("ICS3U", "Curriculum/E2.6.md", draftSection1: true);
        Page("ICS3U", "Curriculum/E2.2.md", draftSection1: true);

        var plan = Open().PlanPublish("ICS3U", 1, new[] { "Unit 2, Day 3" });

        Assert.Contains(plan.Pages, p => p.Title == "E2.6" && !p.Draft);
        Assert.Contains(plan.Pages, p => p.Title == "E2.2" && !p.Draft);
        Assert.Empty(plan.Dangling);
    }

    [Fact]
    public void ASecondHopPageAlreadyPublishedKeepsItsStateAndItsDate()
    {
        // It belongs to whatever published it. Left entirely alone.
        Page("ICS3U", "section1/All Classes/Unit 2, Day 3.md", draft: true, body: "Concept: [[Recursion]]");
        Page("ICS3U", "Concepts/Recursion.md", draftSection1: true, body: "See [[E2.6]].");
        Write("ICS3U", "Curriculum/E2.6.md",
              "draftSection1: false\ncreatedSection1: 2026-01-05T07:00:00.000-0400");
        Page("ICS3U", "section1/All Classes/Unit 2, Day 3.md", draft: true, body: "Concept: [[Recursion]]");

        var plan = Open().PlanPublish("ICS3U", 1, new[] { "Unit 2, Day 3" });

        Assert.DoesNotContain(plan.Pages, p => p.Title == "E2.6");
        Assert.DoesNotContain(plan.InheritedDates, d => d.Title == "E2.6");
    }

    [Fact]
    public void ASecondHopPageTakesTheDateOfTheClassThatBroughtItIn()
    {
        Write("ICS3U", "section1/All Classes/Unit 2, Day 3.md",
              "draft: true\ncreated: 2026-10-05T07:00:00.000-0400", "Concept: [[Recursion]]");
        Page("ICS3U", "Concepts/Recursion.md", draftSection1: true, body: "See [[E2.6]].");
        Page("ICS3U", "Curriculum/E2.6.md", draftSection1: true);

        var plan = Open().PlanPublish("ICS3U", 1, new[] { "Unit 2, Day 3" });

        Assert.Equal(new DateOnly(2026, 10, 5),
            Assert.Single(plan.InheritedDates, d => d.Title == "E2.6").New);
    }

    [Fact]
    public void HidingNeverFollowsASecondHop()
    {
        // Each extra hop can swallow a page a still-published class needs, and
        // the further out it goes the less a teacher can see it happening.
        Page("ICS3U", "section1/All Classes/Unit 2, Day 3.md", draft: false, body: "Concept: [[Recursion]]");
        Page("ICS3U", "Concepts/Recursion.md", draftSection1: false, body: "See [[E2.6]].");
        Page("ICS3U", "Curriculum/E2.6.md", draftSection1: false);

        var plan = Open().PlanPublish("ICS3U", 1, new[] { "Unit 2, Day 3" },
            draft: true);

        Assert.Contains(plan.Pages, p => p.Title == "Recursion");
        Assert.DoesNotContain(plan.Pages, p => p.Title == "E2.6");
    }

    [Fact]
    public void PublishingAClassNeverDragsAnotherClassLive()
    {
        // "Publish tomorrow's class" must not put next week's lesson in front
        // of students because something mentioned it.
        Page("ICS3U", "section1/All Classes/Unit 2, Day 3.md", draft: true,
             body: "Recap of [[Unit 2, Day 1]], concept [[Recursion]]");
        Page("ICS3U", "section1/All Classes/Unit 2, Day 1.md", draft: true);
        Page("ICS3U", "Concepts/Recursion.md", draftSection1: true, body: "See [[Unit 2, Day 9]].");
        Page("ICS3U", "section1/All Classes/Unit 2, Day 9.md", draft: true);

        var plan = Open().PlanPublish("ICS3U", 1, new[] { "Unit 2, Day 3" });

        Assert.DoesNotContain(plan.Pages, p => p.Title == "Unit 2, Day 1");   // one hop
        Assert.DoesNotContain(plan.Pages, p => p.Title == "Unit 2, Day 9");   // two hops
        Assert.Contains(plan.Pages, p => p.Title == "Recursion");

        // Not published, but not hidden either: the dead links are reported so
        // the teacher can publish those classes deliberately if they meant to.
        Assert.Contains(plan.Dangling, d => d.To.EndsWith("Unit 2, Day 1.md", StringComparison.Ordinal));
        Assert.Contains(plan.Dangling, d => d.To.EndsWith("Unit 2, Day 9.md", StringComparison.Ordinal));
    }

    private void Write(string course, string relative, string frontmatter, string body = "Body.")
    {
        string full = Path.Combine(_folder, "courses", course,
            relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, $"---\n{frontmatter}\n---\n{body}\n");
    }

    // ---- Publishing the day's class, end to end ---------------------------

    /// <summary>A section index shaped like the example content's.</summary>
    private void Index(string course, int section, string showing, string created)
    {
        string body = showing.Length == 0
            ? "# Most Recent Class\n\n![[Key Links]]\n"
            : $"# Most Recent Class\n![[{showing}]]\n\n![[Key Links]]\n";
        string full = Path.Combine(_folder, "courses", course, $"section{section}", "index.md");
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full,
            $"---\ntitle: Section {section}\ncreated: {created}T07:00:00.000-0400\ndraft: false\n---\n{body}");
    }

    private void DatedClass(string course, string title, string date, bool draft, string body = "Body.") =>
        File.WriteAllText(EnsurePath(course, $"section1/All Classes/{title}.md"),
            $"---\npublish: {(draft ? "false" : "true")}\ncreated: {date}T07:00:00.000-0400\n---\n{body}\n");

    private string EnsurePath(string course, string relative)
    {
        string full = Path.Combine(_folder, "courses", course,
            relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        return full;
    }

    [Fact]
    public void APageUsedByTwoClassesKeepsTheDateOfTheOneThatIntroducedIt()
    {
        // The teacher's case: Unit 2, Day 3 uses a concept first; Unit 2,
        // Day 4 uses it again. It keeps Day 3's date, whichever is published.
        DatedClass("ICS3U", "Unit 2, Day 3", "2026-10-05", draft: true, body: "[[Recursion]]");
        DatedClass("ICS3U", "Unit 2, Day 4", "2026-10-06", draft: true, body: "Again: [[Recursion]]");
        Page("ICS3U", "Concepts/Recursion.md", draftSection1: true);
        Index("ICS3U", 1, "", "2026-10-01");
        var workspace = Open();

        // Publishing the FIRST class dates it to that class.
        var first = workspace.PlanPublish("ICS3U", 1, new[] { "Unit 2, Day 3" });
        Assert.Equal(new DateOnly(2026, 10, 5), Assert.Single(first.InheritedDates).New);

        // Publishing the SECOND leaves it on the first class's date.
        var second = workspace.PlanPublish("ICS3U", 1, new[] { "Unit 2, Day 4" });
        Assert.Equal(new DateOnly(2026, 10, 5), Assert.Single(second.InheritedDates).New);
    }

    [Fact]
    public async Task PublishingTheSecondClassLeavesTheSharedPagesDateAlone()
    {
        // End to end, in the order a teacher would do it: publish Day 3, then
        // Day 4, and check the concept never moved off Day 3's date.
        DatedClass("ICS3U", "Unit 2, Day 3", "2026-10-05", draft: true, body: "[[Recursion]]");
        DatedClass("ICS3U", "Unit 2, Day 4", "2026-10-06", draft: true, body: "Again: [[Recursion]]");
        Page("ICS3U", "Concepts/Recursion.md", draftSection1: true);
        Index("ICS3U", 1, "", "2026-10-01");
        var workspace = Open();

        await workspace.Apply(workspace.PlanPublish("ICS3U", 1, new[] { "Unit 2, Day 3" },
            publishes: false));
        await workspace.Apply(workspace.PlanPublish("ICS3U", 1, new[] { "Unit 2, Day 4" },
            publishes: false));

        string concept = File.ReadAllText(
            Path.Combine(_folder, "courses", "ICS3U", "Concepts", "Recursion.md"));
        Assert.Contains("createdSection1: 2026-10-05", concept);   // Day 3's date, not Day 4's
        Assert.Contains("publishForSection1: true", concept);
    }

    [Fact]
    public void ASharedPageThatWasNeverDatedIsStillGivenTheIntroducingClassesDate()
    {
        // The case the old rule got wrong: skipping anything more than one
        // class links to left a never-dated page on whatever it happened to
        // have. Publishing either class now dates it from Day 3.
        DatedClass("ICS3U", "Unit 2, Day 3", "2026-10-05", draft: true, body: "[[Recursion]]");
        DatedClass("ICS3U", "Unit 2, Day 4", "2026-10-06", draft: true, body: "Again: [[Recursion]]");
        Page("ICS3U", "Concepts/Recursion.md", draftSection1: true);   // no date at all
        Index("ICS3U", 1, "", "2026-10-01");

        var plan = Open().PlanPublish("ICS3U", 1, new[] { "Unit 2, Day 4" });

        var dated = Assert.Single(plan.InheritedDates);
        Assert.Equal("Recursion", dated.Title);
        Assert.Null(dated.Current);
        Assert.Equal(new DateOnly(2026, 10, 5), dated.New);
    }

    [Fact]
    public void PublishingTheDaysClassMovesTheFrontPageAndTheDatesWithIt()
    {
        // The whole of "publish tomorrow's class", in one plan.
        DatedClass("ICS3U", "Unit 1, Day 1", "2026-09-08", draft: false, body: "[[Shared Page]]");
        DatedClass("ICS3U", "Unit 1, Day 2", "2026-09-09", draft: true,
                   body: "Concept: [[Only Mine]] and [[Shared Page]]");
        Page("ICS3U", "Concepts/Only Mine.md", draftSection1: true);
        Page("ICS3U", "Concepts/Shared Page.md", draftSection1: true);
        Index("ICS3U", 1, "Unit 1, Day 1", "2026-09-08");

        var workspace = Open();
        var plan = workspace.PlanPublish("ICS3U", 1, new[] { "Unit 1, Day 2" });

        // Only Mine is used by this class alone, so it takes this class's date.
        Assert.Equal(new DateOnly(2026, 9, 9),
            Assert.Single(plan.InheritedDates, d => d.Title == "Only Mine").New);

        // Shared Page is used by Day 1 too, so it takes DAY 1's date — the
        // class that introduced it — not the one being published.
        Assert.Equal(new DateOnly(2026, 9, 8),
            Assert.Single(plan.InheritedDates, d => d.Title == "Shared Page").New);

        // …and it is published either way.
        Assert.Contains(plan.Pages, p => p.Title == "Shared Page" && !p.Draft);

        Assert.Equal("Unit 1, Day 2", plan.Index!.ToClass);
        Assert.Equal(new DateOnly(2026, 9, 9), plan.Index.ToDate);
    }

    [Fact]
    public async Task ApplyingItRewritesTheIndexEmbedAndNothingElse()
    {
        DatedClass("ICS3U", "Unit 1, Day 1", "2026-09-08", draft: false);
        DatedClass("ICS3U", "Unit 1, Day 2", "2026-09-09", draft: true);
        Index("ICS3U", 1, "Unit 1, Day 1", "2026-09-08");

        var workspace = Open();
        await workspace.Apply(workspace.PlanPublish("ICS3U", 1, new[] { "Unit 1, Day 2" },
            publishes: false));

        string index = File.ReadAllText(Path.Combine(_folder, "courses", "ICS3U", "section1", "index.md"));
        Assert.Contains("# Most Recent Class\n![[Unit 1, Day 2]]", index);
        Assert.Contains("created: 2026-09-09T07:00:00.000-0400", index);
        Assert.Contains("![[Key Links]]", index);      // the rest of the body untouched
        Assert.Contains("title: Section 1", index);
        Assert.DoesNotContain("Unit 1, Day 1", index);
    }

    [Fact]
    public void PublishingAnOlderMissedClassDoesNotDragTheFrontPageBackwards()
    {
        // "Most Recent Class" is computed, not remembered — so catching up on
        // a class from last week leaves the front page where it belongs.
        DatedClass("ICS3U", "Unit 1, Day 1", "2026-09-08", draft: true);
        DatedClass("ICS3U", "Unit 1, Day 5", "2026-09-14", draft: false);
        Index("ICS3U", 1, "Unit 1, Day 5", "2026-09-14");

        var plan = Open().PlanPublish("ICS3U", 1, new[] { "Unit 1, Day 1" });

        Assert.Equal("Unit 1, Day 5", plan.Index!.ToClass);
        Assert.False(plan.Index.WillChange);
    }

    [Fact]
    public void HidingTheNewestClassFallsBackToThePreviousOne()
    {
        // The same computed rule, in the other direction, with no code for it.
        DatedClass("ICS3U", "Unit 1, Day 1", "2026-09-08", draft: false);
        DatedClass("ICS3U", "Unit 1, Day 2", "2026-09-09", draft: false);
        Index("ICS3U", 1, "Unit 1, Day 2", "2026-09-09");

        var plan = Open().PlanPublish("ICS3U", 1, new[] { "Unit 1, Day 2" },
            draft: true);

        Assert.Equal("Unit 1, Day 1", plan.Index!.ToClass);
        Assert.Equal(new DateOnly(2026, 9, 8), plan.Index.ToDate);
    }

    [Fact]
    public void AnIndexWithNoMostRecentClassHeadingIsReportedNotInvented()
    {
        DatedClass("ICS3U", "Unit 1, Day 2", "2026-09-09", draft: true);
        File.WriteAllText(EnsurePath("ICS3U", "section1/index.md"),
            "---\ntitle: Section 1\ncreated: 2026-09-08T07:00:00.000-0400\ndraft: false\n---\n");

        var plan = Open().PlanPublish("ICS3U", 1, new[] { "Unit 1, Day 2" });

        Assert.True(plan.Index!.HeadingMissing);
        Assert.False(plan.Index.WillChange);
        Assert.Contains("“Unit 1, Day 2” will be published.", plan.Describe());
    }

    [Fact]
    public void TheClassOnADayIsFoundByItsOwnDate()
    {
        DatedClass("ICS3U", "Unit 1, Day 1", "2026-09-08", draft: false);
        DatedClass("ICS3U", "Unit 1, Day 2", "2026-09-09", draft: true);
        var workspace = Open();

        string found = Assert.Single(workspace.ClassesOn(workspace.Course("ICS3U"), 1, new DateOnly(2026, 9, 9)));

        Assert.EndsWith("Unit 1, Day 2.md", found, StringComparison.Ordinal);
    }

    [Fact]
    public void ADayWithNoClassIsSaidInTheContractsWords()
    {
        DatedClass("ICS3U", "Unit 1, Day 1", "2026-09-08", draft: false);
        var workspace = Open();

        var refusal = Assert.Throws<AssistRefusal>(
            () => workspace.ClassesOn(workspace.Course("ICS3U"), 1, new DateOnly(2026, 12, 25)));

        Assert.Equal(AssistWording.NoClassOnThatDay("Friday", "2026-12-25", "ICS3U", 1), refusal.Message);
    }

    [Fact]
    public void TwoClassesOnOneDayAreBothFound()
    {
        DatedClass("ICS3U", "Unit 1, Day 1", "2026-09-08", draft: false);
        DatedClass("ICS3U", "Unit 1, Day 2", "2026-09-08", draft: true);
        var workspace = Open();

        var found = workspace.ClassesOn(workspace.Course("ICS3U"), 1, new DateOnly(2026, 9, 8));

        // Ruling 222.4: both, the published one included, in the section's order.
        Assert.Equal(new[] { "Unit 1, Day 1", "Unit 1, Day 2" }, found.Select(path => Path.GetFileNameWithoutExtension(path)));
    }

    // ---- The first publish, and cutting loose from last year --------------


    [Fact]
    public void RollingOverCutsTheSectionLooseButKeepsTheOldSitesDetails()
    {
        // The marker names a site with the year in it. Rolling over without
        // removing it would republish over last year's URL, which last year's
        // students may still be reading. Renamed rather than deleted: it holds
        // the site id, and there is no other way back to it.
        var workspace = Open();
        var course = workspace.Course("ICS3U");

        var release = workspace.ReleaseSite(course, 1);

        Assert.True(release.ReleasedAnything);
        Assert.False(release.SomethingIsStillPinned);
        Assert.False(File.Exists(Path.Combine(_folder, "courses", "ICS3U", ".netlify_sites", "section1.json")));
        string keptFull = Path.Combine(
            _folder, "courses", "ICS3U", ".netlify_sites",
            Path.GetFileName(Assert.Single(release.KeptFiles)));
        Assert.True(File.Exists(keptFull));
        Assert.Contains("ics3u-s1-2026-gordon", File.ReadAllText(keptFull));
    }

    [Fact]
    public void CuttingLooseASectionThatNeverHadASiteSaysNothingHappened()
    {
        File.Delete(Path.Combine(_folder, "courses", "ICS3U", ".netlify_sites", "section2.json"));
        var workspace = Open();
        var release = workspace.ReleaseSite(workspace.Course("ICS3U"), 2);
        Assert.False(release.ReleasedAnything);
        // And NOT "still pinned" — a section that was never published is a
        // different answer from one that could not be released, and the two
        // get opposite sentences.
        Assert.False(release.SomethingIsStillPinned);
    }

    // ---- A session locked to one course ----------------------------------

    [Fact]
    public void ALockedSessionCannotReachAnotherCourse()
    {
        // The request was about one course, so reaching another is never
        // right. A lock holds however the conversation wanders; an
        // instruction in a prompt does not.
        AddCourse("SNC1W", "Science", 1);
        var workspace = new AssistWorkspace(_folder, _launcher, lockedCourse: "ICS3U");

        var refusal = Assert.Throws<AssistRefusal>(() => workspace.Course("SNC1W"));

        Assert.Equal(AssistWording.AskedAboutAnotherCourse("ICS3U", "SNC1W"), refusal.Message);
    }

    [Fact]
    public void ALockedSessionNamesTheFoldersSpellingAndDoesNotSendATeacherToACourseThatIsNotHere()
    {
        AddCourse("SNC1W", "Science", 1);
        var workspace = new AssistWorkspace(_folder, _launcher, lockedCourse: "ICS3U");

        Assert.Equal(AssistWording.AskedAboutAnotherCourse("ICS3U", "SNC1W"),
                     Assert.Throws<AssistRefusal>(() => workspace.Course("snc1w")).Message);
        Assert.Equal(AssistWording.AskedAboutACourseThatIsNotHere("ICS3U", "ZZZ9Z"),
                     Assert.Throws<AssistRefusal>(() => workspace.Course(" ZZZ9Z\n")).Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void ACallNamingNoCourseSaysSoPlainly(string code)
    {
        var refusal = Assert.Throws<AssistRefusal>(() => Open().Course(code));
        Assert.Equal(AssistWording.NoCourseNamed, refusal.Message);
        var locked = new AssistWorkspace(_folder, _launcher, lockedCourse: "ICS3U");
        Assert.Equal(AssistWording.NoCourseNamed, Assert.Throws<AssistRefusal>(() => locked.Course(code)).Message);
    }

    [Fact]
    public void ALockedSessionDoesNotEvenListTheOtherCourses()
    {
        AddCourse("SNC1W", "Science", 1);
        var workspace = new AssistWorkspace(_folder, _launcher, lockedCourse: "ICS3U");
        Assert.Equal("ICS3U", Assert.Single(workspace.Courses()).Code);
    }

    [Fact]
    public void ALockedSessionStillWorksOnItsOwnCourse()
    {
        var workspace = new AssistWorkspace(_folder, _launcher, lockedCourse: "ics3u");
        Assert.Equal("ICS3U", workspace.Course("ICS3U").Code);
    }

    [Fact]
    public void LockingToACourseThatIsNotThereFailsAtStartupNotMidConversation()
    {
        var refusal = Assert.Throws<AssistRefusal>(
            () => new AssistWorkspace(_folder, _launcher, lockedCourse: "NOPE1"));
        Assert.Contains("There’s no course called “NOPE1”", refusal.Message);
    }

    // ---- Telling the app an assistant is at work --------------------------

    [Fact]
    public void ALeaseHeldByThisProcessIsNotAConflictWithItself()
    {
        // A process is never in its own way; counting our own lease would have
        // the app refuse its own publish.
        using var lease = WorkLease.Take(_folder, "ICS3U", WorkLease.Assisting);
        Assert.Empty(WorkLease.HeldBy(_folder, "ICS3U"));
    }

    [Fact]
    public void TheServerRefusesToBuildWhilePlantoirIsBuildingTheSameCourse()
    {
        // The other half of the protocol: the app writes what it is doing and
        // the server reads it. Both build into .merged_output/section<N>/,
        // which the build clears before writing.
        Page("ICS3U", "section1/All Classes/Unit 2, Day 3.md", draft: true);
        using var child = StartALongRunningChild();
        try
        {
            WriteWorkLease("ICS3U", WorkLease.Building, child.Id, child.ProcessName);
            var workspace = Open();
            var plan = workspace.PlanPublish("ICS3U", 1, new[] { "Unit 2, Day 3" });

            var refusal = Assert.ThrowsAsync<AssistRefusal>(() => workspace.Apply(plan)).Result;

            // An outside assistant (#436) is told the contract's sentence.
            Assert.Equal(AssistWording.CourseIsBeingBuilt("ICS3U"), refusal.Message);
            Assert.Empty(_launcher.Runs);                 // never got as far as a build
            Assert.Contains("publish: false",
                File.ReadAllText(Path.Combine(_folder, "courses", "ICS3U",
                    "section1", "All Classes", "Unit 2, Day 3.md")));   // and never edited

            // Plantoir's own window keeps its own sentence (director's ruling).
            var window = new AssistWorkspace(_folder, _launcher) { Surface = AssistSurface.LocalWindow };
            var inTheWindow = Assert.ThrowsAsync<AssistRefusal>(
                () => window.Apply(window.PlanPublish("ICS3U", 1, new[] { "Unit 2, Day 3" }))).Result;
            Assert.Contains("Plantoir is building ICS3U right now", inTheWindow.Message);
            Assert.Contains("Reading and planning are fine meanwhile.", inTheWindow.Message);
        }
        finally { try { child.Kill(entireProcessTree: true); } catch { } }
    }

    [Fact]
    public void AnOpenPreviewNeverStopsTheAssistantFromWorking()
    {
        // The whole point of a separate window: the teacher watches the preview
        // of the section while asking for the next change to it. A preview
        // lease is held for as long as the SERVER runs, so treating it as a
        // conflict meant a teacher had to close the very thing they were using
        // to judge the assistant's work. Only an in-flight BUILD is exclusive.
        Page("ICS3U", "section1/All Classes/Unit 2, Day 3.md", draft: true);
        using var child = StartALongRunningChild();
        try
        {
            WriteWorkLease("ICS3U", WorkLease.Previewing, child.Id, child.ProcessName);
            var workspace = Open();
            var plan = workspace.PlanPublish("ICS3U", 1, new[] { "Unit 2, Day 3" });

            var result = workspace.Apply(plan).Result;

            Assert.True(result.Succeeded);
            Assert.Contains("publish: true",
                File.ReadAllText(Path.Combine(_folder, "courses", "ICS3U",
                    "section1", "All Classes", "Unit 2, Day 3.md")));
        }
        finally { try { child.Kill(entireProcessTree: true); } catch { } }
    }

    [Fact]
    public void ReadingAndPlanningStayAvailableWhilePlantoirIsBusy()
    {
        // A preview rebuilds from source, so an edit lands rather than
        // clashes. Only building is blocked.
        Page("ICS3U", "section1/All Classes/Unit 2, Day 3.md", draft: true);
        using var child = StartALongRunningChild();
        try
        {
            WriteWorkLease("ICS3U", WorkLease.Previewing, child.Id, child.ProcessName);
            var workspace = Open();

            Assert.NotEmpty(workspace.Pages(workspace.Course("ICS3U"), 1));
            var plan = workspace.PlanPublish("ICS3U", 1, new[] { "Unit 2, Day 3" });
            Assert.Single(plan.Changing);
        }
        finally { try { child.Kill(entireProcessTree: true); } catch { } }
    }

    [Fact]
    public void PlantoirBusyOnAnotherCourseDoesNotBlockThisOne()
    {
        AddCourse("SNC1W", "Science", 1);
        Page("ICS3U", "section1/All Classes/Unit 2, Day 3.md", draft: true);
        using var child = StartALongRunningChild();
        try
        {
            WriteWorkLease("SNC1W", WorkLease.Publishing, child.Id, child.ProcessName);
            var workspace = Open();
            var plan = workspace.PlanPublish("ICS3U", 1, new[] { "Unit 2, Day 3" });

            var result = workspace.Apply(plan).Result;

            Assert.True(result.Succeeded);
        }
        finally { try { child.Kill(entireProcessTree: true); } catch { } }
    }

    [Fact]
    public void AnotherProgramsPreviewDeclinesTheAssistantsRebuild()
    {
        // #289 (mac #156): a --build-only first ends that section's serving
        // preview, so an assistant's rebuild would take down the page the
        // teacher is reading. Another program's PREVIEW lease declines a
        // build — never a write. Plantoir's OWN window keeps this rule; an
        // outside assistant's rebuild builds nothing and says so instead
        // (#436, OutsideAssistantWhilePreviewingTests).
        using var child = StartALongRunningChild();
        try
        {
            WriteWorkLease("ICS3U", WorkLease.Previewing, child.Id, child.ProcessName);
            var workspace = new AssistWorkspace(_folder, _launcher) { Surface = AssistSurface.LocalWindow };

            var refusal = Assert.ThrowsAsync<AssistRefusal>(() => workspace.RebuildPreview("ICS3U", 1)).Result;

            Assert.Equal(AssistWording.CourseIsBusy("ICS3U"), refusal.Message);
            Assert.Empty(_launcher.Runs);
            Assert.Empty(Directory.EnumerateFiles(Path.Combine(_folder, "courses", ".internal", "activity"),
                $"*.{Environment.ProcessId}.lease"));   // its own claim was given back
        }
        finally { try { child.Kill(entireProcessTree: true); } catch { } }
    }

    /// <summary>#868: another program's work on Section 2 leaves an assistant's rebuild of Section 1 to go ahead, from Plantoir's own window and from outside.</summary>
    [Theory]
    [InlineData(WorkLease.Previewing)]
    [InlineData(WorkLease.Building)]
    public async Task AnotherProgramsWorkOnASiblingSectionDoesNotDeclineTheAssistantsRebuild(string kind)
    {
        using var child = StartALongRunningChild();
        try
        {
            WriteWorkLease("ICS3U", kind, child.Id, child.ProcessName, section: 2);
            Assert.True((await new AssistWorkspace(_folder, _launcher) { Surface = AssistSurface.LocalWindow }.RebuildPreview("ICS3U", 1)).Succeeded);
            Assert.True((await Open().RebuildPreview("ICS3U", 1)).Succeeded);
            Assert.Equal(2, _launcher.Runs.Count);
        }
        finally { try { child.Kill(entireProcessTree: true); } catch { } }
    }

    [Fact]
    public void AWriteGoesAheadWhileAnotherProgramPreviewsAndOnlyItsRebuildIsDeclined()
    {
        // The write lands (Markdown never conflicts with a build); the rebuild
        // after it is declined, and — in Plantoir's OWN window, which keeps
        // #289's rule — the note where the preview would have been refreshed
        // says the course is busy. (An outside assistant is told its change
        // is saved instead: OutsideAssistantWhilePreviewingTests.)
        Page("ICS3U", "section1/All Classes/Unit 2, Day 3.md", draft: true);
        using var child = StartALongRunningChild();
        try
        {
            WriteWorkLease("ICS3U", WorkLease.Previewing, child.Id, child.ProcessName);
            var workspace = new AssistWorkspace(_folder, _launcher) { Surface = AssistSurface.LocalWindow };
            var plan = workspace.PlanPublish("ICS3U", 1, new[] { "Unit 2, Day 3" });

            var result = workspace.Apply(plan).Result;

            Assert.True(result.Succeeded);
            Assert.EndsWith(AssistWording.CourseIsBusy("ICS3U"), result.Message);
            Assert.Empty(_launcher.Runs);
            Assert.Contains("publish: true",
                File.ReadAllText(Path.Combine(_folder, "courses", "ICS3U",
                    "section1", "All Classes", "Unit 2, Day 3.md")));
        }
        finally { try { child.Kill(entireProcessTree: true); } catch { } }
    }

    [Fact]
    public void AnAssistLeaseNeverDeclinesABuild()
    {
        using var child = StartALongRunningChild();
        try
        {
            WriteWorkLease("ICS3U", WorkLease.Assisting, child.Id, child.ProcessName);
            var result = Open().RebuildPreview("ICS3U", 1).Result;
            Assert.True(result.Succeeded);
            Assert.Single(_launcher.Runs);
        }
        finally { try { child.Kill(entireProcessTree: true); } catch { } }
    }

    [Fact]
    public void LinkGraphFollowingLinksExclusionsAndVisibleReferrers()
    {
        Assert.True(LinkGraph.IsLandingPage(@"C:\courses\ICS3U\section1\All Classes\index.md"));
        Assert.True(LinkGraph.IsLandingPage(@"C:\courses\ICS3U\shared\Concepts\index.md"));
        Assert.False(LinkGraph.IsLandingPage(@"C:\courses\ICS3U\shared\Concepts\Variables.md"));

        Assert.True(Plantoir.Core.Models.PagePaths.IsCurriculum(@"C:\courses\ICS3U", @"C:\courses\ICS3U\shared\Ontario Curriculum\A1.1.md", Array.Empty<string>()));
        Assert.True(Plantoir.Core.Models.PagePaths.IsCurriculum(@"C:\courses\ICS3U", @"C:\courses\ICS3U\shared\Curriculum\Expectations.md", Array.Empty<string>()));
        Assert.False(Plantoir.Core.Models.PagePaths.IsCurriculum(@"C:\courses\ICS3U", @"C:\courses\ICS3U\shared\Concepts\Curriculum.md", Array.Empty<string>())); // filename alone doesn't make it curriculum

        var keyLinksTargets = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            @"C:\courses\ICS3U\shared\Key Links Target.md"
        };
        Assert.True(LinkGraph.IsExcludedFromSweep(@"C:\courses\ICS3U", Array.Empty<string>(), @"C:\courses\ICS3U\shared\Key Links Target.md", keyLinksTargets));
        Assert.True(LinkGraph.IsExcludedFromSweep(@"C:\courses\ICS3U", Array.Empty<string>(), @"C:\courses\ICS3U\section1\Key Links.md"));
        Assert.True(LinkGraph.IsExcludedFromSweep(@"C:\courses\ICS3U", Array.Empty<string>(), @"C:\courses\ICS3U\section1\index.md"));
        Assert.True(LinkGraph.IsExcludedFromSweep(@"C:\courses\ICS3U", Array.Empty<string>(), @"C:\courses\ICS3U\shared\Curriculum\A1.1.md"));
        Assert.False(LinkGraph.IsExcludedFromSweep(@"C:\courses\ICS3U", Array.Empty<string>(), @"C:\courses\ICS3U\shared\Tasks\Project.md", keyLinksTargets));
    }

    [Fact]
    public void CheckSectionReturnsExpectedSummary()
    {
        AddCourse("MCV4U", "Calculus", 1);
        Page("MCV4U", "section1/All Classes/Unit 1, Day 1.md", draft: false);
        Page("MCV4U", "section1/All Classes/Unit 1, Day 2.md", draft: false);

        var workspace = Open();
        var tools = new Plantoir.Mcp.PlantoirTools(workspace);
        string result = tools.CheckSection("MCV4U", 1).Summary();

        Assert.Contains("Students would see 2 pages in MCV4U Section 1.", result);
        Assert.Contains(AssistWording.EveryLinkWorks, result);
        Assert.Contains("Nothing is being previewed at the moment. Say “Preview” if you would like to look the section over.", result);
    }

    private void WriteWorkLease(string course, string kind, int pid, string name, int? section = null)
    {
        string directory = Path.Combine(_folder, "courses", ".internal", "activity");
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, $"{course}.{kind}.{pid}.lease"),
            $"{pid}\n{name}\n2026-08-13T00:00:00Z\n"
            + (section is null ? "" : $"\n\nsections {section}=2026-08-13T00:00:00.0000000Z\n"));
    }

    [Fact]
    public void ALeaseWhoseOwnerIsGoneIsNotALease()
    {
        // A killed session must not lock a course forever, and this needs no
        // cleanup pass and no timeout to tune. Uses a real process that has
        // really exited, so the test cannot pass by accident.
        // The name is written from what it WAS, since a process that has
        // exited will not tell you its name any more.
        var child = StartAndStopAChild();
        WriteAssistLease("ICS3U", child.Id, "cmd");

        Assert.False(WorkLease.IsHeld(_folder, "ICS3U", WorkLease.Assisting));
    }

    [Fact]
    public void AnAliveOwnerWithADifferentNameIsARecycledProcessIdNotASession()
    {
        // Process ids get reused. Comparing the name too stops whatever the
        // operating system handed the number to next from holding a course.
        // A live process is used, so only the name can decide it.
        using var child = StartALongRunningChild();
        try
        {
            WriteAssistLease("ICS3U", child.Id, "definitely-not-that-program");
            Assert.False(WorkLease.IsHeld(_folder, "ICS3U", WorkLease.Assisting));

            // …and the same live process WITH its real name does hold it.
            WriteAssistLease("ICS3U", child.Id, child.ProcessName);
            Assert.True(WorkLease.IsHeld(_folder, "ICS3U", WorkLease.Assisting));
        }
        finally { try { child.Kill(entireProcessTree: true); } catch { } }
    }

    private void WriteAssistLease(string course, int pid, string name) =>
        WriteWorkLease(course, WorkLease.Assisting, pid, name);

    private static System.Diagnostics.Process StartAndStopAChild()
    {
        var child = System.Diagnostics.Process.Start(
            new System.Diagnostics.ProcessStartInfo("cmd.exe", "/c exit")
            { CreateNoWindow = true, UseShellExecute = false })!;
        child.WaitForExit();
        return child;
    }

    private static System.Diagnostics.Process StartALongRunningChild() =>
        StrangerProcess.Start();

    [Fact]
    public void AnAssistantOnOneCourseLeavesEveryOtherCourseFree()
    {
        // The whole point of a per-course lease: a teacher revising ICS3U with
        // Claude can still preview and publish everything else.
        AddCourse("SNC1W", "Science", 1);
        using var child = StartALongRunningChild();
        try
        {
            WriteAssistLease("ICS3U", child.Id, child.ProcessName);

            // An outside session (#468) whose lease names no assistant: the
            // contract's sentence, with all three in its slot (#884).
            Assert.Equal(ContractLoader.LoadJson("assist-wording.json")["wording"]!["availableOnceYouFinishRevisingWithClaude"]!.ToString()
                    .Replace("{assistant}", Plantoir.Core.Assist.OutsideAssistantNaming.AnyAssistant),
                Plantoir.Core.Models.CourseActivity.BusyReason(_folder, "ICS3U"));
            Assert.Null(Plantoir.Core.Models.CourseActivity.BusyReason(_folder, "SNC1W"));
            Assert.Null(Plantoir.Core.Models.CourseActivity.BusyReason(_folder, "EXC2O"));
        }
        finally { try { child.Kill(entireProcessTree: true); } catch { } }
    }

    [Fact]
    public void ReleasingALeaseRemovesIt()
    {
        var lease = WorkLease.Take(_folder, "ICS3U", WorkLease.Assisting);
        string path = Path.Combine(_folder, "courses", ".internal", "activity",
            $"ICS3U.{WorkLease.Assisting}.{Environment.ProcessId}.lease");
        Assert.True(File.Exists(path));
        lease.Dispose();
        Assert.False(File.Exists(path));
    }

    // ---- Pages that are never hidden -------------------------------------

    [Fact]
    public void APageKeyLinksPointsAtIsNeverHiddenByALinkSweep()
    {
        // Key Links is the section's year-round signposts. Hiding one because
        // some class happened to link to it takes away the signpost, not the
        // lesson — a teacher had to protect exactly this set by hand.
        Page("ICS3U", "section1/Key Links.md", draft: false, body: "- [[How Marks Work]]");
        Page("ICS3U", "Setup/How Marks Work.md", draftSection1: false);
        Class("ICS3U", "Unit 1, Day 2", "2026-09-09");
        File.AppendAllText(Path.Combine(_folder, "courses", "ICS3U",
            "section1", "All Classes", "Unit 1, Day 2.md"), "See [[How Marks Work]].\n");

        var plan = Open().PlanPublish("ICS3U", 1, new[] { "Unit 1, Day 2" },
            draft: true);

        Assert.DoesNotContain(plan.Pages, p => p.Title == "How Marks Work");
        Assert.Contains(plan.Problems, p => p.Contains("left published"));
    }

    [Fact]
    public void NamingAProtectedPageOutrightSaysSoByName()
    {
        // Silently dropping a page somebody explicitly asked for is worse
        // than telling them it will not happen.
        Page("ICS3U", "section1/Key Links.md", draft: false, body: "- [[How Marks Work]]");
        Page("ICS3U", "Setup/How Marks Work.md", draftSection1: false);

        var plan = Open().PlanPublish("ICS3U", 1, new[] { "How Marks Work" },
            draft: true);

        Assert.Contains(plan.Problems, p => p.Contains("“How Marks Work” is never hidden"));
        Assert.Empty(plan.Pages);
    }

    [Fact]
    public void AnIndexPageIsNeverHidden()
    {
        // All Classes/index.md is where a student who missed a class is told
        // to start. (Only one index here: two would be an ambiguous title,
        // which is a different refusal and would hide what this is testing.)
        Page("ICS3U", "section1/All Classes/index.md", draft: false);

        var plan = Open().PlanPublish("ICS3U", 1, new[] { "index" }, draft: true);

        Assert.Contains(plan.Problems, p => p.Contains("is never hidden"));
        Assert.Empty(plan.Pages);
    }

    [Fact]
    public void ProtectionAppliesToHidingOnlyNotPublishing()
    {
        Page("ICS3U", "section1/Key Links.md", draft: false, body: "- [[How Marks Work]]");
        Page("ICS3U", "Setup/How Marks Work.md", draftSection1: true);

        var plan = Open().PlanPublish("ICS3U", 1, new[] { "How Marks Work" },
            draft: false);

        Assert.True(Assert.Single(plan.Named).WillChange);   // publishing it is fine
        Assert.Empty(plan.Problems);
    }

    // ---- What students would actually meet -------------------------------

    [Fact]
    public void ThePlanWarnsWhenAVisiblePageWouldPointAtAHiddenOne()
    {
        Class("ICS3U", "Unit 1, Day 2", "2026-09-09");
        File.AppendAllText(Path.Combine(_folder, "courses", "ICS3U",
            "section1", "All Classes", "Unit 1, Day 2.md"), "Concept: [[Ohm's Law]]\n");
        Page("ICS3U", "Concepts/Ohm's Law.md", draftSection1: true, body: "See [[E2.6]].");
        Page("ICS3U", "Curriculum/E2.6.md", draftSection1: true, body: "Source: [[About These Expectations]].");
        Page("ICS3U", "Curriculum/About These Expectations.md", draftSection1: true);

        var plan = Open().PlanPublish("ICS3U", 1, new[] { "Unit 1, Day 2" });

        // Transitive link following publishes all reachable pages so students never hit a dead end
        Assert.Contains(plan.Pages, p => p.Title == "E2.6");
        Assert.Contains(plan.Pages, p => p.Title == "About These Expectations");
        Assert.Empty(plan.Dangling);
    }

    [Fact]
    public void ThePlanWarnsWhenHidingBreaksAPageThatStaysVisible()
    {
        // The same defect from the other end, and the reason hiding must not
        // silently follow links to the end: a page some published class still
        // needs would be swallowed.
        Class("ICS3U", "Unit 1, Day 1", "2026-09-08");
        File.AppendAllText(Path.Combine(_folder, "courses", "ICS3U",
            "section1", "All Classes", "Unit 1, Day 1.md"), "Concept: [[Photosynthesis]]\n");
        Page("ICS3U", "Concepts/Photosynthesis.md", draftSection1: false);

        var plan = Open().PlanPublish("ICS3U", 1, new[] { "Photosynthesis" },
            draft: true);

        var dangling = Assert.Single(plan.Dangling);
        Assert.EndsWith("Unit 1, Day 1.md", dangling.From, StringComparison.Ordinal);
    }

    [Fact]
    public void AConsistentPlanWarnsAboutNothing()
    {
        Class("ICS3U", "Unit 1, Day 2", "2026-09-09");
        var plan = Open().PlanPublish("ICS3U", 1, new[] { "Unit 1, Day 2" }, draft: true);
        Assert.Empty(plan.Dangling);
        Assert.DoesNotContain("point at an unpublished page", plan.Describe());
    }

    [Fact]
    public void UnreferencedPagesAreFoundBecauseNoLinkRuleEverWill()
    {
        // Quartz publishes every non-draft page and lists it in the explorer,
        // so a page nothing links to is still visible to students.
        Class("ICS3U", "Unit 1, Day 1", "2026-09-08");
        Page("ICS3U", "Concepts/Astronomical Phenomena.md", draftSection1: false);

        var workspace = Open();
        var (graph, _) = workspace.Inspect(workspace.Course("ICS3U"), 1);

        Assert.Contains(graph.Unreferenced(),
            p => p.EndsWith("Astronomical Phenomena.md", StringComparison.Ordinal));
    }

    /// <summary>
    /// A class page that nothing links to is a class page, not an orphan.
    ///
    /// Classes are the ROOTS of a section: everything else must be reachable
    /// FROM one, and a class is reached through the site's own navigation of
    /// All Classes. Reporting them made a healthy course look broken — ICD2O
    /// Section 1 said "83 visible pages are linked from nowhere" and listed
    /// its lessons, 83 of the 85 it has. The mac has never done this.
    /// </summary>
    [Fact]
    public void ClassPagesAreRootsRatherThanOrphans()
    {
        Class("ICS3U", "Unit 1, Day 1", "2026-09-08");
        Class("ICS3U", "Unit 1, Day 2", "2026-09-09");
        Page("ICS3U", "Concepts/Astronomical Phenomena.md", draftSection1: false);

        var workspace = Open();
        var course = workspace.Course("ICS3U");
        var (graph, _) = workspace.Inspect(course, 1);
        var classPages = workspace.ClassPages(course, 1)
            .Select(Path.GetFullPath).ToHashSet(StringComparer.OrdinalIgnoreCase);

        // Nothing links to either class — which is the normal state.
        Assert.Contains(graph.Unreferenced(), p => p.EndsWith("Unit 1, Day 1.md", StringComparison.Ordinal));

        var reported = graph.Unreferenced(classPages: classPages);
        Assert.DoesNotContain(reported, p => p.EndsWith("Unit 1, Day 1.md", StringComparison.Ordinal));
        Assert.DoesNotContain(reported, p => p.EndsWith("Unit 1, Day 2.md", StringComparison.Ordinal));

        // And a genuinely stranded page is still reported, or the exclusion
        // would have bought silence rather than accuracy.
        Assert.Contains(reported, p => p.EndsWith("Astronomical Phenomena.md", StringComparison.Ordinal));
    }

    /// <summary>
    /// The same thing through the tool a teacher actually reaches, because
    /// the defect was in what <c>check_section</c> SAID, not in the graph.
    /// </summary>
    [Fact]
    public void CheckSectionDoesNotCallEveryLessonStranded()
    {
        Class("ICS3U", "Unit 1, Day 1", "2026-09-08");
        Class("ICS3U", "Unit 1, Day 2", "2026-09-09");

        string said = new Plantoir.Mcp.PlantoirTools(Open()).CheckSection("ICS3U", 1).Summary();

        Assert.DoesNotContain("linked from nowhere", said);
        Assert.DoesNotContain("Unit 1, Day 1", said);
    }

    /// <summary>
    /// What the preview is doing is read off the LEASE FILES, because this
    /// runs in plantoir-mcp and PreviewLeases is an in-memory static
    /// belonging to the app. Reading that one meant "Nothing is being
    /// previewed at the moment" was said every time, whatever was on screen —
    /// including to a teacher who had pressed Preview thirty seconds earlier.
    /// </summary>
    [Fact]
    public void CheckSectionReadsThePreviewStateAcrossProcesses()
    {
        Class("ICS3U", "Unit 1, Day 1", "2026-09-08");
        var tools = new Plantoir.Mcp.PlantoirTools(Open());

        // Nothing running: the offer to look it over.
        Assert.Contains("Nothing is being previewed", tools.CheckSection("ICS3U", 1).Summary());

        using var child = StartALongRunningChild();
        try
        {
            // Building: say so, rather than that nothing is happening.
            WriteWorkLease("ICS3U", WorkLease.Previewing, child.Id, child.ProcessName);
            WriteWorkLease("ICS3U", WorkLease.Building, child.Id, child.ProcessName);
            string building = tools.CheckSection("ICS3U", 1).Summary();
            Assert.Contains("The preview is building now", building);
            Assert.DoesNotContain("Nothing is being previewed", building);

            // Showing: nothing at all. They are looking at it.
            File.Delete(Path.Combine(_folder, "courses", ".internal", "activity",
                                     $"ICS3U.{WorkLease.Building}.{child.Id}.lease"));
            string showing = tools.CheckSection("ICS3U", 1).Summary();
            Assert.DoesNotContain("Nothing is being previewed", showing);
            Assert.DoesNotContain("is building now", showing);
        }
        finally { try { child.Kill(entireProcessTree: true); } catch { } }
    }

    // ---- Choosing classes by date ----------------------------------------

    [Fact]
    public void ClassesCanBeChosenByDateRatherThanNamed()
    {
        // "Every class from the 15th onwards" is a comparison, and comparisons
        // are what the model must never be doing on a teacher's behalf.
        Class("ICS3U", "Unit 1, Day 1", "2026-09-08");
        Class("ICS3U", "Unit 1, Day 2", "2026-09-09");
        Class("ICS3U", "Unit 1, Day 3", "2026-09-15");
        Class("ICS3U", "Unit 1, Day 4", "2026-09-16");

        var plan = Open().PlanPublish("ICS3U", 1, Array.Empty<string>(),
            draft: true, onOrAfter: new DateOnly(2026, 9, 15));

        Assert.Equal(new[] { "Unit 1, Day 3", "Unit 1, Day 4" },
            plan.Named.Select(p => p.Title));
    }

    [Fact]
    public void ADateRangeExcludesItsEndDate()
    {
        Class("ICS3U", "Unit 1, Day 1", "2026-09-08");
        Class("ICS3U", "Unit 1, Day 2", "2026-09-15");

        var plan = Open().PlanPublish("ICS3U", 1, Array.Empty<string>(),
            draft: true, before: new DateOnly(2026, 9, 15));

        Assert.Equal("Unit 1, Day 1", Assert.Single(plan.Named).Title);
    }

    [Fact]
    public void ADateRuleNeverSweepsUpTheSectionsOwnIndexPages()
    {
        // The dangerous case, and the reason "class page" is read from
        // per_section_folders rather than from dates alone: a section's
        // index.md, its folder index and its Key Links page all carry the SAME
        // date as the first class. Hiding them takes down the site's front
        // door for a request that only mentioned classes.
        Class("ICS3U", "Unit 1, Day 1", "2026-09-08");
        Dated("ICS3U", "section1/index.md", "2026-09-08");
        Dated("ICS3U", "section1/All Classes/index.md", "2026-09-08");
        Dated("ICS3U", "section1/Key Links.md", "2026-09-08");

        var plan = Open().PlanPublish("ICS3U", 1, Array.Empty<string>(),
            draft: true, onOrAfter: new DateOnly(2026, 9, 1));

        Assert.Equal("Unit 1, Day 1", Assert.Single(plan.Named).Title);
        Assert.DoesNotContain(plan.Pages, p => p.RelativePath.EndsWith("index.md", StringComparison.Ordinal));
        Assert.DoesNotContain(plan.Pages, p => p.RelativePath.EndsWith("Key Links.md", StringComparison.Ordinal));
    }

    [Fact]
    public void AnUndatedClassIsNeverSweptUpByADateRule()
    {
        Class("ICS3U", "Unit 1, Day 1", "2026-09-08");
        Page("ICS3U", "section1/All Classes/Scratch.md", draft: false);   // no date at all

        var plan = Open().PlanPublish("ICS3U", 1, Array.Empty<string>(),
            draft: true, onOrAfter: new DateOnly(2026, 1, 1));

        Assert.Equal("Unit 1, Day 1", Assert.Single(plan.Named).Title);
    }

    [Fact]
    public void ADateRangeMatchingNothingSaysSoRatherThanPlanningAnEmptyChange()
    {
        Class("ICS3U", "Unit 1, Day 1", "2026-09-08");

        var plan = Open().PlanPublish("ICS3U", 1, Array.Empty<string>(),
            draft: true, onOrAfter: new DateOnly(2027, 1, 1));

        Assert.Contains("No class in ICS3U Section 1 falls in that date range.", plan.Problems);
        Assert.Contains("No page would change.", plan.Describe());
        Assert.True(plan.ChangesNothing);
    }

    [Fact]
    public void AnImpossibleDateRangeIsRefusedRatherThanSilentlyEmpty()
    {
        Class("ICS3U", "Unit 1, Day 1", "2026-09-08");
        var refusal = Assert.Throws<AssistRefusal>(() => Open().PlanPublish("ICS3U", 1,
            Array.Empty<string>(), draft: true,
            onOrAfter: new DateOnly(2026, 10, 1), before: new DateOnly(2026, 9, 1)));
        Assert.Equal("No class can be on or after 2026-10-01 and also before 2026-09-01.", refusal.Message);
    }

    [Fact]
    public void NamingNothingAndGivingNoDatesIsRefused()
    {
        var refusal = Assert.Throws<AssistRefusal>(() => Open().PlanPublish("ICS3U", 1,
            Array.Empty<string>()));
        Assert.Equal("No page was named, and no dates were given to choose classes by.", refusal.Message);
    }

    [Fact]
    public void ThePlanShowsEachClassesDateSoADateRangeCanBeChecked()
    {
        Class("ICS3U", "Unit 1, Day 2", "2026-09-09");
        var plan = Open().PlanPublish("ICS3U", 1, Array.Empty<string>(),
            draft: true, onOrAfter: new DateOnly(2026, 9, 1));
        Assert.Contains("“Unit 1, Day 2” will be hidden.", plan.Describe());
    }


    [Fact]
    public async Task RebuildingThePreviewNeverDeploys()
    {
        // The safety valve: an assistant builds a preview and stops. Making
        // something visible to students is the teacher's own action, taken in
        // Plantoir in front of the site they are about to change.
        Page("ICS3U", "section1/All Classes/Unit 2, Day 3.md", draft: true);
        var workspace = Open();

        var result = await workspace.RebuildPreview("ICS3U", 1);

        Assert.True(result.Succeeded);
        Assert.Contains("No content was changed.", result.Message);
        Assert.Contains("deploy it there when you're happy", result.Message);
        Assert.Equal(new[] { "preview" }, _launcher.Runs.Select(r => r.Launcher));   // never "deploy"
        Assert.Contains("publish: false",
            File.ReadAllText(Path.Combine(_folder, "courses", "ICS3U", "section1", "All Classes", "Unit 2, Day 3.md")));
    }

    [Fact]
    public async Task DeployingIsItsOwnAskAndNeverASideEffect()
    {
        // The reconciliation of two things that sound contradictory: the
        // teacher stays in control of what students see, AND the assistant can
        // deploy. Deploying is never a side effect of changing pages.
        Page("ICS3U", "section1/All Classes/Unit 2, Day 3.md", draft: true);
        var workspace = Open();

        await workspace.Apply(workspace.PlanPublish("ICS3U", 1, new[] { "Unit 2, Day 3" }));
        Assert.Equal(new[] { "preview" }, _launcher.Runs.Select(r => r.Launcher));   // publishing: preview only

        var result = await workspace.Deploy("ICS3U", 1);

        Assert.True(result.Succeeded);
        // Contract wording (assist-wording.json → "deployed"), not the
        // bespoke sentence this used to say — found to have drifted from
        // the contract while porting multi-destination deploy (entry 305).
        Assert.Equal(AssistWording.Deployed("ICS3U", "1"), result.Message);
        Assert.Equal(new[] { "preview", "preview", "deploy" }, _launcher.Runs.Select(r => r.Launcher));
    }

    /// <summary>
    /// The assistant's deploy holds the course's publish lease for the whole of
    /// it, build included, so Plantoir's windows know it is a deploy (#991); its
    /// rebuild holds none.
    /// </summary>
    [Fact]
    public async Task TheAssistantsDeployHoldsThePublishLease()
    {
        Page("ICS3U", "section1/All Classes/Unit 2, Day 3.md", draft: true);
        string lease = Path.Combine(_folder, "courses", ".internal", "activity", $"ICS3U.{WorkLease.Publishing}.{Environment.ProcessId}.lease");
        var held = new System.Collections.Generic.List<(string Launcher, bool Held)>();
        _launcher.WhileRunning = launcher => held.Add((launcher, File.Exists(lease)));
        var workspace = Open();

        await workspace.Apply(workspace.PlanPublish("ICS3U", 1, new[] { "Unit 2, Day 3" }));
        await workspace.Deploy("ICS3U", 1);

        Assert.Equal(new[] { ("preview", false), ("preview", true), ("deploy", true) }, held);
        Assert.False(File.Exists(lease), "the lease outlived the deploy");
    }

    /// <summary>
    /// #391 (mac #378): nobody is at a window to answer a question, so every
    /// launcher this headless path runs is --non-interactive, and a question
    /// (exit 3) is named rather than reported as a failed deploy.
    /// </summary>
    [Fact]
    public async Task AWindowlessDeployAndRebuildRefuseAtAQuestion()
    {
        Page("ICS3U", "section1/All Classes/Unit 2, Day 3.md", draft: false);
        var workspace = Open();

        await workspace.Deploy("ICS3U", 1);
        Assert.All(_launcher.Runs, run => Assert.Contains("--non-interactive", run.Arguments));

        _launcher.Runs.Clear();
        _launcher.QuestionOn = "deploy";
        var destinationAsked = await workspace.Deploy("ICS3U", 1);
        Assert.False(destinationAsked.Succeeded);
        Assert.Equal(AssistWording.DeployNeedsAnAnswer("ICS3U", "1"), destinationAsked.Message);

        _launcher.QuestionOn = "preview";
        var buildAsked = await workspace.Deploy("ICS3U", 1);
        Assert.Equal(AssistWording.DeployNeedsAnAnswer("ICS3U", "1"), buildAsked.Message);
        Assert.DoesNotContain(_launcher.Runs.Skip(2), run => run.Launcher == "deploy");   // the build leg asked: nothing went out

        var rebuildAsked = await workspace.RebuildPreview("ICS3U", 1);
        Assert.False(rebuildAsked.Succeeded);
        Assert.Equal(AssistWording.PreviewBuildNeedsAnAnswer("ICS3U", "1"), rebuildAsked.Message);
    }

    /// <summary>
    /// #478: the rebuild after a publish, a hide or a whole unit stops for a
    /// question the same way RebuildPreview's does — said as a question, after
    /// what was already done, never as a broken build.
    /// </summary>
    [Fact]
    public async Task APublishOrHideWhoseRebuildStopsForAQuestionSaysSo()
    {
        Page("ICS3U", "section1/All Classes/Unit 2, Day 3.md", draft: true);
        Page("ICS3U", "section1/All Classes/Unit 2, Day 4.md", draft: false);
        Page("ICS3U", "section1/All Classes/Unit 3, Day 1.md", draft: true);
        _launcher.QuestionOn = "preview";
        var workspace = Open();
        string folder = Path.Combine(_folder, "courses", "ICS3U", "section1", "All Classes");

        var published = await workspace.Apply(workspace.PlanPublish("ICS3U", 1, new[] { "Unit 2, Day 3" }));
        var hidden = await workspace.Apply(workspace.PlanPublish("ICS3U", 1, new[] { "Unit 2, Day 4" }, draft: true));
        var unit = await workspace.ApplyWholeUnit("ICS3U", 1, 3, publishing: true, preview: true);

        foreach (var (name, result) in new[] { ("publish", published), ("hide", hidden), ("whole unit", unit) })
        {
            Assert.False(result.Succeeded, name);
            Assert.Contains(AssistWording.PreviewBuildNeedsAnAnswer("ICS3U", "1"), result.Message);
            Assert.DoesNotContain(AssistWording.WhereTheOutputIs, result.Message);
            Assert.DoesNotContain(AssistWording.PreviewDidNotBuildForACallerWithNoWindow("ICS3U", "1"), result.Message);
            Assert.NotNull(result.BackupPath);
        }
        Assert.StartsWith("1 page was changed and the course was backed up. ", published.Message);
        Assert.Contains("publish: true", File.ReadAllText(Path.Combine(folder, "Unit 2, Day 3.md")));
        Assert.Contains("publish: false", File.ReadAllText(Path.Combine(folder, "Unit 2, Day 4.md")));
        Assert.Contains("publish: true", File.ReadAllText(Path.Combine(folder, "Unit 3, Day 1.md")));
        Assert.Equal(3, _launcher.Runs.Count(run => run.Launcher == "preview"));
    }

    /// <summary>
    /// #467 (mac #439): a deploy whose legs were refused because the section
    /// was still being deployed says so - for a refused BUILD leg instead of
    /// "the build failed", and for refused deploy legs instead of "did not
    /// finish". The launcher's output is the contract's own case.
    /// </summary>
    [Fact]
    public async Task ADeployRefusedWhileItsSectionDeploysSaysSo()
    {
        Page("ICS3U", "section1/All Classes/Unit 2, Day 3.md", draft: false);
        var cases = ContractLoader.LoadJson("shared-rules.json")["deployWhileItsSectionDeploys"]!["failureExplanationCases"]!.AsArray();
        string laterBuild = cases[1]!["output"]!.ToString();
        string anotherDeploy = cases[2]!["output"]!.ToString();
        var workspace = Open();

        _launcher.FailOn = "preview";
        _launcher.FailMessage = "(The launcher exited with code 1.)\n\nLast output:\n" + laterBuild;
        var build = await workspace.Deploy("ICS3U", 1);
        Assert.False(build.Succeeded);
        Assert.DoesNotContain(_launcher.Runs, run => run.Launcher == "deploy");
        // The contract's "later" build line, in #835's words (Windows #854).
        Assert.Equal(AssistWording.DeployRefusedWhileALaterDeployWorks("ICS3U", "1"), build.Message);

        // #828 (mac #729): another BUILD of the section in the way of the
        // deploy's build leg, the launcher's buildingDeploy line.
        string buildingDeploy = cases.Single(c => c!["assistant"]!.ToString() == "deployRefusedWhileItsSectionIsBeingBuilt"
                                                  && c["output"]!.ToString().Contains("cannot be deployed", StringComparison.Ordinal))!["output"]!.ToString();
        _launcher.Runs.Clear();
        _launcher.FailMessage = "(The launcher exited with code 1.)\n\nLast output:\n" + buildingDeploy;
        var byABuild = await workspace.Deploy("ICS3U", 1);
        Assert.False(byABuild.Succeeded);
        Assert.DoesNotContain(_launcher.Runs, run => run.Launcher == "deploy");
        Assert.Equal(AssistWording.DeployRefusedWhileItsSectionIsBeingBuilt("ICS3U", "1"), byABuild.Message);

        _launcher.Runs.Clear();
        _launcher.FailOn = "deploy";
        _launcher.FailMessage = "(The launcher exited with code 1.)\n\nLast output:\n" + anotherDeploy;
        var deploy = await workspace.Deploy("ICS3U", 1);
        Assert.False(deploy.Succeeded);
        Assert.Equal(AssistWording.DeployRefusedWhileItsSectionDeploys("ICS3U", "1"), deploy.Message);

        // An ordinary failure is told the ordinary way.
        _launcher.FailMessage = "It went wrong.";
        var failed = await workspace.Deploy("ICS3U", 1);
        Assert.Equal(AssistWording.DeployDidNotFinish("ICS3U", "1"), failed.Message);
    }

    /// <summary>
    /// #828 (mac #729): an assistant's DEPLOY builds with
    /// <c>--build-only --for-deploy</c> and its rebuild without the flag,
    /// in a folder holding the real <c>preview.ps1</c>; in a folder whose
    /// <c>preview.ps1</c> is older and does not take the flag (plantoir-mcp
    /// never refreshes a folder's launchers, review M4) the deploy builds
    /// without it, so the launcher cannot refuse it as an unknown option.
    /// </summary>
    [Fact]
    public async Task ADeploysBuildLegSaysItIsADeployOnlyWhereTheLauncherTakesIt()
    {
        Page("ICS3U", "section1/All Classes/Unit 2, Day 3.md", draft: false);
        string current = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "preview.ps1"));
        Assert.Contains("'" + Plantoir.Core.Scripting.PreviewCommand.ForDeployFlag + "'", current);
        var workspace = Open();

        File.WriteAllText(Path.Combine(_folder, "preview.ps1"), current);
        await workspace.Deploy("ICS3U", 1);
        Assert.Equal(new[] { "ICS3U", "1", "--build-only", "--non-interactive", "--for-deploy" },
                     _launcher.Runs.Single(run => run.Launcher == "preview").Arguments);
        _launcher.Runs.Clear();
        await workspace.RebuildPreview("ICS3U", 1);
        // A rebuild is not a deploy: no --for-deploy, and it carries its own report file (#899 Win-19).
        string[] rebuild = _launcher.Runs.Single(run => run.Launcher == "preview").Arguments.ToArray();
        Assert.Equal(new[] { "ICS3U", "1", "--build-only", "--non-interactive", Plantoir.Core.Scripting.PreflightReport.Flag }, rebuild[..5]);
        Assert.Equal(6, rebuild.Length);
        Assert.StartsWith(".preflight-changes-", Path.GetFileName(rebuild[5]));

        // An older launcher: the same file with the flag's case taken out.
        string older = string.Join("\n", current.Replace("\r\n", "\n").Split('\n')
            .Where(line => !line.Contains("'" + Plantoir.Core.Scripting.PreviewCommand.ForDeployFlag + "'", StringComparison.Ordinal)));
        File.WriteAllText(Path.Combine(_folder, "preview.ps1"), older);
        _launcher.Runs.Clear();
        await workspace.Deploy("ICS3U", 1);
        Assert.Equal(new[] { "ICS3U", "1", "--build-only", "--non-interactive" },
                     _launcher.Runs.Single(run => run.Launcher == "preview").Arguments);
    }

    [Fact]
    public async Task AFirstEverDeployIsSentBackToPlantoirForTheSiteName()
    {
        // deploy.py asks what to call the website, and stdin is closed here,
        // so the launcher would die with an unhandled EOFError minutes in.
        File.Delete(Path.Combine(_folder, "courses", "ICS3U", ".netlify_sites", "section1.json"));
        var workspace = Open();

        var refusal = await Assert.ThrowsAsync<AssistRefusal>(() => workspace.Deploy("ICS3U", 1));

        Assert.Contains("has never been deployed", refusal.Message);
        Assert.Empty(_launcher.Runs);
    }

    /// <summary>
    /// Was <c>ACloudflareSectionIsSentBackToPlantoirToDeploy</c> until #739:
    /// this path refused EVERY Cloudflare section ("needs the account ID
    /// Plantoir stores"), on the belief that only the app could pass the ID.
    /// It reads the same settings the app does, so with the ID saved the
    /// section is now deployed, the ID handed over with <c>--account</c>.
    /// Every refusal case is in <c>HeadlessCloudflareDeployTests</c>.
    /// </summary>
    [Fact]
    public async Task ACloudflareSectionWithTheIdSavedIsDeployedNotSentBackToPlantoir()
    {
        const string fakeId = "0123456789abcdef0123456789abcdef";
        AddCourse("SNC1W", "Science", 1, deployTarget: "cloudflare_pages");
        Directory.CreateDirectory(Path.Combine(_folder, "courses", "SNC1W", ".cloudflare_sites"));
        File.WriteAllText(Path.Combine(_folder, "courses", "SNC1W", ".cloudflare_sites", "section1.json"), "{}");
        AssistWorkspace.CloudflareAccountIdOverrideForTests = () => fakeId;

        var result = await Open().Deploy("SNC1W", 1);

        Assert.True(result.Succeeded, result.Message);
        Assert.Equal(new[] { "preview", "deploy" }, _launcher.Runs.Select(r => r.Launcher));
        Assert.Contains(fakeId, _launcher.Runs[1].Arguments);
    }

    [Fact]
    public async Task PublishingBuildsAPreviewAndStopsThere()
    {
        Page("ICS3U", "section1/All Classes/Unit 2, Day 3.md", draft: true);
        var workspace = Open();

        await workspace.Apply(workspace.PlanPublish("ICS3U", 1, new[] { "Unit 2, Day 3" }));

        Assert.Equal(new[] { "preview" }, _launcher.Runs.Select(r => r.Launcher));
        Assert.Equal(new[] { "ICS3U", "1", "--build-only", "--non-interactive" }, _launcher.Runs[0].Arguments);   // #391: nobody can answer a question here
    }

    [Fact]
    public async Task PublishingWithPreviewFalseBuildsNothing()
    {
        // AssistAgent sets preview=false for publish_pages/unpublish_pages
        // whenever the chat window is about to put its OWN visible rebuild on
        // screen — see EditsPages/TakesPreviewFlag there. If Apply() built a
        // preview anyway, that hidden build would race the app's visible one
        // for the same output folder, and a failure from it would hand the
        // model raw launcher output to restate in the chat — the bug where
        // every line of the build spewed into the assistant's reply on a
        // "Publish" that followed a preview.
        Page("ICS3U", "section1/All Classes/Unit 2, Day 3.md", draft: true);
        var workspace = Open();

        var result = await workspace.Apply(
            workspace.PlanPublish("ICS3U", 1, new[] { "Unit 2, Day 3" }), preview: false);

        Assert.True(result.Succeeded);
        Assert.Empty(_launcher.Runs);
        Assert.Contains("published", result.Message.ToLowerInvariant());
    }

    /// <summary>
    /// #479: hiding a page rebuilds the preview, as publishing one does, so an
    /// outside assistant's "is now hidden" is not said over a preview that still
    /// shows the page. It used to return before the build.
    /// </summary>
    [Fact]
    public async Task HidingAPageRebuildsThePreviewAndStopsThere()
    {
        Page("ICS3U", "section1/All Classes/Unit 2, Day 3.md", draft: false);
        var workspace = Open();

        var result = await workspace.Apply(workspace.PlanPublish("ICS3U", 1, new[] { "Unit 2, Day 3" }, draft: true));

        Assert.True(result.Succeeded);
        Assert.Equal(new[] { "preview" }, _launcher.Runs.Select(r => r.Launcher));
        Assert.Equal(new[] { "ICS3U", "1", "--build-only", "--non-interactive" }, _launcher.Runs[0].Arguments);
        // Ruling 132's "now hidden", so the preview has a sentence of its own.
        Assert.Equal("“Unit 2, Day 3” is now hidden. Rebuilt the preview of ICS3U Section 1.", result.Message);
    }

    /// <summary>
    /// #479: the window's own visible rebuild still covers a hide — told not
    /// to build, Apply builds nothing for a hide either.
    /// </summary>
    [Fact]
    public async Task HidingWithPreviewFalseBuildsNothing()
    {
        Page("ICS3U", "section1/All Classes/Unit 2, Day 3.md", draft: false);
        var workspace = Open();

        var result = await workspace.Apply(
            workspace.PlanPublish("ICS3U", 1, new[] { "Unit 2, Day 3" }, draft: true), preview: false);

        Assert.True(result.Succeeded);
        Assert.Empty(_launcher.Runs);
        Assert.DoesNotContain("rebuilt the preview", result.Message);
    }

    [Fact]
    public async Task APublishThatFailsToBuildSaysOneCleanSentenceNotTheRawLog()
    {
        // The other half of the same bug: even when Apply() is told to
        // build (preview: true, the default a caller with no window on
        // screen would use), a failed build must not glue the launcher's
        // raw stdout/stderr onto the message the model reads back to the
        // teacher.
        Page("ICS3U", "section1/All Classes/Unit 2, Day 3.md", draft: true);
        _launcher.FailOn = "preview";
        var workspace = Open();

        var result = await workspace.Apply(
            workspace.PlanPublish("ICS3U", 1, new[] { "Unit 2, Day 3" }));

        Assert.False(result.Succeeded);
        // #481: this caller has no window, so it is never pointed at one.
        Assert.Contains(AssistWording.PreviewDidNotBuildForACallerWithNoWindow("ICS3U", "1"), result.Message);
        Assert.DoesNotContain(AssistWording.WhereTheOutputIs, result.Message);
        Assert.DoesNotContain("Last output:", result.Message);
    }

    /// <summary>
    /// #481: a rebuild that fails says one sentence to a caller with no
    /// window — never "(The launcher exited with code 1.)" and never the log.
    /// </summary>
    [Fact]
    public async Task ARebuildThatFailsSaysOneCleanSentence()
    {
        _launcher.FailOn = "preview";
        _launcher.FailMessage = "(The launcher exited with code 1.)\n\nLast output:\nKeyError: 'x'";
        var workspace = Open();

        var result = await workspace.RebuildPreview("ICS3U", 1);

        Assert.False(result.Succeeded);
        Assert.Equal("Nothing was changed. " + AssistWording.PreviewDidNotBuildForACallerWithNoWindow("ICS3U", "1"),
                     result.Message);
        Assert.DoesNotContain("Last output:", result.Message);
        Assert.DoesNotContain("exited with code", result.Message);
    }

    /// <summary>
    /// #481: when the output has a plain reason, the sentence carries it — the
    /// same explanation the app's own window would give.
    /// </summary>
    [Fact]
    public async Task ARebuildThatFailsForAReasonSaysTheReason()
    {
        const string output = "(The launcher exited with code 1.)\n\nLast output:\ncurl: (6) Could not resolve host: registry.npmjs.org";
        _launcher.FailOn = "preview";
        _launcher.FailMessage = output;
        var workspace = Open();

        var result = await workspace.RebuildPreview("ICS3U", 1);

        string reason = Plantoir.Core.Scripting.FailureExplainer.Explanation(output)!;
        Assert.NotNull(reason);
        Assert.Equal("Nothing was changed. " + AssistWording.PreviewDidNotBuildBecause("ICS3U", "1", reason),
                     result.Message);
        Assert.DoesNotContain("Last output:", result.Message);
    }

    /// <summary>#481: a whole unit published with a build that fails says the same sentence after its summary.</summary>
    [Fact]
    public async Task AWholeUnitWhoseBuildFailsSaysOneCleanSentence()
    {
        Page("ICS3U", "section1/All Classes/Unit 2, Day 3.md", draft: true);
        _launcher.FailOn = "preview";
        _launcher.FailMessage = "(The launcher exited with code 1.)\n\nLast output:\nKeyError: 'x'";
        var workspace = Open();

        var result = await workspace.ApplyWholeUnit("ICS3U", 1, 2, publishing: true, preview: true);

        Assert.False(result.Succeeded);
        Assert.NotNull(result.BackupPath);
        Assert.EndsWith(". " + AssistWording.PreviewDidNotBuildForACallerWithNoWindow("ICS3U", "1"), result.Message);
        Assert.DoesNotContain(AssistWording.WhereTheOutputIs, result.Message);
        Assert.DoesNotContain("Last output:", result.Message);
    }

    [Fact]
    public void TheTermsAreExplainedOncePerSectionAndThenRemembered()
    {
        // A teacher told "I've published tomorrow's class" will reasonably
        // hear "students can see it now". Said plainly the first time, and
        // not twice in the same conversation — a tool that re-explains itself
        // gets skimmed.
        var workspace = Open();

        Assert.False(workspace.NoteExplainedThisConversation("ICS3U", 1));
        Assert.True(workspace.NoteExplainedThisConversation("ICS3U", 1));
        Assert.False(workspace.NoteExplainedThisConversation("ICS3U", 2));   // per section, not per course
    }

    /// <summary>
    /// The memory is per CONVERSATION, and a new one starts clean.
    /// </summary>
    /// <remarks>
    /// It used to be a marker file under <c>courses/.internal/assist/</c>, so
    /// a section briefed once was never briefed again in that folder — and
    /// once "what does publishing mean?" became a fixed phrasing, that meant a
    /// teacher who ASKED the question got a brush-off instead of an answer,
    /// once per folder for ever. This asserts the file is gone as much as it
    /// asserts the behaviour: a leftover marker would restore the old bug
    /// silently.
    /// </remarks>
    [Fact]
    public void TheBriefingIsOfferedAgainInTheNextConversation()
    {
        Assert.False(Open().NoteExplainedThisConversation("ICS3U", 1));
        Assert.True(Open().NoteExplainedThisConversation("ICS3U", 1) is false);

        Assert.False(Directory.Exists(Path.Combine(_folder, "courses", ".internal", "assist")),
            "the briefing is remembered in the conversation, not on disk");
    }

    /// <summary>
    /// The second asking is answered with a sentence written for the TEACHER.
    /// </summary>
    /// <remarks>
    /// It used to read "Don’t repeat it — carry on with what the teacher
    /// asked", which is an instruction to a model. That was invisible while
    /// <c>explain_publishing</c> was MCP-only; a fixed phrasing lets a teacher
    /// call it directly, and a tool result is rendered as an ordinary
    /// assistant bubble. There is no channel here only a model sees.
    /// </remarks>
    [Fact]
    public void AskedTwiceInOneConversation_TheAnswerIsForTheTeacher()
    {
        var workspace = Open();
        var tools = new Plantoir.Mcp.PlantoirTools(workspace);

        string first = tools.ExplainPublishing("ICS3U", 1);
        Assert.Equal(AssistWording.WhatPublishingMeans, first);

        string second = tools.ExplainPublishing("ICS3U", 1);
        Assert.Equal(AssistWording.PublishingAlreadyExplained("ICS3U", "1"), second);
        Assert.DoesNotContain("the teacher", second);
        Assert.DoesNotContain("Don’t repeat", second);
    }

    /// <summary>
    /// #157: the first answer is the contract's <c>whatPublishingMeans</c>,
    /// for every destination — the mac's sentence names none, so the answer
    /// cannot promise a place the deploy does not go. (This app used to say
    /// its own three paragraphs, <c>Briefing.Words</c>, naming the destination.)
    /// </summary>
    [Fact]
    public void ExplainingPublishingSaysTheContractsSentenceWhereverTheCourseDeploys()
    {
        string directory = Path.Combine(_folder, "courses", "TEJ2O");
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "course_config.json"),
            """
            {
              "course_code": "TEJ2O",
              "course_name": "Technology",
              "deploy_target": "local_folder",
              "deploy_folder_path": "C:\\Sites\\tej2o",
              "num_sections": 1,
              "section_numbers": [1]
            }
            """);
        var tools = new Plantoir.Mcp.PlantoirTools(Open());
        Assert.Equal(AssistWording.WhatPublishingMeans, tools.ExplainPublishing("TEJ2O", 1));
        Assert.Equal(AssistWording.WhatPublishingMeans, tools.ExplainPublishing("ICS3U", 1));
    }

    /// <summary>#157: an empty working folder is answered with <c>noCoursesYet</c>, which says what to do next.</summary>
    [Fact]
    public void ListingCoursesInAnEmptyFolderSaysTheContractsSentence()
    {
        string empty = Directory.CreateTempSubdirectory("plantoir-empty").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(empty, "courses"));
            File.WriteAllText(Path.Combine(empty, "preview.ps1"), "");
            var tools = new Plantoir.Mcp.PlantoirTools(new AssistWorkspace(empty, new FakeLauncher()));
            Assert.Equal(AssistWording.NoCoursesYet, tools.ListCourses());
        }
        finally { try { Directory.Delete(empty, true); } catch { } }
    }

    [Fact]
    public void TheDestinationIsNamedRatherThanDescribed()
    {
        // Not "the folder you publish into", which describes rather than names
        // and tells a teacher with two courses going to two places nothing.
        // (DestinationOf still names what an approval-card plan says.)
        string directory = Path.Combine(_folder, "courses", "TEJ2O");
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "course_config.json"),
            """
            {
              "course_code": "TEJ2O",
              "course_name": "Technology",
              "deploy_target": "local_folder",
              "deploy_folder_path": "C:\\Sites\\tej2o",
              "num_sections": 1,
              "section_numbers": [1]
            }
            """);

        string toFolder = AssistWorkspace.DestinationOf(Open().Course("TEJ2O"));
        Assert.Equal(@"C:\Sites\tej2o", toFolder);
    }

    [Fact]
    public void ReadRememberedTimetable_WhenEmpty_OffersToAskForDates()
    {
        var tools = new Plantoir.Mcp.PlantoirTools(Open());
        string result = tools.ReadRememberedTimetable("ICS3U", 1).Detail();
        Assert.Contains(AssistWording.MayIAskForYourDates, result);
        Assert.Contains("I don’t know when ICS3U Section 1 meets yet", result);
    }

    [Fact]
    public void ReadRememberedTimetable_WhenScopeAll_ReturnsEveryDate()
    {
        var dates = new[] { new DateOnly(2026, 9, 8), new DateOnly(2026, 9, 10), new DateOnly(2026, 9, 14) };
        TimetableMemory.Write(_folder, "ICS3U", 1, dates, "test sheet", new DateOnly(2026, 9, 1));

        var tools = new Plantoir.Mcp.PlantoirTools(Open());
        var answer = tools.ReadRememberedTimetable("ICS3U", 1, scope: "all");
        string result = answer.Detail();
        Assert.Contains("All 3 dates for ICS3U Section 1", answer.Summary());
        Assert.Contains("2026-09-08", result);
        Assert.Contains("2026-09-10", result);
        Assert.Contains("2026-09-14", result);
    }

    [Fact]
    public void ReadRememberedTimetable_WhenRevise_OffersToAskForDates()
    {
        var dates = new[] { new DateOnly(2026, 9, 8) };
        TimetableMemory.Write(_folder, "ICS3U", 1, dates, "test sheet", new DateOnly(2026, 9, 1));

        var tools = new Plantoir.Mcp.PlantoirTools(Open());
        string result = tools.ReadRememberedTimetable("ICS3U", 1, revise: "yes").Detail();
        Assert.Contains(AssistWording.MayIAskForYourDates, result);
        Assert.Contains("open for editing", result);
    }

    [Fact]
    public async Task ReDateClasses_WhenNoDatesOnRecord_OffersToAskForDates()
    {
        var tools = new Plantoir.Mcp.PlantoirTools(Open());
        string result = (await tools.ReDateClasses("ICS3U", 1)).Detail();
        Assert.Contains(AssistWording.MayIAskForYourDates, result);
        Assert.Contains("I don’t know when ICS3U Section 1 meets", result);
    }

    [Fact]
    public async Task ReDateClasses_UsesRememberedTimetableWhenTimetableOmitted()
    {
        Page("ICS3U", "section1/All Classes/Unit 1, Day 1.md", draft: true);
        Page("ICS3U", "section1/All Classes/Unit 1, Day 2.md", draft: true);

        var dates = new[] { new DateOnly(2026, 9, 8), new DateOnly(2026, 9, 10) };
        TimetableMemory.Write(_folder, "ICS3U", 1, dates, "test sheet", new DateOnly(2026, 9, 1));

        var tools = new Plantoir.Mcp.PlantoirTools(Open());
        string result = (await tools.ReDateClasses("ICS3U", 1)).Summary();
        Assert.Contains("Re-dated 2 classes", result);
    }

    [Fact]
    public async Task ReDateClasses_WithOverflow_MarksOverflowClassesAsDraftAndRepointsIndex()
    {
        Page("ICS3U", "section1/All Classes/Unit 1, Day 1.md", draft: false);
        Page("ICS3U", "section1/All Classes/Unit 1, Day 2.md", draft: false);
        Page("ICS3U", "section1/All Classes/Unit 1, Day 3.md", draft: false);

        string indexPath = Path.Combine(_folder, "courses", "ICS3U", "section1", "index.md");
        File.WriteAllText(indexPath, "---\ntitle: Home\n---\n# Most Recent Class\n![[Unit 1, Day 3]]\n");

        var dates = new[] { new DateOnly(2026, 9, 8), new DateOnly(2026, 9, 10) };
        TimetableMemory.Write(_folder, "ICS3U", 1, dates, "test sheet", new DateOnly(2026, 9, 1));

        var workspace = Open();
        var remembered = TimetableMemory.Read(workspace.FolderPath, "ICS3U", 1);
        Assert.NotNull(remembered);
        var timetable = Timetable.FromDates(remembered.Dates, remembered.Source);
        var plan = workspace.PlanReDate("ICS3U", 1, timetable, Array.Empty<string>(), Array.Empty<int>());
        Assert.Equal(1, plan.Overflowing);
        var overflowDate = plan.Dates.FirstOrDefault(d => d.Title == "Unit 1, Day 3");
        Assert.NotNull(overflowDate);
        Assert.True(overflowDate.Unpublishes);

        var result = workspace.ApplyReDate(plan);
        Assert.True(result.Succeeded);

        string page3Text = File.ReadAllText(Path.Combine(_folder, "courses", "ICS3U", "section1", "All Classes", "Unit 1, Day 3.md"));
        Assert.True(Plantoir.Core.Models.PageFrontmatter.IsDraft(page3Text, 1));

        string page1Text = File.ReadAllText(Path.Combine(_folder, "courses", "ICS3U", "section1", "All Classes", "Unit 1, Day 1.md"));
        Assert.False(Plantoir.Core.Models.PageFrontmatter.IsDraft(page1Text, 1));

        string page2Text = File.ReadAllText(Path.Combine(_folder, "courses", "ICS3U", "section1", "All Classes", "Unit 1, Day 2.md"));
        Assert.False(Plantoir.Core.Models.PageFrontmatter.IsDraft(page2Text, 1));

        string newIndex = File.ReadAllText(indexPath);
        Assert.Contains("![[Unit 1, Day 2]]", newIndex);
    }

    [Fact]
    public void ReadRememberedTimetable_FormatsUpcomingClasses()
    {
        Page("ICS3U", "section1/All Classes/Unit 1, Day 1.md", draft: false);

        // RELATIVE to today, and that is the whole point of this change. The
        // dates used to be written down — 2026-09-08, -10 and -12 — and
        // "upcoming" means `date >= today` in PlantoirTools, so on the morning
        // of 2026-09-09 the first of them stopped being upcoming and this test
        // began failing for everybody, every run, having passed for a day. A
        // fixture that names absolute days when the code under test compares
        // against the clock has an expiry date baked into it, and the failure
        // arrives looking exactly like a product fault.
        //
        // Starts at tomorrow rather than today so that a run crossing midnight
        // cannot lose the first date either.
        var today = DateOnly.FromDateTime(DateTime.Now);
        var dates = new[] { today.AddDays(1), today.AddDays(3), today.AddDays(5) };
        TimetableMemory.Write(_folder, "ICS3U", 1, dates, "test sheet", today.AddDays(-7));

        var tools = new Plantoir.Mcp.PlantoirTools(Open());
        var answer = tools.ReadRememberedTimetable("ICS3U", 1);
        string detail = answer.Detail();

        Assert.Contains("ICS3U Section 1", detail);
        foreach (var date in dates) Assert.Contains(date.ToString("yyyy-MM-dd"), detail);
        Assert.Contains("Where they came from: test sheet", detail);

        // #1001: the two lines around the dates are the contract's, word for word.
        Assert.Contains($"The semester begins on {dates[0]:dddd}, {dates[0]:yyyy-MM-dd}. The first 3 classes are:", detail);
        Assert.Contains("ICS3U Section 1 has 1 class page across 3 recorded dates (2 spare).", detail);
    }

    /// <summary>
    /// #1001: a semester under way and one that is over are said in the
    /// contract's words; with ONE date the words are this app's own, which the
    /// contract has no entry for, and they stay as they were.
    /// </summary>
    [Theory]
    [InlineData(new[] { -7, 1, 3 }, "Your next 2 upcoming classes for ICS3U Section 1:")]
    [InlineData(new[] { -7, 1 }, "Your next upcoming class for ICS3U Section 1:")]
    [InlineData(new[] { 2 }, "The first class is:")]
    [InlineData(new[] { -7, -3 }, "All 2 scheduled classes for ICS3U Section 1 have concluded (last class was on ")]
    [InlineData(new[] { -3 }, "All 1 scheduled classes for ICS3U Section 1 have concluded (last class was on ")]
    public void ReadRememberedTimetable_SaysWhereTheSemesterIs(int[] daysFromToday, string said)
    {
        Page("ICS3U", "section1/All Classes/Unit 1, Day 1.md", draft: false);
        var today = DateOnly.FromDateTime(DateTime.Now);
        var dates = daysFromToday.Select(days => today.AddDays(days)).ToArray();
        TimetableMemory.Write(_folder, "ICS3U", 1, dates, "test sheet", today.AddDays(-10));

        string detail = new Plantoir.Mcp.PlantoirTools(Open()).ReadRememberedTimetable("ICS3U", 1).Detail();

        Assert.Contains(said, detail);
    }

    // ---- Applying --------------------------------------------------------

    [Fact]
    public async Task ApplyingBacksUpBeforeItChangesAnything()
    {
        // Row 106 built whole-course backups for exactly this scenario, so
        // undo is a real button rather than advice.
        Page("ICS3U", "section1/All Classes/Unit 2, Day 3.md", draft: true);
        var workspace = Open();
        var plan = workspace.PlanPublish("ICS3U", 1, new[] { "Unit 2, Day 3" }, publishes: false);

        var result = await workspace.Apply(plan);

        Assert.True(result.Succeeded);
        Assert.NotNull(result.BackupPath);
        Assert.True(File.Exists(result.BackupPath));
    }

    [Fact]
    public async Task ApplyingOnlyTouchesTheRequestedSectionsFlag()
    {
        Page("ICS3U", "Concepts/Ohm's Law.md", draftSection1: true, draftSection2: true);
        Page("ICS3U", "section1/All Classes/Unit 2, Day 3.md", draft: true, body: "Concept: [[Ohm's Law]]");

        var workspace = Open();
        await workspace.Apply(workspace.PlanPublish("ICS3U", 1, new[] { "Unit 2, Day 3" }, publishes: false));

        string text = File.ReadAllText(Path.Combine(_folder, "courses", "ICS3U", "Concepts", "Ohm's Law.md"));
        Assert.Contains("publishForSection1: true", text);
        Assert.Contains("publishForSection2: false", text);   // section 2 is none of this operation's business
    }


    [Fact]
    public async Task AFailedBuildStopsBeforePublishingAndSaysWhatSurvived()
    {
        Page("ICS3U", "section1/All Classes/Unit 2, Day 3.md", draft: true);
        _launcher.FailOn = "preview";
        var workspace = Open();

        var result = await workspace.Apply(workspace.PlanPublish("ICS3U", 1, new[] { "Unit 2, Day 3" }));

        Assert.False(result.Succeeded);
        Assert.Equal("1 page was changed and the course was backed up. " +
                     AssistWording.PreviewDidNotBuildForACallerWithNoWindow("ICS3U", "1"), result.Message);
        Assert.Single(_launcher.Runs);                       // deploy never ran
        Assert.NotNull(result.BackupPath);                   // and the backup is still there
    }

    [Fact]
    public async Task AFailureDoesNotClaimPagesChangedWhenNoneDid()
    {
        // This message used to read "The pages were changed and backed up"
        // whatever happened — including when the plan had just established
        // that nothing needed changing. A teacher reading that goes looking
        // for damage that was never done.
        Page("ICS3U", "section1/All Classes/Unit 2, Day 3.md", draft: false);
        _launcher.FailOn = "preview";
        var workspace = Open();

        var result = await workspace.Apply(
            workspace.PlanPublish("ICS3U", 1, new[] { "Unit 2, Day 3" }));

        Assert.False(result.Succeeded);
        Assert.StartsWith("No page needed changing, and the course was backed up", result.Message);
        Assert.DoesNotContain("pages were changed", result.Message);
    }



    // ---- Fixtures --------------------------------------------------------

    private void AddCourse(string code, string name, params int[] sections) =>
        AddCourse(code, name, sections.Length == 0 ? new[] { 1 } : sections, "netlify");

    private void AddCourse(string code, string name, int section, string deployTarget) =>
        AddCourse(code, name, new[] { section }, deployTarget);

    private void AddCourse(string code, string name, int[] sections, string deployTarget)
    {
        string directory = Path.Combine(_folder, "courses", code);
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "course_config.json"),
            $$"""
            {
              "course_code": "{{code}}",
              "course_name": "{{name}}",
              "deploy_target": "{{deployTarget}}",
              "num_sections": {{sections.Length}},
              "per_section_folders": ["All Classes"],
              "per_section_files": ["Key Links.md"],
              "section_numbers": [{{string.Join(", ", sections)}}]
            }
            """);

        // A course that has been published before. Without a site marker the
        // server refuses to publish, because the first publish asks the
        // teacher what to call the site and that can only happen in Plantoir.
        if (deployTarget == "netlify") foreach (int section in sections) MarkPublished(code, section);
    }

    private void MarkPublished(string code, int section)
    {
        string directory = Path.Combine(_folder, "courses", code, ".netlify_sites");
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, $"section{section}.json"),
            $$"""{"id": "{{code.ToLowerInvariant()}}-s{{section}}-2026-gordon", "name": "{{code.ToLowerInvariant()}}-s{{section}}-2026-gordon"}""");
    }

    /// <summary>A class page: inside the per-section folder, with a date.</summary>
    private void Class(string course, string title, string date) =>
        Dated(course, $"section1/All Classes/{title}.md", date);

    private void Dated(string course, string relative, string date)
    {
        string full = Path.Combine(_folder, "courses", course,
            relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full,
            $"---\ndraft: false\ncreated: {date}T07:00:00.000-0400\n---\nBody.\n");
    }

    private void Page(string course, string relative, bool? draft = null,
                      bool? draftSection1 = null, bool? draftSection2 = null, string body = "Body.")
    {
        string full = Path.Combine(_folder, "courses", course,
            relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);

        // Fixtures are written in the vocabulary the app now uses: publish,
        // not draft, and the opposite polarity. The parameters keep their
        // "draft" names because that is what a test READS as — "publish: false"
        // means the page is not visible — and flipping every call site would
        // obscure what each test is actually about.
        var frontmatter = new List<string>();
        if (draft is { } d) frontmatter.Add($"publish: {(d ? "false" : "true")}");
        if (draftSection1 is { } one) frontmatter.Add($"publishForSection1: {(one ? "false" : "true")}");
        if (draftSection2 is { } two) frontmatter.Add($"publishForSection2: {(two ? "false" : "true")}");

        File.WriteAllText(full, "---\n" + string.Join("\n", frontmatter) + "\n---\n" + body + "\n");
    }
}

/// <summary>Records launcher runs instead of starting Docker.</summary>
internal sealed class FakeLauncher : ILauncherRunner
{
    public record Run(string Launcher, string[] Arguments);

    public List<Run> Runs { get; } = new();

    /// <summary>Which launcher, if any, should report failure.</summary>
    public string? FailOn { get; set; }

    /// <summary>What a failing launcher says (its output, as plantoir-mcp's LauncherRunner carries it).</summary>
    public string FailMessage { get; set; } = "It went wrong.";

    /// <summary>
    /// Which launcher, if any, stops at a question nobody can answer — exit 3
    /// under --non-interactive (#391).
    /// </summary>
    public string? QuestionOn { get; set; }

    /// <summary>Called while each launcher runs, with its name.</summary>
    public Action<string>? WhileRunning { get; set; }

    Task<LaunchOutcome> ILauncherRunner.Run(string launcher, IReadOnlyList<string> arguments,
                                            string workingFolder, IProgress<string>? progress,
                                            CancellationToken cancellation)
    {
        Runs.Add(new Run(launcher, arguments.ToArray()));
        WhileRunning?.Invoke(launcher);
        if (launcher == QuestionOn)
            return Task.FromResult(new LaunchOutcome(false, "It asked a question.", null, LaunchOutcome.NeedsAnAnswerExitCode));
        return Task.FromResult(launcher == FailOn
            ? new LaunchOutcome(false, FailMessage)
            : new LaunchOutcome(true, "Done."));
    }
}
