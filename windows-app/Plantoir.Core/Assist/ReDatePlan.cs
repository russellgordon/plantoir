using System;
using System.Collections.Generic;
using System.Linq;
using Plantoir.Core.Models;

namespace Plantoir.Core.Assist;

/// <summary>
/// Moving a section's classes onto a real timetable, worked out before
/// anything is written.
///
/// Plain sentences, no arrows, no markdown. Matches macOS SectionReDatePlan.
/// </summary>
public sealed class ReDatePlan
{
    public required string CourseCode { get; init; }
    public required int SectionNumber { get; init; }
    public required string Block { get; init; }
    public required IReadOnlyList<PlannedDate> Dates { get; init; }

    /// <summary>
    /// Concepts, exercises and the rest, each taking the new day of the
    /// earliest class that brings it.
    /// </summary>
    public required IReadOnlyList<PlannedDate> Materials { get; init; }

    /// <summary>
    /// Year-round reference pages moved to the first day of class: Key Links
    /// and everything it points at. Never a curriculum page (#1118).
    /// </summary>
    public IReadOnlyList<PlannedDate> Reference { get; init; } = Array.Empty<PlannedDate>();

    /// <summary>Date problems this change would leave behind, in plain words.</summary>
    public required IReadOnlyList<string> Problems { get; init; }

    /// <summary>Days the timetable names that no unit content belongs on.</summary>
    public required IReadOnlyList<NonTeachingDay> NonTeachingDays { get; init; }

    /// <summary>Every date this section meets, not only the ones this plan uses.</summary>
    public IReadOnlyList<DateOnly> AllMeetings { get; init; } = Array.Empty<DateOnly>();

    /// <summary>Meetings no class was given.</summary>
    public required int UnusedMeetings { get; init; }

    /// <summary>Classes with no day of their own, all sitting on the last one.</summary>
    public int Overflowing { get; init; }

    /// <summary>Whether the plan goes by a timetable that came with the call, in place of the dates on file.</summary>
    public bool BringsATimetable { get; init; }

    /// <summary>Whether the section had no class dates on file when a timetable came with the call, so there are none to replace (ruling 352.1).</summary>
    public bool HasNoDatesOnFile { get; init; }

    public IReadOnlyList<ReDateMove> Moves { get; init; } = Array.Empty<ReDateMove>();
    public DateOnly FirstDay { get; init; }
    public DateOnly LastDay { get; init; }
    public int ClassCount { get; init; }
    public int SpareDates { get; init; }

    public IEnumerable<PlannedDate> Changing =>
        Dates.Concat(Materials).Concat(Reference).Where(d => d.WillChange);

    public bool ChangesNothing => Moves.Count > 0 ? Moves.Count == 0 : !Changing.Any();

