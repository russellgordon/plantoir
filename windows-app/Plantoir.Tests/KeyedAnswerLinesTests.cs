using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// #1001: an answer line whose words <c>assist-wording.json</c> holds is read
/// from its member of <c>AssistWording</c>, which <see cref="ContractTests"/>
/// compares with the contract, and is never typed where it is said. This reads
/// the source of the plans, the workspace and the tools, so a line typed again
/// goes red even while its words are still right.
/// </summary>
/// <remarks>
/// A sentence with a value in it cannot be found by its words alone, so each is
/// a row of <see cref="Keyed"/>: add one when a line is given its key.
/// </remarks>
public class KeyedAnswerLinesTests
{
    private const string Tools = "Plantoir.Mcp/PlantoirTools.cs";
    private const string ReDate = "Plantoir.Core/Assist/ReDatePlan.cs";
    private const string MakeRoom = "Plantoir.Core/Assist/InsertPlan.cs";

    /// <summary>
    /// The file, the member it reads, words only the typed line would have, and
    /// how often those words may still be typed: once where the form for ONE
    /// date is not in the contract.
    /// </summary>
    [Theory]
    [InlineData(Tools, "AssistWording.TheSemesterBegins(", "The semester begins on ", 1)]
    [InlineData(Tools, "AssistWording.AllScheduledDatesHaveConcluded(", " have concluded (last class was on ", 1)]
    [InlineData(Tools, "AssistWording.YourNextUpcoming(", "Your next {", 0)]
    [InlineData(Tools, "AssistWording.PagesAcrossTheDates(", " recorded dates (", 0)]
    [InlineData(Tools, "AssistWording.EveryPageIsAlreadyOnItsDay(", "\"Every page in ", 0)]
    [InlineData(ReDate, "    : AssistWording.PagesRunFrom(count, DateText.Iso(first), first.DayOfWeek.ToString()", "classes run", 0)]
    [InlineData(ReDate, ": AssistWording.MenuNoDateNow;", "\"no date\"", 0)]
    [InlineData(MakeRoom, "{DateOrNone(move.From)}", "\"no date\"", 0)]
    public void Keyed(string file, string read, string typed, int stillTyped)
    {
        string source = SourceOf(file);
        Assert.True(Times(source, read) == 1, $"{file} does not read {read} once: the line is typed again, or it moved.");
        Assert.True(Times(source, typed) == stillTyped,
            $"{file} types \"{typed}\" {Times(source, typed)} times, and {stillTyped} is right. Read the line from {read}.");
    }

