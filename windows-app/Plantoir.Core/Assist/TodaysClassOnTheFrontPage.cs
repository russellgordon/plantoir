using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;

namespace Plantoir.Core.Assist;

/// <summary>
/// Preview offers to show TODAY's class on the section's front page (#406,
/// mac #397; <c>class-planning.json</c> → <c>todaysClassOnTheFrontPage</c>).
/// </summary>
/// <remarks>
/// <para><b>Asked from the Preview BUTTON only.</b> Never from plantoir-mcp,
/// the assistant's preview, a scheduled deploy, a repair's rebuild, Start of
/// the Year or Course Settings: those would block on a question nobody may be
/// watching. This type decides and writes; the section window is the only
/// caller that asks (<c>SectionDetailView.OfferTodaysClass</c>), and a source
/// test pins that no other file calls <see cref="Offer"/>.</para>
///
/// <para><b>Today is the teacher's clock and the page's day as WRITTEN</b> —
/// the first ten characters of its <c>created</c>, never converted
/// (<c>sectionIndexPointer.dateCases.why</c>). Only a class CERTAINLY visible
/// is offered: a <c>publish:</c> this app cannot read is hidden by the build.
/// A front page with no class line is not asked about, although this app's
/// pointer would insert one: where a class belongs on such a page is the
/// teacher's (<c>whenNoClassIsTransclusion</c>).</para>
///
/// <para><b>Rejected</b> (the contract's list): the build detecting it (the
/// answer would come after the preview was built, and the container's clock is
/// not the teacher's); asking inside every preview; following the pointer's own
/// newest-visible target (offers tomorrow's class published early); remembering
/// Not Today for the whole section, or in the app's preferences.</para>
/// </remarks>
public static class TodaysClassOnTheFrontPage
{
    // ---- Wording (todaysClassOnTheFrontPage.wording; pinned by TodaysClassContractTests)

    public static string Question(string @class) => $"Show {@class} on the front page?";
    public static string Because(ClassNoun noun, string shown) =>
        $"Today’s {Noun(noun)} is published, but the front page still shows {shown}.";
    public const string Show = "Show on Front Page";
    /// <summary>The decline: "Not Now" on an offer Plantoir raised by itself (#987; it was "Not Today"). The key keeps its name.</summary>
    public const string NotToday = "Not Now";
    public const string NotChangedTitle = "The front page was not changed.";
    public static string NoLongerOffered(ClassNoun noun) =>
        $"The front page or today’s {Noun(noun)} changed while you were deciding, so it was left as it is.";

    private static string Noun(ClassNoun noun) => noun == ClassNoun.Meeting ? "meeting" : "class";

    // ---- When the page could not be saved (whenItCouldNotBeSaved; #1068, ruling 213.6)

    /// <summary><c>wording.stillShowsLabel</c>.</summary>
    public const string StillShowsLabel = "Still shows";

    /// <summary><c>wording.couldNotSaveCause</c>.</summary>
    public const string CouldNotSaveCause = "Another program, such as Obsidian or one that syncs your files, was using the page";

    /// <summary><c>wording.done</c>: closes the alert, and Escape.</summary>
    public const string Done = "Done";

    /// <summary><c>wording.tryAgain</c>: the default.</summary>
    public const string TryAgain = "Try Again";

    /// <summary>The alert's message: the facts, each on a line of its own (<c>whenItCouldNotBeSaved</c>).</summary>
    public static string CouldNotSaveMessage(string shown, string course, int section) =>
        $"{PageLabel}: {PageValue(course, section.ToString(CultureInfo.InvariantCulture))}\n" +
        $"{StillShowsLabel}: {shown}\n" +
        $"{LikelyCauseLabel}: {CouldNotSaveCause}";

    // ---- When another change reached the page at the same moment (#1068, page four drawing f2; ruling 127)
    //
    // Show on Front Page went in while another program saved the front page
    // (Outcome.ShownOverAnotherChange): ONE alert, put together as
    // whenAnotherChangeArrives says. OK is the default; Open Folder, which
    // opens the front page's folder, is there only when the other program's
    // version was kept beside the page.

    /// <summary><c>wording.anotherChangeTitle</c>.</summary>
    public static string AnotherChangeTitle(ClassNoun noun) => $"Another change reached the front page as today’s {Noun(noun)} was added.";

