using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// Reading a school timetable, and rolling a course onto it. Shaped from a
/// real sheet: paired date/marker columns per block, dates with no year, and
/// rows that are days the school knows about but nobody teaches on.
/// </summary>
public class TimetableTests
{
    private const string Sheet =
        ",,,,,,\n" +
        "Instructions,,,,,,\n" +
        "\"- Each course location is a letter.\n- Copy the columns you need.\",,,,,,\n" +
        ",,,,,,\n" +
        "A,,B,,F,,\n" +
        "Sep-21,1,Sep-21,1,Oct-13,1,\n" +
        "Sep-22,2,Sep-22,2,Oct-14,2,\n" +
        "Oct-9,MB,Oct-9,MB,Oct-16,3,\n" +
        "Nov-6,INT,Nov-6,INT,Dec-1,4,\n" +
        "Jun-20,Exam,Jun-20,Exam,Feb-8,5,\n" +
        ",,,,Jun-11,6,\n" +
        ",,,,Jun-20,Exam,\n" +
        ",,,,Jun-24,Closing,\n";

    private static Timetable Parse(string block = "F", int year = 2026) =>
        Timetable.Parse(Sheet, block, year);

    [Fact]
    public void ABlocksPairedColumnsAreRead()
    {
        var timetable = Parse();
        Assert.Equal("F", timetable.Block);
        Assert.Equal(6, timetable.Meetings.Count);
        Assert.Equal(1, timetable.Meetings[0].Number);
        Assert.Equal(new DateOnly(2026, 10, 13), timetable.Meetings[0].Date);
    }

    [Fact]
    public void TheYearRollsForwardWhenTheMonthGoesBackwards()
    {
        // The sheet carries "Oct-13" and "Feb-8" with no year at all, and the
        // second one belongs to the following calendar year.
        var timetable = Parse();
        Assert.Equal(new DateOnly(2026, 12, 1), timetable.Meetings[3].Date);
        Assert.Equal(new DateOnly(2027, 2, 8), timetable.Meetings[4].Date);
        Assert.Equal(new DateOnly(2027, 6, 11), timetable.Meetings[5].Date);
    }

    [Fact]
    public void DaysNobodyTeachesOnAreKeptButNotCountedAsClasses()
    {
        // Kept rather than dropped: a teacher planning a year wants to see
        // where the exam sits, even though no unit content goes on it.
        var timetable = Parse();
        Assert.DoesNotContain(timetable.Meetings, m => m.Date == new DateOnly(2027, 6, 20));
        Assert.Contains(timetable.NonTeachingDays, d => d.Label == "Exam");
        Assert.Contains(timetable.NonTeachingDays, d => d.Label == "Closing");
    }

    [Fact]
    public void ModBreaksAndIntersessionsAreNotClasses()
    {
        var timetable = Parse("A");
        Assert.Equal(2, timetable.Meetings.Count);
        Assert.Equal(new[] { "MB", "INT", "Exam" },
            timetable.NonTeachingDays.Select(d => d.Label));
    }

    [Fact]
    public void AnUnknownBlockIsRefusedAndTheRealOnesAreNamed()
    {
        var refusal = Assert.Throws<AssistRefusal>(() => Parse("Z"));
        // Not "block Z" — the label might be a period, a colour or a room.
        Assert.Equal("That timetable has no “Z”. It has A, B, F.", refusal.Message);
    }

    [Fact]
    public void SomethingThatIsNotATimetableIsRefusedPlainly()
    {
        var refusal = Assert.Throws<AssistRefusal>(() => Timetable.Parse("name,email\nRuss,r@x.ca\n", "F", 2026));
        Assert.Contains("doesn’t look like a timetable", refusal.Message);
    }

    [Fact]
    public void QuotedCellsWithCommasAndNewlinesDoNotShiftTheColumns()
    {
        // Row 3 of the real sheet is a multi-line quoted instruction block.
        Assert.Equal(6, Parse().Meetings.Count);
    }

    // ---- Other schools, other sheets --------------------------------------

    /// <summary>Every date style, written as the same three days.</summary>
    [Theory]
    [InlineData("Oct-13,Oct-14,Oct-16", "month name and day")]
    [InlineData("13-Oct,14-Oct,16-Oct", "day and month name")]
    [InlineData("October 13,October 14,October 16", "month name and day")]
    [InlineData("2026-10-13,2026-10-14,2026-10-16", "year-month-day")]
    [InlineData("10/13/2026,10/14/2026,10/16/2026", "month/day/year")]
    [InlineData("13/10/2026,14/10/2026,16/10/2026", "day/month/year")]
    [InlineData("Oct 13, 2026|Oct 14, 2026|Oct 16, 2026", "month name, day, year")]
    [InlineData("13 October 2026|14 October 2026|16 October 2026", "day, month name, year")]
    public void AnySensibleDateFormatIsRead(string dates, string expectedStyle)
    {
        var days = dates.Split(dates.Contains('|') ? '|' : ',');
        string sheet = "P,\n" + string.Join("", days.Select((d, i) => $"\"{d}\",{i + 1}\n"));

        var timetable = Timetable.Parse(sheet, "P", 2026);

        Assert.Equal(expectedStyle, timetable.DateFormat);
        Assert.Equal(new DateOnly(2026, 10, 13), timetable.Meetings[0].Date);
        Assert.Equal(new DateOnly(2026, 10, 16), timetable.Meetings[2].Date);
    }

    [Fact]
    public void AnAmbiguousNumericDateIsSettledByTheWholeColumn()
    {
        // "05/06" alone could be either. Read as month/day the column runs
        // May → June → July; read as day/month it would run May → back to
        // February, which needs a year rollover. Fewest rollovers wins.
        var timetable = Timetable.Parse("P,\n05/06,1\n06/10,2\n07/02,3\n", "P", 2026);

        Assert.Equal("month/day", timetable.DateFormat);
        Assert.Equal(new DateOnly(2026, 5, 6), timetable.Meetings[0].Date);
    }

    [Fact]
    public void ADayFirstColumnIsRecognisedFromAValueOverTwelve()
    {
        var timetable = Timetable.Parse("P,\n13/05,1\n20/05,2\n", "P", 2026);
        Assert.Equal("day/month", timetable.DateFormat);
        Assert.Equal(new DateOnly(2026, 5, 13), timetable.Meetings[0].Date);
    }

    [Theory]
    [InlineData("Block F")]
    [InlineData("Period 3")]
    [InlineData("1A")]
    [InlineData("Green")]
    public void LabelsDoNotHaveToBeSingleLetters(string label)
    {
        string sheet = $"\"{label}\",\nOct-13,1\nOct-14,2\n";
        Assert.Equal(2, Timetable.Parse(sheet, label, 2026).Meetings.Count);
    }

    [Fact]
    public void ALabelMatchesWithOrWithoutTheWordBlock()
    {
        // A teacher says "F"; the sheet says "Block F". Same room.
        string sheet = "Block F,\nOct-13,1\nOct-14,2\n";
        Assert.Equal(2, Timetable.Parse(sheet, "F", 2026).Meetings.Count);
        Assert.Equal(2, Timetable.Parse(sheet, "block f", 2026).Meetings.Count);
    }

    [Fact]
    public void ASheetWithNoNumbersColumnStillWorks()
    {
        // Just dates under each label. Every dated row is a meeting, numbered
        // in the order it appears.
        var timetable = Timetable.Parse("A,B\nOct-13,Oct-14\nOct-20,Oct-21\n", "B", 2026);

        Assert.Equal(2, timetable.Meetings.Count);
        Assert.Equal(1, timetable.Meetings[0].Number);
        Assert.Equal(new DateOnly(2026, 10, 14), timetable.Meetings[0].Date);
        Assert.Empty(timetable.NonTeachingDays);
    }

