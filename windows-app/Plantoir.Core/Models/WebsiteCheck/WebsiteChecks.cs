namespace Plantoir.Core.Models;

/// <summary>
/// Every section's website check, by folder, course and section (#1233; the
/// mac's <c>WebsiteChecks.swift</c>), and the three ways one begins: after a
/// deploy, for a deploy made while Plantoir was closed, and Section ▸ Check
/// Website (<c>contracts/shared-rules.json</c> → <c>websiteCheck.when</c>).
/// </summary>
/// <remarks>
/// The interface thread's own, as every <see cref="WebsiteCheckRun"/> is. The
/// look at every section (<see cref="StartTheOwedAsync"/>) reads its files on
/// a worker, and what it found is used on the interface thread.
/// </remarks>
public sealed class WebsiteChecks
{
    // ---- Types ---------------------------------------------------------------------------

    /// <summary>What a look at one section found on the disk.</summary>
    private sealed record Look(Course Course, int Section, WebsiteCheckPlan.Website? Website, string? Newest, string? LastChecked);

    // ---- Stored properties ------------------------------------------------------------------

    public static WebsiteChecks Shared { get; } = new();

    /// <summary>What a check reaches out with: set as the app starts, or by a test. With none, nothing begins.</summary>
    public WebsiteCheckRun.Tools? Tools { get; set; }

    /// <summary>A check of the section began, moved, or ended, or its website was found: the folder and the course.</summary>
    public event Action<SectionKey>? Changed;

    private readonly Dictionary<SectionKey, WebsiteCheckRun> _runs = new();

    /// <summary>The deploys whose check has begun since Plantoir opened, so one that was cancelled, or had no connection, does not begin again by itself.</summary>
    private readonly HashSet<(SectionKey Section, string Deploy)> _begunForADeploy = new();

    /// <summary>The newest deploy of each section now being deployed, before it began.</summary>
    private readonly Dictionary<SectionKey, string> _newestBeforeTheDeploy = new();

    // ---- Functions -------------------------------------------------------------------------------

    /// <summary>The section's check, made the first time it is asked for and never replaced.</summary>
    public WebsiteCheckRun RunOf(string folder, string courseCode, int section)
    {
        var key = SectionKey.For(folder, courseCode, section);
        if (_runs.TryGetValue(key, out var kept)) return kept;
        var made = new WebsiteCheckRun();
        made.Changed += () => Changed?.Invoke(key);
        return _runs[key] = made;
    }

    /// <summary>The section's built output: where the launchers built it, as its Problems record is.</summary>
    private static string SectionOutput(string folder, Course course, int section) =>
        BuildOutputLocation.ForSection(SectionProblems.BuildsRootFor(folder), course.Code, section);

    /// <summary>The teacher's own domain for each destination, read from the settings on the interface thread, which changes them.</summary>
    private static IReadOnlyDictionary<string, string> OwnDomains(Course course, int section) =>
        WebsiteCheckRules.Destinations.ToDictionary(destination => destination, destination => course.Configuration.CustomDomain(section, destination));

    /// <summary>
    /// Begins a check of the section, when it has a website to check, no check
    /// of it is running and it is not being deployed. True when it began.
    /// </summary>
    public bool Start(string folder, Course course, int section, WebsiteCheckReason why, Action? whenEnded = null)
    {
        var domains = OwnDomains(course, section);
        var website = ReferenceCourse.IsKeptForReference(course)
            ? null : WebsiteCheckPlan.WebsiteOf(course.DirectoryPath, section, destination => domains[destination]);
        var run = RunOf(folder, course.Code, section);
        run.NoteTheWebsite(website);
        if (website is null || Tools is not { } tools || run.IsRunning) return false;
        if (CourseActivity.SectionIsBeingDeployed(folder, course.Code, section)) return false;
        run.Start(new WebsiteCheckRun.Request(course.DirectoryPath, SectionOutput(folder, course, section), course.Code,
                                              ReferenceCourse.ShownCode(course), section, website, why), tools, () =>
        {
            _ = SectionProblems.ReloadAsync(folder, course.Code, course.SectionNumbers.ToList());
            whenEnded?.Invoke();
        });
        return true;
    }

