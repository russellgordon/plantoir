using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;
using Plantoir.Services;

namespace Plantoir.ViewModels;

// SidebarSelection now lives in Plantoir.Core.Models (WorkingFolderSelection.cs),
// beside the rule that clears it — Plantoir.Tests cannot reference this
// assembly, so nothing here can be gated by a test. See #162.

/// <summary>
/// One window's state: its working folder, discovered courses, archived
/// items, and selection. Every window is fully independent — this is
/// per-window, never a singleton.
/// </summary>
public sealed class WorkspaceViewModel : INotifyPropertyChanged, IWindowShowingAnUndo
{
    public event PropertyChangedEventHandler? PropertyChanged;

    private static readonly List<WorkspaceViewModel> _windowModels = new();

    /// <summary>
    /// After a write of one course's settings: every OTHER window's copy of
    /// that course (the same file) with nothing unwritten reads it again
    /// (#272 / mac #265, <c>savingSettings.rule</c>), off the window's thread,
    /// and its page shows it. Every window that lists the course is then told
    /// its settings were saved, the one that wrote them too.
    /// </summary>
    /// <param name="written">The copy that wrote them; null when none did, and every copy is another.</param>
    public static async Task OtherCopiesReread(string configPath, CourseConfiguration? written)
    {
        foreach (var model in _windowModels.ToList())
        {
            foreach (var course in model.Courses.ToList())
            {
                if (!string.Equals(Path.GetFullPath(course.ConfigFilePath), Path.GetFullPath(configPath),
                                   StringComparison.OrdinalIgnoreCase)) continue;
                if (!ReferenceEquals(course.Configuration, written)
                    && await course.Configuration.RereadIfNothingUnsavedAsync(course.ConfigFilePath)) model.SettingsReadAgain?.Invoke(course);
                model.SettingsSaved?.Invoke(course);
            }
        }
    }

    /// <summary>This window's copy of a course read its settings again after another window wrote them.</summary>
    public event Action<Course>? SettingsReadAgain;

    /// <summary>
    /// A course this window lists had its settings saved, by any window, this
    /// one too: a change made just before Course Settings was left is written
    /// after another page has come up here.
    /// </summary>
    public event Action<Course>? SettingsSaved;

    private static string? _mostRecentKeyFolderPath;
    public static bool IsTerminating { get; set; }

    public AppSettings Settings { get; }

    /// <summary>
    /// The folder this window is pointed at, what it has selected, and the
    /// sidebar memory that survives a folder change — all in Core, so the
    /// rule about what a folder change lets go of can be tested.
    /// </summary>
    private readonly WindowFolderState _state = new();

    public string? WorkspacePath => _state.FolderPath;

    public WorkspaceState? State { get; private set; }

    /// <summary>
    /// What the readings' settles of unfinished restores said and the window
    /// has not shown yet (#873-4b, #873-9c): kept until the alert shows it, a
    /// later reading adding to it, never clearing it. Its
    /// <see cref="UnfinishedRestoreAlert.SomethingToSay"/> is the raise the
    /// window hears; the mac says it in the backup alert's slot.
    /// </summary>
    public UnfinishedRestoreAlert UnfinishedRestores { get; } = new();

    /// <summary>What <see cref="UnfinishedRestores"/> keeps, in order (#873-4b).</summary>
    public IReadOnlyList<string> UnfinishedRestoresSaid => UnfinishedRestores.Said;

    /// <summary>
    /// What the alert at the next reading says (#873 R1w): <see cref="UnfinishedRestoresSaid"/>
    /// joined by <see cref="RestoreSettle.AlertText"/>, ending once with the likely
    /// cause when this computer's settles said something; empty when nothing is kept.
    /// </summary>
    public string UnfinishedRestoresAlertText => UnfinishedRestores.Text;