    [Fact]
    public void TheHeaderIsFoundBelowWhateverPreambleTheSheetCarries()
    {
        string sheet =
            ",,\n" +
            "St Somewhere Secondary — 2026/27 timetable,,\n" +
            "\"Notes:\n- copy the column you need\",,\n" +
            ",,\n" +
            "Block A,,Block F\n" +
            "Sep-8,1,Oct-13\n" +
            "Sep-9,2,Oct-14\n";
        var timetable = Timetable.Parse(sheet, "F", 2026);
        Assert.Equal(2, timetable.Meetings.Count);
    }

    [Fact]
    public void AColumnWrittenInsideOutIsRefusedRatherThanHalfRead()
    {
        // Mixed formats cannot be read reliably, and quietly dropping the rows
        // that do not fit would produce a plausible, wrong timetable.
        var refusal = Assert.Throws<AssistRefusal>(
            () => Timetable.Parse("P,\nOct-13,1\n2026-10-14,2\n", "P", 2026));
        Assert.Contains("aren’t all written the same way", refusal.Message);
    }

    // ---- The academic year -----------------------------------------------

    [Theory]
    [InlineData(2026, 8, 13, 2026)]   // August: the new year has begun
    [InlineData(2026, 10, 1, 2026)]
    [InlineData(2027, 3, 15, 2026)]   // March: still the year that started in 2026
    [InlineData(2027, 7, 31, 2026)]
    [InlineData(2027, 8, 1, 2027)]
    public void TheAcademicYearIsNamedForTheCalendarYearItStartsIn(int y, int m, int d, int expected) =>
        Assert.Equal(expected, Timetable.AcademicYearStarting(new DateOnly(y, m, d)));

    // ---- The first day of class ------------------------------------------

    [Fact]
    public void AFirstDayOfClassTrimsTheMeetingsBeforeIt()
    {
        // A block runs the whole year; a section of a course does not span
        // semesters, so one starting in February uses the back half of it.
        var timetable = Parse().From(new DateOnly(2027, 2, 1));

        Assert.Equal(2, timetable.Meetings.Count);
        Assert.Equal(new DateOnly(2027, 2, 8), timetable.Meetings[0].Date);
        // Numbers stay as the sheet has them, so a teacher reading the
        // timetable and a plan saying "meeting 5" mean the same day.
        Assert.Equal(5, timetable.Meetings[0].Number);
    }

    [Fact]
    public void AFirstDayAfterEveryMeetingIsRefusedWithTheRangeThatExists()
    {
        var refusal = Assert.Throws<AssistRefusal>(() => Parse().From(new DateOnly(2030, 1, 1)));
        Assert.Contains("has no class meetings on or after 2030-01-01", refusal.Message);
        Assert.Contains("It runs 2026-10-13 to 2027-06-11.", refusal.Message);
    }

    [Fact]
    public void TrimmingAlsoDropsTheNonTeachingDaysBeforeTheFirstDay()
    {
        var timetable = Parse().From(new DateOnly(2027, 2, 1));
        Assert.DoesNotContain(timetable.NonTeachingDays, d => d.Date < new DateOnly(2027, 2, 1));
    }
}

