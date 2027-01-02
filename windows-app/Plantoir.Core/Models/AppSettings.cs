using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;

namespace Plantoir.Core.Models;

/// <summary>
/// One remembered window: its folder, frame, and sidebar state (row 99).
/// The three sidebar fields are optional so entries written before they
/// existed still load: a null ExpandedCourses restores all-expanded (the
/// Windows fallback), null Selection restores none.
/// </summary>
public sealed record RememberedWindow(string Path, double X, double Y, double Width, double Height,
                                      string? ExpandedCourses = null, bool ShowsArchived = false,
                                      string? Selection = null, bool ShowsBackups = false);

/// <summary>
/// Where an assistant window was last left — PLACEMENT only, no size, and
/// deliberately a different type from <see cref="RememberedWindow"/>: that
/// list is replayed at launch, and an assistant window restored at launch
/// would load a multi-gigabyte model unasked. Keeping the two apart is what
/// makes that refusal structural rather than a flag somebody could flip.
/// </summary>
public sealed record RememberedPlacement(double X, double Y);

/// <summary>
/// The app's own settings store (%LOCALAPPDATA%\Plantoir\settings.json).
/// Windows has no system window restoration, so the remembered-windows
/// list IS the restoration mechanism — recorded at quit while the windows
/// still exist, replayed at launch when the preference asks for it.
/// </summary>
public sealed class AppSettings
{
    private static readonly object s_currentGate = new();
    private static AppSettings? _current;

    /// <summary>
    /// The copy this process runs on. Read and set under a lock (#1096): two
    /// threads asking first at once would each load a copy of their own, and
    /// what one kept in its copy the other's next save would take away.
    /// </summary>
    public static AppSettings Current
    {
        get { lock (s_currentGate) return _current ??= Load(); }
        set { lock (s_currentGate) _current = value; }
    }

    public string? WorkspacePath { get; set; }

    /// <summary>The version the last launch was, so the first launch of a new one writes `app updated` (#337).</summary>
    public string? LastLaunchedVersion { get; set; }

    /// <summary>
    /// Whether tips may show (#851, <c>tips.settingsSwitch</c>): on until a
    /// teacher turns them off. An update never writes it. Changed only through
    /// <see cref="ChangeTipsAreOnAsync"/>, which <see cref="TipsModel"/> calls.
    /// </summary>
    public bool TipsAreOn { get; set; } = true;

    /// <summary>
    /// Raised after <see cref="TipsAreOn"/> changed, from wherever: Settings,
    /// Help ▸ Show Tips Again, an Undo or a Redo.
    /// </summary>
    public event Action? TipsAreOnChanged
    {
        add => _tipsAreOnChanged.Add(value);
        remove => _tipsAreOnChanged.Remove(value);
    }

    /// <summary>The listeners of <see cref="TipsAreOnChanged"/>, each heard on its own thread.</summary>
    private readonly ListenersOnTheirThreads<Action> _tipsAreOnChanged = new();

    /// <summary>
    /// Turns tips on or off as one Settings step (<c>undo.settingsSteps</c>,
    /// key <c>tipsAreOn</c>). <paramref name="whenMade"/> runs once the step is
    /// made, before anything hears of the change. Answers whether anything
    /// changed; a step refused changes nothing.
    /// </summary>
    internal Task<bool> ChangeTipsAreOnAsync(bool on, Action? whenMade = null)
    {
        return ChangeInOrderAsync(
            () => TipsAreOn == on
                ? null
                : new PlannedChange(nameof(TipsAreOn), new Undo.UndoJson.Bool(!on), new Undo.UndoJson.Bool(on)),
            () =>
            {
                TipsAreOn = on;
                whenMade?.Invoke();
                _tipsAreOnChanged.Raise(listener => listener());
            });
    }

    /// <summary>
    /// What tips keep beside the switch: the teacher's first release, the tips
    /// seen, the features used and when the last one was shown (#851). Plantoir's own note, so
    /// never a Settings step. Replaced whole, never changed in place.
    /// </summary>
    public TipsKept TipsKept { get; set; } = new();

    /// <summary>
    /// This launch runs as <paramref name="running"/>. The first launch of a
    /// version that has tips settles the teacher's first release from the
    /// version last launched, BEFORE that is written over
    /// (<c>tips.firstReleaseRule</c>), and counting use from the pages begins
    /// (<c>tips.subjectTips.usedInPages.countingBegan</c>). Saved only when something changed.
    /// Called at launch, before any window or <see cref="TipsModel"/>.
    /// </summary>
    public void NoteThisLaunch(string running)
    {
        string firstRelease = TipRules.FirstRelease(TipsKept.FirstRelease, LastLaunchedVersion, running);
        if (TipsKept.FirstRelease == firstRelease && TipsKept.CountingBeganAtUtc is not null && LastLaunchedVersion == running) return;
        TipsKept = TipsKept with { FirstRelease = firstRelease, CountingBeganAtUtc = TipsKept.CountingBeganAtUtc ?? DateTime.UtcNow };
        LastLaunchedVersion = running;
        Save();
    }

    /// <summary>The version the teacher chose Skip This Version for (#337).</summary>
    public string? SkippedUpdateVersion { get; set; }

    /// <summary>When the daily update check last ran, UTC (#337: the wall clock, not process time).</summary>
    public DateTime? LastUpdateCheckUtc { get; set; }

    /// <summary>
    /// The teacher's Cloudflare account, asked for once and remembered for
    /// every course. It belongs here rather than in a course's settings for
    /// the same reason the token lives in Credential Manager: it identifies
    /// the teacher, not the course. It is an identifier, not a secret.
    /// </summary>
    public string CloudflareAccountId { get; set; } = "";