    /// <summary><c>wording.anotherChange</c>.</summary>
    public static string AnotherChange(string @class) => $"The front page now shows {@class}. Open it in Obsidian to check it.";

    /// <summary><c>wording.pageLabel</c>.</summary>
    public const string PageLabel = "Page";

    /// <summary><c>wording.pageValue</c>.</summary>
    public static string PageValue(string course, string section) => $"Front page, {course} Section {section}";

    /// <summary><c>wording.likelyCauseLabel</c>.</summary>
    public const string LikelyCauseLabel = "Likely cause";

    /// <summary><c>keptOnWindows.likelyCauseValue</c>: here the usual sync service is OneDrive (ruling 213.5), where the mac's <c>wording.likelyCauseValue</c> names iCloud Drive.</summary>
    public const string LikelyCauseValue = "Obsidian, or a sync service such as OneDrive, saved the page at the same moment";

    /// <summary><c>wording.alsoKeptLabel</c>.</summary>
    public const string AlsoKeptLabel = "Also kept";

    /// <summary><c>wording.alsoKeptValue</c>, for one page kept beside the front page, as Obsidian names it.</summary>
    public static string AlsoKeptValue(string kept) => $"“{kept}”, the page as the other program saved it";

    /// <summary><c>keptOnWindows.showKept</c>: the path bar's open-the-folder action (<c>workingFolderPathBar</c>, its <c>windowsLabel</c>).</summary>
    public const string OpenKeptFolder = "Open Folder";

    /// <summary>
    /// <c>keptOnWindows.keptGone</c>, for one kept name: said in place of the
    /// mac's <c>wording.keptGone</c>, because here the button opens the folder
    /// (Russell's ruling 9 of 2026-11-26).
    /// </summary>
    public static string KeptGoneSentence(string kept) => $"“{kept}” is no longer there, so the folder was not opened.";

    /// <summary>The alert's message: what happened, a blank line, then the facts, each on a line of its own (<c>whenAnotherChangeArrives</c>).</summary>
    public static string AnotherChangeMessage(string @class, string course, int section, IReadOnlyList<string> namesKept)
    {
        var message = new StringBuilder(AnotherChange(@class));
        message.Append("\n\n").Append(PageLabel).Append(": ").Append(PageValue(course, section.ToString(CultureInfo.InvariantCulture)));
        message.Append('\n').Append(LikelyCauseLabel).Append(": ").Append(LikelyCauseValue);
        foreach (string name in namesKept) message.Append('\n').Append(AlsoKeptLabel).Append(": ").Append(AlsoKeptValue(name));
        return message.ToString();
    }

    /// <summary>An alert's two buttons, as the section window renders them: the action, and the one that closes (Escape).</summary>
    public enum AlertButton { Action, Close }

    /// <summary>
    /// Everything an alert shows, in plain values, so the section window only
    /// renders it and a test can read it (W7b2-9 review 1, MEDIUM 1). Every
    /// alert has a visible closing button (<paramref name="CloseButton"/>,
    /// Escape); <paramref name="ActionButton"/> is null for an alert with OK alone.
    /// </summary>
    public sealed record AlertDescription(string? Title, string Message, string? ActionButton, string CloseButton, AlertButton Default);

    /// <summary>
    /// The alert after another change: what it shows (<see cref="Shows"/>) and
    /// what a press does (<see cref="PressedAsync"/>).
    /// </summary>
    public sealed record AnotherChangeAlert(AlertDescription Shows, IReadOnlyList<string> VersionsKept)
    {
        /// <summary>
        /// A press: Open Folder (the action) opens the folder that holds the
        /// kept page, or says <c>keptOnWindows.keptGone</c> through <paramref name="show"/>;
        /// OK, Escape, or an alert that was never shown (null) does nothing.
        /// </summary>
        public Task PressedAsync(AlertButton? pressed, Func<AlertDescription, Task> show, Action<string> openFolder)
        {
            if (pressed != AlertButton.Action) return Task.CompletedTask;
            return OpenTheKeptFolderAsync(VersionsKept, gone => show(GoneAlert(gone)), openFolder);
        }
    }