    /// <summary>The staging folders whose <c>unfinishedOnAnotherComputer</c> this window has said (the mac's <c>restoresElsewhereAlreadyTold</c>).</summary>
    private readonly HashSet<string> _restoresElsewhereAlreadyTold = new(StringComparer.Ordinal);
    public string? WorkspaceProblem { get; private set; }
    public List<Course> Courses { get; private set; } = new();
    public List<ArchivedItem> ArchivedItems { get; private set; } = new();
    public List<BackupItem> BackupItems
    {
        get => _backupItems;
        private set
        {
            _backupItems = value;
            BackupsRead?.Invoke();
        }
    }

    private List<BackupItem> _backupItems = new();

    /// <summary>A window has read its backups again: Settings ▸ Backups counts and greys by them (#1063). Raised on the thread that read them.</summary>
    public static event Action? BackupsRead;

    /// <summary>
    /// What the course with <paramref name="code"/> calls its class pages, for
    /// a backup's sentence that names the Classes menu as that course's menu
    /// bar titles it (Meetings in a club, #990).
    /// </summary>
    public ClassNoun ClassNounOf(string code) => SubjectMenuLayout.NounOfCourse(code, Courses, CourseNameCatalogs.Shared);

    public SidebarSelection? Selection
    {
        get => _state.Selection;
        set
        {
            SidebarSelection? left = _state.Selection;
            _state.Selection = value;
            // Going to a section, and leaving one, are when its finished deploy
            // stops being news (#1089).
            if (!Equals(left, value))
            {
                NoteTheSectionSeen(left);
                NoteTheSectionSeen(value);
            }
            Notify(); Notify(nameof(SelectedCourse)); Notify(nameof(SelectedArchivedItem));
        }
    }

    /// <summary>A teacher has gone to this row, or left it: a section's last deploy is seen (<see cref="SectionVisits"/>). Any other row is nothing.</summary>
    private void NoteTheSectionSeen(SidebarSelection? row)
    {
        if (row is not SidebarSelection.SectionItem(var code, var section) || _state.FolderPath is not { } folder) return;
        if (Courses.FirstOrDefault(course => course.Code == code) is { } shown)
            SectionVisits.Shared.NoteSeen(folder, shown.Code, shown.DirectoryPath, section);
    }

    /// <summary>The bands over the window's content (#1002): <see cref="WindowFolderState.TurnedOffDeployBanners"/>.</summary>
    public IReadOnlyList<TurnedOffDeployBanner> TurnedOffDeployBanners => _state.TurnedOffDeployBanners;

    /// <summary>A removal has gone in: <see cref="WindowFolderState.NoteRemoved"/>.</summary>
    public void NoteRemoved(CourseRemoval removal, string shownCode, IReadOnlyList<int> deploysTurnedOff)
    {
        _state.NoteRemoved(removal, shownCode, deploysTurnedOff);
        Notify(nameof(Selection));
        Notify(nameof(SelectedCourse));
        Notify(nameof(SelectedArchivedItem));
    }

    public void Dismiss(TurnedOffDeployBanner banner) => _state.Dismiss(banner);

    // ---- Per-window sidebar memory (row 99) -------------------------------
    // null means "every course open" — the Windows fallback for brand-new
    // windows and for entries remembered before this state existed (the mac
    // restores all-collapsed here; Windows deliberately does not).
    public HashSet<string>? ExpandedCourseCodes
    {
        get => _state.ExpandedCourseCodes;
        set => _state.ExpandedCourseCodes = value;
    }

    public bool IsShowingArchived
    {
        get => _state.IsShowingArchived;
        set => _state.IsShowingArchived = value;
    }

    public bool IsShowingBackups
    {
        get => _state.IsShowingBackups;
        set => _state.IsShowingBackups = value;
    }

    public bool IsCourseExpanded(string code) => ExpandedCourseCodes?.Contains(code) ?? ArchivedShelf.IsOpenUntilFolded(code);

