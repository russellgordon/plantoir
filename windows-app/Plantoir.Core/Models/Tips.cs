using Plantoir.Core.Scripting;

namespace Plantoir.Core.Models;

/// <summary>Who a tip is for (<c>tips.tipsRule</c>).</summary>
public enum TipAudience
{
    /// <summary>A teacher new to Plantoir.</summary>
    New,
    /// <summary>A teacher who used an earlier version.</summary>
    Earlier,
    /// <summary>Opens in the same place when the tip before it goes (<see cref="TipRules.ToFollow"/>), never by itself.</summary>
    AfterTheFirst,
    /// <summary>Every teacher, new or not, of a course whose code gives it (<see cref="SubjectTips"/>, #1194). It does not retire.</summary>
    Subject,
}

/// <summary>How a tip that was showing went (<c>tips.whenATipIsShowing</c>).</summary>
public enum TipWentBy
{
    /// <summary>The teacher closed it: its close button, or Escape.</summary>
    Closed,
    /// <summary>The teacher pressed its own button.</summary>
    ItsButton,
    /// <summary>The teacher used the feature it is about.</summary>
    ItsFeature,
    /// <summary>What it points at left the screen, or its window closed.</summary>
    ItsPlaceWent,
}

/// <summary>
/// One tip and its words, exactly the contract's. A tip with a button opens
/// either a page of Help (<see cref="ButtonOpensHelpPage"/>) or Settings, at
/// the pane that holds the switch (<see cref="ButtonOpensSettings"/>).
/// <see cref="WaitsFor"/> names the issue whose feature is not finished: until
/// then the tip never comes.
/// </summary>
public sealed record Tip(string Id, TipAudience Audience, string Title, string Text,
                         string? Button = null, string? ButtonOpensHelpPage = null, bool ButtonOpensSettings = false,
                         string? WaitsFor = null)
{
    /// <summary>The title and the text as one, for Narrator, which WinUI has read a tip's name and nothing else.</summary>
    public string Spoken => Title + (Title.EndsWith('?') ? " " : ". ") + Text;
}

/// <summary>What the decision looks at (<c>tips.facts</c>).</summary>
public sealed record TipFacts(bool TipsAreOn, bool HeldForThisRun, string FirstRelease, string RunningRelease,
                              int? HoursSinceLastTip, IReadOnlyCollection<string> Seen,
                              IReadOnlyCollection<string> PlacesReady, IReadOnlyCollection<string> Used);

/// <summary>
/// What Plantoir keeps about tips, beside the switch
/// (<see cref="AppSettings.TipsAreOn"/>). Never changed in place: a change is
/// a new one, so a save on another thread never meets half of it.
/// </summary>
public sealed record TipsKept
{
    /// <summary>The first version of Plantoir this teacher used, as it was stored then; null before a launch has settled it.</summary>
    public string? FirstRelease { get; init; }

    /// <summary>The ids of the tips already shown, in the order shown.</summary>
    public IReadOnlyList<string> Seen { get; init; } = [];

    /// <summary>The ids of the tips whose feature the teacher has used, each once, noticed with tips on or off.</summary>
    public IReadOnlyList<string> Used { get; init; } = [];

    /// <summary>When a tip was last shown, UTC; null when none has been.</summary>
    public DateTime? LastShownAtUtc { get; init; }

    /// <summary>
    /// When counting began, UTC: the first launch with tips, then the last Show
    /// Tips Again. A page changed since counts as use (<see cref="PageUses"/>);
    /// null before a launch has settled it.
    /// </summary>
    public DateTime? CountingBeganAtUtc { get; init; }
}

/// <summary>What a window asking for a tip has now: the ids of the tips whose place is on screen and can be used, and the working folder it has open.</summary>
public sealed record TipsWindowNow(IReadOnlyCollection<string> PlacesReady, string? WorkingFolder);