    /// <summary>The class form, which the model reads; the meeting form is the TEACHER's copy only (#267, #1031).</summary>
    /// <param name="startsANewWebsite">A rollover onto a new website, which "undo that" takes back first: said only when a timetable came with the call.</param>
    public string Describe(int mostListed = 15, ClassNoun noun = ClassNoun.Class, bool startsANewWebsite = false)
    {
        bool meeting = noun == ClassNoun.Meeting;
        var lines = new List<string>();
        if (BringsATimetable)
        {
            lines.Add(AssistWording.ReDatingOntoTheNewTimetable(CourseCode, SectionNumber.ToString()));
            // A plan that moves nothing writes no dates down.
            if (!ChangesNothing)
            {
                if (HasNoDatesOnFile)
                    lines.Add(meeting ? AssistWording.ReDatingBecomesTheDatesOnFileForAMeeting : AssistWording.ReDatingBecomesTheDatesOnFile);
                else
                    lines.Add(meeting ? AssistWording.ReDatingReplacesTheDatesOnFileForAMeeting : AssistWording.ReDatingReplacesTheDatesOnFile);
                lines.Add("");
                if (startsANewWebsite)
                    lines.Add(meeting ? AssistWording.ReDatingUndoTwiceLeavesTheDatesOnFileForAMeeting : AssistWording.ReDatingUndoTwiceLeavesTheDatesOnFile);
                else
                    lines.Add(meeting ? AssistWording.ReDatingUndoLeavesTheDatesOnFileForAMeeting : AssistWording.ReDatingUndoLeavesTheDatesOnFile);
            }
        }
        else
        {
            lines.Add(meeting ? AssistWording.ReDatingOntoTheDatesOnFileForAMeeting(CourseCode, SectionNumber.ToString())
                              : AssistWording.ReDatingOntoTheDatesOnFile(CourseCode, SectionNumber.ToString()));
        }
        lines.Add("");

        if (ChangesNothing)
        {
            lines.Add(AssistWording.ReDatePlanChangesNothing);
            return string.Join("\n", lines);
        }

        var (count, first, last) = ClassesAndTheirDays;

        lines.Add(meeting
            ? AssistWording.PagesRunFromForAMeeting(count, DateText.Iso(first), first.DayOfWeek.ToString(), DateText.Iso(last), last.DayOfWeek.ToString())
            : AssistWording.PagesRunFrom(count, DateText.Iso(first), first.DayOfWeek.ToString(), DateText.Iso(last), last.DayOfWeek.ToString()));

        if (LeftOverAtTheEnd is { } leftOver) lines.Add(leftOver);

        if (Overflowing > 0 && meeting)
        {
            lines.Add(AssistWording.PagesWithNoDayOfTheirOwnForAMeeting(Overflowing, DateText.Iso(last)));
        }
        else if (Overflowing > 0)
        {
            lines.Add(AssistWording.PagesWithNoDayOfTheirOwn(Overflowing, DateText.Iso(last)));
        }
        lines.Add("");

        var moves = EveryMove;

        lines.Add(AssistWording.ReDatePagesWouldMove(moves.Count));
        int listed = 0;
        foreach (var move in moves)
        {
            if (listed == mostListed)
            {
                lines.Add(AssistWording.AndSoManyMore(moves.Count - listed));
                break;
            }
            switch (move.Reason)
            {
                case ReDateReason.AClass:
                    if (move.Unpublishes)
                    {
                        lines.Add(meeting ? AssistWording.MovesAndBecomesADraftForAMeeting(move.Title, DateText.Iso(move.To))
                                          : AssistWording.MovesAndBecomesADraft(move.Title, DateText.Iso(move.To)));
                    }
                    else
                    {
                        lines.Add(AssistWording.MovesToADay(move.Title, DateText.Iso(move.To)));
                    }
                    break;
                case ReDateReason.BroughtBy:
                    lines.Add(AssistWording.MovesToADayWithItsClass(move.Title, DateText.Iso(move.To), move.ClassTitle ?? ""));
                    break;
                case ReDateReason.YearRound:
                    lines.Add(meeting ? AssistWording.MovesToTheFirstDayForAMeeting(move.Title, DateText.Iso(move.To))
                                      : AssistWording.MovesToTheFirstDay(move.Title, DateText.Iso(move.To)));
                    break;
            }
            listed++;
        }

        lines.Add("");
        lines.Add(AssistWording.CurriculumPagesAreLeftAlone);
        return string.Join("\n", lines);
    }

    // ---- Said by the card and by the table ----------------------------------------

    /// <summary>How many classes there are, and the first and last day they run on.</summary>
    private (int Count, DateOnly First, DateOnly Last) ClassesAndTheirDays =>
        (ClassCount > 0 ? ClassCount : Dates.Count,
         FirstDay != default ? FirstDay : (Dates.Count > 0 ? Dates[0].New : default),
         LastDay != default ? LastDay : (Dates.Count > 0 ? Dates[^1].New : default));

    /// <summary>The dates no class was given, or null when every one is used.</summary>
    private string? LeftOverAtTheEnd
    {
        get
        {
            int spare = SpareDates > 0 ? SpareDates : UnusedMeetings;
            return spare > 0 ? AssistWording.RecordedDatesLeftOver(spare) : null;
        }
    }

    private IReadOnlyList<ReDateMove> EveryMove => Moves.Count > 0
        ? Moves
        : Dates.Concat(Materials).Concat(Reference).Where(d => d.WillChange).Select(d =>
            new ReDateMove(d.Title, d.RelativePath, d.Current, d.New, ReDateReason.AClass, Unpublishes: d.Unpublishes)).ToList();