    public void SetCourseExpanded(string code, bool expanded)
    {
        // First explicit toggle materializes the all-open fallback so the
        // OTHER courses keep their current openness.
        ExpandedCourseCodes ??= Courses.Select(c => c.Code).ToHashSet(StringComparer.Ordinal);
        if (expanded) ExpandedCourseCodes.Add(code);
        else ExpandedCourseCodes.Remove(code);
    }

    public string FilterText
    {
        get => _state.FilterText;
        set { _state.FilterText = value; Notify(); Notify(nameof(FilteredCourses)); Notify(nameof(ShowsNoFilterMatches)); }
    }

    public List<Course> FilteredCourses => Workspace.Filter(Courses, _state.FilterText);

    public bool ShowsNoFilterMatches =>
        Workspace.ShowsNoFilterMatches(_state.FilterText, Courses.Count, FilteredCourses.Count);

    public Course? SelectedCourse => CourseOf(Selection);

    /// <summary>The course a row is, or is a section of; null for any other row, or one that is not there.</summary>
    public Course? CourseOf(SidebarSelection? row) => row switch
    {
        SidebarSelection.CourseItem(var code) => Courses.FirstOrDefault(c => c.Code == code),
        SidebarSelection.SectionItem(var code, _) => Courses.FirstOrDefault(c => c.Code == code),
        _ => null,
    };

    public ArchivedItem? SelectedArchivedItem => ArchivedItemOf(Selection);

    public ArchivedItem? ArchivedItemOf(SidebarSelection? row) => row is SidebarSelection.ArchivedEntry(var id)
        ? ArchivedItems.FirstOrDefault(a => a.Id == id)
        : null;

    public BackupItem? SelectedBackupItem => BackupItemOf(Selection);

    public BackupItem? BackupItemOf(SidebarSelection? row) => row is SidebarSelection.BackupEntry(var id)
        ? BackupItems.FirstOrDefault(b => b.Id == id)
        : null;

    public WorkspaceViewModel(AppSettings settings)
    {
        Settings = settings;
        _windowModels.Add(this);
    }

    public string CoursesDirectory() =>
        Workspace.CoursesDirectory(_state.FolderPath ?? throw new InvalidOperationException("No working folder."));

    // ---- Folder lifecycle ------------------------------------------------

    /// <summary>
    /// The teacher chose a folder. Everything a folder change DECIDES happens
    /// in <see cref="PointAtFolder"/>; what is left here is this route's own
    /// business — remembering the choice, saying so on the trail, and giving
    /// back the folder that was left.
    /// </summary>
    /// <param name="fromOpenRecent">
    /// Chosen from File ▸ Open Recent (#488) rather than in the folder picker:
    /// the trail line says so, as the mac's does.
    /// </param>
    public void ChooseWorkspace(string path, bool fromOpenRecent = false)
    {
        // Choosing another folder replaces the remembered one and takes the
        // sentence away (reopeningTheLastWorkingFolder.memoryCases).
        NotReopenedSentence = null;
        Settings.WorkspacePath = path;
        Settings.Save();
        Plantoir.Core.Scripting.ActivityTrail.Note(
            Plantoir.Core.Scripting.ActivityTrail.Event.WorkingFolderOpened,
            $"working folder opened — {path}" + (fromOpenRecent ? " from File ▸ Open Recent" : ""));
        // Opened, so it heads File ▸ Open Recent (#488) — on OPEN only.
        Plantoir.Services.OpenRecentList.NoteOpened(Settings, path);
        string? leftBehind = PointAtFolder(path);
        MarkBuildsFolder();
        if (leftBehind is not null) ReleaseFolderIfUnused(leftBehind);
        NoteBecameKey();
        Notify(nameof(WorkspacePath));
    }