/// <summary>
/// Which tip shows now, to whom, and their words (#851): plain functions over
/// facts, the Windows reading of <c>contracts/shared-rules.json</c> →
/// <c>tips</c>, every case of which <c>TipsContractTests</c> plays.
/// </summary>
public static class TipRules
{
    /// <summary>The feature release the tips for what is new belong to (<c>tips.release</c>). Never the new teacher's tip.</summary>
    public const string Release = "2.0";

    /// <summary>A day between tips, in hours.</summary>
    public const int HoursBetweenTips = 24;

    /// <summary>The general tips, in the contract's order: when several could show, the first does. The subject tips are <see cref="SubjectTips.All"/>.</summary>
    public static readonly IReadOnlyList<Tip> All =
    [
        new("newToPlantoir", TipAudience.New,
            "New to Plantoir?",
            "Start with the quick start in Help. It takes you from an empty folder to a class website.",
            Button: "Open Quick Start", ButtonOpensHelpPage: "quick-start"),
        new("planYourUnits", TipAudience.Earlier,
            "Plan your units here",
            "Choose Planning to write a unit plan, then share your plans with colleagues."),
        new("seeWhatYourCourseCovers", TipAudience.Earlier,
            "See what your course covers",
            "Choose Coverage to see which curriculum expectations your pages address."),
        new("findAnswersInHelp", TipAudience.Earlier,
            "Find answers in Help",
            "Choose Plantoir Help from the Help menu, then search for what you want to do."),
        new("revisePagesWithAnAssistant", TipAudience.Earlier,
            "Revise pages with an assistant",
            "Choose Revise With from the Section menu, then an assistant. Set Up an Assistant… adds one."),
        new("printAPageAsAHandout", TipAudience.Earlier,
            "Print a page as a handout",
            "Mark a page as printable in Obsidian, and it gets a Print button on the class website.",
            Button: "Show How in Help", ButtonOpensHelpPage: "printing"),
        new("seeTheWebsiteInYourFolder", TipAudience.Earlier,
            "See the website in your folder",
            "Choose Open in Browser to use the website you deployed to a folder, just as students will."),
        new("tipsCanBeTurnedOff", TipAudience.AfterTheFirst,
            "Tips can be turned off",
            "Use the switch in Settings.",
            Button: "Open Settings…", ButtonOpensSettings: true),
    ];

    /// <summary>
    /// The feature release of a version, its first two numbers: 2.0 for 2.0.4,
    /// and 1.4 for "1.4 (3)", as Windows once stored it. Null for anything else.
    /// </summary>
    public static Version? FeatureRelease(string version)
    {
        string[] numbers = version.Split(' ')[0].Split('.');
        if (numbers.Length < 2 || !int.TryParse(numbers[0], out int major) || !int.TryParse(numbers[1], out int minor)) return null;
        if (major < 0 || minor < 0) return null;
        return new Version(major, minor);
    }

    /// <summary>The argument with which a test, or a run for pictures, asks for tips all the same; the mac's name for it.</summary>
    public const string ShowTipsArgument = "--ui-test-show-tips";

    /// <summary>
    /// Whether a run shows no tip at all (<c>tips.facts.heldForThisRun</c>): one
    /// made by a test, which is what a state folder of its own means, or for
    /// pictures, unless it asks for them.
    /// </summary>
    public static bool IsHeld(bool hasStateDirectory, bool isForPictures, IReadOnlyCollection<string> arguments) =>
        (hasStateDirectory || isForPictures) && !arguments.Contains(ShowTipsArgument);

    /// <summary>
    /// The tip to show now; null for none (<c>tips.cases</c>,
    /// <c>tips.subjectTips.cases</c>): a subject tip only when no general one
    /// could show.
    /// </summary>
    public static Tip? ToShow(TipFacts facts)
    {
        if (facts.HoursSinceLastTip is { } hours && hours < HoursBetweenTips) return null;
        return GeneralToShow(facts) ?? SubjectToShow(facts);
    }

