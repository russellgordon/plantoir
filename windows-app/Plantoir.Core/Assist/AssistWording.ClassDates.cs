using Plantoir.Core.Models;

namespace Plantoir.Core.Assist;

/// <summary>
/// #1027: the Class Dates dialog's own sentences (Meetings ▸ Meeting Dates… in
/// a club), each with its <c>…ForAMeeting</c> twin, word for word the mac's
/// <c>AssistWording.classDates…</c>. The dialog says them in the course's noun;
/// everything the model reads keeps the class form.
/// </summary>
public static partial class AssistWording
{
    private static string DatesNoun(ClassNoun noun) => noun == ClassNoun.Meeting ? "meeting" : "class";

    private static string DatesNouns(ClassNoun noun) => noun == ClassNoun.Meeting ? "meetings" : "classes";

    /// <summary>"a", "a and b", "a, b and c": the mac's <c>SectionTimetableStore.list</c>.</summary>
    internal static string ListedForTheDates(IReadOnlyList<string> items) => items.Count switch
    {
        0 => "nothing",
        1 => items[0],
        _ => string.Join(", ", items.Take(items.Count - 1)) + " and " + items[^1],
    };

    /// <summary>Said in place of the sheet when its course is gone (the mac's sheet; no dialog here says it yet).</summary>
    public static string ClassDatesCourseMissing(string course, ClassNoun noun = ClassNoun.Class) =>
        $"{course} could not be found in this working folder, so there is nothing to record {DatesNoun(noun)} dates against.";
    public static string ClassDatesCourseMissingForAMeeting(string course) => ClassDatesCourseMissing(course, ClassNoun.Meeting);

    public static string ClassDatesNoneGiven(string course, string section, ClassNoun noun = ClassNoun.Class) =>
        $"No {DatesNoun(noun)} dates were given for {course} Section {section}, so there is nothing to remember.";
    public static string ClassDatesNoneGivenForAMeeting(string course, string section) =>
        ClassDatesNoneGiven(course, section, ClassNoun.Meeting);

    public static string ClassDatesNotWrittenAsDates(IReadOnlyList<string> offenders, string course, string section,
                                                     ClassNoun noun = ClassNoun.Class) =>
        $"{ListedForTheDates(offenders)} {(offenders.Count == 1 ? "isn’t a date" : "aren’t dates")} written as 2026-09-08, " +
        $"so nothing was remembered for {course} Section {section}. A half-remembered timetable would date the wrong " +
        $"{DatesNouns(noun)}, so the whole list is refused — send it again with those corrected.";
    public static string ClassDatesNotWrittenAsDatesForAMeeting(IReadOnlyList<string> offenders, string course, string section) =>
        ClassDatesNotWrittenAsDates(offenders, course, section, ClassNoun.Meeting);

    /// <summary>A remembered timetable on disk that cannot be read whole (ruling 211.26G); which entry was wrong is not said.</summary>
    public static string ClassDatesOnFileUnreadable(string course, string section, ClassNoun noun = ClassNoun.Class) =>
        $"The {DatesNoun(noun)} dates remembered for {course} Section {section} could not be read, so they are being ignored. " +
        $"Record the {DatesNoun(noun)} dates again.";
    public static string ClassDatesOnFileUnreadableForAMeeting(string course, string section) =>
        ClassDatesOnFileUnreadable(course, section, ClassNoun.Meeting);

    /// <summary>A list holding a date too far from today to be believed; the dialog's refusal before it writes.</summary>
    public static string ClassDatesTooFarFromToday(IReadOnlyList<string> offenders, string course, string section,
                                                   ClassNoun noun = ClassNoun.Class) =>
        $"{ListedForTheDates(offenders)} " +
        (offenders.Count == 1
            ? $"is too far from today to be a {DatesNoun(noun)} date"
            : $"are too far from today to be {DatesNoun(noun)} dates") +
        $", so nothing was remembered for {course} Section {section}. A half-remembered timetable would date the wrong " +
        $"{DatesNouns(noun)}, so the whole list is refused — send it again with " +
        $"{(offenders.Count == 1 ? "that date" : "those dates")} corrected.";
    public static string ClassDatesTooFarFromTodayForAMeeting(IReadOnlyList<string> offenders, string course, string section) =>
        ClassDatesTooFarFromToday(offenders, course, section, ClassNoun.Meeting);