    /// <summary>
    /// When the saved Cloudflare token ends, exactly as Cloudflare wrote it at
    /// the last check that read it; empty for a token with no end date, and
    /// before any check (<c>deployTokens.endDate.marker</c>, #921). Not a
    /// choice of the teacher's, so it is never a Settings step
    /// (<c>undo.settingsSteps.offTheList</c>). Written by
    /// <see cref="DeployTokenEndReport"/> only.
    /// </summary>
    public string CloudflareTokenEndsOn { get; set; } = "";

    /// <summary>
    /// When <see cref="CloudflareTokenEndsOn"/> was read, in UTC; null before
    /// any check. A deploy that ran by itself is heard of only when its section
    /// is opened, so its record may be older than a token added since.
    /// </summary>
    public DateTime? CloudflareTokenEndReadAt { get; set; }

    /// <summary>The same as <see cref="CloudflareTokenEndsOn"/>, for the saved GitHub token (#1275).</summary>
    public string GitHubTokenEndsOn { get; set; } = "";

    /// <summary>When <see cref="GitHubTokenEndsOn"/> was read, in UTC; null before any check.</summary>
    public DateTime? GitHubTokenEndReadAt { get; set; }

    /// <summary>
    /// <c>refused</c> or <c>cannotUseAccount</c> when the saved Cloudflare
    /// token is known not to work, otherwise empty
    /// (<c>deployTokens.deployGreyed.remembered</c>, ruling 209). Never the
    /// token, and never a Settings step. Written by <see cref="KeptTokenStates"/> only.
    /// </summary>
    public string CloudflareTokenNotWorking { get; set; } = "";

    /// <summary><see cref="CloudflareTokenNotWorking"/> for the Netlify token.</summary>
    public string NetlifyTokenNotWorking { get; set; } = "";

    /// <summary><see cref="CloudflareTokenNotWorking"/> for the GitHub token (#669).</summary>
    public string GitHubTokenNotWorking { get; set; } = "";

    /// <summary>
    /// Raised after the Account ID in memory changes (typed in File ▸ Settings ▸
    /// Deploying, or set by an Undo or a Redo), on the thread that changed it,
    /// so every read-only display (a course's Deploying section, the new-course
    /// wizard) shows it — and re-validates — at once (#491). Static because the
    /// ID is app-wide; a subscriber unsubscribes when its view unloads.
    /// </summary>
    public static event Action? CloudflareAccountIdChanged
    {
        add => s_cloudflareAccountIdChanged.Add(value);
        remove => s_cloudflareAccountIdChanged.Remove(value);
    }

    /// <summary>The listeners of <see cref="CloudflareAccountIdChanged"/>, each heard on its own thread (#949 E4).</summary>
    private static readonly ListenersOnTheirThreads<Action> s_cloudflareAccountIdChanged = new();

    /// <summary>
    /// Raised after the STORED Account ID changes, by a commit, an Undo or a
    /// Redo; never for one only typed. What was known of the Cloudflare token
    /// and the old account is over then (ruling 209).
    /// </summary>
    public static event Action? CloudflareAccountIdStored
    {
        add => s_cloudflareAccountIdStored.Add(value);
        remove => s_cloudflareAccountIdStored.Remove(value);
    }

    /// <summary>The listeners of <see cref="CloudflareAccountIdStored"/>, each heard on its own thread (#949 E4).</summary>
    private static readonly ListenersOnTheirThreads<Action> s_cloudflareAccountIdStored = new();

    /// <summary>What one commit of the Account ID changed in the store: the ID at the last commit, and the ID stored now.</summary>
    public sealed record AccountIdChange(string Before, string After);

    /// <summary>
    /// The stored ID while one typed is not yet committed; null when the ID in
    /// memory is the stored one (#899 Win-33).
    /// </summary>
    private string? _accountIdAtLastCommit;

    /// <summary>
    /// File ▸ Settings ▸ Deploying, as the teacher types (#899 Win-33, the
    /// mac's U4d-7b): the ID is changed in memory only and announced, so a
    /// wizard waiting on it enables Create the moment it is valid. Nothing is
    /// stored and no step is made until <see cref="CommitCloudflareAccountIdAsync"/>.
    /// <c>CloudflareAccountInSettingsTests</c> holds every write in the app to
    /// <c>DeployingSettingsPane</c>.
    /// </summary>
    public void TypeCloudflareAccountId(string id)
    {
        if (CloudflareAccountId == id) return;
        _accountIdAtLastCommit ??= CloudflareAccountId;
        CloudflareAccountId = id;
        s_cloudflareAccountIdChanged.Raise(listener => listener());
    }

    /// <summary>
    /// The Account ID's commit (Return, leaving the box, the Settings window
    /// leaving the pane or closing): ONE Settings step from the ID at the last
    /// commit to the ID typed, and what it changed, for the trail line. Null
    /// when nothing changed since the last commit (no step, no line), and when
    /// the step is refused: then the box keeps what was typed, the store is
    /// unchanged, and the next commit tries again.
    /// </summary>
    public async Task<AccountIdChange?> CommitCloudflareAccountIdAsync()
    {
        AccountIdChange? committed = null;
        bool made = await ChangeInOrderAsync(
            () =>
            {
                if (_accountIdAtLastCommit is not { } before) return null;
                string after = CloudflareAccountId;
                if (before == after)
                {
                    _accountIdAtLastCommit = null;
                    return null;
                }
                committed = new AccountIdChange(before, after);
                return new PlannedChange(nameof(CloudflareAccountId), new Undo.UndoJson.Text(before), new Undo.UndoJson.Text(after));
            },
            () => _accountIdAtLastCommit = null);
        if (!made || committed is null) return null;
        s_cloudflareAccountIdStored.Raise(listener => listener());
        return committed;
    }

