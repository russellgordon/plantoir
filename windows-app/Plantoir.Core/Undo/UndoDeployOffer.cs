using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Core.Undo;

/// <summary>
/// What an Edit ▸ Undo or Redo that moved a step left out of step with the
/// websites (#949 E6, the mac's <c>UndoDeployOffer.Decision</c>): the step's
/// course and the sections whose website <c>rule.deployed</c> answered
/// offerToDeploy for, in order.
/// </summary>
public sealed record UndoDeployDecision(string? CourseCode, IReadOnlyList<int> Sections, bool Backward);

/// <summary>The window Undo was chosen in, as the offer to deploy sees it (#949 E6).</summary>
public interface IWindowOfferingToDeploy
{
    /// <summary>The working folder the window shows now, or null.</summary>
    string? Folder { get; }

    /// <summary>Whether that section's own Deploy would be greyed at this moment.</summary>
    bool DeployIsGreyed(string courseCode, int section);

    /// <summary>Whether a dialog is up in this window now (WinUI shows one at a time).</summary>
    bool ADialogIsOpen { get; }

    /// <summary>The one dialog: Deploy (the default), Cancel (Esc too), or not shown at all.</summary>
    Task<DeployOfferAnswer> AskToDeploy(string title, string message, string deployButton, string cancelButton);

    /// <summary>Selects the section in this window, as a click on its row does, and presses its own Deploy; false when its Deploy was greyed by then (nothing pressed).</summary>
    bool SelectAndPressDeploy(string courseCode, int section);
}

/// <summary>What became of the offer's dialog (E6's review, MEDIUM 2).</summary>
public enum DeployOfferAnswer { Deploy, Cancel, NotShown }

/// <summary>
/// The offer to deploy after an Undo (#949 E6; the mac's U6a and u7-15;
/// <c>shared-rules.json</c> → <c>undo.deployOffer</c> and
/// <c>undo.deployOfferCases</c>). The step's pages are read just before the
/// move and again after it; each section whose website the pages are on is
/// asked of <see cref="UndoWebsite.Answer"/> (a page inside
/// <c>section&lt;N&gt;/</c> of section N alone, any other page of every
/// section). One dialog only after an Undo that leaves exactly one section out
/// of step whose Deploy is not greyed; anything else out of step is one trail
/// line (Round 10, M1 and M2).
/// </summary>
public static class UndoDeployOffer
{
    internal const string DeployActionKey = "deploySection";

    public const string DeployButton = "Deploy";
    public const string CancelButton = "Cancel";

    public static string Title(int section) => $"Section {section}\u2019s website still shows what you undid.";

    public static string Message(int section) => $"Deploy section {section} now to bring its website up to date?";

    /// <summary>A page the step changes, by op path, and its text either side of the move (null: no page).</summary>
    internal sealed record PageText(string Path, string? Before, string? After);

    /// <summary>A section of the step's course: its published-pages record, destinations and site markers.</summary>
    internal sealed record SectionRecord(int Section, IReadOnlyList<UndoWebsiteFragment>? Record,
                                         IReadOnlyList<string> Destinations, IReadOnlyCollection<string> SiteMarkers);

    /// <summary>The step about to be moved, its working folder, and its pages as they were just before the move.</summary>
    internal sealed record Before(UndoStep Step, string Root, IReadOnlyDictionary<string, string?> PageTexts);

    /// <summary>The sections the move left out of step, in order (the mac's <c>decide</c>).</summary>
    internal static IReadOnlyList<int> Decide(string? actionKey, IReadOnlyList<UndoOp> ops,
                                              IReadOnlyList<PageText> pages, IReadOnlyList<SectionRecord> sections)
    {
        if (actionKey == DeployActionKey) return [];
        bool changesMore = ChangesMoreThanVisibility(ops);
        var outOfStep = new List<int>();
        foreach (SectionRecord section in sections)
        {
            var moves = new List<UndoWebsiteMove>();
            foreach (PageText page in pages)
            {
                if (UndoWebsite.PlaceOf(page.Path) is not { } place) continue;
                if (!IsOnTheWebsite(section.Section, place)) continue;
                moves.Add(new UndoWebsiteMove(page.Path, IsVisible(page.Before, section.Section), IsVisible(page.After, section.Section)));
            }
            if (moves.Count == 0) continue;
            UndoWebsiteAnswer answer = UndoWebsite.Answer(moves, changesMore, section.Record, section.Destinations, section.SiteMarkers);
            if (answer == UndoWebsiteAnswer.OfferToDeploy) outOfStep.Add(section.Section);
        }
        return outOfStep;
    }

