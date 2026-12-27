using Plantoir.Core.Assist;
using Plantoir.Core.Scripting;

namespace Plantoir.Core.Models;

/// <summary>What the start of a refresh's own build came to.</summary>
/// <param name="Began">A build began, so its end will be reported.</param>
/// <param name="Refusal">When none began and the preview's own rule refused it, the sentence the refusal says.</param>
public sealed record CoverageStart(bool Began, string? Refusal = null);

/// <summary>
/// Every section's Coverage tab as this app last read it (#811, the mac's
/// <c>SectionCoverage</c>): the map's record, whether the course has a
/// curriculum, whether pages or the settings it is made from changed since the
/// map was made, and where a press of Make the Map (Again) stands. Kept here
/// and not in the view, because the view is made again at every selection. No
/// window and no web view.
/// </summary>
/// <remarks>
/// <para><b>Read at the moments the record can have changed</b>
/// (<c>coverageTab.tab.readingTheRecord</c>): the tab appearing, a
/// <c>PLANTOIR_PROBLEMS:</c> line in any run (the map is written before it), a
/// run of the section starting or ending, the window coming to the front, and
/// the course's settings being saved. No timer and no folder watch.</para>
///
/// <para><b>The record on the caller's thread, the walks on a worker.</b>
/// <see cref="ReloadAsync"/> reads the two small files and settles the press
/// before it returns its task, so two readings cannot land in the wrong order;
/// whether the course has a curriculum and whether a page changed walk the
/// course folder on a worker, and only the latest walk lands.</para>
///
/// <para><b>Keyed by <see cref="SectionKey"/></b>, as the Problems store is.
/// Every access goes through one lock, and an entry is never changed in place:
/// what <see cref="EntryOf(SectionKey)"/> hands out stays as it was.</para>
/// </remarks>
public sealed class SectionCoverage
{
    /// <summary>One section's tab, as it is now.</summary>
    public sealed record Entry
    {
        internal static readonly Entry Blank = new();

        /// <summary>The record as last read; null before the first reading.</summary>
        public CoverageTab.Reading? Reading { get; init; }
        /// <summary>The course has a curriculum folder holding an expectation page.</summary>
        public bool HasCurriculum { get; init; }
        public CoverageChange Changed { get; init; } = CoverageChange.None;
        /// <summary>Another program is building the course.</summary>
        public bool Elsewhere { get; init; }
        public CoverageRefresh Refresh { get; init; } = CoverageRefresh.None;
        /// <summary>The press stopped a preview that was showing, which its build starts again.</summary>
        public bool RestartsThePreview { get; init; }
        /// <summary>What the last click on a code could not open, shown above the map until the next reading.</summary>
        public string? ClickLine { get; init; }

        /// <summary>"The preview did not appear", kept from a page that went away while Coverage showed.</summary>
        internal string? HeldLateAlert { get; init; }
        /// <summary>The build id of the map there was at the press: only another build's id is the map made again.</summary>
        internal string? RefreshFrom { get; init; }
        /// <summary>The press this refresh is: its start and its end count only while it is still this one.</summary>
        internal Guid? RefreshToken { get; init; }
        /// <summary>The page that pressed: another window's page leaving, or stopping its own preview, settles nothing of this press's.</summary>
        internal Guid? RefreshOwner { get; init; }
        /// <summary>The press's build has been let start (or somebody else's is making the map): until then a run that ends is an OLD one, and a page that leaves stops the press.</summary>
        internal bool RefreshLaunched { get; init; }
        /// <summary>The build id the last walk for changes was for.</summary>
        internal string? WalkedFor { get; init; }

        /// <summary>Whether the section's bar has Coverage in it, with the rest of <see cref="SectionTabBar.Shown"/>.</summary>
        public bool RecordHasMaps => Reading?.HasMaps ?? false;
    }

    /// <summary>The app's one store. A test makes its own.</summary>
    public static SectionCoverage Shared { get; } = new();