    /// <summary>
    /// Raised when an Undo or a Redo wrote the stored Account ID under this
    /// copy, so an open box shows it. Not raised for any other member, so
    /// another choice's Undo never wipes an ID being typed.
    /// </summary>
    public event Action? AccountIdFollowedTheStore
    {
        add => _accountIdFollowedTheStore.Add(value);
        remove => _accountIdFollowedTheStore.Remove(value);
    }

    /// <summary>The listeners of <see cref="AccountIdFollowedTheStore"/>, each heard on its own thread (#949 E4).</summary>
    private readonly ListenersOnTheirThreads<Action> _accountIdFollowedTheStore = new();

    /// <summary>
    /// Where a teacher's press of Preview opens the site (#514; the mac's
    /// <c>previewOpensAt</c>): the contract's raw value, <c>frontPage</c> or
    /// <c>lastViewed</c>. Kept RAW, so a value this build does not know reads
    /// as the front page (<see cref="PreviewStartPage.Read"/>) without being
    /// lost from the file. Changed only through <see cref="ChangePreviewOpensAtAsync"/>.
    /// </summary>
    public string PreviewOpensAt { get; set; } = "frontPage";

    /// <summary>Raised after <see cref="ChangePreviewOpensAtAsync"/> stores a new choice. Static, as the setting is app-wide; a subscriber unsubscribes when it goes.</summary>
    public static event Action? PreviewOpensAtChanged
    {
        add => s_previewOpensAtChanged.Add(value);
        remove => s_previewOpensAtChanged.Remove(value);
    }

    /// <summary>The listeners of <see cref="PreviewOpensAtChanged"/>, each heard on its own thread (#949 E4).</summary>
    private static readonly ListenersOnTheirThreads<Action> s_previewOpensAtChanged = new();

    /// <summary>
    /// How much space one working folder's backups may use (#1063,
    /// <c>backups.spaceLimit</c>), as stored (<see cref="Models.BackupSpaceLimit.Reading"/>).
    /// It takes effect at the next backup Plantoir saves on its own. Changed
    /// only through <see cref="ChangeBackupSpaceLimitAsync"/>.
    /// </summary>
    public string BackupSpaceLimit { get; set; } = Models.BackupSpaceLimit.OneGigabyte.Stored;

    /// <summary>
    /// Whether the one alert about that limit was answered: until then nothing
    /// is removed for space (ruling 181). Plantoir's own note, so never a step
    /// on the Undo list (the contract's <c>backupSpaceLimitTold</c>).
    /// </summary>
    public bool BackupSpaceLimitTold { get; set; } = false;

    /// <summary>Raised after a new limit is stored, by the pane or by Undo. Static, as the setting is app-wide; a subscriber unsubscribes when it goes.</summary>
    public static event Action? BackupSpaceLimitChanged
    {
        add => s_backupSpaceLimitChanged.Add(value);
        remove => s_backupSpaceLimitChanged.Remove(value);
    }

    private static readonly ListenersOnTheirThreads<Action> s_backupSpaceLimitChanged = new();

    /// <summary>File ▸ Settings ▸ Backups' change: one Undo step, announced; nothing when unchanged. Answers whether it changed.</summary>
    public Task<bool> ChangeBackupSpaceLimitAsync(BackupSpaceLimit choice)
    {
        return ChangeInOrderAsync(
            () => BackupSpaceLimit == choice.Stored
                ? null
                : new PlannedChange(nameof(BackupSpaceLimit), new Undo.UndoJson.Text(BackupSpaceLimit), new Undo.UndoJson.Text(choice.Stored)),
            () =>
            {
                BackupSpaceLimit = choice.Stored;
                s_backupSpaceLimitChanged.Raise(listener => listener());
            });
    }

    /// <summary>File ▸ Settings ▸ Preview's change: one Undo step (Win-32), announced, so every window's titles follow; nothing when unchanged. Answers whether it changed.</summary>
    public Task<bool> ChangePreviewOpensAtAsync(PreviewStartPage.Setting choice)
    {
        string stored = PreviewStartPage.Stored(choice);
        return ChangeInOrderAsync(
            () => PreviewOpensAt == stored
                ? null
                : new PlannedChange(nameof(PreviewOpensAt), new Undo.UndoJson.Text(PreviewOpensAt), new Undo.UndoJson.Text(stored)),
            () =>
            {
                PreviewOpensAt = stored;
                s_previewOpensAtChanged.Raise(listener => listener());
            });
    }

    /// <summary>
    /// The teacher's one answer about Obsidian's add-ons for diagrams and
    /// graphs (#581; the mac's <c>obsidianFigureAddOns</c> preference):
    /// <c>notAsked</c>, <c>yes</c> or <c>no</c>, app-wide. Kept RAW, so a
    /// value this build does not know reads as notAsked
    /// (<see cref="ObsidianFigureAddOnsAnswers.Reading"/>). Changed by the
    /// offer's answer and by File ▸ Settings ▸ Obsidian's toggle
    /// (<see cref="ChangeObsidianFigureAddOnsAsync"/>).
    /// </summary>
    public string ObsidianFigureAddOns { get; set; } = "notAsked";

    /// <summary>The answer, read as the contract reads it. Changed only through <see cref="AnswerObsidianFigureAddOnsAsync"/>.</summary>
    [JsonIgnore]
    public ObsidianFigureAddOnsAnswer ObsidianFigureAddOnsAnswer => ObsidianFigureAddOnsAnswers.Reading(ObsidianFigureAddOns);

    /// <summary>
    /// Stores the answer as one Settings step, through the one path: the
    /// offer's answers (Add Them, Not Now with Don't ask again) and Settings'
    /// toggle alike (#899 Win-33). Answers whether anything changed.
    /// </summary>
    public Task<bool> AnswerObsidianFigureAddOnsAsync(ObsidianFigureAddOnsAnswer answer)
    {
        string stored = ObsidianFigureAddOnsAnswers.Stored(answer);
        return ChangeInOrderAsync(
            () =>
            {
                // The switch wins over an answer a press still holds (the mac's #1075).
                DropTheHeldFigureAddOnsAnswer();
                return ObsidianFigureAddOns == stored
                    ? null
                    : new PlannedChange(nameof(ObsidianFigureAddOns), new Undo.UndoJson.Text(ObsidianFigureAddOns), new Undo.UndoJson.Text(stored));
            },
            () => ObsidianFigureAddOns = stored);
    }