    private static Tip? GeneralToShow(TipFacts facts)
    {
        if (AudienceOf(facts) is not { } audience) return null;
        return FirstDue(All.Where(one => one.Audience == audience), facts);
    }

    /// <summary>
    /// A subject tip asks no release, since it does not retire. A new teacher's
    /// waits until the quick start tip was seen or the quick start opened, so
    /// it comes on a later day.
    /// </summary>
    private static Tip? SubjectToShow(TipFacts facts)
    {
        if (!TipsCanCome(facts)) return null;
        if (AudienceOf(facts) == TipAudience.New && FirstTipIsStillToCome(facts)) return null;
        return FirstDue(SubjectTips.All, facts);
    }

    private static bool FirstTipIsStillToCome(TipFacts facts) =>
        All.Any(one => one.Audience == TipAudience.New && !facts.Seen.Contains(one.Id) && !facts.Used.Contains(one.Id));

    /// <summary>The first of <paramref name="tips"/> not seen, its feature not used, and its place ready.</summary>
    private static Tip? FirstDue(IEnumerable<Tip> tips, TipFacts facts) =>
        tips.FirstOrDefault(one => !facts.Seen.Contains(one.Id) && !facts.Used.Contains(one.Id)
                                   && facts.PlacesReady.Contains(one.Id));

    /// <summary>Whether any tip at all can come: tips are on, and this run shows them.</summary>
    private static bool TipsCanCome(TipFacts facts) => facts.TipsAreOn && !facts.HeldForThisRun;

    /// <summary>
    /// The tip that opens where one has just gone, the same day; null for none
    /// (<c>tips.whenATipIsShowing.whatFollows</c>). It asks no place: it has
    /// the one the tip before it had.
    /// </summary>
    public static Tip? ToFollow(TipFacts facts, TipWentBy wentBy)
    {
        if (wentBy == TipWentBy.ItsPlaceWent) return null;
        if (AudienceOf(facts) != TipAudience.Earlier) return null;
        return All.FirstOrDefault(one => one.Audience == TipAudience.AfterTheFirst && !facts.Seen.Contains(one.Id));
    }

    /// <summary>Whose general tips can come: a new teacher's, or an earlier one's while they are new; null for nobody's.</summary>
    private static TipAudience? AudienceOf(TipFacts facts)
    {
        if (!TipsCanCome(facts)) return null;
        if (FeatureRelease(facts.FirstRelease) is not { } first || FeatureRelease(facts.RunningRelease) is not { } running) return null;
        if (first == running) return TipAudience.New;
        // Only what is new retires, so only these look at the release.
        if (first < running && running == FeatureRelease(Release)) return TipAudience.Earlier;
        return null;
    }

    /// <summary>
    /// The first version this teacher used (<c>tips.firstReleaseCases</c>): the
    /// one already recorded; otherwise the version last launched, and the
    /// running one when there is none. Asked before a launch writes its own.
    /// </summary>
    public static string FirstRelease(string? recorded, string? lastLaunched, string running)
    {
        if (!string.IsNullOrEmpty(recorded)) return recorded;
        return string.IsNullOrEmpty(lastLaunched) ? running : lastLaunched;
    }
}

/// <summary>The words round the tips that are not a tip's own (<c>tips.settingsSwitch</c>).</summary>
public static class TipsWording
{
    /// <summary>The Settings section the switch is in, first in the list.</summary>
    public const string PaneTitle = "General";

    public const string SwitchLabel = "Show tips";
}

/// <summary>The four lines tips leave on the activity trail, spelled as <c>activityTrail.mustRecord</c> spells them.</summary>
public static class TipTrail
{
    public static string Shown(Tip tip) => $"showed the tip “{tip.Title}”";

    public static string Closed(Tip tip, bool withItsButton) =>
        $"closed the tip “{tip.Title}”" + (withItsButton && tip.Button is { } button ? $", with {button}" : "");

    public static string Turned(bool on) => "Settings ▸ tips turned " + (on ? "on" : "off");