    /// <summary>
    /// The app restored a folder this window had open last time, or a new
    /// window inherited one. Same funnel, deliberately: a rule that only one
    /// of the two routes obeys is a rule the other quietly breaks.
    ///
    /// <para>Nothing here records the choice or releases a folder — a restored
    /// window must not write "working folder opened" twice, and it has left no
    /// folder to give back.</para>
    /// </summary>
    public void AdoptRestoredPath(string path, bool windowsOwn)
    {
        App.LogDiagnostic($"AdoptRestoredPath called with '{path}'");
        if (string.IsNullOrEmpty(path) || !Directory.Exists(path)
            || WorkingFolder.IsTheSame(path, WorkspacePath))
        {
            App.LogDiagnostic($"AdoptRestoredPath early return: empty/not exists/already path");
            return;
        }
        // "reopened", not "opened" (#320): the APP chose this folder, and a
        // report of "Plantoir opened the wrong folder" turns on telling the two
        // apart. Reopening it also makes it the last working folder again.
        Plantoir.Core.Scripting.ActivityTrail.Note(
            Plantoir.Core.Scripting.ActivityTrail.Event.WorkingFolderReopened,
            $"working folder reopened — {LastWorkingFolder.WhichFolder(windowsOwn)}, {path}");
        NotReopenedSentence = null;
        // The app reopening a folder at launch is an OPEN too (openRecent.rule).
        Plantoir.Services.OpenRecentList.NoteOpened(Settings, path);
        AdoptFolder(path);
    }

    /// <summary>
    /// A window opened BESIDE another (Ctrl+N) takes the key window's folder.
    /// Neither a choice nor a reopen, so it writes nothing on the trail
    /// (<c>activityTrail.mustRecord</c> → <c>working folder reopened</c>).
    /// </summary>
    public void AdoptInheritedPath(string path)
    {
        if (string.IsNullOrEmpty(path) || !Directory.Exists(path)
            || WorkingFolder.IsTheSame(path, WorkspacePath)) return;
        AdoptFolder(path);
    }

    /// <summary>
    /// The remembered folder could not be reopened: the picker shows one
    /// sentence naming it and why, the trail says so, and the folder stays
    /// remembered (nothing here touches <c>Settings.WorkspacePath</c>).
    /// </summary>
    public void NoteNotReopened(string reason, string path, bool windowsOwn)
    {
        NotReopenedSentence = LastWorkingFolder.Sentence(reason, path);
        Plantoir.Core.Scripting.ActivityTrail.Note(
            Plantoir.Core.Scripting.ActivityTrail.Event.WorkingFolderNotReopened,
            $"working folder not reopened ({reason}) — {LastWorkingFolder.WhichFolder(windowsOwn)}, {path}");
        Notify(nameof(NotReopenedSentence));
    }

    /// <summary>The picker's sentence about a folder that could not be reopened, or null.</summary>
    public string? NotReopenedSentence { get; private set; }

    private void AdoptFolder(string path)
    {
        App.LogDiagnostic("AdoptRestoredPath calling PointAtFolder()");
        PointAtFolder(path);
        MarkBuildsFolder();
        App.LogDiagnostic("AdoptRestoredPath Reload() finished, calling Notify(WorkspacePath)");
        Notify(nameof(WorkspacePath));
        App.LogDiagnostic("AdoptRestoredPath Notify(WorkspacePath) finished");
    }