    // ---- The answer held through a press of Add Them (#949 E9, the mac's holdTheFigureAddOnsChoice) ----

    /// <summary>
    /// The answer one press of Add Them holds, from the press to its end
    /// (#949 E9; the mac's <c>HeldChoice</c> with its <c>HeldChoiceClaim</c>,
    /// #1075). The pass that adds the add-ons takes it once for its own
    /// step (<see cref="TakeForTheStep"/>); a teacher's change in Settings
    /// first drops it (<see cref="Drop"/>); whichever comes first wins, under
    /// one lock. With neither, the end of the press makes it a Settings step
    /// of its own (<see cref="ReleaseAsync"/>).
    /// </summary>
    public sealed class FigureAddOnsHold
    {
        /// <summary>A hold with nothing to carry: the answer was already stored.</summary>
        public static readonly FigureAddOnsHold Nothing = new(null, "", "");

        private readonly object _lock = new();
        private bool _taken;
        private bool _carried;
        private bool _dropped;
        private bool _released;

        internal FigureAddOnsHold(AppSettings? settings, string before, string after)
        {
            Settings = settings;
            Before = before;
            After = after;
        }

        /// <summary>The settings the answer was held in; null for <see cref="Nothing"/>.</summary>
        internal AppSettings? Settings { get; }

        /// <summary>The answer as stored before the press, and the press's.</summary>
        internal string Before { get; }
        internal string After { get; }

        private bool HoldsAChange => Settings is not null && Before != After;

        /// <summary>Whether the file must still be written with <see cref="Before"/>: neither carried nor dropped.</summary>
        internal bool IsWaiting
        {
            get { lock (_lock) return HoldsAChange && !_carried && !_dropped; }
        }

        /// <summary>The pass's step takes the answer, once; false when there is nothing to carry, or Settings dropped it, or another pass took it.</summary>
        internal bool TakeForTheStep()
        {
            lock (_lock)
            {
                if (!HoldsAChange || _taken || _dropped || _released) return false;
                _taken = true;
                return true;
            }
        }

        /// <summary>The step that took it was made: the answer is stored, and the step carries it.</summary>
        internal void StepMade()
        {
            lock (_lock) _carried = true;
        }

        /// <summary>The step that took it was refused: the answer is held again, for the end of the press.</summary>
        internal void StepRefused()
        {
            lock (_lock) _taken = false;
        }

        /// <summary>A teacher's change in Settings: true when it dropped the answer (no step had taken it).</summary>
        internal bool Drop()
        {
            lock (_lock)
            {
                if (!HoldsAChange || _taken || _carried || _dropped || _released) return false;
                _dropped = true;
                return true;
            }
        }

        /// <summary>The end of the press, once: true when no step carries the answer and Settings did not drop it.</summary>
        private bool EndsWithNoStep()
        {
            lock (_lock)
            {
                if (_released) return false;
                _released = true;
                return HoldsAChange && !_carried && !_dropped && !_taken;
            }
        }

        /// <summary>
        /// Lets the hold go at every end of the press. With no pass step to
        /// carry it, the answer becomes one <c>changeSetting</c> step of its
        /// own, from the answer before the press; refused, the copy goes back.
        /// </summary>
        public async Task ReleaseAsync()
        {
            if (Settings is not { } settings) return;
            try
            {
                if (!EndsWithNoStep()) return;
                bool made = await settings.ChangeInOrderAsync(
                    () => new PlannedChange(nameof(ObsidianFigureAddOns), new Undo.UndoJson.Text(Before), new Undo.UndoJson.Text(After)),
                    () => { });
                if (!made && settings.ObsidianFigureAddOns == After) settings.ObsidianFigureAddOns = Before;
            }
            finally
            {
                settings.LetGo(this);
            }
        }
    }

    /// <summary>The answer a press holds now, if any; read by <see cref="SpelledAsStored"/>.</summary>
    private FigureAddOnsHold? _figureAddOnsHeld;

    /// <summary>Whether a press holds the answer now.</summary>
    [JsonIgnore]
    internal bool HoldsAFigureAddOnsAnswer => _figureAddOnsHeld is not null;

    /// <summary>
    /// Holds the press's answer: shown at once (Settings' toggle reads this
    /// copy), stored only by the pass's step or the press's end
    /// (<see cref="FigureAddOnsHold.ReleaseAsync"/>). An answer already
    /// stored holds nothing, so a second press carries only its own answer.
    /// </summary>
    public FigureAddOnsHold HoldFigureAddOnsAnswer(ObsidianFigureAddOnsAnswer answer)
    {
        string stored = ObsidianFigureAddOnsAnswers.Stored(answer);
        // Nothing to carry; tied to these settings, so a test's pass uses their list.
        if (ObsidianFigureAddOns == stored) return new FigureAddOnsHold(this, stored, stored);
        var hold = new FigureAddOnsHold(this, ObsidianFigureAddOns, stored);
        _figureAddOnsHeld = hold;
        ObsidianFigureAddOns = stored;
        return hold;
    }

    private void LetGo(FigureAddOnsHold hold)
    {
        if (ReferenceEquals(_figureAddOnsHeld, hold)) _figureAddOnsHeld = null;
    }