    /// <summary>The dates could not be written down (ruling 211.25A): what to do, never the computer's own report, which the activity record keeps.</summary>
    public static string ClassDatesCouldNotBeSaved(string course, string section, ClassNoun noun = ClassNoun.Class) =>
        $"The {DatesNoun(noun)} dates for {course} Section {section} could not be saved. " +
        "Check that the working folder is available, then give them again.";
    public static string ClassDatesCouldNotBeSavedForAMeeting(string course, string section) =>
        ClassDatesCouldNotBeSaved(course, section, ClassNoun.Meeting);

    public static string ClassDatesAreRemembered(string course, string section, ClassNoun noun = ClassNoun.Class) =>
        $"The {DatesNoun(noun)} dates for {course} Section {section} are remembered.";
    public static string ClassDatesAreRememberedForAMeeting(string course, string section) =>
        ClassDatesAreRemembered(course, section, ClassNoun.Meeting);

    /// <summary>The trail line when a remembered timetable is set aside (<c>TimetableMemory.Read</c>).</summary>
    public static string ClassDatesSetAside(string date, ClassNoun noun = ClassNoun.Class) =>
        $"remembered {DatesNoun(noun)} dates set aside: they include {date}, which cannot be a {DatesNoun(noun)} date, " +
        "so they will be asked for again";
    public static string ClassDatesSetAsideForAMeeting(string date) => ClassDatesSetAside(date, ClassNoun.Meeting);

    public static string ClassDatesAlreadyRecorded(int count, string course, string section, ClassNoun noun = ClassNoun.Class) =>
        $"{course} Section {section} already has exactly these {count} {DatesNoun(noun)} dates recorded, so nothing would change.";
    public static string ClassDatesAlreadyRecordedForAMeeting(int count, string course, string section) =>
        ClassDatesAlreadyRecorded(count, course, section, ClassNoun.Meeting);

    /// <summary>The proposal's first line, for an assistant's card: the dialog shows rows (<see cref="ClassDatesDialogWords.Rows"/>).</summary>
    /// <param name="first">Written "2026-09-08 (Tuesday)".</param>
    public static string ClassDatesToRemember(int count, string course, string section, string first, string last,
                                              ClassNoun noun = ClassNoun.Class) =>
        $"Remember {count} {DatesNoun(noun)} {(count == 1 ? "date" : "dates")} for {course} Section {section}, from {first} to {last}.";
    public static string ClassDatesToRememberForAMeeting(int count, string course, string section, string first, string last) =>
        ClassDatesToRemember(count, course, section, first, last, ClassNoun.Meeting);

    /// <summary>Where a list of dates came from: a line of the answer that shows a section's dates.</summary>
    public static string ClassDatesCameFrom(string source) => $"Where they came from: {source}.";

    /// <summary>What a plan on the mac says about the dates it would replace; here the dialog has a row for it. Kept for the shared contract.</summary>
    /// <param name="recorded">The day they were recorded, "2026-09-01", or null when it is not known.</param>
    public static string ClassDatesReplace(int count, string? recorded, string source) =>
        $"This replaces the {count} {(count == 1 ? "date" : "dates")} already remembered{(recorded is null ? "" : $", recorded {recorded}")} — from {source}.";

    /// <summary><see cref="ClassDatesReplace"/> for one date.</summary>
    public static string ClassDatesReplaceNamingOne(string? recorded, string source) => ClassDatesReplace(1, recorded, source);

    /// <summary><see cref="ClassDatesReplace"/> when the day they were recorded is not known.</summary>
    public static string ClassDatesReplaceWithNoDay(int count, string source) => ClassDatesReplace(count, null, source);

    /// <summary>A column read with something in it that is not a date (<c>SectionScheduleSource</c>).</summary>
    public static string ClassDatesHalfRead(IReadOnlyList<string> offenders, string source, ClassNoun noun = ClassNoun.Class) =>
        $"{ListedForTheDates(offenders)} {(offenders.Count == 1 ? "isn’t a date" : "aren’t dates")} Plantoir can read, " +
        $"so nothing was taken from {source}. A half-read timetable would date the wrong {DatesNouns(noun)}, so the whole " +
        "list is refused — fix those and try again. Dates written 2026-09-08 always work.";
    public static string ClassDatesHalfReadForAMeeting(IReadOnlyList<string> offenders, string source) =>
        ClassDatesHalfRead(offenders, source, ClassNoun.Meeting);
}