    /// <summary>
    /// The ONE alert when another program saved the front page as today's
    /// class went in (#1068). OK is the closing button AND the default, so
    /// Enter and Escape are both OK (an informational alert); Open Folder is
    /// the action, only when a version was kept.
    /// </summary>
    public static AnotherChangeAlert AnotherChangeAlertFor(Offering offer, Outcome.ShownOverAnotherChange landed, ClassNoun noun,
                                                           string course, int section) =>
        new(new AlertDescription(AnotherChangeTitle(noun), AnotherChangeMessage(offer.Show, course, section, landed.NamesKept),
                                 landed.VersionsKept.Count > 0 ? OpenKeptFolder : null, "OK", AlertButton.Close),
            landed.VersionsKept);

    /// <summary>The <c>keptOnWindows.keptGone</c> alert: the sentences alone, with OK (the mac's NSAlert; WinUI's title is optional).</summary>
    public static AlertDescription GoneAlert(string keptGoneSentences) =>
        new(null, keptGoneSentences, null, "OK", AlertButton.Close);

    /// <summary>The alert when the page could not be saved: Try Again is the action and the default, Done closes it (Escape).</summary>
    public static AlertDescription CouldNotSaveAlert(Offering offer, string course, int section) =>
        new(NotChangedTitle, CouldNotSaveMessage(offer.Shows, course, section), TryAgain, Done, AlertButton.Action);

    /// <summary>The alert when the question no longer fits: the sentence, with OK.</summary>
    public static AlertDescription NoLongerOfferedAlert(ClassNoun noun) =>
        new(NotChangedTitle, NoLongerOffered(noun), null, "OK", AlertButton.Close);

    /// <summary>
    /// Show on Front Page, and Try Again for as long as the page cannot be
    /// saved and the teacher asks (<c>whenItCouldNotBeSaved</c>). Ends before
    /// the preview starts, so a later try is still in time for it. Another
    /// program's save in the same instant is the caller's to say
    /// (<see cref="AnotherChangeAlertFor"/>).
    /// </summary>
    /// <param name="tryOnce">One try: the same offer for the day it was asked, the busy checks included, with its trail line.</param>
    /// <param name="show">Shows an alert and answers the button pressed; null when it could not be shown, which tries nothing more.</param>
    /// <returns>What the last try did.</returns>
    public static async Task<Outcome> ShowWithTryAgainAsync(Offering offer, ClassNoun noun, string course, int section,
                                                            Func<Outcome> tryOnce, Func<AlertDescription, Task<AlertButton?>> show)
    {
        while (true)
        {
            Outcome outcome = tryOnce();
            if (outcome is Outcome.NoLongerOffered) await show(NoLongerOfferedAlert(noun));
            if (outcome is not Outcome.CouldNotSave) return outcome;
            if (await show(CouldNotSaveAlert(offer, course, section)) != AlertButton.Action) return outcome;
        }
    }

    /// <summary>
    /// What Open Folder does (the mac's <c>FolderActions.showInFinder(files:)</c>
    /// and its plan): a kept page no longer there is said with
    /// <c>keptOnWindows.keptGone</c>, one sentence per name, before anything opens; the
    /// FOLDER that holds the kept pages still there is then opened, once.
    /// The page itself is never selected or revealed, and with nothing left no folder is opened.
    /// </summary>
    /// <param name="versionsKept">Each kept page's full path (<see cref="Outcome.ShownOverAnotherChange.VersionsKept"/>).</param>
    /// <param name="sayGone">Shows the <c>keptOnWindows.keptGone</c> sentences in an alert with OK.</param>
    /// <param name="openFolder">Opens a folder in File Explorer (the path bar's <c>FolderActions.OpenFolder</c>).</param>
    public static async Task OpenTheKeptFolderAsync(IReadOnlyList<string> versionsKept,
                                                    Func<string, Task> sayGone, Action<string> openFolder)
    {
        var gone = new List<string>();
        string? folder = null;
        foreach (string kept in versionsKept)
        {
            if (File.Exists(kept)) folder ??= System.IO.Path.GetDirectoryName(kept);
            else gone.Add(KeptGoneSentence(System.IO.Path.GetFileNameWithoutExtension(kept)));
        }
        if (gone.Count > 0) await sayGone(string.Join(" ", gone));
        if (folder is not null) openFolder(folder);
    }