    /// <summary>
    /// The first slice of same words, one entry: the plans, and what carrying
    /// one out says (the mac's <c>KeyedAnswerLinesTests.swift</c>). Beside each,
    /// words of the contract's sentence that only the typed line would put in
    /// these files, or null where they are too ordinary to look for (the line
    /// is then held by being read at all).
    /// </summary>
    private static readonly (string Member, string? Words)[] Slice =
    {
        ("PlanPagesWouldChange", " would change:"),
        ("AndSoManyMore", "…and "),
        ("PlanPagesAlreadyPublished", " already published."),
        ("PlanPagesAlreadyHidden", " already hidden."),
        ("PlanLinkedPagesStayPublished", null),
        ("StaysAsAFoldersLandingPage", "it is a folder's landing page, which following links never takes down."),
        ("StaysInKeyLinks", "it is in this section's Key Links."),
        ("StaysAsACurriculumPage", "it is a curriculum page."),
        ("StaysLinkedFrom", " still links to it."),
        ("PlanTakesTheSameDateAs", " will take the same date as "),
        ("NoPageInThisSectionIsCalled", "No page in this section is called "),
        ("NothingNeededChanging", "Nothing needed changing."),
        ("AWholeUnitWasPublished", null),
        ("AWholeUnitWasHidden", null),
        ("BackedUpBeforeThisConversation", "The course was backed up before this conversation changed anything, so this can also be undone from Plantoir's Backups list."),
        ("ReDatePlanChangesNothing", "Every page is already on the day it should be."),
        ("ReDatePagesWouldMove", " would move:"),
        ("MovesToADay", "” moves to "),
        ("CurriculumPagesAreLeftAlone", "Curriculum pages are left alone — Plantoir dates those itself every time it builds the site."),
        ("RecordedDatesLeftOver", " left over at the end."),
        ("MakeRoomWouldChangeNothing", "Nothing would change in "),
        ("MakeRoomPlanRenamed", "Renamed — "),
        ("MakeRoomPlanNoLinks", "No links point at any of those names, so nothing else needs changing."),
        ("MakeRoomPlanLinks", " at those names and would be updated to match."),
        ("UnitAndDayNumbersStartAtOne", "Unit and day numbers start at 1."),
        ("NoPagesToMakeRoomIn", "so there is nothing to make room in."),
        ("NothingNeededMoving", "Nothing needed moving."),
        ("MadeRoomByRenamingAndMoving", " onto later class days, and updated "),
        ("UnitNumberStartsAtOne", "A unit number starts at 1."),
        ("DayNumberStartsAtOne", "A day number starts at 1."),
        ("PagesAlreadyThereLeftAlone", null),
        ("NothingToAddToThePage", "Nothing to add to "),
        ("WouldAddExpectations", null),
        ("ExpectationsJoinTheBlock", "They join the curriculum block already on the page."),
        ("ExpectationsGetABlock", "A curriculum block is added for them, before the list of things to do."),
        ("NothingElseOnThePageChanges", "Nothing else on the page changes, and no page's visibility changes."),
        ("NotExpectationsInTheCourse", " left out."),
        ("ExpectationsAreWrappedInTheMarkers", "They are wrapped in the curriculum markers, so a course installed without curriculum still builds."),
        ("NoExpectationMatches", "No curriculum expectation in "),
        ("CourseHasNoExpectations", " has no curriculum expectations — this course was installed without them."),
        ("NothingWasCreatedThePageIsThere", "Nothing was created, because the page is already there. A page with that name is never written over: it may be a lesson written months ago."),
        ("AddedThePageDated", null),
        ("CodeIsShownByOneKeptForReference", "No course you are teaching is called "),
        ("CodeIsShownBySeveralKeptForReference", "These are kept for reference and show that code: "),
        ("PageUnreadableNothingChanged", " could not be read, so nothing was changed."),
        ("ADateWithNoPageYet", "(page not yet created)"),
        ("TheOnesILeftAlone", "The ones I left alone:"),
        ("ScheduledADeploy", " deploys to "),
        ("MorePagesThanListed", " to narrow this down."),
        ("RollOverPlanStartsANewWebsite", "Start a new website for this section, so deploying it no longer replaces the old one. The old website's details are kept, and any deploy set to happen on its own is turned off."),
        ("RollOverPlanWouldAlsoStartANewWebsite", "It would also start a new website for this section, so deploying it no longer replaces the old one. The old website's details are kept, and any deploy set to happen on its own is turned off."),
        ("RollOverPlanKeepsTheOldWebsite", "Keep deploying this section to the old website."),
        ("ReDatingPublishedNothing", "Nothing was published or hidden, so students see no change until you deploy."),
        ("AskBeforeGoingAhead", "Nothing has been changed. Show this to the teacher and ask before going ahead."),
        ("MovesToADayWithItsClass", null),
        ("NoSuchSection", " has no Section "),
        ("NoPageCalled", " is called “"),
        ("AlreadyPointsAt", "” already points at "),
        ("ExpectationsAlreadyThere", "Already there, left alone: "),
        ("AddedExpectations", null),
        ("CreatedClassPages", null),
        ("PagesArePublished", null),
        ("PublishedThePage", null),
        ("ThePageIsNowHidden", "” is now hidden."),
        ("SectionRestoreNothingToPutBack", "This conversation hasn't changed anything yet, so there is nothing to put back."),
        ("SectionRestoreNoWorkingFolder", "Plantoir cannot find the working folder these courses live in."),
        ("SectionRestoreBannerTitle", "This conversation has changed Section "),
        ("SectionRestoreBannerDetail", "A copy from before it started is saved."),
        ("SectionRestoreDone", " back to how it was when this conversation started."),
        ("SectionRestoreEditUndoTakesItBack", "To take this back, choose Edit > Undo."),
    };

