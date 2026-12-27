using Plantoir.Core.Models;

namespace Plantoir.Core.Assist;

/// <summary>
/// #1027 round 3: sentences a club's teacher reads that said class, each with
/// its <c>…ForAMeeting</c> twin, word for word the mac's
/// <c>AssistWording</c> functions of the same names. The model is always
/// given the class form (#267); only the teacher's copy takes the course's noun.
/// </summary>
public static partial class AssistWording
{
    private static string One(ClassNoun noun) => noun == ClassNoun.Meeting ? "meeting" : "class";

    private static string Many(ClassNoun noun) => noun == ClassNoun.Meeting ? "meetings" : "classes";

    public const string AddClassesNeedsAUnitForAMeeting =
        "No unit was named. Which unit should the meeting pages be added to? Give its number, for example 4.";

    public const string AddClassesNeedsACountForAMeeting = "No number of meeting pages was given. How many should be added?";

    public const string MenuPickPagesToPublishForAMeeting =
        "Tick the pages to publish. The pages they link to are published with them, as far as the next meeting.";

    public const string MenuPageGroupOtherClassesForAMeeting = "Other meetings";
    public const string MenuPageGroupAllClassesForAMeeting = "All meetings";

    /// <summary>The "ran from a menu" counts for Add Class… (Add Meeting… in a club): how, never the title.</summary>
    public static string AddClassCountsNext(ClassNoun noun = ClassNoun.Class) =>
        noun == ClassNoun.Meeting ? "the next meeting" : "the next class in this unit";
    public static string AddClassCountsNextForAMeeting() => AddClassCountsNext(ClassNoun.Meeting);

    public static string AddClassCountsAsACopy(ClassNoun noun = ClassNoun.Class) => $"as a copy of a {One(noun)}";
    public static string AddClassCountsAsACopyForAMeeting() => AddClassCountsAsACopy(ClassNoun.Meeting);

    /// <summary>The counts of the hide Deploy's question about later classes runs.</summary>
    public static string UntickedAtDeployCounts(int count, ClassNoun noun = ClassNoun.Class) =>
        (count == 1 ? $"1 {One(noun)}" : $"{count} {Many(noun)}") + " dated later, unticked at Deploy";
    public static string UntickedAtDeployCountsForAMeeting(int count) => UntickedAtDeployCounts(count, ClassNoun.Meeting);

    /// <summary>A make-room plan's problem: the remembered dates run out.</summary>
    public static string TimetableTooShortFrom(int needed, string from, int has, ClassNoun noun = ClassNoun.Class)
    {
        int missing = needed - has;
        return $"This needs {needed} {One(noun)} days from {from} onwards and the timetable only has {has}. " +
               $"Add {missing} more {One(noun)} date{(missing == 1 ? "" : "s")} and ask again.";
    }
    public static string TimetableTooShortFromForAMeeting(int needed, string from, int has) =>
        TimetableTooShortFrom(needed, from, has, ClassNoun.Meeting);

    public static string TimetableTooShortAfter(int count, string from, int has, ClassNoun noun = ClassNoun.Class)
    {
        int missing = count - has;
        return $"This needs {count} {One(noun)} day{(count == 1 ? "" : "s")} after {from} and the timetable only has " +
               $"{has}. Add {missing} more {One(noun)} date{(missing == 1 ? "" : "s")} and ask again.";
    }
    public static string TimetableTooShortAfterForAMeeting(int count, string from, int has) =>
        TimetableTooShortAfter(count, from, has, ClassNoun.Meeting);

    public static string NoDaysAfterTheLastPage(ClassNoun noun = ClassNoun.Class) =>
        $"There are not enough {One(noun)} days after the last page to move it onto. Add more {One(noun)} dates and ask again.";
    public static string NoDaysAfterTheLastPageForAMeeting() => NoDaysAfterTheLastPage(ClassNoun.Meeting);

    /// <summary>
    /// The mac's add-pages problem when unused dates run short. This app has no
    /// path that says it: its plan shares the last day instead (<c>sharingTheLastDay</c>).
    /// </summary>
    public static string UnusedDatesRunShort(int free, int undated, ClassNoun noun = ClassNoun.Class) =>
        $"Only {free} unused {One(noun)} {(free == 1 ? "date remains" : "dates remain")} in the timetable, so the last {undated} " +
        $"can’t be dated. Add more {One(noun)} dates and ask again.";
    public static string UnusedDatesRunShortForAMeeting(int free, int undated) =>
        UnusedDatesRunShort(free, undated, ClassNoun.Meeting);