    // ---- The table (#957, #1118) ----------------------------------------------------

    /// <summary>
    /// The plan as the menu's table, a row for every page that would move, or
    /// null when nothing changes. By new date; on one date the class, then
    /// Key Links and what it points at, then what the class brings.
    /// </summary>
    public ReDateTable? Tabulate(ClassNoun noun)
    {
        if (ChangesNothing) return null;
        bool meeting = noun == ClassNoun.Meeting;
        var (count, first, last) = ClassesAndTheirDays;
        string from = DateText.Iso(first), to = DateText.Iso(last);
        string firstDay = first.DayOfWeek.ToString(), lastDay = last.DayOfWeek.ToString();

        var sentences = new List<string>
        {
            meeting ? AssistWording.PagesRunFromForAMeeting(count, from, firstDay, to, lastDay)
                    : AssistWording.PagesRunFrom(count, from, firstDay, to, lastDay),
        };
        if (LeftOverAtTheEnd is { } leftOver) sentences.Add(leftOver);
        if (Overflowing > 0)
            sentences.Add(meeting ? AssistWording.PagesWithNoDayOfTheirOwnForAMeeting(Overflowing, to)
                                  : AssistWording.PagesWithNoDayOfTheirOwn(Overflowing, to));
        var moves = EveryMove;
        sentences.Add(AssistWording.MenuPagesWouldMove(moves.Count));

        // LINQ's sort is stable: the plan's order is kept within a kind.
        var rows = moves.OrderBy(move => move.To).ThenBy(move => PlaceOnItsDay(move.Reason))
            .Select((move, position) => new ReDateTable.Row(
                position, move.Title,
                move.From is { } now ? DateText.Iso(now) : AssistWording.MenuNoDateNow,
                DateText.Iso(move.To), Why(move, meeting)))
            .ToList();
        return new ReDateTable(sentences, rows, AssistWording.CurriculumPagesAreLeftAlone);
    }

    private static int PlaceOnItsDay(ReDateReason reason) => reason switch
    {
        ReDateReason.AClass => 0,
        ReDateReason.YearRound => 1,
        _ => 2,
    };

    private static string Why(ReDateMove move, bool meeting) => move.Reason switch
    {
        ReDateReason.AClass when move.Unpublishes =>
            meeting ? AssistWording.MenuWhyItBecomesADraftForAMeeting : AssistWording.MenuWhyItBecomesADraft,
        ReDateReason.AClass => "",
        ReDateReason.YearRound when move.Title.Equals("Key Links", StringComparison.OrdinalIgnoreCase) =>
            meeting ? AssistWording.MenuWhyTheFirstDayForAMeeting : AssistWording.MenuWhyTheFirstDay,
        ReDateReason.YearRound => AssistWording.MenuWhyKeyLinksPointsAtIt,
        _ => AssistWording.MenuWhyWithItsClass(move.ClassTitle ?? ""),
    };
}

public enum ReDateReason
{
    AClass,
    BroughtBy,
    YearRound
}

public sealed record ReDateMove(
    string Title,
    string RelativePath,
    DateOnly? From,
    DateOnly To,
    ReDateReason Reason,
    string? ClassTitle = null,
    bool Unpublishes = false);

/// <summary>One class page and the day it would move to.</summary>
public sealed record PlannedDate(
    string Title,
    string RelativePath,
    string FrontmatterKey,
    DateOnly? Current,
    DateOnly New,
    int MeetingNumber,
    bool Unpublishes = false)
{
    public bool WillChange => Current != New || Unpublishes;

    private string Meeting => MeetingNumber > 0 ? $", meeting {MeetingNumber}" : "";

    public string Describe() =>
        WillChange
            ? $"{Title}  {Show(Current)} → {DateText.Iso(New)} ({New:ddd}){Meeting}"
            : $"{Title}  {DateText.Iso(New)} ({New:ddd}){Meeting} — unchanged";

    private static string Show(DateOnly? value) => value is { } date ? DateText.Iso(date) : AssistWording.MenuNoDateNow;
}