    /// <summary>The mac's #1075: a teacher's change in Settings while the answer is held drops it, and the copy reads as stored again.</summary>
    private void DropTheHeldFigureAddOnsAnswer()
    {
        if (_figureAddOnsHeld is not { } held || !held.Drop()) return;
        ObsidianFigureAddOns = held.Before;
        _figureAddOnsHeld = null;
    }

    /// <summary>
    /// File ▸ Settings ▸ Obsidian's toggle (<c>answer.toggle</c>): on stores
    /// yes, off stores no. One Undo step (Win-32); nothing when unchanged. Turning it
    /// off adds nothing new and removes nothing already added. Returns whether
    /// anything changed, so the pane writes one trail line per change.
    /// </summary>
    public Task<bool> ChangeObsidianFigureAddOnsAsync(bool on)
    {
        var answer = on ? Plantoir.Core.Models.ObsidianFigureAddOnsAnswer.Yes : Plantoir.Core.Models.ObsidianFigureAddOnsAnswer.No;
        return AnswerObsidianFigureAddOnsAsync(answer);
    }

    /// <summary>
    /// Whether stopping a running deploy asks "Stop the deploy?" first (#1009,
    /// the mac's <c>asksBeforeStoppingADeploy</c>, #988). On by default;
    /// turned off by the question's Don't ask again ticked with Stop Deploy,
    /// and on or off in File ▸ Settings ▸ Deploying ▸ Stopping. Changed only
    /// through <see cref="ChangeAsksBeforeStoppingAsync"/>.
    /// </summary>
    public bool AsksBeforeStoppingADeploy { get; set; } = true;

    /// <summary>
    /// Whether stopping a running share of unit plans asks "Stop this share?"
    /// first: its own setting, apart from the deploy's, so silencing one
    /// question never silences the other (the mac's
    /// <c>asksBeforeStoppingAShareOfUnitPlans</c>). Windows has no share yet
    /// (#824); the setting is kept so the answer travels with the question.
    /// </summary>
    public bool AsksBeforeStoppingAShare { get; set; } = true;

    /// <summary>Whether this question is asked before its task stops.</summary>
    public bool AsksBeforeStopping(StopQuestion question) =>
        question == StopQuestion.Deploy ? AsksBeforeStoppingADeploy : AsksBeforeStoppingAShare;

    /// <summary>
    /// Turns one stop question on or off as one Undo step (Win-32). Returns whether
    /// anything changed, so the caller writes one trail line per change and
    /// none for a setting left as it was (<c>stopQuestions.trail.rule</c>).
    /// </summary>
    public Task<bool> ChangeAsksBeforeStoppingAsync(StopQuestion question, bool asked)
    {
        string member = question == StopQuestion.Deploy ? nameof(AsksBeforeStoppingADeploy) : nameof(AsksBeforeStoppingAShare);
        return ChangeInOrderAsync(
            () => AsksBeforeStopping(question) == asked
                ? null
                : new PlannedChange(member, new Undo.UndoJson.Bool(!asked), new Undo.UndoJson.Bool(asked)),
            () =>
            {
                if (question == StopQuestion.Deploy) AsksBeforeStoppingADeploy = asked;
                else AsksBeforeStoppingAShare = asked;
                _stopQuestionSettingChanged.Raise(listener => listener(question));
            });
    }

    /// <summary>
    /// Raised after one stop question is turned on or off, from wherever:
    /// an open File ▸ Settings ▸ Deploying shows the change at once when the
    /// question's own Don't ask again turns it off (#1009's review).
    /// </summary>
    public event Action<StopQuestion>? StopQuestionSettingChanged
    {
        add => _stopQuestionSettingChanged.Add(value);
        remove => _stopQuestionSettingChanged.Remove(value);
    }

    /// <summary>The listeners of <see cref="StopQuestionSettingChanged"/>, each heard on its own thread (#949 E4).</summary>
    private readonly ListenersOnTheirThreads<Action<StopQuestion>> _stopQuestionSettingChanged = new();

    /// <summary>
    /// Which section File ▸ Settings… opened on last ("general", "assistant", "preview", "deploying"),
    /// so it opens there again — the mac remembers its pane the same way
    /// (<c>SettingsPane.storageKey</c>). Open Settings… beside the Account ID
    /// always asks for Deploying.
    /// </summary>
    public string? LastSettingsSection { get; set; }

    public List<RememberedWindow> RememberedWindows { get; set; } = new();

    /// <summary>
    /// File ▸ Open Recent (#488, <c>shared-rules.json</c> → <c>openRecent</c>):
    /// the working folders OPENED, newest first, at most
    /// <see cref="Models.RecentWorkingFolders.Cap"/>. Null until the list is
    /// first read: <see cref="RecentFolders"/> then seeds it from the last
    /// working folder and the remembered windows, so the menu is not empty on
    /// the first launch after the update. Not pruned on load: a folder that has
    /// gone stays listed, and choosing it says why it could not be opened.
    /// </summary>
    public List<string>? RecentWorkingFolders { get; set; }

    /// <summary>The Open Recent list, seeded (in memory) the first time it is read.</summary>
    [JsonIgnore]
    public List<string> RecentFolders
    {
        get
        {
            RecentWorkingFolders ??= Models.RecentWorkingFolders
                .Seed(WorkspacePath, RememberedWindows.Select(window => window.Path)).ToList();
            return RecentWorkingFolders;
        }
    }

    /// <summary>
    /// Where each SECTION's assistant window was last left, keyed by
    /// <see cref="AssistWindowKey"/>. Per section because a teacher genuinely
    /// puts section 1's assistant on a second monitor and section 2's beside
    /// the preview (mac row 164). Never replayed at launch — see
    /// <see cref="RememberedPlacement"/>. Pruned on load with the same rule
    /// as <see cref="RememberedWindows"/>: an entry whose working folder no
    /// longer exists is dropped, so the list cannot grow forever.
    /// </summary>
    public Dictionary<string, RememberedPlacement> AssistWindowPlacements { get; set; } = new();