    /// <summary>The class offered and the class the line names, both by file name.</summary>
    public sealed record Offering(string Show, string Shows, string ShowPath);

    /// <summary>What Show on Front Page did (the mac's <c>TodaysClassOnTheFrontPage.Outcome</c>).</summary>
    public abstract record Outcome
    {
        private Outcome() { }

        /// <summary>The front page now shows the class asked about.</summary>
        public sealed record Written : Outcome;

        /// <summary>
        /// The front page now shows the class asked about, and another program
        /// saved it in the same instant (#1068; the mac's
        /// <c>shownOverAnotherChange</c>): that program's version is kept
        /// beside it under a name the teacher can see, or nothing is kept
        /// when both were the same. Said in ONE alert (<see cref="AnotherChangeAlertFor"/>).
        /// </summary>
        /// <param name="VersionsKept">Each kept page's full path.</param>
        public sealed record ShownOverAnotherChange(IReadOnlyList<string> VersionsKept) : Outcome
        {
            /// <summary>Each kept page's name, as the alert and the trail say it.</summary>
            public IReadOnlyList<string> NamesKept => UndoRaceLanding.NamesOf(VersionsKept);
        }

        /// <summary>The front page already showed today's class: nothing was written.</summary>
        public sealed record AlreadyShows : Outcome;

        /// <summary>The front page or today's class changed while the teacher was deciding: nothing was written.</summary>
        public sealed record NoLongerOffered : Outcome;

        /// <summary>The write was refused: nothing was changed, so the page still shows what it showed.</summary>
        public sealed record CouldNotSave : Outcome;
    }

    private static readonly Regex WrittenDay = new(@"^(\d{4}-\d{2}-\d{2})", RegexOptions.CultureInvariant);