    /// <summary>
    /// The ONE funnel both ways of adopting a folder go through: let go of
    /// whatever named a course in the folder being left, point at the new one,
    /// load it, and tell the window. Returns the folder left behind, or null.
    ///
    /// <para><c>Notify(nameof(Selection))</c> is load-bearing twice over, and
    /// AFTER the reload. It re-renders the sidebar and detail pane with the
    /// selection gone — without it the pane keeps greeting the teacher with
    /// "Course Not Found" about a folder they have only just arrived in — and
    /// it is what drives <c>App.RememberOpenWindows()</c>, so without it the
    /// remembered frame still names the old folder's course and the whole
    /// defect comes back on the next launch.</para>
    /// </summary>
    private string? PointAtFolder(string path)
    {
        NoteTheSectionSeen(_state.Selection);   // changing the folder leaves the section shown (#1089)
        string? leftBehind = _state.PointAt(path);
        _tryAFailedCopyAgain = true;   // a window newly on this folder tries a failed copy again (#473)
        Reload();
        // One sweep of the backups' pictures when a window opens a folder (#912
        // W14, the mac's pointAtFolder): catches a backup removed outside
        // Plantoir, and is one of the later sweeps the rule's day of waiting
        // needs. Here, not in Reload, which runs on every read.
        Plantoir.Core.SharedMedia.SharedMediaSweeping.Start(Workspace.CoursesDirectory(path));
        // Copies an outside assistant saved while no window had the folder open
        // come back to five (#1145). Not awaited.
        BackupSpaceKeeper.StartPruningAtOpening(Workspace.CoursesDirectory(path));
        // The steps made with no working folder open join the first working
        // folder a window opens (#949 W5, Round 27 number 4; the mac's
        // pointAtFolder): the picker, Open Recent, a restored window and a new
        // window all come here.
        // First, a whole-course change a killed Plantoir left part way here is
        // settled (#1070): when one was, the folder is read again, since the
        // reading above may have met it half changed.
        if (State == WorkspaceState.Ready)
        {
            var window = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
            Plantoir.Core.Undo.UndoFolderOpening.Start(path, () => window?.TryEnqueue(() => UndoResultShown.ShowTheResult(path, null, null, null, [this])));
        }
        // Only when a folder was actually left, so a window adopting its
        // FIRST folder still notifies exactly what it always did — that one
        // runs mid-construction, before the window has finished building
        // itself, and it has nothing to let go of anyway.
        if (leftBehind is not null)
        {
            Notify(nameof(Selection));
            Notify(nameof(SelectedCourse));
            Notify(nameof(SelectedArchivedItem));
        }
        return leftBehind;
    }

    /// <summary>
    /// Names this folder's builds folder — only once the folder is known to
    /// be a WORKING folder. Marking on every open would create a builds
    /// folder for a Downloads picked by mistake, one the sweep could never
    /// remove because the folder still exists: litter from the anti-litter
    /// change. The mac writes its marker when a build folder is made; this is
    /// the nearest moment the app has.
    /// </summary>
    private void MarkBuildsFolder()
    {
        if (_state.FolderPath is { } path && State == WorkspaceState.Ready)
            BuildOutputLocation.WriteWorkingFolderMarker(path);
    }

    /// <summary>New window inherits the key window's folder; first window shows the picker.</summary>
    public void AdoptFolderForNewWindow()
    {
        if (_state.FolderPath is not null) return;
        var others = _windowModels.Where(m => m != this && m.WorkspacePath is not null)
                                  .Select(m => m.WorkspacePath!).ToList();
        string? inherited = Workspace.FolderForNewWindow(others, _mostRecentKeyFolderPath);
        if (inherited is not null) AdoptInheritedPath(inherited);
    }

    public void NoteBecameKey()
    {
        if (_state.FolderPath is null) return;
        _mostRecentKeyFolderPath = _state.FolderPath;
        // "Last" means last IN FRONT, not last chosen (#320): the folder of the
        // window most recently in front is the one the next launch reopens. A
        // window with no folder never writes it.
        if (!WorkingFolder.IsTheSame(Settings.WorkspacePath, _state.FolderPath))
        {
            Settings.WorkspacePath = _state.FolderPath;
            Settings.Save();
        }
    }

    public void UnregisterWindow()
    {
        NoteTheSectionSeen(_state.Selection);   // closing the window leaves the section shown (#1089)
        if (IsTerminating) return;   // the quit path records the list itself
        _windowModels.Remove(this);
        if (_state.FolderPath is not null) ReleaseFolderIfUnused(_state.FolderPath);
    }