    /// <summary>
    /// A deploy of the section is beginning: its check stops, and the newest
    /// deploy so far is kept to tell whether this one reached a website.
    /// </summary>
    public void ADeployBegins(string folder, Course course, int section)
    {
        RunOf(folder, course.Code, section).StopForADeploy();
        _newestBeforeTheDeploy[SectionKey.For(folder, course.Code, section)] =
            WebsiteCheckPlan.NewestDeploy(course.DirectoryPath, section)?.Name ?? "";
    }

    /// <summary>
    /// That deploy has ended and the section has been given back. Checks the
    /// website when the deploy put one up: its record is newer than any before
    /// it. One that failed, or went to a folder, left none. Safe twice.
    /// </summary>
    public void ADeployEnded(string folder, Course course, int section)
    {
        var key = SectionKey.For(folder, course.Code, section);
        if (!_newestBeforeTheDeploy.Remove(key, out string? before)) return;
        string? newest = WebsiteCheckPlan.NewestDeploy(course.DirectoryPath, section)?.Name;
        if (WebsiteCheckRules.IsOwed(newest, before) && Start(folder, course, section, WebsiteCheckReason.Deploy))
            _begunForADeploy.Add((key, newest!));
    }

    /// <summary>
    /// Checks every section deployed since Plantoir last checked it: a
    /// scheduled deploy that ran with Plantoir closed. A section looked at for
    /// the first time has its last deploy noted, so its next one counts. One
    /// section at a time: the next begins when this one has ended. The same
    /// look finds every section's website, for the menu.
    /// </summary>
    public async Task StartTheOwedAsync(string folder, IReadOnlyList<Course> courses)
    {
        var toLookAt = courses.Where(course => !ReferenceCourse.IsKeptForReference(course))
            .SelectMany(course => course.SectionNumbers.Select(section =>
                (Course: course, Section: section, Domains: OwnDomains(course, section), IsBeingChecked: RunOf(folder, course.Code, section).IsRunning)))
            .ToList();
        var looks = await Task.Run(() => toLookAt.Select(one => LookAt(folder, one.Course, one.Section, one.Domains, one.IsBeingChecked)).ToList());

        bool oneIsRunning = _runs.Values.Any(run => run.IsRunning);
        foreach (var look in looks)
        {
            RunOf(folder, look.Course.Code, look.Section).NoteTheWebsite(look.Website);
            if (oneIsRunning || !WebsiteCheckRules.IsOwed(look.Newest, look.LastChecked)) continue;
            var deploy = (SectionKey.For(folder, look.Course.Code, look.Section), look.Newest!);
            if (_begunForADeploy.Contains(deploy)) continue;
            if (!Start(folder, look.Course, look.Section, WebsiteCheckReason.Owed, () => _ = StartTheOwedAsync(folder, courses))) continue;
            _begunForADeploy.Add(deploy);
            oneIsRunning = true;
        }
    }

    /// <summary>Two or three small files. On a worker.</summary>
    private static Look LookAt(string folder, Course course, int section, IReadOnlyDictionary<string, string> domains, bool isBeingChecked)
    {
        string? newest = WebsiteCheckPlan.NewestDeploy(course.DirectoryPath, section)?.Name;
        string path = WebsiteCheckRecord.PathFor(SectionOutput(folder, course, section));
        string? last = WebsiteCheckRecord.Read(path)?.Deploy;
        if (last is null && !isBeingChecked)
            WebsiteCheckRecord.Write(path, course.Code, section, newest ?? "", checkedAt: null,
                                     Array.Empty<WebsiteCheckPageResult>(), Array.Empty<System.Text.Json.Nodes.JsonObject>());
        return new Look(course, section, WebsiteCheckPlan.WebsiteOf(course.DirectoryPath, section, destination => domains[destination]), newest, last);
    }

    /// <summary>Starts from nothing, for tests.</summary>
    internal void Reset()
    {
        foreach (var run in _runs.Values) run.StopForADeploy();
        _runs.Clear();
        _begunForADeploy.Clear();
        _newestBeforeTheDeploy.Clear();
        Tools = null;
    }
}