    /// <summary>
    /// The port each deployed folder was last shown at in the web browser, by the
    /// folder's canonical path (#889, the mac's #850 <c>deployedFolderPorts</c>):
    /// the same address each time, so what the site keeps per address is still
    /// there. Read and written through <see cref="SettingsDeployedFolderPorts"/>.
    /// </summary>
    public Dictionary<string, int> DeployedFolderPorts { get; set; } = new();

    /// <summary>The key for one section's assistant window. The folder comes first so pruning can read it back.</summary>
    public static string AssistWindowKey(string folderPath, string courseCode, int section) =>
        $"{folderPath}|{courseCode}|{section}";

    /// <summary>The working folder an <see cref="AssistWindowKey"/> was made for.</summary>
    public static string FolderOfAssistWindowKey(string key)
    {
        int last = key.LastIndexOf('|');
        int secondLast = last > 0 ? key.LastIndexOf('|', last - 1) : -1;
        return secondLast > 0 ? key[..secondLast] : key;
    }

    /// <summary>Drops the placements whose working folder is gone. Called on load.</summary>
    public void PruneAssistWindowPlacements(Func<string, bool> folderExists)
    {
        var gone = AssistWindowPlacements.Keys
            .Where(key => !folderExists(FolderOfAssistWindowKey(key)))
            .ToList();
        foreach (string key in gone) AssistWindowPlacements.Remove(key);
    }
    /// <summary>No OS-level setting exists here, so it is an app preference — default restore.</summary>
    public bool RestoreWindowsOnLaunch { get; set; } = true;

    /// <summary>
    /// Which assistant the teacher has chosen: "automatic", "smaller", or "larger".
    /// </summary>
    public string AssistantModelChoice { get; set; } = Plantoir.Core.Assist.AssistModelChoice.Automatic;

    /// <summary>
    /// Whether the assistant asks for confirmation before changing anything.
    /// </summary>
    public bool AssistantAsksBeforeChanging { get; set; } = true;

    /// <summary>File ▸ Settings ▸ Assistant's choice of assistant. Answers whether it changed.</summary>
    public Task<bool> ChangeAssistantModelChoiceAsync(string choice)
    {
        return ChangeInOrderAsync(
            () => AssistantModelChoice == choice
                ? null
                : new PlannedChange(nameof(AssistantModelChoice), new Undo.UndoJson.Text(AssistantModelChoice), new Undo.UndoJson.Text(choice)),
            () => AssistantModelChoice = choice);
    }

    /// <summary>File ▸ Settings ▸ Assistant's "ask before changing" switch. Answers whether it changed.</summary>
    public Task<bool> ChangeAssistantAsksBeforeChangingAsync(bool asks)
    {
        return ChangeInOrderAsync(
            () => AssistantAsksBeforeChanging == asks
                ? null
                : new PlannedChange(nameof(AssistantAsksBeforeChanging), new Undo.UndoJson.Bool(AssistantAsksBeforeChanging), new Undo.UndoJson.Bool(asks)),
            () => AssistantAsksBeforeChanging = asks);
    }

    // ---- Settings steps (#899 Win-32) ----------------------------------------------

    /// <summary>The action every Settings step is recorded as (<c>undo.settingsSteps</c>).</summary>
    internal const string ChangeSettingActionKey = "changeSetting";