    public const string ShownAgain = "Help ▸ Show Tips Again — tips are on, and none counts as seen";
}

/// <summary>
/// Tips as the app asks about them (#851): which is showing and in which
/// window, and what showing one, closing one, using a feature, the switch in
/// Settings and Help ▸ Show Tips Again do to what is kept
/// (<c>tips.actionCases</c>). Everything is kept in <see cref="AppSettings"/>,
/// so a run with a state folder of its own keeps its own. One for the process;
/// what it holds is read and changed under one lock.
/// </summary>
/// <remarks>
/// At most one tip is showing, in one window. It COMES only when
/// <see cref="ShowWhatIsDueAsync"/> decides it, or straight after the one before it
/// (<see cref="TipRules.ToFollow"/>), and STAYS until it is closed, its feature
/// is used, its place goes, tips are turned off or Show Tips Again is chosen.
/// So whoever draws tips draws exactly what <see cref="ShowingIn"/> answers and
/// decides nothing.
/// </remarks>
public sealed class TipsModel
{
    private readonly object _gate = new();
    private readonly Func<AppSettings> _settings;
    private readonly string _runningRelease;
    private readonly bool _heldForThisRun;
    private readonly Func<DateTime> _utcNow;
    private readonly Func<PagesToRead, bool> _isUsedInPages;
    private readonly ListenersOnTheirThreads<Action> _changed = new();

    /// <summary>One reading of the pages at a time, whichever window asked. Never waited for under <see cref="_gate"/>.</summary>
    private readonly SemaphoreSlim _oneReading = new(1, 1);

    /// <summary>The tip on the screen now; null for none; under <see cref="_gate"/>.</summary>
    private Tip? _showing;

    /// <summary>The window it is in; under <see cref="_gate"/>.</summary>
    private object? _window;

    /// <param name="settings">Where tips are kept; the app gives the copy it runs on.</param>
    /// <param name="runningRelease">The version running now, "2.0.0".</param>
    /// <param name="heldForThisRun">Whether this run shows no tip (<see cref="TipRules.IsHeld"/>).</param>
    /// <param name="utcNow">The clock.</param>
    /// <param name="isUsedInPages">Reads the pages, on a thread of its own; null for <see cref="PageUses.IsUsed"/>.</param>
    public TipsModel(Func<AppSettings> settings, string runningRelease, bool heldForThisRun, Func<DateTime> utcNow,
                     Func<PagesToRead, bool>? isUsedInPages = null)
    {
        _isUsedInPages = isUsedInPages ?? PageUses.IsUsed;
        _settings = settings;
        _runningRelease = runningRelease;
        _heldForThisRun = heldForThisRun;
        _utcNow = utcNow;
        settings().TipsAreOnChanged += FollowTheSwitch;
    }

    /// <summary>What shows, or what could come, may have changed: draw <see cref="ShowingIn"/>, and ask again.</summary>
    public event Action? Changed
    {
        add => _changed.Add(value);
        remove => _changed.Remove(value);
    }

    /// <summary>The tip showing in <paramref name="window"/>; null for none.</summary>
    public Tip? ShowingIn(object window)
    {
        lock (_gate) return ReferenceEquals(_window, window) ? _showing : null;
    }

    /// <summary>
    /// The tip due now is showing in <paramref name="window"/> from now: seen,
    /// however it goes away. Answers whether one came. A tip about something
    /// written on a page is looked for in the pages first, off this thread; one
    /// found there is used, and does not come. What was read may have taken a
    /// while, so everything is then asked again from the start.
    /// </summary>
    /// <param name="now">What the window has at the moment it is asked, on the caller's thread; null when no tip can come there now.</param>
    public async Task<bool> ShowWhatIsDueAsync(object window, Func<TipsWindowNow?> now)
    {
        PagesToRead? notUsed = null;
        while (now() is { } here)
        {
            Tip? tip;
            PagesToRead? toRead;
            lock (_gate)
            {
                if (_showing is not null) return false;
                tip = Facts(here.PlacesReady) is { } facts ? TipRules.ToShow(facts) : null;
                if (tip is null) return false;
                toRead = PagesFor(tip, here.WorkingFolder);
                if (toRead == notUsed) toRead = null;
                if (toRead is null)
                {
                    _window = window;
                    Show(tip);
                }
            }
            if (toRead is null)
            {
                ActivityTrail.Note(ActivityTrail.Event.TipShown, TipTrail.Shown(tip));
                return true;
            }
            if (await IsUsedInPagesAsync(toRead)) NoteUse(toRead.TipId, toRead.CountingBeganAtUtc);
            else notUsed = toRead;
        }
        return false;
    }