/// <summary>Rolling a course's classes onto a timetable.</summary>
public class ReDateTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("plantoir-redate").FullName;

    private const string Sheet =
        "A,,F,,\n" +
        "Sep-8,1,Oct-13,1,\n" +
        "Sep-9,2,Oct-20,2,\n" +
        "Sep-10,3,Oct-27,3,\n" +
        "Sep-11,4,Nov-3,4,\n";

    public ReDateTests()
    {
        File.WriteAllText(Path.Combine(_folder, "preview.ps1"), "# marker");
        string directory = Path.Combine(_folder, "courses", "ICS3U");
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "course_config.json"),
            """
            {
              "course_code": "ICS3U",
              "course_name": "Computer Science",
              "num_sections": 1,
              "per_section_folders": ["All Classes"],
              "section_numbers": [1]
            }
            """);
    }

    public void Dispose()
    {
        try { Directory.Delete(_folder, recursive: true); } catch { }
        GC.SuppressFinalize(this);
    }

    private AssistWorkspace Open() => new(_folder, new FakeLauncher());
    private static Timetable Block() => Timetable.Parse(Sheet, "F", 2026);

    private void Class(string title, string date, string body = "Body.") =>
        Write($"section1/All Classes/{title}.md", $"publish: true\ncreated: {date}T07:00:00.000-0400", body);

    private void Material(string path, string date, string body = "Body.") =>
        Write(path, $"publishForSection1: true\ncreatedSection1: {date}T08:00:00.000-0500", body);

    private void Write(string relative, string frontmatter, string body)
    {
        string full = Path.Combine(_folder, "courses", "ICS3U",
            relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, $"---\n{frontmatter}\n---\n{body}\n");
    }

    /// <summary>The course says this folder holds its curriculum, whatever the folder is called (#614).</summary>
    private void DeclareCurriculumFolder(string name)
    {
        string path = Path.Combine(_folder, "courses", "ICS3U", "course_config.json");
        var config = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        config["curriculum_folders"] = new System.Text.Json.Nodes.JsonArray(name);
        File.WriteAllText(path, config.ToJsonString());
    }

    private string Read(string relative) =>
        File.ReadAllText(Path.Combine(_folder, "courses", "ICS3U",
            relative.Replace('/', Path.DirectorySeparatorChar)));

    /// <summary>A timetable given with the call is taken by position, as the
    /// dates on file are: two classes and four meetings take the first two.</summary>
    [Fact]
    public void ATimetableGivenWithTheCallIsTakenByPosition()
    {
        Class("Unit 1, Day 1", "2026-09-08");
        Class("Unit 1, Day 2", "2026-09-09");

        var plan = Open().PlanReDate("ICS3U", 1, Block(), Array.Empty<string>(), Array.Empty<int>());

        Assert.Equal(new DateOnly(2026, 10, 13), plan.Dates[0].New);
        Assert.Equal(new DateOnly(2026, 10, 20), plan.Dates[1].New);
        Assert.Equal(2, plan.SpareDates);
    }

    /// <summary>An outside assistant's re-date writes its whole timetable down as
    /// the dates on file, so the teacher's next Re-date Classes… goes by those: it
    /// must find every class already on its day. MUST FAIL with the classes spread
    /// over the timetable that came with the call (#1118 review, M2).</summary>
    [Fact]
    public void AnOrdinaryReDateAfterATimetableWasGivenMovesNothing()
    {
        Class("Unit 1, Day 1", "2025-09-08");
        Class("Unit 1, Day 2", "2025-09-09");
        var workspace = Open();
        workspace.ApplyReDate(workspace.PlanReDate("ICS3U", 1, Block(), Array.Empty<string>(), Array.Empty<int>()));

        var onFile = TimetableMemory.Read(_folder, "ICS3U", 1)!;
        Assert.Equal(4, onFile.Dates.Count);
        var next = workspace.PlanReDate("ICS3U", 1, Timetable.FromDates(onFile.Dates, onFile.Source),
            Array.Empty<string>(), Array.Empty<int>());

        Assert.Empty(next.Changing);
    }

    /// <summary>A sheet that lists a day twice, or out of order, gives its
    /// distinct days in date order, as the mac's list of dates does, and as they
    /// are written down: so the next re-date moves nothing. MUST FAIL with the
    /// sheet's rows taken as they come (#1118 re-review, R1).</summary>
    [Fact]
    public void ADayListedTwiceIsOneClassDay()
    {
        Class("Unit 1, Day 1", "2025-09-08");
        Class("Unit 1, Day 2", "2025-09-09");
        Class("Unit 1, Day 3", "2025-09-10");
        var workspace = Open();
        var sheet = Timetable.FromDates(new DateOnly[] { new(2026, 10, 20), new(2026, 10, 13), new(2026, 10, 13) }, "a sheet");

        var plan = workspace.PlanReDate("ICS3U", 1, sheet, Array.Empty<string>(), Array.Empty<int>());

        Assert.Equal(new DateOnly[] { new(2026, 10, 13), new(2026, 10, 20), new(2026, 10, 20) }, plan.Dates.Select(d => d.New));
        Assert.Equal(1, plan.Overflowing);
        Assert.Equal(0, plan.SpareDates);
        Assert.Equal("Unit 1, Day 3", Assert.Single(plan.Dates, d => d.Unpublishes).Title);
        workspace.ApplyReDate(plan);
        var onFile = TimetableMemory.Read(_folder, "ICS3U", 1)!;
        Assert.Empty(workspace.PlanReDate("ICS3U", 1, Timetable.FromDates(onFile.Dates, onFile.Source),
            Array.Empty<string>(), Array.Empty<int>()).Changing);
    }

    /// <summary>Re-dating one class leaves a page an earlier class uses first on
    /// its day, and the year-round pages on the first day of class: the classes
    /// not in the call still count, at the dates they have. A page only the moved
    /// class uses goes with it. MUST FAIL with only the classes in the call walked
    /// (#1118 review, M3).</summary>
    [Fact]
    public void ReDatingOneClassLeavesWhatAnEarlierClassUsesFirst()
    {
        Class("Unit 1, Day 1", "2026-10-13", "[[Variables]]");
        Class("Unit 3, Day 1", "2026-10-27", "Again: [[Variables]]. New: [[Loops]]");
        Material("Concepts/Variables.md", "2026-10-13");
        Material("Concepts/Loops.md", "2026-10-27");
        Write("section1/Key Links.md", "publish: true\ncreated: 2026-10-13T07:00:00.000-0400", "Links.");

        var plan = Open().PlanReDate("ICS3U", 1, Block(), new[] { "Unit 3, Day 1" }, new[] { 4 });

        var moved = plan.Changing.ToDictionary(d => d.Title, d => d.New);
        Assert.Equal(new DateOnly(2026, 11, 3), moved["Unit 3, Day 1"]);
        Assert.Equal(new DateOnly(2026, 11, 3), moved["Loops"]);
        Assert.Equal(2, moved.Count);
    }

    /// <summary>A class not in the call that still carries last year's date is
    /// not an earlier class of this year: it keeps neither the shared page nor
    /// the first day of class back on last year.</summary>
    [Fact]
    public void AClassLeftOnLastYearsDateHoldsNothingBack()
    {
        Class("Unit 1, Day 1", "2025-09-08", "[[Variables]]");
        Class("Unit 1, Day 2", "2025-09-09", "[[Variables]]");
        Material("Concepts/Variables.md", "2025-09-08");
        Write("section1/Key Links.md", "publish: true\ncreated: 2025-09-08T07:00:00.000-0400", "Links.");

        var plan = Open().PlanReDate("ICS3U", 1, Block(), new[] { "Unit 1, Day 2" }, new[] { 1 });

        var moved = plan.Changing.ToDictionary(d => d.Title, d => d.New);
        Assert.Equal(new DateOnly(2026, 10, 13), moved["Variables"]);
        Assert.Equal(new DateOnly(2026, 10, 13), moved["Key Links"]);
    }

    [Fact]
    public void AnExplicitAssignmentIsTakenAsGiven()
    {
        // Which lesson lands on which day is a judgement about content, so the
        // caller has to be able to overrule the order.
        Class("Unit 1, Day 1", "2026-09-08");
        Class("Unit 1, Day 2", "2026-09-09");

        var plan = Open().PlanReDate("ICS3U", 1, Block(),
            new[] { "Unit 1, Day 1", "Unit 1, Day 2" }, new[] { 1, 2 });

        Assert.Equal(new DateOnly(2026, 10, 13), plan.Dates[0].New);
        Assert.Equal(new DateOnly(2026, 10, 20), plan.Dates[1].New);
    }

    [Fact]
    public void MismatchedAssignmentListsAreRefused()
    {
        Class("Unit 1, Day 1", "2026-09-08");
        var refusal = Assert.Throws<AssistRefusal>(() => Open().PlanReDate("ICS3U", 1, Block(),
            new[] { "Unit 1, Day 1" }, new[] { 1, 2 }));
        Assert.Contains("they have to line up one for one", refusal.Message);
    }

    [Fact]
    public void AMeetingNumberThatDoesNotExistIsRefused()
    {
        Class("Unit 1, Day 1", "2026-09-08");
        var refusal = Assert.Throws<AssistRefusal>(() => Open().PlanReDate("ICS3U", 1, Block(),
            new[] { "Unit 1, Day 1" }, new[] { 99 }));
        Assert.Equal("Block F has no meeting 99. It runs 1 to 4.", refusal.Message);
    }

    /// <summary>A page a class brings takes the class's DAY, as on the mac and
    /// as publishing dates it (class-planning.json, datingPagesAClassBrings), not
    /// the class's shift: a class already right left its page on the old date (#1118).</summary>
    [Fact]
    public void APageAClassBringsTakesTheClasssDay()
    {
        Class("Unit 1, Day 1", "2026-09-08", "Concept: [[Variables]]");
        Material("Concepts/Variables.md", "2026-09-05");

        var plan = Open().PlanReDate("ICS3U", 1, Block(), new[] { "Unit 1, Day 1" }, new[] { 1 });

        var moved = Assert.Single(plan.Materials);
        Assert.Equal("Variables", moved.Title);
        Assert.Equal(new DateOnly(2026, 10, 13), moved.New);
        Assert.Equal("createdSection1", moved.FrontmatterKey);
    }

    private static Timetable OnFile(params DateOnly[] dates) => Timetable.FromDates(dates, "typed in by hand");
    private Plantoir.Core.Assist.ReDatePlan PlanOntoTheDatesOnFile(params DateOnly[] dates) =>
        Open().PlanReDate("ICS3U", 1, OnFile(dates), Array.Empty<string>(), Array.Empty<int>());

    /// <summary>The first class takes the first date on file, the second the
    /// second, and what is over is left at the end (the mac's "Position, and only
    /// position"). MUST FAIL with the classes spread across the dates.</summary>
    [Fact]
    public void ClassesTakeTheDatesOnFileByPosition()
    {
        Class("Unit 1, Day 1", "2025-09-08");
        Class("Unit 1, Day 2", "2025-09-09");

        var plan = PlanOntoTheDatesOnFile(new(2026, 9, 8), new(2026, 9, 10), new(2026, 9, 14), new(2026, 9, 16));

        Assert.Equal(new[] { new DateOnly(2026, 9, 8), new DateOnly(2026, 9, 10) }, plan.Dates.Select(d => d.New));
        Assert.Equal(new DateOnly(2026, 9, 10), plan.LastDay);
        Assert.Equal(2, plan.SpareDates);
    }

    /// <summary>By unit and day, Day 10 after Day 2, and a class with no number
    /// keeps its date (class-planning.json, numberedClassOrder).</summary>
    [Fact]
    public void ClassesAreTakenByUnitAndDayAndOneWithNoNumberIsLeftAlone()
    {
        Class("Unit 1, Day 10", "2025-01-01");
        Class("Unit 1, Day 2", "2025-02-01");
        Class("Unit 2, Day 1", "2024-01-01");
        Class("Field Trip", "2025-01-15");

        var plan = PlanOntoTheDatesOnFile(new(2026, 9, 8), new(2026, 9, 10), new(2026, 9, 14));

        Assert.Equal(new[] { "Unit 1, Day 2", "Unit 1, Day 10", "Unit 2, Day 1" }, plan.Dates.Select(d => d.Title));
        Assert.DoesNotContain(plan.Changing, d => d.Title == "Field Trip");
        Assert.Equal(0, plan.Overflowing);
    }

    [Fact]
    public void ASectionWithNoNumberedClassHasNothingToReDate()
    {
        Class("Field Trip", "2025-01-15");
        var refusal = Assert.Throws<AssistRefusal>(() => PlanOntoTheDatesOnFile(new DateOnly(2026, 9, 8)));
        Assert.Equal(AssistWording.NoNumberedClassPagesToReDate("ICS3U", 1), refusal.Message);
    }

    /// <summary>The earliest class claims a shared page, through a page it links
    /// to as well; the walk stops at a class; a page with no date yet is dated; and
    /// the card names the class that brings each.</summary>
    [Fact]
    public void WhatAClassBringsIsFollowedThroughPagesAndStopsAtAClass()
    {
        Class("Unit 1, Day 1", "2025-09-08", "[[Variables]] then [[Unit 1, Day 2]]");
        Class("Unit 1, Day 2", "2025-09-09", "[[Variables]] and [[Loops]]");
        Material("Concepts/Variables.md", "2025-09-08", "[[Naming]]");
        Write("Concepts/Naming.md", "publishForSection1: true", "Body.");
        Material("Concepts/Loops.md", "2025-09-08");

        var plan = PlanOntoTheDatesOnFile(new(2026, 9, 8), new(2026, 9, 10));

        var brought = plan.Moves.Where(m => m.Reason == ReDateReason.BroughtBy)
            .ToDictionary(m => m.Title, m => (m.To, m.ClassTitle));
        Assert.Equal((new DateOnly(2026, 9, 8), "Unit 1, Day 1"), brought["Variables"]);
        Assert.Equal((new DateOnly(2026, 9, 8), "Unit 1, Day 1"), brought["Naming"]);
        Assert.Equal((new DateOnly(2026, 9, 10), "Unit 1, Day 2"), brought["Loops"]);
        Assert.Equal(3, brought.Count);
    }

    /// <summary>A page Key Links points at stays with the first day of class
    /// though a later class links to it, already there or not.</summary>
    [Theory]
    [InlineData("2025-08-01")]
    [InlineData("2026-09-08")]
    public void APageKeyLinksPointsAtIsNotClaimedByAClass(string dated)
    {
        Class("Unit 1, Day 1", "2025-09-08");
        Class("Unit 1, Day 2", "2025-09-09", "[[How Marks Work]]");
        Write("section1/Key Links.md", "publish: true\ncreated: 2025-08-01T07:00:00.000-0400", "- [[How Marks Work]]");
        Material("Setup/How Marks Work.md", dated);
        var workspace = Open();

        workspace.ApplyReDate(workspace.PlanReDate("ICS3U", 1, OnFile(new(2026, 9, 8), new(2026, 9, 10)),
            Array.Empty<string>(), Array.Empty<int>()));

        Assert.Contains("createdSection1: 2026-09-08", Read("Setup/How Marks Work.md"));
    }

    /// <summary>Key Links and what it points at belong to the start of the year,
    /// not to a lesson. The section's front page is not among them, as on the mac:
    /// its own rule dates it once the classes are written. Nor is a curriculum
    /// page, even one Key Links points at (ruling 190). MUST FAIL with the front
    /// page or a curriculum page moved and counted (#1118).</summary>
    [Fact]
    public void TheYearRoundPagesMoveToTheFirstDayOfClass()
    {
        Class("Unit 1, Day 1", "2026-09-08");
        Class("Unit 1, Day 2", "2026-09-09");
        Write("section1/index.md", "draft: false\ncreated: 2025-08-01T07:00:00.000-0400", "# Most Recent Class");
        Write("section1/Key Links.md", "draft: false\ncreated: 2025-08-01T07:00:00.000-0400",
              "- [[How Marks Work]]\n- [[A1.2]]");
        Material("Setup/How Marks Work.md", "2025-08-01");
        Material("Ontario Curriculum/A1.1.md", "2025-08-01");
        Material("Ontario Curriculum/A1.2.md", "2025-08-01");

        var plan = Open().PlanReDate("ICS3U", 1, Block(),
            new[] { "Unit 1, Day 1", "Unit 1, Day 2" }, new[] { 1, 2 });

        // Block F's meeting 1 is 2026-10-13 — the first day of class.
        var moved = plan.Reference.ToDictionary(r => r.Title, r => r.New);
        Assert.False(moved.ContainsKey("index"), "the front page is dated by its own rule, never by the plan");
        Assert.Equal(new DateOnly(2026, 10, 13), moved["Key Links"]);
        Assert.Equal(new DateOnly(2026, 10, 13), moved["How Marks Work"]);
        Assert.Equal(2, moved.Count);
    }

    /// <summary>The plan says curriculum pages are left alone, and they are: one
    /// a class links to, one reached through a page the class uses, one nothing
    /// links to, and one in a folder the course only declares. None is planned,
    /// none is written, and none is reported as a date problem: the build dates
    /// them on the site (ruling 190, #1118). MUST FAIL with curriculum pages
    /// among the year-round pages, brought by a class, or audited.</summary>
    [Fact]
    public void AReDateLeavesCurriculumPagesAloneAsItsPlanSays()
    {
        Class("Unit 1, Day 1", "2026-09-08", "[[A1.1]] and [[Worksheet]]");
        Material("Concepts/Worksheet.md", "2026-09-08", "[[A1.2]] and [[B1.1]]");
        string[] curriculum =
        {
            "Ontario Curriculum/A1.1.md", "Ontario Curriculum/A1.2.md",
            "Ontario Curriculum/A1.3.md", "Expectations/B1.1.md",
        };
        foreach (string page in curriculum) Material(page, "2025-08-01");
        DeclareCurriculumFolder("Expectations");
        var before = curriculum.ToDictionary(page => page, Read);
        var workspace = Open();

        var plan = workspace.PlanReDate("ICS3U", 1, Block(), new[] { "Unit 1, Day 1" }, new[] { 1 });

        Assert.Equal(new[] { "Unit 1, Day 1", "Worksheet" }, plan.Changing.Select(each => each.Title).Order());
        Assert.Contains("Curriculum pages are left alone", plan.Describe());
        Assert.Empty(plan.Problems);

        var result = workspace.ApplyReDate(plan);

        Assert.StartsWith("Re-dated 1 class and 1 page they use.", result.Message);
        foreach (string page in curriculum) Assert.Equal(before[page], Read(page));
    }

    [Fact]
    public void CurriculumIsFoundWhateverTheFolderIsCalled()
    {
        // A real course has "Ontario Curriculum" and "College Board
        // Curriculum", not "Curriculum" — matching the literal name would
        // miss every page in it.
        Assert.True(AssistWorkspace.IsCurriculum(@"C:\c", @"C:\c\Ontario Curriculum\A1.1.md", Array.Empty<string>()));
        Assert.True(AssistWorkspace.IsCurriculum(@"C:\c", @"C:\c\College Board Curriculum\U1.md", Array.Empty<string>()));
        Assert.True(AssistWorkspace.IsCurriculum(@"C:\c", @"C:\c\Curriculum\index.md", Array.Empty<string>()));
        Assert.False(AssistWorkspace.IsCurriculum(@"C:\c", @"C:\c\Concepts\Recursion.md", Array.Empty<string>()));
        // The FILE name never counts — only folders.
        Assert.False(AssistWorkspace.IsCurriculum(@"C:\c", @"C:\c\Setup\Curriculum Notes.md", Array.Empty<string>()));
    }

    [Fact]
    public async Task ApplyingARolloverWritesTheFrontPagesNewDate()
    {
        Class("Unit 1, Day 1", "2026-09-08");
        Write("section1/index.md", "draft: false\ncreated: 2025-08-01T07:00:00.000-0400", "# Most Recent Class");
        var workspace = Open();

        workspace.ApplyReDate(workspace.PlanReDate("ICS3U", 1, Block(),
            new[] { "Unit 1, Day 1" }, new[] { 1 }));

        Assert.Contains("created: 2026-10-13", Read("section1/index.md"));
        Assert.Contains("# Most Recent Class", Read("section1/index.md"));   // body untouched
        await Task.CompletedTask;
    }

    /// <summary>A folder's landing page that Key Links points at is left alone, as
    /// on the mac, though the link leads to it. MUST FAIL with landing pages taken
    /// for year-round pages (#1118 re-review, R3).</summary>
    [Fact]
    public void AFoldersLandingPageKeyLinksPointsAtIsLeftAlone()
    {
        Class("Unit 1, Day 1", "2026-09-08");
        Write("section1/Key Links.md", "publish: true\ncreated: 2025-08-01T07:00:00.000-0400", "- [[Setup/index]]");
        Material("Setup/index.md", "2025-08-01");
        string course = Path.Combine(_folder, "courses", "ICS3U");
        var leadsTo = Assert.Single(WikiLinks.Resolve(WikiLinks.PageLinks("- [[Setup/index]]"), course, 1,
            Path.Combine(course, "section1", "Key Links.md")));
        Assert.Equal(LinkOutcome.Resolved, leadsTo.Outcome);

        var plan = Open().PlanReDate("ICS3U", 1, Block(), new[] { "Unit 1, Day 1" }, new[] { 1 });

        Assert.Equal("Key Links", Assert.Single(plan.Reference).Title);
    }

    /// <summary>With no class published the front page's rule has nothing to
    /// say, so a re-date leaves its date alone, as the mac's does.</summary>
    [Fact]
    public void WithNoClassPublishedTheFrontPageKeepsItsDate()
    {
        Write("section1/All Classes/Unit 1, Day 1.md", "publish: false\ncreated: 2026-09-08T07:00:00.000-0400", "Body.");
        Write("section1/index.md", "draft: false\ncreated: 2025-08-01T07:00:00.000-0400", "# Most Recent Class");
        var workspace = Open();

        workspace.ApplyReDate(workspace.PlanReDate("ICS3U", 1, Block(), new[] { "Unit 1, Day 1" }, new[] { 1 }));

        Assert.Contains("created: 2026-10-13", Read("section1/All Classes/Unit 1, Day 1.md"));
        Assert.Contains("created: 2025-08-01", Read("section1/index.md"));
    }

    [Fact]
    public void AMaterialNoClassLinksToIsLeftAloneAndReported()
    {
        Class("Unit 1, Day 1", "2026-09-08");
        Material("Concepts/Astronomy.md", "2026-09-05");

        var plan = Open().PlanReDate("ICS3U", 1, Block(), new[] { "Unit 1, Day 1" }, new[] { 1 });

        Assert.Empty(plan.Materials);
        Assert.Contains(plan.Problems, p => p.Contains("No class links to") && p.Contains("Astronomy"));
    }

    [Fact]
    public void ApplyingKeepsTheTimeOfDayAndOffsetThePageAlreadyHad()
    {
        // A re-date is about which DAY a lesson falls on. Rewriting 07:00 to
        // midnight would change how same-day pages sort.
        Class("Unit 1, Day 1", "2026-09-08", "Concept: [[Variables]]");
        Material("Concepts/Variables.md", "2026-09-08");
        var workspace = Open();

        var result = workspace.ApplyReDate(
            workspace.PlanReDate("ICS3U", 1, Block(), new[] { "Unit 1, Day 1" }, new[] { 1 }));

        Assert.True(result.Succeeded);
        Assert.NotNull(result.BackupPath);
        Assert.Contains("created: 2026-10-13T07:00:00.000-0400", Read("section1/All Classes/Unit 1, Day 1.md"));
        Assert.Contains("createdSection1: 2026-10-13T08:00:00.000-0500", Read("Concepts/Variables.md"));
    }

    [Fact]
    public void TheResultCountsClassesAndTheirMaterialsSeparately()
    {
        // "Moved 91 classes" when 26 classes and 65 materials moved is a
        // sentence a teacher would rightly query.
        Class("Unit 1, Day 1", "2026-09-08", "Concept: [[Variables]]");
        Material("Concepts/Variables.md", "2026-09-08");
        var workspace = Open();

        var result = workspace.ApplyReDate(
            workspace.PlanReDate("ICS3U", 1, Block(), new[] { "Unit 1, Day 1" }, new[] { 1 }));

        Assert.StartsWith("Re-dated 1 class and 1 page they use.", result.Message);
    }

    [Fact]
    public void ApplyingLeavesEveryOtherFrontmatterLineAlone()
    {
        Class("Unit 1, Day 1", "2026-09-08");
        var workspace = Open();
        workspace.ApplyReDate(workspace.PlanReDate("ICS3U", 1, Block(), new[] { "Unit 1, Day 1" }, new[] { 1 }));
        Assert.Contains("publish: true", Read("section1/All Classes/Unit 1, Day 1.md"));
    }

    [Fact]
    public void ClassesFiledOutOfOrderAreReported()
    {
        Class("Unit 1, Day 1", "2026-09-08");
        Class("Unit 1, Day 2", "2026-09-09");

        // Deliberately backwards: Day 2 onto the earlier meeting.
        var plan = Open().PlanReDate("ICS3U", 1, Block(),
            new[] { "Unit 1, Day 1", "Unit 1, Day 2" }, new[] { 2, 1 });

        Assert.Contains(plan.Problems, p => p.Contains("dated BEFORE") && p.Contains("out of order"));
    }

    [Fact]
    public void TwoClassesOnOneDayAreReported()
    {
        Class("Unit 1, Day 1", "2026-09-08");
        Class("Unit 1, Day 2", "2026-09-09");

        var plan = Open().PlanReDate("ICS3U", 1, Block(),
            new[] { "Unit 1, Day 1", "Unit 1, Day 2" }, new[] { 1, 1 });

        Assert.Contains(plan.Problems, p => p.Contains("classes share 2026-10-13"));
    }

    /// <summary>A page duplicated for a new lesson whose date was never changed
    /// joins its class, so the plan leaves nothing stranded to report.</summary>
    [Fact]
    public void AMaterialStrandedFarFromItsClassJoinsIt()
    {
        Class("Unit 1, Day 1", "2026-09-08", "Concept: [[Variables]]");
        Material("Concepts/Variables.md", "2026-02-01");

        var plan = Open().PlanReDate("ICS3U", 1, Block(), new[] { "Unit 1, Day 1" }, new[] { 1 });

        Assert.Equal(new DateOnly(2026, 10, 13), Assert.Single(plan.Materials).New);
        Assert.DoesNotContain(plan.Problems, p => p.Contains("no class that links to it falls near that date"));
    }

    // ---- Bringing materials into date ------------------------------------

    [Fact]
    public void SyncingBringsALessonsMaterialsToItsOwnDate()
    {
        // The fix that belongs next to the audit: told "Unit 1, Day 1 is dated
        // October but links to a page dated February", the teacher can say
        // "yes, fix that" without opening the files.
        Class("Unit 1, Day 1", "2026-10-13", "Concept: [[Variables]]");
        Material("Concepts/Variables.md", "2026-02-01");

        var plan = Open().PlanSyncDates("ICS3U", 1, new[] { "Unit 1, Day 1" });

        var moved = Assert.Single(plan.Changing);
        Assert.Equal("Variables", moved.Title);
        Assert.Equal(new DateOnly(2026, 10, 13), moved.New);
    }

    [Fact]
    public void SyncingUsesTheEarliestClassThatLinksToAPage()
    {
        // The build's own rule: a shared page belongs to the lesson that
        // introduced it, not the one that revisited it.
        Class("Unit 1, Day 1", "2026-10-13", "Concept: [[Variables]]");
        Class("Unit 1, Day 4", "2026-11-03", "Revisit: [[Variables]]");
        Material("Concepts/Variables.md", "2026-02-01");

        var plan = Open().PlanSyncDates("ICS3U", 1, Array.Empty<string>());

        Assert.Equal(new DateOnly(2026, 10, 13), Assert.Single(plan.Changing).New);
    }

    [Fact]
    public void SyncingScopedToOneClassUsesThatClassEvenIfAnEarlierOneLinksToo()
    {
        Class("Unit 1, Day 1", "2026-10-13", "Concept: [[Variables]]");
        Class("Unit 1, Day 4", "2026-11-03", "Revisit: [[Variables]]");
        Material("Concepts/Variables.md", "2026-02-01");

        var plan = Open().PlanSyncDates("ICS3U", 1, new[] { "Unit 1, Day 4" });

        Assert.Equal(new DateOnly(2026, 11, 3), Assert.Single(plan.Changing).New);
    }

    /// <summary>
    /// #899 W7b1: Bring Pages into Date is ONE step under Windows' own key
    /// syncPageDates (the mac has no such action), each moved page an op, no
    /// recompute (it never rewrote the front page); a page that cannot be
    /// written stops every page, said as "Nothing was changed".
    /// </summary>
    [Fact]
    public void SyncingIsOneStepUnderWindowsOwnKey()
    {
        Class("Unit 1, Day 1", "2026-10-13", "Concept: [[Variables]] and [[Loops]]");
        Material("Concepts/Variables.md", "2026-02-01");
        Material("Concepts/Loops.md", "2026-02-01");
        string list = Path.Combine(_folder, "state-undo");
        // The built-in assistant's sync: an outside assistant's change makes no
        // step since W1 (Round 27 number 3), and the step is this test's subject.
        var workspace = new AssistWorkspace(_folder, new FakeLauncher())
        {
            UndoList = new Plantoir.Core.Undo.UndoForThisProcess(list, null),
            Surface = AssistSurface.LocalWindow,
        };
        var plan = workspace.PlanSyncDates("ICS3U", 1, new[] { "Unit 1, Day 1" });
        Assert.Equal(2, plan.Changing.Count());
        string loops = Path.Combine(_folder, "courses", "ICS3U", "Concepts", "Loops.md");
        string loopsBefore = File.ReadAllText(loops);
        File.SetAttributes(loops, FileAttributes.ReadOnly);
        try
        {
            var refused = Assert.Throws<AssistRefusal>(() => workspace.ApplySyncDates(plan));
            Assert.StartsWith("Nothing was changed: ", refused.Message);
            Assert.Contains("createdSection1: 2026-02-01", Read("Concepts/Variables.md"));
            Assert.Equal(loopsBefore, File.ReadAllText(loops));
        }
        finally { File.SetAttributes(loops, FileAttributes.Normal); }

        workspace.ApplySyncDates(plan);

        // The refused try above is begun and closed "failed" by the door; the
        // one APPLIED step is this sync's.
        var step = Assert.Single(WindowsActionsOnTheMacFixture.AppliedBegins(list))["step"]!;
        Assert.Equal("syncPageDates", (string?)step["action"]!["key"]);
        var kinds = new List<string>();
        foreach (var op in step["ops"]!.AsArray()) kinds.Add((string)op!["kind"]!);
        Assert.Equal(2, kinds.Count);
        Assert.DoesNotContain("recompute", kinds);
        Assert.Contains("createdSection1: 2026-10-13", Read("Concepts/Loops.md"));
    }

    /// <summary>
    /// #899 W7b2-10 (review 1 L3): Bring Pages into Date when every page
    /// already carries its class's date changes nothing, so it makes no step
    /// and writes nothing, not even its backup.
    /// </summary>
    [Fact]
    public void SyncingPagesAlreadyInDateMakesNoStepAndNoWrite()
    {
        Class("Unit 1, Day 1", "2026-10-13", "Concept: [[Loops]]");
        Material("Concepts/Loops.md", "2026-10-13");
        string list = Path.Combine(_folder, "state-undo");
        var workspace = new AssistWorkspace(_folder, new FakeLauncher())
        {
            UndoList = new Plantoir.Core.Undo.UndoForThisProcess(list, null),
        };
        List<string> before = WindowsActionsOnTheMacFixture.EveryFileBut(_folder, list);

        var plan = workspace.PlanSyncDates("ICS3U", 1, new[] { "Unit 1, Day 1" });
        Assert.Empty(plan.Changing);
        workspace.ApplySyncDates(plan);

        Assert.Equal(0, WindowsActionsOnTheMacFixture.Begins(list));
        Assert.Equal(before, WindowsActionsOnTheMacFixture.EveryFileBut(_folder, list));
    }

    /// <summary>
    /// #899 W7b1 review 1, MEDIUM 2: Bring Pages into Date left part way (one
    /// page moved, the next read-only, and the first cannot be put back) is
    /// said as part way, never "That couldn’t be read".
    /// </summary>
    [Fact]
    public void SyncingLeftPartWayIsSaidAsPartWay()
    {
        Class("Unit 1, Day 1", "2026-10-13", "Concept: [[Variables]] and [[Loops]]");
        Material("Concepts/Variables.md", "2026-02-01");
        Material("Concepts/Loops.md", "2026-02-01");
        // The first page stays in use, so Plantoir's own tries cannot put it back either (#1068).
        using var inUse = new EverythingStaysInUse(fileInUseAtSwap: null, putBackFailsAt: 0);
        var workspace = new AssistWorkspace(_folder, new FakeLauncher())
        {
            UndoList = new Plantoir.Core.Undo.UndoForThisProcess(Path.Combine(_folder, "state-undo"), null),
            UndoSeams = inUse.Seams,
            Patience = EverythingStaysInUse.Brief,
        };
        var plan = workspace.PlanSyncDates("ICS3U", 1, new[] { "Unit 1, Day 1" });
        // The step keeps the plan's order: the first page goes in, the second refuses.
        var changing = plan.Changing.ToList();
        Assert.Equal(2, changing.Count);
        string first = PagePaths.ResolveInside(_folder, changing[0].RelativePath);
        string second = PagePaths.ResolveInside(_folder, changing[1].RelativePath);
        File.SetAttributes(second, FileAttributes.ReadOnly);
        try
        {
            var refused = Assert.Throws<AssistRefusal>(() => workspace.ApplySyncDates(plan));
            Assert.StartsWith(AssistWording.PublishStoppedPartWay("the pages’ dates", ""), refused.Message);
            Assert.Contains("createdSection1: 2026-10-13", File.ReadAllText(first));
            Assert.Contains("createdSection1: 2026-02-01", File.ReadAllText(second));
            // The kept copy went with Plantoir's own tries, so it is not named.
            Assert.DoesNotContain(".plantoir-undo-", refused.Message);
        }
        finally { File.SetAttributes(second, FileAttributes.Normal); }
    }

    /// <summary>
    /// #1068: a change made again for a few seconds (as Re-date Classes is) and
    /// still left part way, in Plantoir's own window: the tries removed the copy
    /// kept beside the first page, so the error no longer names it.
    /// </summary>
    /// <remarks>
    /// Asked of the error itself. Bring Pages into Date makes no such tries, and
    /// the sentences of the changes that do never repeat the error's own words.
    /// </remarks>
    [Fact]
    public void AStepLeftPartWayAfterItsTriesNamesNoCopyTheyRemoved()
    {
        Class("Unit 1, Day 1", "2026-10-13");
        Class("Unit 1, Day 2", "2026-10-14");
        using var inUse = new EverythingStaysInUse(fileInUseAtSwap: null, putBackFailsAt: 0);
        var workspace = new AssistWorkspace(_folder, new FakeLauncher())
        {
            Surface = AssistSurface.LocalWindow,
            UndoList = new Plantoir.Core.Undo.UndoForThisProcess(Path.Combine(_folder, "state-undo"), null),
            UndoSeams = inUse.Seams,
            Patience = EverythingStaysInUse.Brief,
        };
        string classes = Path.Combine(_folder, "courses", "ICS3U", "section1", "All Classes");
        string first = Path.Combine(classes, "Unit 1, Day 1.md"), second = Path.Combine(classes, "Unit 1, Day 2.md");
        var step = workspace.NewUndoStep("reDateClasses", "ICS3U", 1);
        step.Write(first, step.ReadText(first).Replace("2026-10-13", "2026-10-20"));
        step.Write(second, step.ReadText(second).Replace("2026-10-14", "2026-10-21"));
        File.SetAttributes(second, FileAttributes.ReadOnly);
        try
        {
            var partWay = Assert.Throws<Plantoir.Core.Undo.UndoStepLeftPartWayException>(
                () => workspace.MakeTheUndoStep(step, tryingAgain: true));
            Assert.Contains("2026-10-20", File.ReadAllText(first));
            Assert.Contains("2026-10-14", File.ReadAllText(second));
            Assert.Empty(Directory.GetFiles(classes, ".*.plantoir-undo-*-orig"));
            Assert.Empty(partWay.KeptOriginals);
            Assert.DoesNotContain(".plantoir-undo-", partWay.Message);
        }
        finally { File.SetAttributes(second, FileAttributes.Normal); }
    }

    /// <summary>
    /// #899 W7b1 review 2, M1 and M2: the timetable a re-date writes down is
    /// a file of the re-date's ONE step, so when its pages are refused the
    /// timetable is as it was and "Nothing was changed." is true of it too
    /// (it was rewritten by a step of its own before, then said unchanged).
    /// </summary>
    [Fact]
    public void AReDateWhosePagesAreRefusedLeavesTheTimetableAsItWas()
    {
        var (workspace, plan, second, timetable, timetableBefore) = AReDateOntoANewTimetable(seams: null);
        File.SetAttributes(second, FileAttributes.ReadOnly);
        try
        {
            var refused = Assert.Throws<AssistRefusal>(() => workspace.ApplyReDate(plan));
            // The contract's sentence, naming the page and what to do (#1068, ruling 221.7).
            var wording = ContractLoader.LoadJson("shared-rules.json")["undo"]!["savesOfSeveralPages"]!["wording"]!;
            string said = wording["reDated"]!.ToString().Replace("{nouns}", "classes") + " " + wording["nothingChanged"]
                + " " + SaveThatStoppedTests.AskAgainWhenReadOnly(Path.GetFileNameWithoutExtension(second));
            Assert.Equal(said, refused.Message);
            Assert.Equal(timetableBefore, File.ReadAllBytes(timetable));
        }
        finally { File.SetAttributes(second, FileAttributes.Normal); }
        Assert.Empty(WindowsActionsOnTheMacFixture.AppliedBegins(Path.Combine(_folder, "state-undo")));
    }

    /// <summary>
    /// And one stopped part way (the first page in and not put back, the
    /// second refused) is said as part way naming the page's kept file: the
    /// timetable, after the pages in the step, is as it was, and the answer
    /// carries no sentence about a timetable's kept file.
    /// </summary>
    [Fact]
    public void AReDateStoppedPartWayLeavesTheTimetableAsItWas()
    {
        using var inUse = new EverythingStaysInUse(fileInUseAtSwap: null, putBackFailsAt: 0);
        var (workspace, plan, second, timetable, timetableBefore) = AReDateOntoANewTimetable(inUse.Seams);
        File.SetAttributes(second, FileAttributes.ReadOnly);
        try
        {
            var refused = Assert.Throws<AssistRefusal>(() => workspace.ApplyReDate(plan));
            Assert.StartsWith("Only some of the classes were re-dated. ", refused.Message);
            Assert.Equal(timetableBefore, File.ReadAllBytes(timetable));
            Assert.DoesNotContain(TimetableMemory.KeptLead, refused.Message);
            Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(timetable)!, "." + Path.GetFileName(timetable) + ".plantoir-undo-*"));
        }
        finally { File.SetAttributes(second, FileAttributes.Normal); }
    }

    /// <summary>
    /// #899 W7b1 review 3, LOW 1: a re-date refused because the hidden
    /// timetable file itself is held by another program is said in plain
    /// words naming the section's class dates, never .NET's sentence with the
    /// hidden path; the pages and the timetable are as they were.
    /// </summary>
    [Fact]
    public void AReDateWhoseTimetableIsHeldSaysTheClassDatesAndNoHiddenPath()
    {
        var (workspace, plan, second, timetable, timetableBefore) = AReDateOntoANewTimetable(seams: null);
        string first = PagePaths.ResolveInside(_folder, plan.Changing.First().RelativePath);
        byte[] firstBefore = File.ReadAllBytes(first);
        byte[] secondBefore = File.ReadAllBytes(second);
        // The conversation's copy already made, as it is for every change
        // after the first in an assistant chat: the copy reads the timetable
        // too, so without it the backup's own refusal would answer first.
        typeof(AssistWorkspace).GetMethod("BackUpOnceForThisConversation",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .Invoke(workspace, [workspace.Course("ICS3U"), 1, null]);
        AssistRefusal refused;
        using (new FileStream(timetable, FileMode.Open, FileAccess.Read, FileShare.None))
            refused = Assert.Throws<AssistRefusal>(() => workspace.ApplyReDate(plan));
        Assert.Equal("Nothing was changed: another program, such as a syncing service, is using this section’s class dates. Try again in a moment.",
                     refused.Message);
        Assert.DoesNotContain(".internal", refused.Message);
        Assert.DoesNotContain("section1.json", refused.Message);
        Assert.DoesNotContain(_folder, refused.Message);
        Assert.Equal(firstBefore, File.ReadAllBytes(first));
        Assert.Equal(secondBefore, File.ReadAllBytes(second));
        Assert.Equal(timetableBefore, File.ReadAllBytes(timetable));
    }

    /// <summary>One of <c>clubWords.onWindows</c>'s sentences (#1031).</summary>
    private static string OnWindows(string key) =>
        ContractLoader.LoadJson("shared-rules.json")["clubWords"]!["onWindows"]![key]!.ToString();

    /// <summary>
    /// #1031: a club's teacher reads "meeting" when the dates its section
    /// remembers could not be read; the model reads the class form (#267).
    /// </summary>
    [Theory]
    [InlineData(true, "classDatesInUseElsewhere")]
    [InlineData(false, "classDatesNotRead")]
    public void AClubsTeacherReadsMeetingWhenItsDatesCouldNotBeRead(bool heldByAnotherProgram, string key)
    {
        string settings = Path.Combine(_folder, "courses", "ICS3U", "course_config.json");
        var config = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(settings))!.AsObject();
        config["class_noun"] = "meeting";
        File.WriteAllText(settings, config.ToJsonString());
        var (workspace, plan, _, timetable, _) = AReDateOntoANewTimetable(seams: null);
        // The conversation's copy already made, as in the test of a held timetable above.
        typeof(AssistWorkspace).GetMethod("BackUpOnceForThisConversation",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .Invoke(workspace, [workspace.Course("ICS3U"), 1, null]);
        AssistRefusal refused;
        if (heldByAnotherProgram)
        {
            using (new FileStream(timetable, FileMode.Open, FileAccess.Read, FileShare.None))
                refused = Assert.Throws<AssistRefusal>(() => workspace.ApplyReDate(plan));
        }
        else
        {
            File.Delete(timetable);
            Directory.CreateDirectory(timetable);
            refused = Assert.Throws<AssistRefusal>(() => workspace.ApplyReDate(plan));
        }
        Assert.Equal("Nothing was changed: " + OnWindows(key + "ForAMeeting"), refused.ForTheTeacher);
        Assert.Equal("Nothing was changed: " + OnWindows(key), refused.Message);
    }

    /// <summary>
    /// #1031: Windows' own refusal, and a rollover stopped by it whose older
    /// website record could not go back, keep both copies apart too.
    /// </summary>
    [Fact]
    public void ARolloverStoppedByItsDatesKeepsTheTeachersWordApart()
    {
        var denied = new IOException("Access to the path is denied.", unchecked((int)0x80070005));
        var unread = new ClassDatesNotReadException(denied, ClassNoun.Meeting);
        string forTheTeacher = OnWindows("classDatesNotReadWindowsSaidForAMeeting").Replace("{reason}", HeldFiles.SystemWords(denied));
        string forTheModel = OnWindows("classDatesNotReadWindowsSaid").Replace("{reason}", HeldFiles.SystemWords(denied));
        AssistWorkspace workspace = Open();

        var stopped = workspace.RefusalForARolloverThatStopped(unread, PartWayWhat.TheSectionsClassDates, "ICS3U", 1, null, []);
        Assert.Equal("Nothing was changed: " + forTheTeacher, stopped.ForTheTeacher);
        Assert.Equal("Nothing was changed: " + forTheModel, stopped.Message);

        var stillMoved = new AssistWorkspace.RolloverStoppedAfterARecordMovedException(unread.Message, unread);
        var moved = workspace.RefusalForARolloverThatStopped(stillMoved, PartWayWhat.TheSectionsClassDates, "ICS3U", 1, null, []);
        Assert.Equal(RolloverStillMovedWording.DidNotHappen("ICS3U", 1, forTheTeacher), moved.ForTheTeacher);
        Assert.Equal(RolloverStillMovedWording.DidNotHappen("ICS3U", 1, forTheModel), moved.Message);
    }

    /// <summary>
    /// A timetable Windows refuses to read (not held by another program)
    /// says Windows' own words after the curly apostrophe (W7b2-9 review 1,
    /// LOW 3; the house typography, W7b2-6 review 1 L1).
    /// </summary>
    [Fact]
    public void ATimetableWindowsRefusesSaysWindowsWordsAfterTheCurlyApostrophe()
    {
        var refused = new IOException("Access to the path is denied.", unchecked((int)0x80070005));
        Assert.Equal("this section’s class dates could not be read. Windows said: " + HeldFiles.SystemWords(refused),
                     TimetableMemory.WhyTheClassDatesCouldNotBeRead(refused));
    }

    /// <summary>
    /// W7b2-11 review 1, LOW 2: a folder where the timetable file belongs is
    /// Plantoir's own refusal, which carries no Windows error, so the answer
    /// quotes no "Windows said" and names no hidden path; nothing changes.
    /// </summary>
    [Fact]
    public void AReDateWhoseTimetableIsAFolderQuotesNoWindowsWords()
    {
        var (workspace, plan, second, timetable, _) = AReDateOntoANewTimetable(seams: null);
        byte[] secondBefore = File.ReadAllBytes(second);
        File.Delete(timetable);
        Directory.CreateDirectory(timetable);
        var refused = Assert.Throws<AssistRefusal>(() => workspace.ApplyReDate(plan));
        Assert.Equal("Nothing was changed: this section’s class dates could not be read.", refused.Message);
        Assert.Equal(secondBefore, File.ReadAllBytes(second));
        Assert.True(Directory.Exists(timetable));
    }

    /// <summary>
    /// Two classes and a remembered timetable "typed in by hand" in
    /// September, and a re-date onto block F's October meetings, so both
    /// pages and the timetable change; the plan's second page, the timetable
    /// file and its bytes before.
    /// </summary>
    private (AssistWorkspace Workspace, ReDatePlan Plan, string Second, string Timetable, byte[] TimetableBefore)
        AReDateOntoANewTimetable(Plantoir.Core.Undo.UndoSeams? seams)
    {
        Class("Unit 1, Day 1", "2026-09-08");
        Class("Unit 1, Day 2", "2026-09-09");
        var list = new Plantoir.Core.Undo.UndoForThisProcess(Path.Combine(_folder, "state-undo"), null);
        Assert.True(TimetableMemory.Write(_folder, "ICS3U", 1, new[] { new DateOnly(2026, 9, 8), new DateOnly(2026, 9, 9) },
                                          "typed in by hand", new DateOnly(2026, 9, 8),
                                          new Plantoir.Core.Undo.UndoStepMaker("sheet", "rememberTimetable"),
                                          new Plantoir.Core.Undo.UndoForThisProcess(Path.Combine(_folder, "state-undo-sheet"), null)));
        string timetable = Path.Combine(_folder, "courses", "ICS3U", ".internal", "timetable", "section1.json");
        byte[] timetableBefore = File.ReadAllBytes(timetable);
        var workspace = new AssistWorkspace(_folder, new FakeLauncher()) { UndoList = list, UndoSeams = seams };
        var plan = workspace.PlanReDate("ICS3U", 1, Block(), Array.Empty<string>(), Array.Empty<int>());
        Assert.NotEmpty(plan.AllMeetings);
        var changing = plan.Changing.ToList();
        Assert.Equal(2, changing.Count);
        return (workspace, plan, PagePaths.ResolveInside(_folder, changing[1].RelativePath), timetable, timetableBefore);
    }

    [Fact]
    public void SyncingWritesTheDateAndLeavesTheRestOfTheFileAlone()
    {
        Class("Unit 1, Day 1", "2026-10-13", "Concept: [[Variables]]");
        Material("Concepts/Variables.md", "2026-02-01");
        var workspace = Open();

        var result = workspace.ApplySyncDates(workspace.PlanSyncDates("ICS3U", 1, new[] { "Unit 1, Day 1" }));

        Assert.True(result.Succeeded);
        Assert.NotNull(result.BackupPath);
        string text = Read("Concepts/Variables.md");
        Assert.Contains("createdSection1: 2026-10-13T08:00:00.000-0500", text);
        Assert.Contains("publishForSection1: true", text);
    }

    [Fact]
    public void AClassCannotBeAnchoredToAnotherPage()
    {
        Class("Unit 1, Day 1", "2026-10-13");
        Material("Concepts/Variables.md", "2026-02-01");
        var refusal = Assert.Throws<AssistRefusal>(
            () => Open().PlanSyncDates("ICS3U", 1, new[] { "Variables" }));
        Assert.Contains("isn’t a class page", refusal.Message);
    }

    [Fact]
    public void AConceptRevisitedLaterIsNotMistakenForAMistake()
    {
        // A page introduced in October and used again in November is dated for
        // the lesson that introduced it. That is correct, not a copy-paste.
        Class("Unit 1, Day 1", "2026-09-08", "Concept: [[Variables]]");
        Class("Unit 1, Day 4", "2026-09-11", "Revisit: [[Variables]]");
        Material("Concepts/Variables.md", "2026-09-08");

        var plan = Open().PlanReDate("ICS3U", 1, Block(),
            new[] { "Unit 1, Day 1", "Unit 1, Day 4" }, new[] { 1, 4 });

        Assert.DoesNotContain(plan.Problems, p => p.Contains("no class that links to it falls near"));
    }
}