    private readonly object _gate = new();
    private readonly Dictionary<SectionKey, Entry> _entries = new();
    /// <summary>Which walk is the current one, per section; numbers are never used twice.</summary>
    private readonly Dictionary<SectionKey, long> _walks = new();
    private long _lastWalk;
    private readonly ListenersOnTheirThreads<Action<SectionKey>> _changed = new();

    /// <summary>A section's entry moved. Each listener hears it on its own thread.</summary>
    public event Action<SectionKey>? Changed
    {
        add => _changed.Add(value);
        remove => _changed.Remove(value);
    }

    /// <summary>
    /// Whether another program is building this section, or the whole course:
    /// a build or a deploy, never a preview only being served (#868).
    /// </summary>
    internal Func<string, string, int, bool> AnotherProgramIsBuilding { get; init; } =
        (folder, courseCode, section) => WorkLease.WhatAnOutsideChangeMeets(folder, courseCode, section) == WorkLease.OutsideMeeting.ABuild;

    /// <summary>The walk for changes; a test puts a slow one in its place.</summary>
    internal Func<CoverageTab.Reading, string, CoverageChange> AskWhatChanged { get; init; } = ChangedSince;

    // ---- What the window asks ---------------------------------------------

    public Entry EntryOf(SectionKey key)
    {
        lock (_gate) return _entries.TryGetValue(key, out var found) ? found : Entry.Blank;
    }

    public Entry EntryOf(string? folder, string courseCode, int section) =>
        EntryOf(SectionKey.For(folder, courseCode, section));

    /// <summary>What a click on a code could not open, in words above the map (<c>pageGone</c>, <c>pageOutside</c>).</summary>
    public void NoteClickLine(string? line, SectionKey key) =>
        Change(key, entry => (entry with { ClickLine = line }, null));

    /// <summary>Keeps an alert that waited on the Coverage tab (<c>alertsWait</c>) for the section's next page.</summary>
    public void HoldALateAlert(string sentence, SectionKey key) =>
        Change(key, entry => (entry with { HeldLateAlert = sentence }, null));

    /// <summary>The alert kept for this section, handed out once.</summary>
    public string? TakeTheHeldLateAlert(SectionKey key)
    {
        string? held = null;
        Change(key, entry =>
        {
            held = entry.HeldLateAlert;
            return (entry with { HeldLateAlert = null }, null);
        });
        return held;
    }

    /// <summary>Whether another program began or ended building the section, or the whole course, since the section's last reading.</summary>
    public bool AnotherProgramBeganOrEnded(string folder, string courseCode, int section) =>
        AnotherProgramIsBuilding(folder, courseCode, section) != EntryOf(folder, courseCode, section).Elsewhere;

    // ---- Reading -----------------------------------------------------------

    /// <summary>
    /// Reads the section's record again and settles a press by it, before the
    /// task is returned; then, on a worker, whether the course has a curriculum
    /// and whether its pages changed since the map's build started.
    /// </summary>
    /// <param name="afterAMarker">
    /// A run of the section has just printed its problems line, so its map step
    /// has run: a press still waiting has its map now, or its build made none.
    /// </param>
    public async Task ReloadAsync(string folder, Course course, int section, bool afterAMarker = false)
    {
        var key = SectionKey.For(folder, course.Code, section);
        var reading = Read(folder, course.Code, section);
        bool elsewhere = AnotherProgramIsBuilding(folder, course.Code, section);
        long walk = 0;
        Change(key, entry =>
        {
            walk = ++_lastWalk;
            _walks[key] = walk;
            return Settle(WithReading(entry, reading) with { Elsewhere = elsewhere, ClickLine = null }, afterAMarker);
        });

        // The settings are read here: the worker gets copies.
        string courseFolder = course.DirectoryPath;
        var declared = course.Configuration.CurriculumFolders;
        var shared = course.Configuration.SharedFolders.ToList();
        var (hasCurriculum, changed) = await Task.Run(
            () => (HasACurriculum(courseFolder, declared, shared), WhatChanged(reading, courseFolder)));
        Change(key, entry =>
        {
            if (!_walks.TryGetValue(key, out long latest) || latest != walk) return (entry, null);
            entry = entry with { HasCurriculum = hasCurriculum };
            // A run that ended meanwhile may have put another map in place: this walk was for the earlier one.
            if (entry.Reading?.Record?.BuildId != reading.Record?.BuildId) return (entry, null);
            return (entry with { Changed = changed, WalkedFor = reading.Record?.BuildId }, null);
        });
    }

