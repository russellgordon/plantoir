using Plantoir.Core.Undo;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Core.Assist;

/// <summary>
/// Every Plantoir operation an assistant is allowed to ask for, locked to one
/// working folder.
///
/// Two rules run through all of it, both earned from the measurements in
/// research/ai-assist/HISTORY.md, part 1:
///
/// **Nothing named is taken on trust.** A course code, a section number and a
/// page title are all validated against what is actually on disk before
/// anything happens. Asked to "clean up my course" — a request naming no
/// course at all — the small model proposed backing up "MCV4U", a code it
/// invented. So a name that does not resolve is a refusal that says what does
/// exist, never a best guess.
///
/// **The tools do the work; the assistant only picks one.** Given fine-grained
/// tools and asked to publish a class "and everything it links to", the model
/// chose the publish tool and silently skipped the link resolution, eight
/// times out of eight. Given one coarse tool that resolves links itself, it
/// got it right eight times out of eight. So link resolution, the choice
/// between <c>publish:</c> and <c>publishForSection&lt;N&gt;:</c>, the backup, the
/// rebuild and the publish are one operation here — not steps somebody else
/// sequences.
///
/// There is deliberately no delete, no archive and no overwrite. The model
/// declines what it has no tool for, which is why "delete the Unit 1 folder"
/// was harmless in testing; that property is worth keeping by construction.
/// </summary>
public sealed partial class AssistWorkspace
{
    private readonly string _folder;
    private readonly ILauncherRunner _launcher;
    private readonly string? _lockedCourse;
    private readonly UndoHistory? _undo;

    /// <summary>
    /// Set only by tests. A test that read the real, machine-global
    /// %LOCALAPPDATA%\Plantoir\settings.json would behave differently
    /// depending on whatever Cloudflare Account ID happens to be configured
    /// on the machine running the suite — exactly the kind of surprise this
    /// override exists to make deterministic instead.
    /// </summary>
    /// <remarks>Held per async flow (#739): two test classes setting it at
    /// once (the scheduled-deploy plans and the headless deploy) would
    /// otherwise race on one static, since xUnit runs classes in parallel.</remarks>
    internal static Func<string>? CloudflareAccountIdOverrideForTests
    {
        get => CloudflareAccountIdOverride.Value;
        set => CloudflareAccountIdOverride.Value = value;
    }

    private static readonly AsyncLocal<Func<string>?> CloudflareAccountIdOverride = new();

    internal static string CurrentCloudflareAccountId() =>
        CloudflareAccountIdOverrideForTests?.Invoke() ?? AppSettings.Load().CloudflareAccountId;

    /// <summary>What is known of the saved deploy tokens (#1129). A test gives its own.</summary>
    internal DeployTokenStates TokenStates { get; init; } = DeployTokenStates.Shared;

    /// <summary>What the last read said, asking nobody.</summary>
    internal SavedDeployTokens LastTokensRead => TokenStates.Tokens;

    /// <summary>
    /// Asks the token store before a deploy is refused or let through: there is
    /// no window here whose opening read it. Not for a course that deploys only
    /// to folders. Off this thread, which waits for it.
    /// </summary>
    private SavedDeployTokens ReadTheTokens(Course course)
    {
        if (DeployTokenStates.ServicesOf(course.Configuration.AllDeployDestinations) is { Count: > 0 } services)
            Task.Run(() => TokenStates.ReadAsync(_folder, services)).GetAwaiter().GetResult();
        return TokenStates.Tokens;
    }

    // ---- One backup per conversation ---------------------------------------

    /// <summary>
    /// The copy saved for each course this conversation has changed, keyed by
    /// course code — the mac's <c>conversationBackups</c>. This object lives
    /// for the life of the serving process, which is the life of the
    /// teacher's conversation, so "once" means once per chat.
    /// </summary>
    private readonly Dictionary<string, string> _conversationBackups = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The sections this conversation has already been told what publishing
    /// means, as <c>CODE/N</c>. Lives beside <see cref="_conversationBackups"/>
    /// and for the same span, which is the same span the mac's
    /// <c>sectionsToldWhatPublishingMeans</c> lives for.
    /// </summary>
    private readonly HashSet<string> _sectionsToldWhatPublishingMeans = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Note that this section has now had the briefing, and say whether it
    /// had already had it BEFORE this call.
    /// </summary>
    /// <remarks>
    /// <para><b>Per conversation, not per folder — changed 2026-09-09.</b>
    /// This used to be a marker file under <c>courses/.internal/assist/</c>,
    /// so a section briefed once was never briefed again on that machine.
    /// That was defensible while a MODEL was the only caller: it is the model
    /// the repetition would bore, and a model cannot repeat itself after its
    /// session has ended anyway.</para>
    ///
    /// <para>A fixed phrasing changed the question. "What does publishing
    /// mean?" is now matched in code and reaches this tool directly, so the
    /// caller is a TEACHER asking a question — and a file on disk meant the
    /// answer arrived once per working folder, ever, with every later asking
    /// brushed off. Answering a question with "I explained that before" is
    /// refusing to answer it. A conversation cannot repeat itself after it has
    /// ended, and a teacher back a month later may genuinely have forgotten,
    /// so the smaller promise is the right one.</para>
    /// </remarks>
    public bool NoteExplainedThisConversation(string courseCode, int sectionNumber)
    {
        // Asked by a question, which may run beside another (#1096).
        lock (_sectionsToldWhatPublishingMeans)
            return !_sectionsToldWhatPublishingMeans.Add($"{courseCode}/{sectionNumber}");
    }

    /// <summary>
    /// The copy saved before this conversation's FIRST change, or null while
    /// it has only read. What "Restore Section N…" puts back. The most recent
    /// one when a session unlocked to a course has changed several.
    /// </summary>
    public string? ConversationBackupPath
    {
        get => _conversationBackupPath;
        private set => _conversationBackupPath = value;
    }

    /// <summary>Set by a change, read by every answer, a question's beside it included (#1096).</summary>
    private volatile string? _conversationBackupPath;

    /// <summary>
    /// Saves a copy of the course before the first change of a conversation,
    /// and reuses it for every later change in the same conversation.
    ///
    /// <para>Until 2026-09-07 every changing tool saved its own copy, and
    /// <see cref="CourseArchiver.MostBackupsKept"/> is five — so after six
    /// changes the copy from before the conversation started had already
    /// been pruned, and a "put it all back" button could not have kept its
    /// promise. One copy per conversation is what the mac has always done,
    /// and it is what the Backups list a teacher reads describes ("before an
    /// assistant chat about Section N"). Per-change undo is
    /// <see cref="UndoHistory"/>'s promise and is unchanged.</para>
    /// </summary>
    private string BackUpOnceForThisConversation(Course course, int sectionNumber, IProgress<string>? progress = null)
    {
        // The Section menu saves a FRESH copy before every change (#489, the
        // director's ruling on the mac's plan review): a server that lives as
        // long as a window would otherwise make one copy a month, and "the
        // copy made just before it is in Backups" would be false after the
        // teacher deleted it. Named for the menu, never recorded as held.
        if (SpeaksFromTheMenu)
        {
            progress?.Report(AssistWording.MenuSavingACopy(course.Code));
            string fresh = MenuCopy(course, sectionNumber, MenuOfTheChange);
            ConversationBackupPath = fresh;
            return fresh;
        }
        // One copy in flight per course: a second write arriving while the
        // first is zipping waits for it and reuses it rather than zipping again.
        lock (_conversationBackups)
        {
            return BackUpOnceForThisConversationHeld(course, sectionNumber, progress);
        }
    }

    private string BackUpOnceForThisConversationHeld(Course course, int sectionNumber, IProgress<string>? progress)
    {
        // The recorded copy is reused even if it has since gone — deleted from
        // the Backups list, or pruned by five later conversations. Taking a
        // fresh copy of the already-changed course and calling it "from before
        // this conversation started" would make the restore dialog's promise
        // false; the mac checks only its dictionary too, and a vanished copy
        // then fails honestly with "could not be read".
        if (_conversationBackups.TryGetValue(course.Code, out var existing))
        {
            ConversationBackupPath = existing;
            return existing;
        }
        progress?.Report(AssistWording.BackingUpFirst(course.Code));
        string made = AssistantBackup(course, sectionNumber);
        _conversationBackups[course.Code] = made;
        ConversationBackupPath = made;
        // An outside assistant's conversation says which zip it may restore
        // from, so a delete in the app keeps it (#283, ruling 9).
        if (RecordsHeldBackups) HeldBackups.Record(_folder, course.Code, made);
        return made;
    }

    /// <summary>
    /// The one refusal of an action whose copy of the course could not be
    /// saved first, so nothing was changed (#1043): the menu's window shows
    /// its facts as the standard sheet, an assistant reads the same words.
    /// </summary>
    /// <param name="stoppedAt">Roll Over's: the record or page it stopped at, whose own sheet the menu's window shows instead.</param>
    private AssistRefusal RefusalForACopyThatStopped(Course course, BackupStopped.NotDone notDone, Exception error,
                                                     RollOverLastStep.Stop? stoppedAt = null)
    {
        if (error is AssistRefusal alreadySaid) return alreadySaid;
        var stopped = BackupStopped.For(course, notDone, error, ProgramsOfATest);
        return new AssistRefusal(stopped.AsText) { BackupStopped = stopped, RollOverStoppedAt = stoppedAt };
    }

    /// <summary>How long a step that was refused is made again by itself (#1068); a test gives less.</summary>
    internal SavePatience Patience { get; init; } = SavePatience.AFewSeconds;

    /// <summary>Who holds a file, said by a test; null in the product, where Windows is asked.</summary>
    internal Plantoir.Core.Undo.IProgramUsingAFile? ProgramsOfATest { get; init; }

    /// <param name="lockedCourse">
    /// When given, the session can see and touch this course and nothing else.
    /// Plantoir uses it when a teacher starts an assistant from a particular
    /// course's menu: the request was about that course, so reaching another
    /// one is never right, and a lock is a stronger guarantee than an
    /// instruction the model might drift from.
    /// </param>
    /// <param name="undo">
    /// Remembers what this session changed, so a wrong publish can be taken
    /// back without restoring a whole course. Optional: without it every write
    /// still happens, just unrecorded.
    /// </param>
    /// <summary>
    /// The refusal for a folder that is not set up: the folder by its name,
    /// no file named and no system text, since the Section menu's Rebuild
    /// Preview shows it to a teacher (#928 invariant 3).
    /// </summary>
    public static string NotAWorkingFolderYet(string folderName) =>
        $"“{folderName}” isn’t a Plantoir working folder yet: it is missing a piece it needs. " +
        "Open the folder in Plantoir once to set it up.";

    public AssistWorkspace(string workspacePath, ILauncherRunner launcher, string? lockedCourse = null,
                           UndoHistory? undo = null)
    {
        _folder = Path.GetFullPath(workspacePath);
        _launcher = launcher;
        _undo = undo;
        _lockedCourse = string.IsNullOrWhiteSpace(lockedCourse) ? null : lockedCourse.Trim();
        if (Workspace.Classify(_folder) != WorkspaceState.Ready)
            // Plantoir's own words, no file named (#928 invariant 3, the
            // review's L6): Section ▸ Rebuild Preview shows this to a teacher.
            throw new AssistRefusal(NotAWorkingFolderYet(Path.GetFileName(_folder)));

        if (_lockedCourse is not null &&
            !Workspace.DiscoverCourses(_folder).Any(
                c => string.Equals(c.Code, _lockedCourse, StringComparison.OrdinalIgnoreCase)))
            throw new AssistRefusal($"There’s no course called “{_lockedCourse}” in “{_folder}”.");
    }

    public string FolderPath => _folder;

    /// <summary>Set by plantoir-mcp: write the conversation's backup to a held-backup record (#283).</summary>
    public bool RecordsHeldBackups { get; set; }

    /// <summary>What this session has changed, or null when nothing tracks it.</summary>
    public UndoHistory? History => _undo;

    /// <summary>The one course this session may touch, or null when unrestricted.</summary>
    public string? LockedCourse => _lockedCourse;

    // ---- Looking things up ----------------------------------------------

    public List<Course> Courses()
    {
        var courses = Workspace.DiscoverCourses(_folder);
        if (_lockedCourse is null) return courses;
        return courses
            .Where(c => string.Equals(c.Code, _lockedCourse, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    /// <summary>
    /// The course with this code, or a refusal naming the codes that do exist.
    /// Matching is case-insensitive because teachers type "mcv4u".
    /// </summary>
    public Course Course(string code)
    {
        string wanted = (code ?? "").Trim();
        // A call naming no course at all is said plainly (#262), rather than
        // as a search for a course called nothing.
        if (wanted.Length == 0) throw new AssistRefusal(AssistWording.NoCourseNamed);
        var courses = Courses();
        var found = courses.FirstOrDefault(c => string.Equals(c.Code, wanted, StringComparison.OrdinalIgnoreCase));
        if (found is not null) return found;

        // A locked session says WHY, rather than claiming the course does not
        // exist. "There is no course called MCV4U" would be a lie the assistant
        // would repeat to a teacher looking straight at it in the sidebar.
        // Two sentences, from the contract (#180/#208): a code naming another
        // course that IS here says to open it; a code naming nothing here
        // (a typo, an invention) must not - "open ZZZ9Z" sends a teacher
        // looking for something that does not exist. Courses() has already
        // filtered to the lock, so the folder is asked again to tell the two
        // apart, and the folder's spelling is the one named.
        if (_lockedCourse is not null)
        {
            var elsewhere = Workspace.DiscoverCourses(_folder)
                .FirstOrDefault(c => string.Equals(c.Code, wanted, StringComparison.OrdinalIgnoreCase));
            throw new AssistRefusal(elsewhere is not null
                ? AssistWording.AskedAboutAnotherCourse(_lockedCourse, elsewhere.Code)
                : AssistWording.AskedAboutACourseThatIsNotHere(_lockedCourse, wanted));
        }

        // A bare code names the LIVE course; with no live one, a code that
        // only reference courses SHOW is refused with the candidates named
        // (#241): the two deliberately show the same code, so a guess would
        // look right every time and be wrong half of it. The code names every
        // copy of it, and "ICS3U 2" its own alone (#1002).
        var candidates = ReferenceCourse.Showing(wanted, courses)
            .Select(c => c.Code).OrderBy(name => name, StringComparer.Ordinal).ToList();
        if (candidates.Count > 0)
        {
            string asked = CourseCodeValidator.Normalize(wanted);
            throw new AssistRefusal(candidates.Count == 1
                ? AssistWording.CodeIsShownByOneKeptForReference(asked, candidates[0])
                : AssistWording.CodeIsShownBySeveralKeptForReference(asked, string.Join(", ", candidates)));
        }

        throw new AssistRefusal(AssistWording.NoSuchCourse(wanted, courses.Select(c => c.Code).ToList()));
    }

    /// <summary>The section, or a refusal naming the sections that do exist.</summary>
    public int Section(Course course, int sectionNumber)
    {
        var numbers = course.SectionNumbers;
        if (numbers.Contains(sectionNumber)) return sectionNumber;
        throw new AssistRefusal(AssistWording.NoSuchSection(course.Code, sectionNumber, numbers.OrderBy(number => number).ToList()));
    }

    /// <summary>Every page of a section, as paths relative to the working folder.</summary>
    public List<string> Pages(Course course, int sectionNumber) =>
        PagePaths.MarkdownPages(course.DirectoryPath, sectionNumber)
            .Where(page => ListsAsAPage(course, page))   // never the How I Teach page (#340), nor what Undo kept (#1068)
            .Select(Relative).ToList();

    /// <summary>
    /// The section's CLASS pages — the ones that are days of teaching, in date
    /// order.
    ///
    /// "Class page" is read from the course's own configuration rather than
    /// guessed: it is a page inside one of the folders the SHARED membership
    /// rule counts (<c>contracts/class-planning.json</c> →
    /// <c>classFolder.membership</c>), and never an <c>index.md</c>.
    ///
    /// <para>Membership, not the whole <c>per_section_folders</c> list. This
    /// walked every per-section folder until 2026-09-19, so a course
    /// configured <c>["All Classes","Handouts"]</c> counted its handouts as
    /// days of teaching here while the mac and <c>build_site.py</c> did not —
    /// a difference nobody chose. The rule can also count FEWER folders than
    /// the list: a course whose folders are <c>["Lessons","Labs"]</c> mentions
    /// classes nowhere, so membership falls back to the single name the naming
    /// half chose and the Labs pages stop being classes.</para>
    ///
    /// Both exclusions matter, and the second is the dangerous one. A section's
    /// <c>index.md</c>, its folder indexes and its Key Links page all carry the
    /// SAME date as the first class — so "every class from September 8th"
    /// filtered naively on dates alone would hide the site's own front page.
    /// </summary>
    public List<string> ClassPages(Course course, int sectionNumber)
    {
        var folders = ClassFolderRule.Names(course.Configuration.ClassFolder,
                                            course.Configuration.PerSectionFolders);
        var pages = new List<(DateOnly? Date, string Path)>();

        foreach (string folder in folders)
        {
            string root = Path.Combine(course.SectionDirectory(sectionNumber), folder);
            if (!Directory.Exists(root)) continue;
            foreach (string page in PagePaths.MarkdownPages(root, sectionNumber))
            {
                if (string.Equals(Path.GetFileName(page), "index.md", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (!ListsAsAPage(course, page)) continue;   // kept by Undo (#1068): never a class
                pages.Add((DateOf(course, sectionNumber, page), page));
            }
        }

        // Dated pages first, in date order; undated ones keep name order after.
        return pages
            .OrderBy(p => p.Date is null)
            .ThenBy(p => p.Date ?? default)
            .ThenBy(p => p.Path, StringComparer.OrdinalIgnoreCase)
            .Select(p => p.Path)
            .ToList();
    }

    /// <summary>
    /// Pages that must never be hidden from students, whatever is asked.
    ///
    /// Two rules, both from the teacher, and both about navigation rather than
    /// content:
    ///
    /// * **Anything Key Links points at.** That page is the section's list of
    ///   things a student needs all year — the curriculum expectations, how
    ///   marks work, where to get help. Hiding one because some class happened
    ///   to link to it takes away the signpost, not the lesson. (In a real
    ///   session a teacher had to protect exactly this set by hand, then
    ///   accept a window where a safety document was hidden, because nothing
    ///   expressed the rule.)
    /// * **Index pages.** <c>All Classes/index.md</c> is where a student who
    ///   missed a class is told to start; a section's own <c>index.md</c> is
    ///   the front door. An index is a way in, not a lesson, and an empty
    ///   folder page is far better than a broken one.
    /// * **Curriculum.** The expectations are what the course is accountable
    ///   to, and students, parents and administrators may look them up at any
    ///   point in the year. They are always visible.
    ///
    /// This constrains the DRAFT FLAG only. Nothing here stops a page's
    /// <c>created</c> date being changed — rolling a course over to a new year
    /// has to be able to move these dates like any others.
    /// </summary>
    public HashSet<string> ProtectedFromHiding(Course course, int sectionNumber)
    {
        var protectedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var declared = course.Configuration.CurriculumFolders;

        foreach (string page in PagePaths.MarkdownPages(course.DirectoryPath, sectionNumber))
        {
            if (string.Equals(Path.GetFileName(page), "index.md", StringComparison.OrdinalIgnoreCase) ||
                IsCurriculum(course.DirectoryPath, page, declared))
                protectedPaths.Add(Path.GetFullPath(page));
        }

        string keyLinks = Path.Combine(course.SectionDirectory(sectionNumber), KeyLinksFileName);
        if (!File.Exists(keyLinks)) return protectedPaths;

        protectedPaths.Add(Path.GetFullPath(keyLinks));
        try
        {
            if (ReadPlanned(keyLinks) is not { } keyLinksText) return protectedPaths;
            var resolutions = WikiLinks.Resolve(
                WikiLinks.PageLinks(keyLinksText), course.DirectoryPath, sectionNumber, keyLinks);
            foreach (var resolution in resolutions)
                if (resolution.Outcome == LinkOutcome.Resolved)
                    protectedPaths.Add(Path.GetFullPath(resolution.Path!));
        }
        catch { /* an unreadable Key Links protects what it already listed */ }

        return protectedPaths;
    }

    /// <summary>The per-section page whose links are the year-round signposts.</summary>
    private const string KeyLinksFileName = "Key Links.md";

    /// <summary>
    /// True when a page is curriculum reference material: its first folder is
    /// one the course DECLARES in curriculum_folders (#614), or any FOLDER
    /// segment contains "curriculum", case-insensitively, with the filename
    /// ignored. The name half is what makes it work for a course whose folders
    /// are called "Ontario Curriculum" and "College Board Curriculum" rather
    /// than plain "Curriculum"; the declared half is what keeps a folder the
    /// teacher renamed "Expectations".
    /// </summary>
    /// <remarks>One predicate, in <see cref="CurriculumRules.IsCurriculum"/>
    /// through <see cref="PagePaths.IsCurriculum(string, string, IReadOnlyList{string})"/>
    /// (#615, #614): it wants a FULL path, and a relative one is false.</remarks>
    public static bool IsCurriculum(string courseDirectory, string pagePath, IReadOnlyList<string> declared) =>
        PagePaths.IsCurriculum(courseDirectory, pagePath, declared);

    /// <summary>
    /// Year-round reference pages, which belong to the start of the year
    /// rather than to any one lesson: Key Links and everything it points at.
    ///
    /// A rollover moves the classes but leaves these behind on last year's
    /// dates, where they sort oddly and show up as stragglers in the date
    /// audit. Dating them to the first day of class puts them at the
    /// beginning of the year, which is what they are.
    ///
    /// A landing page (<c>index.md</c>: the section's front page, or a folder's
    /// that Key Links points at) is never one of them, as on the mac: the front
    /// page's own rule dates it once the classes are written, so counting it
    /// here said a page had moved on every re-date of a section already right
    /// (#1118). Nor is a curriculum page, even one Key Links points at: a
    /// re-date leaves those alone, because the build dates them (ruling 190;
    /// <c>class-planning.json</c>, <c>datingNonClassPages.curriculumPages</c>).
    /// </summary>
    private HashSet<string> ReferencePages(Course course, int section)
    {
        var reference = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var declared = course.Configuration.CurriculumFolders;

        string keyLinks = Path.Combine(course.SectionDirectory(section), KeyLinksFileName);
        if (File.Exists(keyLinks))
        {
            try
            {
                if (ReadPlanned(keyLinks) is not { } keyLinksText) return reference;
                reference.Add(Path.GetFullPath(keyLinks));
                foreach (var resolution in WikiLinks.Resolve(
                             WikiLinks.PageLinks(keyLinksText), course.DirectoryPath, section, keyLinks))
                    if (resolution.Outcome == LinkOutcome.Resolved && !LinkGraph.IsLandingPage(resolution.Path!)
                        && !IsCurriculum(course.DirectoryPath, Path.GetFullPath(resolution.Path!), declared))
                        reference.Add(Path.GetFullPath(resolution.Path!));
            }
            catch { }
        }

        return reference;
    }

    /// <summary>The year-round pages not on the first day of class yet, moving to it.</summary>
    private List<PlannedDate> ReferenceDates(Course course, int section, IEnumerable<string> reference, DateOnly firstDay)
    {
        var dates = new List<PlannedDate>();
        foreach (string page in reference.OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
        {
            if (!CanBeChanged(page) || DateOf(course, section, page) == firstDay) continue;
            bool sectionLocal = PagePaths.IsSectionLocal(course.DirectoryPath, page);
            dates.Add(new PlannedDate(
                Title: Path.GetFileNameWithoutExtension(page),
                RelativePath: Relative(page),
                FrontmatterKey: PageFrontmatter.CreatedKeyFor(section, sectionLocal),
                Current: DateOf(course, section, page),
                New: firstDay,
                MeetingNumber: 0));
        }
        return dates;
    }

    /// <summary>
    /// Whether a plan may name the page at all: one that is not UTF-8 is left
    /// out of every plan and the rest is done (#1187, the mac's
    /// <c>AssistSectionGraph.read</c>). A page the system will not give now is
    /// not judged here.
    /// </summary>
    private static bool CanBeChanged(string pagePath)
    {
        try { return PageToRewrite.TextAt(pagePath) is not null; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return true; }
    }

    /// <summary>The day the page carries; null when it has none or is not UTF-8, as on the mac (<c>ClassPages.summary</c>).</summary>
    public static DateOnly? DateOf(Course course, int sectionNumber, string pagePath)
    {
        bool sectionLocal = PagePaths.IsSectionLocal(course.DirectoryPath, pagePath);
        try { return PageToRewrite.TextAt(pagePath) is { } text ? PageFrontmatter.CreatedOn(text, sectionNumber, sectionLocal) : null; }
        catch { return null; }
    }

    /// <summary>
    /// The day a class page holds, only to be looked at: a page that is not
    /// UTF-8 is left out of a plan but is still taught on its day, so nothing
    /// else may be given it (#1187). <see cref="DateOf"/> gives null for one.
    /// </summary>
    private static DateOnly? DayHeldBy(Course course, int sectionNumber, string pagePath)
    {
        bool sectionLocal = PagePaths.IsSectionLocal(course.DirectoryPath, pagePath);
        try { return PageFrontmatter.CreatedOn(File.ReadAllText(pagePath), sectionNumber, sectionLocal); }
        catch { return null; }
    }

    /// <summary>
    /// The single page with this title, or a refusal. A title matching several
    /// files is never resolved by picking one — publishing the wrong page is
    /// exactly the failure this whole design is built to avoid.
    /// </summary>
    public string Page(Course course, int sectionNumber, string title)
    {
        string wanted = title.Trim();
        if (wanted.Length == 0) throw new AssistRefusal("No page was named.");

        // A path was given rather than a title: honour it, but only inside.
        if (wanted.Contains('/') || wanted.Contains('\\'))
        {
            string direct = PagePaths.ResolveInside(_folder, wanted);
            if (File.Exists(direct) && !PagePaths.IsKeptByUndo(course.DirectoryPath, direct)) return direct;
            if (InTheCourse(course, sectionNumber, wanted) is { } inCourse) return inCourse;
        }

        // Asked for by name, the How I Teach page is never published or
        // hidden — it is never on the site (#340, howITeachPage.notListedAsAPage).
        if (HowITeachPage.IsItsTitle(wanted))
            throw new AssistRefusal(AssistWording.HowITeachIsNeverPublished(course.Code));

        string bare = wanted.EndsWith(".md", StringComparison.OrdinalIgnoreCase) ? wanted[..^3] : wanted;
        var matches = PagePaths.MarkdownPages(course.DirectoryPath, sectionNumber)
            .Where(p => ListsAsAPage(course, p))
            .Where(p => string.Equals(System.IO.Path.GetFileNameWithoutExtension(p), bare,
                                      StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (matches.Count == 1) return matches[0];
        if (matches.Count == 0)
            throw new AssistRefusal(AssistWording.NoPageCalled(
                course.Code, sectionNumber.ToString(System.Globalization.CultureInfo.InvariantCulture), wanted));
        throw new AssistRefusal(
            $"{course.Code} Section {sectionNumber} has {matches.Count} pages called “{wanted}” — " +
            Humanize(matches.Select(Relative)) + ". Say which one you mean.");
    }

    /// <summary>
    /// A page named by its place in the COURSE — <c>section1/All Classes/Unit
    /// 2, Day 3</c>, the shape the Section menu sends (#489, the plan's finding
    /// 0.8): every shipped course has five to nine <c>_DUPLICATE ME</c> pages,
    /// which a bare name refuses as ambiguous. Resolved INSIDE the course only;
    /// a <c>section&lt;M&gt;/</c> prefix naming another section is no page
    /// here; the How I Teach page is refused as it is by name, and only a page
    /// this section lists is answered (the plan review's M3). Null for no such
    /// page, so the caller's own refusal stands.
    /// </summary>
    private static string? InTheCourse(Course course, int sectionNumber, string wanted)
    {
        string relative = wanted.Replace('\\', '/').Trim('/');
        string first = relative.Split('/')[0];
        if (System.Text.RegularExpressions.Regex.IsMatch(first, @"^section\d+$", System.Text.RegularExpressions.RegexOptions.IgnoreCase)
            && !string.Equals(first, $"section{sectionNumber}", StringComparison.OrdinalIgnoreCase))
            return null;
        string withExtension = relative.EndsWith(".md", StringComparison.OrdinalIgnoreCase) ? relative : relative + ".md";
        string full;
        try { full = Path.GetFullPath(PagePaths.ResolveInside(course.DirectoryPath, withExtension)); }
        catch (OutsideWorkspaceException) { return null; }
        if (!File.Exists(full)) return null;
        // Kept by Undo (#1068): the ordinary "no page called", never the How I Teach sentence.
        if (PagePaths.IsKeptByUndo(course.DirectoryPath, full)) return null;
        if (HowITeachPage.IsItsTitle(Path.GetFileNameWithoutExtension(full)) || !ListsAsAPage(course, full))
            throw new AssistRefusal(AssistWording.HowITeachIsNeverPublished(course.Code));
        return PagePaths.MarkdownPages(course.DirectoryPath, sectionNumber)
            .FirstOrDefault(page => string.Equals(Path.GetFullPath(page), full, StringComparison.OrdinalIgnoreCase));
    }

    public string ReadPage(Course course, int sectionNumber, string title) =>
        File.ReadAllText(Page(course, sectionNumber, title));

    // ---- Planning --------------------------------------------------------

    /// <summary>
    /// Words that mean every page and name none (#352 / mac #197): a closed
    /// list, held equal to <c>assist-cases.json</c> -> <c>pagesNamingNoPage.everyPageWords</c>.
    /// </summary>
    internal static readonly string[] EveryPageWords =
        { "all", "everything", "all pages", "every page", "all of them", "all of those", "*" };

    private static bool IsAnEveryPageWord(string name) =>
        EveryPageWords.Contains(name.Trim().ToLowerInvariant(), StringComparer.Ordinal);

    /// <summary>
    /// Whether a name given with its folder is a place Undo kept, read from the
    /// course folder or from the working folder. Asked of the words alone: the
    /// page need not be there.
    /// </summary>
    private bool NamesAPlaceKeptByUndo(Course course, string place)
    {
        foreach (string root in new[] { course.DirectoryPath, _folder })
        {
            try
            {
                string full = Path.GetFullPath(Path.Combine(root, place.Replace('\\', '/') + ".md"));
                if (PagePaths.IsKeptByUndo(course.DirectoryPath, full)) return true;
            }
            catch (Exception error) when (error is ArgumentException or NotSupportedException or IOException)
            {
                // Not a place Windows can name: the name is read as it was before.
            }
        }
        return false;
    }

    private static bool SectionHasAPageCalled(Course course, int section, string name) =>
        PagePaths.MarkdownPages(course.DirectoryPath, section)
                 .Any(path => !PagePaths.IsKeptByUndo(course.DirectoryPath, path) && string.Equals(Path.GetFileNameWithoutExtension(path), name.Trim(),
                                            StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Something the teacher can type next: "Publish" or "Hide" and the
    /// LOWEST unit that has class pages, in the course's own word; failing
    /// that, the first page.
    /// </summary>
    private static string ExampleOfWhichPages(Course course, int section, bool hiding)
    {
        string verb = hiding ? "Hide" : "Publish";
        string unitWord = course.Configuration.UnitWord;
        var titles = PagePaths.MarkdownPages(course.DirectoryPath, section)
            .Where(path => ListsAsAPage(course, path))
            .Select(path => Path.GetFileNameWithoutExtension(path))
            .ToList();
        // A numbered course has no units (#274): its FIRST class page instead,
        // built from the course's own word — "Publish Week 1".
        var naming = course.Configuration.Naming;
        if (naming.IsNumbered)
        {
            var numbers = titles.Select(title => naming.Parse(title)?.Day).OfType<int>().ToList();
            if (numbers.Count > 0) return $"{verb} {naming.Title(1, numbers.Min())}";
        }
        var units = naming.IsNumbered ? new List<int>() : titles
            .Select(title => System.Text.RegularExpressions.Regex.Match(title,
                "^" + System.Text.RegularExpressions.Regex.Escape(unitWord) + @" (\d+), ",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            .Where(match => match.Success)
            .Select(match => int.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture))
            .ToList();
        if (units.Count > 0) return $"{verb} {unitWord} {units.Min()}";
        string? first = titles.OrderBy(title => title, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
        return first is null ? verb : $"{verb} {first}";
    }

    /// <summary>The trail line for #197: the act and the word or HOW MANY, never the names.</summary>
    private static void NoteNamedNoPage(string course, int section, string what) =>
        Plantoir.Core.Scripting.ActivityTrail.Note(
            Plantoir.Core.Scripting.ActivityTrail.Event.AssistantNamedNoPage,
            "the assistant named no page it could find: " + what + "; nothing was changed", course, section);

    /// <summary>
    /// Work out what publishing (or hiding) these pages would do, without
    /// touching anything. This is what the teacher confirms.
    ///
    /// Takes a LIST, and takes any page — not just a class page. Both of those
    /// came out of a real session that the single-class-page version could not
    /// express:
    ///
    /// * Hiding 25 classes meant 25 calls, each one republishing the site: 26
    ///   deploys for what is logically one change. Batching is not a
    ///   convenience here, it is the difference between usable and not.
    /// * A safety contract linked from BOTH the first class (which must stay
    ///   up) and a later one (which must come down) made the task
    ///   unsatisfiable: following links took it down, and nothing could
    ///   put just that page back. Being able to name any page directly
    ///   dissolves it. That shape — a shared page reachable from several
    ///   classes — is the normal shape of a course, not an edge case.
    ///
    /// <para><b>Links are ALWAYS followed, in both directions (#420).</b> A
    /// publish takes every page the named pages link to, transitively,
    /// stopping at a class; an unpublish takes a linked page only when nothing
    /// students can still see needs it (<c>shared-rules.json</c> →
    /// <c>followingLinks</c>). There is no argument for it: Windows used to
    /// take an <c>includeLinked</c> flag that defaulted to false, so a
    /// model's publish that left it out published a page whose links led to
    /// pages students could not see — the one thing the contract says
    /// publishing must never do. The mac removed the flag for the same reason
    /// (<c>toolSchemas.departures.absentHere</c>: it asked the MODEL how far a
    /// publish should reach).</para>
    /// </summary>
    public PublishPlan PlanPublish(
        string courseCode, int sectionNumber, IReadOnlyList<string> pageTitles,
        bool draft = false, bool publishes = true,
        DateOnly? onOrAfter = null, DateOnly? before = null)
    {
        var course = Course(courseCode);
        int section = Section(course, sectionNumber);

        // A list that is NOTHING BUT words meaning every page names no page
        // (#352 / mac #197). Asked of the section FIRST: a page really titled
        // "All" is a page, whatever it is called.
        var givenNames = pageTitles.Select(title => title.Trim()).Where(title => title.Length > 0).ToList();
        if (givenNames.Count > 0 && givenNames.All(IsAnEveryPageWord) &&
            !givenNames.Any(name => SectionHasAPageCalled(course, section, name)))
        {
            if (onOrAfter is null && before is null)
            {
                NoteNamedNoPage(course.Code, section,
                    $"the list was only the word \u201c{givenNames[0].ToLowerInvariant()}\u201d");
                string example = ExampleOfWhichPages(course, section, hiding: draft);
                throw new AssistRefusal(draft
                    ? AssistWording.EveryPageIsNotAPageToHide(example)
                    : AssistWording.EveryPageIsNotAPageToPublish(example));
            }
            pageTitles = Array.Empty<string>();
            givenNames.Clear();
        }

        if (pageTitles.Count == 0 && onOrAfter is null && before is null)
            throw new AssistRefusal("No page was named, and no dates were given to choose classes by.",
                course.Configuration.ClassNoun == ClassNoun.Meeting ? AssistWording.NothingNamedForAMeeting : null);

        // An OPEN-ENDED publish (every class from a day to the end of the
        // course) is refused. The mac's rule, and why it is code rather than
        // a sentence in a tool description is in doc 10: a typo'd "publsh
        // tomorows class" chose exactly this 10 times in 10, which would have
        // put the rest of the term in front of students. An open-ended
        // UNPUBLISH is allowed: it hides work rather than exposing it.
        // In the contract's words since #436 (mac #412: wording.openEndedPublishRefused).
        if (!draft && pageTitles.Count == 0 && onOrAfter is { } openFrom && before is null)
            throw new AssistRefusal(AssistWording.OpenEndedPublishRefused(DateText.Iso(openFrom)));
        if (onOrAfter is { } from && before is { } until && until <= from)
            throw new AssistRefusal(
                AssistWording.NoClassBetweenTheseDays(DateText.Iso(from), DateText.Iso(until), ClassNoun.Class),
                AssistWording.NoClassBetweenTheseDays(DateText.Iso(from), DateText.Iso(until), course.Configuration.ClassNoun));

        bool isDraft = draft;
        bool isPublish = !draft;

        var problems = new List<string>();
        var protectedPaths = isDraft
            ? ProtectedFromHiding(course, section)
            : new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // Read all markdown pages in the section — never the How I Teach
        // page, which no publish can put on the site (#340), nor what Undo kept (#1068).
        var allMarkdown = PagePaths.MarkdownPages(course.DirectoryPath, section)
            .Where(page => ListsAsAPage(course, page)).ToList();
        // Every page is keyed by its PATH (#420 review R5). Two pages can share
        // a file name — every folder's landing page is index.md — and keying
        // the walk by file name made publishing one of them follow the OTHER
        // one's links: more published than the plan could show. Now that a
        // publish always follows links, that is the damaging direction.
        var pagesList = new List<PlannedPage>();
        var pagesByTitle = new Dictionary<string, PlannedPage>(StringComparer.OrdinalIgnoreCase);
        var pagesByPath = new Dictionary<string, PlannedPage>(StringComparer.OrdinalIgnoreCase);

        var leftOut = new HashSet<string>(StringComparer.OrdinalIgnoreCase);   // paths
        foreach (string p in allMarkdown)
        {
            if (Plan(course, section, p, isDraft, viaLink: false) is not { } planned)
            {
                leftOut.Add(Relative(p));
                continue;
            }
            pagesList.Add(planned);
            pagesByPath[planned.RelativePath] = planned;
            if (!pagesByTitle.ContainsKey(planned.Title))
                pagesByTitle[planned.Title] = planned;
        }

        // Two pages a teacher would read by the same name are named WITH their
        // folder on the plan, in the contract's one shape (startOfYear.wording
        // .pageNameInFolder: “{page}” (in {folder})), names compared trimmed,
        // ignoring case, in one Unicode form — as start of year compares them.
        foreach (var group in pagesList.GroupBy(p => ComparableName(p.DisplayTitle)).Where(g => g.Count() > 1))
            foreach (var page in group.ToList())
            {
                var withFolder = page with { Folder = FolderOf(course, page) };
                pagesList[pagesList.IndexOf(page)] = withFolder;
                pagesByPath[page.RelativePath] = withFolder;
                if (ReferenceEquals(pagesByTitle.GetValueOrDefault(page.Title), page)) pagesByTitle[page.Title] = withFolder;
            }

        // Build link graph and referrers, by path.
        var linksFrom = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        var referrers = new Dictionary<string, List<PlannedPage>>(StringComparer.OrdinalIgnoreCase);

        foreach (var page in pagesList)
        {
            string fullPath = PagePaths.ResolveInside(_folder, page.RelativePath);
            if (ReadPlanned(fullPath) is not { } text) continue;
            var targets = new List<string>();
            foreach (var resolution in WikiLinks.Resolve(WikiLinks.PageLinks(text), course.DirectoryPath, section, fullPath))
            {
                if (resolution.Problem is { } prob)
                {
                    if (!problems.Contains(prob)) problems.Add(prob);
                    continue;
                }
                if (resolution.Outcome == LinkOutcome.Resolved && resolution.Path != null)
                {
                    string target = Relative(Path.GetFullPath(resolution.Path));
                    if (pagesByPath.ContainsKey(target) && !targets.Contains(target, StringComparer.OrdinalIgnoreCase))
                        targets.Add(target);
                }
            }
            linksFrom[page.RelativePath] = targets;
            foreach (var target in targets)
            {
                if (!referrers.TryGetValue(target, out var list))
                {
                    list = new List<PlannedPage>();
                    referrers[target] = list;
                }
                if (!list.Any(r => string.Equals(r.RelativePath, page.RelativePath, StringComparison.OrdinalIgnoreCase)))
                    list.Add(page);
            }
        }

        // Identify named pages
        var named = new List<PlannedPage>();
        var unknownNames = new List<string>();
        var chosen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);   // paths

        foreach (string title in pageTitles)
        {
            string wanted = title.Trim();
            if (wanted.Length == 0) continue;
            if (HowITeachPage.IsItsTitle(wanted))
            {
                problems.Add(AssistWording.HowITeachIsNeverPublished(course.Code));
                continue;
            }

            // Expand a whole unit if the title is like "Unit 4" - in the
            // course's OWN word, so "publish Module 4" is understood at all.
            // Reading only the literal "Unit" does not refuse: it matches
            // nothing, the request quietly names no pages, and the teacher is
            // told their unit is empty. The mac shipped exactly that for a few
            // hours; it is the input half of this feature and the half that
            // fails silently.
            string unitWord = course.Configuration.UnitWord;
            if (PublishPlan.UnitNamed(wanted, course.Configuration.Naming) is { } unitNum)
            {
                var unitPages = pagesList.Where(p => p.IsClassPage &&
                    p.Title.StartsWith($"{unitWord} {unitNum},", StringComparison.OrdinalIgnoreCase)).ToList();
                var ordered = isDraft ? unitPages.OrderByDescending(p => p.Title) : unitPages.OrderBy(p => p.Title);
                foreach (var up in ordered)
                {
                    if (chosen.Add(up.RelativePath)) named.Add(up);
                }
                continue;
            }

            string bare = wanted.EndsWith(".md", StringComparison.OrdinalIgnoreCase) ? wanted[..^3] : wanted;

            // A PATH names exactly one page — the answer to "which one?" below.
            // Read from the working folder (the way the refusal lists them),
            // then from the course folder.
            PlannedPage? byPath = null;
            if (bare.Contains('/') || bare.Contains('\\'))
            {
                bool isLeftOut = false;
                foreach (string root in new[] { _folder, course.DirectoryPath })
                {
                    try
                    {
                        string rel = Relative(Path.GetFullPath(Path.Combine(root, bare.Replace('\\', '/') + ".md")));
                        if (pagesByPath.TryGetValue(rel, out byPath)) break;
                        isLeftOut |= leftOut.Contains(rel);
                    }
                    catch { }
                }
                // A place inside a folder Undo kept names no page (#1068,
                // keptByUndoOffTheWebsite.askedForByName): never the ordinary
                // page of the same name. Nor does a page that is not UTF-8 (#1187).
                if (byPath is null && (isLeftOut || NamesAPlaceKeptByUndo(course, bare)))
                {
                    unknownNames.Add(wanted);
                    continue;
                }
                if (byPath is null)
                    bare = Path.GetFileNameWithoutExtension(bare.Replace('\\', '/').Split('/')[^1]);
            }

            // By file name, then by the name the teacher sees, then — the answer
            // to "which one?" — by a name with its folder, in the contract's
            // shape: “Notes” (in section1). More than one page answering to the
            // name is ASKED about, never guessed: the walk would follow
            // whichever page it picked (#420 review R5).
            var inFolder = System.Text.RegularExpressions.Regex.Match(bare, @"^[“""]?(?<page>.+?)[”""]? \(in (?<folder>[^)]+)\)$");
            var candidates = byPath is not null ? new List<PlannedPage> { byPath }
                : pagesList.Where(p => string.Equals(p.Title, bare, StringComparison.OrdinalIgnoreCase)).ToList();
            if (candidates.Count == 0)
                candidates = pagesList.Where(p => ComparableName(p.DisplayTitle) == ComparableName(bare)).ToList();
            if (candidates.Count == 0 && inFolder.Success)
                candidates = pagesList.Where(p =>
                        (ComparableName(p.DisplayTitle) == ComparableName(inFolder.Groups["page"].Value)
                         || ComparableName(p.Title) == ComparableName(inFolder.Groups["page"].Value))
                        && ComparableName(FolderOf(course, p)) == ComparableName(inFolder.Groups["folder"].Value)).ToList();
            if (candidates.Count > 1)
            {
                // shared-rules.json → publishPlanNaming (#436, mac #425): one
                // line per page, "• " + pageNameInFolder + " — " + its folder
                // and file name joined by "/". The folder/name is "the name at
                // the end" the sentence asks for: on a FILE-name collision
                // every bare name is the same, so asking again with one would
                // ask the same question again; given back, folder/name fits
                // that page alone (the by-path reading above). Windows first
                // listed bare names when the shown titles differed — that
                // shape is gone (it settled bundle 10's `decision` wrinkle).
                throw new AssistRefusal(AssistWording.MorePagesThanOneAreCalled(course.Code, section.ToString(), bare) + "\n" +
                    string.Join("\n", candidates.Select(c => "• " +
                        StartOfYearWording.PageNameInFolder(c.DisplayTitle, FolderOf(course, c)) +
                        " — " + FolderAndName(course, c))));
            }
            if (candidates.Count == 0)
            {
                unknownNames.Add(wanted);
                continue;
            }

            var matchedPage = candidates[0];
            string full = Path.GetFullPath(PagePaths.ResolveInside(_folder, matchedPage.RelativePath));
            if (isDraft && protectedPaths.Contains(full))
            {
                problems.Add($"“{matchedPage.Title}” is never hidden — " +
                             "it is an index page or something Key Links points at. Left published.");
                continue;
            }
            if (chosen.Add(matchedPage.RelativePath)) named.Add(matchedPage);
        }

        // Every name given matched nothing: not a stray word in a mixed list,
        // but the whole list (#352 / mac #197). This used to fall through to
        // "Nothing needed changing.", success about a request that did
        // nothing. A unit that expanded to no pages, or a page that is never
        // hidden, is not an unknown name and keeps its own answer.
        if (givenNames.Count > 0 && named.Count == 0 && unknownNames.Count == givenNames.Count)
        {
            NoteNamedNoPage(course.Code, section,
                unknownNames.Count == 1 ? "1 name matched no page" : $"{unknownNames.Count} names matched no page");
            throw new AssistRefusal(NoPageNamed(course.Code, section, unknownNames));
        }

        // Dates choose classes IN CODE. A teacher's "every class from the 15th
        // onwards" is a comparison, and comparisons are exactly what a model
        // should never be doing on a teacher's behalf — the whole design moves
        // that work here.
        if (pageTitles.Count == 0 && (onOrAfter is not null || before is not null))
        {
            int dateMatched = 0;
            foreach (var page in pagesList.Where(p => p.IsClassPage))
            {
                if (page.Date is not { } date) continue;
                if (onOrAfter is { } start && date < start) continue;
                if (before is { } end && date >= end) continue;
                dateMatched++;
                if (chosen.Add(page.RelativePath)) named.Add(page);
            }
            if (dateMatched == 0 && named.Count == 0)
                problems.Add($"No class in {course.Code} Section {section} falls in that date range.");
        }

        // Paths: every page titled Key Links, and what this section's links to.
        var mustStay = new HashSet<string>(
            pagesList.Where(p => string.Equals(p.Title, "Key Links", StringComparison.OrdinalIgnoreCase)).Select(p => p.RelativePath),
            StringComparer.OrdinalIgnoreCase);
        if (pagesByTitle.TryGetValue("Key Links", out var klPage) && linksFrom.TryGetValue(klPage.RelativePath, out var klTargets))
        {
            foreach (var t in klTargets) mustStay.Add(t);
        }

        var linked = new List<PlannedPage>();
        var stoppedAt = new List<PlannedPage>();
        var kept = new List<PlannedKept>();
        int protectedLinked = 0;

        if (isDraft) // unpublishing
        {
            var goingDown = new HashSet<string>(named.Select(p => p.RelativePath), StringComparer.OrdinalIgnoreCase);
            bool foundMore = true;
            while (foundMore)
            {
                foundMore = false;
                var candidates = new List<PlannedPage>();
                foreach (var path in goingDown)
                {
                    if (linksFrom.TryGetValue(path, out var targets))
                    {
                        foreach (var target in targets)
                        {
                            if (pagesByPath.TryGetValue(target, out var targetPage))
                                candidates.Add(targetPage);
                        }
                    }
                }

                foreach (var candidate in candidates)
                {
                    if (goingDown.Contains(candidate.RelativePath)) continue;
                    string? reason = ReasonToKeep(candidate, mustStay, referrers, goingDown, course);
                    if (reason != null) continue;
                    goingDown.Add(candidate.RelativePath);
                    linked.Add(candidate with { ViaLink = true });
                    foundMore = true;
                }
            }

            var keptSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var sweepCandidates = new List<PlannedPage>();
            foreach (var path in goingDown)
            {
                if (linksFrom.TryGetValue(path, out var targets))
                {
                    foreach (var target in targets)
                    {
                        if (pagesByPath.TryGetValue(target, out var targetPage))
                            sweepCandidates.Add(targetPage);
                    }
                }
            }

            foreach (var candidate in sweepCandidates)
            {
                // REPORTING, deliberately left collapsed: this feeds the
                // "N linked pages stay visible" sentence, and a page whose
                // flag cannot be read is counted among them. Erring towards
                // mentioning a page costs a teacher a second look; the sites
                // that decide to SKIP A WRITE are the ones that require
                // VisibilityIsCertain. The mac collapses here too.
                if (!candidate.IsVisibleToStudents) continue;
                // A page that IS going down is not "staying" -- two classes
                // named together link to each other, and the second must not
                // be reported as kept because it is a class (#342).
                if (goingDown.Contains(candidate.RelativePath)) continue;
                string? reason = ReasonToKeep(candidate, mustStay, referrers, goingDown, course);
                if (reason != null && keptSeen.Add(candidate.RelativePath))
                {
                    kept.Add(new PlannedKept(candidate, reason));
                    // A class has its own line ("stays visible, because it is
                    // a class of its own") and no count: the protected
                    // sentence below says index pages, curriculum and Key
                    // Links, and a class among them would make it false
                    // (#342 / mac #201). A page another page still links to
                    // has its own line too, naming that page, as on the mac
                    // (#1031).
                    if (!reason.Contains("still links to it") && reason != ClassOfItsOwn)
                        protectedLinked++;
                }
            }

            if (protectedLinked > 0)
                problems.Add($"{protectedLinked} linked page{(protectedLinked == 1 ? " was" : "s were")} left published: " +
                             "index pages, the curriculum, and the pages Key Links points at are never hidden.");
        }
        else // publishing: ALWAYS takes what the pages link to (#420)
        {
            var seenLinked = new HashSet<string>(named.Select(p => p.RelativePath), StringComparer.OrdinalIgnoreCase);
            var queue = new Queue<PlannedPage>(named);
            while (queue.Count > 0)
            {
                var cur = queue.Dequeue();
                if (linksFrom.TryGetValue(cur.RelativePath, out var targets))
                {
                    foreach (var target in targets)
                    {
                        if (pagesByPath.TryGetValue(target, out var targetPage))
                        {
                            if (seenLinked.Add(targetPage.RelativePath))
                            {
                                if (!targetPage.IsClassPage)
                                {
                                    linked.Add(targetPage with { ViaLink = true });
                                    queue.Enqueue(targetPage);
                                }
                                else
                                {
                                    // The stop (#173): neither published
                                    // nor walked through, and named to the
                                    // teacher (#203).
                                    stoppedAt.Add(targetPage);
                                }
                            }
                        }
                    }
                }
            }
        }

        var changes = new List<PlannedChange>();
        var alreadyRight = new List<PlannedPage>();

        // "Already right" has to be a CONFIDENT reading on both lists. A page
        // whose flag this app will not read REPORTS as visible, and dropping it
        // into the already-right list would tell the teacher it was published
        // while the build went on holding it back — the residue this reader
        // exists to close (issue #140).
        foreach (var page in named)
        {
            if (page.IsVisibleToStudents == isPublish && page.VisibilityIsCertain)
            {
                alreadyRight.Add(page);
            }
            else
            {
                changes.Add(new PlannedChange(page, page.FrontmatterKey, WasVisible: page.IsVisibleToStudents, WillBeVisible: isPublish, BecauseLinked: false));
            }
        }

        foreach (var page in linked)
        {
            if (page.IsVisibleToStudents == isPublish && page.VisibilityIsCertain)
            {
                // #617 (the mac's #607): an already-visible curriculum page the
                // walk reached is not listed as "already visible" when
                // publishing; a class citing six expectations listed six rows
                // above the ones a teacher needs to read. Only this list: a
                // HIDDEN curriculum page is still a change below, and a NAMED
                // one is in `named` and stays listed. documentation/10 → "A
                // curriculum page the walk reaches is not "already visible" (#607)".
                if (isPublish && IsCurriculumPage(course, page)) continue;
                if (!named.Any(n => string.Equals(n.RelativePath, page.RelativePath, StringComparison.OrdinalIgnoreCase)))
                    alreadyRight.Add(page);
            }
            else
            {
                changes.Add(new PlannedChange(page, page.FrontmatterKey, WasVisible: page.IsVisibleToStudents, WillBeVisible: isPublish, BecauseLinked: true));
            }
        }

        // Every page asked for and right already, before the curriculum pages
        // are left out of the card (#1068).
        var foundRight = named.Concat(linked).Where(page => page.IsVisibleToStudents == isPublish && page.VisibilityIsCertain)
                              .DistinctBy(page => page.RelativePath, StringComparer.OrdinalIgnoreCase).ToList();

        // #308 (the mac's #186): ask the REAL writer now whether it can write
        // each change. A page whose settings have no column-0 place for the
        // new line is declined at the write, so promising it on the card —
        // or answering "already hidden" about it — would be the lie #186 was
        // about. Declined pages leave Changes and are named instead.
        var cannotBeAddedTo = new List<PlannedPage>();
        changes.RemoveAll(change =>
        {
            if (!WriterDeclines(change.Page.RelativePath, change.Key, draft: !change.WillBeVisible, section)) return false;
            cannotBeAddedTo.Add(change.Page);
            return true;
        });

        // A declined page stays exactly as it is, so the plan must not treat it
        // as published: left out here, the front page and the dates a class
        // brings are worked out from its CURRENT state (#308 review N-a — the
        // card could otherwise point the front page at a class that stays
        // hidden; the mac decides the landing page from what is visible).
        var allPlannedPages = WithoutDeclined(named.Concat(linked), cannotBeAddedTo);
        var inherited = InheritedDates(course, section, allPlannedPages, isDraft);

        var dateMoves = new List<PlannedDateMove>();
        foreach (var date in inherited)
        {
            if (pagesByPath.TryGetValue(date.RelativePath, out var p))
            {
                string introducingTitle = p.DisplayTitle;
                // Find introducing class title
                if (referrers.TryGetValue(p.RelativePath, out var refs))
                {
                    var introducingClass = refs.Where(r => r.IsClassPage && r.Date == date.New).FirstOrDefault();
                    if (introducingClass != null) introducingTitle = introducingClass.DisplayTitle;
                }
                dateMoves.Add(new PlannedDateMove(p, date.Current, date.New, introducingTitle));
            }
        }

        var changingPages = changes.Select(c => c.Page with { Draft = !c.WillBeVisible }).ToList();
        var index = IndexChangeFor(course, section, allPlannedPages, inherited);
        var dangling = DanglingAfter(course, section, allPlannedPages);

        return new PublishPlan
        {
            FromTheMenu = SpeaksFromTheMenu,
            CourseCode = course.Code,
            SectionNumber = section,
            Publishes = isPublish,
            UnknownNames = unknownNames,
            NamedPages = named,
            Changes = changes,
            AlreadyRight = alreadyRight,
            PagesFoundRight = foundRight,
            Kept = kept,
            DateMoves = dateMoves,
            Destination = DestinationOf(course),
            Pages = changingPages,
            Problems = problems,
            InheritedDates = inherited,
            Index = index,
            Dangling = dangling,
            StoppedAtClasses = stoppedAt,
            CannotBeAddedTo = cannotBeAddedTo,
        };
    }

    /// <summary>
    /// The planned pages less the ones the writer declined, matched by PATH
    /// (#422): two pages can share a file name — two folders' <c>index.md</c>,
    /// a shared page and a section page — and matching by title took the
    /// other one out too, so the front page and the dangling-link warning
    /// were worked out as if it stayed as it was.
    /// </summary>
    /// <summary>The folder a planned page sits in, from the course folder ("Labs", "section1/All Classes").</summary>
    /// <summary>
    /// <see cref="PagePaths.IsCurriculum(Course, string)"/> for a planned page, whose
    /// <c>RelativePath</c> is from the WORKING folder and so is resolved first
    /// (#615, #617). A page that cannot be resolved is not curriculum.
    /// </summary>
    private bool IsCurriculumPage(Course course, PlannedPage page)
    {
        try { return PagePaths.IsCurriculum(course, PagePaths.ResolveInside(_folder, page.RelativePath)); }
        catch (OutsideWorkspaceException) { return false; }
    }

    private string FolderOf(Course course, PlannedPage page)
    {
        string full = Path.GetFullPath(PagePaths.ResolveInside(_folder, page.RelativePath));
        string folder = Path.GetRelativePath(course.DirectoryPath, Path.GetDirectoryName(full)!).Replace('\\', '/');
        return folder == "." ? course.Code : folder;
    }

    /// <summary>
    /// A page's folder and file name joined by "/", relative to its course and
    /// without ".md" — "Concepts/Notes", "section1/All Classes/Notes"
    /// (<c>publishPlanNaming</c>). Read back by the planner's by-path reading.
    /// </summary>
    private string FolderAndName(Course course, PlannedPage page)
    {
        string full = Path.GetFullPath(PagePaths.ResolveInside(_folder, page.RelativePath));
        string relative = Path.GetRelativePath(course.DirectoryPath, full).Replace('\\', '/');
        return relative.EndsWith(".md", StringComparison.OrdinalIgnoreCase) ? relative[..^3] : relative;
    }

    /// <summary>A name as the contract compares names: trimmed, ignoring case, in one Unicode form.</summary>
    private static string ComparableName(string name) =>
        name.Trim().Normalize(System.Text.NormalizationForm.FormC).ToLowerInvariant();

    internal static List<PlannedPage> WithoutDeclined(IEnumerable<PlannedPage> planned, IEnumerable<PlannedPage> declined)
    {
        var declinedPaths = new HashSet<string>(declined.Select(p => PathKey(p.RelativePath)), StringComparer.OrdinalIgnoreCase);
        return planned.Where(p => !declinedPaths.Contains(PathKey(p.RelativePath))).ToList();

        static string PathKey(string relative) => relative.Replace('\\', '/');
    }

    /// <summary>
    /// Whether <see cref="PageFrontmatter.SetDraft"/> would decline this page
    /// for want of a column-0 place for the key (#308). A page that cannot be
    /// read is not "declined" here: the write reports it the way it always has.
    /// </summary>
    private bool WriterDeclines(string relativePath, string key, bool draft, int section)
    {
        try
        {
            return ReadPlanned(PagePaths.ResolveInside(_folder, relativePath)) is { } text
                && PageFrontmatter.SetDraft(text, key, draft, section).Edit.NoRoomForAKey;
        }
        catch { return false; }
    }

    /// <summary>
    /// The trail's count of pages a write left as they were (#308,
    /// <c>page settings left as they were</c>) — never which pages, and nothing
    /// when the count is 0.
    /// </summary>
    private static void NoteSettingsLeftAsTheyWere(string act, int pages, string courseCode, int section)
    {
        if (pages <= 0) return;
        ActivityTrail.Note(ActivityTrail.Event.PageSettingsLeftAsTheyWere,
            ActivityTrail.PageSettingsLeftAsTheyWereLine(act, pages), courseCode, section);
    }

    /// <summary>The reason an unpublish leaves a linked class up (#342 / mac #201).</summary>
    internal const string ClassOfItsOwn = "it is a class of its own.";

    /// <summary>
    /// <see cref="ClassOfItsOwn"/> in a club, for what the TEACHER reads — the
    /// Section menu's plan table (#548) and the plan's card (#556): the planner
    /// records the class form, which is what the model reads;
    /// <see cref="PublishPlan.ReasonFor"/> says it in the course's noun, as the
    /// mac's <c>finishing(noun:)</c> does.
    /// </summary>
    internal const string MeetingOfItsOwn = "it is a meeting of its own.";

    /// <summary>The reason an unpublish keeps a page in the section's Key Links.</summary>
    internal const string KeptBecauseInKeyLinks = AssistWording.StaysInKeyLinks;

    private string? ReasonToKeep(
        PlannedPage page,
        HashSet<string> mustStay,
        Dictionary<string, List<PlannedPage>> referrers,
        HashSet<string> goingDown,
        Course course)
    {
        if (page.IsFolderIndex)
            return AssistWording.StaysAsAFoldersLandingPage;
        if (mustStay.Contains(page.RelativePath))
            return KeptBecauseInKeyLinks;
        // RelativePath is from the WORKING folder, so it is resolved first or
        // the predicate would read it against the process's working directory
        // (#615). Folder segments only: a page merely CALLED "Curriculum …" in
        // an ordinary folder goes down like any other.
        if (IsCurriculumPage(course, page))
            return AssistWording.StaysAsACurriculumPage;
        // An unpublish never takes a class down by following a link, and does
        // not walk into one (#342 / mac #201, mirroring #173's publish stop).
        // After the curriculum check and BEFORE the referrer test: the order
        // is pinned on the mac -- a class in Key Links keeps its Key Links
        // reason, and a class a visible page links to gets THIS reason.
        if (page.IsClassPage)
            return ClassOfItsOwn;
        if (PageStillLinking(page, referrers, goingDown) is { } referrer)
            return AssistWording.StaysLinkedFrom(referrer.DisplayTitle);
        return null;
    }

    private static PlannedPage? PageStillLinking(
        PlannedPage page,
        Dictionary<string, List<PlannedPage>> referrers,
        HashSet<string> goingDown)
    {
        if (referrers.TryGetValue(page.RelativePath, out var list))
        {
            foreach (var referrer in list)
            {
                if (goingDown.Contains(referrer.RelativePath)) continue;
                if (!referrer.IsVisibleToStudents) continue;
                return referrer;
            }
        }
        return null;
    }

    /// <summary>
    /// The pages one page links to, adding any unresolvable links to
    /// <paramref name="problems"/> once each.
    /// </summary>
    private List<string> Links(Course course, int section, string page, List<string> problems)
    {
        var found = new List<string>();
        string? text;
        try { text = ReadPlanned(page); } catch { return found; }
        if (text is null) return found;

        foreach (var resolution in WikiLinks.Resolve(
                     WikiLinks.PageLinks(text), course.DirectoryPath, section, page))
        {
            if (resolution.Problem is { } problem)
            {
                if (!problems.Contains(problem)) problems.Add(problem);
                continue;
            }
            if (resolution.Outcome == LinkOutcome.Resolved) found.Add(resolution.Path!);
        }
        return found;
    }

    /// <summary>
    /// Pages taking the date of the class that INTRODUCED them.
    ///
    /// The rule is the build's own, and the teacher's: a shared page carries
    /// the date of the earliest class that links to it. So a concept first
    /// used in Unit 2, Day 3 and used again in Unit 2, Day 4 keeps Day 3's
    /// date — publishing Day 4 finds Day 3 is still the earliest linker and
    /// leaves it where it is.
    ///
    /// Taking the EARLIEST linker rather than skipping anything with more than
    /// one is what makes that hold in every case. Skipping would leave a page
    /// that two classes share on whatever date it happened to have — right
    /// only if some earlier publish had already set it, and silently wrong for
    /// a page that was never dated, or whose date came from a copy-paste.
    /// </summary>
    private List<PlannedDate> InheritedDates(
        Course course, int section, IReadOnlyList<PlannedPage> pages, bool draft)
    {
        var inherited = new List<PlannedDate>();
        if (draft) return inherited;   // hiding a class never re-dates anything

        LinkGraph graph;
        try { graph = LinkGraph.Build(course, section); }
        catch { return inherited; }

        var classPaths = new HashSet<string>(
            ClassPages(course, section).Select(Path.GetFullPath), StringComparer.OrdinalIgnoreCase);

        // A page in the published-pages record has been on a site students
        // could reach and KEEPS its date (#392, mac #379; Russell's decision 4):
        // "hidden now" no longer means "never published".
        var publishedBefore = LinksChecklist.PublishedPlaces(course.DirectoryPath, section);

        // Find all targets reachable from named class pages
        var reachableTargets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var named in pages.Where(p => !p.ViaLink))
        {
            string classPath;
            try { classPath = PagePaths.ResolveInside(_folder, named.RelativePath); }
            catch { continue; }
            if (!classPaths.Contains(Path.GetFullPath(classPath))) continue;   // only classes anchor dates

            var queue = new Queue<string>();
            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Path.GetFullPath(classPath) };
            queue.Enqueue(classPath);

            while (queue.Count > 0)
            {
                var cur = queue.Dequeue();
                foreach (string target in graph.TargetsOf(cur))
                {
                    string targetFull = Path.GetFullPath(target);
                    if (!visited.Add(targetFull)) continue;
                    if (classPaths.Contains(targetFull)) continue;   // a class is not material
                    queue.Enqueue(target);
                    reachableTargets.Add(targetFull);
                }
            }
        }

        foreach (string target in reachableTargets)
        {
            // Find earliest class date reaching target
            var q = new Queue<string>();
            var visitedSources = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { target };
            q.Enqueue(target);
            DateOnly? earliest = null;

            while (q.Count > 0)
            {
                var cur = q.Dequeue();
                foreach (string source in graph.SourcesOf(cur))
                {
                    string sourceFull = Path.GetFullPath(source);
                    if (classPaths.Contains(sourceFull))
                    {
                        if (DateOf(course, section, sourceFull) is { } d)
                        {
                            if (earliest is null || d < earliest) earliest = d;
                        }
                    }
                    else
                    {
                        if (visitedSources.Add(sourceFull))
                        {
                            q.Enqueue(source);
                        }
                    }
                }
            }

            if (earliest is not { } owner) continue;

            string place = Path.ChangeExtension(Path.GetRelativePath(course.DirectoryPath, target), null)
                .Replace(Path.DirectorySeparatorChar, '/');
            if (publishedBefore.Contains(LinksChecklist.Key(place))) continue;

            // Already out where students can see it — leave it alone.
            //
            // CERTAINLY out, that is. A page whose flag this app will not read
            // is REPORTED visible, and it is about to be published by the
            // change list; skipping it here would publish it with whatever
            // date it happened to have rather than the day of the class that
            // brought it. So only a confident "visible" skips.
            bool sectionLocal = PagePaths.IsSectionLocal(course.DirectoryPath, target);
            try
            {
                if (ReadPlanned(target) is not { } targetText) continue;
                var visibility = PageFrontmatter.Visibility(targetText, section);
                if (visibility is PageVisibility.Visible or PageVisibility.SaysNothing) continue;
            }
            catch { }

            var current = DateOf(course, section, target);
            if (current == owner) continue; // already on this date

            inherited.Add(new PlannedDate(
                Title: Path.GetFileNameWithoutExtension(target),
                RelativePath: Relative(target),
                FrontmatterKey: PageFrontmatter.CreatedKeyFor(section, sectionLocal),
                Current: current,
                New: owner,
                MeetingNumber: 0));
        }

        return inherited;
    }


    /// <summary>
    /// What the section's front page should say once this plan is applied.
    ///
    /// Computed from the resulting state rather than "whatever we just
    /// published", which is what makes it right in both directions:
    /// publishing an older missed class does not drag the front page
    /// backwards, and hiding the newest one falls back to the previous
    /// without a line of code for the case.
    /// </summary>
    /// <param name="frontPage">Its text, where the caller has it; null reads it, and one that cannot be read is then null too.</param>
    private IndexChange? IndexChangeFor(
        Course course, int section, IReadOnlyList<PlannedPage> pages, IReadOnlyList<PlannedDate> inherited, string? frontPage = null)
    {
        var classPages = ClassPages(course, section);
        if (classPages.Count == 0) return null;

        var drafts = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        foreach (var page in pages)
        {
            try { drafts[Path.GetFullPath(PagePaths.ResolveInside(_folder, page.RelativePath))] = page.Draft; }
            catch { }
        }
        var dates = new Dictionary<string, DateOnly>(StringComparer.OrdinalIgnoreCase);
        foreach (var date in inherited)
        {
            try { dates[Path.GetFullPath(PagePaths.ResolveInside(_folder, date.RelativePath))] = date.New; }
            catch { }
        }

        string? newest = SectionIndex.MostRecentPublished(course, section, classPages, drafts, dates);
        if (newest is null) return null;   // nothing published: leave the front page alone

        string indexPath = SectionIndex.PathFor(course, section);
        string? indexText = frontPage;
        if (indexText is null)
        {
            try { indexText = ReadTheFrontPage(indexPath); }
            catch { return null; }
        }
        if (indexText is null) return null;

        var pointer = PointerFor(course, section, newest);
        DateOnly toDate = DateOf(course, section, newest) ?? default;

        return new IndexChange(
            RelativePath: Relative(indexPath),
            FromClass: SectionIndex.CurrentlyShowing(indexText, pointer.ClassTitles),
            ToClass: pointer.PointAt,
            FromDate: PageFrontmatter.CreatedOn(indexText, section, isSectionLocal: true),
            ToDate: toDate,
            HeadingMissing: !SectionIndex.CanBePointed(indexText, pointer),
            Pointer: pointer);
    }

    /// <summary>
    /// Links a student would meet that lead nowhere, if this plan went ahead.
    ///
    /// Following links one hop is not the same as leaving the site coherent:
    /// publish a class and its concepts, and the curriculum expectations those
    /// concepts point at are still hidden. Rather than expanding the change to
    /// cover them — safe when publishing, dangerous when hiding, since each
    /// extra hop can swallow a page some published class still needs — the
    /// plan reports the consequence and lets the teacher decide.
    /// </summary>
    private List<DanglingLink> DanglingAfter(Course course, int section, IReadOnlyList<PlannedPage> pages)
    {
        LinkGraph graph;
        try { graph = LinkGraph.Build(course, section); }
        catch { return new List<DanglingLink>(); }

        var planned = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        foreach (var page in pages)
        {
            try { planned[Path.GetFullPath(PagePaths.ResolveInside(_folder, page.RelativePath))] = page.Draft; }
            catch { }
        }

        return graph.DanglingLinks(path =>
        {
            string full = Path.GetFullPath(path);
            if (planned.TryGetValue(full, out bool willBeDraft)) return willBeDraft;
            try
            {
                // "Hidden" is the question here, and the file answers the
                // opposite one, so it has to be read in draft terms. REPORTING,
                // so a flag this app will not read collapses to visible.
                return ReadPlanned(full) is { } text && (PageFrontmatter.StoredDraft(text, section) ?? false);
            }
            catch { return false; }
        });
    }

    /// <summary>The section's link graph, for the standalone consistency check.</summary>
    public (LinkGraph Graph, Func<string, bool> IsHidden) Inspect(Course course, int section)
    {
        var graph = LinkGraph.Build(course, section);
        return (graph, path =>
        {
            try
            {
                // "Hidden" is the question here, and the file answers the
                // opposite one, so it has to be read in draft terms. REPORTING,
                // so a flag this app will not read collapses to visible.
                return ReadPlanned(path) is { } text && (PageFrontmatter.StoredDraft(text, section) ?? false);
            }
            catch { return false; }
        }
        );
    }

    /// <summary>Whether a page is one of the section's classes, from where it is; the file is not read.</summary>
    private static bool IsAClassPage(Course course, int section, string pagePath) =>
        // The shared rule (contracts/class-planning.json -> classFolder), against
        // the path relative to the SECTION. This used to test the whole absolute
        // directory string, so a teacher whose working folder was
        // C:\Users\x\Classroom\ made every page in every course a class page;
        // Relative(pagePath) closed that, and PathWithinSection closes the rest
        // of it — see the helper, and the mac's pathWithinSection it mirrors.
        ClassFolderRule.IsClassPage(
            PathWithinSection(course, section, pagePath),
            ClassFolderRule.Names(course.Configuration.ClassFolder, course.Configuration.PerSectionFolders));

    /// <summary>The page as a plan shows it; null for one that is not UTF-8, which no plan changes (#1187).</summary>
    private PlannedPage? Plan(Course course, int section, string pagePath, bool draft, bool viaLink)
    {
        bool sectionLocal = PagePaths.IsSectionLocal(course.DirectoryPath, pagePath);
        string key = PageFrontmatter.PublishKeyFor(section, sectionLocal);
        if (ReadPlanned(pagePath) is not { } text) return null;
        bool isFolderIndex = Path.GetFileName(pagePath).Equals("index.md", StringComparison.OrdinalIgnoreCase);
        bool isClassPage = IsAClassPage(course, section, pagePath);
        // Read the way the BUILT SITE reads it, which is all four keys in build
        // order — never branching on where the page lives, since a page's
        // folder decides which key is WRITTEN and nothing about what it says.
        var visibility = PageFrontmatter.Visibility(text, section);
        return new PlannedPage(
            Title: Path.GetFileNameWithoutExtension(pagePath),
            RelativePath: Relative(pagePath),
            FrontmatterKey: key,
            CurrentValue: PageFrontmatter.StoredDraft(text, section),
            Draft: draft,
            ViaLink: viaLink,
            Date: PageFrontmatter.CreatedOn(text, section, sectionLocal),
            DisplayTitle: PagePaths.DisplayTitle(pagePath, text),
            IsFolderIndex: isFolderIndex,
            IsClassPage: isClassPage,
            IsSectionLocal: sectionLocal,
            VisibilityIsCertain: visibility != PageVisibility.CannotTell);
    }

    /// <summary>
    /// EVERY class taught on a given day, in the section's order, or a refusal
    /// in the contract's words (<c>noClassOnThatDay</c>, #1214).
    ///
    /// "Publish tomorrow's class" is the commonest thing a teacher will ask
    /// for. A day with two classes publishes both, as the mac does, and the
    /// plan lists them before anything changes (ruling 222.4,
    /// <c>class-planning.json</c> → <c>publishingAClassByItsDate</c>); an empty
    /// day is said plainly rather than guessed through.
    /// </summary>
    public IReadOnlyList<string> ClassesOn(Course course, int sectionNumber, DateOnly date)
    {
        var matches = ClassPages(course, sectionNumber)
            .Where(p => DateOf(course, sectionNumber, p) == date)
            .ToList();

        if (matches.Count > 0) return matches;

        if (SpeaksFromTheMenu)
            throw new AssistRefusal(course.Configuration.ClassNoun == ClassNoun.Meeting
                ? AssistWording.NoClassOnFromTheMenuForAMeeting(date, course.Code, sectionNumber.ToString())
                : AssistWording.NoClassOnFromTheMenu(date, course.Code, sectionNumber.ToString()));
        throw new AssistRefusal(
            AssistWording.NoClassOnThatDay(date.DayOfWeek.ToString(), DateText.Iso(date), course.Code, sectionNumber),
            course.Configuration.ClassNoun == ClassNoun.Meeting
                ? AssistWording.NoClassOnThatDayForAMeeting(date.DayOfWeek.ToString(), DateText.Iso(date), course.Code, sectionNumber)
                : null);
    }

    /// <summary>
    /// Rebuild and republish a section, changing no content at all.
    ///
    /// Without this there was no way to ask for a deploy on its own, so a real
    /// session ended up calling publish on a page that happened to need no
    /// changes, purely to trigger a rebuild. That only worked by luck.
    /// </summary>
    /// <summary>
    /// Put a section's built site where students can reach it.
    ///
    /// Deliberately its own operation, never a step inside publishing. The
    /// teacher asked for two things that sound contradictory — that they stay
    /// in control of what students see, and that the assistant be able to
    /// deploy — and the reconciliation is that deploying is never a SIDE
    /// EFFECT. Changing pages rebuilds the preview and stops there; putting it
    /// in front of students takes a separate, deliberate ask.
    /// </summary>
    public async Task<AssistResult> Deploy(string courseCode, int sectionNumber,
                                           IProgress<string>? progress = null,
                                           CancellationToken cancellation = default)
    {
        var course = Course(courseCode);
        // A course kept for reference is never deployed (#241, door 3, the
        // headless deploy): first, before anything else is asked or started.
        if (ReferenceCourse.IsKeptForReference(course))
            throw new AssistRefusal(AssistWording.DeployRefusedForAReferenceCourse(ReferenceCourse.ShownCode(course)));
        int section = Section(course, sectionNumber);
        // Before anything asks whether the course is free, so nothing waits
        // between that answer and the deploy (#1129).
        SavedDeployTokens tokens = await Task.Run(() => ReadTheTokens(course), cancellation);
        // An OUTSIDE deploy goes ahead while a preview is only being served
        // (#436, Russell on mac #433: "if the teacher asks Claude or Codex to
        // deploy, it should be allowed to go ahead, even if a preview is
        // running"); a build, publish or copy still holds it back. What ends
        // the open preview is the deploy's own build: build_site.py's
        // stop_preview_serving runs to completion before it builds, as it does
        // for a deploy set for later, so nothing is left to wait for and
        // nothing is restarted. Read once, here, for the sentence at the end.
        var asker = IsOutside ? WorkLease.Asker.AnOutsideDeploy : WorkLease.Asker.ABuild;
        bool aPreviewWasOpenElsewhere = IsOutside &&
            WorkLease.WhatAnOutsideChangeMeets(_folder, course.Code, section) == WorkLease.OutsideMeeting.AServedPreview;
        RefuseIfAnotherProgramStandsInTheWay(course, section, "an assistant's deploy", asker);

        var destinations = course.Configuration.AllDeployDestinations;

        // A Pages-scoped Cloudflare token cannot list its own account, so the
        // launcher is handed the Account ID with --account, read from
        // AppSettings exactly as the Deploy button and the scheduled run read
        // it (#739). Until #739 this path refused EVERY Cloudflare
        // destination, saved ID or not ("only the app can pass it", 2026-08-13);
        // that was never true of this process, which reads the same settings
        // file, and since #739 made Cloudflare every new course's default it
        // would have left an outside assistant able to schedule a new
        // course's deploy but never to deploy it. The mac had no such refusal.
        //
        // The refusal is now the one every in-app door gives
        // (MultiDestinationDeployRunner.RefusalReason; publishingDestinations
        // → deployTokens.deployGreyed), checked against EVERY destination up
        // front: an account or a token that is short, or a folder not chosen. No trail
        // line here: the event "deploy refused for the Cloudflare Account ID"
        // is for a window that was open, and the contract's own `why` names
        // this path as writing none, as the mac's AssistSiteWork.deploy does.
        //
        // Nothing left to answer headless: a token the store could not be
        // asked about makes deploy.ps1 --non-interactive exit 3 (deployNeedsAnAnswer, below),
        // and a site never deployed there is refused just after this.
        string cloudflareAccount = CurrentCloudflareAccountId().Trim();
        if (MultiDestinationDeployRunner.RefusalReason(destinations, cloudflareAccount, tokens) is { } destinationProblem)
            throw new AssistRefusal(destinationProblem);

        // With no site marker, deploy.py asks what to call the website — a
        // prompt on stdin, which is closed here, so the launcher would die
        // with an unhandled EOFError minutes into a build. Checked for
        // every destination up front, same reasoning as ScheduledDeploy.Problem.
        foreach (var destination in destinations)
        {
            if (destination.Type == "local_folder") continue;
            if (Models.DeployCommand.HasDeployedBefore(section, course, destination.Type)) continue;
            bool isPrimary = destination.Type == course.Configuration.DeployTarget;
            string destinationName = Models.DeployCommand.DestinationDescription(destination);
            throw new AssistRefusal(isPrimary
                ? $"{course.Code} Section {section} has never been deployed to {destinationName}, so deploying it " +
                  "there asks what to call the website — and that can only be answered in Plantoir. Deploy it to " +
                  $"{destinationName} once from there, and I can do it after that."
                : $"{course.Code} Section {section} has never been deployed to {destinationName}, so deploying " +
                  "it there asks what to call that site — and that can only be answered in Plantoir. Deploy it " +
                  "there once from Plantoir, and I can do it after that.");
        }

        // #475, after the deploy's own refusals and before anything runs:
        // classes dated after the next class with no answer on file. Nobody
        // here can be asked, so the deploy is held back until the question
        // has been answered once in the section's window, where the answer
        // is remembered (laterClassesKept). An assistant in another program
        // is told so in the shape of deployNeedsAnAnswer; Plantoir's own
        // assistant, reaching this only with no window to ask in, is told to
        // deploy from the window.
        if (ClassesDatedLater.FlaggedIn(course, section, Today()) is { Count: > 0 } later)
        {
            ActivityTrail.Note(ActivityTrail.Event.LaterClassesHeldADeployBack,
                ClassesDatedLater.HeldBackLine(later.Count, course.Configuration.ClassNoun), course.Code, section);
            var titles = later.Select(page => page.Title).ToList();
            var noun = course.Configuration.ClassNoun;
            throw new AssistRefusal(IsOutside
                ? AssistWording.DeployHasClassesDatedLater(course.Code, section.ToString(), titles)
                : AssistWording.DeployHasClassesDatedLaterAndNoWindow(course.Code, section.ToString(), titles),
                IsOutside
                ? AssistWording.DeployHasClassesDatedLater(course.Code, section.ToString(), titles, noun)
                : AssistWording.DeployHasClassesDatedLaterAndNoWindow(course.Code, section.ToString(), titles, noun));
        }

        using var claim = ClaimTheBuildOrDecline(course, section, "an assistant's deploy", asker);
        // And the publish lease beside it for the whole deploy, as the section
        // page and a deploy set for later hold it (file-formats.json ->
        // workLease.kinds.publish): how Plantoir's windows know this build is a
        // deploy, and grey what waits for one (#991).
        using var deploying = WorkLease.Take(_folder, course.Code, WorkLease.Publishing, section);

        // A front page left refused is changed before the build is judged (#1175, ruling 230.1).
        ChangeTheFrontPageLeftBehind(course.Code, section);

        // Built first only when something asks for it (#799, Russell's ruling
        // on #768: every way of deploying reuses the last build when nothing
        // has changed), as the Deploy button asks, and as the mac's
        // AssistSiteWork.deploy asks BuildFreshness.whyRebuild. deploy.ps1
        // asks again for itself (and reads the toolchain stamp, which this
        // does not), so a reuse here is never the last word.
        string? buildReason = BuildFreshness.WhyRebuild(course, section, BuildOutputLocation.BuildsRootFor(_folder));
        LaunchOutcome? build = null;
        // Before the build (#1071 D2a, as the Deploy button's runner): the
        // fingerprint the stamp records, and the fragments' names, so those
        // the run makes are recorded in the deploy's step.
        string? publishedFingerprint = null;
        try
        {
            var excluded = SectionPublishState.SelfPublishingSubpaths(course.DirectoryPath, destinations);
            publishedFingerprint = SectionPublishState.Fingerprint(course.DirectoryPath, section, excluded);
        }
        catch { /* a fingerprinting failure must never stop the deploy itself */ }
        var fragmentsBefore = UndoDeployRecord.FragmentNames(course.DirectoryPath, section);
        // The builds' report files (#1071 D2c, #1097); none for an outside
        // assistant, whose deploy is no step (Round 27): its builds write as before.
        DeployReports? reports = IsOutside ? null : new DeployReports(_folder, course);
        if (buildReason is not null)
        {
            progress?.Report($"Building Section {section} of {course.Code}…");
            // A DEPLOY's build leg: --for-deploy (#828, mac #729).
            // The in-app assistant's build writes nothing itself (#1071 D2c):
            // its report is held and planned last into the deploy's step.
            PreflightReport? deployPreflight = reports?.ForTheNextRun(0);
            LaunchOutcome ran;
            try
            {
                ran = await _launcher.Run("preview",
                                          PreviewCommand.BuildOnlyArguments(_folder, course.Code, section, forADeploy: true, nonInteractive: true,
                                                                            reportFile: deployPreflight?.FilePath),
                                          _folder, progress, cancellation);
            }
            catch
            {
                deployPreflight?.Finish();
                throw;
            }
            // Held before the file is finished: Hold reads it once.
            deployPreflight?.HoldAfterTheRun(ran.PreflightChangesLine, ran.HeldStepTrailLines);
            deployPreflight?.Finish();
            if (ran.NeededAnAnswer)
                // The build leg's question is the deploy's, not a destination's:
                // no destination was reached (the #132 lesson - keep the legs apart).
                return new AssistResult(false,
                    AppendingFindings(course, section, ran, 
                        AssistWording.DeployNeedsAnAnswer(course.Code, section.ToString())), null);
            // Refused because the section was still being deployed (#467 / mac
            // #439): a refused preview.ps1 --build-only exits 1 like a broken
            // build, so it is asked for FIRST and said as itself. Only the
            // refusal is the mac's answerWhenTheBuildDidNotFinish here: an
            // ordinary build failure keeps its own message, which carries the
            // launcher's output - couldNotBuildBeforeDeploying points at a window
            // this process does not have (#467 plan review, L2).
            if (!ran.Succeeded && FailureExplainer.SectionDeployRefusalOf(ran.Message) is { } buildRefusal)
                return new AssistResult(false,
                    AppendingFindings(course, section, ran,
                        MultiDestinationDeployRunner.RefusalAnswer(course.Code, section.ToString(), buildRefusal).Message),
                    null);
            // A folder of the course that could not be opened (#870): title,
            // reason and advice, in place of all of the sentence below.
            if (!ran.Succeeded && ran.FolderNotOpened is { } folder)
                return new AssistResult(false,
                    AppendingFindings(course, section, ran, folder.Answer(course.Code, section.ToString())), null);
            if (!ran.Succeeded)
                return new AssistResult(false,
                    // What the build said about the folders belongs HERE most of
                    // all: a build that failed because the front page is missing
                    // is the case where the finding is the cause.
                    AppendingFindings(course, section, ran,
                        $"The build failed, so nothing was deployed. {ran.Message}"),
                    null);
            // The build went through: one line, with why (activityTrail.mustRecord
            // -> "site built again before deploying"). deploy.ps1 then finds the
            // build current and writes no second one.
            ActivityTrail.NoteBuiltBeforeDeploying(course.Code, section, buildReason);
            build = ran;
        }

        // Every destination's own deploy — one FAILING does not stop the
        // others, the whole point of a course having more than one.
        //
        // This is a SEPARATE loop from MultiDestinationDeployRunner.RunAsync,
        // not a reuse of it, and that is a deliberate, not accidental,
        // divergence from the mac's own AssistSiteWork.deploy(), which calls
        // "the same sequencer the Deploy button uses." RunAsync is built on
        // ScriptRunner — ConPTY, live progress notifications, a WinUI
        // SynchronizationContext — which is GUI-only infrastructure this
        // process (plantoir-mcp.exe, a separate headless process with no
        // window) cannot use. ILauncherRunner is the existing, narrower
        // abstraction this whole class already runs every operation through
        // for exactly that reason. The one-build-then-N-deploys shape and the
        // "a failure never stops the others" rule ARE kept in step by hand
        // here — found and reasoned through in a parity audit, not missed —
        // rather than by sharing code, because forcing the two abstractions
        // together would be a larger, riskier change than this feature
        // warranted, with no way to verify it against the real MCP process
        // in this environment. If this drifts from RunAsync's own rules
        // again, that is the trade being made.
        var outcomeLegs = new List<(Models.CourseConfiguration.DeployDestination Destination, bool Succeeded)>();
        var askedAt = new List<Models.CourseConfiguration.DeployDestination>();
        var refusals = new List<FailureExplainer.SectionDeployRefusal>();
        bool anyFailedOtherwise = false;
        var stepLegs = new List<UndoDeployLeg>();
        foreach (var destination in destinations)
        {
            // unattended: --non-interactive, so a question refuses with exit 3
            // instead of waiting for ever on a terminal nobody reads (#391).
            // A folder leg, and a GitHub Pages leg (#669), keeps what it
            // replaces in a folder of its own in
            // the held place (#1071 D2b, review MEDIUM 1; the mac's assistant
            // runs the button's runner). Never for an outside assistant: its
            // deploy makes no step, so nothing would ever remove the folder.
            bool aFolderLeg = destination.Type == "local_folder";
            string? keptPlace = !IsOutside && UndoDeployRecord.KeepsWhatItReplaces(destination.Type) ? UndoDeployRecord.NewKeptPlace(_folder) : null;
            // A rebuild the leg makes for itself reports in a file of the
            // leg's own (#1097), as the build before it does.
            PreflightReport? legsReport = reports?.ForTheNextRun(outcomeLegs.Count);
            var arguments = Models.DeployCommand.Arguments(course.Code, section, destination, cloudflareAccount, unattended: true,
                                                           keepReplacedIn: keptPlace, reportFile: legsReport?.FilePath);
            progress?.Report($"Deploying to {Models.DeployCommand.DestinationDescription(destination)}…");
            LaunchOutcome deployed;
            try { deployed = await _launcher.Run("deploy", arguments, _folder, progress, cancellation); }
            catch
            {
                legsReport?.Finish();
                throw;
            }
            legsReport?.HoldAfterTheRun(deployed.PreflightChangesLine, deployed.HeldStepTrailLines);
            legsReport?.Finish();
            // A website that has gone out counts, whatever ended the run (#1136), as the Deploy button's runner counts it.
            bool legSucceeded = deployed.Succeeded || UndoDeployRecord.WebsiteWentOut(destination.Type, deployed.DeployReplacedLines);
            outcomeLegs.Add((destination, legSucceeded));
            stepLegs.Add(new UndoDeployLeg(destination.Type, Models.DeployCommand.DestinationDescription(destination),
                                           legSucceeded, UndoDeployRecord.LastLineIn(deployed.DeployReplacedLines),
                                           keptPlace,
                                           aFolderLeg ? Models.DeployedFolderOffer.SectionFolder(destination.Path, _folder, section) : null));
            if (deployed.NeededAnAnswer && !legSucceeded) askedAt.Add(destination);
            if (!legSucceeded)
            {
                if (FailureExplainer.SectionDeployRefusalOf(deployed.Message) is { } refusal) refusals.Add(refusal);
                else anyFailedOtherwise = true;
            }
        }

        // After the last leg, the deploy as ONE step (#1071 D2a): the same
        // function the Deploy button's runner calls. An outside assistant's
        // deploy makes no step and stamps nothing, as before (Round 27).
        if (reports is not null)
        {
            (PreviewReportStep.Report? heldReport, IReadOnlyList<string> heldTrailLines, _) = reports.TakeTheNewest();
            UndoDeployStepAnswer answer = UndoDeployRecord.RecordTheDeploysStep(
                NewUndoStep(UndoDeployOffer.DeployActionKey, course.Code, section), course.Code, course.DirectoryPath,
                section, stepLegs, fragmentsBefore, publishedFingerprint, heldReport, course, out bool reportLanded);
            // The build's held lines and sentences, only once its report
            // landed in the step (#1071 D2c); dropped silently otherwise.
            if (reportLanded)
            {
                foreach (string line in heldTrailLines) BuildMachineLines.Record(line);
                foreach (string sentence in heldReport!.Console) progress?.Report(sentence);
            }
            bool everyLegSucceeded = stepLegs.All(leg => leg.Succeeded);
            bool stampPlanned = publishedFingerprint is not null && everyLegSucceeded;
            // The trail says what became of the stamp, in the Deploy button's
            // words (the mac's assistant runs the button's runner, so writes both).
            var destinationNames = stepLegs.Where(leg => leg.Succeeded).Select(leg => leg.Description).ToList();
            if (answer is UndoDeployStepAnswer.Made && stampPlanned)
            {
                MultiDestinationDeployRunner.NoteWhatWentOut(course.Code, section, destinationNames, recorded: true);
            }
            else if (answer is UndoDeployStepAnswer.NoStep or UndoDeployStepAnswer.RefusedNothingChanged && stampPlanned)
            {
                var destinationTypes = stepLegs.Select(leg => leg.DestinationType).ToList();
                bool recorded = SectionPublishState.RecordPublish(course.DirectoryPath, section, publishedFingerprint!, destinationTypes);
                MultiDestinationDeployRunner.NoteWhatWentOut(course.Code, section, destinationNames, recorded);
            }
        }

        // A destination that stopped at a question is named, and so is where
        // it DID go out (#391: wording.deployNeedsAnAnswer for one destination,
        // deployNeedsAnAnswerAt + deployWentOutTo for several).
        if (askedAt.Count > 0)
        {
            string answerMessage;
            if (destinations.Count == 1)
            {
                answerMessage = AssistWording.DeployNeedsAnAnswer(course.Code, section.ToString());
            }
            else
            {
                string Names(IEnumerable<Models.CourseConfiguration.DeployDestination> legs) =>
                    string.Join(" and ", legs.Select(Models.DeployCommand.DestinationDescription));
                answerMessage = AssistWording.DeployNeedsAnAnswerAt(course.Code, section.ToString(), Names(askedAt));
                var wentOut = outcomeLegs.Where(leg => leg.Succeeded).Select(leg => leg.Destination).ToList();
                if (wentOut.Count > 0) answerMessage += " " + AssistWording.DeployWentOutTo(Names(wentOut));
            }
            return new AssistResult(outcomeLegs.Any(leg => leg.Succeeded),
                AppendingFindings(course, section, build, answerMessage), null);
        }

        bool anySucceeded = outcomeLegs.Any(leg => leg.Succeeded);
        var failedDestinations = outcomeLegs.Where(leg => !leg.Succeeded).Select(leg => leg.Destination).ToList();
        // The runner's own rule (CurrentOutcome): the refusal is said only
        // when EVERY leg that ran was refused this way.
        var everyLegRefused = !anySucceeded && !anyFailedOtherwise && refusals.Count > 0 ? refusals[0] : null;
        var outcome = new MultiDestinationDeployRunner.Outcome(anySucceeded, failedDestinations, everyLegRefused);
        var result = MultiDestinationDeployRunner.Result(course.Code, section.ToString(), destinations.Count, outcome);
        // Findings come from the BUILD, not from a destination's upload: every
        // destination publishes the same built site, and the checks run inside
        // the build. Said after the outcome, never instead of it.
        string message = AppendingFindings(course, section, build, result.Message);
        // Said to an outside assistant, which has no window to see the preview
        // close in (#436): appended to the success sentence, "if" because
        // a lease may name no section, and the preview may have ended meanwhile.
        if (aPreviewWasOpenElsewhere && result.Succeeded)
        {
            NoteAnOutsideAssistantMetAServedPreview(course, section, "deployed, which may have closed that section's preview");
            message += " " + AssistWording.DeployClosedAnOpenPreview(course.Code, section.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        return result with { Message = message };
    }

    public async Task<AssistResult> RebuildPreview(string courseCode, int sectionNumber,
                                                   IProgress<string>? progress = null,
                                                   CancellationToken cancellation = default)
    {
        var course = Course(courseCode);
        int section = Section(course, sectionNumber);
        // An outside assistant's rebuild while a preview is only SERVED builds
        // nothing (#436, mac #433): every build first ends that section's
        // serving preview, and the outside door restarting it by any means
        // was rejected by Russell — the teacher stops and starts it. A build
        // in flight holds it back like anything else (below).
        if (IsOutside && WorkLease.WhatAnOutsideChangeMeets(_folder, course.Code, section) == WorkLease.OutsideMeeting.AServedPreview)
        {
            NoteAnOutsideAssistantMetAServedPreview(course, section, "asked for a rebuild, and nothing was built");
            return new AssistResult(true,
                AssistWording.ChangesAreSavedPreviewShowsTheOldPages(course.Code, section.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                null);
        }
        RefuseIfAnotherProgramStandsInTheWay(course, section, "an assistant's rebuild");

        progress?.Report($"Building a preview of Section {section} of {course.Code}…");
        using var claim = ClaimTheBuildOrDecline(course, section, "an assistant's rebuild");
        bool frontPageWasChanged = ChangeTheFrontPageLeftBehind(course.Code, section);   // left refused earlier (#1175)
        var build = await RunAPreviewBuild(course, section, progress, cancellation);
        if (build.NeededAnAnswer)
            return new AssistResult(false,
                AppendingFindings(course, section, build, 
                    AssistWording.PreviewBuildNeedsAnAnswer(course.Code, section.ToString())), null);
        // A failure is one clean sentence (#481): the reason when the output
        // has a plain one — the launcher's own line when the section is still
        // being deployed (#471) — and never the raw log, which this caller
        // has no window to read beside it.
        return build.Succeeded
            ? new AssistResult(true,
                AppendingFindings(course, section, build,
                    $"Rebuilt the preview of {course.Code} Section {section}. {(frontPageWasChanged ? "" : "No content was changed. ")}" +
                    "Look it over in Plantoir, and deploy it there when you're happy."), null)
            : new AssistResult(false,
                AppendingFindings(course, section, build,
                    // A folder that could not be opened says exactly the ruled
                    // words (#870): nothing goes in front of its title.
                    (build.FolderNotOpened is null && !frontPageWasChanged ? "Nothing was changed. " : "")
                    + PreviewDidNotBuildHere(course, section, build)), null);
    }

    /// <summary>
    /// An assistant's rebuild of a preview (#899 Win-19, the mac's
    /// <c>AssistSiteWork.rebuildPreview</c>): the build is passed a report
    /// file of its own in the builds folder
    /// (<c>--report-preflight-changes</c>), so it writes nothing in the
    /// course; once the run has ended its one report line is handed over and
    /// the report lands as ONE preview step made by this workspace's surface.
    /// Only when the step was made are the report's <c>console</c> sentences
    /// reported, each as its own progress line, as the build printed them
    /// before. The file is removed however the run ends.
    /// </summary>
    private async Task<LaunchOutcome> RunAPreviewBuild(Course course, int section, IProgress<string>? progress,
                                                       CancellationToken cancellation)
    {
        UndoForThisProcess? list = UndoList;
        UndoDoor? door = UndoDoorOfATest ?? DoorWithTheSeams();
        PreflightReport report = PreflightReport.InBuildsFolder(BuildOutputLocation.BuildsRootFor(_folder), course,
            new UndoStepMaker(UndoMadeBy, PreviewReportStep.ActionKey), list, door);
        LaunchOutcome build;
        try
        {
            build = await _launcher.Run("preview",
                PreviewCommand.BuildOnlyArguments(_folder, course.Code, section, forADeploy: false, nonInteractive: true,
                                                  reportFile: report.FilePath),
                // #870: this run prints a deploy's words for a folder it cannot open.
                _folder, CourseFolderNotOpened.InAPreviewsWords(progress), cancellation);
        }
        catch
        {
            report.Finish();
            throw;
        }
        PreviewReportLanding landing = report.HandAfterTheRun(build.PreflightChangesLine);
        // The dated-pages and repair lines the run held for the step (#899
        // Win-20), whole and in the order printed, through today's reader,
        // only when the step was made; dropped silently otherwise.
        if (landing.Made && build.HeldStepTrailLines is { } held)
        {
            foreach (string line in held) BuildMachineLines.Record(line);
        }
        if (landing.Console is { } sentences)
        {
            foreach (string sentence in sentences) progress?.Report(sentence);
        }
        else if (landing.Said is { } said)
        {
            progress?.Report(said);
        }
        return build;
    }

    /// <summary>
    /// Where this course's site goes, named the way a teacher would name it.
    ///
    /// Public because the briefing needs the same answer: it used to say "the
    /// folder you publish into", which is a description rather than a
    /// destination — a teacher with two courses going to two different folders
    /// learns nothing from it. The folder is named.
    /// </summary>
    public static string DestinationOf(Course course) =>
        course.Configuration.DeploysToLocalFolder ? course.Configuration.DeployFolderPath
        : course.Configuration.DeploysToCloudflare ? "Cloudflare Pages"
        : course.Configuration.DeployTarget == "github_pages" ? "GitHub Pages"
        : "Netlify";

    // ---- Doing it --------------------------------------------------------

    /// <summary>
    /// Carry out a plan the teacher has agreed to: back up, change the flags,
    /// rebuild, publish.
    ///
    /// The backup is not optional and is not a separate tool call. Row 106
    /// built whole-course backups for precisely this scenario — "teachers will
    /// be encouraged to use an LLM for bulk edits, and an LLM can make a mess
    /// that is hard to undo" — so undo is a real button here, not advice.
    /// </summary>
    /// <param name="keepingTheClassByItsDate">
    /// Publish Class for a Date (#475, #899 W7a): the step's key is
    /// <c>publishClassForADate</c>, and a class it publishes that the question
    /// at Deploy would ask about is kept at its date in
    /// <c>section&lt;N&gt;.later-classes-kept.json</c> INSIDE the same step,
    /// so the record goes in only with the pages (the mac's U3 LOW 10); when
    /// the pages change nothing, the record is the step's only file.
    /// </param>
    public async Task<AssistResult> Apply(PublishPlan plan, bool preview = true, IProgress<string>? progress = null,
                                          CancellationToken cancellation = default, bool keepingTheClassByItsDate = false)
    {
        var course = Course(plan.CourseCode);
        int section = Section(course, plan.SectionNumber);

        string act = plan.Hiding ? "hiding pages" : "publishing pages";
        if (plan.ChangesNothing && !plan.Publishes)
        {
            NoteSettingsLeftAsTheyWere(act, plan.CannotBeAddedTo.Count, course.Code, section);
            KeepWhatIsRightAlready(plan);
            return new AssistResult(true, plan.CannotBeAddedToSentence ?? AssistWording.NothingNeededChanging, null);
        }

        // Anything that would stop the build has to be found NOW, before the
        // backup and the edits. Failing at the last step would leave the
        // teacher with changed files and a refusal — the worst of the orders.
        if (plan.Publishes) RefuseIfPlantoirIsBuilding(course);

        string backup;
        try { backup = BackUpOnceForThisConversation(course, plan.SectionNumber, progress); }
        catch (Exception error)
        {
            // No backup, no edits. This is the one step that has no fallback.
            throw RefusalForACopyThatStopped(course, BackupStopped.NotDone.NothingChanged, error);
        }

        // PAST TENSE, and "hid", never "hidden" (ruling 225.G1). This clause is
        // read back inside AssistWording.Undid — "Earlier, you {change}. Then
        // you asked me to undo that…" — so a gerund here puts a broken
        // sentence in front of the teacher at the one moment they are
        // checking that the right thing was put back.
        // The label names what the plan WILL write: a page the writer declined
        // at plan time is named in the reply, not "hid" here (#308).
        var declinedAtPlan = new HashSet<string>(plan.CannotBeAddedTo.Select(p => p.RelativePath), StringComparer.OrdinalIgnoreCase);
        var labelled = plan.Named.Where(p => !declinedAtPlan.Contains(p.RelativePath)).ToList();
        using var recording = UndoHistory.Record(_undo,
            $"{PublishPlan.WhatYouDid(publishing: !plan.Hiding)} " +
            $"{Humanize((labelled.Count > 0 ? labelled : plan.Named.ToList()).Select(p => "“" + p.Title + "”"))} " +
            $"in {course.Code} Section {section}");
        recording.IsAbout(course.Code, section);

        var changed = new List<string>();
        // The pages the teacher named, for the answer that counts them (ruling 223.13).
        var named = new HashSet<string>(plan.Named.Select(p => p.RelativePath), StringComparer.OrdinalIgnoreCase);
        int namedPagesChanged = 0;
        // How the front page followed, on every answer below (#1175).
        FrontPageStillShows? behind = null;
        // One page alone that another program saved at that moment, once the step is made (ruling 223.7).
        AnotherProgramChangedAPage? raced = null;
        string? frontPageShows = null;
        long? stepMade = null;
        var pagesWritten = new List<PlannedPage>();
        var declined = plan.CannotBeAddedTo.Select(p => p.DisplayTitle).ToList();
        AssistResult Said(AssistResult result) => result with
        {
            FrontPageStillShows = behind, FrontPageShows = frontPageShows, AnotherProgramChangedAPage = raced, StepMade = stepMade, PagesMoved = changed.Count,
            PagesChanged = ThePagesChanged(course, pagesWritten),
            LeftAsTheyWere = declined.Count > 0 ? SettingsCannotBeAddedTo(declined) : null,
        };
        // ONE step for the whole action, made once through the door (#899
        // W7a): every page planned first, nothing written until the step is
        // made, all of it or none (undo.rule.stagedThenSwapped).
        var step = NewUndoStep(keepingTheClassByItsDate ? "publishClassForADate" : plan.Hiding ? "hidePages" : "publishPages",
                               course.Code, section);
        step.SettlesARaceOnItsOnePage = true;
        try
        {
            PlanningThrough = step;
            try
            {
                foreach (var page in plan.Changing)
                {
                    // Named as it happens, so a teacher watching the conversation
                    // sees the work go by page by page rather than a silence with
                    // a count at the end.
                    progress?.Report($"Editing “{page.Title}”…");
                    string full = PagePaths.ResolveInside(_folder, page.RelativePath);
                    string text = step.ReadText(full);
                    var (updated, edit) = PageFrontmatter.SetDraft(text, page.FrontmatterKey, page.Draft, section);
                    // Edited since the plan into a shape with no room: named, never
                    // counted as done (#308).
                    if (edit.NoRoomForAKey) { declined.Add(page.DisplayTitle); continue; }
                    if (!edit.Changed) continue;
                    step.Write(full, updated);
                    changed.Add(page.Title);
                    pagesWritten.Add(page);
                    if (named.Contains(page.RelativePath)) namedPagesChanged++;
                }
                foreach (var page in WrittenAfterAll(plan, step, course, section))
                {
                    if (!changed.Contains(page.Title)) changed.Add(page.Title);
                    pagesWritten.Add(page);
                    if (named.Contains(page.RelativePath)) namedPagesChanged++;
                }

                // Pages only this class uses take its date.
                string tail = SiblingTimeAndOffset(course, section, ClassPages(course, section));
                foreach (var date in plan.InheritedDates.Where(d => d.WillChange))
                {
                    try
                    {
                        string full = PagePaths.ResolveInside(_folder, date.RelativePath);
                        var (updated, moved) = PageFrontmatter.SetCreated(
                            step.ReadText(full), date.FrontmatterKey, date.New, tail);
                        if (moved) step.Write(full, updated);
                    }
                    catch { }
                }

                // The kept record, read as the pages will be (Publish Class for a Date).
                if (keepingTheClassByItsDate) KeepTheClassesPublishedByTheirDate(plan, step);

                // And the front page catches up with what is now published: kept
                // true by its rule, re-derived once after the step. Named on
                // every publish and hide, as the mac's apply names it; when no
                // page changes no step is made, and the front page is still
                // repointed, as the mac's apply repoints it after its step.
                step.KeepsTheFrontPageTrue(section, SectionIndex.PathFor(course, section));
            }
            finally { PlanningThrough = null; }

            bool makesAStep = step.ChangesAnything;
            MakeTheUndoStep(step, tryingAgain: true);
            stepMade = step.MadeSeq;
            if (!makesAStep) step.SetAsideWhatIsRightAlready();
            // Said of pages that were moved, never of a call that moved none.
            (behind, frontPageShows) = TheFrontPageAfterTheStep(
                changed.Count == 0 ? null : FrontPageStillShows.After.PublishedOrHid(plan.Hiding, changed), course, section);
            if (changed.Count > 0)
                progress?.Report($"Changed {changed.Count} page{(changed.Count == 1 ? "" : "s")}.");
            NoteSettingsLeftAsTheyWere(act, declined.Count, course.Code, section);
            recording.Done();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Part way only when the door left a file holding the new content
            // (its earlier content kept beside it); otherwise nothing was
            // written, and "Nothing was changed" is true (#550, W7a).
            // Every page put back: which pages, and the one in the way (#1068).
            if (error is UndoStepRefusedException or UndoStepAnotherChangeException)
                throw RefusalForASaveThatStopped(error, ThePagesOf(plan, course, section), "the pages you named", course, section);
            // Only some of it made, and not put back (#1068).
            if (RefusalForAChangeLeftPartWay(error, ThePagesOf(plan, course, section), course.Configuration.ClassNoun) is { } leftPartWay) throw leftPartWay;
            StoppedWhileWriting(error is UndoStepLeftPartWayException, error);
            throw;
        }

        // One page alone that another program saved at that moment: made, and said (ruling 223.7).
        raced = step.RaceOnItsOnePage is { } race ? AnotherProgramChangedAPage.AsItWasMade(race, publishes: !plan.Hiding) : null;

        // Publishing AND hiding build a PREVIEW, and stop there (#479).
        //
        // A hide used to return here without building, because since the
        // first commit this method tied "build the preview" to "the plan
        // publishes" — nothing chose that. It left an outside assistant's
        // unpublish_pages saying a page was hidden while the preview still
        // showed it, and it was the one difference the mac's rebuild after a
        // hide exposed (shared-rules.json → refusedBuildAnswers, the seventh
        // case). A hide that changes NOTHING still builds nothing (the
        // `ChangesNothing && !Publishes` return above); and a hide is still
        // not refused up front while Plantoir is building
        // (RefuseIfPlantoirIsBuilding is for publishing): its pages are
        // written, and only the rebuild is declined below, with its note.
        //
        // Deploying is a separate request with its own tool and its own yes —
        // it is not something publishing does on the way past. That
        // separation is the point: a teacher who asked for tomorrow's class to
        // be published has not asked for it to be put in front of students,
        // and the two should never be one keystroke apart.
        //
        // Every remaining sharp edge lives on the far side of that line too —
        // the site-name prompt, the Cloudflare account, the first publish, the
        // multi-minute upload — so the safety valve and the simplification are
        // the same decision.
        //
        // `preview` is false when the caller (the assistant chat window) is
        // about to put its OWN visible rebuild on screen — see
        // AssistAgent.RunTool's `arguments["preview"] = false` for
        // publish_pages/unpublish_pages. Building here too would race that
        // rebuild for the same output folder, and a failure from this hidden
        // build would hand the model a message to restate in the chat, which
        // is exactly the "every line of the build spews into the reply" bug.
        // So when told not to build, this returns the plain summary and
        // leaves the one visible build to the app.
        if (!preview)
            return Said(new AssistResult(true, Summary(changed, previewed: false, course.Code, section, plan.Hiding, declined), backup)
                { NamedPagesChanged = namedPagesChanged });

        // The entry is closed, so the next change need not wait for this build (#1096).
        TurnOfTheCall?.TheEntryIsClosed();

        // The pages are already written: Markdown never conflicts with a
        // build, so only the REBUILD is declined when another program is
        // building, publishing or previewing this course (#289), and the note
        // where the preview would have been refreshed says so — for an
        // outside assistant in the words of #436 (never a refusal word).
        var (claim, note) = ClaimTheRebuildAfterAWrite(course, section);
        using var claimHeld = claim;
        if (claim is null)
            return Said(new AssistResult(true,
                Summary(changed, previewed: false, course.Code, section, plan.Hiding, declined) + " " + note,
                backup) { NamedPagesChanged = namedPagesChanged });
        progress?.Report($"Building a preview of Section {section} of {course.Code}…");
        var build = await RunAPreviewBuild(course, section, progress, cancellation);
        string declinedTail = declined.Count > 0 ? " " + SettingsCannotBeAddedTo(declined) : "";
        // The build stopped for a question nobody here can answer (#478,
        // exit 3 under --non-interactive): said as that, as RebuildPreview
        // and Deploy say it, never as a broken build.
        if (build.NeededAnAnswer)
            return Said(new AssistResult(false,
                $"{WhatSurvived(changed)}. {AssistWording.PreviewBuildNeedsAnAnswer(course.Code, section.ToString(System.Globalization.CultureInfo.InvariantCulture))}" +
                declinedTail, backup));
        if (!build.Succeeded)
            return Said(new AssistResult(false,
                // One clean sentence, never the raw log, and no pointer at a
                // window this caller does not have (#481); the reason when
                // the output has one, the launcher's own line among them
                // when the section is being deployed (#471).
                $"{WhatSurvived(changed)}. {PreviewDidNotBuildHere(course, section, build)}" + declinedTail, backup));

        return Said(new AssistResult(true, Summary(changed, previewed: true, course.Code, section, plan.Hiding, declined), backup)
            { NamedPagesChanged = namedPagesChanged });
    }

    /// <summary>
    /// Plan a publish or unpublish operation across a whole unit.
    /// </summary>
    public WholeUnitPlanResult PlanWholeUnit(string courseCode, int sectionNumber, int unit, bool publishing)
    {
        var course = Course(courseCode);
        int section = Section(course, sectionNumber);

        var allMarkdown = PagePaths.MarkdownPages(course.DirectoryPath, section)
            .Where(page => ListsAsAPage(course, page)).ToList();
        var unitPages = new List<PlannedPage>();
        foreach (var p in allMarkdown)
        {
            if (Plan(course, section, p, draft: !publishing, viaLink: false) is not { } planned) continue;
            if (planned.IsClassPage && course.Configuration.Naming.Parse(planned.Title) is { } ud && ud.Unit == unit)
            {
                unitPages.Add(planned);
            }
        }

        if (unitPages.Count == 0)
        {
            return new WholeUnitPlanResult(
                HasPages: false,
                MovingCount: 0,
                PlanText: null,
                Summary: null,
                AlreadyDoneSentence: null,
                ErrorMessage: AssistWording.NoClassPagesInTheUnit(course.Configuration.UnitWord, unit, $"{course.Code} Section {section}"));
        }

        // Only the ones that would actually move, ordered highest day first (matching Swift)
        unitPages = unitPages.OrderByDescending(p => course.Configuration.Naming.Parse(p.Title)?.Day ?? 0).ToList();

        var moving = new List<string>();
        var declined = new List<string>();
        foreach (var p in unitPages)
        {
            // And a page whose flag this app will not read counts as moving,
            // for the reason above: it reports visible and the build may be
            // hiding it, so "the unit has already been published" would be a
            // sentence nobody can stand behind.
            if (p.IsVisibleToStudents != publishing || !p.VisibilityIsCertain)
            {
                // A page the writer will decline is NAMED, never counted as
                // moving or as already done (#308, the mac's #186).
                if (WriterDeclines(p.RelativePath, p.FrontmatterKey, draft: !publishing, section))
                    declined.Add(p.DisplayTitle);
                else
                    moving.Add(p.DisplayTitle);
            }
        }
        string? declinedSentence = declined.Count > 0 ? SettingsCannotBeAddedTo(declined) : null;

        if (moving.Count == 0 && declinedSentence is not null)
        {
            return new WholeUnitPlanResult(
                HasPages: true,
                MovingCount: 0,
                PlanText: null,
                Summary: null,
                AlreadyDoneSentence: declinedSentence,
                ErrorMessage: null);
        }

        if (moving.Count == 0)
        {
            // Said to be right, so an earlier change left part way no longer takes them back (#1068).
            KeepWhatIsRightAlready(PlanPublish(course.Code, section, unitPages.Select(page => page.RelativePath).ToList(),
                                               draft: !publishing, publishes: publishing));
            string already = publishing
                ? AssistWording.UnitAlreadyPublished(course.Configuration.UnitWord, unit)
                : AssistWording.UnitAlreadyHidden(course.Configuration.UnitWord, unit);
            return new WholeUnitPlanResult(
                HasPages: true,
                MovingCount: 0,
                PlanText: null,
                Summary: null,
                AlreadyDoneSentence: already,
                ErrorMessage: null) { EverythingIsAsAsked = true };
        }

        string number = section.ToString(System.Globalization.CultureInfo.InvariantCulture);
        string unitNamed = $"{course.Configuration.UnitWord} {unit}";

        var lines = new List<string>();
        lines.Add(publishing
            ? AssistWording.PlanPublishingAUnit(course.Code, number, unitNamed)
            : AssistWording.PlanHidingAUnit(course.Code, number, unitNamed));
        lines.Add("");
        lines.Add(publishing
            ? AssistWording.PlanClassesWouldBePublished(moving.Count, moving[^1])
            : AssistWording.PlanClassesWouldBeHidden(moving.Count, moving[0]));
        if (publishing)
        {
            lines.Add(AssistWording.PlanLinkedPagesArePublishedToo);
        }
        else
        {
            lines.Add(AssistWording.PlanPagesOnlyTheyUseComeDown);
        }
        if (declinedSentence is not null)
        {
            lines.Add("");
            lines.Add(declinedSentence);
        }

        string summary = publishing
            ? AssistWording.WorkedOutPublishingAUnit(unitNamed)
            : AssistWording.WorkedOutHidingAUnit(unitNamed);
        string planText = string.Join("\n", lines);
        return new WholeUnitPlanResult(
            HasPages: true,
            MovingCount: moving.Count,
            PlanText: planText,
            Summary: summary,
            AlreadyDoneSentence: null,
            ErrorMessage: null);
    }

    /// <summary>
    /// Apply a publish or unpublish operation across a whole unit, one class page
    /// at a time in order, recorded as a single batch on the undo list.
    /// </summary>
    public async Task<AssistResult> ApplyWholeUnit(
        string courseCode, int sectionNumber, int unit, bool publishing, bool preview,
        IProgress<string>? progress = null, CancellationToken cancellation = default)
    {
        var course = Course(courseCode);
        int section = Section(course, sectionNumber);

        var allMarkdown = PagePaths.MarkdownPages(course.DirectoryPath, section)
            .Where(page => ListsAsAPage(course, page)).ToList();
        var unitPages = new List<PlannedPage>();
        foreach (var p in allMarkdown)
        {
            if (Plan(course, section, p, draft: !publishing, viaLink: false) is not { } planned) continue;
            if (planned.IsClassPage && course.Configuration.Naming.Parse(planned.Title) is { Unit: var u } && u == unit)
            {
                unitPages.Add(planned);
            }
        }

        if (unitPages.Count == 0)
            return new AssistResult(false, AssistWording.NoClassPagesInTheUnit(course.Configuration.UnitWord, unit, $"{course.Code} Section {section}"), null);

        // Highest day first to take a unit down; Day 1 first to put it up.
        unitPages = publishing
            ? unitPages.OrderBy(p => course.Configuration.Naming.Parse(p.Title)?.Day ?? 0).ToList()
            : unitPages.OrderByDescending(p => course.Configuration.Naming.Parse(p.Title)?.Day ?? 0).ToList();

        if (publishing) RefuseIfPlantoirIsBuilding(course);

        string backup;
        try { backup = BackUpOnceForThisConversation(course, section); }
        catch (Exception error)
        {
            throw RefusalForACopyThatStopped(course, BackupStopped.NotDone.NothingChanged, error);
        }

        using var recording = UndoHistory.Record(_undo,
            $"{PublishPlan.WhatYouDid(publishing)} {course.Configuration.UnitWord} {unit} in {course.Code} Section {section}");
        recording.IsAbout(course.Code, section);

        // How the front page followed, on every answer below (#1175).
        FrontPageStillShows? behind = null;
        // One page alone that another program saved at that moment, once the step is made (ruling 223.7).
        AnotherProgramChangedAPage? raced = null;
        var pagesWritten = new List<PlannedPage>();
        AssistResult Said(AssistResult result) => result with
            { FrontPageStillShows = behind, AnotherProgramChangedAPage = raced, PagesChanged = ThePagesChanged(course, pagesWritten) };
        bool changedAnything;
        var changed = new List<string>();
        var declined = new List<string>();
        void Decline(string title)
        {
            if (!declined.Contains(title, StringComparer.OrdinalIgnoreCase)) declined.Add(title);
        }

        // ONE step for the whole unit (#899 W7a; the mac's
        // `publishPagesAWholeUnit`, key publishPages / hidePages): every class
        // planned into it in order, each planned SEEING the classes before it
        // (the planners read through the step while it is planned), nothing
        // written until the step is made, all of it or none
        // (undo.rule.stagedThenSwapped). The front page is named once and
        // re-derived once after the step, never written per class.
        var step = NewUndoStep(publishing ? "publishPages" : "hidePages", course.Code, section);
        step.SettlesARaceOnItsOnePage = true;
        try
        {
            PlanningThrough = step;
            try
            {
                foreach (var page in unitPages)
                {
                    var pagePlan = PlanPublish(
                        course.Code, section, new[] { page.RelativePath }, draft: !publishing, publishes: publishing);
                    foreach (var refused in pagePlan.CannotBeAddedTo) Decline(refused.DisplayTitle);

                    foreach (var right in WrittenAfterAll(pagePlan, step, course, section))
                    {
                        if (!changed.Contains(right.Title)) changed.Add(right.Title);
                        pagesWritten.Add(right);
                    }

                    if (pagePlan.ChangesNothing) continue;

                    foreach (var change in pagePlan.Changing)
                    {
                        progress?.Report($"Editing “{change.Title}”…");
                        string full = PagePaths.ResolveInside(_folder, change.RelativePath);
                        string text = step.ReadText(full);
                        var (updated, edit) = PageFrontmatter.SetDraft(text, change.FrontmatterKey, change.Draft, section);
                        if (edit.NoRoomForAKey) { Decline(change.DisplayTitle); continue; }
                        if (!edit.Changed) continue;
                        step.Write(full, updated);
                        if (!changed.Contains(change.Title)) changed.Add(change.Title);
                        pagesWritten.Add(change);
                    }

                    string tail = SiblingTimeAndOffset(course, section, ClassPages(course, section));
                    foreach (var date in pagePlan.InheritedDates.Where(d => d.WillChange))
                    {
                        try
                        {
                            string full = PagePaths.ResolveInside(_folder, date.RelativePath);
                            var (updated, moved) = PageFrontmatter.SetCreated(
                                step.ReadText(full), date.FrontmatterKey, date.New, tail);
                            if (moved) step.Write(full, updated);
                        }
                        catch { }
                    }

                }
                // Named once, only when a class of the unit changes, as the
                // mac names it (`if changedAnything`): a unit that changes no
                // page touches nothing, its front page included, and answers
                // "already published" (part three, review 1, MEDIUM 1).
                if (step.ChangesAnything) step.KeepsTheFrontPageTrue(section, SectionIndex.PathFor(course, section));
            }
            finally { PlanningThrough = null; }

            bool makesAStep = step.ChangesAnything;
            changedAnything = MakeTheUndoStep(step, tryingAgain: true);
            if (!makesAStep) step.SetAsideWhatIsRightAlready();
            if (changed.Count > 0)
                (behind, _) = TheFrontPageAfterTheStep(FrontPageStillShows.After.PublishedOrHid(hidden: !publishing, changed), course, section);
            recording.Done();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Part way only when the door left a file holding the new content
            // (its earlier content kept beside it); otherwise nothing was
            // written, and "Nothing was changed" is true (#550, W7a).
            // Every page put back: the unit, and the page in the way (#1068).
            string wholeUnit = $"{course.Configuration.UnitWord} {unit}";
            // A numbered course has no unit to name.
            var asked = course.Configuration.Naming.UnitName(unit) is { } named
                ? new SaveThatStopped.WhatWasAsked(named, false) { IsAWholeUnit = true, IsFromASheet = SpeaksFromTheMenu }
                : new SaveThatStopped.WhatWasAsked(SpeaksFromTheMenu ? SaveThatStopped.PagesYouTicked : SaveThatStopped.PagesYouNamed, true);
            SaveThatStopped.Change askedFor = publishing ? new SaveThatStopped.Change.Published(asked) : new SaveThatStopped.Change.Hidden(asked);
            if (error is UndoStepRefusedException or UndoStepAnotherChangeException)
                throw RefusalForASaveThatStopped(error, askedFor, wholeUnit, course, section);
            // Only some of it made, and not put back (#1068, drawing 25b).
            if (RefusalForAChangeLeftPartWay(error, askedFor, course.Configuration.ClassNoun) is { } leftPartWay) throw leftPartWay;
            StoppedWhileWriting(error is UndoStepLeftPartWayException, error);
            throw;
        }

        NoteSettingsLeftAsTheyWere(publishing ? "publishing pages" : "hiding pages", declined.Count, course.Code, section);
        string? declinedSentence = declined.Count > 0 ? SettingsCannotBeAddedTo(declined) : null;

        if (!changedAnything)
        {
            // Never "already hidden" about pages the writer declined (#308).
            string already = declinedSentence ?? (publishing
                ? AssistWording.UnitAlreadyPublished(course.Configuration.UnitWord, unit)
                : AssistWording.UnitAlreadyHidden(course.Configuration.UnitWord, unit));
            return new AssistResult(true, already, backup)
            {
                EverythingWasAsAsked = declinedSentence is null
                    ? FrontPageStillShows.After.PublishedOrHid(hidden: !publishing, unitPages.Select(page => page.Title).ToList()) : null,
            };
        }

        // As in Apply: the rest of the unit was right already, and one page of it was saved by another program too (ruling 223.7).
        raced = step.RaceOnItsOnePage is { } race ? AnotherProgramChangedAPage.AsItWasMade(race, publishing) : null;

        string unitName = $"{course.Configuration.UnitWord} {unit}";
        string ofTheUnit = publishing ? AssistWording.AWholeUnitWasPublished(unitName) : AssistWording.AWholeUnitWasHidden(unitName);
        // An assistant names the one page (ruling 321.1); the menu keeps the unit's own sentence.
        string summary = (SpeaksFromTheMenu ? ofTheUnit : ThePagesChanged(course, pagesWritten).Sentence(publishing, whenSeveral: ofTheUnit)) +
                         (declinedSentence is null ? "" : " " + declinedSentence);

        if (!preview)
            return Said(new AssistResult(true, summary, backup));

        // As in Apply: the next change need not wait for this build (#1096).
        TurnOfTheCall?.TheEntryIsClosed();

        // Written already; only the rebuild is declined (#289), as above.
        var (claim, note) = ClaimTheRebuildAfterAWrite(course, section);
        using var claimHeld = claim;
        if (claim is null)
            return Said(new AssistResult(true, summary + " " + note, backup));
        progress?.Report($"Building a preview of Section {section} of {course.Code}…");
        var build = await RunAPreviewBuild(course, section, progress, cancellation);
        if (build.Succeeded) return Said(new AssistResult(true, summary, backup));
        // As in Apply: a question (#478), then one clean sentence (#481, #471).
        if (build.NeededAnAnswer)
            return Said(new AssistResult(false,
                $"{summary} {AssistWording.PreviewBuildNeedsAnAnswer(course.Code, section.ToString(System.Globalization.CultureInfo.InvariantCulture))}",
                backup));
        return Said(new AssistResult(false, $"{summary} {PreviewDidNotBuildHere(course, section, build)}", backup));
    }

    /// <summary>
    /// A preview build that failed, in one sentence for a caller with no
    /// window (#481): <c>wording.previewDidNotBuildBecause</c> with the reason
    /// when <see cref="FailureExplainer.Explanation"/> recognises one, else
    /// <c>wording.previewDidNotBuildForACallerWithNoWindow</c>. Callers say
    /// <see cref="AssistWording.PreviewBuildNeedsAnAnswer"/> first for exit 3.
    /// </summary>
    /// <remarks>
    /// <para>A build refused because the same section is still being deployed
    /// (#471; <c>contracts/shared-rules.json</c> →
    /// <c>deployWhileItsSectionDeploys.refusedBuildAnswers</c>) is one of
    /// those reasons: <c>Explanation</c> reaches it through
    /// <c>SectionDeployRefusalOf</c>, which LIFTS the launcher's own line ("…
    /// so it cannot be built until that has finished.") with its cross and
    /// any mojibake taken off. That line, not
    /// <c>wording.deployRefusedWhileItsSectionDeploys</c>, because that
    /// sentence says the section "was not deployed again", which is false of
    /// a rebuild; the launcher's line is contract data already
    /// (<c>failureExplanationCases</c>), and its build flavour exists
    /// precisely because an assistant's rebuild runs the same leg.</para>
    ///
    /// <para>Never <c>wording.whereTheOutputIs</c> and never the raw log:
    /// this is said to a caller that has no window, and a log handed to a
    /// model gets restated line by line in its reply. The mac says the same
    /// two sentences (#481, its <c>AssistSiteWork</c>).</para>
    ///
    /// <para>A folder of the course that could not be opened (#870) is asked
    /// for first, and always said in a PREVIEW's words, whatever the build's
    /// line was for: a rebuild is a <c>--build-only</c> run, which prints a
    /// deploy's. Accepted, as on the mac, for the other reasons only:
    /// <c>Explanation</c> can lift a sentence written for a deploy.</para>
    /// </remarks>
    private static string PreviewDidNotBuildHere(Course course, int section, LaunchOutcome build)
    {
        string number = section.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (build.FolderNotOpened is { } folder) return folder.ForAPreview().Answer(course.Code, number);
        return FailureExplainer.Explanation(build.Message) is { } reason
            ? AssistWording.PreviewDidNotBuildBecause(course.Code, number, reason)
            : AssistWording.PreviewDidNotBuildForACallerWithNoWindow(course.Code, number);
    }

    /// <summary>
    /// Point the section's front page at its most recent published class, and
    /// give it that class's date.
    ///
    /// The only body edit anything here makes, so it keeps the same discipline
    /// as the frontmatter ones: change the one line, leave every other byte
    /// alone. The teacher may have this file open in Obsidian.
    /// </summary>
    /// <returns>Whether it was written, had nothing to change, or was refused (#1175): falling behind never fails the publish.</returns>
    private FrontPageFollowing ApplyIndexChange(IndexChange index, string tail)
    {
        string path, text;
        string? withDate;
        try
        {
            path = PagePaths.ResolveInside(_folder, index.RelativePath);
            // Not UTF-8: left as it is, as the mac's repointIndex leaves it (#1187).
            if (ReadTheFrontPage(path) is not { } asItIs) return new FrontPageFollowing.NothingToChange();
            text = asItIs;
            withDate = index.Pointer is null ? null : SectionIndex.PointedAndDated(text, index.Pointer, index.ToDate, tail);
        }
        // Held so that it cannot even be read: it has not followed (#1068).
        catch (Exception error) when (CouldNotBeReadNow(error)) { return new FrontPageFollowing.Refused(IsReadOnly: false, ClassShownInstead(index)); }
        catch { return new FrontPageFollowing.NothingToChange(); }
        if (withDate is null || withDate == text) return new FrontPageFollowing.NothingToChange();
        try { Save(path, withDate); }
        catch (Exception error)
        {
            _undo?.Wrote(path, text);   // as it still is: no part of today's undo
            return new FrontPageFollowing.Refused(IsStoppedByBeingReadOnly(error, path), ClassShownInstead(index));
        }
        return new FrontPageFollowing.Changed(path, text, withDate);
    }

    /// <summary>
    /// The section's front page re-derived from the pages as they now stand
    /// (#899 W4, the <c>sectionFrontPage</c> maintainer of
    /// <c>undoJournal.opKinds.recompute</c>): pointed at its newest published
    /// class and given that class's date, by the same rule a publish applies
    /// (<see cref="IndexChangeFor"/>, <see cref="ApplyIndexChange"/>). False,
    /// writing nothing, when <paramref name="namedPage"/> is not this section's
    /// front page or there is no published class to point at. Idempotent.
    /// </summary>
    internal bool RederiveTheFrontPage(string courseCode, int section, string namedPage)
    {
        Course course = Course(courseCode);
        string indexPath = SectionIndex.PathFor(course, section);
        if (!string.Equals(Path.GetFullPath(indexPath), Path.GetFullPath(namedPage), StringComparison.OrdinalIgnoreCase)) return false;
        if (!File.Exists(indexPath)) return false;
        if (IndexChangeFor(course, section, [], []) is not { Pointer: { } } index) return false;
        ApplyIndexChange(index, SiblingTimeAndOffset(course, section, ClassPages(course, section)));
        return true;
    }

    /// <summary>
    /// What is actually true after a failure, said accurately.
    ///
    /// This used to read "The pages were changed and backed up" whatever
    /// happened — including when the plan had just established that no page
    /// needed changing. A teacher reading that reasonably concludes their
    /// content was modified and goes looking for damage that isn't there.
    /// </summary>
    private static string WhatSurvived(IReadOnlyList<string> changed) =>
        changed.Count == 0
            ? "No page needed changing, and the course was backed up"
            : $"{changed.Count} page{(changed.Count == 1 ? " was" : "s were")} changed and the course was backed up";

    /// <summary>The pages a publish or a hide wrote, each once by its place, for the teacher's answer and its table (ruling 304.11).</summary>
    private AssistChangedPages ThePagesChanged(Course course, IReadOnlyList<PlannedPage> pagesWritten) =>
        new(pagesWritten.DistinctBy(page => page.RelativePath, StringComparer.OrdinalIgnoreCase)
                 .Select(page => new AssistChangedPages.Page(page.DisplayTitle, FolderOf(course, page), page.ViaLink)));

    private string Summary(IReadOnlyList<string> changed, bool previewed, string code, int section, bool hiding = false,
                                  IReadOnlyList<string>? declined = null)
    {
        // Pages the writer declined are NAMED (#308): never folded into
        // "Nothing needed changing.", which would say they were already right.
        string? declinedSentence = declined is { Count: > 0 }
            ? SettingsCannotBeAddedTo(declined)
            : null;
        if (changed.Count == 0) return declinedSentence ?? AssistWording.NothingNeededChanging;
        // Read by the model, so several are named here in a line: the teacher
        // reads AssistChangedPages' sentence, over its table (ruling 304.11).
        string what = (hiding, changed.Count) switch
        {
            (true, 1) => AssistWording.ThePageIsNowHidden(changed[0]),
            (true, _) => $"{changed.Count} pages are now hidden ({string.Join(", ", changed)}).",
            (false, 1) => AssistWording.PublishedThePage(changed[0]),
            (false, _) => $"Published {changed.Count} pages ({string.Join(", ", changed)}).",
        };
        string said = !previewed ? what
            : hiding ? $"{what} Rebuilt the preview of {code} Section {section}."
            : $"{what.TrimEnd('.')} and rebuilt the preview of {code} Section {section}.";
        return declinedSentence is null ? said : said + " " + declinedSentence;
    }

    /// <summary>
    /// Refuse to build while Plantoir itself is building the same course.
    ///
    /// The other half of the lease protocol. The app writes what it is doing;
    /// this reads it. Without the check, a teacher previewing a section and an
    /// assistant publishing it would both be writing
    /// <c>.merged_output/section&lt;N&gt;/</c>, which the build clears first —
    /// so one of them serves or ships a half-written site.
    ///
    /// Only building is blocked. Reading, planning and editing frontmatter are
    /// all fine while a preview runs: the preview rebuilds from source anyway,
    /// so an edit lands rather than clashes.
    /// </summary>
    private void RefuseIfPlantoirIsBuilding(Course course)
    {
        // Only a BUILD in flight, which is the one thing that cannot happen
        // twice. This used to refuse whenever Plantoir held a preview or
        // publish lease at all — and a preview lease is held for as long as
        // the preview SERVER runs, so the assistant refused to do anything
        // for a teacher who had their preview open. That is precisely the
        // teacher this exists to help: they watch the preview to judge the
        // change while asking for the next one.
        if (!WorkLease.HeldBy(_folder, course.Code).Contains(WorkLease.Building)) return;

        // An outside assistant is normally held back at the server's door
        // (OutsideChangeGate, before any backup); reaching here means a build
        // started after it looked, and it is told in #436's words.
        if (IsOutside)
        {
            ActivityTrail.Note(ActivityTrail.Event.BuildDeclinedCourseBusyElsewhere,
                $"an outside assistant's change to {course.Code} held back — another program on this computer is building the course");
            throw new AssistRefusal(AssistWording.CourseIsBeingBuilt(course.Code));
        }
        throw new AssistRefusal(
            $"Plantoir is building {course.Code} right now, and building it here at the same time would " +
            "spoil both — they write to the same folder. Try again in a moment. " +
            "Reading and planning are fine meanwhile.");
    }

    /// <summary>
    /// A first look, before anything is written or backed up: decline a BUILD
    /// while another program builds, publishes or PREVIEWS this section, or holds the whole course
    /// (<c>shared-rules.json</c> → <c>workLeases.declining</c>, #289).
    /// </summary>
    /// <remarks>
    /// Stricter than <see cref="RefuseIfPlantoirIsBuilding"/>, and only for
    /// paths that BUILD: every <c>--build-only</c> first ends that section's
    /// serving preview, so a rebuild from here took down the page the teacher
    /// was reading. Writes keep the old, narrower check — refusing a WRITE
    /// during a preview made the assistant useless to a teacher watching it.
    /// The guarantee is <see cref="ClaimTheBuildOrDecline"/>; this only saves a
    /// backup and a message that would then be thrown away.
    /// </remarks>
    private void RefuseIfAnotherProgramStandsInTheWay(Course course, int section, string asked,
                                                      WorkLease.Asker asker = WorkLease.Asker.ABuild)
    {
        if (WorkLease.InTheWay(asker, _folder, course.Code, claim: null, section: section) is not { } other) return;
        ActivityTrail.Note(ActivityTrail.Event.BuildDeclinedCourseBusyElsewhere,
            WorkLease.DeclineTrailLine(asked, other, section), course.Code, section);
        throw new AssistRefusal(IsOutside
            ? WorkLease.HeldBackForAnOutsideAssistant(course.Code, other.Kind)
            : WorkLease.DeclinedForTheAssistant(course.Code, other.Kind));
    }

    /// <summary>
    /// Whether this server answers an OUTSIDE assistant —
    /// every caller but Plantoir's own window, which sets
    /// <see cref="ServesTheLocalWindow"/>. The outside rules of #436 (mac
    /// #433) apply only here: by the director's ruling the in-app window KEEPS
    /// #289's rule, as the mac's in-app assistant keeps #156's.
    /// </summary>
    public bool IsOutside => !ServesTheLocalWindow;

    /// <summary>
    /// The teacher's calendar day on this computer's clock, for the question
    /// about classes dated after the next class (#475). Injectable so the
    /// contract's scenarios, which lay out classes around a pinned today,
    /// cannot flake at midnight (12-windows-app.md, "Three testing lessons").
    /// </summary>
    public Func<DateOnly> Today { get; init; } = () => DateOnly.FromDateTime(DateTime.Now);

    /// <summary>
    /// How the assistant's own copy of a course is made: the course, the courses
    /// directory and why the copy is made (#912 W12) in, the zip's path out. Injectable as the mac's
    /// <c>AssistToolRunner.backUpACourse</c> is, so a test can hand back a copy
    /// under a name of its choosing (#912 W11b) and see what is said and what
    /// is written on the trail; left alone, <see cref="CourseArchiver.BackUpCourse"/>.
    /// </summary>
    public Func<Course, string, BackupOccasion, string> BackUpACourse { get; init; } =
        (course, coursesDirectory, occasion) => CourseArchiver.BackUpCourse(course, coursesDirectory, occasion);

    /// <summary>
    /// Claim the build for as long as it runs, so Plantoir's own Preview and
    /// Deploy stand off rather than clearing the folder underneath it — TAKE
    /// first, then look, with nothing awaited in between, counting only leases
    /// taken before this one (<c>workLeases.declining.takeThenCheck</c>), so two
    /// programs that race cannot both go ahead. Declined: the lease is given
    /// back, the trail says why, and the caller is refused with the sentence an
    /// assistant working from outside is told (<c>wording.courseIsBusy</c>).
    /// </summary>
    private WorkLease.Held ClaimTheBuildOrDecline(Course course, int section, string asked,
                                                  WorkLease.Asker asker = WorkLease.Asker.ABuild)
    {
        var (held, declinedBy) = ClaimTheBuild(course, section, asked, asker);
        return held ?? throw new AssistRefusal(IsOutside
            ? WorkLease.HeldBackForAnOutsideAssistant(course.Code, declinedBy!)
            : WorkLease.DeclinedForTheAssistant(course.Code, declinedBy!));
    }

    /// <summary>
    /// The rebuild after a write that already happened: the claim, or — when
    /// it cannot run — null and the note said where the preview would have
    /// been refreshed.
    /// </summary>
    /// <remarks>
    /// <para>Plantoir's own window keeps #289's rule and its sentence
    /// (<see cref="AssistWording.CourseIsBusy"/>).</para>
    /// <para>An OUTSIDE assistant (#436, mac #433) is never told "busy" after a
    /// change that succeeded — a model reads that as a refusal. A preview only
    /// being SERVED is left exactly as it is, the trail says so, and the note
    /// is <see cref="AssistWording.ChangesAreSavedPreviewShowsTheOldPages"/>; a
    /// build that started between the check at the door and the write is
    /// <see cref="AssistWording.ChangesAreSavedWhileTheCourseIsBuilt"/>.
    /// Checked BEFORE a claim is taken, so a served preview is not written on
    /// the trail as a declined build: nothing was declined.</para>
    /// </remarks>
    private (WorkLease.Held? Claim, string? Note) ClaimTheRebuildAfterAWrite(Course course, int section)
    {
        const string asked = "an assistant's rebuild after a change";
        if (!IsOutside)
        {
            var claimed = ClaimTheBuild(course, section, asked).Held;
            return (claimed, claimed is null ? AssistWording.CourseIsBusy(course.Code) : null);
        }

        string sectionText = section.ToString(System.Globalization.CultureInfo.InvariantCulture);
        switch (WorkLease.WhatAnOutsideChangeMeets(_folder, course.Code, section))
        {
            case WorkLease.OutsideMeeting.ABuild:
                ActivityTrail.Note(ActivityTrail.Event.BuildDeclinedCourseBusyElsewhere,
                    $"{asked} declined — another program on this computer began building the course after the change was checked",
                    course.Code, section);
                return (null, AssistWording.ChangesAreSavedWhileTheCourseIsBuilt(course.Code, sectionText));
            case WorkLease.OutsideMeeting.AServedPreview:
                NoteAnOutsideAssistantMetAServedPreview(course, section, "changed pages, and left the open preview as it was");
                return (null, AssistWording.ChangesAreSavedPreviewShowsTheOldPages(course.Code, sectionText));
        }

        var (held, declinedBy) = ClaimTheBuild(course, section, asked);
        if (held is not null) return (held, null);
        return (null, declinedBy == WorkLease.Previewing
            ? AssistWording.ChangesAreSavedPreviewShowsTheOldPages(course.Code, sectionText)
            : AssistWording.ChangesAreSavedWhileTheCourseIsBuilt(course.Code, sectionText));
    }

    /// <summary><c>outside assistant worked while a preview was open</c>: which of the three, never a page.</summary>
    private static void NoteAnOutsideAssistantMetAServedPreview(Course course, int section, string what) =>
        ActivityTrail.Note(ActivityTrail.Event.OutsideAssistantWorkedWhileAPreviewWasOpen,
            $"an outside assistant {what} — a preview of {course.Code} was open in Plantoir",
            course.Code, section);

    /// <summary>
    /// The claim, or the KIND of lease that declined it — returned with the
    /// result rather than kept in a field, so two calls cannot read each
    /// other's answer (bundle 6a ruling 5).
    /// </summary>
    private (WorkLease.Held? Held, string? DeclinedBy) ClaimTheBuild(Course course, int section, string asked,
                                                                     WorkLease.Asker asker = WorkLease.Asker.ABuild)
    {
        var claim = WorkLease.Take(_folder, course.Code, WorkLease.Building, section);
        if (WorkLease.InTheWay(asker, _folder, course.Code, claim.Claim, section) is not { } other)
            return (claim, null);
        claim.Dispose();
        ActivityTrail.Note(ActivityTrail.Event.BuildDeclinedCourseBusyElsewhere,
            WorkLease.DeclineTrailLine(asked, other, section), course.Code, section);
        return (null, other.Kind);
    }


    // ---- Rolling a course onto a real timetable --------------------------

    /// <summary>
    /// Work out what re-dating this section's classes onto a timetable would
    /// do, without touching anything.
    ///
    /// <paramref name="assignedPages"/> and <paramref name="assignedMeetings"/>
    /// are parallel: the page at each position takes the meeting number at the
    /// same position. Give neither and the NUMBERED classes, by unit and then
    /// by day (never by the dates they carry now, which a section part way
    /// through being re-dated has out of order, #1118), take the meetings by
    /// position, as the mac's <c>SectionReDatePlanner.plan</c> does: the dates
    /// on file and a timetable an outside assistant brings itself alike. The
    /// latter is written down whole as the dates on file, so any other
    /// arrangement would be undone by the teacher's next re-date.
    /// </summary>
    public ReDatePlan PlanReDate(
        string courseCode, int sectionNumber, Timetable timetable,
        IReadOnlyList<string> assignedPages, IReadOnlyList<int> assignedMeetings)
    {
        var course = Course(courseCode);
        int section = Section(course, sectionNumber);
        var classPages = ClassPages(course, section);

        if (classPages.Count == 0)
            throw new AssistRefusal($"{course.Code} Section {section} has no class pages to re-date.",
                course.Configuration.ClassNoun == ClassNoun.Meeting
                    ? AssistWording.NoNumberedClassPagesToReDateForAMeeting(course.Code, section) : null);
        if (assignedPages.Count != assignedMeetings.Count)
            throw new AssistRefusal(
                $"{assignedPages.Count} pages were given but {assignedMeetings.Count} meeting numbers — " +
                "they have to line up one for one.");

        var numbered = NumberedClasses(course, section, out _);
        var chosen = new List<(string Page, Meeting Meeting)>();
        // The meetings as the sheet has them, so a number names the sheet's own
        // row; the classes by position take its distinct days instead (below).
        IReadOnlyList<Meeting> days = timetable.Meetings;
        if (assignedPages.Count > 0)
        {
            foreach (var pair in assignedPages.Zip(assignedMeetings))
            {
                string path = Page(course, section, pair.First);
                if (timetable.ByNumber(pair.Second) is not { } meeting)
                    throw new AssistRefusal(
                        $"Block {timetable.Block} has no meeting {pair.Second}. " +
                        $"It runs 1 to {timetable.Meetings.Count}.");
                chosen.Add((path, meeting));
            }
        }
        else
        {
            if (numbered.Count == 0)
                throw new AssistRefusal(
                    AssistWording.NoNumberedClassPagesToReDate(course.Code, section),
                    AssistWording.NoNumberedClassPagesToReDate(course.Code, section, course.Configuration.ClassNoun));
            // One class a day, in date order, as the dates are written down and
            // as the mac's list is made: a day the sheet gives twice is one day.
            days = timetable.Meetings.OrderBy(meeting => meeting.Date).DistinctBy(meeting => meeting.Date).ToList();
            for (int i = 0; i < numbered.Count; i++)
                chosen.Add((numbered[i].Path, i < days.Count ? days[i] : days[^1]));
        }

        string tail = SiblingTimeAndOffset(course, section, classPages);
        var dates = new List<PlannedDate>();
        for (int i = 0; i < chosen.Count; i++)
        {
            var (path, meeting) = chosen[i];
            bool sectionLocal = PagePaths.IsSectionLocal(course.DirectoryPath, path);
            // Not UTF-8: left out, and its place in the count is kept, so the
            // classes after it get the days that are theirs (#1187, the mac's
            // SectionReDatePlanner.plan).
            if (!CanBeChanged(PagePaths.ResolveInside(_folder, path))) continue;
            bool isOverflow = i >= days.Count;
            bool isVisible = false;
            try
            {
                string full = PagePaths.ResolveInside(_folder, path);
                isVisible = !PageFrontmatter.IsDraft(File.ReadAllText(full), section);
            }
            catch { }
            bool unpublishes = isOverflow && isVisible;

            dates.Add(new PlannedDate(
                Title: Path.GetFileNameWithoutExtension(path),
                RelativePath: Relative(path),
                FrontmatterKey: PageFrontmatter.CreatedKeyFor(section, sectionLocal),
                Current: DateOf(course, section, path),
                New: meeting.Date,
                MeetingNumber: meeting.Number,
                Unpublishes: unpublishes));
        }

        // Year-round pages are settled BEFORE what a class brings, so a page
        // the section leans on all year is not claimed by whichever class
        // mentions it first; and a class is dated as a class only.
        var yearRound = ReferencePages(course, section);
        yearRound.ExceptWith(numbered.Select(each => Path.GetFullPath(each.Path)));
        yearRound.ExceptWith(chosen.Select(each => Path.GetFullPath(each.Page)));
        var taught = EveryClassAsTaught(course, section, numbered, dates, timetable.Meetings.Min(meeting => meeting.Date));
        var brought = PagesTheClassesBring(course, section, taught, yearRound);
        var materials = brought.Select(each => each.Page).ToList();

        // The first day of class is the earliest class's day — a section does
        // not span semesters, so there is exactly one. A class left out of the
        // plan is still taught on its day.
        DateOnly firstTaught = chosen.Min(each => each.Meeting.Date);
        if (taught.Count > 0 && taught[0].Day < firstTaught) firstTaught = taught[0].Day;
        var reference = ReferenceDates(course, section, yearRound, firstTaught);

        var moves = new List<ReDateMove>();
        foreach (var d in dates.Where(d => d.WillChange))
            moves.Add(new ReDateMove(d.Title, d.RelativePath, d.Current, d.New, ReDateReason.AClass, Unpublishes: d.Unpublishes));
        foreach (var (m, classTitle) in brought)
            moves.Add(new ReDateMove(m.Title, m.RelativePath, m.Current, m.New, ReDateReason.BroughtBy, ClassTitle: classTitle));
        foreach (var r in reference.Where(r => r.WillChange))
            moves.Add(new ReDateMove(r.Title, r.RelativePath, r.Current, r.New, ReDateReason.YearRound));

        var firstDay = chosen[0].Meeting.Date;
        var lastDay = chosen[^1].Meeting.Date;
        int spareDates = Math.Max(0, days.Count - chosen.Count);

        return new ReDatePlan
        {
            CourseCode = course.Code,
            SectionNumber = section,
            Block = timetable.Block,
            BringsATimetable = !timetable.IsTheDatesOnFile,
            HasNoDatesOnFile = !timetable.IsTheDatesOnFile && TimetableMemory.Read(_folder, course.Code, section) is null,
            Dates = dates,
            AllMeetings = timetable.Meetings.Select(meeting => meeting.Date).ToList(),
            Materials = materials,
            Reference = reference,
            NonTeachingDays = timetable.NonTeachingDays,
            UnusedMeetings = spareDates,
            Overflowing = Math.Max(0, numbered.Count - days.Count),
            Moves = moves,
            FirstDay = firstDay,
            LastDay = lastDay,
            ClassCount = chosen.Count,
            SpareDates = spareDates,
            // Every date this plan would set, including the year-round pages —
            // auditing without them warns about pages the same plan is about
            // to fix, which reads as a fault in the plan itself.
            Problems = ProblemsAfter(course, section,
                dates.Concat(materials).Concat(reference).ToList(), tail),
        };
    }

    /// <summary>One class of the section once the re-date is made; <see cref="InTheCall"/> when the re-date names it.</summary>
    private readonly record struct TaughtClass(string FullPath, string Title, DateOnly Day, bool InTheCall);

    /// <summary>
    /// The section's classes in the order they will be taught: the re-dated ones
    /// on their new days, and the numbered classes a re-date of only some of them
    /// leaves out on the days they have, so an earlier class still claims what it
    /// uses first and the first day of class is still the section's (#1118). A
    /// class left out whose date is before <paramref name="firstMeeting"/> is
    /// still on an earlier year's dates, and is no class of this one.
    /// </summary>
    private List<TaughtClass> EveryClassAsTaught(
        Course course, int section, IReadOnlyList<ClassRef> numbered,
        IReadOnlyList<PlannedDate> reDated, DateOnly firstMeeting)
    {
        var classes = new List<TaughtClass>();
        var named = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in reDated)
        {
            string full;
            try { full = Path.GetFullPath(PagePaths.ResolveInside(_folder, entry.RelativePath)); }
            catch { continue; }
            named.Add(full);
            classes.Add(new TaughtClass(full, entry.Title, entry.New, InTheCall: true));
        }
        foreach (var each in numbered)
        {
            string full = Path.GetFullPath(each.Path);
            if (named.Contains(full) || DayHeldBy(course, section, full) is not { } day || day < firstMeeting) continue;
            classes.Add(new TaughtClass(full, Path.GetFileNameWithoutExtension(full), day, InTheCall: false));
        }
        return classes.OrderBy(each => each.Day).ToList();
    }

    /// <summary>
    /// What the re-dated classes bring with them: every page a class links to,
    /// and what those link to, takes that class's new day. The mac's step 2 in
    /// <c>SectionReDatePlanner.plan</c>.
    ///
    /// The EARLIEST class claims a page several share, the first-use rule
    /// publishing and the course installer follow (<c>class-planning.json</c>,
    /// <c>datingPagesAClassBrings</c>). The walk stops at a class page, so what
    /// another class brings takes that class's day. The page takes the DAY,
    /// never its class's shift: where the class was already right, a shift of
    /// nothing left its page on last year's date (#1118). A class the re-date
    /// does not name claims its pages too, and they stay where they are.
    /// </summary>
    private List<(PlannedDate Page, string ClassTitle)> PagesTheClassesBring(
        Course course, int section, IReadOnlyList<TaughtClass> classes, IReadOnlySet<string> yearRound)
    {
        var brought = new List<(PlannedDate Page, string ClassTitle)>();
        LinkGraph graph;
        try { graph = LinkGraph.Build(course, section); }
        catch { return brought; }

        var classPaths = new HashSet<string>(
            ClassPages(course, section).Select(Path.GetFullPath), StringComparer.OrdinalIgnoreCase);
        var spokenFor = new HashSet<string>(yearRound, StringComparer.OrdinalIgnoreCase);
        var declared = course.Configuration.CurriculumFolders;

        foreach (var entry in classes)
        {
            string classPath = entry.FullPath;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { classPath };
            var queue = new Queue<string>();
            queue.Enqueue(classPath);
            while (queue.Count > 0)
            {
                foreach (string target in graph.TargetsOf(queue.Dequeue()))
                {
                    string page = Path.GetFullPath(target);
                    if (classPaths.Contains(page) || !seen.Add(page)) continue;
                    // A page already spoken for, a folder's landing page or a
                    // curriculum page is not dated here but is still followed.
                    queue.Enqueue(page);
                    if (LinkGraph.IsLandingPage(page) || !spokenFor.Add(page)) continue;
                    if (IsCurriculum(course.DirectoryPath, page, declared)) continue;
                    if (!entry.InTheCall) continue;

                    DateOnly? current = DateOf(course, section, page);
                    if (current == entry.Day) continue;
                    bool sectionLocal = PagePaths.IsSectionLocal(course.DirectoryPath, page);
                    brought.Add((new PlannedDate(
                        Title: Path.GetFileNameWithoutExtension(page),
                        RelativePath: Relative(page),
                        FrontmatterKey: PageFrontmatter.CreatedKeyFor(section, sectionLocal),
                        Current: current,
                        New: entry.Day,
                        MeetingNumber: 0), entry.Title));
                }
            }
        }
        return brought;
    }

    /// <summary>
    /// The date problems this re-date would LEAVE — audited against the new
    /// dates, not the current ones, so the teacher sees the world the change
    /// would create rather than the one it replaces. A curriculum page has no
    /// date here: the plan leaves the file's alone and the build gives the site
    /// its own, so last year's date in the file is not a problem (#1118).
    /// </summary>
    private List<string> ProblemsAfter(Course course, int section, IReadOnlyList<PlannedDate> dates, string tail)
    {
        var planned = new Dictionary<string, DateOnly>(StringComparer.OrdinalIgnoreCase);
        foreach (var date in dates)
        {
            try { planned[PagePaths.ResolveInside(_folder, date.RelativePath)] = date.New; }
            catch { }
        }

        var declared = course.Configuration.CurriculumFolders;
        DateOnly? Resolve(string path) =>
            planned.TryGetValue(Path.GetFullPath(path), out var moved) ? moved
            : IsCurriculum(course.DirectoryPath, Path.GetFullPath(path), declared) ? null
            : DateOf(course, section, path);

        LinkGraph graph;
        try { graph = LinkGraph.Build(course, section); }
        catch { return new List<string>(); }

        var classPages = ClassPages(course, section);
        var problems = DateAudit.Run(classPages, graph, Resolve, Relative, course.Configuration.Naming);

        var newDates = dates.Select(d => d.New).ToList();
        if (newDates.Count > 0)
        {
            var others = graph.Pages.Where(p => !classPages.Contains(p)).ToList();
            // A class the graph leaves out, not UTF-8, is no class here either (#1187).
            var inTheGraph = new HashSet<string>(graph.Pages, StringComparer.OrdinalIgnoreCase);
            var classes = classPages.Select(Path.GetFullPath).Where(inTheGraph.Contains).ToList();
            problems.AddRange(DateAudit.Stragglers(
                others, newDates.Min(), newDates.Max(), Resolve, Relative,
                daysOfTheClassesMoved: classes.Where(planned.ContainsKey).Select(each => planned[each]).ToList(),
                classesInAll: classes.Count));
        }
        return problems;
    }

    /// <summary>
    /// The time-of-day and offset a course already uses, so a class that never
    /// had a date joins the convention its siblings follow instead of
    /// inventing one.
    /// </summary>
    private string SiblingTimeAndOffset(Course course, int section, IReadOnlyList<string> classPages)
    {
        foreach (string path in classPages)
        {
            bool sectionLocal = PagePaths.IsSectionLocal(course.DirectoryPath, path);
            string key = PageFrontmatter.CreatedKeyFor(section, sectionLocal);
            try
            {
                if (ReadPlanned(path) is not { } text) continue;
                string? raw = PageFrontmatter.StoredText(text, key);
                if (raw is { Length: > 10 }) return raw[10..];
            }
            catch { }
        }
        return "T07:00:00.000-0400";
    }

    /// <summary>
    /// Cut a section loose from last year's website, so the next publish makes
    /// a new one instead of overwriting it.
    ///
    /// The marker under <c>.netlify_sites/</c> (or <c>.cloudflare_sites/</c>, <c>.github_sites/</c>)
    /// pins the section to a site whose name has the year in it —
    /// <c>exc2o-s1-2026-quillfeather</c>. Roll the course over without removing it
    /// and the first publish of the new year lands on last year's URL, which
    /// last year's students may still be reading.
    ///
    /// The marker is renamed rather than deleted: it holds the site id and
    /// admin URL, and a teacher who decides they wanted the old site after all
    /// has no other way back to it. <c>deploy.py</c> and <c>build_site.py</c>
    /// build exact marker paths and never glob the folder, so a
    /// <c>.previous-*.json</c> sitting beside them is inert.
    /// </summary>
    /// <remarks>
    /// <para><b>EVERY destination type, not just the course's primary — this
    /// used to <c>return</c> inside the first folder that held a marker.</b>
    /// Markers are keyed purely by destination TYPE and a course can carry
    /// additional targets, so a section pinned to both Netlify and Cloudflare
    /// had only its Netlify marker released and went on publishing over last
    /// year's Cloudflare site. Pinned by
    /// <c>contracts/file-formats.json</c> -&gt;
    /// <c>firstDeployMarkers.releasedWhenASectionRollsOver</c>.</para>
    ///
    /// <para><b>"Still pinned" is kept apart from "there was nothing to
    /// release"</b>, because both used to produce the same empty answer — so a
    /// marker that existed and could not be moved was reported as "this
    /// section had not been published anywhere yet", the opposite of the truth
    /// about the one fact this whole feature turns on.</para>
    /// </remarks>
    public SiteRelease ReleaseSite(Course course, int sectionNumber)
    {
        // Through the door, as ONE rollOver step of its own (#949 S7b2a): a
        // rollover plans its release into its own step (PlanSiteRelease);
        // this is only for a release asked for on its own. A step refused
        // whole leaves every record where it was, so each is still pinned.
        var step = NewUndoStep("rollOver", course.Code, sectionNumber);
        var planned = PlanSiteRelease(step, course, sectionNumber);
        if (!step.ChangesAnything) return planned;
        using var recording = UndoHistory.Record(_undo, $"cut section {sectionNumber} loose from its website");
        try { MakeTheUndoStep(step); recording.Done(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            if (error is not UndoStepLeftPartWayException) planned.BroughtIn?.PutBack();
            var stillPinned = new List<string>(planned.StillPinned);
            foreach (string marker in planned.Moved) stillPinned.Add(NameForTeacher(marker));
            return new SiteRelease([], stillPinned, planned.CouldNotRead);
        }
        return planned;
    }

    /// <summary>
    /// Plans the release of a section's website records into
    /// <paramref name="step"/> (#949 S7b2a; the mac's
    /// <c>DeployCommand.planSiteRelease</c>). First the Netlify record a
    /// deploy reads is brought into <c>.netlify_sites</c>
    /// (<see cref="BringInTheLegacyRecords"/>, #949 S7b3a, before the step and
    /// not in it); then each current record is read now and planned as a
    /// <c>moveApart</c> op to its kept name, so the records stand apart
    /// together at Undo once a deploy has written a new one, and each
    /// <c>from-built-output</c> leftover as a <c>setAside</c> op of its own,
    /// never in the kept files the teacher is told. A Netlify record no deploy
    /// goes on with a site from is never moved. A record that cannot be read
    /// (a folder in its place, a file shut to readers) is filed under
    /// could-not-read and not planned; one that cannot be moved is found when
    /// the step is made, which refuses the step whole.
    /// <para><b>A record of a host the course no longer deploys to</b> (#960)
    /// is set aside with the rest; one that cannot be read or brought in is
    /// left where it is and never mentioned, since no deploy goes there. One
    /// that can be read and cannot be moved still refuses the step whole. With
    /// <paramref name="onlyHostsNotInUse"/>, which a rollover that keeps the
    /// website passes, those are the ONLY records planned: left in its place,
    /// one would send a deploy to last year's website, unasked, once a teacher
    /// adds that host back (on Cloudflare, within the same calendar year, the
    /// name alone still does, unless a rollover to a new address gave it a word: #915). Cases: <c>rollOverSheet.recordsThatCount</c>.</para>
    /// </summary>
    internal SiteRelease PlanSiteRelease(UndoActionStep step, Course course, int sectionNumber, bool onlyHostsNotInUse = false)
    {
        bool netlifyIsInUse = WebHostsInUse(course).Contains("netlify");
        var kept = new List<string>();
        var moved = new List<string>();
        var stillPinned = new List<string>();
        var couldNotRead = new List<string>();
        // The older record is Netlify's. In use: kept with the website, or
        // brought in and what fails said. Not in use: what fails is left, unsaid.
        LegacyRecordsBroughtIn? broughtIn = null;
        bool anOlderRecordCouldNotBeRead = false;
        if (!netlifyIsInUse) broughtIn = BringInTheLegacyRecords(course, sectionNumber, [], []);
        else if (!onlyHostsNotInUse)
        {
            broughtIn = BringInTheLegacyRecords(course, sectionNumber, stillPinned, couldNotRead);
            // Only the bring-in has filed anything yet, so what is there is an older record.
            anOlderRecordCouldNotBeRead = couldNotRead.Count > 0 || AnOlderRecordIsBesideAnUnreadableOne(course, sectionNumber);
        }
        try
        {
            return PlanTheRecords(step, course, sectionNumber, onlyHostsNotInUse, kept, moved, stillPinned, couldNotRead)
                with { BroughtIn = broughtIn, AnOlderRecordCouldNotBeRead = anOlderRecordCouldNotBeRead };
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Exception said = StoppedAfterTheBringIn(error, broughtIn, course.Code, sectionNumber);
            if (ReferenceEquals(said, error)) throw;
            throw said;
        }
    }

    /// <summary>
    /// Whether an older Netlify record is there while the current one cannot
    /// be read, so what a deploy reads cannot be told and the older one was
    /// not brought in (the mac's <c>moveTheLegacyMarkerIn</c> refuses here too).
    /// </summary>
    private bool AnOlderRecordIsBesideAnUnreadableOne(Course course, int sectionNumber)
    {
        string current = CurrentMarkers(course, sectionNumber)[0];
        if (!File.Exists(current) && !Directory.Exists(current)) return false;
        if (NetlifyRecords.BytesOf(current) is not null) return false;
        foreach (string older in LegacyRecords(_folder, course, sectionNumber))
        {
            if (File.Exists(older) || Directory.Exists(older)) return true;
        }
        return false;
    }

    /// <summary>The records' ops of <see cref="PlanSiteRelease"/>, once the bring-in is made.</summary>
    private SiteRelease PlanTheRecords(UndoActionStep step, Course course, int sectionNumber, bool onlyHostsNotInUse, List<string> kept,
                                       List<string> moved, List<string> stillPinned, List<string> couldNotRead)
    {
        HashSet<string> hostsInUse = WebHostsInUse(course);
        string current = Path.Combine(course.DirectoryPath, ".netlify_sites", $"section{sectionNumber}.json");
        string? netlifySite = NetlifyRecords.SiteADeployGoesOnWith(current, LegacyRecords(_folder, course, sectionNumber));
        string stamp = DateText.Invariant(MomentOfTheRollover ?? DateTime.Now, "yyyy-MM-dd_HHmmss");
        var names = new KeptNames();
        foreach (string marker in CurrentMarkers(course, sectionNumber))
        {
            bool isInUse = hostsInUse.Contains(HostOfMarker(marker));
            if (isInUse && onlyHostsNotInUse) continue;
            if (!File.Exists(marker) && !Directory.Exists(marker)) continue;   // nothing pinning this destination
            // A folder in its place, or bytes that cannot be read.
            if (NetlifyRecords.BytesOf(marker) is null)
            {
                if (isInUse) couldNotRead.Add(NameForTeacher(marker));
                continue;
            }
            // Read, and no deploy goes on with a site from it: not the
            // section's website, never moved and never pinned (the mac's
            // round four).
            if (marker == current && netlifySite is null) continue;
            string keptPath = names.Choose(marker, stamp);
            step.MoveAFile(marker, keptPath, UndoOp.MoveApart, todaysUndoKeepsIt: true);
            kept.Add(NameForTeacher(keptPath));
            moved.Add(marker);
        }
        // The stale leftovers brought in from the built output (now or by an
        // earlier rollover), each set aside on its own and in today's undo
        // with the records, never in the kept files.
        string sites = Path.Combine(course.DirectoryPath, ".netlify_sites");
        var setAside = new List<string>();
        bool leftoversStay = onlyHostsNotInUse && hostsInUse.Contains("netlify");
        foreach (string leftover in NetlifyRecords.Leftovers(sites, NetlifyRecords.FromBuiltOutput, sectionNumber))
        {
            if (leftoversStay || NetlifyRecords.BytesOf(leftover) is null) continue;
            step.MoveAFile(leftover, names.Choose(leftover, stamp), UndoOp.SetAside, todaysUndoKeepsIt: true);
            setAside.Add(leftover);
        }
        return new SiteRelease(kept, stillPinned, couldNotRead) { Moved = moved, SetAside = setAside };
    }

    /// <summary>The web hosts the course deploys to now, the primary and every additional destination; a folder is not one (#960).</summary>
    private static HashSet<string> WebHostsInUse(Course course)
    {
        var hosts = new HashSet<string>(StringComparer.Ordinal);
        foreach (var destination in course.Configuration.AllDeployDestinations)
        {
            if (destination.Type != "local_folder") hosts.Add(destination.Type);
        }
        return hosts;
    }

    /// <summary>The section's current records, <c>.netlify_sites</c>, then <c>.cloudflare_sites</c> and <c>.github_sites</c>.</summary>
    private static List<string> CurrentMarkers(Course course, int sectionNumber)
    {
        var markers = new List<string>();
        foreach (string folder in Models.DeployCommand.MarkerFolderNames)
            markers.Add(Path.Combine(course.DirectoryPath, folder, $"section{sectionNumber}.json"));
        return markers;
    }

    /// <summary>The web host whose record this is, by the folder it is in.</summary>
    private static string HostOfMarker(string marker) => Path.GetFileName(Path.GetDirectoryName(marker)) switch
    {
        ".cloudflare_sites" => "cloudflare_pages",
        ".github_sites" => "github_pages",
        _ => "netlify",
    };

    /// <summary>The legacy Netlify record's place in each of <see cref="LegacyMarkerHomes"/>, in their order.</summary>
    internal static List<string> LegacyRecords(string workingFolder, Course course, int sectionNumber)
    {
        var records = new List<string>();
        foreach (string home in LegacyMarkerHomes(workingFolder, course, sectionNumber))
            records.Add(Path.Combine(home, LegacyMarkerFileName));
        return records;
    }

    /// <summary>
    /// Brings the section's legacy Netlify records into <c>.netlify_sites</c>
    /// (#949 S7b3a; the mac's <c>LegacyNetlifyRecord.moveTheLegacyMarkerIn</c>),
    /// before the rollover's step, so the step can name what it moves. Only
    /// for a section on a website (<see cref="NetlifyRecords.SiteADeployGoesOnWith"/>):
    /// <list type="bullet">
    /// <item>the legacy record a deploy reads (no current record that
    /// parses) is written whole in the current record's place and removed
    /// from its home, as a deploy's migration does; a current record there
    /// that does not parse is first moved to
    /// <c>section&lt;N&gt;.unreadable[.&lt;k&gt;].json</c>, never moved again;</item>
    /// <item>every other legacy record that parses must leave its home: one
    /// saying the same as the current record (parsed, never by bytes), or
    /// holding a leftover's bytes, is only removed; any other comes in as
    /// <c>section&lt;N&gt;.from-built-output[.&lt;k&gt;].json</c>, which the
    /// step sets aside.</item>
    /// </list>
    /// A legacy record that does not parse stays where it is: no deploy reads
    /// it. A record that cannot be read is filed under could-not-read; a part
    /// that cannot be written or removed changes back what came before it and
    /// leaves that legacy record still pinned (today's sentences; the mac's own
    /// refusal has no Windows constant).
    /// </summary>
    private LegacyRecordsBroughtIn? BringInTheLegacyRecords(Course course, int sectionNumber, List<string> stillPinned, List<string> couldNotRead)
    {
        string sites = Path.Combine(course.DirectoryPath, ".netlify_sites");
        string current = Path.Combine(sites, $"section{sectionNumber}.json");
        List<string> legacies = LegacyRecords(_folder, course, sectionNumber);
        var legacyBytes = new List<(string Path, byte[] Bytes)>();
        foreach (string legacy in legacies)
        {
            if (!File.Exists(legacy) && !Directory.Exists(legacy)) continue;
            if (NetlifyRecords.BytesOf(legacy) is { } bytes) legacyBytes.Add((legacy, bytes));
            else couldNotRead.Add(NameForTeacher(legacy));
        }
        if (legacyBytes.Count == 0) return null;
        // A current record there that cannot be read: what a deploy reads
        // cannot be told now, so nothing is brought in (the planner files it).
        if ((File.Exists(current) || Directory.Exists(current)) && NetlifyRecords.BytesOf(current) is null) return null;
        bool madeTheFolder = !Directory.Exists(sites);
        NetlifyRecords.RemoveHalfWrittenCopies(sites, sectionNumber);
        if (NetlifyRecords.SiteADeployGoesOnWith(current, legacies) is null) return null;

        var broughtIn = new LegacyRecordsBroughtIn(sites, current, madeTheFolder);
        string? read = NetlifyRecords.RecordADeployReads(current, legacies);
        if (read is not null && read != current)
        {
            byte[] bytes = legacyBytes.Find(each => each.Path == read).Bytes;
            if (!BringInTheSectionsRecord(bytes, read, current, sectionNumber, madeTheFolder, BringInDiesAfterWriting, out string? aside))
            {
                stillPinned.Add(NameForTeacher(read));
                return null;
            }
            broughtIn.Records.Add((read, current, bytes));
            broughtIn.UnreadableSetAsideAt = aside;
        }
        System.Text.Json.JsonElement? currentParsed = NetlifyRecords.BytesOf(current) is { } now ? NetlifyRecords.Parsed(now) : null;
        foreach ((string legacy, byte[] bytes) in legacyBytes)
        {
            if (legacy == read) continue;
            if (NetlifyRecords.Parsed(bytes) is not { } parsed) continue;   // no deploy reads it, before or after
            bool sameAsARecordThere = currentParsed is { } there && System.Text.Json.JsonElement.DeepEquals(there, parsed);
            foreach (string leftover in NetlifyRecords.Leftovers(sites, NetlifyRecords.FromBuiltOutput, sectionNumber))
            {
                if (NetlifyRecords.BytesOf(leftover) is { } leftoverBytes && leftoverBytes.AsSpan().SequenceEqual(bytes))
                    sameAsARecordThere = true;
            }
            if (sameAsARecordThere)
            {
                if (TryDelete(legacy)) broughtIn.Records.Add((legacy, null, bytes));
                else stillPinned.Add(NameForTeacher(legacy));
                continue;
            }
            string place = NetlifyRecords.NextFreeLeftover(sites, NetlifyRecords.FromBuiltOutput, sectionNumber);
            if (!NetlifyRecords.PlaceWhole(bytes, place, BringInDiesAfterWriting)) { stillPinned.Add(NameForTeacher(legacy)); continue; }
            if (TryDelete(legacy)) broughtIn.Records.Add((legacy, place, bytes));
            else
            {
                TryDelete(place);
                stillPinned.Add(NameForTeacher(legacy));
            }
        }
        return broughtIn.Records.Count > 0 ? broughtIn : null;
    }

    /// <summary>
    /// The legacy record a deploy reads, written whole in the current
    /// record's place and removed from its home; a current record there that
    /// no deploy can parse moved out of the way first. Each part that fails
    /// changes back what came before it; false then.
    /// </summary>
    private static bool BringInTheSectionsRecord(byte[] bytes, string legacy, string current, int sectionNumber, bool madeTheFolder,
                                                 Func<string, bool>? diesAfterWriting, out string? aside)
    {
        string sites = Path.GetDirectoryName(current)!;
        aside = null;
        if (File.Exists(current))
        {
            string place = NetlifyRecords.NextFreeLeftover(sites, NetlifyRecords.Unreadable, sectionNumber);
            try { File.Move(current, place, overwrite: false); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; }
            aside = place;
        }
        bool placed = NetlifyRecords.PlaceWhole(bytes, current, diesAfterWriting);
        if (placed && TryDelete(legacy)) return true;
        if (placed) TryDelete(current);
        if (aside is not null)
        {
            try { File.Move(aside, current, overwrite: false); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
        aside = null;
        if (madeTheFolder) NetlifyRecords.RemoveIfEmpty(sites);
        return false;
    }

    /// <summary>
    /// What a refused rollover says after its bring-in (#949 S7b3b; the mac's
    /// <c>makeTheRolloverStep</c> and <c>RolloverStoppedAfterARecordMoved</c>):
    /// the bring-in is put back, and <paramref name="error"/> itself is
    /// answered when everything went back, so "Nothing was changed" is true;
    /// otherwise a <see cref="RolloverStoppedAfterARecordMovedException"/>
    /// saying what stopped it, and where each record is now goes to the
    /// activity record alone (ruling 211.26I). Never for a step left part way or stopped
    /// at a kill: the step's own before names the record where it is, and
    /// recovery settles the step from that.
    /// </summary>
    private Exception StoppedAfterTheBringIn(Exception error, LegacyRecordsBroughtIn? broughtIn, string courseCode, int section)
    {
        if (broughtIn is null || error is UndoStepLeftPartWayException or RolloverStoppedAfterARecordMovedException) return error;
        LegacyRecordsBroughtIn.NotPutBack stillMoved = broughtIn.PutBack();
        if (stillMoved.Records.Count == 0 && stillMoved.UnreadableStillAt is null) return error;
        var moved = new List<string>();
        foreach ((string legacy, string place) in stillMoved.Records)
        {
            moved.Add(place == broughtIn.Current
                ? RolloverStillMovedWording.RecordStillMoved(NameForTeacher(legacy), NameForTeacher(place))
                : RolloverStillMovedWording.LeftoverStillMoved(NameForTeacher(legacy), NameForTeacher(place)));
        }
        if (stillMoved.UnreadableStillAt is { } aside)
            moved.Add(RolloverStillMovedWording.UnreadableStillMoved(NameForTeacher(broughtIn.Current), NameForTeacher(aside)));
        ActivityTrail.Note(ActivityTrail.Event.ActionMetAnError, RolloverStillMovedWording.Line(moved), courseCode, section);
        return new RolloverStoppedAfterARecordMovedException(ReasonItStopped(error), error);
    }

    /// <summary>
    /// What a rollover says when its one step did not go in (#949 S7b3b; the
    /// mac's <c>saidWhenTheRolloverStopped</c>): as any action's
    /// (<see cref="RefusalForAStepThatStopped"/>), after the bring-in is put
    /// back; when it could not wholly be, that the section was not rolled over
    /// and what stopped it (ruling 217.6). When everything is back, a full disk
    /// or a read-only page of the teacher's is said with what to do; when what stopped it was the old
    /// website's record of published pages, that sentence whole, with no
    /// file's name (#958). <paramref name="pages"/> are those it would have
    /// given a new date, none where no date changes.
    /// </summary>
    internal AssistRefusal RefusalForARolloverThatStopped(Exception error, string what, string courseCode, int section, SiteRelease? released,
                                                          IEnumerable<PlannedDate> pages) =>
        RefusalForARolloverThatStopped(error, said => RefusalForAStepThatStopped(said, what, section), courseCode, section, released, pages);

    /// <summary>The same for a rollover that stopped at words naming classes, the teacher's in the course's own noun (#1031).</summary>
    internal AssistRefusal RefusalForARolloverThatStopped(Exception error, PartWayWhat what, string courseCode, int section, SiteRelease? released,
                                                          IEnumerable<PlannedDate> pages) =>
        RefusalForARolloverThatStopped(error, said => RefusalForAStepThatStopped(said, what, NounForCourse(courseCode), section),
                                       courseCode, section, released, pages);

    private AssistRefusal RefusalForARolloverThatStopped(Exception error, Func<Exception, AssistRefusal> refusalForTheStep, string courseCode,
                                                         int section, SiteRelease? released, IEnumerable<PlannedDate> pages)
    {
        Exception said = StoppedAfterTheBringIn(error, released?.BroughtIn, courseCode, section);
        if (said is RolloverStoppedAfterARecordMovedException moved)
            return new AssistRefusal(RolloverStillMovedWording.DidNotHappen(courseCode, section, moved.Message),
                moved.InnerException is ClassDatesNotReadException unread
                    ? RolloverStillMovedWording.DidNotHappen(courseCode, section, unread.ForTheTeacher) : null);
        RollOverLastStep.Stop? stoppedAt = RollOverLastStep.WhatStopped(said, section, pages, _folder);
        // Before the record of published pages: a full disk is said wherever it filled (rulings 222.1 and 222.15).
        if (SaveThatStopped.WhatToDoAndAskAgain(said, _folder) is { } whatToDo)
            return new AssistRefusal(RolloverStillMovedWording.DidNotHappen(courseCode, section, whatToDo)) { RollOverStoppedAt = stoppedAt };
        if (LinksChecklist.TheRecordCouldNotBeUpdated(said, section))
            return new AssistRefusal(AssistWording.RolloverCouldNotUpdateThePublishedPagesRecord) { RollOverStoppedAt = stoppedAt };
        AssistRefusal refusal = refusalForTheStep(said);
        return stoppedAt is null ? refusal : new AssistRefusal(refusal.Message, refusal.ForTheTeacher) { RollOverStoppedAt = stoppedAt };
    }

    /// <summary>
    /// From the menu, an older website record that could not be brought in,
    /// because it could not be read or could not leave the built website,
    /// stops the rollover whole, as on the Mac (#957): the last step said a
    /// new address, so going on with the old one would change what the
    /// teacher read. Thrown before the step is made, so nothing is changed
    /// once the bring-in is put back. A CURRENT record that cannot be read,
    /// with no older one there, does not stop it: the finished sentence says
    /// Plantoir could not tell. An assistant's rollover goes on and says so in
    /// its answer, as before.
    /// </summary>
    internal void StopWhenAnOlderRecordStays(SiteRelease? released)
    {
        if (SpeaksFromTheMenu && released is { SomethingIsStillPinned: true } or { AnOlderRecordCouldNotBeRead: true }) throw new OlderRecordNotBroughtInException();
    }

    /// <summary>An older website record that could not be brought in (<see cref="StopWhenAnOlderRecordStays"/>).</summary>
    internal sealed class OlderRecordNotBroughtInException()
        : IOException(AssistWording.RollOverStoppedAtTheOldWebsite + " " + AssistWording.RollOverMayBeUsingIt);

    /// <summary>A rollover refused after its bring-in, which could not wholly be put back: its message is what stopped it, said last (<see cref="RolloverStillMovedWording.DidNotHappen"/>).</summary>
    internal sealed class RolloverStoppedAfterARecordMovedException(string said, Exception underlying) : IOException(said, underlying);

    /// <summary>
    /// What <see cref="BringInTheLegacyRecords"/> did, so a rollover refused
    /// after it can put it back (the mac's <c>LegacyMarkerBroughtIn</c>).
    /// Made and read by one planning call and its caller, on one thread.
    /// </summary>
    internal sealed class LegacyRecordsBroughtIn(string sites, string current, bool madeTheFolder)
    {
        // ---- Stored properties ----

        /// <summary>The <c>.netlify_sites</c> folder.</summary>
        internal string Sites { get; } = sites;

        /// <summary>The current record's place.</summary>
        internal string Current { get; } = current;

        /// <summary>Whether the bring-in made <see cref="Sites"/>.</summary>
        internal bool MadeTheFolder { get; } = madeTheFolder;

        /// <summary>Each legacy record that left its home: where it was, where its bytes are now (null: only removed, a record there says the same), and its bytes.</summary>
        internal List<(string Legacy, string? Place, byte[] Bytes)> Records { get; } = [];

        /// <summary>Where a current record no deploy could read was moved to free its place, or null.</summary>
        internal string? UnreadableSetAsideAt { get; set; }

        /// <summary>What could not be put back: each record still at its place, and the unreadable record still aside.</summary>
        internal sealed record NotPutBack(List<(string Legacy, string Place)> Records, string? UnreadableStillAt);

        // ---- Functions ----

        /// <summary>
        /// Puts each legacy record back in its home, whole and never over
        /// anything, and removes it from its place only while that still holds
        /// exactly its bytes; then the unreadable record back in its place,
        /// once that is free; then the folder the bring-in made, when empty.
        /// </summary>
        internal NotPutBack PutBack()
        {
            var stillMoved = new List<(string Legacy, string Place)>();
            bool currentIsFree = true;
            for (int index = Records.Count - 1; index >= 0; index--)
            {
                (string legacy, string? place, byte[] bytes) = Records[index];
                if (!PutBackOne(legacy, place, bytes))
                {
                    if (place is not null) stillMoved.Add((legacy, place));
                    if (place == Current) currentIsFree = false;
                }
            }
            stillMoved.Reverse();
            string? unreadableStillAt = UnreadableSetAsideAt;
            if (unreadableStillAt is not null && currentIsFree && !File.Exists(Current) && !Directory.Exists(Current))
            {
                try { File.Move(unreadableStillAt, Current, overwrite: false); unreadableStillAt = null; }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            }
            if (MadeTheFolder) NetlifyRecords.RemoveIfEmpty(Sites);
            return new NotPutBack(stillMoved, unreadableStillAt);
        }

        private static bool PutBackOne(string legacy, string? place, byte[] bytes)
        {
            if (File.Exists(legacy) || Directory.Exists(legacy)) return false;
            if (!NetlifyRecords.PlaceWhole(bytes, legacy)) return false;
            if (place is null) return true;
            if (NetlifyRecords.BytesOf(place) is { } there && there.AsSpan().SequenceEqual(bytes) && TryDelete(place)) return true;
            TryDelete(legacy);
            return false;
        }
    }

    /// <summary>Deletes one file by its path; false when it is still there.</summary>
    private static bool TryDelete(string path)
    {
        try { File.Delete(path); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; }
        return !File.Exists(path);
    }

    /// <summary>
    /// Whether a section is on a website a rollover would release (the mac's
    /// <c>DeployCommand.sectionIsPinned</c>; <c>rollOverSheet.factKeys.sectionIsPinned</c>):
    /// a Cloudflare or GitHub Pages record there; a Netlify record, current or legacy, that
    /// cannot be read (what it names cannot be told); or a site a deploy goes
    /// on with, by the same rule the release asks. Only a record of a host the
    /// course deploys to NOW counts (#960): the next deploy does not go to the
    /// website any other record names. Cases: <c>rollOverSheet.recordsThatCount</c>.
    /// </summary>
    public static bool SectionIsPinned(string workingFolder, Course course, int sectionNumber)
    {
        HashSet<string> hostsInUse = WebHostsInUse(course);
        List<string> markers = CurrentMarkers(course, sectionNumber);
        string current = markers[0];
        foreach (string marker in markers.Skip(1))
        {
            if (hostsInUse.Contains(HostOfMarker(marker)) && (File.Exists(marker) || Directory.Exists(marker))) return true;
        }
        // What is left to ask is Netlify's: the current record and the older one.
        if (!hostsInUse.Contains("netlify")) return false;
        List<string> legacies = LegacyRecords(workingFolder, course, sectionNumber);
        foreach (string record in (string[])[current, .. legacies])
        {
            // A folder in the record's place is an unreadable record, as on the mac (#899 night-2w).
            if ((File.Exists(record) || Directory.Exists(record)) && NetlifyRecords.BytesOf(record) is null) return true;
        }
        return NetlifyRecords.SiteADeployGoesOnWith(current, legacies) is not null;
    }

    /// <summary>
    /// The kept names one step chooses (the mac's <c>DeployCommand.KeptNames</c>):
    /// <c>&lt;name&gt;.previous-&lt;stamp&gt;.json</c>, then <c>.2</c>, <c>.3</c>
    /// and on, never a place already chosen and never one on disk.
    /// Confined to the one planning call that makes it.
    /// </summary>
    internal sealed class KeptNames
    {
        // ---- Stored properties ----
        private readonly HashSet<string> _chosen = new(StringComparer.OrdinalIgnoreCase);

        // ---- Functions ----
        internal string Choose(string record, string stamp)
        {
            string home = Path.GetDirectoryName(record)!;
            string stem = Path.GetFileNameWithoutExtension(record);
            string extension = Path.GetExtension(record);
            for (int count = 1; ; count++)
            {
                string tail = count == 1 ? "" : "." + count.ToString(System.Globalization.CultureInfo.InvariantCulture);
                string place = Path.Combine(home, $"{stem}.previous-{stamp}{tail}{extension}");
                if (_chosen.Contains(place) || File.Exists(place) || Directory.Exists(place)) continue;
                _chosen.Add(place);
                return place;
            }
        }
    }

    /// <summary>
    /// The folders a legacy <c>.netlify_site.json</c> could be sitting in, in
    /// the order they are tried.
    /// </summary>
    /// <remarks>
    /// One known divergence, inherited rather than introduced:
    /// <c>BuildOutputLocation.BuildsRootFor</c> falls back to
    /// <c>AppDataRoot</c>, which <c>--state-dir</c> redirects (in the window,
    /// and since #641 in the window's own <c>plantoir-mcp</c>, which it is
    /// handed to), while the launchers compute the same root from the real
    /// <c>%LOCALAPPDATA%</c>. So a run started with <c>--state-dir</c> looks for the legacy marker
    /// somewhere the launcher would never have put one and finds nothing —
    /// the same hazard <c>run-ui-tests.ps1</c> already warns about, and
    /// harmless here because it can only cause a release to be skipped, never
    /// a wrong file to be moved.
    /// </remarks>
    private static IEnumerable<string> LegacyMarkerHomes(string workingFolder, Course course, int sectionNumber)
    {
        string fromBuildRoot;
        try
        {
            fromBuildRoot = BuildOutputLocation.ForSection(
                BuildOutputLocation.BuildsRootFor(workingFolder), course.Code, sectionNumber);
        }
        catch { fromBuildRoot = ""; }
        if (fromBuildRoot.Length > 0) yield return fromBuildRoot;

        yield return Path.Combine(course.DirectoryPath, ".merged_output", $"section{sectionNumber}");
    }

    /// <summary>The legacy marker's file name, in each of <see cref="LegacyMarkerHomes"/>.</summary>
    private const string LegacyMarkerFileName = ".netlify_site.json";

    /// <summary>
    /// The name a released marker is kept under.
    ///
    /// <para><b>Frozen, and shared with the mac</b> (<c>DeployCommand.releasedMarkerName</c>),
    /// so a teacher who wants back onto last year's website is told the same
    /// filename whichever app they are sitting at. Pinned in
    /// <c>contracts/file-formats.json</c> -&gt; <c>firstDeployMarkers</c>.</para>
    /// </summary>
    public static string ReleasedMarkerName(int sectionNumber, string stamp) =>
        $"section{sectionNumber}.previous-{stamp}.json";

    /// <summary>
    /// A marker named the way a teacher would find it — the folder it sits in
    /// and the file, without the rest of the path.
    /// </summary>
    /// <remarks>
    /// Not <see cref="Relative"/>, which is relative to the WORKING FOLDER: on
    /// this platform the built output lives outside it, so a legacy marker
    /// would be named with a run of <c>..\..\</c> nobody could use. The mac
    /// says it this way too, and the sentence carrying it is shared.
    /// </remarks>
    private static string NameForTeacher(string path) =>
        (Path.GetFileName(Path.GetDirectoryName(path)) ?? "") + "/" + Path.GetFileName(path);

    /// <summary>What cutting a section loose actually managed.</summary>
    /// <param name="KeptFiles">Where last year's details were put, for each destination released.</param>
    /// <param name="StillPinned">
    /// Destinations this section is STILL pinned to, because releasing them
    /// failed — kept apart from "there was nothing to release", which is the
    /// distinction that matters.
    /// </param>
    /// <param name="CouldNotRead">
    /// Records that exist but could not be READ (#899 night-2w, the mac's
    /// <c>couldNotRead</c>), so whether the section is still tied to last
    /// year's website cannot be told. Kept apart from <paramref name="StillPinned"/>,
    /// which holds only records that were read and could not be moved: the
    /// teacher is told two different things.
    /// </param>
    public sealed record SiteRelease(IReadOnlyList<string> KeptFiles, IReadOnlyList<string> StillPinned,
                                     IReadOnlyList<string> CouldNotRead)
    {
        /// <summary>The records planned to move, full paths, in the order walked.</summary>
        internal IReadOnlyList<string> Moved { get; init; } = [];

        /// <summary>The stale leftovers planned to be set aside, full paths (#949 S7b3 fix): in today's undo with the records, as the mac's planSiteRelease puts them (499-510).</summary>
        internal IReadOnlyList<string> SetAside { get; init; } = [];

        /// <summary>What the bring-in before the step did, put back when the step is then refused (#949 S7b3b); null when it moved nothing.</summary>
        internal LegacyRecordsBroughtIn? BroughtIn { get; init; }

        /// <summary>
        /// Whether an OLDER record of a host in use was left in the built
        /// website because it, or the current record beside it, could not be
        /// read: the menu's rollover stops there (<see cref="StopWhenAnOlderRecordStays"/>).
        /// </summary>
        internal bool AnOlderRecordCouldNotBeRead { get; init; }

        /// <summary>Whether this section was pinned to any website at all.</summary>
        public bool ReleasedAnything => KeptFiles.Count > 0;

        /// <summary>
        /// Whether anything was left pinned — either because a release failed
        /// or because only some of several destinations came loose.
        /// </summary>
        public bool SomethingIsStillPinned => StillPinned.Count > 0;

        /// <summary>Whether any record could not be read, so nothing can be said about it.</summary>
        public bool ARecordCouldNotBeRead => CouldNotRead.Count > 0;
    }

    /// <summary>
    /// A rollover's website records, released inside its one step (#949
    /// S7b2a): the caller decides the website BEFORE the step and passes one
    /// of these in; what the release managed is read from it after, to say
    /// the same sentences as before. Made by one call and read by it alone.
    /// </summary>
    public sealed class WebsiteRelease
    {
        /// <summary>
        /// The rollover KEEPS the website (#960): only the section's records of
        /// hosts the course no longer deploys to are set aside, and a deploy set
        /// for later stays on. False: every record is, onto a new website.
        /// </summary>
        public bool KeepsTheWebsite { get; init; }

        /// <summary>What the website rule said before the step, which changes what is on disk: the reply goes by this, never by asking again.</summary>
        public RollOverFromTheMenu.Website Rule { get; init; } = RollOverFromTheMenu.Website.Asked;

        /// <summary>What the teacher chose for each custom domain of the old website (#957), carried out in the same step.</summary>
        public IReadOnlyList<RollOverCustomDomain.Question> Domains { get; init; } = [];

        /// <summary>The word that tells the new website's address from the old one's (#915); null when none is needed.</summary>
        public RollOverAddressWord.Question? Word { get; init; }

        /// <summary>Each file naming the next new website that the step writes or removes: today's undo keeps them with the records.</summary>
        internal List<string> AddressFiles { get; } = [];

        /// <summary>What was planned and made; null until the step is made.</summary>
        public SiteRelease? Released { get; internal set; }

        /// <summary>Each deploy set for later planned off in the step (#949 S7b2b): its target and section.</summary>
        internal List<(string Target, int Section)> Schedules { get; } = [];

        /// <summary>A deploy set for later whose files could not be read now: left as it is, said as not turned off.</summary>
        internal bool AScheduleCouldNotBeRead { get; set; }

        /// <summary>Each planned one Task Scheduler would not remove, taken out of the step before it was made.</summary>
        internal List<string> NotTurnedOff { get; } = [];

        /// <summary>What became of the deploys set for later, as the mac's <c>makeTheRolloverStep</c> answers it.</summary>
        public RolloverScheduleOutcome Schedule
        {
            get
            {
                if (AScheduleCouldNotBeRead || NotTurnedOff.Count > 0) return RolloverScheduleOutcome.CouldNotTurnOff;
                return Schedules.Count > 0 ? RolloverScheduleOutcome.TurnedOff : RolloverScheduleOutcome.NoneWasSet;
            }
        }
    }

    /// <summary>What became of a publish that was set to happen on its own.</summary>
    public enum RolloverScheduleOutcome { NoneWasSet, TurnedOff, CouldNotTurnOff }

    /// <summary>
    /// What a rollover onto a new website plans besides its records: the
    /// custom domains' choices, carried out for a section on no website now
    /// too, whose old one the question was about (#915,
    /// <c>addressWord.domains</c>); and its deploys set for later off, only
    /// when it is cut loose from a website (#949 S7b2b). Neither when nothing
    /// was released because a record is still in place or could not be read:
    /// the reply then says that no new website was started.
    /// </summary>
    private void PlanWhatGoesWithTheOldWebsite(UndoActionStep step, Course course, int section, WebsiteRelease? newWebsite, SiteRelease? released)
    {
        if (newWebsite is null || released is null || newWebsite.KeepsTheWebsite) return;
        if (!released.ReleasedAnything && (released.SomethingIsStillPinned || released.ARecordCouldNotBeRead)) return;
        PlanTheDomains(step, course, section, newWebsite);
        if (released.ReleasedAnything) PlanScheduledPublishesOff(step, course, section, newWebsite);
    }

    /// <summary>
    /// The teacher's choice for each custom domain, planned into the
    /// rollover's step (#957; the mac's <c>planTheDomains</c>). Settings that
    /// cannot be read stop the rollover: the choice is never dropped in silence.
    /// </summary>
    private static void PlanTheDomains(UndoActionStep step, Course course, int section, WebsiteRelease release)
    {
        bool somethingChanges = false;
        foreach (var domain in release.Domains)
        {
            if (domain.Choice != RollOverCustomDomain.Choice.Keep) somethingChanges = true;
        }
        if (!somethingChanges) return;
        try
        {
            course.Configuration.PlanRecordOnDisk(settings => RollOverCustomDomain.CarryingOut(release.Domains, section, settings),
                                                  course.ConfigFilePath, step);
        }
        catch (Exception error) when (error is Newtonsoft.Json.JsonException or InvalidDataException)
        {
            throw new IOException(error.Message, error);
        }
    }

    /// <summary>
    /// The name the next new Cloudflare or GitHub Pages website gets, planned into the
    /// rollover's step (#915; the mac's <c>planTheAddress</c>): the chosen
    /// word's, or none, a word from an earlier rollover then going, unless it
    /// is still waiting to be used. Planned before the records are, so that
    /// what they say of the address is still what the teacher saw. A rollover
    /// that keeps the website leaves the file while the course deploys to
    /// that host. When it does not, the file goes with the old record, or a
    /// deploy to that host added back in a later year would go on with the old
    /// website by this name.
    /// </summary>
    private static void PlanTheAddress(UndoActionStep step, Course course, int section, WebsiteRelease release)
    {
        foreach (string host in RollOverAddressWord.DestinationTypes)
        {
            if (release.KeepsTheWebsite && RollOverFromTheMenu.DeploysTo(host, course)) continue;
            string path = RollOverAddressWord.WaitingPath(course.DirectoryPath, section, host);
            string? before = step.ReadTextIfAny(path);
            if (release.Word is { } chosen && chosen.NameOn(host) is { } name)
            {
                string after = RollOverAddressWord.WaitingText(chosen.Word, name);
                if (before == after) continue;
                step.Write(path, after);
            }
            else
            {
                if (before is null || RollOverFromTheMenu.WordQuestion(course, section, DateTime.Now.Year)?.NameOn(host) is not null) continue;
                step.Remove(path);
            }
            release.AddressFiles.Add(path);
        }
    }

    /// <summary>The deploys set for later of this working folder's section.</summary>
    private IEnumerable<TaskScheduling.ScheduledTask> ScheduledDeploysOf(Course course, int section) =>
        TaskScheduling.InFolder(_folder).Where(task => TaskScheduling.SameCode(task.CourseCode, course.Code) && task.Section == section);

    /// <summary>
    /// What the last step of Roll Over… shows beside the pages' dates (#957),
    /// read from the disk and Task Scheduler as the rollover itself will read
    /// them. Changes nothing.
    /// </summary>
    public RollOverLastStep.Facts FactsOfTheLastStep(Course course, int section, RollOverFromTheMenu.Website website,
                                                     bool startsANewWebsite, IReadOnlyList<RollOverCustomDomain.Question> domains) => new()
    {
        Website = website,
        StartsANewWebsite = startsANewWebsite,
        Domains = domains,
        ADeployIsScheduled = startsANewWebsite && ARolloverWouldLeaveAWebsite(course, section) && ScheduledDeploysOf(course, section).Any(),
        HasARecordOfPublishedPages = LinksChecklist.HasARecordOfPublishedPages(course.DirectoryPath, section),
    };

    /// <summary>
    /// Whether a rollover onto a new website would set aside a record of any
    /// web host, one the course no longer deploys to included: only then is a
    /// deploy set for later turned off (<see cref="SiteRelease.ReleasedAnything"/>).
    /// </summary>
    private bool ARolloverWouldLeaveAWebsite(Course course, int section)
    {
        List<string> markers = CurrentMarkers(course, section);
        return NetlifyRecords.SiteADeployGoesOnWith(markers[0], LegacyRecords(_folder, course, section)) is not null
               || markers.Skip(1).Any(marker => NetlifyRecords.BytesOf(marker) is not null);
    }

    /// <summary>
    /// Plans each deploy set for later of this working folder's section OFF
    /// into the rollover's own step (#949 S7b2b; the mac's
    /// <c>planScheduledPublishesOff</c>): one <c>external</c>
    /// <c>scheduledDeploy:&lt;task&gt;</c> op from its value now to not set,
    /// read as the cancel reads it (<c>TaskScheduling.Step.cs</c>). One whose
    /// files cannot be read now is left as it is and said as not turned off.
    /// </summary>
    internal void PlanScheduledPublishesOff(UndoActionStep step, Course course, int section, WebsiteRelease release)
    {
        var places = new UndoScheduledDeployPlaces();
        foreach (var task in ScheduledDeploysOf(course, section))
        {
            string target = UndoScheduledDeployPlaces.Family + task.Name;
            UndoExternalReading reading = places.Read(target);
            if (reading.NotSet) continue;
            if (reading.CannotTell || reading.Value is null)
            {
                release.AScheduleCouldNotBeRead = true;
                continue;
            }
            step.SetExternal(target, reading.Value, null);
            release.Schedules.Add((target, task.Section));
        }
    }

    /// <summary>
    /// Makes a rollover's step (the mac's <c>makeTheRolloverStep</c>): a
    /// deploy set for later that Task Scheduler will not remove is taken out
    /// and the rest made without it, at most once per one planned, and only
    /// after the step was REFUSED whole; a step left part way is never tried
    /// again. Each one turned off is on the trail once the step is made.
    /// </summary>
    internal void MakeTheRolloverStep(UndoActionStep step, string courseCode, WebsiteRelease? release)
    {
        int tries = 0;
        while (true)
        {
            tries++;
            try
            {
                MakeTheUndoStep(step, tryingAgain: true);
                break;
            }
            catch (UndoStepRefusedException refused)
                when (release is not null && refused.Refusal.Kind == UndoRefusalKind.CouldNotWrite
                      && refused.Refusal.Path is { } target
                      && target.StartsWith(UndoScheduledDeployPlaces.Family, StringComparison.Ordinal)
                      && step.PlansExternal(target) && tries <= release.Schedules.Count)
            {
                step.ForgetExternal(target);
                release.NotTurnedOff.Add(target);
            }
        }
        if (release is null || release.Schedules.Count == 0) return;
        TaskScheduling.ForgetTheList();
        foreach ((string target, int section) in release.Schedules)
        {
            if (release.NotTurnedOff.Contains(target)) continue;
            Plantoir.Core.Scripting.ActivityTrail.Note(Plantoir.Core.Scripting.ActivityTrail.Event.ScheduledDeployTurnedOff,
                "turned off: the section was rolled over onto a new website", courseCode, section);
        }
    }

    /// <summary>
    /// A re-date's own entry of today's undo, by how many classes' dates it
    /// wrote (the mac's <c>AssistWording.undoneReDated</c>). An outside
    /// assistant's "undo that" says it back.
    /// </summary>
    internal static string WhatAReDateDid(int classes, ClassNoun noun) =>
        classes == 0 ? AssistWording.UndoneReDatedWhatTheClassesUse(noun) : AssistWording.UndoneReDatedTheClasses(classes, noun);

    /// <summary>Carry out a re-date the teacher has agreed to, after backing the course up.</summary>
    public AssistResult ApplyReDate(ReDatePlan plan, IProgress<string>? progress = null,
                                    bool isARollover = false, WebsiteRelease? newWebsite = null)
    {
        var course = Course(plan.CourseCode);
        int section = Section(course, plan.SectionNumber);
        if (plan.ChangesNothing) return new AssistResult(true, AssistWording.EveryPageIsAlreadyOnItsDay(course.Code, section.ToString()), null);

        string backup;
        try { backup = BackUpOnceForThisConversation(course, plan.SectionNumber); }
        catch (Exception error)
        {
            // A rollover, from the menu (#954, the mac's #897 piece B, the
            // director's ruling on its implementation review's I2) or from an
            // assistant (#1068): no copy, no rollover, said with the one
            // message for a copy that could not be saved (ruling 223.1).
            // Nothing has been written yet.
            RollOverLastStep.Stop? stoppedAt = isARollover ? RollOverLastStep.WhatStopped(error, section, plan.Changing, _folder) : null;
            if (isARollover && LinksChecklist.TheRecordCouldNotBeUpdated(error, section))
                throw new AssistRefusal(AssistWording.RolloverCouldNotUpdateThePublishedPagesRecord) { RollOverStoppedAt = stoppedAt };   // #958: held by another program
            if (isARollover)   // the menu's or an assistant's
                throw RefusalForACopyThatStopped(course, BackupStopped.NotDone.NothingChanged, error, stoppedAt);
            throw RefusalForACopyThatStopped(course, BackupStopped.NotDone.NoDatesChanged, error);
        }

        // Named again once the classes it wrote are counted.
        using var recording = UndoHistory.Record(_undo, WhatAReDateDid(0, ClassNoun.Class));
        recording.Describe(WhatAReDateDid(0, ClassNoun.Class), WhatAReDateDid(0, course.Configuration.ClassNoun));
        string tail = SiblingTimeAndOffset(course, section, ClassPages(course, section));
        var classPaths = new HashSet<string>(
            plan.Dates.Select(d => d.RelativePath), StringComparer.OrdinalIgnoreCase);
        // Pages whose DATE was written, never one only hidden: the reply and
        // today's undo count these (the mac's classesReDated and
        // pagesTheyUseReDated; class-planning.json, reportedCounts).
        int classesGivenADate = 0, materialsGivenADate = 0;
        // Pages the writer declined (#308, the mac's #186), NAMED in the reply:
        // a date it could not set, and a hide it could not write.
        var undated = new List<string>();
        var notHidden = new List<string>();

        // ONE step through the door (#899 W7b1; the mac's
        // SectionReDatePlanner.apply): every page re-dated together, all or
        // none, each read through the step at plan time, and the front page
        // kept true by its rule after the step (recompute, sectionFrontPage),
        // never written as a file of it. A rollover makes the same step under
        // its own key, and holds the published-pages record's release too
        // (#949 S7b1: the fragments moved, the checklist's answers removed),
        // so one Undo puts the dates AND the record back; a separate entry
        // would let the first undo restore last year's record over this
        // year's dates.
        // The timetable the teacher committed to is written down IN this
        // step, after the pages (#899 W7b1 review 2, M1: one teacher action
        // is one step, as the re-date is on the mac): they have just done the
        // tedious part, and asking again next week is the tedium this ends.
        // All or none with the pages, so a refusal leaves it as it was and
        // "Nothing was changed" is true of it too (review 2, M2). Dates Read
        // would not believe are not planned, which costs only the record.
        var step = NewUndoStep(isARollover ? "rollOver" : "reDateClasses", course.Code, section);
        SiteRelease? released = null;
        try
        {
            PlanningThrough = step;
            try
            {
                foreach (var date in plan.Changing)
                {
                    string full = PagePaths.ResolveInside(_folder, date.RelativePath);
                    string fileText = step.ReadText(full);
                    var dateEdit = PageFrontmatter.SetCreated(fileText, date.FrontmatterKey, date.New, tail);
                    string updated = dateEdit.Text;
                    bool changed = dateEdit.Changed;
                    if (dateEdit.Outcome == FrontmatterWriteOutcome.NoRoomForAKey) undated.Add(date.Title);
                    if (date.Unpublishes)
                    {
                        bool sectionLocal = PagePaths.IsSectionLocal(course.DirectoryPath, full);
                        string pubKey = PageFrontmatter.PublishKeyFor(section, sectionLocal);
                        var (draftUpdated, draftEdit) = PageFrontmatter.SetDraft(
                            updated, pubKey, draft: true, section);
                        updated = draftUpdated;
                        if (draftEdit.Changed) changed = true;
                        if (draftEdit.NoRoomForAKey) notHidden.Add(date.Title);
                    }
                    if (!changed) continue;
                    step.Write(full, updated);
                    if (dateEdit.Outcome != FrontmatterWriteOutcome.Written) continue;
                    if (classPaths.Contains(date.RelativePath)) classesGivenADate++; else materialsGivenADate++;
                }
                // The leftovers before the timetable, so the step's files are
                // in the contract's order with Windows' own timetable file last
                // (rollOverKeepingTheWebsite; #949 S7b1).
                if (isARollover)
                    LinksChecklist.PlanReleaseOfPublishedPages(step, course.DirectoryPath, section, MomentOfTheRollover ?? DateTime.Now);
                // The website records after the fragments, as the contract's
                // rollOverOntoANewWebsite orders them (#949 S7b2a).
                // Keeping the website, only those of hosts not in use (#960).
                if (isARollover && newWebsite is not null)
                {
                    PlanTheAddress(step, course, section, newWebsite);
                    released = PlanSiteRelease(step, course, section, onlyHostsNotInUse: newWebsite.KeepsTheWebsite);
                }
                StopWhenAnOlderRecordStays(released);
                PlanWhatGoesWithTheOldWebsite(step, course, section, newWebsite, released);
                if (plan.AllMeetings.Count > 0)
                {
                    try
                    {
                        TimetableMemory.PlanInto(step, _folder, course.Code, section, plan.AllMeetings,
                                                 $"block {plan.Block}", DateOnly.FromDateTime(DateTime.Now));
                    }
                    catch (IOException error)
                    {
                        // The timetable's before is read here, at plan time: a
                        // file the teacher never sees is said as the section's
                        // class dates, never as .NET's sentence with its hidden
                        // path (#899 W7b1 review 3, LOW 1).
                        throw new ClassDatesNotReadException(error, course.Configuration.ClassNoun);
                    }
                }
                step.KeepsTheFrontPageTrue(section, SectionIndex.PathFor(course, section));
            }
            finally { PlanningThrough = null; }
            MakeTheRolloverStep(step, course.Code, newWebsite);
            if (newWebsite is not null) newWebsite.Released = released;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // All or none (#899 W7b1): "Nothing was changed" unless the door
            // left a page holding its new date, which has its own title (#1068,
            // ruling 223.8), a rollover's apart: that names each kept file.
            // An AssistRefusal, so re_date_classes and
            // roll_over_section both ANSWER it, each through its own catch.
            // Every page put back: the classes' dates are as they were (#1068).
            if (!isARollover)
                throw RefusalForAChangeThatStopped(error, new SaveThatStopped.Change.ReDated(section), course);
            // A rollover puts its bring-in back first (#949 S7b3b).
            throw RefusalForARolloverThatStopped(error, PartWayWhat.TheSectionsClassDates, course.Code, section, released, plan.Changing);
        }

        // Said of pages whose dates were written, as a publish says it. Before
        // today's undo closes, so a page let go meanwhile is one of its files (#1175).
        var (behind, _) = TheFrontPageAfterTheStep(
            isARollover || classesGivenADate + materialsGivenADate > 0 ? AReDateOf(course, isARollover) : null, course, section);

        // Onto a new website from the window, today's undo keeps the mac's
        // TWO entries, in its order: the re-date's, then the website's own
        // holding the records and set-aside leftovers (AssistToolRunner
        // 5516-5521, finishTheWebsite); the run file's ruling. From the menu
        // the mac keeps one, under the rollover's name (5488-5510).
        recording.Describe(WhatAReDateDid(classesGivenADate, ClassNoun.Class), WhatAReDateDid(classesGivenADate, course.Configuration.ClassNoun));
        recording.NameTheSection(course.Code, section);
        if (isARollover && SpeaksFromTheMenu)
            DoneAsTheMenusRollover(recording);
        else if (isARollover && newWebsite is not null)
            recording.DoneInTwo(TheWebsitesEntry(released, newWebsite, section), TheRecordsMoved(step, released, newWebsite));
        else
            recording.Done();

        // Counted apart, because "moved 91 classes" when 26 classes and 65
        // materials moved is a sentence a teacher would rightly query — and
        // each from what was WRITTEN (#357 / mac #343), never one subtracted
        // from a total: "Re-dated 14 classes and -4 pages they use" came from
        // (pages whose date changes) - (every class in the section).
        string summary = AssistWording.ReDatedSummary(course.Code, section.ToString(), classesGivenADate, materialsGivenADate, anyDeclined: undated.Count > 0);
        // A club's teacher reads the counts in "meeting", the mac's
        // reDated(noun:) (#1027 review 3, M1); the model keeps the class form.
        var noun = NounForCourse(course.Code);
        string teacherSummary = AssistWording.ReDatedSummary(course.Code, section.ToString(), classesGivenADate, materialsGivenADate, noun, anyDeclined: undated.Count > 0);
        string leftAsTheyWere = "";
        if (undated.Count > 0) leftAsTheyWere += " " + NewDatesCouldNotBeSet(undated);
        if (notHidden.Count > 0) leftAsTheyWere += " " + SettingsCannotBeAddedTo(notHidden);
        // No date written and a page declined: the sentence naming it stands alone.
        summary = (summary + leftAsTheyWere).TrimStart();
        teacherSummary = (teacherSummary + leftAsTheyWere).TrimStart();
        NoteSettingsLeftAsTheyWere(ActivityTrail.ReDatingAct(course.Configuration.ClassNoun), undated.Union(notHidden, StringComparer.OrdinalIgnoreCase).Count(),
            course.Code, section);
        string detail = summary +
                        $"\n\n{BackedUpNote}" +
                        "\n\n" + AssistWording.ReDatingPublishedNothing;

        return new AssistResult(true, detail, backup)
        {
            ForTheTeacher = noun == ClassNoun.Meeting ? teacherSummary : null,
            FrontPageStillShows = behind,
        };
    }

    /// <summary>
    /// Classes ▸ Roll Over… on a section whose dates are already
    /// right (#954, the mac's <c>menuRolloverWithTheDatesAlreadyRight</c>): a
    /// fresh copy of the course is saved first, which the window's path does
    /// not do here (a teacher who ran Re-date Classes… first lands exactly
    /// here), and when it cannot be made the rollover is refused before
    /// anything is written, with the one message for that
    /// (<c>course-management.json</c> → <c>backups.stoppedByTheBackup</c>, ruling 223.1).
    /// </summary>
    public void BackUpBeforeARolloverFromTheMenu(string courseCode, int sectionNumber)
    {
        var course = Course(courseCode);
        int section = Section(course, sectionNumber);
        try { BackUpOnceForThisConversation(course, section); }
        catch (Exception error) when (error is not AssistRefusal)
        {
            RollOverLastStep.Stop? stoppedAt = RollOverLastStep.WhatStopped(error, section, [], _folder);
            if (LinksChecklist.TheRecordCouldNotBeUpdated(error, section))
                throw new AssistRefusal(AssistWording.RolloverCouldNotUpdateThePublishedPagesRecord) { RollOverStoppedAt = stoppedAt };   // #958: held by another program
            throw RefusalForACopyThatStopped(course, BackupStopped.NotDone.NothingChanged, error, stoppedAt);
        }
    }

    public const string BackedUpNote = AssistWording.BackedUpBeforeThisConversation;

    /// <summary>
    /// Work out what bringing a lesson's materials into date with the lesson
    /// would do, without touching anything.
    ///
    /// Naming classes scopes it to what those classes link to — the usual
    /// case, straight after the audit says a particular lesson's material is
    /// months out. Naming none brings every material into line with the
    /// EARLIEST class that links to it, which is the rule the build documents:
    /// a shared page belongs to the lesson that introduced it, not the one
    /// that revisited it.
    /// </summary>
    public SyncPlan PlanSyncDates(string courseCode, int sectionNumber, IReadOnlyList<string> classTitles)
    {
        var course = Course(courseCode);
        int section = Section(course, sectionNumber);
        var classPaths = new HashSet<string>(
            ClassPages(course, section).Select(Path.GetFullPath), StringComparer.OrdinalIgnoreCase);

        var anchors = new List<string>();
        HashSet<string>? scope = null;
        if (classTitles.Count > 0)
        {
            scope = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string title in classTitles)
            {
                string path = Page(course, section, title);
                if (!classPaths.Contains(Path.GetFullPath(path)))
                    throw new AssistRefusal(
                        $"“{title}” isn’t a class page, so it can’t anchor anything's date.");
                scope.Add(Path.GetFullPath(path));
                anchors.Add(Path.GetFileNameWithoutExtension(path));
            }
        }
        else anchors.Add("every class");

        LinkGraph graph;
        try { graph = LinkGraph.Build(course, section); }
        catch (Exception error) { throw new AssistRefusal($"That section couldn’t be read: {error.Message}"); }

        var problems = new List<string>();
        var dates = new List<PlannedDate>();

        foreach (string page in graph.Pages)
        {
            if (classPaths.Contains(page)) continue;              // a class anchors, it is not anchored

            // The earliest class that links to it, within scope.
            DateOnly? target = null;
            foreach (string linker in graph.SourcesOf(page))
            {
                string full = Path.GetFullPath(linker);
                if (!classPaths.Contains(full)) continue;
                if (scope is not null && !scope.Contains(full)) continue;
                if (DateOf(course, section, linker) is not { } when) continue;
                if (target is null || when < target) target = when;
            }
            if (target is not { } newDate) continue;

            bool sectionLocal = PagePaths.IsSectionLocal(course.DirectoryPath, page);
            dates.Add(new PlannedDate(
                Title: Path.GetFileNameWithoutExtension(page),
                RelativePath: Relative(page),
                FrontmatterKey: PageFrontmatter.CreatedKeyFor(section, sectionLocal),
                Current: DateOf(course, section, page),
                New: newDate,
                MeetingNumber: 0));
        }

        if (dates.Count == 0)
            problems.Add(scope is null
                ? "No page in this section is linked from a class that carries a date."
                : "Those classes don’t link to anything, or they have no date themselves.");

        return new SyncPlan
        {
            CourseCode = course.Code,
            SectionNumber = section,
            Anchors = anchors,
            Dates = dates,
            Problems = problems,
        };
    }

    /// <summary>Carry out a date sync the teacher has agreed to, after backing the course up.</summary>
    public AssistResult ApplySyncDates(SyncPlan plan, IProgress<string>? progress = null)
    {
        var course = Course(plan.CourseCode);
        int section = Section(course, plan.SectionNumber);
        if (plan.ChangesNothing) return new AssistResult(true, "Every page already matches its class.", null);

        string backup;
        try { backup = BackUpOnceForThisConversation(course, plan.SectionNumber); }
        catch (Exception error)
        {
            throw RefusalForACopyThatStopped(course, BackupStopped.NotDone.NoDatesChanged, error);
        }

        using var recording = UndoHistory.Record(_undo,
            $"brought {Humanize(plan.Anchors)}’ pages into date in " +
            $"{course.Code} Section {section}");

        string tail = SiblingTimeAndOffset(course, section, ClassPages(course, section));
        int moved = 0;
        // ONE step through the door (#899 W7b1), Windows' own key
        // syncPageDates, which the mac's step uses too (#1244). Each page read through the step, so
        // a page named twice is moved from what the step already planned;
        // no recompute, since this never rewrote the front page.
        var step = NewUndoStep("syncPageDates", course.Code, section);
        try
        {
            foreach (var date in plan.Changing)
            {
                string full = PagePaths.ResolveInside(_folder, date.RelativePath);
                var (updated, changed) = PageFrontmatter.SetCreated(
                    step.ReadText(full), date.FrontmatterKey, date.New, tail);
                if (!changed) continue;
                step.Write(full, updated);
                moved++;
            }
            MakeTheUndoStep(step);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw RefusalForAStepThatStopped(error, "the pages’ dates", section);
        }
        recording.Done();

        return new AssistResult(true,
            $"Brought {moved} page{(moved == 1 ? "" : "s")} into date with the class that uses " +
            (moved == 1 ? "it" : "them") + $" in {course.Code} Section {section}. Nothing was deployed.",
            backup);
    }

    /// <summary>A whole-course backup, on its own.</summary>
    /// <remarks>
    /// <para><b>Attributed to the ASSISTANT, which is what the section is
    /// for.</b> Were its occasion the teacher's (<see cref="CourseArchiver.BackUpCourse"/>
    /// takes one, with no default, #912 W12), the Backups list would say
    /// "made by you" about a copy the teacher never made, and, worse,
    /// <see cref="CourseArchiver.PruneBackups"/> deliberately skips anything
    /// that is not the assistant's. A session following this tool's own advice
    /// to back up "before any bulk editing" would write a whole-course zip
    /// every time and none of them would ever be cleared;
    /// <see cref="CourseArchiver.MostBackupsKept"/> exists precisely to stop
    /// that. The mac takes the section for the same reason, and
    /// <c>contracts/assist-cases.json</c> has required it of both since the
    /// tool arrived.</para>
    /// </remarks>
    public string BackUp(string courseCode, int sectionNumber)
    {
        var course = Course(courseCode);
        int number = Section(course, sectionNumber);
        return Relative(AssistantBackup(course, number));
    }

    /// <summary>
    /// The Section menu's copy before one change (#489): under the same
    /// <c>copying</c> lease as the assistant's, so Preview, Deploy and every
    /// assistant stand off while it is zipped; one "section menu backed up a
    /// course" line per zip, with its name, size and seconds, or why it could
    /// not. Pruned to five of its own, apart from the assistant's.
    /// </summary>
    /// <remarks>
    /// Try Again after a change that was put back (<see cref="IsTryingAgain"/>,
    /// #1068) uses the copy that attempt saved: it still holds the course as it
    /// is, so none is added. A copy that has gone is saved again. One stopped by
    /// another change does not hold that change
    /// (<see cref="TheStoppedCopyMissesAChange"/>), so a new one is saved in its
    /// place, and it is remembered until then, for a new one that cannot be saved.
    /// </remarks>
    private string MenuCopy(Course course, int sectionNumber, SubjectMenuLayout.Menu menu)
    {
        string? replaced = null;
        if (IsTryingAgain && _copyOfTheLastMenuChange is { } last && last.CourseCode == course.Code && File.Exists(last.Path))
        {
            if (!last.MissesAChange) return last.Path;
            replaced = last.Path;
        }
        else _copyOfTheLastMenuChange = null;
        string made = MenuBackup(course, sectionNumber, menu, replaced);
        _copyOfTheLastMenuChange = (course.Code, made, false);
        // The menus' server deletes no backup: its answer names this one, and the app does.
        if (replaced is not null && BackupSpaceKeeper.ServesAnAssistant) Volatile.Write(ref _copyTheAppIsToRemove, replaced);
        return made;
    }

    /// <summary>
    /// The copy the last change from a menu or the links checklist saved, which
    /// its Try Again uses, or replaces when it was saved before another change finished.
    /// </summary>
    private (string CourseCode, string Path, bool MissesAChange)? _copyOfTheLastMenuChange;

    /// <summary>A copy a new one took the place of, until an answer has named it.</summary>
    private string? _copyTheAppIsToRemove;

    /// <summary>The copy a new one took the place of, for the answer's <c>_meta</c> (<see cref="AssistToolAnswer.ReplacedCopyKey"/>); once.</summary>
    public string? TakeTheCopyTheAppIsToRemove() => Interlocked.Exchange(ref _copyTheAppIsToRemove, null);

    /// <summary>
    /// Another change stopped the change that saved the last copy, so that copy
    /// does not hold the other one (<c>theCopyOfTheCourse</c>): Try Again saves a
    /// new one in its place.
    /// </summary>
    public void TheStoppedCopyMissesAChange()
    {
        if (_copyOfTheLastMenuChange is { } last) _copyOfTheLastMenuChange = (last.CourseCode, last.Path, true);
    }

    /// <summary>
    /// Whether the running change is a Try Again of the one just put back
    /// (#1068): on the menu's server from the call's <c>_meta</c>
    /// (<see cref="TryingAgainMetaKey"/>), set for one call.
    /// </summary>
    /// <remarks>
    /// Like the three below, held per flow of execution (#1096), as
    /// <see cref="PlanningThrough"/> is: calls run side by side on one
    /// workspace, and none reads another's.
    /// </remarks>
    public bool IsTryingAgain
    {
        get => _isTryingAgainHere.Value;
        set => _isTryingAgainHere.Value = value;
    }

    private readonly AsyncLocal<bool> _isTryingAgainHere = new();

    /// <summary>The key in a tools/call request's <c>_meta</c> that says it is a Try Again: "yes".</summary>
    public const string TryingAgainMetaKey = "plantoirTryingAgain";

    /// <summary><see cref="TryingAgainMetaKey"/>'s value for a Try Again that uses the copy the stopped change saved.</summary>
    public const string TryingAgainWithItsCopy = "yes";

    /// <summary><see cref="TryingAgainMetaKey"/>'s value after another change stopped it: a new copy takes the place of the one saved.</summary>
    public const string TryingAgainWithANewCopy = "newCopy";

    /// <summary>
    /// On the menu's server: whether the running hide is of the classes a
    /// teacher unticked at Deploy, so that what could not be hidden is called
    /// that, never the pages ticked (ruling 226.1). From the call's
    /// <c>_meta</c> (<see cref="UntickedAtDeployMetaKey"/>), set for one call.
    /// </summary>
    public bool HidesWhatWasUntickedAtDeploy
    {
        get => _hidesWhatWasUntickedAtDeployHere.Value;
        set => _hidesWhatWasUntickedAtDeployHere.Value = value;
    }

    private readonly AsyncLocal<bool> _hidesWhatWasUntickedAtDeployHere = new();

    /// <summary>The key in a tools/call request's <c>_meta</c> that says it hides the classes unticked at Deploy: "yes".</summary>
    public const string UntickedAtDeployMetaKey = "plantoirUntickedAtDeploy";

    /// <summary>The same copy, named for <paramref name="menu"/>: the links checklist's Publish names the Section menu, as the mac's does (#1079).</summary>
    internal string MenuBackup(Course course, int sectionNumber, SubjectMenuLayout.Menu menu, string? replacing = null)
    {
        using var copying = WorkLease.Take(_folder, course.Code, WorkLease.Copying);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        string made;
        try
        {
            made = CourseArchiver.BackUpCourse(course, Workspace.CoursesDirectory(_folder),
                                               new BackupOccasion.Menu(sectionNumber, menu), replacing);
        }
        catch (Exception error)
        {
            ActivityTrail.Note(ActivityTrail.Event.SectionMenuBackedUpACourse,
                MenuCouldNotBackUpLine(menu, course.Configuration.ClassNoun, error.Message), course.Code, sectionNumber);
            throw;
        }
        ActivityTrail.Note(ActivityTrail.Event.SectionMenuBackedUpACourse,
            MenuBackedUpLine(menu, course.Configuration.ClassNoun, Path.GetFileName(made), clock.Elapsed.TotalSeconds),
            course.Code, sectionNumber);
        return made;
    }

    /// <summary>
    /// On the menu's server: the menu the running item is in (#990, Russell's
    /// ruling "name the real menu"), sent by the window in the call's
    /// <c>_meta</c> (<see cref="MenuMetaKey"/>) and set for one call by
    /// <c>plantoir-mcp</c>'s filter, so the copy and its trail line name
    /// Section or Classes. Section otherwise.
    /// </summary>
    public SubjectMenuLayout.Menu MenuOfTheChange
    {
        get => _menuOfTheChangeHere.Value ?? SubjectMenuLayout.Menu.Section;
        set => _menuOfTheChangeHere.Value = value;
    }

    private readonly AsyncLocal<SubjectMenuLayout.Menu?> _menuOfTheChangeHere = new();

    /// <summary>The key in a tools/call request's <c>_meta</c> that names the menu (its contract name).</summary>
    public const string MenuMetaKey = "plantoirMenu";

    /// <summary>
    /// On the menu's server: the course of the section the running item was
    /// chosen on (#1027), from the call's <c>_meta</c> (<see cref="CourseMetaKey"/>),
    /// set for one call by <c>plantoir-mcp</c>'s filter; null otherwise.
    /// </summary>
    public string? MenuCourseOfTheCall
    {
        get => _menuCourseOfTheCallHere.Value;
        set => _menuCourseOfTheCallHere.Value = value;
    }

    private readonly AsyncLocal<string?> _menuCourseOfTheCallHere = new();

    /// <summary>
    /// On the menu's server: what the Roll Over dialog chose for each custom
    /// domain (#957), from the call's arguments
    /// (<see cref="RollOverCustomDomain.MenuArgument"/>), set for one call by
    /// <c>plantoir-mcp</c>'s filter; null otherwise. Read only when
    /// <see cref="SpeaksFromTheMenu"/>: an assistant that sends it is refused
    /// as if it had not.
    /// </summary>
    public System.Text.Json.Nodes.JsonObject? MenuDomainsOfTheCall
    {
        get => _menuDomainsOfTheCallHere.Value;
        set => _menuDomainsOfTheCallHere.Value = value;
    }

    private readonly AsyncLocal<System.Text.Json.Nodes.JsonObject?> _menuDomainsOfTheCallHere = new();

    /// <summary>What a call's arguments carry under <see cref="RollOverCustomDomain.MenuArgument"/>, or null.</summary>
    public static System.Text.Json.Nodes.JsonObject? MenuDomainsIn(IReadOnlyDictionary<string, System.Text.Json.JsonElement>? arguments) =>
        arguments is not null && arguments.TryGetValue(RollOverCustomDomain.MenuArgument, out var sent)
        && sent.ValueKind == System.Text.Json.JsonValueKind.Object
            ? System.Text.Json.Nodes.JsonObject.Create(sent) : null;

    /// <summary>The key in a tools/call request's <c>_meta</c> that names the selected section's course.</summary>
    public const string CourseMetaKey = "plantoirCourse";

    /// <summary>
    /// A <c>_meta</c> value read as text: null when it is absent or is not a
    /// string, never a throw (#1027's review, low 5: a number or an object
    /// under <see cref="MenuMetaKey"/> or <see cref="CourseMetaKey"/> threw
    /// before the call began). Absent and malformed mean the same: the
    /// Section menu, and the class form.
    /// </summary>
    public static string? MetaText(System.Text.Json.Nodes.JsonObject? meta, string key) =>
        meta?[key] is System.Text.Json.Nodes.JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    /// <summary>The menu named by a <c>_meta</c> value, or Section.</summary>
    public static SubjectMenuLayout.Menu MenuNamed(string? contractName) =>
        Enum.GetValues<SubjectMenuLayout.Menu>().FirstOrDefault(menu => SubjectMenuLayout.ContractName(menu) == contractName);

    /// <summary>
    /// "the Classes menu backed up the course as …" (<c>activityTrail.mustRecord</c> → <c>lineCases</c>):
    /// the menu by the title the course's menu bar gives it, "the Meetings menu" in a club (#990).
    /// No size: no backup shows one, on screen or on the trail (785b-7).
    /// </summary>
    public static string MenuBackedUpLine(SubjectMenuLayout.Menu menu, ClassNoun noun, string fileName, double seconds) =>
        $"the {SubjectMenuLayout.Title(menu, noun)} menu backed up the course as {fileName} " +
        $"({seconds.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)} s)";

    /// <summary>"the Classes menu could not back up the course: …".</summary>
    public static string MenuCouldNotBackUpLine(SubjectMenuLayout.Menu menu, ClassNoun noun, string reason) =>
        $"the {SubjectMenuLayout.Title(menu, noun)} menu could not back up the course: {reason}";

    /// <summary>
    /// The one door every assistant zip goes through — the conversation's first
    /// copy, back_up_course, and getting a section ready — so each REAL zip
    /// leaves one <c>assistant backed up a course</c> line with its file name
    /// and time, never its size (785b-7) (#360, mac #351): "the window hung after I approved" and
    /// "where did this zip come from" were unanswerable before it. A failed
    /// copy is never remembered, and says why.
    /// </summary>
    private string AssistantBackup(Course course, int sectionNumber)
    {
        // The course is BUSY while it is zipped (#360, mac #351): Plantoir's
        // own Preview and Deploy, a scheduled publish and any other assistant
        // see this lease and stand off, as they do on the mac.
        using var copying = WorkLease.Take(_folder, course.Code, WorkLease.Copying);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        string made;
        try
        {
            made = BackUpACourse(course, Workspace.CoursesDirectory(_folder),
                                 new BackupOccasion.Assistant(sectionNumber));
        }
        catch (Exception error)
        {
            ActivityTrail.Note(ActivityTrail.Event.AssistantBackedUpACourse,
                $"assistant could not back up the course: {error.Message}", course.Code, sectionNumber);
            throw;
        }
        ActivityTrail.Note(ActivityTrail.Event.AssistantBackedUpACourse,
            $"assistant backed up the course as {Path.GetFileName(made)} " +
            $"({clock.Elapsed.TotalSeconds.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)} s)",
            course.Code, sectionNumber);
        return made;
    }

    // ---- Helpers ---------------------------------------------------------

    /// <summary>
    /// The one place anything here writes a page, so the session's undo
    /// history sees every change without each caller having to remember.
    /// </summary>
    // ---- Deploying later ---------------------------------------------------

    /// <summary>
    /// Work out what scheduling a deploy would mean, without scheduling one.
    ///
    /// The check that matters is the last one: whether the classes the teacher
    /// is thinking of are actually PUBLISHED. A scheduled deploy that runs
    /// perfectly at half six and ships a site without tomorrow's class is the
    /// exact failure worth catching here, while somebody is awake to fix it.
    /// </summary>
    public ScheduledDeploy PlanScheduledDeploy(string courseCode, int sectionNumber, DateTime when,
                                               IReadOnlyList<string>? classesToCheck = null)
    {
        var course = Course(courseCode);
        int section = Section(course, sectionNumber);

        // Shared with the sidebar's own "Schedule Deploy…", so a refusal
        // cannot be walked around by using the other door. The Cloudflare
        // Account ID is a per-teacher, machine-global setting — not tied to
        // this workspace — so it's read the same way the GUI's
        // SidebarPane does, via AppSettings.Load(), rather than assumed
        // unreachable from a headless process. Found missing here entirely
        // (defaulted to "") while auditing this feature for mac parity:
        // scheduling a Cloudflare-destination deploy through the assistant
        // always refused with "Paste your Cloudflare Account ID" even when
        // one was correctly configured, because this check never saw it.
        string cloudflareAccountId = CurrentCloudflareAccountId();
        if (ScheduledDeploy.Problem(course, section, when, DateTime.Now, cloudflareAccountId, ReadTheTokens(course)) is { } problem)
            throw new AssistRefusal(problem);

        // Only the classes the caller NAMED, each said as published or not
        // (#400: the section-wide unpublished list is gone from scheduling).
        var named = new List<(string Title, bool? Published)>();
        foreach (string title in classesToCheck ?? Array.Empty<string>())
        {
            try
            {
                string path = Page(course, section, title);
                named.Add((Path.GetFileNameWithoutExtension(path),
                           !PageFrontmatter.IsDraft(File.ReadAllText(path), section)));
            }
            // A page that cannot be found is said so, not refused over.
            catch (AssistRefusal) { named.Add((title, null)); }
        }

        return new ScheduledDeploy
        {
            CourseCode = course.Code,
            SectionNumber = section,
            When = when,
            ClassesNamed = named,
            MayRunLateDays = course.Configuration.ScheduledDeployMayRunLateDays,
            // EVERY destination, from the list the run deploys to (#400).
            Destination = ScheduledDeploy.EveryDestination(course.Configuration),
        };
    }

    // ---- Curriculum expectations on a page ---------------------------------

    /// <summary>One curriculum expectation: its code, and what it actually says.</summary>
    public sealed record Expectation(string Code, string Text, string RelativePath);

    /// <summary>
    /// Every curriculum expectation in the course, with its wording.
    ///
    /// The point of returning the TEXT, not just the codes, is that matching an
    /// expectation to a lesson is a judgement about meaning — the one thing the
    /// tools cannot do and a capable model can. So this hands over everything
    /// needed to decide, and decides nothing itself.
    /// </summary>
    public List<Expectation> CurriculumExpectations(Course course, int sectionNumber)
    {
        var found = new List<Expectation>();
        var declared = course.Configuration.CurriculumFolders;

        foreach (string relative in Pages(course, sectionNumber))
        {
            string full;
            try { full = PagePaths.ResolveInside(_folder, relative); }
            catch { continue; }
            // Against the COURSE (#614): a folder it declares counts whatever it
            // is called, and the working folder's own name never does.
            if (!PagePaths.IsCurriculum(course.DirectoryPath, full, declared)) continue;

            string code = Path.GetFileNameWithoutExtension(full);
            // Index and strand-heading pages are not expectations; an
            // expectation is a leaf, coded like A1.1 or B2.3.
            if (!CurriculumRules.IsExpectationCode(code)) continue;

            string body;
            try { body = File.ReadAllText(full); }
            catch { continue; }

            // The wording, minus the frontmatter and the block anchor.
            string text = CurriculumRules.ExpectationWording(body);

            found.Add(new Expectation(code, text, relative));
        }

        return found.OrderBy(e => e.Code, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    /// Plan adding curriculum transclusions to a page.
    ///
    /// They join the Curriculum connection the page has, in its own form. A
    /// page with none gets one in the course's form (#1070), between the
    /// <c>%%curriculum-start%%</c> markers the example content uses, and the
    /// markers matter: a course installed without curriculum has that whole
    /// block stripped at build time, so a transclusion outside them would
    /// leave a dangling reference on a teacher's site rather than
    /// disappearing quietly. A class page is refused here, before any copy or
    /// step is made: it links to the activities the connections go on
    /// (ruling 145).
    /// </summary>
    public CurriculumMentionsPlan PlanCurriculumMentions(
        string courseCode, int sectionNumber, string page, IReadOnlyList<string> codes)
    {
        var course = Course(courseCode);
        int section = Section(course, sectionNumber);
        string path = Page(course, section, page);
        if (ClassFolderRule.IsClassPage(
                Path.GetRelativePath(course.DirectoryPath, path),
                ClassFolderRule.Names(course.Configuration.ClassFolder, course.Configuration.PerSectionFolders)))
            throw new AssistRefusal(AssistWording.CurriculumConnectionsGoOnActivities);
        if (PageToRewrite.TextAt(path) is not { } text)
            throw new AssistRefusal(UnreadablePage(Path.GetFileNameWithoutExtension(path)));

        var known = CurriculumExpectations(course, section)
            .ToDictionary(e => e.Code, StringComparer.OrdinalIgnoreCase);

        var adding = new List<Expectation>();
        var alreadyThere = new List<string>();
        var unknown = new List<string>();

        foreach (string raw in codes.Select(c => c.Trim()).Where(c => c.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!known.TryGetValue(raw, out var expectation)) { unknown.Add(raw); continue; }
            if (text.Contains($"[[{expectation.Code}]]", StringComparison.OrdinalIgnoreCase))
            { alreadyThere.Add(expectation.Code); continue; }
            adding.Add(expectation);
        }

        return new CurriculumMentionsPlan
        {
            CourseCode = course.Code,
            SectionNumber = section,
            PageTitle = Path.GetFileNameWithoutExtension(path),
            RelativePath = Relative(path),
            Adding = adding,
            AlreadyThere = alreadyThere,
            Unknown = unknown,
            HasBlockAlready = CurriculumConnectionForms.HasAConnection(text),
        };
    }

    /// <summary>Everything after the frontmatter fence, or the whole text if there is none.</summary>
    private static string BodyAfterFrontmatter(string pageText)
    {
        string[] lines = pageText.Split('\n');
        int open = -1;
        for (int i = 0; i < lines.Length; i++)
        {
            string trimmed = lines[i].Trim();
            if (trimmed.Length == 0) continue;
            if (trimmed != "---") return pageText;
            open = i;
            break;
        }
        if (open < 0) return pageText;

        for (int i = open + 1; i < lines.Length; i++)
            if (lines[i].Trim() is "---" or "...")
                return string.Join("\n", lines.Skip(i + 1));
        return pageText;
    }

    /// <summary>Write the transclusions the plan describes into the page.</summary>
    public AssistResult ApplyCurriculumMentions(CurriculumMentionsPlan plan, IProgress<string>? progress = null)
    {
        var course = Course(plan.CourseCode);
        int section = Section(course, plan.SectionNumber);
        if (plan.ChangesNothing)
            return new AssistResult(true, "Nothing to add — those expectations are already on the page.", null);

        RefuseIfPlantoirIsBuilding(course);

        string backup;
        try { backup = BackUpOnceForThisConversation(course, plan.SectionNumber); }
        catch (Exception error)
        {
            throw RefusalForACopyThatStopped(course, BackupStopped.NotDone.PageNotChanged, error);
        }

        // BEGIN and END are a pair, and the END is the half that was missing
        // until 2026-09-18. `UndoHistory.Begin` ignores a nested call, so an
        // entry left open does two things, both silent: this tool records no
        // undo at all ("undo that" answers "I have not changed any pages"),
        // and the NEXT operation's files are swallowed into this open entry
        // and committed under THIS description. A teacher who added
        // expectations, then published a class, then said "undo that" was
        // told they had added expectations and had the publish taken back
        // with them.
        using var recording = UndoHistory.Record(_undo,
            $"added {plan.Adding.Count} curriculum expectations to “{plan.PageTitle}”");

        string path = PagePaths.ResolveInside(_folder, plan.RelativePath);
        // ONE step through the door (#899 W7b1; the mac's
        // AssistCurriculumMentions.apply): the page planned, its before read
        // now, written all or none, with no recompute.
        var step = NewUndoStep("addCurriculumMentions", course.Code, section);
        string text = step.ReadText(path);
        bool joinsAConnection = CurriculumConnectionForms.HasAConnection(text);
        text = course.Configuration.CurriculumConnections.WithExpectations(text, plan.Adding.Select(e => e.Code).ToList());

        try
        {
            step.Write(path, text);
            MakeTheUndoStep(step);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // A full disk, or the page and what to do (rulings 222.1 and 222.15).
            if (SaveThatStopped.WhatToDoAndAskAgain(error, _folder) is { } whatToDo)
                throw new AssistRefusal($"{SaveThatStopped.NothingChanged} {whatToDo}");
            throw RefusalForAStepThatStopped(error, "the curriculum mentions", section);
        }
        recording.Done();

        return new AssistResult(true,
            AssistWording.AddedExpectations(plan.Adding.Select(e => e.Code).ToList(), plan.PageTitle) + " " +
            // Said only of a connection made now: one that was there may have no markers.
            (joinsAConnection ? "" : AssistWording.ExpectationsAreWrappedInTheMarkers + " ") +
            AssistWording.LookThePageOverInPlantoir,
            backup);
    }

    // ---- Making room in a course that is already built out -----------------

    /// <summary>A class page, understood as a numbered day of a numbered unit.</summary>
    private sealed record ClassRef(int Unit, int Day, string Path, DateOnly? Date, string Title);

    /// <summary>
    /// Read a section's class pages as "Unit U, Day D".
    ///
    /// Anything not named that way is left out entirely rather than guessed
    /// at: a teacher's "Field Trip" or "Exam Review" has no unit and no day,
    /// and shuffling it by inventing one would be worse than not touching it.
    /// Those pages keep their dates, which is the honest outcome — the plan
    /// says how many were skipped so nobody is surprised.
    /// </summary>
    private List<ClassRef> NumberedClasses(Course course, int section, out int unnumbered)
    {
        var found = new List<ClassRef>();
        unnumbered = 0;

        foreach (string path in ClassPages(course, section))
        {
            string title = Path.GetFileNameWithoutExtension(path);
            // The course's OWN word. Reading a literal "Unit" here made the
            // whole make-room feature unreachable for a Module course: every
            // page counted as unnumbered, the plan found no classes, and it
            // refused with "has no pages named ...". The title-building below
            // was converted first and could therefore never run.
            var parsed = course.Configuration.Naming.Parse(title);
            if (parsed is null) { unnumbered++; continue; }

            found.Add(new ClassRef(
                parsed.Value.Unit, parsed.Value.Day,
                path, DateOf(course, section, path), title));
        }

        return found.OrderBy(c => c.Unit).ThenBy(c => c.Day).ToList();
    }

    /// <summary>
    /// Plan making room for one or more classes part-way through a unit.
    ///
    /// Two separate things happen, and the plan keeps them apart because they
    /// read differently to a teacher. Later days IN THE SAME UNIT are
    /// RENAMED — Day 3 becomes Day 4 — and every class from the insertion
    /// point onwards, later units included, MOVES to a later meeting day
    /// without changing its name.
    /// </summary>
    public InsertPlan PlanInsertClasses(string courseCode, int sectionNumber, int unit, int atDay, int count)
    {
        var course = Course(courseCode);
        int section = Section(course, sectionNumber);
        var naming = course.Configuration.Naming;

        // A numbered course (#274, mac #267) names ONE number; the frozen
        // schema's two arguments are read into it (insertion.numberedPosition).
        if (naming.IsNumbered)
        {
            int? position = NumberedPosition(unit, atDay);
            if (position is null)
                throw new AssistRefusal(
                    $"{course.Code} numbers its pages one after another — “{naming.Word} 1”, “{naming.Word} 2” — " +
                    $"so say which one to make room at, for example “{naming.Word} {Math.Max(unit, atDay)}”.");
            unit = 1;
            atDay = position.Value;
        }

        if (unit < 1 || atDay < 1) throw new AssistRefusal(AssistWording.UnitAndDayNumbersStartAtOne);
        if (count < 1) throw new AssistRefusal(AssistWording.AskForAtLeastOneClass(), AssistWording.AskForAtLeastOneClass(course.Configuration.ClassNoun));

        var remembered = TimetableMemory.Read(_folder, course.Code, section)
            // The model's words are unchanged (#267: what the model is told
            // stays); the teacher reads the mac's sentence in the course's noun.
            ?? throw new AssistRefusal(
                $"I don't know when {course.Code} Section {section} meets, so I can't move classes onto real " +
                "days. Ask the teacher for their class dates, then record them with remember_timetable.",
                AssistWording.CannotMoveClassesWithoutDates(course.Code, section, course.Configuration.ClassNoun));

        var classes = NumberedClasses(course, section, out int unnumbered);
        if (classes.Count == 0)
            throw new AssistRefusal(
                AssistWording.NoPagesToMakeRoomIn($"{course.Code} Section {section}", naming.ShapeDescription));

        // Each in both nouns (#1027): the card reads the course's, the model the class form.
        var problems = new List<PlanProblem>();
        if (unnumbered > 0)
            problems.Add(PlanProblem.Said(noun => AssistWording.PagesNotNamedTheCoursesWay(unnumbered, naming.ShapeDescription, noun)));

        if (naming.IsNumbered)
            return PlanNumberedInsert(course, section, naming, atDay, count, classes, remembered.Dates, problems);

        // Everything at or after the insertion point moves along: later days
        // of this unit, and every class of every later unit.
        var shifted = classes.Where(c => c.Unit > unit || (c.Unit == unit && c.Day >= atDay)).ToList();
        var untouched = classes.Except(shifted).ToList();

        // The days already spoken for by classes that are NOT moving.
        var held = untouched.Where(c => c.Date is not null).Select(c => c.Date!.Value).ToHashSet();
        var available = remembered.Dates.Where(date => !held.Contains(date)).OrderBy(d => d).ToList();

        // The first day the new classes may take: where the insertion point
        // sits today, or the next free day if this unit ends here.
        DateOnly firstFree = shifted.FirstOrDefault()?.Date
            ?? available.FirstOrDefault(d => d > (untouched.LastOrDefault()?.Date ?? DateOnly.MinValue));
        var runway = available.Where(date => date >= firstFree).ToList();

        int needed = count + shifted.Count;
        if (runway.Count < needed)
        {
            int has = runway.Count;
            problems.Add(PlanProblem.Said(noun => AssistWording.TimetableTooShortFrom(needed, DateText.Iso(firstFree), has, noun)));
            return new InsertPlan
            {
                CourseCode = course.Code, SectionNumber = section, Unit = unit, AtDay = atDay, Naming = naming,
                Added = Array.Empty<NewClass>(), Renames = Array.Empty<Rename>(),
                Moves = Array.Empty<DateMove>(), LinksToRewrite = 0, Problems = PlanProblem.In(problems, ClassNoun.Class), ProblemsForAMeeting = PlanProblem.In(problems, ClassNoun.Meeting),
            };
        }

        string folder = ClassFolder(course, section);
        var added = new List<NewClass>();
        for (int i = 0; i < count; i++)
        {
            string title = naming.Title(unit, atDay + i);
            added.Add(new NewClass(title, Relative(Path.Combine(folder, title + ".md")),
                                   runway[i], atDay + i));
        }

        // Renames: only within the unit being changed. A later unit's Day 1 is
        // still its Day 1 — it simply happens later in the year.
        var renames = new List<Rename>();
        foreach (var moving in shifted.Where(c => c.Unit == unit).OrderByDescending(c => c.Day))
        {
            string to = naming.Title(unit, moving.Day + count);
            renames.Add(new Rename(moving.Title, to, moving.Path, Path.Combine(folder, to + ".md"), moving.Date));
        }

        // Dates: the new classes take the first slots, then everything shifted
        // follows in its existing order.
        var moves = new List<DateMove>();
        for (int i = 0; i < shifted.Count; i++)
        {
            var moving = shifted[i];
            var to = runway[count + i];
            if (moving.Date == to) continue;

            string name = moving.Unit == unit ? naming.Title(unit, moving.Day + count) : moving.Title;
            moves.Add(new DateMove(name, Relative(moving.Path), moving.Date, to));
        }

        return new InsertPlan
        {
            CourseCode = course.Code,
            SectionNumber = section,
            Unit = unit,
            AtDay = atDay,
            Naming = naming,
            Added = added,
            Renames = renames,
            Moves = moves,
            LinksToRewrite = CountLinksTo(course, section, renames.Select(r => r.From)),
            Problems = PlanProblem.In(problems, ClassNoun.Class), ProblemsForAMeeting = PlanProblem.In(problems, ClassNoun.Meeting),
        };
    }

    /// <summary>
    /// The one number a make-room request names in a numbered course, read
    /// from the tool's frozen <c>unit</c>/<c>atDay</c> (<c>insertion.numberedPosition</c>;
    /// mac <c>ClassInsertionPlanner.numberedPosition</c>). Two DIFFERENT numbers
    /// neither of which is 1 cannot be read and give null, so the teacher is
    /// asked rather than having pages renamed at a guess.
    /// </summary>
    public static int? NumberedPosition(int? unit, int? atDay)
    {
        if (unit is null) return atDay;
        if (atDay is null) return unit;
        if (unit == atDay) return unit;
        if (unit == 1) return atDay;
        if (atDay == 1) return unit;
        return null;
    }

    /// <summary>
    /// Making room in a numbered course (#274, mac <c>planNumbered</c>). Pages
    /// order by DATE and the numbers may have gaps (CODING: Weeks 1, 2, 8, 9 on
    /// weekly Thursdays). The new pages take the first free class days after the
    /// LATEST page numbered below the insertion point; a page is renamed only
    /// when a new number lands on its name (the run stops at the first clear
    /// number); and a later page keeps its date when it is already after the
    /// page before it — only a COLLIDING date moves. The ordinary rule, measured
    /// on CODING by the mac, dated a "make room at Week 3" page on Week 8's day
    /// and renamed two published meetings for a slot that was empty.
    /// </summary>
    private InsertPlan PlanNumberedInsert(Course course, int section, ClassPageNaming naming, int atNumber, int count,
                                          List<ClassRef> numbered, IReadOnlyList<DateOnly> timetable, List<PlanProblem> problems)
    {
        var shifted = numbered.Where(c => c.Day >= atNumber).OrderBy(c => c.Day).ToList();
        var untouched = numbered.Where(c => c.Day < atNumber).ToList();

        var held = untouched.Where(c => c.Date is not null).Select(c => c.Date!.Value).ToHashSet();
        DateOnly? latestKept = untouched.Where(c => c.Date is not null).Select(c => c.Date).Max();
        var runway = timetable.Where(d => !held.Contains(d) && (latestKept is null || d > latestKept.Value))
            .OrderBy(d => d).ToList();

        InsertPlan Refused(PlanProblem why)
        {
            problems.Add(why);
            return new InsertPlan
            {
                CourseCode = course.Code, SectionNumber = section, Unit = 1, AtDay = atNumber, Naming = naming,
                Added = Array.Empty<NewClass>(), Renames = Array.Empty<Rename>(),
                Moves = Array.Empty<DateMove>(), LinksToRewrite = 0, Problems = PlanProblem.In(problems, ClassNoun.Class), ProblemsForAMeeting = PlanProblem.In(problems, ClassNoun.Meeting),
            };
        }

        if (runway.Count < count)
        {
            string from = latestKept is { } kept ? DateText.Iso(kept) : "the start of the course";
            int has = runway.Count;
            return Refused(PlanProblem.Said(noun => AssistWording.TimetableTooShortAfter(count, from, has, noun)));
        }

        string folder = ClassFolder(course, section);
        var added = Enumerable.Range(0, count)
            .Select(offset => (Title: naming.Title(1, atNumber + offset), Offset: offset))
            .Select(x => new NewClass(x.Title, Relative(Path.Combine(folder, x.Title + ".md")),
                                      runway[x.Offset], atNumber + x.Offset))
            .ToList();

        // Renames: only the run whose numbers the new pages land on.
        var newNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var upward = new List<Rename>();
        int firstClear = atNumber + count;
        foreach (var page in shifted)
        {
            if (page.Day >= firstClear) break;
            string to = naming.Title(1, firstClear);
            upward.Add(new Rename(page.Title, to, page.Path, Path.Combine(folder, to + ".md"), page.Date));
            newNames[page.Title] = to;
            firstClear++;
        }
        upward.Reverse();   // highest number first: no rename lands on a name in use

        var byDate = InDateOrder(shifted);
        var destinations = DestinationsKeepingGaps(byDate, runway, count);
        if (destinations is null)
            return Refused(PlanProblem.Said(AssistWording.NoDaysAfterTheLastPage));

        var moves = new List<DateMove>();
        for (int i = 0; i < byDate.Count; i++)
        {
            if (destinations[i] is not { } to || byDate[i].Date == to) continue;
            moves.Add(new DateMove(newNames.GetValueOrDefault(byDate[i].Title, byDate[i].Title),
                                   Relative(byDate[i].Path), byDate[i].Date, to));
        }

        return new InsertPlan
        {
            CourseCode = course.Code, SectionNumber = section, Unit = 1, AtDay = atNumber, Naming = naming,
            Added = added, Renames = upward, Moves = moves,
            LinksToRewrite = CountLinksTo(course, section, upward.Select(r => r.From)),
            Problems = PlanProblem.In(problems, ClassNoun.Class), ProblemsForAMeeting = PlanProblem.In(problems, ClassNoun.Meeting),
        };
    }

    /// <summary>
    /// Pages by date, the number breaking a tie — and an UNDATED page placed by
    /// its number just before the first dated page numbered above it. Not
    /// "undated last": the mac's fix review measured that dating the old Week 1
    /// after Week 8, so the front page would have jumped to it.
    /// </summary>
    private static List<ClassRef> InDateOrder(IEnumerable<ClassRef> pages)
    {
        var dated = pages.Where(p => p.Date is not null).OrderBy(p => p.Date).ThenBy(p => p.Day).ToList();
        var undated = new Queue<ClassRef>(pages.Where(p => p.Date is null).OrderBy(p => p.Day));
        var ordered = new List<ClassRef>();
        foreach (var page in dated)
        {
            while (undated.Count > 0 && undated.Peek().Day < page.Day) ordered.Add(undated.Dequeue());
            ordered.Add(page);
        }
        ordered.AddRange(undated);
        return ordered;
    }

    /// <summary>
    /// Where each shifted page goes in a course that keeps its gaps: a page
    /// already after the page before it stays; otherwise it takes the first
    /// runway day after that page. An undated page stays undated (null). Null
    /// overall when a page has nowhere to go.
    /// </summary>
    private static List<DateOnly?>? DestinationsKeepingGaps(List<ClassRef> shifted, List<DateOnly> runway, int skippingFirst)
    {
        var destinations = new List<DateOnly?>();
        DateOnly? previous = skippingFirst > 0 && skippingFirst <= runway.Count ? runway[skippingFirst - 1] : null;
        foreach (var page in shifted)
        {
            if (page.Date is not { } own) { destinations.Add(null); continue; }
            DateOnly? chosen = previous is null || own > previous.Value ? own : null;
            chosen ??= runway.Where(d => previous is null || d > previous.Value).Cast<DateOnly?>().FirstOrDefault();
            if (chosen is null) return null;
            destinations.Add(chosen);
            previous = chosen;
        }
        return destinations;
    }

    /// <summary>How many links across the section point at any of these page names.</summary>
    private int CountLinksTo(Course course, int section, IEnumerable<string> titles)
    {
        var names = titles.ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (names.Count == 0) return 0;

        int total = 0;
        // Every page, as RewriteLinks walks them.
        foreach (string path in PagePaths.MarkdownPages(course.DirectoryPath, section))
        {
            string? text;
            try { text = PageToRewrite.TextAt(path); }
            catch { continue; }
            // Not UTF-8: RewriteLinks leaves it as it is, so its links are not counted (#1187).
            if (text is null) continue;

            // The shared rewriter's own count (#339, #318): a link inside code
            // or a comment is not counted, and an escaped pipe is a link.
            total += WikiLinks.CountLinksTo(names, text);
        }
        return total;
    }

    /// <summary>Carry out the insertion: rename, re-date, relink, then create the blanks.</summary>
    /// <remarks>
    /// ONE step through the door (#899 W7b2-1; the mac's
    /// <c>ClassInsertionPlanner.apply</c>, <c>makeRoomForClasses</c>): each
    /// rename (the new name written, the old one removed), each link
    /// rewritten, each date moved and each new page planned, every page read
    /// through the step, then made together, all or none. A rename whose new
    /// name is taken and a new page whose name is taken are still carried
    /// past and named, at plan time, and so is a class to be renamed or given
    /// another day that cannot be read (ruling 223.11); a page read only
    /// for its links that cannot be read is passed over; a page
    /// that cannot be written changes nothing ("Nothing was changed: …"), where #550 carried a failed
    /// write past and said the rest part way. A step the door leaves part way
    /// says that room was only partly made (#1068, ruling 223.8).
    /// </remarks>
    public AssistResult ApplyInsertClasses(InsertPlan plan, IProgress<string>? progress = null)
    {
        var course = Course(plan.CourseCode);
        int section = Section(course, plan.SectionNumber);
        // A plan that adds nothing because the dates ran out also changes
        // nothing; its reason is the one actionable sentence, so it is said
        // first (the mac's makeRoomForClasses; #1027 review 2, M2).
        if (plan.ChangesNothing && plan.Problems.Count == 0)
            return new AssistResult(true, AssistWording.NothingNeededMoving, null);
        if (plan.Added.Count == 0)
            throw new AssistRefusal(string.Join(" ", plan.Problems),
                                    string.Join(" ", course.Configuration.ClassNoun == ClassNoun.Meeting
                                        ? plan.ProblemsForAMeeting ?? plan.Problems : plan.Problems));

        RefuseIfPlantoirIsBuilding(course);

        string backup;
        try { backup = BackUpOnceForThisConversation(course, plan.SectionNumber); }
        catch (Exception error)
        {
            throw RefusalForACopyThatStopped(course, BackupStopped.NotDone.NothingMoved, error);
        }

        var step = NewUndoStep("makeRoomForClasses", course.Code, section);
        RoomPlanned room;
        try
        {
            room = PlanTheRoom(plan, progress, step, course, section);
            // Today's in-memory undo keeps no entry of its own for this (the
            // mac's rule: `makeRoomForClasses` records none there either), so
            // the menu's trail line is told when a file was written (#489, M1).
            if (MakeTheUndoStep(step, tryingAgain: true)) NoteAChangeWithNoUndoEntry();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // All or none, or only some of it made and not put back (#1068, ruling 223.8).
            throw RefusalForAChangeThatStopped(error, new SaveThatStopped.Change.MadeRoom(section), course);
        }
        return room.Reply(this, plan, course, section, backup);
    }

    /// <summary>What making room planned: the counts the reply says, every one of what the step will WRITE.</summary>
    /// <param name="CreatedPaths">The full paths of the blank class pages planned into the step: a page
    /// already standing at a path is not among them. Duplicate Class asks it, because it is the one
    /// question link rewriting and date moves cannot fool (#200 A), now asked of the plan (#899 W7b2-2).</param>
    private sealed record RoomPlanned(IReadOnlyList<string> CreatedPaths, int Renamed, int Moved, int Links,
                                      IReadOnlyList<string> Undated, IReadOnlyList<string> NotFinished)
    {
        /// <summary>How many blank class pages are planned.</summary>
        internal int Created => CreatedPaths.Count;

        /// <summary>
        /// The classes left without their new day or name, named to follow an
        /// answer or a refusal (ruling 223.11): a space first, empty when every
        /// class was done. A page already named in the line it follows is not
        /// named again (the mac's <c>leftUndoneToFollow</c>).
        /// </summary>
        internal string LeftUndone(AssistWorkspace workspace, string? alreadyNamed = null)
        {
            List<string> Others(IReadOnlyList<string> names) => names
                .Where(name => !string.Equals(name, alreadyNamed, StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var undated = Others(Undated);
            var notFinished = Others(NotFinished);
            return (undated.Count > 0 ? " " + workspace.NewDatesCouldNotBeSet(undated) : "")
                 + (notFinished.Count > 0 ? " " + workspace.ChangeCouldNotFinish(notFinished) : "");
        }

        /// <summary>The reply, said once the step is made: as Make Room has always said it.</summary>
        /// <param name="forACopy">Duplicate Class has said already that its copy is hidden, so the reply does not say it again (ruling 222.16).</param>
        internal AssistResult Reply(AssistWorkspace workspace, InsertPlan plan, Course course, int section, string backup,
                                    bool forACopy = false)
        {
            string leftUndone = LeftUndone(workspace);

            string said =
                (Created > 0 ? AssistWording.MadeRoom(Created, plan.PositionTitle) + " " : "") +
                AssistWording.MadeRoomByRenamingAndMoving(Renamed, Moved, Links) + " " +
                (Created == 0 || forACopy ? "" : (Created == 1 ? AssistWording.MadeRoomNewPageIsHidden : AssistWording.MadeRoomNewPagesAreHidden) + " ") +
                AssistWording.LookTheSectionOverBeforePublishing;
            said += leftUndone;

            // Where the copy made before it is, on the mac's condition
            // (`makeRoomForClasses` → `movesAnythingElse`); Round 37 number 5
            // dropped the sentence that "undo that" would not take it back.
            if (plan.Renames.Count > 0 || plan.Moves.Count > 0)
                said += "\n\n" + ClassChangeWording.OtherClassesMoved(backup);

            // A club's teacher reads the mac's line (#1027 review 3, M1).
            string? forAClubsTeacher = workspace.NounForCourse(course.Code) == ClassNoun.Meeting
                ? AssistWording.MadeRoomForAMeeting(Created, plan.PositionTitle) + leftUndone
                : null;
            return new AssistResult(true, said, backup) { ForTheTeacher = forAClubsTeacher };
        }
    }

    /// <summary>
    /// Plans making room into <paramref name="step"/>, writing nothing: every
    /// rename as a write of the new name and a remove of the old, every link,
    /// date and new page, each page read through the step as it will be left.
    /// </summary>
    private RoomPlanned PlanTheRoom(InsertPlan plan, IProgress<string>? progress, UndoActionStep step, Course course, int section)
    {
        // Every count is of what is PLANNED, as the mac's
        // ClassInsertionPlanner counts (#422): a rename skipped because its
        // new name is taken is not "renamed", and links are counted only on a
        // page that holds them. A page that is not finished is NAMED (by its
        // name at that moment), never swallowed.
        var notFinished = new List<string>();
        int notRenamed = 0, notReDated = 0, notAdded = 0;

        // Highest day first, so a rename never lands on a name still in use.
        progress?.Report("Renaming the classes that come after…");
        var renamed = new List<Rename>();
        foreach (var rename in plan.Renames)
        {
            if (!step.Exists(rename.FromPath)) continue;   // nothing there to rename
            // Taken (a page of the teacher's own, made after the plan was
            // shown): never written over, and named.
            if (step.Exists(rename.ToPath)) { notFinished.Add(rename.From); notRenamed++; continue; }
            // Not to be read (another program holds it, or it is not UTF-8): it keeps its name, and is named.
            if (TextIfItCanBeRead(step, rename.FromPath) is not { } text) { notFinished.Add(rename.From); notRenamed++; continue; }
            step.Write(rename.ToPath, PageFrontmatter.SetTitle(text, rename.To));
            step.Remove(rename.FromPath, nowAt: rename.ToPath);
            renamed.Add(rename);
        }

        progress?.Report("Following the links that pointed at them…");
        int linksUpdated = RewriteLinks(course, section, renamed, step);

        progress?.Report("Moving the dates…");
        string tail = SiblingTimeAndOffset(course, section, ClassPages(course, section));
        // A class the writer could not date (#308, the mac's #186) is NAMED —
        // by its new name, since it is renamed and moved in the step.
        var undated = new List<string>();
        // Counted from what is PLANNED (#308 review F1, as the mac's
        // ClassInsertionPlanner counts): a class declined or already on its
        // date is not "moved".
        int moved = 0;
        // A rename that did not happen leaves its page under the OLD name — and
        // the new name may be a page of the teacher's own (that is usually why
        // it did not happen), which must not be given this class's date.
        var notRenamedTo = plan.Renames.Where(r => !renamed.Contains(r))
            .Select(r => r.To).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var move in plan.Moves)
        {
            string full;
            try
            {
                // Renamed pages are found under their NEW name, in the step.
                full = notRenamedTo.Contains(move.Title)
                    ? PagePaths.ResolveInside(_folder, move.RelativePath)
                    : Path.Combine(ClassFolder(course, section), move.Title + ".md");
                if (!step.Exists(full)) full = PagePaths.ResolveInside(_folder, move.RelativePath);
            }
            catch (Exception error) when (error is not (IOException or UnauthorizedAccessException))
            {
                // A page whose place cannot be named (it leads outside the
                // working folder): carried past and named, as before.
                notFinished.Add(move.Title);
                notReDated++;
                continue;
            }
            if (TextIfItCanBeRead(step, full) is not { } text)
            {
                // There, and not to be read: it keeps its day and is named, by
                // the name it has now (ruling 223.11). One deleted since the
                // plan is nothing to look over.
                if (step.Exists(full))
                {
                    notFinished.Add(Path.GetFileNameWithoutExtension(full));
                    notReDated++;
                }
                continue;
            }

            bool sectionLocal = PagePaths.IsSectionLocal(course.DirectoryPath, full);
            string key = sectionLocal ? "created" : "createdSection" + section;
            var edit = PageFrontmatter.SetCreated(text, key, move.To, tail);
            // By the name the page has in the step: renamed if its rename is planned.
            if (edit.Outcome == FrontmatterWriteOutcome.NoRoomForAKey) undated.Add(Path.GetFileNameWithoutExtension(full));
            if (edit.Changed)
            {
                step.Write(full, edit.Text);
                moved++;
            }
        }
        NoteSettingsLeftAsTheyWere(ActivityTrail.MakingRoomAct(course.Configuration.ClassNoun), undated.Count, course.Code, section);

        progress?.Report("Adding the new classes…");
        // The class folder is made by the swap with the pages, never
        // beforehand, so a refused step leaves no empty folder behind.
        var created = new List<string>();
        foreach (var added in plan.Added)
        {
            string path = Path.Combine(ClassFolder(course, section), added.Title + ".md");
            // Still taken: the class whose rename did not happen is there.
            // Not overwritten, and named rather than counted as made.
            if (step.Exists(path)) { notFinished.Add(added.Title); notAdded++; continue; }
            step.Write(path, ClassSkeleton(added, plan.Naming.IsNumbered ? null : plan.Unit, plan.Added.Count, tail));
            created.Add(path);
        }
        KeepPagesAsTheyCame(step, course, renamed);

        int unfinishedPages = notFinished.Distinct(StringComparer.OrdinalIgnoreCase).Count();
        if (unfinishedPages > 0)
            ActivityTrail.Note(ActivityTrail.Event.MakingRoomDidNotFinishEveryPage,
                $"{ActivityTrail.MakingRoomAct(course.Configuration.ClassNoun)} did not finish {(unfinishedPages == 1 ? "1 page" : $"{unfinishedPages} pages")}: " +
                $"{notRenamed} not renamed, {notReDated} not re-dated, 0 with links not updated, " +
                $"{notAdded} new not added",
                course.Code, section);

        return new RoomPlanned(created, renamed.Count, moved, linksUpdated, undated, notFinished);
    }

    /// <summary>
    /// A page as it came whose links the step changes is still as it came
    /// (#1194): each page's text before, under the name it had then, with its
    /// text after.
    /// </summary>
    private static void KeepPagesAsTheyCame(UndoActionStep step, Course course, IReadOnlyList<Rename> renamed)
    {
        var oldPlaces = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rename in renamed) oldPlaces[Path.GetFullPath(rename.ToPath)] = Path.GetFullPath(rename.FromPath);
        var before = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        var after = new List<(string Place, string Text)>();
        foreach (var (path, _, textAfter, bytesBefore) in step.ChangedFiles)
        {
            string place = Path.GetFullPath(path);
            if (bytesBefore is not null) before[place] = bytesBefore;
            if (textAfter is not null) after.Add((place, textAfter));
        }
        var asTheyCame = new PagesAsTheyCameInAStep(course.DirectoryPath);
        foreach (var (place, text) in after)
        {
            bool isRenamed = oldPlaces.TryGetValue(place, out string? oldPlace);
            // A new class where a renamed one stood: another page, not that one changed.
            if (!isRenamed && oldPlaces.ContainsValue(place)) continue;
            if (before.TryGetValue(isRenamed ? oldPlace! : place, out byte[]? was)) asTheyCame.Changed(was, SectionAdder.BytesOf(text));
        }
        asTheyCame.PlanInto(step);
    }

    /// <summary>A page's text as the step will leave it, or null when it cannot be read (the mac's <c>JournaledStep.readText</c>).</summary>
    private static string? TextIfItCanBeRead(UndoActionStep step, string full)
    {
        try { return step.ReadText(full); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>
    /// Points every link at a renamed page's new name, planned into
    /// <paramref name="step"/>.
    ///
    /// Obsidian does this itself when OBSIDIAN performs the rename. This one
    /// happens on disk, from another process — which Obsidian reads as a
    /// delete and a create, leaving links alone — and Obsidian may not be
    /// running at all. So it cannot be delegated. What Obsidian is good for is
    /// the list of forms that have to survive, and all of them do:
    /// <c>[[Page]]</c>, <c>[[Page|alias]]</c>, <c>![[Page]]</c>,
    /// <c>[[Page#Heading]]</c>, <c>[[Page#^block]]</c> and the combinations,
    /// because the pattern stops at <c>#</c> and <c>|</c> and only the name
    /// between the brackets moves.
    ///
    /// The one form NOT handled is Obsidian's optional Markdown-style link,
    /// <c>[text](Unit%202,%20Day%203.md)</c>. Every page Plantoir ships uses
    /// wikilinks, and the rest of the toolchain only understands those, so a
    /// vault switched to Markdown links has bigger problems than this — but it
    /// is a real gap and belongs written down rather than discovered.
    /// </summary>
    /// <returns>How many links are rewritten, on the pages planned into the
    /// step (the shared rewriter's own count, as the plan counts them). Every
    /// page is read through the step: a renamed page under its new name, never
    /// the name it no longer has.</returns>
    private int RewriteLinks(Course course, int section, IReadOnlyList<Rename> renames, UndoActionStep step)
    {
        if (renames.Count == 0) return 0;
        var byName = renames.ToDictionary(r => r.From, r => r.To, StringComparer.OrdinalIgnoreCase);
        var oldNames = byName.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
        int links = 0;

        // The section's pages as the step will leave them: those on the disk,
        // then each page the step writes that is not on the disk yet (a
        // renamed class under its new name). A page the step removes is
        // passed over by step.Exists below.
        var pages = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // The un-narrowed walk, never Pages: a link on the How I Teach page or in
        // a page kept by Undo must follow the class too (both rules' notNarrowed).
        foreach (string full in PagePaths.MarkdownPages(course.DirectoryPath, section))
        {
            if (seen.Add(Path.GetFullPath(full))) pages.Add(full);
        }
        foreach (string planned in step.PlannedWithContent)
        {
            if (planned.EndsWith(".md", StringComparison.OrdinalIgnoreCase) && seen.Add(Path.GetFullPath(planned)))
                pages.Add(planned);
        }

        foreach (string full in pages)
        {
            if (!step.Exists(full)) continue;
            // Read through the step. A page that cannot be read is passed over,
            // its links neither changed nor counted, as the mac does and as
            // CountLinksTo does for the plan (#1068, review 218-C L2).
            string text;
            try { text = step.ReadText(full); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { continue; }

            // Only the TARGET is rewritten; an alias after "|" is the
            // teacher's own words and stays exactly as written, and so do an
            // escaping backslash and a link inside code or a comment (#318,
            // #339) — the one shared rewriter.
            string updated = WikiLinks.Rewriting(text, byName);
            if (updated == text) continue;

            step.Write(full, updated);
            links += WikiLinks.CountLinksTo(oldNames, text);
        }
        return links;
    }

    // ---- Duplicating a lesson as the next class ----------------------------

    /// <summary>
    /// Work out what "duplicate Unit 3, Day 2 as my next class" would do,
    /// changing nothing.
    ///
    /// <para>The copy becomes the SOURCE'S next day — Unit 3, Day 3 — not a
    /// page after the last class of the course. Everything from there on
    /// shuffles, which <see cref="PlanInsertClasses"/> works out; this adds
    /// only which page is being copied and what it becomes.</para>
    /// </summary>
    /// <exception cref="AssistRefusal">
    /// No such page, a page that is not numbered, a section with no remembered
    /// timetable, a timetable with no day left, or a page that cannot be read.
    /// </exception>
    public DuplicateClassPlan PlanDuplicateClass(string courseCode, int sectionNumber, string pageTitle)
    {
        var course = Course(courseCode);
        int section = Section(course, sectionNumber);

        // ONE refusal for "no such page", reused rather than reworded. A
        // second sentence for a fact a teacher already meets elsewhere is how
        // two wordings for one thing start.
        string path = Page(course, section, pageTitle);
        string sourceTitle = Path.GetFileNameWithoutExtension(path);

        var numbers = course.Configuration.Naming.Parse(sourceTitle)
            ?? throw new AssistRefusal(
                ClassChangeWording.NotANumberedClassPage(sourceTitle),
                ClassChangeWording.NotANumberedClassPage(sourceTitle, course.Configuration.ClassNoun));

        // The source's own next day. Throws the timetable refusal unchanged,
        // which is the sentence that asks for the class dates.
        var insertion = PlanInsertClasses(course.Code, section, numbers.Unit, numbers.Day + 1, 1);
        if (insertion.Added.Count == 0)
        {
            string why = string.Join(" ", insertion.Problems);
            var nounOfTheCourse = course.Configuration.ClassNoun;
            string whyForTheTeacher = string.Join(" ",
                nounOfTheCourse == ClassNoun.Meeting && insertion.ProblemsForAMeeting is { } clubProblems ? clubProblems : insertion.Problems);
            throw new AssistRefusal(why.Length > 0 ? why : AssistWording.NoClassDateLeftForTheCopy(),
                whyForTheTeacher.Length > 0 ? whyForTheTeacher : AssistWording.NoClassDateLeftForTheCopy(nounOfTheCourse));
        }

        // A page that is not UTF-8 cannot be read either: a copy would lose its letters (#1197).
        string? sourceText;
        try { sourceText = PageToRewrite.TextAt(path); }
        catch { sourceText = null; }
        if (sourceText is null) throw new AssistRefusal(ClassChangeWording.CouldNotBeRead(sourceTitle));

        var added = insertion.Added[0];
        return new DuplicateClassPlan
        {
            CourseCode = course.Code,
            SectionNumber = section,
            SourceTitle = sourceTitle,
            SourceText = sourceText,
            NewTitle = added.Title,
            NewDate = added.Date,
            Insertion = insertion,
        };
    }

    /// <summary>
    /// Make the copy: the room and the source's words under a new title, a
    /// date of its own, and hidden, as ONE step.
    /// </summary>
    /// <remarks>
    /// <para><b>ONE step through the door</b> (#899 W7b2-2; the mac's
    /// <c>duplicateClass</c>): the room is planned into the step
    /// (<see cref="PlanTheRoom"/>, as Make Room plans it), the copy is planned
    /// into the same step over the blank page the room planned, and the step is
    /// made once, all or none. When the copy is refused once the room is
    /// planned (the place for it still holds a lesson, or it cannot be made
    /// certainly hidden), the room alone is made, in the same step under the
    /// same key, as before.</para>
    ///
    /// <para><b>Hidden however the source was.</b> A page made by duplicating
    /// a published lesson is a draft of next week's, and putting it in front
    /// of students the moment it is made is the one thing it must not do. The
    /// body is copied verbatim — including the frontmatter keys belonging to
    /// OTHER sections, which is what the mac does and what a teacher copying a
    /// shared page would expect.</para>
    ///
    /// <para><b>Undoable only when nothing else moved.</b> Today's in-memory
    /// undo (<c>UndoHistory</c>) is told the step's files once it is made, into
    /// the entry opened HERE, so this either records the whole change or
    /// records none of it. A partial undo that deleted the copy and left every
    /// later class renamed and re-dated would be worse than no undo at all, so
    /// when classes shuffled the entry is abandoned and the reply names the
    /// backup instead.</para>
    /// </remarks>
    public AssistResult ApplyDuplicateClass(DuplicateClassPlan plan, IProgress<string>? progress = null)
    {
        var course = Course(plan.CourseCode);
        int section = Section(course, plan.SectionNumber);
        string newPath = Path.Combine(ClassFolder(course, section), plan.NewTitle + ".md");

        // Leaving without reaching Done abandons the entry, so every refusal
        // below is safe by construction rather than by remembering.
        using var recording = UndoHistory.Record(_undo,
            $"duplicated “{plan.SourceTitle}” as “{plan.NewTitle}”");

        // PlanDuplicateClass refuses a plan that adds no class, so the room
        // always plans the copy's blank page.
        RefuseIfPlantoirIsBuilding(course);

        string backup;
        try { backup = BackUpOnceForThisConversation(course, plan.Insertion.SectionNumber); }
        catch (Exception error)
        {
            throw RefusalForACopyThatStopped(course, BackupStopped.NotDone.NothingCopied, error);
        }

        var step = NewUndoStep("duplicateClass", course.Code, section);
        RoomPlanned room;
        try
        {
            room = PlanTheRoom(plan.Insertion, progress, step, course, section);

            // The one case that could destroy a lesson (#200 A, the mac's #163).
            // Asked of the PLAN — did this run plan the page standing there? —
            // not of the page's text. The text comparison this replaced was
            // defeated by the link pass: a destination whose rename was skipped
            // but which linked to a page that WAS renamed came back with
            // different text, read as "not the same page", and the copy was
            // written over the lesson.
            if (!room.CreatedPaths.Contains(newPath, StringComparer.OrdinalIgnoreCase))
            {
                MakeTheRoomAlone(step, course, section);
                ActivityTrail.Note(ActivityTrail.Event.ClassCopyNotMade,
                    ActivityTrail.CopyPlaceTakenLine(course.Configuration.ClassNoun), course.Code, section);
                // The room is made, so any other class left where it was is
                // named (ruling 223.11); the refusal names the copy's place itself.
                string leftUndone = room.LeftUndone(this, alreadyNamed: plan.NewTitle);
                throw new AssistRefusal(
                    ClassChangeWording.ThePlaceForTheCopyIsStillTaken(plan.NewTitle, backup) + leftUndone,
                    ClassChangeWording.ThePlaceForTheCopyIsStillTaken(plan.NewTitle, backup, course.Configuration.ClassNoun) + leftUndone);
            }

            progress?.Report($"Copying “{plan.SourceTitle}”…");
            string copied = TheCopy(plan, course, section, newPath, step);

            // Read back what is about to be written and ABANDON the copy rather
            // than write one this app cannot vouch for. `!= Hidden`, not
            // `== Visible`: "cannot tell" may well be published by the build.
            // Reachable — a TAB used as indentation in the source's block, or a
            // block whose first line is indented (SetDraft declines, #186) — and
            // safe: the blank the room planned here is `publish: false`.
            if (PageFrontmatter.Visibility(copied, section) != PageVisibility.Hidden)
            {
                MakeTheRoomAlone(step, course, section);
                ActivityTrail.Note(ActivityTrail.Event.ClassCopyNotMade,
                    ActivityTrail.CopyNotCertainlyHiddenLine(course.Configuration.ClassNoun), course.Code, section);
                throw new AssistRefusal(
                    ClassChangeWording.TheCopyCouldNotBeMadeHidden(plan.SourceTitle, plan.NewTitle, backup) + room.LeftUndone(this),
                    ClassChangeWording.TheCopyCouldNotBeMadeHidden(plan.SourceTitle, plan.NewTitle, backup,
                                                                   course.Configuration.ClassNoun) + room.LeftUndone(this));
            }

            step.Write(newPath, copied);
            bool changed = MakeTheUndoStep(step, tryingAgain: true);
            // Recorded ONLY when nothing else moved. Left unsettled otherwise,
            // so the scope abandons it, and the menu's trail line is told that
            // a file was written with no entry (#489, M1).
            if (!plan.MovesOtherClasses) recording.Done();
            else if (changed) NoteAChangeWithNoUndoEntry();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // All or none, or only some of it made and not put back (#1068, ruling 223.8).
            throw RefusalForAChangeThatStopped(error, new SaveThatStopped.Change.Duplicated(), course);
        }

        string said = ClassChangeWording.CopiedTo(plan.SourceTitle, plan.NewTitle, plan.NewDate);
        if (plan.MovesOtherClasses)
        {
            // What moved, and — already the last paragraph of that message, on
            // exactly this condition — that the backup is the way back rather
            // than "undo that". Saying ClassChangeWording.OtherClassesMoved
            // here as well would print it twice.
            said += "\n\n" + room.Reply(this, plan.Insertion, course, section, backup, forACopy: true).Message;
        }
        else
        {
            said += "\n\n" + AssistWording.ACreatedPageCanBeTakenBack;
        }

        // The line the assistant's window shows names a class left where it was (ruling 223.11).
        return new AssistResult(true, said, backup)
        {
            ForTheTeacher = ClassChangeWording.Duplicated(plan.SourceTitle, plan.NewTitle) + room.LeftUndone(this),
        };
    }

    /// <summary>
    /// The copy is refused once the room is planned: the room alone is made,
    /// in the same step (the mac's <c>duplicateStep.make()</c> before its
    /// refusal), and noted as a change with no undo entry when it wrote a file.
    /// A step that stops says the page was not duplicated (#1068); one left part way says it was only partly duplicated.
    /// </summary>
    private void MakeTheRoomAlone(UndoActionStep step, Course course, int section)
    {
        try
        {
            if (MakeTheUndoStep(step, tryingAgain: true)) NoteAChangeWithNoUndoEntry();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw RefusalForAChangeThatStopped(error, new SaveThatStopped.Change.Duplicated(), course);
        }
    }

    /// <summary>
    /// The copy's text: the source's words under the new title, its own date
    /// and hidden, the siblings' time of day read through the step as the
    /// room will leave them (the mac's <c>duplicateStep.whilePlanning</c>).
    /// </summary>
    private string TheCopy(DuplicateClassPlan plan, Course course, int section, string newPath, UndoActionStep step)
    {
        bool sectionLocal = PagePaths.IsSectionLocal(course.DirectoryPath, newPath);
        string tail;
        PlanningThrough = step;
        try { tail = SiblingTimeAndOffset(course, section, ClassPages(course, section)); }
        finally { PlanningThrough = null; }

        // #200 B: REMOVE what the copy inherited, never add a per-section key
        // to hide it — see PageFrontmatter.WithoutPerSectionKeys for the page
        // that could never be published again while the reply said it was.
        string copied = PageFrontmatter.WithoutPerSectionKeys(plan.SourceText);
        copied = PageFrontmatter.SetTitle(copied, plan.NewTitle);
        copied = PageFrontmatter.SetCreated(
            copied, PageFrontmatter.CreatedKeyFor(section, sectionLocal), plan.NewDate, tail).Text;
        return PageFrontmatter.SetDraft(
            copied, PageFrontmatter.PublishKeyFor(section, sectionLocal), draft: true, section).Text;
    }

    // ---- Laying down a unit that has not been written yet ------------------

    /// <summary>
    /// Plan the class pages for a unit, on the section's own meeting dates.
    ///
    /// The dates come from <see cref="TimetableMemory"/> and the ones already
    /// spoken for are skipped, so "give me seven days in Unit 3" lands on the
    /// next seven days this class actually meets rather than the next seven
    /// days in the calendar. A teacher should never have to work that out.
    /// </summary>
    /// <summary>
    /// The day number a unit's next class takes: one past the highest day that
    /// already EXISTS in it, or 1 for a unit with no pages yet.
    /// </summary>
    /// <remarks>
    /// <para><b>Worked out rather than asked for, since 2026-09-09.</b>
    /// <c>add_classes</c> and <c>plan_add_classes</c> used to take a
    /// <c>firstDay</c> argument described as "1 unless the earlier days
    /// already exist" — a question the caller could only answer by going and
    /// looking at the section, and one it could get wrong. Left at its
    /// default, "add five more days to Unit 4" on a unit that already has
    /// Days 1–3 planned Days 1–5, reported three of them as already there,
    /// and created TWO pages for a teacher who asked for five.</para>
    ///
    /// <para>Counted from the pages on disk, published or NOT: a class a
    /// teacher has written and not yet shown anybody is still a day of the
    /// course, and numbering over it would collide with a real file. The mac
    /// has never taken the argument, and
    /// <c>contracts/assist-cases.json</c> describes neither tool as having
    /// one — an argument nobody can get wrong beats one with a sensible
    /// default. See issue #70.</para>
    /// </remarks>
    public int DayToCarryOnFrom(string courseCode, int sectionNumber, int unit)
    {
        var course = Course(courseCode);
        int section = Section(course, sectionNumber);

        int highestDay = 0;
        foreach (string page in ClassPages(course, section))
        {
            string title = Path.GetFileNameWithoutExtension(page) ?? "";
            if (course.Configuration.Naming.Parse(title) is { } found
                && found.Unit == unit && found.Day > highestDay)
                highestDay = found.Day;
        }
        return highestDay + 1;
    }

    public NewClassesPlan PlanAddClasses(string courseCode, int sectionNumber, int unit,
                                         int firstDay, int count)
    {
        var course = Course(courseCode);
        int section = Section(course, sectionNumber);

        if (unit < 1) throw new AssistRefusal(AssistWording.UnitNumberStartsAtOne);
        if (firstDay < 1) throw new AssistRefusal(AssistWording.DayNumberStartsAtOne);
        if (count < 1) throw new AssistRefusal(AssistWording.AskForAtLeastOneClass(), AssistWording.AskForAtLeastOneClass(course.Configuration.ClassNoun));
        var naming = course.Configuration.Naming;
        // A numbered course has one run of pages and no units (#274): any
        // unit but the one it is held as is refused BEFORE the dates are asked for.
        if (naming.IsNumbered && unit != 1)
            throw new AssistRefusal(NextClassPlanner.NoUnitsInANumberedCourse(course.Code, naming.Word));

        var remembered = TimetableMemory.Read(_folder, course.Code, section)
            ?? throw NoDatesToAddClassesTo(course, section);

        if (remembered.Dates.Count == 0)
            throw NoDatesToAddClassesTo(course, section);

        string folder = ClassFolder(course, section);
        var existing = ClassPages(course, section);

        // Dates already carried by a class page are spoken for. Working from
        // what the pages SAY, rather than counting from the start of the year,
        // means a course that has already been re-dated or reshuffled still
        // gets the right answer.
        // A unit course counts its pages on the mac, so one that is not UTF-8
        // holds its day too; a numbered course goes after the latest page with
        // a date, and the mac reads none from such a page (#1187).
        var taken = new HashSet<DateOnly>();
        foreach (string page in existing)
        {
            DateOnly? day = naming.IsNumbered ? DateOf(course, section, page) : DayHeldBy(course, section, page);
            if (day is { } date) taken.Add(date);
        }

        var free = remembered.Dates.Where(date => !taken.Contains(date)).ToList();

        // A numbered course orders by DATE and may have gaps (#274; mac
        // NextClassPlanner.positionAfterTheLatestPage): its next page goes on
        // the first class day after the LATEST dated page. The free-date rule
        // gave CODING's Week 10 a date five weeks before Week 8.
        if (naming.IsNumbered && taken.Count > 0)
            free = free.Where(date => date > taken.Max()).ToList();

        var classes = new List<NewClass>();
        var alreadyThere = new List<string>();
        var problems = new List<string>();
        int sharingCount = 0;

        for (int i = 0; i < count; i++)
        {
            int day = firstDay + i;
            string title = naming.Title(unit, day);
            string path = Path.Combine(folder, title + ".md");

            // Never written over. A page with this name may be a lesson the
            // teacher wrote months ago.
            if (File.Exists(path)) { alreadyThere.Add(title); continue; }

            DateOnly classDate;
            if (classes.Count < free.Count)
            {
                classDate = free[classes.Count];
            }
            else
            {
                classDate = remembered.Dates[^1];
                sharingCount++;
            }
            classes.Add(new NewClass(title, Relative(path), classDate, day));
        }

        return new NewClassesPlan
        {
            CourseCode = course.Code,
            SectionNumber = section,
            Unit = unit,
            Naming = naming,
            Classes = classes,
            AlreadyThere = alreadyThere,
            Problems = problems,
            SpareDatesLeft = Math.Max(0, free.Count - classes.Count),
            SharingTheLastDay = sharingCount,
        };
    }

    public NewClassesPlan PlanAddNextClass(string courseCode, int sectionNumber, string? unitAsked = null, int? days = null)
    {
        var course = Course(courseCode);
        int section = Section(course, sectionNumber);
        var naming = course.Configuration.Naming;

        // A numbered course (#274) has no units, so "start a new unit" and
        // "add three more days to Unit 1" have nothing to act on — refused
        // BEFORE the dates are asked for (class-planning.json → refusals).
        bool aboutAUnit = string.Equals(unitAsked, "next", StringComparison.OrdinalIgnoreCase)
                          || (days is > 0 && int.TryParse(unitAsked, out _));
        if (naming.IsNumbered && aboutAUnit)
            throw new AssistRefusal(NextClassPlanner.NoUnitsInANumberedCourse(course.Code, naming.Word));

        var remembered = TimetableMemory.Read(_folder, course.Code, section)
            ?? throw new AssistRefusal(
                AssistWording.CannotDateANewClassWithoutDates(course.Code, section),
                AssistWording.CannotDateANewClassWithoutDates(course.Code, section, course.Configuration.ClassNoun));

        if (remembered.Dates.Count == 0)
            throw new AssistRefusal(
                AssistWording.CannotDateANewClassWithoutDates(course.Code, section),
                AssistWording.CannotDateANewClassWithoutDates(course.Code, section, course.Configuration.ClassNoun));

        var existing = ClassPages(course, section);
        var existingTitles = existing.Select(p => Path.GetFileNameWithoutExtension(p) ?? "").ToList();

        if (days is { } howMany && howMany > 0 && int.TryParse(unitAsked, out int specificUnit))
            return PlanAddClasses(courseCode, sectionNumber, specificUnit,
                                  DayToCarryOnFrom(courseCode, sectionNumber, specificUnit), howMany);

        bool startingANewUnit = string.Equals(unitAsked, "next", StringComparison.OrdinalIgnoreCase);
        UnitDay next = startingANewUnit
            ? NextClassPlanner.FirstDayOfANewUnit(existingTitles, course.Configuration.UnitWord)
            : NextClassPlanner.NextUnitAndDay(existingTitles, naming);

        return PlanAddClasses(courseCode, sectionNumber, next.Unit, next.Day, 1);
    }

    /// <summary>
    /// Where a PLAIN "add the next class" would land, for settler S3 (#440) —
    /// the mac's <c>AssistToolRunner.nextClassReading</c>, ported as it is:
    /// the plan is made ONLY to learn whether one can be made (no remembered
    /// dates, or the course gone, is a refusal and gives null, so the real
    /// call runs and asks for the dates — ruling 7), and the unit and day come
    /// from <see cref="NextClassPlanner.NextUnitAndDay(IEnumerable{string}, ClassPageNaming)"/>
    /// over the section's pages, independently of the plan (stack-2 plan
    /// review, M1: a plan that changes nothing has no day to read). The unit
    /// word is the NAMING word — "Week" in a numbered course.
    /// </summary>
    public AssistNextClassReading? NextClassReading(string courseCode, int sectionNumber)
    {
        try
        {
            PlanAddNextClass(courseCode, sectionNumber);
            var course = Course(courseCode);
            int section = Section(course, sectionNumber);
            var naming = course.Configuration.Naming;
            var titles = ClassPages(course, section).Select(p => Path.GetFileNameWithoutExtension(p) ?? "");
            var next = NextClassPlanner.NextUnitAndDay(titles, naming);
            return new AssistNextClassReading(naming.Word, naming.IsNumbered, course.Configuration.ClassNoun,
                                              next.Unit, next.Day);
        }
        catch (AssistRefusal)
        {
            return null;
        }
    }

    /// <summary>Create the pages the plan describes. Backed up first, and undoable.</summary>
    /// <param name="actionKey">The step's key (<c>undo-action-steps.json</c>): <c>addClasses</c> for add_classes, <c>addNextClass</c> or <c>addNextClassInANewUnit</c> for add_next_class, as the mac's <c>AssistToolRunner.addNextClass</c> names them.</param>
    public AssistResult ApplyAddClasses(NewClassesPlan plan, IProgress<string>? progress = null, string actionKey = "addClasses")
    {
        var course = Course(plan.CourseCode);
        int section = Section(course, plan.SectionNumber);
        if (plan.ChangesNothing)
            // The model's copy alone: add_next_class answers the teacher
            // before it gets here, and add_classes is not in Plantoir's window.
            return new AssistResult(true, "Nothing to add — those classes already exist.", null);

        RefuseIfPlantoirIsBuilding(course);

        string backup;
        try { backup = BackUpOnceForThisConversation(course, plan.SectionNumber); }
        catch (Exception error)
        {
            throw RefusalForACopyThatStopped(course, BackupStopped.NotDone.NoPagesCreated, error);
        }

        // Undoable, and the END is what makes that true. `Save` records each
        // created page with no "before" at all, so undo deletes it — which is
        // exactly what AssistWording.ACreatedPageCanBeTakenBack promises the
        // teacher, and what this tool did not do until 2026-09-18 because the
        // entry was opened and never closed. Nothing here renames or re-dates
        // anything else, so there is no partial-undo question to ask: the mac
        // records this one too (AssistToolRunner, the placeholder-class path).
        // Named by the pages, as the mac names it; the list of recent changes adds the section.
        var planned = new List<string>();
        foreach (var created in plan.Classes) planned.Add(created.Title);
        using var recording = UndoHistory.Record(_undo, AssistWording.UndoneAddedClassPages(planned));
        void NameThePages(IReadOnlyList<string> names) =>
            recording.Describe(AssistWording.UndoneAddedClassPages(names), AssistWording.UndoneAddedClassPages(names, course.Configuration.ClassNoun));
        NameThePages(planned);
        recording.NameTheSection(course.Code, section);

        // Match the time of day and UTC offset the section's existing classes
        // use, so a new page sorts beside them rather than at midnight.
        string tail = SiblingTimeAndOffset(course, section, ClassPages(course, section));
        string folder = ClassFolder(course, section);

        // ONE step through the door (#899 W7b1; the mac's
        // PlaceholderClassPlanner.apply): every new page together, all or
        // none, each a writeFile with no before; the class folder is made by
        // the swap with them, never beforehand, and a refused swap removes
        // the empty folders it made, so none is left behind.
        var step = NewUndoStep(actionKey, course.Code, section);
        var added = new List<string>();
        try
        {
            foreach (var created in plan.Classes)
            {
                string path = Path.Combine(folder, created.Title + ".md");
                if (step.Exists(path)) continue;       // checked again: the plan may be minutes old
                step.Write(path, ClassSkeleton(created, plan.Naming.IsNumbered ? null : plan.Unit, plan.Classes.Count, tail));
                added.Add(created.Title);
            }
            MakeTheUndoStep(step, tryingAgain: true);
            // A page that was there by now was not added, so it is not named.
            if (added.Count > 0) NameThePages(added);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // All or none, or only some of it made and not put back (#1068, ruling 223.8).
            throw RefusalForAChangeThatStopped(error, new SaveThatStopped.Change.Added(plan.Classes.Count), course);
        }
        recording.Done();

        return new AssistResult(true,
            AssistWording.CreatedClassPages(
                plan.Classes.Count,
                (plan.Naming.UnitName(plan.Unit) is { } unitIn ? unitIn + " of " : "") + $"{course.Code} Section {section}",
                DateText.Iso(plan.Classes[0].Date), DateText.Iso(plan.Classes[^1].Date)) + " " +
            (plan.Classes.Count == 1 ? AssistWording.AddedClassesNewPageIsHidden : AssistWording.AddedClassesNewPagesAreHidden),
            backup);
    }

    /// <summary>Where a section's class pages live.</summary>
    /// <summary>
    /// What this course calls a unit. By CODE, because several planning paths
    /// carry the code rather than the course.
    /// </summary>
    public string UnitWordForCourse(string courseCode) => UnitWordFor(courseCode);

    /// <summary>
    /// A message with what the build found about the course added, as
    /// <see cref="Models.SiteHealthFinding.Appending"/> — except that the
    /// links-into-hidden-pages finding says
    /// <see cref="AssistWording.LinksIntoHiddenPagesWillBeOffered"/> instead of
    /// its pairs (#392, mac #379), ONLY when the same build printed the
    /// checklist marker, the offer on disk is that build's, and it holds
    /// something the teacher has not answered — so it never promises a sheet
    /// that will not come. Otherwise the finding's own words.
    /// </summary>
    private static string AppendingFindings(Course course, int section, LaunchOutcome? ran, string message)
    {
        // No build (a deploy that reused the last one, #799): nothing found.
        if (ran is not { } build) return message;
        var findings = build.Findings;
        if (findings is null || findings.Count == 0) return message;
        bool offered = build.LinksChecklist is { } marker
            && string.Equals(marker.Course, course.Code, StringComparison.OrdinalIgnoreCase)
            && marker.Section == section && marker.Pages > 0
            && LinksChecklistShowing.AfterAWatchedBuild(course, section, marker) is not null;
        if (!offered) return Models.SiteHealthFinding.Appending(message, findings);
        var parts = new List<string> { message };
        foreach (var finding in findings)
            parts.Add(finding.Name == LinksIntoHiddenPagesFinding && finding.Section == section
                ? AssistWording.LinksIntoHiddenPagesWillBeOffered(course.Code, section.ToString())
                : finding.AsText);
        return string.Join("\n\n", parts);
    }

    /// <summary>The site-health check whose finding the links checklist answers (<c>siteHealth.linksIntoHiddenPages</c>).</summary>
    internal const string LinksIntoHiddenPagesFinding = "linksIntoHiddenPages";

    /// <summary>
    /// What the front-page pointer needs for one class of one section (#274,
    /// #406): every class title, the class, its place INSIDE the course folder
    /// (never the disk path) and the course's recorded heading.
    /// </summary>
    internal SectionIndex.Pointer PointerFor(Course course, int section, string classPath) =>
        new(ClassPages(course, section).Select(page => Path.GetFileNameWithoutExtension(page)).ToList(),
            Path.GetFileNameWithoutExtension(classPath),
            Path.GetRelativePath(course.DirectoryPath, Path.GetFullPath(classPath)).Replace(Path.DirectorySeparatorChar, '/'),
            course.Configuration.FrontPageHeading);

    /// <summary>
    /// Whether pressing Preview should offer today's class for the front page
    /// (#406). Called by the section window's Preview button ONLY.
    /// </summary>
    public TodaysClassOnTheFrontPage.Offering? TodaysClassOffer(string courseCode, int sectionNumber, DateOnly today)
    {
        var course = Course(courseCode);
        int section = Section(course, sectionNumber);
        return TodaysClassOnTheFrontPage.Offer(course, section, ClassPages(course, section),
                                               SectionIndex.PathFor(course, section), today);
    }

    /// <summary>Show on Front Page, decided again for the day the question was asked.</summary>
    public TodaysClassOnTheFrontPage.Outcome ShowTodaysClass(string courseCode, int sectionNumber, DateOnly askedOn,
                                                             TodaysClassOnTheFrontPage.Offering offering)
    {
        var course = Course(courseCode);
        int section = Section(course, sectionNumber);
        var classes = ClassPages(course, section);
        return TodaysClassOnTheFrontPage.ShowOnTheFrontPage(course, section, classes, SectionIndex.PathFor(course, section),
            askedOn, offering, path => PointerFor(course, section, path), SiblingTimeAndOffset(course, section, classes),
            // The sheet's own button (#899 W7b2-6; the mac's UndoStepMaker.sheet), on this workspace's list and door.
            () => NewUndoStep("showTodaysClassOnTheFrontPage", course.Code, section, madeBy: "sheet"));
    }

    /// <summary>
    /// Not Today, remembered for this section, day and class: ONE step of
    /// that one record (#899 W7b2-7), made by the sheet's own button (the
    /// mac's <c>UndoStepMaker.sheet</c>) on this workspace's list and door.
    /// </summary>
    /// <returns>False when the record could not be written: the answer stands, and only the record is lost.</returns>
    public bool DeclineTodaysClass(string courseCode, int sectionNumber, DateOnly askedOn,
                                   TodaysClassOnTheFrontPage.Offering offering)
    {
        var course = Course(courseCode);
        int section = Section(course, sectionNumber);
        return TodaysClassOnTheFrontPage.RecordNotToday(course, section, askedOn, offering,
            NewUndoStep("notTodayOnTheFrontPage", course.Code, section, madeBy: "sheet"));
    }

    /// <summary>
    /// What this course's TEACHER hears a class page called (#274). For the
    /// teacher's copy only; the model's copy is always the class form.
    /// </summary>
    public ClassNoun NounForCourse(string courseCode)
    {
        try { return Course(courseCode).Configuration.ClassNoun; }
        catch (AssistRefusal) { return ClassNoun.Class; }
    }

    /// <summary>How this course names its class pages — word AND scheme (#274).</summary>
    public ClassPageNaming NamingForCourse(string courseCode)
    {
        try { return Course(courseCode).Configuration.Naming; }
        catch (AssistRefusal) { return ClassPageNaming.Standard; }
    }

    private string UnitWordFor(string courseCode)
    {
        try { return Course(courseCode).Configuration.UnitWord; }
        catch (AssistRefusal) { return ClassPageTerm.DefaultWord; }
    }

    /// <summary>
    /// A page's path relative to its SECTION folder, which is the form the
    /// class-page rule needs.
    ///
    /// <para>Nothing above the section can reach the rule this way, so what a
    /// teacher called their working folder cannot change what counts as a
    /// lesson — and neither can what they called their COURSE folder, nor the
    /// <c>courses</c> folder itself. <see cref="Relative"/> is relative to the
    /// working folder, so its segments still include <c>courses</c>, the course
    /// code and <c>sectionN</c>; that was enough for the
    /// <c>C:\Users\x\Classroom</c> bug and not enough for the rest.</para>
    ///
    /// <para>A page OUTSIDE the section folder — every course-level SHARED
    /// page, which <c>PagePaths.MarkdownPages</c> deliberately includes —
    /// falls back to its own file NAME, so it is never a class page. Returning
    /// the last two components instead, which is what the mac tried first,
    /// puts the immediate parent's name back in front of the rule: that is the
    /// discredited "does the parent mention classes" sniff, and a false
    /// POSITIVE waiting to happen, because a course-level shared folder called
    /// "All Classes" would then make every shared page under it a lesson of
    /// every section. A shared page is not a class page; say so plainly rather
    /// than guess from a fragment of path.</para>
    ///
    /// <para>Mirrors <c>AssistSectionGraph.pathWithinSection</c> on the mac —
    /// its CODE, which returns <c>url.lastPathComponent</c>; that method's own
    /// header comment still says "last two components" and is stale.</para>
    /// </summary>
    private static string PathWithinSection(Course course, int sectionNumber, string fullPath)
    {
        string root;
        string full;
        try
        {
            root = Path.GetFullPath(course.SectionDirectory(sectionNumber));
            full = Path.GetFullPath(fullPath);
        }
        catch { return Path.GetFileName(fullPath); }

        if (!root.EndsWith(Path.DirectorySeparatorChar)) root += Path.DirectorySeparatorChar;
        // Case-insensitively, because Windows paths are: a page reached as
        // SECTION1\... must not read as a page outside section1.
        if (full.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            return full[root.Length..];
        return Path.GetFileName(full);
    }

    /// <summary>
    /// add_classes with no dates: the model's words are unchanged (#267), and
    /// they end with the question the window offers the dates sheet for. A
    /// club's teacher reads the same in the club's noun, the contract's
    /// <c>cannotDateANewClassWithoutDatesForAMeeting</c>, whose question the
    /// window offers the sheet for too (#1027 round 4).
    /// </summary>
    private static AssistRefusal NoDatesToAddClassesTo(Course course, int section) =>
        new(AssistWording.CannotDateNewClassesUntilAsked(course.Code, section),
            course.Configuration.ClassNoun == ClassNoun.Meeting
                ? AssistWording.CannotDateANewClassWithoutDatesForAMeeting(course.Code, section)
                : null);

    private static string ClassFolder(Course course, int sectionNumber)
    {
        // The naming half of the shared rule
        // (contracts/class-planning.json -> classFolder.naming).
        return Path.Combine(course.SectionDirectory(sectionNumber),
                            ClassFolderRule.Name(course.Configuration.ClassFolder,
                                                 course.Configuration.PerSectionFolders));
    }

    /// <summary>
    /// An empty class page in the shape every other class page takes.
    ///
    /// The teacher's own template, down to the frontmatter keys — with one
    /// deliberate difference. It starts <c>publish: false</c>: a page nobody
    /// has written yet has no business appearing in the site, and the teacher
    /// asked for exactly that.
    /// </summary>
    internal static string ClassSkeleton(NewClass created, int? unit, int howMany, string tail) =>
        PageTextFromLiteral(ClassSkeletonLiteral(created, unit, howMany, tail));

    /// <summary>
    /// A raw string literal made into the text of a teacher's page: LF line
    /// ends, as the Mac writes (#1040). A raw literal takes its line ends from
    /// the checkout that compiled it, so built from a <c>core.autocrlf true</c>
    /// checkout every line of the skeleton was CRLF except the two the unit
    /// tag adds.
    /// </summary>
    internal static string PageTextFromLiteral(string literal) => literal.ReplaceLineEndings("\n");

    /// <summary>The skeleton as the raw literal compiles, line ends and all; <see cref="ClassSkeleton"/> is what is written.</summary>
    internal static string ClassSkeletonLiteral(NewClass created, int? unit, int howMany, string tail)
    {
        string plural = howMany == 1 ? "This page was" : $"{howMany} of these were";
        // A numbered course has no units, so its page carries no unit tag —
        // the club start in setup_course.py writes "Week 1" untagged too.
        string tags = unit is { } u ? $"tags:\n  - unit-{u}\n" : "";
        return $"""
            ---
            title: {created.Title}
            publish: false
            created: {DateText.Iso(created.Date)}{tail}
            transcludeTitleSize: h2
            enableToc: false
            excludeBacklinks: true
            {tags}---

            %%
            This is the shape every class page takes: a numbered agenda of what
            happened, with links to the pages it used, then a short list of things
            to do before next time. Nothing is explained here — the links do that.

            {plural} created for you, dated to the days this class actually meets.
            Rename them, add more, delete the ones you do not need. The `created:`
            date is what puts them in order under All Classes, so a new page needs
            one of its own.

            {AssistWording.NewClassPageNote}
            Delete this comment when you do — comments never reach the site either.
            %%

            ## Agenda

            1.

            ## Things to do before our next class

            - [ ]

            """;
    }

    /// <summary>A step for one daily action, made by this workspace's surface (#899 W7a): <c>madeBy</c> is <c>menu</c>, <c>builtInAssistant:&lt;id&gt;</c> or <c>outsideAssistant::&lt;id&gt;</c>.</summary>
    /// <param name="madeBy">Who makes it when that is not this workspace's surface: <c>sheet</c> for a sheet's own button (#899 W7b2-5, the start of the year's Go, as the mac's <c>UndoStepMaker.sheet</c>).</param>
    internal UndoActionStep NewUndoStep(string actionKey, string courseCode, int section, string? madeBy = null)
    {
        UndoForThisProcess? list = UndoList;
        UndoDoor? door = UndoDoorOfATest ?? DoorWithTheSeams();
        return new(new UndoStepMaker(madeBy ?? UndoMadeBy, actionKey), _folder, courseCode, section, undo: list, door: door);
    }

    /// <summary>
    /// A step for an action on a page that belongs to the course, not to a
    /// section (#899 W7b2-4: the How I Teach page): held by the course
    /// (<c>holds: course</c>) with no section, as the mac's
    /// <c>JournaledStep(course:section: nil, holds: "course")</c>.
    /// </summary>
    internal UndoActionStep NewCourseUndoStep(string actionKey, string courseCode)
    {
        UndoForThisProcess? list = UndoList;
        UndoDoor? door = UndoDoorOfATest ?? DoorWithTheSeams();
        return new(new UndoStepMaker(UndoMadeBy, actionKey), _folder, courseCode, section: null, holds: "course", undo: list, door: door);
    }

    /// <summary>
    /// Remembers a section's class dates (<c>remember_timetable</c>, #899
    /// W7b1): <see cref="TimetableMemory.Write(string, string, int, IEnumerable{DateOnly}, string, DateOnly, string?)"/>
    /// as ONE step made by this workspace's surface, on its list.
    /// </summary>
    /// <returns>Not remembered when the dates could not be saved, as before; left part way, with the kept file to name (review 1, MEDIUM 1).</returns>
    public TimetableWriteOutcome RememberTimetable(string courseCode, int section, IEnumerable<DateOnly> dates, string source, DateOnly today) =>
        TimetableMemory.WriteDown(_folder, courseCode, section, dates, source, today,
                                  NewUndoStep("rememberTimetable", courseCode, section));

    /// <summary>Set a deploy for later as ONE step made by this workspace's surface (#949 S6, ruling 23): <see cref="TaskScheduling.ScheduleDeployAsAStep(string, string, int, DateTime, IReadOnlyList{CourseConfiguration.DeployDestination}, UndoActionStep)"/>.</summary>
    public string? ScheduleDeployAsAStep(string courseCode, int section, DateTime when,
                                         IReadOnlyList<CourseConfiguration.DeployDestination> promised) =>
        TaskScheduling.ScheduleDeployAsAStep(_folder, courseCode, section, when, promised,
                                             NewUndoStep("scheduleDeploy", courseCode, section));

    /// <summary>Cancel a deploy for later as ONE step made by this workspace's surface (#949 S6): null when done or nothing was set, else Task Scheduler's words.</summary>
    public string? CancelScheduledDeployAsAStep(string courseCode, int section) =>
        TaskScheduling.CancelScheduledDeployAsAStep(_folder, courseCode, section,
                                                    NewUndoStep("cancelScheduledDeploy", courseCode, section));

    /// <summary>A test's own door for every step of this workspace (the contract replay's list, with its clock); none in the app.</summary>
    internal UndoDoor? UndoDoorOfATest { get; init; }

    /// <summary>A test's seams for the door every step of this workspace goes through (a put-back that fails, a kill point); none in the app.</summary>
    internal UndoSeams? UndoSeams { get; init; }

#if DEBUG
    /// <summary>
    /// A UI test's (#899 W8c-2b, #1068): every step of this workspace is left
    /// part way as <c>startOfYear.leftPartWayCases</c>' door says, a real
    /// holder on the second file as it is swapped in, the first file's
    /// put-back refused, and both held open (<c>everythingStaysInUse</c>) until
    /// a button of the dialog or the banner is pressed. Set only by the app's
    /// <c>--start-of-year-stops-part-way-for-tests</c>, which exists only in a
    /// Debug build: compiled out of a Release build, so no teacher reaches it.
    /// </summary>
    public bool StopsPartWayForUiTests
    {
        init
        {
            if (value) UndoSeams = SeamsThatStopPartWay(letGo => ChangesLeftPartWay.AButtonIsPressedForTests = letGo);
        }
    }

    /// <summary>
    /// The same in the window's <c>plantoir-mcp</c> (#1068, 224-B), whose
    /// buttons are in another process: the files are held until this file
    /// exists. Set only from <see cref="StopsPartWayVariable"/>, in a Debug build.
    /// </summary>
    public string? StopsPartWayForUiTestsUntil
    {
        init
        {
            if (string.IsNullOrEmpty(value)) return;
            string file = value;
            UndoSeams = SeamsThatStopPartWay(letGo => _ = Task.Run(async () =>
            {
                while (!File.Exists(file)) await Task.Delay(50);   // timed: a Debug build's test hook, let go by a file
                letGo();
            }), anotherProgramSaves: file + AnotherProgramSavesSuffix);
        }
    }

    /// <summary>Beside the file of <see cref="StopsPartWayForUiTestsUntil"/>: when it is there, another program saves its content into a change's first page as that goes in (#1068, ruling 223.7).</summary>
    public const string AnotherProgramSavesSuffix = ".saves";

    /// <summary>What a Debug build's window tells its own server: the file of <see cref="StopsPartWayForUiTestsUntil"/>.</summary>
    public const string StopsPartWayVariable = "PLANTOIR_STOPS_PART_WAY_FOR_TESTS_UNTIL";

    /// <summary>
    /// The same for a change of a whole course's Curriculum connections (#1070),
    /// which no workspace makes. Called only by the app's
    /// <c>--connections-change-stops-part-way-for-tests</c>, in a Debug build.
    /// </summary>
    public static void AWholeCoursesChangeStopsPartWayForUiTests() =>
        UndoLists.Current.OutsideUndo.Seams = SeamsThatStopPartWay(letGo => ChangesLeftPartWay.AButtonIsPressedForTests = letGo);

    /// <param name="whenToLetGo">Given what lets the held files go, once and for all.</param>
    /// <param name="anotherProgramSaves">A file whose content is saved into the first page, in place, once; none when it is not there.</param>
    private static UndoSeams SeamsThatStopPartWay(Action<Action> whenToLetGo, string? anotherProgramSaves = null)
    {
        var guard = new object();
        var holders = new List<FileStream>();
        string? first = null;
        void Hold(string fullPath) => holders.Add(new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
        whenToLetGo(() =>
        {
            lock (guard)
            {
                foreach (FileStream holder in holders) holder.Dispose();
                holders.Clear();
            }
        });
        return new UndoSeams
        {
            BeforeEachSwap = (index, fullPath) =>
            {
                lock (guard)
                {
                    if (index == 0) first = fullPath;
                    if (index == 1 && holders.Count == 0) Hold(fullPath);
                }
            },
            BetweenKeepingAndRenaming = (index, fullPath) =>
            {
                if (index != 0 || anotherProgramSaves is null || !File.Exists(anotherProgramSaves)) return;
                using var page = new FileStream(fullPath, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
                page.Write(File.ReadAllBytes(anotherProgramSaves));
                page.SetLength(page.Position);
            },
            PutBackFailsAt = index =>
            {
                lock (guard)
                {
                    if (index == 0 && holders.Count == 1 && first is not null) Hold(first);
                    return index == 0;
                }
            },
        };
    }
#endif

    /// <summary>
    /// The step an action is planning through, or null (#899 W7a): while one
    /// is set, the planners (<see cref="PlanPublish"/>, <see cref="IndexChangeFor"/>,
    /// <see cref="WriterDeclines"/>, the visibility reads) read each page as
    /// the step will leave it, so an action that plans one class after
    /// another inside ONE step (a whole unit) plans each seeing the ones
    /// before it, as it did when each was written to the disk first. Held
    /// per flow of execution (<see cref="AsyncLocal{T}"/>), so a plan another
    /// caller runs on this workspace at the same moment reads the disk, never
    /// this action's half-planned step (part three, review 1, LOW 3).
    /// </summary>
    private readonly AsyncLocal<UndoActionStep?> _planningThroughHere = new();

    private UndoActionStep? PlanningThrough
    {
        get => _planningThroughHere.Value;
        set => _planningThroughHere.Value = value;
    }

    /// <summary>A page's text for a planner: through the step being planned, else the disk's; null when it is not UTF-8, so the plan leaves the page out (#1187, the mac's <c>JournaledStep.textAsPlanned</c>).</summary>
    private string? ReadPlanned(string path) =>
        PlanningThrough is { } step ? step.ReadTextIfUtf8(path) : PageToRewrite.TextAt(path);

    /// <summary>The list a step goes to: a test's own; none in the app, where each step goes to this workspace's working folder's own list (#949 W1).</summary>
    internal UndoForThisProcess? UndoList { get; init; }

    /// <summary>A door with this workspace's test seams over its list (a test's, else the working folder's); none without seams.</summary>
    private UndoDoor? DoorWithTheSeams()
    {
        if (UndoSeams is null) return null;
        UndoForThisProcess list = UndoList ?? UndoLists.Current.ForWorkingFolder(_folder);
        return new UndoDoor(list.Journal, list.Maintainers, seams: UndoSeams, trail: list.Trail);
    }

    /// <summary>This workspace's conversation, as a step's <c>madeBy</c> names it (one per workspace: the window's or the outside assistant's session).</summary>
    private readonly string _undoConversation = Guid.NewGuid().ToString("D");

    /// <summary>Who makes this workspace's steps (<c>undoJournal.madeBy</c>).</summary>
    internal string UndoMadeBy => Surface switch
    {
        AssistSurface.Menu => "menu",
        AssistSurface.LocalWindow => "builtInAssistant:" + _undoConversation,
        _ => "outsideAssistant::" + _undoConversation,
    };

    /// <summary>
    /// Makes the step, then tells today's in-memory undo (<c>UndoHistory</c>)
    /// exactly what <see cref="Save"/> used to: each file's text before and
    /// after, the front page as the door re-derived it included.
    ///
    /// <para>A front page that is there and could not be read is never taken
    /// for one that is not there (#1037): told as absent, "undo that" would
    /// delete it. Before the step it refuses the change, with nothing written
    /// or recorded; after the step it is left out of what is recorded.</para>
    /// </summary>
    /// <param name="tryingAgain">A change of several pages (#1068): the whole step is made again for a few seconds when a page could not be saved.</param>
    /// <returns>Whether the step changed any file, the re-derived front page included.</returns>
    internal bool MakeTheUndoStep(UndoActionStep step, IReadOnlyList<string>? frontPages = null, bool tryingAgain = false)
    {
        bool changedAny = false;
        var changes = step.ChangedFiles;
        var frontBefore = new List<(string Path, string? Text)>();
        foreach (string page in frontPages ?? step.FrontPages)
        {
            HeldFiles.FileBytes read = HeldFiles.ReadBytes(page);
            if (read.Outcome == HeldFiles.ReadOutcome.CouldNotReadNow) throw step.CouldNotReadNow(page);
            frontBefore.Add((page, TextIn(read)));
        }
        if (tryingAgain) Patience.Make(step.Make, _folder);
        else step.Make();
        foreach (var (path, before, after, beforeBytes) in changes)
        {
            changedAny = true;
            // Beside the pages, never part of today's change (the kept record
            // of Publish Class for a Date, as on the mac): the outside
            // assistants' undo_last_change leaves it, as it did.
            if (!step.TodaysUndoKeeps(path)) continue;
            _undo?.Touch(path, before, beforeBytes);
            _undo?.Wrote(path, after);
        }
        // A move today's undo keeps (a rollover's, #949 S7b2a; the mac's
        // saved files): told as the file gone from its old place and come to
        // its new one, as the release told it before it was a step. A website
        // record is told only as gone from its place, never the kept copy's
        // half (#959, the mac's onlyTheHalvesMovedAway): once a deploy has
        // written a new record there, undoing the kept half would delete the
        // only record of last year's website. The kept copy stays beside the
        // record an undo puts back, where nothing reads it.
        foreach (var (from, to, kind) in step.MovesTodaysUndoKeeps)
        {
            if (_undo is null) break;
            if (TextIn(HeldFiles.ReadBytes(to)) is not { } content) continue;
            UndoHistory.StandsApart apart = kind switch
            {
                UndoOp.MoveApart => UndoHistory.StandsApart.Website,
                UndoOp.SetAside => UndoHistory.StandsApart.NoDeployReads,
                _ => UndoHistory.StandsApart.No,
            };
            _undo.Touch(from, content, apart: apart);
            _undo.Wrote(from, null);
            if (apart != UndoHistory.StandsApart.No) continue;
            _undo.Touch(to, null);
            _undo.Wrote(to, content);
        }
        foreach (var (path, before) in frontBefore)
        {
            HeldFiles.FileBytes read = HeldFiles.ReadBytes(path);
            if (read.Outcome == HeldFiles.ReadOutcome.CouldNotReadNow) continue;
            string? after = TextIn(read);
            if (after == before) continue;
            changedAny = true;
            _undo?.Touch(path, before);
            _undo?.Wrote(path, after);
        }
        return changedAny;
    }

    /// <summary>A read's text, or null when there is none: the caller has asked first whether the file could not be read.</summary>
    private static string? TextIn(HeldFiles.FileBytes read) => read.Data is { } data ? HeldFiles.TextOf(data) : null;

    /// <summary>Writes a page and tells today's undo of it; one that is there and cannot be read is refused, never written or recorded (#1037).</summary>
    private void Save(string path, string text)
    {
        HeldFiles.FileBytes read = HeldFiles.ReadBytes(path);
        if (read.Outcome == HeldFiles.ReadOutcome.CouldNotReadNow) throw HeldFiles.Refusal(path, read);
        _undo?.Touch(path, TextIn(read));
        File.WriteAllText(path, text);
        _undo?.Wrote(path, text);
    }

    /// <summary>A path as the teacher sees it: relative to the working folder, forward slashes.</summary>
    public string Relative(string fullPath) =>
        Path.GetRelativePath(_folder, fullPath).Replace('\\', '/');

    private static string Humanize(IEnumerable<string> items)
    {
        var list = items.ToList();
        if (list.Count == 0) return "none";
        if (list.Count == 1) return list[0];
        return string.Join(", ", list.Take(list.Count - 1)) + " and " + list[^1];
    }
}

/// <summary>
/// A request that will not be carried out, with a reason a teacher can act on.
/// Never a stack trace, never a code — the assistant reads this back aloud.
/// </summary>
public sealed class AssistRefusal(string message, string? forTheTeacher = null) : Exception(message)
{
    /// <summary>
    /// What the teacher reads when it differs from <see cref="Exception.Message"/>
    /// by the course's noun (#1027): "meeting" in a club. The model reads the
    /// message, the class form, in every course (#267).
    /// </summary>
    public string ForTheTeacher { get; } = forTheTeacher ?? message;

    /// <summary>
    /// What a rollover stopped at with nothing changed (#958), which the
    /// menu's sheet names (<see cref="RollOverLastStep.Sentence"/>); null for
    /// any other refusal.
    /// </summary>
    public RollOverLastStep.Stop? RollOverStoppedAt { get; init; }

    /// <summary>The facts of a copy that could not be saved before a change (#1043), which the menu's sheet shows; null for any other refusal.</summary>
    public BackupStopped? BackupStopped { get; init; }

    /// <summary>A change of several pages that could not be saved, every page put back (#1068), which the menu's sheet shows with Try Again; null for any other refusal.</summary>
    public SaveThatStopped? SaveStopped { get; init; }

    /// <summary>A change only some of which was made, and which could not be put back (#1068): the menu's dialog says so, and the assistant's banner; null for any other refusal.</summary>
    public ChangeLeftPartWay? LeftPartWay { get; init; }
}

/// <summary>How an operation ended, and where the backup went.</summary>
public sealed record AssistResult(bool Succeeded, string Message, string? BackupPath)
{
    /// <summary>
    /// What the teacher reads when it differs from <see cref="Message"/>, the
    /// model's copy: a club's result line in "meeting" (#1027 review 3, M1).
    /// Null when the teacher reads the message itself.
    /// </summary>
    public string? ForTheTeacher { get; init; }

    /// <summary>
    /// How many of the pages the teacher NAMED a publish or hide changed: never
    /// the pages they link to, nor one already the way it was asked to be. What
    /// Publish Class for a Date counts in its answer (ruling 223.13).
    /// </summary>
    public int NamedPagesChanged { get; init; }

    /// <summary>The pages were moved and the front page could not follow (#1175); null when it did.</summary>
    public FrontPageStillShows? FrontPageStillShows { get; init; }

    /// <summary>The class the front page's own line names once a publish or hide is done, read from the page; null when it names none.</summary>
    public string? FrontPageShows { get; init; }

    /// <summary>Every page of a whole unit was as asked already: what was asked, for a front page left behind earlier (#1175). Null for any other answer.</summary>
    public FrontPageStillShows.After? EverythingWasAsAsked { get; init; }

    /// <summary>One page published or hidden while another program saved it (ruling 223.7); null otherwise. Its caller says it.</summary>
    public AnotherProgramChangedAPage? AnotherProgramChangedAPage { get; init; }

    /// <summary>The number of the step a publish or hide made on the Undo list, for Cancel at Deploy (ruling 227.2); null when it made none.</summary>
    public long? StepMade { get; init; }

    /// <summary>How many pages it published or hid, pages that links led to counted.</summary>
    public int PagesMoved { get; init; }

    /// <summary>The same pages, for the teacher's answer and the table under it (#1001, ruling 304.11); null for any other change.</summary>
    public AssistChangedPages? PagesChanged { get; init; }

    /// <summary>The sentence naming the pages a publish or hide left as they were (#308); null when there is none.</summary>
    public string? LeftAsTheyWere { get; init; }
}

/// <summary>
/// Runs one of the working folder's launchers. Abstracted so the plan logic can
/// be tested without Docker, and so the same operations work on macOS, where
/// the launchers are <c>preview.sh</c> and <c>deploy.sh</c>.
/// </summary>
public interface ILauncherRunner
{
    /// <param name="launcher">"preview" or "deploy" — the implementation adds the extension.</param>
    Task<LaunchOutcome> Run(string launcher, IReadOnlyList<string> arguments, string workingFolder,
                            IProgress<string>? progress, CancellationToken cancellation);
}

/// <summary>The result of one launcher run.</summary>
///
/// <remarks>
/// <para><see cref="Findings"/> is what the build said about the course's
/// FOLDERS — the same <c>PLANTOIR_HEALTH:</c> lines the app's own
/// <c>ScriptRunner</c> collects. It is optional so that the two-argument shape
/// every other caller uses keeps working; a runner that does not look for them
/// simply reports none.</para>
/// </remarks>
public readonly record struct LaunchOutcome(
    bool Succeeded,
    string Message,
    IReadOnlyList<Models.SiteHealthFinding>? Findings = null,
    int? ExitCode = null,
    LinksChecklistMarker? LinksChecklist = null,
    string? PreflightChangesLine = null,
    IReadOnlyList<string>? HeldStepTrailLines = null,
    IReadOnlyList<string>? DeployReplacedLines = null,
    CourseFolderNotOpened? FolderNotOpened = null)
{
    // FolderNotOpened: the course's folder the run's build could not open
    // (#870); null when it opened every one, or failed another way.
    // PreflightChangesLine: the run's one PLANTOIR_PREFLIGHT_CHANGES: line
    // (#899 Win-19), for the caller that named the report file to hand over
    // once the run has ended; null when the build printed none.
    // HeldStepTrailLines: the run's PLANTOIR_DATED: and PLANTOIR_REPAIRED:
    // lines, in the order printed, held for the preview's step (#899 Win-20):
    // the caller writes them on the trail only when the step was made.

    /// <summary>
    /// deploy.py's NEEDS_AN_ANSWER, which preview.ps1 and deploy.ps1 pass
    /// through under --non-interactive: a question nobody was there to answer
    /// (#391 / mac #378). Means that alone.
    /// </summary>
    public bool NeededAnAnswer => ExitCode == NeedsAnAnswerExitCode;

    public const int NeedsAnAnswerExitCode = 3;
}

/// <summary>The result of planning a whole unit publish/unpublish.</summary>
public sealed record WholeUnitPlanResult(
    bool HasPages,
    int MovingCount,
    string? PlanText,
    string? Summary,
    string? AlreadyDoneSentence,
    string? ErrorMessage)
{
    /// <summary>With <see cref="AlreadyDoneSentence"/>: every page is as asked, rather than one whose settings could not be added to.</summary>
    public bool EverythingIsAsAsked { get; init; }
}