    /// <summary>Whether a page at this place is on that section's website: inside <c>section&lt;N&gt;/</c> only N's, else every section's.</summary>
    internal static bool IsOnTheWebsite(int section, string place)
    {
        string[] parts = place.Split('/');
        if (parts.Length < 2) return true;
        string folder = parts[0].ToLowerInvariant();
        if (!folder.StartsWith("section", StringComparison.Ordinal)) return true;
        string digits = folder["section".Length..];
        if (!int.TryParse(digits, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int number)
            || number.ToString(System.Globalization.CultureInfo.InvariantCulture) != digits) return true;
        return number == section;
    }

    private static bool IsVisible(string? text, int section) =>
        text is not null && PageVisibilityReader.Answer(text, section) != PageVisibility.Hidden;

    /// <summary>Whether the step changes more than whether pages are shown: any op but a recompute or a visibility key's line.</summary>
    internal static bool ChangesMoreThanVisibility(IReadOnlyList<UndoOp> ops)
    {
        foreach (UndoOp op in ops)
        {
            if (op.Kind == "recompute") continue;
            if (op.Kind == "editLine" && op.Key is { } key && NamesAVisibilityKey(key + ":")) continue;
            return true;
        }
        return false;
    }

    /// <summary>The mac's <c>CopiedPageText.namesAVisibilityKey</c>.</summary>
    private static bool NamesAVisibilityKey(string line)
    {
        string name = line.StartsWith('"') || line.StartsWith('\'') ? line[1..] : line;
        if (name.StartsWith("publishForSection", StringComparison.Ordinal) || name.StartsWith("draftSection", StringComparison.Ordinal)) return true;
        foreach (string key in new[] { "publish", "draft" })
        {
            if (!name.StartsWith(key, StringComparison.Ordinal) || name.Length == key.Length) continue;
            char after = name[key.Length];
            if (after is ':' or '"' or '\'') return true;
        }
        return false;
    }

    /// <summary>Every page path the step's ops name, once each, in order.</summary>
    internal static IReadOnlyList<string> PagePaths(UndoStep step)
    {
        var paths = new List<string>();
        foreach (UndoOp op in step.Ops)
            foreach (string path in op.PathsNamed)
                if (UndoWebsite.PlaceOf(path) is not null && !paths.Contains(path)) paths.Add(path);
        return paths;
    }

