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
                         string? Button = null, string? ButtonOpensHelpPage = null, bool ButtonOpensSettings = false);

/// <summary>What the decision looks at (<c>tips.facts</c>).</summary>
public sealed record TipFacts(bool TipsAreOn, bool HeldForThisRun, string FirstRelease, string RunningRelease,
                              int? HoursSinceLastTip, IReadOnlyCollection<string> Seen,
                              IReadOnlyCollection<string> PlacesReady);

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

    /// <summary>When a tip was last shown, UTC; null when none has been.</summary>
    public DateTime? LastShownAtUtc { get; init; }
}

/// <summary>
/// The questions about tips that nobody has answered yet (#851), each named by
/// where the contract marks it owed. Nothing here is built either way.
/// <c>TipsContractTests.WhatIsNotRuledIsStillMarkedOwed</c> goes red when the
/// contract stops saying so: that is the day to build the answer and take the
/// name away.
/// </summary>
public static class TipsOwed
{
    /// <summary>Whether a teacher who has already used a feature still gets its tip. Belongs in <see cref="TipRules.ToShow"/>.</summary>
    public const string FeatureAlreadyUsed = "owed";

    /// <summary>The switch's words, its pane, and what turning it on again in Settings does. Belongs beside <see cref="TipsModel.TurnedOffInSettings"/>.</summary>
    public const string TheSwitchInSettings = "settingsSwitch.owed";

    /// <summary>The tip with no place on Windows yet: whoever draws tips never says its place is ready.</summary>
    public const string TipWithNoPlaceOnWindows = "printAPageAsAHandout";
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

        Tip? tip = All.FirstOrDefault(one => one.Audience == audience && !facts.Seen.Contains(one.Id) && facts.PlacesReady.Contains(one.Id));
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

/// <summary>The four lines tips leave on the activity trail, spelled as <c>activityTrail.mustRecord</c> spells them.</summary>
public static class TipTrail
{
    public static string Shown(IReadOnlyList<Tip> tips) =>
        "showed the tip " + string.Join(" and ", tips.Select(tip => $"“{tip.Title}”"));

    public static string Closed(Tip tip, bool withItsButton) =>
        $"closed the tip “{tip.Title}”" + (withItsButton && tip.Button is { } button ? $", with {button}" : "");

    /// <summary>The "on" half of this line waits for <see cref="TipsOwed.TheSwitchInSettings"/>.</summary>
    public const string TurnedOff = "Settings ▸ tips turned off";

    public const string ShownAgain = "Help ▸ Show Tips Again — tips are on, and none counts as seen";
}

/// <summary>
/// Tips as the app asks about them (#851): which show now, and what showing
/// one, closing one, turning tips off and Help ▸ Show Tips Again do to what is
/// kept (<c>tips.actionCases</c>). Everything is kept in
/// <see cref="AppSettings"/>, so a run with a state folder of its own keeps its
/// own. One for the process; what it keeps is read and changed under one lock.
/// </summary>
/// <remarks>
/// Whoever draws a tip asks <see cref="ToShow"/>, puts what it answers on the
/// screen and says so with <see cref="Shown"/>, in one turn of the window's
/// thread, so that two windows never show a tip each.
/// </remarks>
public sealed class TipsModel
{
    private readonly object _gate = new();
    private readonly Func<AppSettings> _settings;
    private readonly string _runningRelease;
    private readonly bool _heldForThisRun;
    private readonly Func<DateTime> _utcNow;

    /// <param name="settings">Where tips are kept; the app gives the copy it runs on.</param>
    /// <param name="runningRelease">The version running now, "2.0.0".</param>
    /// <param name="heldForThisRun">True for a run made by a test or for pictures that did not ask for tips (<c>tips.facts.heldForThisRun</c>).</param>
    /// <param name="utcNow">The clock.</param>
    public TipsModel(Func<AppSettings> settings, string runningRelease, bool heldForThisRun, Func<DateTime> utcNow)
    {
        _settings = settings;
        _runningRelease = runningRelease;
        _heldForThisRun = heldForThisRun;
        _utcNow = utcNow;
    }

    /// <summary>The tips to show now, given the ids of those whose place is on screen and can be used; empty for none.</summary>
    public IReadOnlyList<Tip> ToShow(IReadOnlyCollection<string> placesReady)
    {
        lock (_gate)
        {
            AppSettings settings = _settings();
            TipsKept kept = settings.TipsKept;
            if (kept.FirstRelease is not { } firstRelease) return [];
            return TipRules.ToShow(new TipFacts(settings.TipsAreOn, _heldForThisRun, firstRelease, _runningRelease,
                                                HoursSince(kept.LastShownAtUtc), kept.Seen, placesReady));
        }
    }

    /// <summary>These tips are on the screen: they count as seen from now, however they go away.</summary>
    public void Shown(IReadOnlyList<Tip> tips)
    {
        if (tips.Count == 0) return;
        lock (_gate)
        {
            AppSettings settings = _settings();
            TipsKept kept = settings.TipsKept;
            settings.TipsKept = kept with
            {
                Seen = [.. kept.Seen.Union(tips.Select(tip => tip.Id))],
                LastShownAtUtc = _utcNow(),
            };
            settings.Save();
        }
        ActivityTrail.Note(ActivityTrail.Event.TipShown, TipTrail.Shown(tips));
    }

    /// <summary>A tip went away. Nothing kept changes: it was seen when it was shown.</summary>
    public void Closed(Tip tip, bool withItsButton)
    {
        ActivityTrail.Note(ActivityTrail.Event.TipClosed, TipTrail.Closed(tip, withItsButton));
    }

    /// <summary>
    /// The switch in Settings was turned off. What was seen is kept. There is
    /// no such method for on: <see cref="TipsOwed.TheSwitchInSettings"/>.
    /// </summary>
    public void TurnedOffInSettings()
    {
        lock (_gate)
        {
            AppSettings settings = _settings();
            if (!settings.TipsAreOn) return;
            settings.TipsAreOn = false;
            settings.Save();
        }
        ActivityTrail.Note(ActivityTrail.Event.TipsTurnedOffOrOn, TipTrail.TurnedOff);
    }

    /// <summary>
    /// Help ▸ Show Tips Again: tips are on, none counts as seen and none was
    /// shown today. The first release stays, so a teacher who used an earlier
    /// version is not taken for a new one.
    /// </summary>
    public void ShowTipsAgain()
    {
        lock (_gate)
        {
            AppSettings settings = _settings();
            settings.TipsAreOn = true;
            settings.TipsKept = settings.TipsKept with { Seen = [], LastShownAtUtc = null };
            settings.Save();
        }
        ActivityTrail.Note(ActivityTrail.Event.TipsShownAgain, TipTrail.ShownAgain);
    }

    /// <summary>Whole hours from <paramref name="lastShown"/> to now; null when no tip has been shown.</summary>
    private int? HoursSince(DateTime? lastShown) =>
        lastShown is { } moment ? (int)Math.Floor((_utcNow() - moment).TotalHours) : null;
}