    /// <summary>
    /// The contract's keys (<c>undo.settingsSteps.steps</c>, the mac's names)
    /// and the member each is stored under in <c>settings.json</c>, which is
    /// what an <c>external</c> op's <c>preference:</c> target names on Windows
    /// (<see cref="Undo.UndoAppSettingsPlaces"/>).
    /// </summary>
    internal static readonly IReadOnlyDictionary<string, string> SettingsStepMembers = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["previewOpensAt"] = nameof(PreviewOpensAt),
        ["backupSpaceLimit"] = nameof(BackupSpaceLimit),
        ["obsidianFigureAddOns"] = nameof(ObsidianFigureAddOns),
        ["assistantModelChoice"] = nameof(AssistantModelChoice),
        ["assistantAsksBeforeChanging"] = nameof(AssistantAsksBeforeChanging),
        ["asksBeforeStoppingADeploy"] = nameof(AsksBeforeStoppingADeploy),
        ["asksBeforeStoppingAShareOfUnitPlans"] = nameof(AsksBeforeStoppingAShare),
        ["cloudflareAccountID"] = nameof(CloudflareAccountId),
        ["tipsAreOn"] = nameof(TipsAreOn),
    };

    /// <summary>
    /// The working folder a Settings step joins (Round 24): the app gives the
    /// folder of the frontmost main window with a folder open
    /// (<see cref="FolderInFront"/>); null with none open, a step with no
    /// working folder (Win-31).
    /// </summary>
    [JsonIgnore]
    public Func<string?> FrontmostWorkingFolder { get; set; } = () => null;

    /// <summary>A test's list for the Settings steps; this process's by default.</summary>
    [JsonIgnore]
    internal Undo.UndoForThisProcess? StepList { get; set; }

    /// <summary>A test's door over <see cref="StepList"/>, one per step; the list's own by default.</summary>
    [JsonIgnore]
    internal Func<Undo.UndoDoor>? StepDoor { get; set; }

    /// <summary>
    /// The one writer of the Settings choices' members (#899 Win-32, the mac's
    /// U4d-7b): ONE step, action <c>changeSetting</c> made by the sheet, of one
    /// <c>external</c> op <c>preference:&lt;member&gt;</c> from the value this
    /// copy holds (it follows its store) to the new one. The step joins the
    /// working folder of the frontmost main window, or has none with no folder
    /// window open (Win-31's step). The step's own set writes the member into
    /// the file and into the copy the app runs on; the caller then shows it.
    /// A step refused (the list held, a disk that will not take it) changes
    /// nothing: false, and the caller leaves its control on the stored value.
    /// The door writes the list's own trail line for a list that failed.
    /// </summary>
    private bool ChangeAsAStep(PlannedChange change, string? folder)
    {
        string member = change.Member;
        Undo.UndoJson before = change.Before;
        Undo.UndoJson after = change.After;
        var maker = new Undo.UndoStepMaker("sheet", ChangeSettingActionKey);
        Undo.UndoDoor? door = StepDoor?.Invoke();
        Undo.UndoActionStep step = folder is null
            ? Undo.UndoActionStep.WithNoWorkingFolder(maker, StepList, door)
            : Undo.UndoActionStep.WithNoCourse(maker, folder, StepList, door);
        step.SetExternal("preference:" + member, before, after);
        // The step's own set is this change, not one under this copy: its
        // notice is given once, by the caller, to this copy's listeners.
        t_makingAStep = true;
        try
        {
            step.Make();
            return true;
        }
        catch (IOException)
        {
            return false;
        }
        finally
        {
            t_makingAStep = false;
        }
    }

    // ---- Changes in hand (#949 E1d, the mac's u7-11) ---------------------------------

    /// <summary>One Settings change as planned when its turn comes: the member, the value this copy holds, the new one.</summary>
    private sealed record PlannedChange(string Member, Undo.UndoJson Before, Undo.UndoJson After);

    /// <summary>Guards <see cref="_lastChangeInHand"/>.</summary>
    private readonly object _changesInHandLock = new();

    /// <summary>The newest change begun; it ends after every change begun before it.</summary>
    private Task _lastChangeInHand = Task.CompletedTask;

    /// <summary>
    /// Ends when every Settings change begun so far has been made or refused:
    /// what leaving Settings and quitting wait for, as they wait for a step.
    /// </summary>
    public Task WhenTheChangesInHandEnd()
    {
        lock (_changesInHandLock) return _lastChangeInHand;
    }

    /// <summary>Whether a Settings change has begun and is not yet made or refused.</summary>
    [JsonIgnore]
    public bool AChangeIsInHand
    {
        get
        {
            lock (_changesInHandLock) return !_lastChangeInHand.IsCompleted;
        }
    }

    /// <summary>
    /// Every Settings change goes through here, in the order begun. Its turn
    /// comes when the change begun before it has ended; then
    /// <paramref name="plan"/> (on the caller's thread) reads this copy and
    /// gives the change, or null when the choice is already stored. The step
    /// is made OFF the caller's thread, so the interface never waits on the
    /// list's lock (the mac's u7-11); then <paramref name="whenMade"/> shows
    /// it, back on the caller's thread. Answers false when nothing changed or
    /// the step was refused: the caller puts its control back, as before.
    /// </summary>
    private async Task<bool> ChangeInOrderAsync(Func<PlannedChange?> plan, Action whenMade)
    {
        var mine = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task before;
        lock (_changesInHandLock)
        {
            before = _lastChangeInHand;
            _lastChangeInHand = mine.Task;
        }
        try
        {
            await before;
            PlannedChange? change = plan();
            if (change is null) return false;
            // Read where the caller is: the app's answer looks at its windows.
            string? folder = FrontmostWorkingFolder();
            bool made = await MakeOffTheCallersThread(change, folder);
            if (!made) return false;
            whenMade();
            return true;
        }
        finally
        {
            mine.SetResult();
        }
    }

    /// <summary>
    /// The step, made on a thread of its own (it may wait up to the list's
    /// live wait for the lock, so never on one of the pool's threads).
    /// </summary>
    private Task<bool> MakeOffTheCallersThread(PlannedChange change, string? folder)
    {
        return Task.Factory.StartNew(() => ChangeAsAStep(change, folder), CancellationToken.None,
                                     TaskCreationOptions.LongRunning, TaskScheduler.Default);
    }

    /// <summary>True while this thread makes a Settings step (<see cref="FollowTheStore"/> then gives no notice).</summary>
    [ThreadStatic]
    private static bool t_makingAStep;

    /// <summary>
    /// The store changed one of these members under this copy (an Undo or a
    /// Redo set it): give the change notice an open display follows, as a
    /// choice made here gives it. Makes no step.
    /// </summary>
    internal void FollowTheStore(string member)
    {
        if (t_makingAStep) return;
        if (member == nameof(PreviewOpensAt)) s_previewOpensAtChanged.Raise(listener => listener());
        else if (member == nameof(TipsAreOn)) _tipsAreOnChanged.Raise(listener => listener());
        else if (member == nameof(BackupSpaceLimit)) s_backupSpaceLimitChanged.Raise(listener => listener());
        else if (member == nameof(AsksBeforeStoppingADeploy)) _stopQuestionSettingChanged.Raise(listener => listener(StopQuestion.Deploy));
        else if (member == nameof(AsksBeforeStoppingAShare)) _stopQuestionSettingChanged.Raise(listener => listener(StopQuestion.Share));
        else if (member == nameof(CloudflareAccountId))
        {
            // The stored ID changed: what is typed and not committed gives way to it.
            _accountIdAtLastCommit = null;
            s_cloudflareAccountIdStored.Raise(listener => listener());
            s_cloudflareAccountIdChanged.Raise(listener => listener());
            _accountIdFollowedTheStore.Raise(listener => listener());
        }
    }

    /// <summary>
    /// The folder of the window most recently in front among those with a
    /// folder open (the topmost in z-order with a folder; with Settings in
    /// front, the window behind it), or null when none has one.
    /// </summary>
    public static string? FolderInFront(IReadOnlyList<(string? Folder, long InFrontAt)> windows)
    {
        string? folder = null;
        long newest = long.MinValue;
        foreach ((string? candidate, long inFrontAt) in windows)
        {
            if (candidate is null) continue;
            if (folder is null || inFrontAt > newest)
            {
                folder = candidate;
                newest = inFrontAt;
            }
        }
        return folder;
    }

    /// <summary>
    /// How many plans the teacher has accepted app-wide across all sessions.
    /// </summary>
    public int PlansAcceptedCount { get; set; } = 0;

    /// <summary>
    /// Whether the confirmation switch discovery has been mentioned to the teacher.
    /// </summary>
    public bool ConfirmationMentioned { get; set; } = false;

    /// <summary>
    /// Which prompt shelf groups are open in the local AI assistant window (pipe-separated).
    /// </summary>
    public string AssistPromptShelfOpenGroups { get; set; } = "";

    /// <summary>
    /// Stored prompt history per section, keyed by $"AssistPromptHistory-{course.Code}-{section}".
    /// </summary>
    public Dictionary<string, string> AssistPromptHistories { get; set; } = new();

    /// <summary>
    /// Working folders the teacher has already been told are kept in sync by a
    /// cloud service, and said to carry on with anyway.
    ///
    /// <para>Keyed by RESOLVED path, so the same folder reached by a different
    /// spelling is the same folder. Going ahead is remembered for that folder
    /// and neither the choice nor the notice is shown for it again: a folder
    /// that opens on every launch must not interrupt every launch, and the
    /// teacher already answered.</para>
    ///
    /// <para>A list rather than a single flag because a teacher can have
    /// several working folders, and answering for one says nothing about
    /// another.</para>
    /// </summary>
    public List<string> AcceptedSyncedFolders { get; set; } = new();

    /// <summary>
    /// Whether this folder's sync has already been explained and accepted.
    /// Case-insensitive, because Windows paths are.
    /// </summary>
    public bool HasAcceptedSyncFor(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        string resolved = ResolvedForComparison(path!);
        foreach (string accepted in AcceptedSyncedFolders)
            if (ResolvedForComparison(accepted).Equals(resolved, StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }

    /// <summary>Remember that this folder's sync was explained and accepted.</summary>
    public void RememberAcceptedSyncFor(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        if (HasAcceptedSyncFor(path)) return;
        AcceptedSyncedFolders.Add(path!);
    }

    private static string ResolvedForComparison(string path)
    {
        try { return Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar); }
        catch { return path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar); }
    }

    /// <summary>
    /// One settings FILE, when a caller wants to name it directly.
    ///
    /// <para><b>This is NOT how a run is isolated.</b> <c>--state-dir</c>
    /// moves the whole <see cref="AppDataRoot"/>, and settings follow it
    /// through <see cref="DefaultPath"/> along with everything else Plantoir
    /// keeps on this PC. Redirecting only the settings file was the first
    /// attempt and it was the wrong shape: it left a UI test consuming the
    /// teacher's real scheduled-deploy sentinels on launch. Reach for
    /// <c>AppDataRoot.RedirectTo</c>, not for this.</para>
    ///
    /// <para>What remains here is the narrow case of a unit test that wants
    /// one named file and nothing else moved.</para>
    /// </summary>
    public static string? PathOverride { get; set; }

    public static string DefaultPath => PathOverride ?? AppDataRoot.Combine("settings.json");

    /// <summary>
    /// The settings file was there and another program would not let it be read,
    /// so this copy holds every setting's default. <see cref="Save"/> then
    /// leaves the file alone: written whole, it would lose every choice the
    /// teacher had made (#1037).
    /// </summary>
    private bool _couldNotBeRead;

    public static AppSettings Load(string? path = null)
    {
        try
        {
            string file = path ?? DefaultPath;
            HeldFiles.FileBytes read = HeldFiles.ReadBytes(file);
            if (read.Outcome == HeldFiles.ReadOutcome.CouldNotReadNow) return new AppSettings { _couldNotBeRead = true };
            if (read.Outcome == HeldFiles.ReadOutcome.Read &&
                JsonConvert.DeserializeObject<AppSettings>(HeldFiles.TextOf(read.Data!)) is { } settings)
            {
                // A remembered working folder that cannot be reached is KEPT
                // (#320, the mac's #311): the window shows the picker with one
                // sentence naming it and why (LastWorkingFolder), and it stays
                // remembered until another folder is chosen or reopened.
                // Forgetting it here was the silent prune that landed a teacher
                // on the picker with nothing said — after a USB drive was
                // simply not plugged in yet.
                settings.RememberedWindows.RemoveAll(w => !Directory.Exists(w.Path));
                settings.PruneAssistWindowPlacements(Directory.Exists);
                return settings;
            }
        }
        catch { }
        return new AppSettings();
    }

    /// <summary>
    /// This copy as the file holds it: an Account ID typed and not committed,
    /// and an add-ons answer a press still holds (#949 E9), are not stored by
    /// another member's save, so only their own step changes them.
    /// </summary>
    private string SpelledAsStored()
    {
        string typed = CloudflareAccountId;
        string shown = ObsidianFigureAddOns;
        if (_accountIdAtLastCommit is { } storedId) CloudflareAccountId = storedId;
        if (_figureAddOnsHeld is { IsWaiting: true } held) ObsidianFigureAddOns = held.Before;
        try
        {
            return JsonConvert.SerializeObject(this, Formatting.Indented);
        }
        finally
        {
            CloudflareAccountId = typed;
            ObsidianFigureAddOns = shown;
        }
    }

    /// <summary>
    /// Written whole beside the file, then renamed over it, so another
    /// Plantoir or an assistant's program never reads half of it; asked again
    /// while the file is held (<see cref="HeldFiles"/>).
    /// </summary>
    public void Save(string? path = null)
    {
        if (_couldNotBeRead) return;
        try
        {
            string file = path ?? DefaultPath;
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            AgentGuidance.WriteAtomically(file, SpelledAsStored());
        }
        catch { }
    }
}