    private static CoverageTab.Reading Read(string folder, string courseCode, int section)
    {
        string root;
        // Where the builds go could not be worked out: there is no record to read.
        try { root = SectionProblems.BuildsRootFor(folder); }
        catch { return new CoverageTab.Reading(CoverageTab.RecordKind.NoRecord, null, null, ""); }
        return CoverageTab.Read(CoverageTab.FolderFor(root, courseCode, section),
                                CoverageTab.SectionBuildId(root, courseCode, section));
    }

    /// <summary>A new reading says nothing about change until a walk has been made for ITS map.</summary>
    private static Entry WithReading(Entry entry, CoverageTab.Reading reading) => entry with
    {
        Reading = reading,
        Changed = reading.Record?.BuildId == entry.WalkedFor ? entry.Changed : CoverageChange.NotKnownYet,
    };

    /// <summary>The build's own rule for a map: a curriculum folder that HOLDS an expectation page.</summary>
    private static bool HasACurriculum(string courseFolder, IReadOnlyList<string> declared, IReadOnlyList<string> shared)
    {
        var (withPages, letterFirst) = CurriculumFolderRule.FoldersWithPages(courseFolder, shared);
        return CurriculumFolderRule.Resolve(declared, shared, withPages, letterFirst).Mapped.Count > 0;
    }

    /// <summary>The walk's answer; one that failed cannot tell whether pages changed, and the tab says so.</summary>
    private CoverageChange WhatChanged(CoverageTab.Reading reading, string courseFolder)
    {
        try { return AskWhatChanged(reading, courseFolder); }
        catch (Exception) { return CoverageChange.Unknown; }
    }

    /// <summary>
    /// The one walk for changes (<see cref="BuildFreshness.ChangedSince"/>),
    /// asked of the MAP's own start, with the names its build found at the top
    /// of the course; and, only when it finds no page changed, whether a setting
    /// the map is made from has (<c>settingsTheMapIsMadeFrom</c>): one line at
    /// most, the one about pages first (ruling 269.6).
    /// </summary>
    internal static CoverageChange ChangedSince(CoverageTab.Reading reading, string courseFolder)
    {
        if (reading.State == CoverageTab.MapState.None) return CoverageChange.None;
        if (reading.Record?.StartedAtUtc is not { } started) return CoverageChange.Unknown;
        CoverageChange aboutPages = BuildFreshness.ChangedSince(courseFolder, started, DateTime.UtcNow, reading.Record.TopNames,
                                                                reading.Record.WrittenByTheBuild) switch
        {
            BuildFreshness.ReasonClock => CoverageChange.Clock,
            BuildFreshness.ReasonPages => CoverageChange.Pages,
            _ => CoverageChange.None,
        };
        if (aboutPages != CoverageChange.None) return aboutPages;
        return reading.Record.MadeWith?.HasChanged(courseFolder) == true ? CoverageChange.Settings : CoverageChange.None;
    }

    // ---- Make the Map (Again), from the press to its end ---------------------