    /// <summary>
    /// Stop a folder's container once no window still holds it.
    ///
    /// <para>The match is <see cref="WorkingFolder.IsTheSame"/>, not string
    /// equality: a window holding <c>C:\work</c> holds <c>C:\Work</c> too,
    /// and answering otherwise here does not merely miss a cleanup — it stops
    /// the container of a folder that IS still open, taking a running preview
    /// with it.</para>
    /// </summary>
    private static void ReleaseFolderIfUnused(string path)
    {
        if (WorkingFolder.AnyWindowStillHolds(_windowModels.Select(m => m.WorkspacePath), path)) return;
        FolderContainers.StopContainer(path);
    }

    public static IReadOnlyList<WorkspaceViewModel> WindowModels => _windowModels;

    public static List<string> OpenFolderPaths() =>
        _windowModels.Where(m => m.WorkspacePath is not null).Select(m => m.WorkspacePath!)
                     .Distinct(WorkingFolder.Comparer).ToList();

    // ---- Loading ---------------------------------------------------------

    /// <summary>
    /// <see cref="Reload"/>, keeping each course of <paramref name="before"/>
    /// with unsaved Course Settings edits as it was (#949 E1b, after Edit ▸
    /// Undo or Redo).
    /// </summary>
    public void ReloadKeepingUnsavedEdits(IReadOnlyList<Course> before)
    {
        _keepingUnsavedEditsOf = before;
        try { Reload(); }
        finally { _keepingUnsavedEditsOf = null; }
    }

    // ---- An Undo's result, shown (#949 E4) -------------------------------------------

    string? IWindowShowingAnUndo.WorkingFolder => WorkspacePath;

    IReadOnlyList<Course> IWindowShowingAnUndo.Courses => Courses;

    void IWindowShowingAnUndo.ReadTheCoursesAgainKeepingUnsavedEdits() => ReloadKeepingUnsavedEdits(Courses);

    void IWindowShowingAnUndo.MoveTheRemovalBanner(RemovalBannerMove move, string shownCode) => _state.Follow(move, shownCode);

    void IWindowShowingAnUndo.TellTheUndoResultWasShown() => UndoResultShownHere?.Invoke();

    /// <summary>
    /// Raised after an Edit ▸ Undo or Redo, chosen in any window on this
    /// folder, read the courses again (the mac's <c>undoResultsShown</c>): the
    /// window has its page on screen read again.
    /// </summary>
    public event Action? UndoResultShownHere;

    /// <summary>Set only for the length of <see cref="ReloadKeepingUnsavedEdits"/>.</summary>
    private IReadOnlyList<Course>? _keepingUnsavedEditsOf;

    /// <summary>The folder the list on screen was read from; null once a reading found none.</summary>
    private string? _folderTheListIsOf;

    /// <summary>A reading was asked for while the folder's drive was not connected.</summary>
    private bool _readingIsOwed;

    /// <summary>
    /// The folder's drive is back (#1068, ruling 225.5): a list that was not
    /// read meanwhile, or could not be, is read now. Nothing otherwise.
    /// </summary>
    public void ReadTheFolderIfOwed()
    {
        if (_state.FolderPath is null || (State == WorkspaceState.Ready && !_readingIsOwed)) return;
        ReloadKeepingUnsavedEdits(Courses);
    }