    /// <summary>
    /// <paramref name="window"/> came to the front again. If the tip showing
    /// there is about something written on a page, the pages are read again: the
    /// teacher may have been in Obsidian doing what it says, and then it goes.
    /// </summary>
    public async Task ReadThePagesAgainAsync(object window, string? workingFolder)
    {
        PagesToRead? toRead;
        lock (_gate) toRead = _showing is { } showing && ReferenceEquals(_window, window) ? PagesFor(showing, workingFolder) : null;
        if (toRead is not null && await IsUsedInPagesAsync(toRead)) NoteUse(toRead.TipId, toRead.CountingBeganAtUtc);
    }

    /// <summary>What is read for this tip; null for one not read from pages, and where there is nothing to read. Under <see cref="_gate"/>.</summary>
    private PagesToRead? PagesFor(Tip tip, string? workingFolder) =>
        PageUses.IsReadFromPages(tip.Id) && !string.IsNullOrEmpty(workingFolder) && _settings().TipsKept.CountingBeganAtUtc is { } began
            ? new PagesToRead(tip.Id, workingFolder, began) : null;

    private async Task<bool> IsUsedInPagesAsync(PagesToRead toRead)
    {
        await _oneReading.WaitAsync();
        try { return await Task.Run(() => _isUsedInPages(toRead)); }
        finally { _oneReading.Release(); }
    }

    /// <summary>
    /// A tip went away, and how: the tip that follows it, if one does, is
    /// showing in its place from now. A tip that is not showing leaves no line
    /// and brings nothing.
    /// </summary>
    public void Close(Tip tip, TipWentBy wentBy)
    {
        Tip? next;
        lock (_gate)
        {
            if (_showing != tip) return;
            next = GoOn(wentBy);
        }
        TellItWent(tip, wentBy, next);
    }

    /// <summary>
    /// A tip's feature was used (each tip's <c>usedWhen</c>), with tips on or
    /// off; kept once. The tip about it goes if it is showing.
    /// </summary>
    public void Used(string id) => NoteUse(id, readSinceUtc: null);

    /// <param name="readSinceUtc">For a use read from the pages, when counting had begun then: after a Show Tips Again meanwhile it says nothing.</param>
    private void NoteUse(string id, DateTime? readSinceUtc)
    {
        Tip gone;
        Tip? next;
        lock (_gate)
        {
            AppSettings settings = _settings();
            TipsKept kept = settings.TipsKept;
            if (readSinceUtc is not null && readSinceUtc != kept.CountingBeganAtUtc) return;
            if (!kept.Used.Contains(id))
            {
                settings.TipsKept = kept with { Used = [.. kept.Used, id] };
                settings.Save();
            }
            if (_showing is not { } showing || showing.Id != id) return;
            gone = showing;
            next = GoOn(TipWentBy.ItsFeature);
        }
        TellItWent(gone, TipWentBy.ItsFeature, next);
    }

    /// <summary>What the decision looks at, now; null until a launch has settled the first release. Under <see cref="_gate"/>.</summary>
    private TipFacts? Facts(IReadOnlyCollection<string> placesReady)
    {
        AppSettings settings = _settings();
        TipsKept kept = settings.TipsKept;
        if (kept.FirstRelease is not { } firstRelease) return null;
        return new TipFacts(settings.TipsAreOn, _heldForThisRun, firstRelease, _runningRelease,
                            HoursSince(kept.LastShownAtUtc), kept.Seen, placesReady, kept.Used);
    }