/// <summary>
/// What the Class Dates dialog (<c>SectionScheduleDialog</c>) says, chosen by
/// its course's noun (#1027), so the choice is tested without a window.
/// </summary>
public static class ClassDatesDialogWords
{
    /// <summary>
    /// The dates box's name, what Narrator reads: the mac's
    /// <c>AccessibilityNames.classDates(noun:)</c>, in the course's noun
    /// (#1027 review 3, M2).
    /// </summary>
    public static string DatesBoxName(ClassNoun noun) => noun == ClassNoun.Meeting ? "Meeting dates" : "Class dates";

    /// <summary>Refused before writing: a date <c>TimetableMemory.Read</c> would not believe.</summary>
    public static string CannotBeADate(IReadOnlyList<DateOnly> impossible, Course course, int section) =>
        AssistWording.ClassDatesTooFarFromToday(impossible.Select(DateText.Iso).ToList(), course.Code, section.ToString(),
                                                course.Configuration.ClassNoun);

    /// <summary>What the assistant says when a teacher offers revised dates, before the question its dates card stands under.</summary>
    public static string DatesAreOpenForEditing(string code, int number) =>
        $"Here you are — the dates for {code} Section {number} are open for editing. ";

    /// <summary>How the answer begins when no class is taught on the day asked for, up to the day.</summary>
    internal static string HasNoClassOn(string code, int number) => $"{code} Section {number} has no class on ";

    /// <summary>Whether <paramref name="said"/> is the answer that no class is taught on the day asked for, in either noun.</summary>
    private static bool SaysNoClassIsOnThatDay(string said, Course course, int section) =>
        said.Contains(HasNoClassOn(course.Code, section), StringComparison.Ordinal)
        || said.Contains(AssistWording.NoClassOnThatDayEnds(course.Code, section, ClassNoun.Meeting), StringComparison.Ordinal);

    /// <summary>
    /// Whether the assistant's window puts its dates card under
    /// <paramref name="said"/>: a line that asks for the dates, a refusal for
    /// want of them (Duplicate's), or no class on the day asked for when no
    /// dates are on file (#1198; the mac's <c>askForTheTimetable(because:)</c>
    /// and <c>hasNoTimetable</c>). With dates on file that last answer has
    /// another cause, and the card would answer a question nobody asked.
    /// </summary>
    public static bool OffersTheDates(string said, string workingFolder, Course course, int section)
    {
        if (said.Contains(AssistWording.MayIAskForYourDates, StringComparison.Ordinal)
            || said.Contains(AssistWording.MayIAskForYourDatesForAMeeting, StringComparison.Ordinal)) return true;
        if (said.Contains(AssistWording.CannotMoveClassesWithoutDates(course.Code, section, course.Configuration.ClassNoun), StringComparison.Ordinal)) return true;
        return SaysNoClassIsOnThatDay(said, course, section)
               && TimetableMemory.Read(workingFolder, course.Code, section, recording: false) is null;
    }

    /// <summary>
    /// The line in Class Dates that says why it is asked for, when the dialog
    /// is opened from the assistant's Add Dates… button (#1192, ruling 225.4;
    /// the mac's <c>askForTheTimetable(because:)</c>): told from
    /// <paramref name="asked"/>, the line the card stands under. Empty when no
    /// command needed the dates (the teacher asked what is on file).
    /// </summary>
    public static string ReasonFor(string asked, Course course, int section)
    {
        ClassNoun noun = course.Configuration.ClassNoun;
        bool meeting = noun == ClassNoun.Meeting;
        string number = section.ToString();
        if (asked.Contains(AssistWording.CannotReDateWithoutDates(course.Code, section, noun), StringComparison.Ordinal))
            return meeting ? AssistWording.DatesToReDateForAMeeting : AssistWording.DatesToReDate;
        if (asked.Contains(AssistWording.CannotDateANewClassWithoutDates(course.Code, section, noun), StringComparison.Ordinal)
            || asked.Contains(AssistWording.CannotDateNewClassesUntilAsked(course.Code, section), StringComparison.Ordinal))
            return meeting ? AssistWording.DatesForTheNextPageForAMeeting : AssistWording.DatesForTheNextPage;
        if (asked.Contains(AssistWording.CannotMoveClassesWithoutDates(course.Code, section, noun), StringComparison.Ordinal))
            return meeting ? AssistWording.DatesToDuplicateForAMeeting : AssistWording.DatesToDuplicate;
        if (SaysNoClassIsOnThatDay(asked, course, section))
            return meeting ? AssistWording.DatesToFindADaysPageForAMeeting : AssistWording.DatesToFindADaysPage;
        if (asked.Contains(DatesAreOpenForEditing(course.Code, section), StringComparison.Ordinal))
            return meeting ? AssistWording.DatesToReplaceForAMeeting(course.Code, number) : AssistWording.DatesToReplace(course.Code, number);
        return "";
    }