    public void Reload()
    {
        // A drive that is not connected says nothing about its courses: the
        // list stays, and is read when the drive is back (#1068).
        if (WorkingFolderDrive.IsAway(_state.FolderPath) && WorkingFolder.IsTheSame(_folderTheListIsOf, _state.FolderPath))
        {
            _readingIsOwed = true;
            return;
        }
        _readingIsOwed = false;
        _folderTheListIsOf = null;
        App.LogDiagnostic("WorkspaceViewModel.Reload starting");
        bool tryAFailedCopyAgain = _tryAFailedCopyAgain;
        _tryAFailedCopyAgain = false;
        Courses = new List<Course>();
        ArchivedItems = new List<ArchivedItem>();
        BackupItems = new List<BackupItem>();
        WorkspaceProblem = null;
        State = null;
        if (_state.FolderPath is null) { NotifyLoaded(); return; }

        // The launchers here and now (six small files); the recipe in the
        // BACKGROUND (#473) — about two minutes on the first launch after an
        // update, which used to keep the window from appearing at all.
        // ToolchainReadiness says when it is done; until then Preview, Deploy
        // and New Course are disabled with the reason.
        App.LogDiagnostic("WorkspaceViewModel.Reload: RefreshWorkspace starting");
        BundledToolchain.RefreshWorkspace(_state.FolderPath, tryAFailedCopyAgain);
        App.LogDiagnostic("WorkspaceViewModel.Reload: RefreshWorkspace finished, Classify starting");
        State = Workspace.Classify(_state.FolderPath);
        App.LogDiagnostic($"WorkspaceViewModel.Reload: State is {State}");
        // The drive may have gone unnoticed (a network drive says nothing): once
        // it is found gone, its return is heard.
        if (State != WorkspaceState.Ready) WorkingFolderDrive.LookAt(_state.FolderPath);
        else _folderTheListIsOf = _state.FolderPath;
        if (State == WorkspaceState.Ready)
        {
            if (!Directory.Exists(Workspace.CoursesDirectory(_state.FolderPath)))
                WorkspaceProblem = "There are no courses in this folder yet. Click New Course to create your first one.";
            else
            {
                // What this computer's unfinished restore left is settled
                // BEFORE the listing, so a course put back as it was is in the
                // list (#873-4b, the mac's WorkspaceModel; recoveryWhy). Never
                // by plantoir-mcp.exe, which runs no Reload.
                try
                {
                    string coursesFolder = Workspace.CoursesDirectory(_state.FolderPath);
                    var settled = RestoreSettle.Settle(coursesFolder);
                    var settledHere = RestoreSettle.Sentences(settled);
                    // Another computer's unfinished restore, its course missing here: said once per window (873-5).
                    var elsewhere = RestoreSettle.UnfinishedOnAnotherComputer(coursesFolder, _restoresElsewhereAlreadyTold, DateTime.UtcNow);
                    // Kept until the window's alert shows it, added to what an
                    // earlier reading kept; a reading that said something
                    // raises SomethingToSay, which the window hears (873-9c).
                    // The set-aside folders ride with their sentences, for the alert's Show in File Explorer (#873 R3w).
                    UnfinishedRestores.Keep(settledHere, elsewhere, RestoreSettle.SetAsideFolders(settled, coursesFolder));
                }
                catch (Exception error)
                {
                    App.LogDiagnostic("restore settle: " + error.Message);
                }
                // A replace of a reference course left part way, settled before
                // the listing for the same reason (#826).
                try { ReferenceReplacer.SettleLeftovers(Workspace.CoursesDirectory(_state.FolderPath)); }
                catch (Exception error) { App.LogDiagnostic("reference replace settle: " + error.Message); }
                App.LogDiagnostic("WorkspaceViewModel.Reload: DiscoverCourses starting");
                Courses = Workspace.DiscoverCourses(_state.FolderPath);
                if (_keepingUnsavedEditsOf is { } before) Courses = CourseRereading.KeepingUnsavedEdits(Courses, before);
                App.LogDiagnostic($"WorkspaceViewModel.Reload: DiscoverCourses found {Courses.Count} courses");
                ArchivedItems = Workspace.FindArchivedItems(_state.FolderPath);
                BackupItems = Workspace.FindBackups(_state.FolderPath);
                MaterialsHolds.LookAtAll(Courses, ArchivedItems);   // #1257
                // Reference courses, on every read of the folder and never on
                // a timer (#241/#244): sweep an unfinished import's leftovers,
                // lock again what came unlocked, turn off any deploy one still
                // has set. Off the UI thread — about 0.8 s per 1,200 files to
                // lock, 0.1 s to find nothing to do (measured, doc 09).
                string folder = _state.FolderPath;
                var courses = Courses;
                _ = Task.Run(() =>
                {
                    try { ReferenceReplacer.FinishTakeOuts(Workspace.CoursesDirectory(folder)); }
                    catch (Exception error) { App.LogDiagnostic("reference replace take-outs: " + error.Message); }
                    try { ReferenceCourseUpkeep.BringUpToDate(folder, courses); }
                    catch (Exception error) { App.LogDiagnostic("reference upkeep: " + error.Message); }
                });
            }
        }
        App.LogDiagnostic("WorkspaceViewModel.Reload: calling NotifyLoaded()");
        NotifyLoaded();
        App.LogDiagnostic("WorkspaceViewModel.Reload: NotifyLoaded() done");
    }