    /// <summary><paramref name="tip"/> is the one showing: seen, and the day counts from now. Under <see cref="_gate"/>.</summary>
    private void Show(Tip tip)
    {
        _showing = tip;
        AppSettings settings = _settings();
        TipsKept kept = settings.TipsKept;
        settings.TipsKept = kept with { Seen = [.. kept.Seen.Union([tip.Id])], LastShownAtUtc = _utcNow() };
        settings.Save();
    }

    /// <summary>The tip showing has gone: the one that follows shows in the same window, or none does. Under <see cref="_gate"/>.</summary>
    private Tip? GoOn(TipWentBy wentBy)
    {
        Tip? next = Facts([]) is { } facts ? TipRules.ToFollow(facts, wentBy) : null;
        if (next is not null)
        {
            Show(next);
            return next;
        }
        _showing = null;
        _window = null;
        return null;
    }

    /// <summary>The lines for a tip gone and the one after it, and word to whoever draws. Outside the lock.</summary>
    private void TellItWent(Tip gone, TipWentBy wentBy, Tip? next)
    {
        ActivityTrail.Note(ActivityTrail.Event.TipClosed, TipTrail.Closed(gone, withItsButton: wentBy == TipWentBy.ItsButton));
        if (next is not null) ActivityTrail.Note(ActivityTrail.Event.TipShown, TipTrail.Shown(next));
        _changed.Raise(listener => listener());
    }

    /// <summary>
    /// The switch in Settings: one Settings step, and nothing kept beside it
    /// changes. Answers whether it changed; a line is written only then.
    /// </summary>
    public async Task<bool> TurnAsync(bool on)
    {
        if (!await _settings().ChangeTipsAreOnAsync(on)) return false;
        ActivityTrail.Note(ActivityTrail.Event.TipsTurnedOffOrOn, TipTrail.Turned(on));
        return true;
    }

    /// <summary>
    /// Help ▸ Show Tips Again: tips are on, and what was seen, what was used and
    /// when the last tip came are forgotten, and counting use from the pages
    /// begins again. The first release stays, so a
    /// teacher who used an earlier version is not taken for a new one. A
    /// Settings step only when tips were off: Undo of it turns them off again
    /// and brings nothing forgotten back.
    /// </summary>
    public async Task ShowTipsAgainAsync()
    {
        AppSettings settings = _settings();
        // Forgotten before anything hears that tips are on, so no window asks in between.
        if (!await settings.ChangeTipsAreOnAsync(true, whenMade: ForgetWhatWasShown))
        {
            if (!settings.TipsAreOn) return;   // the step was refused: nothing changed
            ForgetWhatWasShown();
            _changed.Raise(listener => listener());
        }
        ActivityTrail.Note(ActivityTrail.Event.TipsShownAgain, TipTrail.ShownAgain);
    }

    private void ForgetWhatWasShown()
    {
        lock (_gate)
        {
            AppSettings settings = _settings();
            settings.TipsKept = settings.TipsKept with { Seen = [], Used = [], LastShownAtUtc = null, CountingBeganAtUtc = _utcNow() };
            settings.Save();
            _showing = null;
            _window = null;
        }
    }

    /// <summary>The switch changed, from wherever: off takes away what is showing.</summary>
    private void FollowTheSwitch()
    {
        lock (_gate)
        {
            if (!_settings().TipsAreOn)
            {
                _showing = null;
                _window = null;
            }
        }
        _changed.Raise(listener => listener());
    }

    /// <summary>Whole hours from <paramref name="lastShown"/> to now; null when no tip has been shown.</summary>
    private int? HoursSince(DateTime? lastShown) =>
        lastShown is { } moment ? (int)Math.Floor((_utcNow() - moment).TotalHours) : null;
}