    private static Dictionary<string, string?> PageTexts(UndoStep step, string root)
    {
        var texts = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (string path in PagePaths(step))
        {
            string? text;
            try
            {
                string full = UndoDoor.FullPath(root, path);
                text = File.Exists(full) ? File.ReadAllText(full) : null;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
            {
                text = null;
            }
            texts[path] = text;
        }
        return texts;
    }

    /// <summary>
    /// The step about to move and its pages, read just before the move (the
    /// mac's <c>readBefore</c>); null when the named step is not next or its
    /// folder cannot be told. A step with no course has no pages read.
    /// </summary>
    internal static Before? ReadBefore(UndoForThisProcess list, string? folder, long seq, bool backward)
    {
        UndoObsidianHold.Direction direction = backward ? UndoObsidianHold.Direction.Undo : UndoObsidianHold.Direction.Redo;
        if (UndoObsidianHold.NewestStep(list.Journal, direction) is not { } step || step.Seq != seq) return null;
        // The list's own working folder; the no-folder list's step by where it was made.
        if ((folder ?? UndoRecovery.RootOf(step, list.Journal)) is not { Length: > 0 } root) return null;
        // A step with no course (Remove Group, #827) is read for its bands
        // alone: it has no one course whose website could be out of step.
        bool hasACourse = !string.IsNullOrEmpty(step.Course);
        return new Before(step, root, hasACourse ? PageTexts(step, root) : new Dictionary<string, string?>());
    }

    /// <summary>After the move: the step's course read again, each section's record, and the decision (the mac's <c>afterUndoMove</c>).</summary>
    internal static UndoDeployDecision? AfterTheMove(Before before, bool backward)
    {
        if (before.Step.Course is not { Length: > 0 } stepsCourse || ScheduledRun.ReadCourse(before.Root, stepsCourse) is not { } course) return null;
        var sections = new List<SectionRecord>();
        foreach (int number in course.SectionNumbers)
        {
            UndoWebsiteInputs inputs = UndoWebsite.Inputs(course, number);
            sections.Add(new SectionRecord(number, inputs.Record, inputs.Destinations, inputs.SiteMarkers));
        }
        Dictionary<string, string?> now = PageTexts(before.Step, before.Root);
        var pages = new List<PageText>();
        foreach (string path in PagePaths(before.Step))
        {
            pages.Add(new PageText(path, before.PageTexts.GetValueOrDefault(path), now.GetValueOrDefault(path)));
        }
        return new UndoDeployDecision(course.Code, Decide(before.Step.ActionKey, before.Step.Ops, pages, sections), backward);
    }

    /// <summary>
    /// After the result is shown: the dialog in the window Undo was chosen in,
    /// only when it still shows the step's folder; the trail line in every
    /// case with a section out of step (the mac's <c>showTheDeployOffer</c>
    /// and <c>answerTheDeployOffer</c>).
    /// </summary>
    public static Task OfferInTheChosenWindow(UndoDeployDecision? decision, string? stepFolder, IWindowOfferingToDeploy chosen) =>
        OfferInTheChosenWindow(decision, stepFolder, chosen, UndoTrail.ToTheActivityTrail);

    internal static async Task OfferInTheChosenWindow(UndoDeployDecision? decision, string? stepFolder,
                                                     IWindowOfferingToDeploy chosen, Action<UndoTrailLine> trail)
    {
        if (decision is not { CourseCode: { } code } || decision.Sections.Count == 0 || stepFolder is null) return;
        if (chosen.Folder is not { } shown || !WorkingFolder.Comparer.Equals(shown, stepFolder)) return;
        string afterIt = decision.Backward ? "after an undo" : "after a redo";
        if (decision.Sections.Count > 1)
        {
            trail(Line(code, null, $"Sections {Spoken(decision.Sections)} of {code} no longer match their websites {afterIt}; nothing was offered"));
            return;
        }
        int section = decision.Sections[0];
        if (!decision.Backward)
        {
            trail(Line(code, section, $"Section {section} of {code} no longer matches its website {afterIt}; nothing was offered"));
            return;
        }
        if (chosen.DeployIsGreyed(code, section))
        {
            trail(Line(code, section, $"Section {section} of {code} no longer matches its website {afterIt}; its Deploy is greyed, so nothing was offered"));
            return;
        }
        // E6's review, MEDIUM 2: another dialog up in this window would make
        // ShowAsync throw; nothing is offered, and the line says so.
        if (chosen.ADialogIsOpen)
        {
            trail(Line(code, section, $"Section {section} of {code} no longer matches its website {afterIt}; another dialog was open, so nothing was offered"));
            return;
        }
        DeployOfferAnswer answer = await chosen.AskToDeploy(Title(section), Message(section), DeployButton, CancelButton);
        string offered = $"offered to deploy Section {section} of {code} after an undo";
        if (answer == DeployOfferAnswer.NotShown)
        {
            trail(Line(code, section, $"{offered}; the dialog could not be shown, so nothing was chosen"));
            return;
        }
        if (answer == DeployOfferAnswer.Cancel)
        {
            trail(Line(code, section, $"{offered}; the teacher chose {CancelButton}"));
            return;
        }
        // E6's review, LOW 1: the line tells a press from no press.
        bool pressed = chosen.Folder is { } stillShown && WorkingFolder.Comparer.Equals(stillShown, stepFolder)
            && !chosen.DeployIsGreyed(code, section)
            && chosen.SelectAndPressDeploy(code, section);
        trail(Line(code, section, pressed
            ? $"{offered}; the teacher chose {DeployButton}"
            : $"{offered}; the teacher chose {DeployButton}, but its Deploy was greyed by then, so nothing was pressed"));
    }

    private static UndoTrailLine Line(string code, int? section, string words) =>
        new(ActivityTrail.Event.UndoOfferedToDeploy, code, section, words);

    /// <summary>"1", "1 and 2", "1, 2 and 3".</summary>
    internal static string Spoken(IReadOnlyList<int> sections)
    {
        var words = new System.Text.StringBuilder();
        for (int index = 0; index < sections.Count; index++)
        {
            if (index > 0) words.Append(index == sections.Count - 1 ? " and " : ", ");
            words.Append(sections[index]);
        }
        return words.ToString();
    }
}