    /// <summary>A line of the slice is read from its member, and its words are typed in none of these files.</summary>
    [Fact]
    public void EveryLineOfTheSliceIsReadFromItsKey()
    {
        JsonObject wording = ContractLoader.LoadJson("assist-wording.json")["wording"]!.AsObject();
        List<(string File, string Source)> sources = Files().Select(file => (file, SourceOf(file))).ToList();
        var wrong = new List<string>();
        foreach ((string member, string? words) in Slice)
        {
            string key = char.ToLowerInvariant(member[0]) + member[1..];
            string sentence = wording[key]?.ToString() ?? "";
            if (sentence.Length == 0) wrong.Add($"the contract has no {key}");
            if (!sources.Any(entry => Regex.IsMatch(entry.Source, $@"AssistWording\.{member}\b")))
                wrong.Add($"nothing reads AssistWording.{member}: the line is typed again, or it moved");
            if (words is null) continue;
            if (!sentence.Contains(words, StringComparison.Ordinal)) wrong.Add($"{key} no longer says \"{words}\"");
            wrong.AddRange(sources.Where(entry => entry.Source.Contains(words, StringComparison.Ordinal))
                .Select(entry => $"{entry.File} types \"{words}\": read it from AssistWording.{member}"));
        }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    /// <summary>A whole sentence of the contract with no value in it is typed in none of these files.</summary>
    [Fact]
    public void NoWholeSentenceOfTheContractIsTyped()
    {
        List<string> files = Files();
        JsonObject wording = ContractLoader.LoadJson("assist-wording.json")["wording"]!.AsObject();
        List<(string Key, string Words)> sentences = wording
            .Select(entry => (entry.Key, Words: entry.Value!.ToString()))
            .Where(entry => !entry.Words.Contains('{') && entry.Words.Split(' ').Length >= 4
                            && (entry.Words.EndsWith('.') || entry.Words.EndsWith('?') || entry.Words.EndsWith(':')))
            .ToList();
        Assert.True(files.Count > 10 && sentences.Count > 100,
            $"{files.Count} files and {sentences.Count} sentences: this checked almost nothing");

        var typed = new List<string>();
        foreach (string file in files)
        {
            string source = SourceOf(file);
            typed.AddRange(sentences.Where(sentence => source.Contains(sentence.Words, StringComparison.Ordinal))
                .Select(sentence => $"{file} types {sentence.Key}: \"{sentence.Words}\""));
        }
        Assert.True(typed.Count == 0, "Read these from AssistWording:\n" + string.Join("\n", typed));
    }

    /// <summary>The plans, the workspace and the tools.</summary>
    private static List<string> Files()
    {
        string assist = Path.Combine(WindowsApp, "Plantoir.Core", "Assist");
        return Directory.EnumerateFiles(assist, "*Plan.cs")
            .Concat(Directory.EnumerateFiles(assist, "AssistWorkspace*.cs"))
            .Append(Path.Combine(assist, "AssistSectionRestore.cs"))
            .Append(Path.Combine(assist, "AssistChangedPages.cs"))
            .Select(file => Path.GetRelativePath(WindowsApp, file).Replace('\\', '/'))
            .Append(Tools).ToList();
    }

    private static string WindowsApp => Path.Combine(ContractLoader.RepositoryRoot, "windows-app");

    /// <summary>The file without its comment lines, a string split over lines joined into one.</summary>
    private static string SourceOf(string file)
    {
        string source = File.ReadAllText(Path.Combine(WindowsApp, file.Replace('/', Path.DirectorySeparatorChar)));
        source = Regex.Replace(source, @"^\s*//.*$", "", RegexOptions.Multiline);
        return Regex.Replace(source, "\"\\s*\\+\\s*\\$?\"", "");
    }

    private static int Times(string source, string words) =>
        source.Split(words, StringSplitOptions.None).Length - 1;
}