    /// <summary>
    /// Set by the two moments a copy of the tools that FAILED is tried again
    /// (#473): File → Reload Courses (<see cref="ReloadTryingAgain"/>) and a
    /// window newly pointed at a folder (<see cref="PointAtFolder"/>). The
    /// sidebar's routine reloads — after a rename, an archive, a restore —
    /// leave a failed copy failed rather than start a two-minute copy each.
    /// Read and cleared by <see cref="Reload"/>.
    /// </summary>
    private bool _tryAFailedCopyAgain;

    /// <summary>
    /// File → Reload Courses: reload, and try the copy of the tools again if
    /// it failed — the banner's failure sentence names this menu item.
    /// </summary>
    /// <summary>
    /// The unfinished-restore alert's Check Again (#873 R10w, the mac's
    /// <c>closeBackupProblem()</c>): forgets for this one look which other
    /// computers' restores this window told, then runs
    /// <paramref name="reloadCoursesFromTheMenu"/>, File → Reload Courses' act.
    /// </summary>
    public void CheckAgain(Action reloadCoursesFromTheMenu) =>
        UnfinishedRestoreAlert.CheckAgain(_restoresElsewhereAlreadyTold, reloadCoursesFromTheMenu);

    public void ReloadTryingAgain()
    {
        _tryAFailedCopyAgain = true;
        Reload();
    }

    public async Task InitializeWorkspaceAsync()
    {
        if (_state.FolderPath is null) return;
        try
        {
            await Task.Run(() => ToolchainMirror.InitializeWorkspace(_state.FolderPath, BundledToolchain.Root));
        }
        catch (Exception error)
        {
            WorkspaceProblem = error is InvalidOperationException
                ? error.Message
                : $"Could not set up this folder: {error.Message}";
            Notify(nameof(WorkspaceProblem));
            return;
        }
        Reload();
    }

    public void InitializeWorkspace()
    {
        if (_state.FolderPath is null) return;
        try
        {
            ToolchainMirror.InitializeWorkspace(_state.FolderPath, BundledToolchain.Root);
        }
        catch (Exception error)
        {
            WorkspaceProblem = error is InvalidOperationException
                ? error.Message
                : $"Could not set up this folder: {error.Message}";
            Notify(nameof(WorkspaceProblem));
            return;
        }
        Reload();
    }

    /// <summary>
    /// Re-read the Backups list and nothing else (#283): after a delete in
    /// another window on the same folder, reloading the courses as well would
    /// redo the folder's upkeep for no reason.
    /// </summary>
    public void ReloadBackupsOnly()
    {
        if (_state.FolderPath is null || State != WorkspaceState.Ready) return;
        BackupItems = Workspace.FindBackups(_state.FolderPath);
    }

    private void NotifyLoaded()
    {
        Notify(nameof(State));
        Notify(nameof(WorkspaceProblem));
        Notify(nameof(Courses));
        Notify(nameof(FilteredCourses));
        Notify(nameof(ArchivedItems));
        Notify(nameof(ShowsNoFilterMatches));
    }

    private void Notify([CallerMemberName] string? property = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
}