    /// <summary>A make-room plan's problem: pages not named the course's way, left where they are.</summary>
    public static string PagesNotNamedTheCoursesWay(int count, string shape, ClassNoun noun = ClassNoun.Class)
    {
        bool one = count == 1;
        return $"{count} {One(noun)} page{(one ? " is" : "s are")} not named “{shape}”, so " +
               $"{(one ? "it was" : "they were")} left where {(one ? "it is" : "they are")} — including " +
               $"{(one ? "its" : "their")} date.";
    }
    public static string PagesNotNamedTheCoursesWayForAMeeting(int count, string shape) =>
        PagesNotNamedTheCoursesWay(count, shape, ClassNoun.Meeting);

    /// <summary>The mac's one-line summaries of <c>plan_remember_timetable</c> and <c>remember_timetable</c>.</summary>
    public static string WorkedOutTheClassDates(ClassNoun noun = ClassNoun.Class) =>
        $"Worked out what recording those {One(noun)} dates would do.";
    public static string WorkedOutTheClassDatesForAMeeting() => WorkedOutTheClassDates(ClassNoun.Meeting);

    public static string RememberedTheClassDates(int count, string place, ClassNoun noun = ClassNoun.Class) =>
        $"Remembered {count} {One(noun)} {(count == 1 ? "date" : "dates")} for {place}.";
    public static string RememberedTheClassDatesForAMeeting(int count, string place) =>
        RememberedTheClassDates(count, place, ClassNoun.Meeting);

    // #1027 round 4: the planners' refusals, each with its club twin.

    private static string Ask(ClassNoun noun) => noun == ClassNoun.Meeting ? MayIAskForYourDatesForAMeeting : MayIAskForYourDates;

    public static string AskForAtLeastOneClass(ClassNoun noun = ClassNoun.Class) => $"Ask for at least one {One(noun)}.";
    public static string AskForAtLeastOneClassForAMeeting() => AskForAtLeastOneClass(ClassNoun.Meeting);

    public static string CannotMoveClassesWithoutDates(string code, int number, ClassNoun noun = ClassNoun.Class) =>
        $"I don’t know when {code} Section {number} meets, so I can’t move {Many(noun)} onto real " +
        $"days. Ask for the {One(noun)} dates, then record them first.";
    public static string CannotMoveClassesWithoutDatesForAMeeting(string code, int number) =>
        CannotMoveClassesWithoutDates(code, number, ClassNoun.Meeting);

    public static string CannotDateNewClassesWithoutDates(string code, int number, ClassNoun noun = ClassNoun.Class) =>
        $"I don’t know when {code} Section {number} meets, so I can’t date new {Many(noun)}. " +
        $"Ask for the {One(noun)} dates, then record them first.";
    public static string CannotDateNewClassesWithoutDatesForAMeeting(string code, int number) =>
        CannotDateNewClassesWithoutDates(code, number, ClassNoun.Meeting);

    public static string CannotDateANewClassWithoutDates(string code, int number, ClassNoun noun = ClassNoun.Class) =>
        $"I don’t know when {code} Section {number} meets, so I can’t date a new {One(noun)}. " + Ask(noun);
    public static string CannotDateANewClassWithoutDatesForAMeeting(string code, int number) =>
        CannotDateANewClassWithoutDates(code, number, ClassNoun.Meeting);

    /// <summary><c>add_classes</c> with no dates, as the model reads it (#267); a club's teacher reads <see cref="CannotDateANewClassWithoutDatesForAMeeting"/>.</summary>
    internal static string CannotDateNewClassesUntilAsked(string code, int number) =>
        $"I don’t know when {code} Section {number} meets, so I can’t date new classes. {MayIAskForYourDates}";

    public static string CannotReDateWithoutDates(string code, int number, ClassNoun noun = ClassNoun.Class) =>
        $"I don’t know when {code} Section {number} meets, so I can’t re-date it. " + Ask(noun);
    public static string CannotReDateWithoutDatesForAMeeting(string code, int number) =>
        CannotReDateWithoutDates(code, number, ClassNoun.Meeting);

    public static string NoNumberedClassPagesToReDate(string code, int number, ClassNoun noun = ClassNoun.Class) =>
        $"{code} Section {number} has no numbered {One(noun)} pages, so there is nothing to re-date.";
    public static string NoNumberedClassPagesToReDateForAMeeting(string code, int number) =>
        NoNumberedClassPagesToReDate(code, number, ClassNoun.Meeting);

    public static string NoClassOnThatDay(string weekday, string date, string code, int number, ClassNoun noun = ClassNoun.Class) =>
        $"I can't find a {One(noun)} on {weekday}, {date}, " + NoClassOnThatDayEnds(code, number, noun);

    /// <summary>The part of <see cref="NoClassOnThatDay"/> after the day, by which the assistant's window knows the answer (#1198).</summary>
    internal static string NoClassOnThatDayEnds(string code, int number, ClassNoun noun) =>
        $"in {code} Section {number}. Ask me what dates you are teaching to see the ones I know about, " +
        $"or tell me the name of the {One(noun)} page you meant.";

