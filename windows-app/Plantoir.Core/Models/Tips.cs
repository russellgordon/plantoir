using Plantoir.Core.Scripting;

namespace Plantoir.Core.Models;

/// <summary>Who a tip is for (<c>tips.tipsRule</c>).</summary>
public enum TipAudience
{
    /// <summary>A teacher new to Plantoir.</summary>
    New,
    /// <summary>A teacher who used an earlier version.</summary>
    Earlier,
    /// <summary>Shown together with the first <see cref="Earlier"/> tip, never alone.</summary>
    WithTheFirst,
}

/// <summary>
/// One tip and its words, exactly the contract's. A tip with a button opens
/// either a page of Help (<see cref="ButtonOpensHelpPage"/>) or Settings, at
/// the pane that holds the switch (<see cref="ButtonOpensSettings"/>).
/// </summary>
public sealed record Tip(string Id, TipAudience Audience, string Title, string Text,
                         string? Button = null, string? ButtonOpensHelpPage = null, bool ButtonOpensSettings = false)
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
}

/// <summary>
/// The question about tips that nobody has answered yet (#851). Nothing here
/// is built either way. <c>TipsContractTests.WhatIsNotRuledIsStillMarkedOwed</c>
/// goes red when the contract stops saying so: that is the day to build the
/// answer and take the name away.
/// </summary>
public static class TipsOwed
{
    /// <summary>The tip whose feature nothing notices being used (<c>usedOwed</c>): whether a page an assistant marked as printable counts is not ruled.</summary>
    public const string TipWhoseUseIsNotNoticed = "printAPageAsAHandout";
}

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

    /// <summary>Every tip, in the contract's order: when several could show, the first does.</summary>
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
        new("tipsCanBeTurnedOff", TipAudience.WithTheFirst,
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

    /// <summary>The tips to show now, in order; empty for none (<c>tips.cases</c>).</summary>
    public static IReadOnlyList<Tip> ToShow(TipFacts facts)
    {
        if (!facts.TipsAreOn || facts.HeldForThisRun) return [];
        if (facts.HoursSinceLastTip is { } hours && hours < HoursBetweenTips) return [];
        if (FeatureRelease(facts.FirstRelease) is not { } first || FeatureRelease(facts.RunningRelease) is not { } running) return [];

        TipAudience audience;
        if (first == running) audience = TipAudience.New;
        // Only what is new retires, so only these look at the release.
        else if (first < running && running == FeatureRelease(Release)) audience = TipAudience.Earlier;
        else return [];

        Tip? tip = All.FirstOrDefault(one => one.Audience == audience && !facts.Seen.Contains(one.Id)
                                              && !facts.Used.Contains(one.Id) && facts.PlacesReady.Contains(one.Id));
        if (tip is null) return [];
        if (audience == TipAudience.New) return [tip];
        return [tip, .. All.Where(one => one.Audience == TipAudience.WithTheFirst && !facts.Seen.Contains(one.Id))];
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
    public static string Shown(IReadOnlyList<Tip> tips) =>
        "showed the tip " + string.Join(" and ", tips.Select(tip => $"“{tip.Title}”"));

    public static string Closed(Tip tip, bool withItsButton) =>
        $"closed the tip “{tip.Title}”" + (withItsButton && tip.Button is { } button ? $", with {button}" : "");

    public static string Turned(bool on) => "Settings ▸ tips turned " + (on ? "on" : "off");

    public const string ShownAgain = "Help ▸ Show Tips Again — tips are on, and none counts as seen";
}

/// <summary>
/// Tips as the app asks about them (#851): which are showing and in which
/// window, and what showing one, closing one, using a feature, the switch in
/// Settings and Help ▸ Show Tips Again do to what is kept
/// (<c>tips.actionCases</c>). Everything is kept in <see cref="AppSettings"/>,
/// so a run with a state folder of its own keeps its own. One for the process;
/// what it holds is read and changed under one lock.
/// </summary>
/// <remarks>
/// A tip COMES only when <see cref="ShowWhatIsDue"/> decides it, and STAYS until
/// it is closed, its place goes or tips are turned off. While one is showing in
/// any window no other comes, so whoever draws tips draws exactly what
/// <see cref="ShowingIn"/> answers and decides nothing.
/// </remarks>
public sealed class TipsModel
{
    private readonly object _gate = new();
    private readonly Func<AppSettings> _settings;
    private readonly string _runningRelease;
    private readonly bool _heldForThisRun;
    private readonly Func<DateTime> _utcNow;
    private readonly ListenersOnTheirThreads<Action> _changed = new();

    /// <summary>The tips on the screen now, in order; under <see cref="_gate"/>.</summary>
    private IReadOnlyList<Tip> _showing = [];

    /// <summary>The window they are in; under <see cref="_gate"/>.</summary>
    private object? _window;

    /// <param name="settings">Where tips are kept; the app gives the copy it runs on.</param>
    /// <param name="runningRelease">The version running now, "2.0.0".</param>
    /// <param name="heldForThisRun">Whether this run shows no tip (<see cref="TipRules.IsHeld"/>).</param>
    /// <param name="utcNow">The clock.</param>
    public TipsModel(Func<AppSettings> settings, string runningRelease, bool heldForThisRun, Func<DateTime> utcNow)
    {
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

    /// <summary>The tips showing in <paramref name="window"/>, in order; empty for none.</summary>
    public IReadOnlyList<Tip> ShowingIn(object window)
    {
        lock (_gate) return ReferenceEquals(_window, window) ? _showing : [];
    }

    /// <summary>
    /// The tips due now, given the ids of those whose place in
    /// <paramref name="window"/> is on screen and can be used, are showing there
    /// from now: seen, however they go away. Answers whether any came.
    /// </summary>
    public bool ShowWhatIsDue(object window, IReadOnlyCollection<string> placesReady)
    {
        IReadOnlyList<Tip> tips;
        lock (_gate)
        {
            if (_showing.Count > 0) return false;
            AppSettings settings = _settings();
            TipsKept kept = settings.TipsKept;
            if (kept.FirstRelease is not { } firstRelease) return false;
            tips = TipRules.ToShow(new TipFacts(settings.TipsAreOn, _heldForThisRun, firstRelease, _runningRelease,
                                                HoursSince(kept.LastShownAtUtc), kept.Seen, placesReady, kept.Used));
            if (tips.Count == 0) return false;
            _showing = tips;
            _window = window;
            settings.TipsKept = kept with
            {
                Seen = [.. kept.Seen.Union(tips.Select(tip => tip.Id))],
                LastShownAtUtc = _utcNow(),
            };
            settings.Save();
        }
        ActivityTrail.Note(ActivityTrail.Event.TipShown, TipTrail.Shown(tips));
        return true;
    }

    /// <summary>
    /// A tip went away: closed, or its place went. Nothing kept changes, since
    /// it was seen when it came. A tip that is not showing leaves no line.
    /// </summary>
    public void Close(Tip tip, bool withItsButton)
    {
        lock (_gate)
        {
            if (!_showing.Contains(tip)) return;
            _showing = _showing.Where(one => one != tip).ToList();
            if (_showing.Count == 0) _window = null;
        }
        ActivityTrail.Note(ActivityTrail.Event.TipClosed, TipTrail.Closed(tip, withItsButton));
        _changed.Raise(listener => listener());
    }

    /// <summary>A tip's feature was used (each tip's <c>usedWhen</c>), with tips on or off; kept once.</summary>
    public void Used(string id)
    {
        lock (_gate)
        {
            AppSettings settings = _settings();
            TipsKept kept = settings.TipsKept;
            if (kept.Used.Contains(id)) return;
            settings.TipsKept = kept with { Used = [.. kept.Used, id] };
            settings.Save();
        }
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
    /// when the last tip came are forgotten. The first release stays, so a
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
            settings.TipsKept = settings.TipsKept with { Seen = [], Used = [], LastShownAtUtc = null };
            settings.Save();
            _showing = [];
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
                _showing = [];
                _window = null;
            }
        }
        _changed.Raise(listener => listener());
    }

    /// <summary>Whole hours from <paramref name="lastShown"/> to now; null when no tip has been shown.</summary>
    private int? HoursSince(DateTime? lastShown) =>
        lastShown is { } moment ? (int)Math.Floor((_utcNow() - moment).TotalHours) : null;
}