    /// <summary>
    /// One press (<c>coverageTab.tab.sequenceRule</c>): recorded at once; a
    /// preview still running stopped and waited for; then the build started,
    /// only if the press still holds. A press while another is under way does nothing.
    /// </summary>
    /// <param name="owner">The page that pressed, as <see cref="PreviewAgainPresses"/> names one.</param>
    /// <param name="previewIsRunning">A preview is up in this window, and starts again with the build.</param>
    /// <param name="aBuildIsRunning">
    /// Asked after the stop: a preview somebody started meanwhile is a build
    /// that makes the map, so the press waits for it and starts none of its own.
    /// </param>
    /// <param name="waitForTheOldRun">Ends when the old run's own end has been reported, which may be after its stop: an event, never a delay.</param>
    /// <param name="start">
    /// Starts the section's ordinary preview, and says whether a build began. It
    /// shows no refusal: it hands it back, and the tab says it. What it is
    /// given is asked ONCE, straight before the launch and with no wait
    /// between: false when the page left or the app is quitting meanwhile, and
    /// then nothing may be launched.
    /// </param>
    public async Task MakeAgainAsync(string folder, Course course, int section, Guid owner, bool previewIsRunning,
                                     Func<bool> aBuildIsRunning, Func<Task> stop, Func<Task> waitForTheOldRun,
                                     Func<Func<bool>, Task<CoverageStart>> start)
    {
        var key = SectionKey.For(folder, course.Code, section);
        if (Begin(key, owner, previewIsRunning) is not { } token) return;
        try
        {
            if (previewIsRunning)
            {
                await stop();
                await waitForTheOldRun();
            }
            if (!MayStart(key, token)) return;
            if (aBuildIsRunning())
            {
                MayLaunch(key, token);
                return;
            }
            var started = await start(() => MayLaunch(key, token));
            if (started.Began) MayLaunch(key, token);
            else EndWithNoBuild(key, token, started.Refusal);
        }
        catch
        {
            // Whatever failed, the tab is not left saying the map is being made.
            EndWithNoBuild(key, token, refusal: null);
            throw;
        }
    }

    /// <summary>The press, recorded with its token; null, and nothing recorded, while another is under way.</summary>
    private Guid? Begin(SectionKey key, Guid owner, bool restartsThePreview)
    {
        Guid? token = null;
        Change(key, entry =>
        {
            if (entry.Refresh.IsUnderWay) return (entry, null);
            token = Guid.NewGuid();
            return (entry with
            {
                Refresh = CoverageRefresh.Starting,
                RefreshFrom = entry.Reading?.Record?.BuildId,
                RefreshToken = token,
                RefreshOwner = owner,
                RefreshLaunched = false,
                RestartsThePreview = restartsThePreview,
                ClickLine = null,
            }, "asked");
        });
        return token;
    }

    /// <summary>The old preview has stopped: the press waits for its map from here, unless it was abandoned.</summary>
    private bool MayStart(SectionKey key, Guid token)
    {
        bool may = false;
        Change(key, entry =>
        {
            if (entry.Refresh.At != CoverageRefresh.Step.Starting || entry.RefreshToken != token) return (entry, null);
            may = true;
            return (entry with { Refresh = CoverageRefresh.Pending, RefreshFrom = entry.Reading?.Record?.BuildId }, null);
        });
        return may;
    }

    /// <summary>The press still holds, and from here its build counts as started.</summary>
    private bool MayLaunch(SectionKey key, Guid token)
    {
        bool may = false;
        Change(key, entry =>
        {
            may = entry.Refresh.At == CoverageRefresh.Step.Pending && entry.RefreshToken == token;
            return (may ? entry with { RefreshLaunched = true } : entry, null);
        });
        return may;
    }

    private void EndWithNoBuild(SectionKey key, Guid token, string? refusal) => Change(key, entry =>
    {
        if (!entry.Refresh.IsUnderWay || entry.RefreshToken != token) return (entry, null);
        return refusal is null
            ? (entry with { Refresh = CoverageRefresh.DidNotFinish }, "didNotFinish")
            : (entry with { Refresh = CoverageRefresh.RefusedBecause(refusal) }, "refused");
    });