    /// <summary>The day a class is for in this section, the first ten characters as written; null when none.</summary>
    internal static DateOnly? DayAsWritten(string text, int section, bool isSectionLocal)
    {
        string? raw = PageFrontmatter.StoredText(text, PageFrontmatter.CreatedKeyFor(section, isSectionLocal))
                      ?? (isSectionLocal ? null : PageFrontmatter.StoredText(text, "created"));
        if (raw is null) return null;
        string value = raw.Trim().Trim('"', '\'');
        var match = WrittenDay.Match(value);
        if (!match.Success) return null;
        return DateOnly.TryParseExact(match.Groups[1].Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
            ? day : null;
    }

    private sealed record ClassFacts(string Path, string Name, bool CertainlyVisible, DateOnly? Day, UnitDay? Number);

    /// <summary>
    /// Whether to ask, and about what — or null. Reads the real files.
    /// </summary>
    /// <param name="classPages">The section's class pages (full paths).</param>
    /// <param name="indexPath">The section's front page.</param>
    public static Offering? Offer(Course course, int section, IReadOnlyList<string> classPages, string indexPath,
                                  DateOnly today)
    {
        if (course.Configuration.KeptForReference) return null;
        if (!File.Exists(indexPath)) return null;
        try
        {
            var attributes = File.GetAttributes(indexPath);
            if (attributes.HasFlag(FileAttributes.ReparsePoint) || attributes.HasFlag(FileAttributes.ReadOnly)) return null;
        }
        catch { return null; }

        // Not UTF-8: it could not be changed, so nothing is offered (#1187, the mac's offer(forSection:in:today:)).
        string? indexText;
        try { indexText = PageToRewrite.TextAt(indexPath); } catch { return null; }
        if (indexText is null) return null;

        var naming = course.Configuration.Naming;
        var classes = classPages.Select(path =>
        {
            string text;
            try { text = PageToRewrite.TextAt(path) ?? ""; } catch { text = ""; }
            bool local = PagePaths.IsSectionLocal(course.DirectoryPath, path);
            string name = System.IO.Path.GetFileNameWithoutExtension(path);
            return new ClassFacts(path, name,
                text.Length > 0 && PageFrontmatter.Visibility(text, section) == PageVisibility.Visible,
                text.Length > 0 ? DayAsWritten(text, section, local) : null,
                naming.Parse(name));
        }).ToList();

        // (1) Today's class: certainly visible, dated today; the higher of the
        // course's own numbering breaks a tie.
        var todays = classes.Where(c => c.CertainlyVisible && c.Day == today)
            .OrderByDescending(c => c.Number ?? new UnitDay(0, 0))
            .FirstOrDefault();
        if (todays is null) return null;

        // (2) The line, found exactly as sectionIndexPointer.found says.
        if (SectionIndex.CurrentlyShowing(indexText, classes.Select(c => c.Name).ToList()) is not { } shownName) return null;
        var shown = classes.First(c => string.Equals(c.Name, shownName, StringComparison.OrdinalIgnoreCase));

        // (3) Not already right: a certainly visible class dated today or later.
        if (shown.CertainlyVisible && shown.Day is { } shownDay && shownDay >= today) return null;

        // (4) Not declined today for this class.
        if (DeclinedToday(course, section, today) == todays.Name) return null;

        return new Offering(todays.Name, shown.Name, todays.Path);
    }

    // ---- Not Today (file-formats.json → frontPageNotToday)

    public static string NotTodayPath(Course course, int section) =>
        System.IO.Path.Combine(course.DirectoryPath, ".publish_state", $"section{section}.front-page-not-today.json");

    /// <summary>The class declined on <paramref name="today"/>, or null.</summary>
    public static string? DeclinedToday(Course course, int section, DateOnly today)
    {
        try
        {
            var record = JObject.Parse(File.ReadAllText(NotTodayPath(course, section)));
            return (string?)record["day"] == today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                ? (string?)record["class"] : null;
        }
        catch { return null; }
    }

    /// <summary>
    /// Not Today: remembered for that section, the day asked and the class
    /// offered, as ONE step of that one record (#899 W7b2-7; the mac's
    /// <c>NotToday.write</c>, key <c>notTodayOnTheFrontPage</c>, made by
    /// <c>sheet</c>), its folder made by the swap. The caller makes the step
    /// (<see cref="AssistWorkspace.DeclineTodaysClass"/>: its list and door),
    /// as <see cref="TimetableMemory.WriteDown(string, string, int, IEnumerable{DateOnly}, string, DateOnly, UndoActionStep)"/>
    /// takes its own. Never told to today's undo (it never was). The bytes
    /// are Windows' own, as before. The same answer again changes nothing and
    /// makes no step.
    /// </summary>
    /// <returns>
    /// False when the record could not be written: it costs only the record
    /// (the question is asked once more today), never the answer, as the
    /// mac's <c>try?</c>. A step left part way has written the record, and
    /// says true.
    /// </returns>
    internal static bool RecordNotToday(Course course, int section, DateOnly askedOn, Offering offering, UndoActionStep step)
    {
        bool remembered;
        try
        {
            var record = new JObject
            {
                ["version"] = "1",
                ["day"] = askedOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                ["class"] = offering.Show,
            };
            step.Write(NotTodayPath(course, section), record.ToString(Newtonsoft.Json.Formatting.Indented) + "\n",
                       todaysUndoKeepsIt: false);
            step.Make();
            remembered = true;
        }
        // The record is in, what it held kept beside it: it IS remembered
        // (the trail's own line names the kept file, from the door).
        catch (UndoStepLeftPartWayException) { remembered = true; }
        // Anything else, the door's refusal or an error that is not the
        // disk's (a stop with the switch on): the record is not written, and
        // the sheet goes on (W7b2-7 review 1, LOW 1).
        catch { remembered = false; }
        Note(course, section, $"left the front page as it was — Not Today: {offering.Show} offered, it showed {offering.Shows}");
        return remembered;
    }

    /// <summary>
    /// Show on Front Page: read the page AGAIN, decide again for the day the
    /// question was asked, and write only the class that was asked about. An
    /// answer after midnight, or after a later class was published in
    /// Obsidian, writes nothing.
    /// </summary>
    /// <param name="pointerFor">The pointer facts for a class (the workspace's <c>PointerFor</c>).</param>
    /// <param name="tail">The time and offset the section's pages carry.</param>
    /// <param name="newStep">Makes the ONE step the front page is written through (#899 W7b2-6): the
    /// workspace's, key <c>showTodaysClassOnTheFrontPage</c>, made by <c>sheet</c>. Asked only once
    /// the page is to be written, so an answer that writes nothing makes no step.</param>
    internal static Outcome ShowOnTheFrontPage(Course course, int section, IReadOnlyList<string> classPages, string indexPath,
                                               DateOnly askedOn, Offering asked,
                                               Func<string, SectionIndex.Pointer> pointerFor, string tail,
                                               Func<UndoActionStep> newStep)
    {
        var again = Offer(course, section, classPages, indexPath, askedOn);
        if (again is null)
        {
            bool showsIt = ShowsNow(indexPath, classPages, asked.Show);
            Note(course, section, showsIt
                ? $"left the front page as it was — already showed today's {ClassPageSchemes.Say(course.Configuration.ClassNoun, "class", "meeting")}: {asked.Show} offered, it showed {asked.Show}"
                : $"left the front page as it was — it changed while the teacher was asked: {asked.Show} offered, it showed {asked.Shows}");
            return showsIt ? new Outcome.AlreadyShows() : new Outcome.NoLongerOffered();
        }
        if (!string.Equals(again.Show, asked.Show, StringComparison.OrdinalIgnoreCase))
        {
            Note(course, section, $"left the front page as it was — it changed while the teacher was asked: {asked.Show} offered, it showed {again.Shows}");
            return new Outcome.NoLongerOffered();
        }

        UndoRaceLanding? landing;
        string placed = $"put today's {ClassPageSchemes.Say(course.Configuration.ClassNoun, "class", "meeting")} on the front page — {asked.Show} in place of {again.Shows}";
        try
        {
            // ONE step through the door (#899 W7b2-6; the mac's show(_:in:)):
            // the teacher's own choice of class, so the page is the step's
            // content (writeFile), never the front page's rule (recompute).
            // Its before is read now, at plan time, by the step's Write.
            // Not UTF-8: written back, it would lose the letters that cannot be read (#1187).
            string text = PageToRewrite.TextAt(indexPath) ?? throw new IOException("the front page is not UTF-8");
            var day = DayAsWritten(File.ReadAllText(again.ShowPath), section, PagePaths.IsSectionLocal(course.DirectoryPath, again.ShowPath))!.Value;
            if (SectionIndex.PointedAndDated(text, pointerFor(again.ShowPath), day, tail) is not { } written)
                throw new IOException("the front page's class line could not be rewritten");
            var step = newStep();
            step.SettlesARace = true;
            step.Write(indexPath, written);
            step.Make();
            landing = step.RaceLanding;
        }
        catch (UndoStepLeftPartWayException) when (ShowsNow(indexPath, classPages, asked.Show))
        {
            // Not settled: another program has saved the page since, and it
            // names the class asked about. Recovery settles the step (#1068).
            landing = null;
        }
        catch
        {
            // Refused before anything changed (all or none), or the page
            // holds what another program has saved since.
            Note(course, section, $"left the front page as it was — could not be saved: {asked.Show} offered, it showed {asked.Shows}");
            return new Outcome.CouldNotSave();
        }
        if (landing is null)
        {
            ActivityTrail.Note(ActivityTrail.Event.PutTodaysClassOnTheFrontPage, placed, course.Code, section);
            return new Outcome.Written();
        }
        var overAnother = new Outcome.ShownOverAnotherChange(landing.VersionsKept);
        var line = new StringBuilder(placed).Append(". Another program saved the front page at the same moment");
        foreach (string name in overAnother.NamesKept) line.Append($"; its version is kept beside it as “{name}”");
        ActivityTrail.Note(ActivityTrail.Event.PutTodaysClassOnTheFrontPage, line.ToString(), course.Code, section);
        return overAnother;
    }

    /// <summary>Whether the front page's class line names this class now; false when the page cannot be read.</summary>
    private static bool ShowsNow(string indexPath, IReadOnlyList<string> classPages, string @class)
    {
        try
        {
            var names = new List<string>();
            foreach (string page in classPages) names.Add(System.IO.Path.GetFileNameWithoutExtension(page));
            return PageToRewrite.TextAt(indexPath) is { } text
                && string.Equals(SectionIndex.CurrentlyShowing(text, names), @class, StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    private static void Note(Course course, int section, string what) =>
        ActivityTrail.Note(ActivityTrail.Event.LeftTheFrontPageAsItWas, what, course.Code, section);
}