    /// <summary>The assistant's dates card, after the dialog or Not Now (#1027 review 2, low 3), in the course's noun.</summary>
    public static string CouldNotOpen(Course course) =>
        $"Could not open the {(course.Configuration.ClassNoun == ClassNoun.Meeting ? "meeting" : "class")} dates dialog.";

    public static string NoneRecorded(Course course) =>
        $"No {(course.Configuration.ClassNoun == ClassNoun.Meeting ? "meeting" : "class")} dates were recorded.";

    /// <summary>Not Now: the mac's <c>datesNotGivenYet</c>, in the course's noun.</summary>
    public static string NotGivenYet(Course course) =>
        course.Configuration.ClassNoun == ClassNoun.Meeting ? AssistWording.DatesNotGivenYetForAMeeting : AssistWording.DatesNotGivenYet;

    public static string Remembered(int count, Course course, int section) =>
        AssistWording.RememberedTheClassDates(count, $"{course.Code} Section {section}", course.Configuration.ClassNoun);

    /// <summary>
    /// What the dialog asks the teacher to check once the dates are read, in
    /// rows (rulings 222.12 and 223.19; <c>schedule-rules.json</c>
    /// <c>rowsBeforeRemembering</c>; the mac's
    /// <c>RememberTimetablePlan.rowsToCheck</c>). None when nothing would
    /// change: the dialog then says <see cref="AlreadyRecorded"/>.
    /// </summary>
    /// <param name="dates">In order, at least one.</param>
    /// <param name="replacing">What is remembered for the section now, or null.</param>
    public static IReadOnlyList<FactsQuestionRow> Rows(IReadOnlyList<DateOnly> dates, string source, TimetableMemory? replacing)
    {
        if (replacing is not null && replacing.Source == source && replacing.Dates.SequenceEqual(dates)) return [];

        var rows = new List<FactsQuestionRow> { new("Dates", DatesValue(dates)), new("From", source) };
        if (replacing is not null) rows.Add(new("Replaces", ReplacesValue(replacing)));
        return rows;
    }

    /// <summary>"12, from Tuesday 8 September to Tuesday 15 December 2026": the first date has its year only when the last one's differs.</summary>
    private static string DatesValue(IReadOnlyList<DateOnly> dates)
    {
        DateOnly first = dates[0], last = dates[^1];
        string lastInFull = DateText.Invariant(last, "dddd d MMMM yyyy");
        if (dates.Count == 1) return $"1, on {lastInFull}";
        string firstInWords = DateText.Invariant(first, first.Year == last.Year ? "dddd d MMMM" : "dddd d MMMM yyyy");
        return $"{dates.Count}, from {firstInWords} to {lastInFull}";
    }

    /// <summary>"12 dates remembered on 1 September 2026, from timetable.csv", the day left out when it is not known.</summary>
    private static string ReplacesValue(TimetableMemory replacing)
    {
        string dates = replacing.Dates.Count == 1 ? "1 date" : $"{replacing.Dates.Count} dates";
        string day = replacing.Recorded == default ? "" : $" on {DateText.Invariant(replacing.Recorded, "d MMMM yyyy")}";
        return $"{dates} remembered{day}, from {replacing.Source}";
    }

    /// <summary>Said in place of the rows when the same dates from the same place are already remembered.</summary>
    public static string AlreadyRecorded(int count, Course course, int section) =>
        AssistWording.ClassDatesAlreadyRecorded(count, course.Code, section.ToString(), course.Configuration.ClassNoun);
}