    public static string NoClassOnThatDayForAMeeting(string weekday, string date, string code, int number) =>
        NoClassOnThatDay(weekday, date, code, number, ClassNoun.Meeting);

    // #1031: said only on Windows (shared-rules.json → clubWords.onWindows), each held to both its keys by ClubWordsTests.

    /// <summary>A publish or a hide whose last day is not after its first.</summary>
    internal static string NoClassBetweenTheseDays(string from, string until, ClassNoun noun) =>
        $"No {One(noun)} can be on or after {from} and also before {until}.";

    /// <summary>Another program has the dates a section remembers; said after "Nothing was changed: ", as the two below are.</summary>
    internal static string ClassDatesInUseElsewhere(ClassNoun noun) =>
        $"another program, such as a syncing service, is using this section’s {One(noun)} dates. Try again in a moment.";

    internal static string ClassDatesNotRead(ClassNoun noun) => $"this section’s {One(noun)} dates could not be read.";

    internal static string ClassDatesNotReadWindowsSaid(string reason, ClassNoun noun) =>
        ClassDatesNotRead(noun) + " Windows said: " + reason;

    /// <summary>The section check's third group (mac #96): what it found.</summary>
    public static string LinkedOnlyFromHiddenClasses(int count, ClassNoun noun = ClassNoun.Class) =>
        $"{count} visible {(count == 1 ? "page is" : "pages are")} linked only from {Many(noun)} students cannot see yet, " +
        $"and from no {One(noun)} they can. Students can still open these through the site's explorer:";
    public static string LinkedOnlyFromHiddenClassesForAMeeting(int count) => LinkedOnlyFromHiddenClasses(count, ClassNoun.Meeting);

    /// <summary>And what to do about it.</summary>
    public static string LinkedOnlyFromHiddenClassesWhatToDo(ClassNoun noun = ClassNoun.Class) =>
        $"Hide each one until the {One(noun)} that uses it is published, or link it from a {One(noun)} students can already see.";
    public static string LinkedOnlyFromHiddenClassesWhatToDoForAMeeting() => LinkedOnlyFromHiddenClassesWhatToDo(ClassNoun.Meeting);

    /// <summary>
    /// A publish or a hide that named nothing, as a club's teacher reads it:
    /// the mac's <c>AssistToolRefusal.nothingNamed</c>, word for word. The mac
    /// says it inline, so it is in no contract. It has no class word.
    /// </summary>
    public const string NothingNamedForAMeeting = "No pages and no dates were given, so there is nothing to change.";

    public static string NoClassDateLeftForTheCopy(ClassNoun noun = ClassNoun.Class) =>
        $"There is no {One(noun)} date left for another {One(noun)}.";
    public static string NoClassDateLeftForTheCopyForAMeeting() => NoClassDateLeftForTheCopy(ClassNoun.Meeting);

    // #1031: the clauses and lines a contract key and its club twin name. The
    // model always reads the class form.

    /// <summary>The card for class pages that are all there already.</summary>
    /// <param name="where">"Unit 4 of ICS3U Section 1".</param>
    public static string NothingToAddEveryClassExists(string where, ClassNoun noun = ClassNoun.Class) =>
        $"Nothing to add — every {One(noun)} asked for in {where} already exists.";
    public static string NothingToAddEveryClassExistsForAMeeting(string where) => NothingToAddEveryClassExists(where, ClassNoun.Meeting);

    /// <summary>Of a named class students cannot see, after its title (rulings 131 and 225.G1: "hidden", never "not published").</summary>
    public const string HiddenSoTheDeployShipsWithoutIt = "hidden, so the deploy would ship without it.";

    /// <summary>Above the classes a caller named for a deploy set for later.</summary>
    public static string TheClassesThisDeployCarries(ClassNoun noun = ClassNoun.Class) => $"The {Many(noun)} this deploy is meant to carry:";
    public static string TheClassesThisDeployCarriesForAMeeting() => TheClassesThisDeployCarries(ClassNoun.Meeting);

    /// <summary>The end of the Mac's sentence about a computer asleep at a deploy's time. Windows' own no longer says it (ruling 223.16); the contract check still reads it.</summary>
    public static string CouldBeWellAfterTheClass(ClassNoun noun = ClassNoun.Class) => $"which could be well after the {One(noun)} it was meant for.";
    public static string CouldBeWellAfterTheClassForAMeeting() => CouldBeWellAfterTheClass(ClassNoun.Meeting);

    // What a change stopped part way was changing; PartWay picks among them.