    /// <summary>
    /// A window's own preview run ended, was stopped, or its page is going
    /// away: that page's press, if its build had started, is settled from what
    /// is on the disk now.
    /// </summary>
    public void NoteOwnRunEnded(string folder, string courseCode, int section, Guid owner)
    {
        var key = SectionKey.For(folder, courseCode, section);
        if (!IsWaitingForItsMap(EntryOf(key), owner)) return;
        var reading = Read(folder, courseCode, section);
        Change(key, entry => IsWaitingForItsMap(entry, owner)
            ? Settle(WithReading(entry, reading), itsBuildIsPastTheMap: true)
            : (entry, null));
    }

    private static bool IsWaitingForItsMap(Entry entry, Guid owner) =>
        entry.Refresh.At == CoverageRefresh.Step.Pending && entry.RefreshLaunched && entry.RefreshOwner == owner;

    /// <summary>The section's page went away: its own press, if its build has not been let start, starts nothing.</summary>
    public void AbandonRefresh(string folder, string courseCode, int section, Guid owner) =>
        Change(SectionKey.For(folder, courseCode, section),
               entry => entry.RefreshOwner == owner ? Abandoned(entry) : (entry, null));

    /// <summary>The quit went ahead: no press starts anything.</summary>
    public void AbandonEveryRefresh()
    {
        List<SectionKey> keys;
        lock (_gate) keys = _entries.Keys.ToList();
        foreach (var key in keys) Change(key, Abandoned);
    }

    private static (Entry Entry, string? Said) Abandoned(Entry entry) =>
        entry.Refresh.At == CoverageRefresh.Step.Starting || (entry.Refresh.At == CoverageRefresh.Step.Pending && !entry.RefreshLaunched)
            ? (entry with { Refresh = CoverageRefresh.DidNotFinish }, "leftBeforeItsBuild")
            : (entry, null);

    /// <summary>
    /// What a reading does to a press. This build's map, with another id than
    /// at the press, is the map made again; a build past its map step that made
    /// none did not finish. A press still <c>Starting</c> is left alone: only
    /// its own start, or its abandon, moves it on.
    /// </summary>
    private static (Entry Entry, string? Said) Settle(Entry entry, bool itsBuildIsPastTheMap)
    {
        if (entry.Refresh.At is CoverageRefresh.Step.None or CoverageRefresh.Step.Starting) return (entry, null);
        bool isPending = entry.Refresh.At == CoverageRefresh.Step.Pending;
        bool madeAgain = entry.Reading is { Kind: CoverageTab.RecordKind.ThisBuild } reading
                         && reading.Record?.BuildId != entry.RefreshFrom;
        if (madeAgain)
            // After an older "could not", a later build's map ends it without a word.
            return (entry with { Refresh = CoverageRefresh.None }, isPending ? "madeAgain" : null);
        if (isPending && entry.RefreshLaunched && itsBuildIsPastTheMap)
            return (entry with { Refresh = CoverageRefresh.DidNotFinish }, "didNotFinish");
        return (entry, null);
    }

    // ---- The one way an entry changes ----------------------------------------

    /// <summary>
    /// Replaces a section's entry under the lock, then, outside it, writes the
    /// trail line <paramref name="change"/> answered (a key of
    /// <see cref="CoverageTabTrail.ByKey"/>) and tells the listeners if anything moved.
    /// </summary>
    private void Change(SectionKey key, Func<Entry, (Entry Entry, string? Said)> change)
    {
        bool moved;
        string? said;
        lock (_gate)
        {
            var before = _entries.TryGetValue(key, out var found) ? found : Entry.Blank;
            (var after, said) = change(before);
            moved = after != before;
            if (moved) _entries[key] = after;
        }
        if (said is not null)
            ActivityTrail.Note(ActivityTrail.Event.AskedToMakeTheCoverageMapAgain, CoverageTabTrail.ByKey[said], key.Course, key.Section);
        if (moved) _changed.Raise(listener => listener(key));
    }
}