    public static string PartWayTheClassDates(ClassNoun noun = ClassNoun.Class) => $"the {One(noun)} dates";
    public static string PartWayTheClassDatesForAMeeting() => PartWayTheClassDates(ClassNoun.Meeting);

    public static string PartWayTheClasses(ClassNoun noun = ClassNoun.Class) => $"the {Many(noun)}";
    public static string PartWayTheClassesForAMeeting() => PartWayTheClasses(ClassNoun.Meeting);

    public static string PartWayTheClassesAndTheCopy(ClassNoun noun = ClassNoun.Class) => $"the {Many(noun)} and the copy";
    public static string PartWayTheClassesAndTheCopyForAMeeting() => PartWayTheClassesAndTheCopy(ClassNoun.Meeting);

    public static string PartWayTheCopyOfTheClass(ClassNoun noun = ClassNoun.Class) => $"the copy of the {One(noun)}";
    public static string PartWayTheCopyOfTheClassForAMeeting() => PartWayTheCopyOfTheClass(ClassNoun.Meeting);

    public static string PartWayTheSectionsClassDates(ClassNoun noun = ClassNoun.Class) => $"the section's {One(noun)} dates";
    public static string PartWayTheSectionsClassDatesForAMeeting() => PartWayTheSectionsClassDates(ClassNoun.Meeting);

    public static string PartWayTheClassesYouMadeRoomAmong(ClassNoun noun = ClassNoun.Class) => $"the {Many(noun)} you made room among";
    public static string PartWayTheClassesYouMadeRoomAmongForAMeeting() => PartWayTheClassesYouMadeRoomAmong(ClassNoun.Meeting);

    public static string PartWayTheClassesYouAskedFor(ClassNoun noun = ClassNoun.Class) => $"the {Many(noun)} you asked for";
    public static string PartWayTheClassesYouAskedForForAMeeting() => PartWayTheClassesYouAskedFor(ClassNoun.Meeting);

    /// <summary>A re-date's clause for "Earlier, you …" (<c>undid</c>) when only what the classes use was written.</summary>
    public static string UndoneReDatedWhatTheClassesUse(ClassNoun noun = ClassNoun.Class) => $"re-dated what the {Many(noun)} use";
    public static string UndoneReDatedWhatTheClassesUseForAMeeting() => UndoneReDatedWhatTheClassesUse(ClassNoun.Meeting);

    /// <summary>The same clause when <paramref name="count"/> classes' own dates were written.</summary>
    public static string UndoneReDatedTheClasses(int count, ClassNoun noun = ClassNoun.Class) =>
        $"re-dated {count} {(count == 1 ? One(noun) : Many(noun))} and what they use";
    public static string UndoneReDatedTheClassesForAMeeting(int count) => UndoneReDatedTheClasses(count, ClassNoun.Meeting);

    /// <summary>The clause for class pages added, named while there are few.</summary>
    public static string UndoneAddedClassPages(IReadOnlyList<string> names, ClassNoun noun = ClassNoun.Class) => names.Count switch
    {
        1 => UndoneAddedTheClassPage(names[0], noun),
        2 => UndoneAddedTwoClassPages(names[0], names[1], noun),
        _ => $"added {names.Count} {One(noun)} pages",
    };
    public static string UndoneAddedClassPagesForAMeeting(IReadOnlyList<string> names) => UndoneAddedClassPages(names, ClassNoun.Meeting);

    public static string UndoneAddedTheClassPage(string page, ClassNoun noun = ClassNoun.Class) => $"added the {One(noun)} page {page}";
    public static string UndoneAddedTheClassPageForAMeeting(string page) => UndoneAddedTheClassPage(page, ClassNoun.Meeting);

    public static string UndoneAddedTwoClassPages(string first, string second, ClassNoun noun = ClassNoun.Class) =>
        $"added the {One(noun)} pages {first} and {second}";
    public static string UndoneAddedTwoClassPagesForAMeeting(string first, string second) =>
        UndoneAddedTwoClassPages(first, second, ClassNoun.Meeting);

    /// <summary>The activity line for settler S3 (<c>AssistAgent.NextClassPointedLine</c>).</summary>
    public static string TrailChoseToAddTheNextClass(string asked, ClassNoun noun = ClassNoun.Class) =>
        $"chose to add the next {One(noun)} for a request that {asked} — nothing was added, and the teacher was shown the sentences that do it";
    public static string TrailChoseToAddTheNextClassForAMeeting(string asked) => TrailChoseToAddTheNextClass(asked, ClassNoun.Meeting);

    public static string WhichDayShouldTheNewClassTake(ClassNoun noun = ClassNoun.Class) => $"Which day should the new {One(noun)} take?";
    public static string WhichDayShouldTheNewClassTakeForAMeeting() => WhichDayShouldTheNewClassTake(ClassNoun.Meeting);
}
