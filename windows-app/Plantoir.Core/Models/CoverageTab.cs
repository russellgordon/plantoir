using System.Globalization;
using System.Text.Json;

namespace Plantoir.Core.Models;

/// <summary>
/// Which tabs a section's page has, and which one shows
/// (<c>shared-rules.json</c> → <c>coverageTab.tab.tabCases</c>, #811; the
/// mac's <c>SectionTabs</c>). The one list of a section's tabs
/// (<see cref="SectionProblems.Tab"/>): the page only draws what this answers.
/// Planning is a tab of the COURSE's page (<see cref="PlanningTab"/>), never
/// of a section's.
/// </summary>
public static class SectionTabBar
{
    /// <summary>
    /// The tabs in the bar, in order: Website, Coverage, Problems. Empty when
    /// Website would be the only one: no bar is drawn then.
    /// </summary>
    /// <param name="hasCurriculum">The course has a curriculum folder holding an expectation page.</param>
    /// <param name="recordHasMaps">The section's last map record names a map.</param>
    /// <param name="hasProblems">The section has problems to list.</param>
    public static IReadOnlyList<SectionProblems.Tab> Shown(bool hasCurriculum, bool recordHasMaps, bool hasProblems)
    {
        var tabs = new List<SectionProblems.Tab> { SectionProblems.Tab.Website };
        if (hasCurriculum || recordHasMaps) tabs.Add(SectionProblems.Tab.Coverage);
        if (hasProblems) tabs.Add(SectionProblems.Tab.Problems);
        if (tabs.Count == 1) tabs.Clear();
        return tabs;
    }

    /// <summary>The tab that shows: the one chosen while it is in the bar, otherwise Website, never a neighbour.</summary>
    public static SectionProblems.Tab Showing(SectionProblems.Tab chosen, IReadOnlyList<SectionProblems.Tab> shown) =>
        shown.Contains(chosen) ? chosen : SectionProblems.Tab.Website;

    /// <summary>Whether Back, Forward, Reload and the keyboard may reach the section's preview: only while Website shows.</summary>
    public static bool PreviewTakesCommands(SectionProblems.Tab showing) => showing == SectionProblems.Tab.Website;

    /// <summary>
    /// Whether what a build can raise over the page waits
    /// (<c>coverageTab.tab.alertsWait</c>): while Coverage shows. A question
    /// <c>preview.ps1</c> stops to ask is input and not an alert, and does not
    /// wait (Russell, 2026-11-13, on #811; Windows only).
    /// </summary>
    public static bool AlertsWait(SectionProblems.Tab showing) => showing == SectionProblems.Tab.Coverage;
}

/// <summary>
/// <c>about.json</c>, the record of the map a section's Coverage tab shows
/// (<c>file-formats.json</c> → <c>coverageTabMap</c>), as far as the app needs
/// it. Written by the shared Python on every build, and read here as content
/// this app did not write. Two records are equal when their text is.
/// </summary>
public sealed record CoverageTabRecord
{
    /// <summary>One map on the page, in the page's order.</summary>
    /// <param name="Pages">Each code whose page the build could name, and that page: a path below the course folder, <c>/</c> between its parts, with its <c>.md</c>, taken literally.</param>
    public sealed record Map(string Title, string Folder, int Expectations, int NotYetAddressed,
                             IReadOnlyDictionary<string, string> Pages);

    /// <summary>The only version this app reads.</summary>
    public const int Version = 1;

    private CoverageTabRecord(string source) => Source = source;

    /// <summary>The record as it was read.</summary>
    public string Source { get; }

    public string? BuildId { get; private init; }

    /// <summary>When the build that made the map STARTED, in nanoseconds since 1970; null when it could not be noted.</summary>
    public long? StartedNs { get; private init; }

    /// <summary>
    /// The names at the top of the course, hidden ones left out, as that build
    /// started; null in a record made before they were kept, or when they could
    /// not be read. What <see cref="BuildFreshness.ChangedSince"/> asks in place
    /// of the course folder's own time.
    /// </summary>
    public IReadOnlyCollection<string>? TopNames { get; private init; }

    /// <summary>
    /// The course's settings the map was made from, so the tab can tell when one
    /// of them has changed (#811); null when the record does not say.
    /// </summary>
    public CoverageMapMadeWith? MadeWith { get; private init; }

    /// <summary>
    /// The pages that build wrote itself after it started, which are no change
    /// to its map (#811); null when the record does not say.
    /// </summary>
    public PagesTheBuildWrote? WrittenByTheBuild { get; private init; }

    /// <summary>The page's file name in the folder, or null when there is no map.</summary>
    public string? Page { get; private init; }

    public IReadOnlyList<Map> Maps { get; private init; } = Array.Empty<Map>();

    /// <summary><see cref="StartedNs"/> as a moment.</summary>
    public DateTime? StartedAtUtc => StartedNs is { } nanoseconds ? DateTime.UnixEpoch.AddTicks(nanoseconds / 100) : null;

    public bool Equals(CoverageTabRecord? other) => other is not null && string.Equals(Source, other.Source, StringComparison.Ordinal);

    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Source);

    /// <summary>The record in <paramref name="text"/> when it is version 1 and can be read, else null. Never throws.</summary>
    public static CoverageTabRecord? Parse(string text)
    {
        try
        {
            using var document = JsonDocument.Parse(text);
            JsonElement root = document.RootElement;
            if (VersionIn(root) is not { } version || version != Version) return null;
            var maps = new List<Map>();
            if (root.TryGetProperty("maps", out var listed) && listed.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement map in listed.EnumerateArray())
                {
                    if (map.ValueKind != JsonValueKind.Object) continue;
                    var pages = new Dictionary<string, string>(StringComparer.Ordinal);
                    if (map.TryGetProperty("pages", out var named) && named.ValueKind == JsonValueKind.Object)
                        foreach (JsonProperty page in named.EnumerateObject())
                            if (page.Value.ValueKind == JsonValueKind.String) pages[page.Name] = page.Value.GetString()!;
                    maps.Add(new Map(TextIn(map, "title") ?? "", TextIn(map, "folder") ?? "",
                                     CountIn(map, "expectations"), CountIn(map, "notYetAddressed"), pages));
                }
            }
            return new CoverageTabRecord(text)
            {
                BuildId = TextIn(root, "buildId"),
                StartedNs = root.TryGetProperty("startedNs", out var started) && started.ValueKind == JsonValueKind.Number
                            && started.TryGetInt64(out long nanoseconds) ? nanoseconds : null,
                TopNames = NamesIn(root, "topNames"),
                MadeWith = CoverageMapMadeWith.In(root),
                WrittenByTheBuild = PagesTheBuildWrote.In(root),
                Page = TextIn(root, "page"),
                Maps = maps,
            };
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException) { return null; }
    }

    /// <summary>Whether <paramref name="text"/> is a record whose version is there and is not this app's.</summary>
    public static bool IsAnotherVersion(string text)
    {
        try
        {
            using var document = JsonDocument.Parse(text);
            return VersionIn(document.RootElement) is { } version && version != Version;
        }
        catch (JsonException) { return false; }
    }

    /// <summary>The version when it is a NUMBER: <c>true</c> is not version 1.</summary>
    private static double? VersionIn(JsonElement root) =>
        root.ValueKind == JsonValueKind.Object && root.TryGetProperty("version", out var version)
        && version.ValueKind == JsonValueKind.Number && version.TryGetDouble(out double number) ? number : null;

    internal static string? TextIn(JsonElement owner, string key) =>
        owner.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    /// <summary>The list of names under <paramref name="key"/>, or null unless it is a list of nothing but text.</summary>
    internal static IReadOnlyList<string>? NamesIn(JsonElement owner, string key)
    {
        if (!owner.TryGetProperty(key, out var listed) || listed.ValueKind != JsonValueKind.Array) return null;
        var names = new List<string>();
        foreach (JsonElement name in listed.EnumerateArray())
        {
            if (name.ValueKind != JsonValueKind.String) return null;
            names.Add(name.GetString()!);
        }
        return names;
    }

    private static int CountIn(JsonElement owner, string key) =>
        owner.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.Number
        && value.TryGetInt32(out int count) ? count : 0;
}

/// <summary>
/// What a section's <c>.coverage-tab</c> folder holds, read from
/// <c>about.json</c> and the page it names alone, never from the HTML
/// (<c>coverageTab.tab.readingTheRecord</c> and <c>coverageTab.mapOfThisBuild</c>;
/// the mac's <c>CoverageTab</c>).
/// </summary>
public static class CoverageTab
{
    /// <summary><c>mapOfThisBuild</c>'s three answers.</summary>
    public enum MapState { None, ThisBuild, AnotherBuild }

    /// <summary>
    /// What the tab has to show. <c>NoRecord</c>, <c>OtherVersion</c> and
    /// <c>NoMaps</c> are all <see cref="MapState.None"/>; the tab says each in its own words.
    /// </summary>
    public enum RecordKind { NoRecord, OtherVersion, NoMaps, ThisBuild, AnotherBuild }

    /// <summary>One reading of the folder.</summary>
    /// <param name="Record">The record, for the kinds this app reads (<c>NoMaps</c>, <c>ThisBuild</c>, <c>AnotherBuild</c>).</param>
    /// <param name="Page">The page to show, as a full path, when there is one.</param>
    /// <param name="Folder">The folder the page may read, and nothing outside it.</param>
    public sealed record Reading(RecordKind Kind, CoverageTabRecord? Record, string? Page, string Folder)
    {
        public MapState State => Kind switch
        {
            RecordKind.ThisBuild => MapState.ThisBuild,
            RecordKind.AnotherBuild => MapState.AnotherBuild,
            _ => MapState.None,
        };

        /// <summary>Whether there is a map to show and the record names one.</summary>
        public bool HasMaps => State != MapState.None && Record is { Maps.Count: > 0 };
    }

    public const string FolderName = ".coverage-tab";
    public const string RecordName = "about.json";
    public const string BuildIdName = ".build-id";

    /// <summary>A section's <c>.coverage-tab</c>, beside its built site.</summary>
    public static string FolderFor(string buildsRoot, string courseCode, int sectionNumber) =>
        Path.Combine(BuildOutputLocation.ForSection(buildsRoot, courseCode, sectionNumber), FolderName);

    /// <summary>The id of the section's build that started last, or null when it cannot be read or is empty.</summary>
    public static string? SectionBuildId(string buildsRoot, string courseCode, int sectionNumber)
    {
        string? text = TextOf(Path.Combine(BuildOutputLocation.ForSection(buildsRoot, courseCode, sectionNumber), BuildIdName))?.Trim();
        return string.IsNullOrEmpty(text) ? null : text;
    }

    /// <summary>
    /// Reads <paramref name="folder"/> against <paramref name="buildId"/>, the
    /// section's <c>.build-id</c>. Ids are compared for equality only, never ordered.
    /// </summary>
    public static Reading Read(string folder, string? buildId)
    {
        var nothing = new Reading(RecordKind.NoRecord, null, null, folder);
        if (TextOf(Path.Combine(folder, RecordName)) is not { } text) return nothing;
        if (CoverageTabRecord.Parse(text) is not { } record)
            return CoverageTabRecord.IsAnotherVersion(text) ? nothing with { Kind = RecordKind.OtherVersion } : nothing;
        if (record.Page is not { } name) return new Reading(RecordKind.NoMaps, record, null, folder);
        // A plain file name in the folder, never a path.
        if (!LocalSiteGuard.IsAcceptableSegment(name)) return nothing;
        string page = Path.Combine(folder, name);
        if (!File.Exists(page)) return nothing;
        bool isThisBuilds = buildId is not null && string.Equals(record.BuildId, buildId, StringComparison.Ordinal);
        return new Reading(isThisBuilds ? RecordKind.ThisBuild : RecordKind.AnotherBuild, record, page, folder);
    }

    /// <summary>
    /// The file's text, or null. Opened as the problems record is
    /// (<see cref="SectionProblemsRecord.OpenShared"/>), so a reading never
    /// stops the build replacing the file.
    /// </summary>
    private static string? TextOf(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            using var stream = SectionProblemsRecord.OpenShared(path);
            using var reader = new StreamReader(stream, System.Text.Encoding.UTF8);
            return reader.ReadToEnd();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }
}

/// <summary>
/// A click on a code in the map, <c>plantoir-coverage:open/&lt;buildId&gt;/&lt;map&gt;/&lt;code&gt;</c>,
/// read exactly (<c>coverageTab.tab.linkCases</c> and <c>linkRule</c>).
/// </summary>
public sealed record CoverageLink(string BuildId, int Map, string Code)
{
    public const string Scheme = "plantoir-coverage";

    /// <summary>Whether <paramref name="address"/> has the link's scheme, in any letter case.</summary>
    public static bool HasTheScheme(string address) =>
        address.StartsWith(Scheme + ":", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The link in <paramref name="address"/>, the web view's own string, or
    /// null unless it is exactly four parts, <c>open</c> first, each
    /// percent-decoded ONCE. A query, a fragment or a fifth part is not a link.
    /// </summary>
    public static CoverageLink? Parse(string address)
    {
        if (!HasTheScheme(address)) return null;
        string[] parts = address[(Scheme.Length + 1)..].Split('/');
        if (parts.Length != 4 || parts[0] != "open") return null;
        string buildId = Uri.UnescapeDataString(parts[1]);
        string place = parts[2];
        string code = Uri.UnescapeDataString(parts[3]);
        if (!IsMadeOf(buildId, "-") || !IsMadeOf(code, ".-")) return null;
        if (place.Length > 6 || !IsMadeOf(place, "", lettersAllowed: false)) return null;
        return new CoverageLink(buildId, int.Parse(place, NumberStyles.None, CultureInfo.InvariantCulture), code);
    }

    private static bool IsMadeOf(string text, string extra, bool lettersAllowed = true)
    {
        if (text.Length == 0) return false;
        foreach (char character in text)
        {
            if (char.IsAsciiDigit(character)) continue;
            if (lettersAllowed && char.IsAsciiLetter(character)) continue;
            if (extra.Contains(character)) continue;
            return false;
        }
        return true;
    }
}

/// <summary>
/// Where a click, a link or a page's own request may go from the map
/// (<c>coverageTab.tab.navigationCases</c>). The page may load itself and files
/// in its folder; a CLICK on a code is handed to the app; everything else is
/// refused without a word, web and email links included.
/// </summary>
public static class CoverageNavigation
{
    /// <summary>The host the map's page is served at (<see cref="LocalSiteGuard"/>).</summary>
    public const string Host = "coverage.plantoir.invalid";

    /// <summary>The map is one page that carries its own styles, so nothing else is served.</summary>
    public static readonly IReadOnlyDictionary<string, string> ContentTypes =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { [".html"] = "text/html" };

    /// <summary>What a page of the map may do: draw itself with the styles in it, which is the policy the build writes in the page too.</summary>
    public const string ContentSecurityPolicy =
        "default-src 'none'; style-src 'unsafe-inline'; base-uri 'none'; form-action 'none'";

    /// <summary>The guard for one section's map: its <c>.coverage-tab</c> is the only folder the view may read.</summary>
    public static LocalSiteGuard GuardFor(string coverageFolder, ILocalFiles? files = null) =>
        new(coverageFolder, Host, ContentTypes, files);

    public static LocalPageDecision Decide(string address, bool isNewWindow, bool byALinkClick, LocalSiteGuard guard)
    {
        if (CoverageLink.HasTheScheme(address))
            return byALinkClick && CoverageLink.Parse(address) is not null ? LocalPageDecision.HandToTheApp : LocalPageDecision.Refuse;
        // The plans' rule for the page's own files; but the map has no link to the outside.
        var decision = PlanNavigation.Decide(address, isNewWindow, byALinkClick, guard);
        return decision == LocalPageDecision.OpenOutside ? LocalPageDecision.Refuse : decision;
    }
}

/// <summary>
/// What a click on a code opens (<c>coverageTab.tab.itemCases</c>): the file the
/// build named for it, checked again at the click.
/// </summary>
public static class CoverageItem
{
    public enum Result
    {
        /// <summary>Open <see cref="Outcome.File"/>.</summary>
        Open,
        /// <summary>The page on screen is older than its record: show the record's page, open nothing.</summary>
        Reload,
        /// <summary>The record lists no page for this code on that map.</summary>
        NotListed,
        /// <summary>The file is no longer there, or a folder is.</summary>
        Gone,
        /// <summary>The file is not a page inside the course folder.</summary>
        Outside,
    }

    /// <param name="File">For <see cref="Result.Open"/>, the page's full path.</param>
    /// <param name="Place">For <see cref="Result.Open"/>, its place in the course folder, without <c>.md</c>.</param>
    public sealed record Outcome(Result Result, string? File = null, string? Place = null);

    private const string PageSuffix = ".md";

    /// <summary>
    /// The file <paramref name="link"/> names, through <paramref name="record"/>.
    /// The record's path is taken LITERALLY, never percent-decoded, and a part
    /// that cannot name a file or folder here refuses it. Whether the file is
    /// there and inside the course folder is <see cref="LocalSiteGuard"/>'s answer.
    /// </summary>
    public static Outcome Resolve(CoverageLink link, CoverageTabRecord? record, string courseFolder, ILocalFiles? files = null)
    {
        if (record?.BuildId is not { } recorded || !string.Equals(recorded, link.BuildId, StringComparison.Ordinal))
            return new Outcome(Result.Reload);
        if (link.Map < 0 || link.Map >= record.Maps.Count) return new Outcome(Result.NotListed);
        if (!record.Maps[link.Map].Pages.TryGetValue(link.Code, out string? source)) return new Outcome(Result.NotListed);
        if (!source.EndsWith(PageSuffix, StringComparison.Ordinal)) return new Outcome(Result.Outside);
        string[] parts = source.Split('/');
        foreach (string part in parts)
            if (!LocalSiteGuard.IsAcceptableSegment(part)) return new Outcome(Result.Outside);

        // The guard serves nothing here: it is asked only what is at a path.
        var guard = new LocalSiteGuard(courseFolder, CoverageNavigation.Host, CoverageNavigation.ContentTypes, files);
        string file = Path.Combine(guard.Root, Path.Combine(parts));
        if (guard.IsFolder(file) is not { } isAFolder) return new Outcome(Result.Gone);
        if (!guard.IsInside(file)) return new Outcome(Result.Outside);
        if (!guard.RealPath(file).EndsWith(PageSuffix, StringComparison.OrdinalIgnoreCase)) return new Outcome(Result.Outside);
        if (isAFolder) return new Outcome(Result.Gone);
        return new Outcome(Result.Open, file, source[..^PageSuffix.Length]);
    }
}

/// <summary>
/// Whether the map may be out of date (<c>coverageTab.tab.freshness</c>): from
/// <see cref="BuildFreshness.ChangedSince"/> asked of the map's own start, and,
/// when no page has changed, from the settings the map was made with (#811).
/// </summary>
public enum CoverageChange
{
    /// <summary>Nothing in the course changed after the map's build started.</summary>
    None,
    /// <summary>Something did.</summary>
    Pages,
    /// <summary>The map's build is dated later than now.</summary>
    Clock,
    /// <summary>No page did, and a setting the map is made from has (<see cref="CoverageMapMadeWith.HasChanged"/>).</summary>
    Settings,
    /// <summary>The record has no start time, so nobody can tell.</summary>
    Unknown,
    /// <summary>A new map's walk has not come back yet: no line, and no claim that it is current.</summary>
    NotKnownYet,
}

/// <summary>
/// Where a press of Make the Map (Again) stands (<c>coverageTab.tab.refresh</c>
/// and <c>sequenceRule</c>), kept per section in <see cref="SectionCoverage"/>.
/// </summary>
/// <param name="At">Where it stands.</param>
/// <param name="Reason">For <see cref="Step.Refused"/>, the sentence the refusal says.</param>
public sealed record CoverageRefresh(CoverageRefresh.Step At, string? Reason = null)
{
    public enum Step
    {
        None,
        /// <summary>Pressed: a preview still running is being stopped first. A run ending now is the OLD run's, and settles nothing.</summary>
        Starting,
        /// <summary>Its build has not yet written the map, or ended.</summary>
        Pending,
        /// <summary>The build ended, was stopped or never reached the map, or made none: the last map is kept.</summary>
        DidNotFinish,
        /// <summary>The preview could not start.</summary>
        Refused,
    }

    public static readonly CoverageRefresh None = new(Step.None);
    public static readonly CoverageRefresh Starting = new(Step.Starting);
    public static readonly CoverageRefresh Pending = new(Step.Pending);
    public static readonly CoverageRefresh DidNotFinish = new(Step.DidNotFinish);

    public static CoverageRefresh RefusedBecause(string reason) => new(Step.Refused, reason);

    /// <summary>Whether a press is under way, so another does nothing.</summary>
    public bool IsUnderWay => At is Step.Starting or Step.Pending;
}

/// <summary>
/// What the Coverage tab shows, from facts alone (<c>coverageTab.tab.stateCases</c>
/// and <c>stateRule</c>; the mac's <c>CoverageTabDisplay</c>). The view draws
/// what this answers; every line is a key of <see cref="CoverageTabWording"/>.
/// </summary>
public static class CoverageTabDisplay
{
    public enum FaceKind { CannotShow, Empty, Map }

    /// <summary>Everything the face depends on.</summary>
    public sealed record Facts
    {
        public CoverageTab.RecordKind Record { get; init; } = CoverageTab.RecordKind.NoRecord;
        public CoverageRefresh.Step Refresh { get; init; } = CoverageRefresh.Step.None;
        /// <summary>This window's own preview is building and has not yet printed its problems line.</summary>
        public bool OwnBuildBeforeItsMap { get; init; }
        /// <summary>This window's own preview is building at all, until its site first answers.</summary>
        public bool OwnBuildRunning { get; init; }
        /// <summary>This app is deploying the section.</summary>
        public bool Deploying { get; init; }
        /// <summary>Another program is building the course.</summary>
        public bool Elsewhere { get; init; }
        /// <summary>Another window of this app holds the section's preview.</summary>
        public bool OtherWindow { get; init; }
        public CoverageChange Changed { get; init; } = CoverageChange.None;
        /// <summary>Whether the record says when its build started.</summary>
        public bool StartKnown { get; init; } = true;
        /// <summary>This window's preview is up and showing the site: a press stops it and starts it again.</summary>
        public bool PreviewIsShowing { get; init; }
        /// <summary>The refresh under way stopped a preview that was showing, and starts it again with its build.</summary>
        public bool RestartingThePreview { get; init; }
        /// <summary>This window handed the section's preview to the web browser.</summary>
        public bool BrowserHasThePreview { get; init; }
        /// <summary>The page's guards could be put in place; false shows no map at all (the contract's <c>rulesCompiled</c>).</summary>
        public bool CanShowThePage { get; init; } = true;
        public bool ObsidianInstalled { get; init; } = true;
    }

    /// <summary>
    /// The facts, from the section's entry and what only its page knows:
    /// <paramref name="page"/> says which builds are under way, where the
    /// preview is, and whether the guarded view and Obsidian are there.
    /// </summary>
    public static Facts FactsFor(SectionCoverage.Entry entry, Facts page) => page with
    {
        Record = entry.Reading?.Kind ?? CoverageTab.RecordKind.NoRecord,
        Refresh = entry.Refresh.At,
        Elsewhere = entry.Elsewhere,
        Changed = entry.Changed,
        StartKnown = entry.Reading?.Record?.StartedAtUtc is not null,
        RestartingThePreview = entry.RestartsThePreview && entry.Refresh.IsUnderWay,
    };

    /// <summary>Where the keyboard goes when the tab is drawn again.</summary>
    public enum KeyboardGoes
    {
        /// <summary>It was on neither button, or its button is still there to press: it is left alone.</summary>
        Nowhere,
        /// <summary>Its button gave way to the other one, which can be pressed.</summary>
        ToTheOtherButton,
        /// <summary>No button can be pressed: to Coverage in the section's bar, which shows the focus ring.</summary>
        ToTheCoverageTab,
    }

    /// <summary>
    /// Where the keyboard goes when it is on one of the two buttons, Make the
    /// Map (the empty tab's) and Make the Map Again (the map's), and the tab is
    /// drawn again. A greyed button never keeps it: Windows takes a disabled
    /// control out of the Tab order and draws no focus ring on it, so a teacher
    /// using the keyboard could not see where they were (#811).
    /// </summary>
    /// <param name="wasOnMakeTheMap">The keyboard was on Make the Map.</param>
    /// <param name="wasOnMakeAgain">The keyboard was on Make the Map Again.</param>
    /// <param name="shows">What the tab shows now.</param>
    /// <param name="canBePressed">Whether the button it shows can be pressed.</param>
    public static KeyboardGoes KeyboardAfter(bool wasOnMakeTheMap, bool wasOnMakeAgain, FaceKind shows, bool canBePressed)
    {
        if (!wasOnMakeTheMap && !wasOnMakeAgain) return KeyboardGoes.Nowhere;
        if (shows == FaceKind.CannotShow || !canBePressed) return KeyboardGoes.ToTheCoverageTab;
        bool itsButtonIsStillThere = shows == FaceKind.Map ? wasOnMakeAgain : wasOnMakeTheMap;
        return itsButtonIsStillThere ? KeyboardGoes.Nowhere : KeyboardGoes.ToTheOtherButton;
    }

    /// <summary>The face: its description when it is empty, its lines in order, and its one button.</summary>
    public sealed record Face(FaceKind Kind, string? Description, IReadOnlyList<string> Lines, string? Button, bool ButtonEnabled);

    public static Face For(Facts facts)
    {
        if (!facts.CanShowThePage)
            return new Face(FaceKind.CannotShow, "cannotShowDescription", Array.Empty<string>(), null, false);

        bool isAnotherBuilds = facts.Record == CoverageTab.RecordKind.AnotherBuild;
        bool hasAMap = facts.Record == CoverageTab.RecordKind.ThisBuild || isAnotherBuilds;
        bool anyBuildRunning = facts.OwnBuildRunning || facts.Deploying || facts.Elsewhere;
        bool making = facts.Refresh is CoverageRefresh.Step.Pending or CoverageRefresh.Step.Starting
                      || facts.OwnBuildBeforeItsMap
                      || (isAnotherBuilds && anyBuildRunning);

        var lines = new List<string>();
        // The map's own date, said only as far as it is true: while a build is
        // making the map, .build-id already names the new build, so "the latest
        // build could not make a new one" would be false.
        bool saysTheLatestBuildMadeNone = false;
        if (facts.Record == CoverageTab.RecordKind.ThisBuild)
        {
            lines.Add(facts.StartKnown ? "asOf" : "asOfNoTime");
        }
        else if (isAnotherBuilds && (making || facts.OtherWindow))
        {
            lines.Add(facts.StartKnown ? "olderMapWhileBuilding" : "olderMapWhileBuildingNoTime");
        }
        else if (isAnotherBuilds)
        {
            lines.Add(facts.StartKnown ? "olderMap" : "olderMapNoTime");
            saysTheLatestBuildMadeNone = true;
        }

        if (making)
        {
            lines.Add(facts.RestartingThePreview ? "makingWithThePreview" : "making");
            if (facts.RestartingThePreview && facts.BrowserHasThePreview) lines.Add("browserReload");
        }
        else
        {
            bool refused = facts.Refresh == CoverageRefresh.Step.Refused;
            if (refused || facts.Refresh == CoverageRefresh.Step.DidNotFinish)
            {
                if (!hasAMap) lines.Add("couldNotMake");
                // Under olderMap the first line has said it (#831).
                else if (!saysTheLatestBuildMadeNone) lines.Add("couldNotMakeAgain");
                if (refused) lines.Add("refusedReason");
            }
            if (hasAMap && facts.Changed == CoverageChange.Pages) lines.Add("changedSince");
            if (hasAMap && facts.Changed is CoverageChange.Clock or CoverageChange.Unknown) lines.Add("mayBeOutOfDate");
            if (hasAMap && facts.Changed == CoverageChange.Settings) lines.Add("settingsChangedSince");

            if (facts.Deploying) lines.Add("deploying");
            else if (facts.Elsewhere) lines.Add("elsewhere");
            else if (facts.OtherWindow) lines.Add("otherWindow");
            else if (facts.PreviewIsShowing && !facts.OwnBuildRunning) lines.Add("previewRestarts");
        }
        if (hasAMap) lines.Add(facts.ObsidianInstalled ? "clickHint" : "noObsidian");

        bool enabled = !(making || anyBuildRunning || facts.OtherWindow);
        if (hasAMap) return new Face(FaceKind.Map, null, lines, "makeTheMapAgain", enabled);
        string description = facts.Record switch
        {
            CoverageTab.RecordKind.OtherVersion => "emptyOtherVersion",
            CoverageTab.RecordKind.NoMaps => "emptyNoCurriculum",
            _ => "emptyDescription",
        };
        return new Face(FaceKind.Empty, description, lines, "makeTheMap", enabled);
    }
}

/// <summary>
/// Every word the Coverage tab shows a teacher, verbatim from
/// <c>shared-rules.json</c> → <c>coverageTab.tab.words</c>, pinned key by key by
/// <c>CoverageTabTests</c>. <c>{when}</c> is the map's start, <c>{code}</c> a
/// code; <see cref="MachineWord.Placeholder"/> is filled by <see cref="Sentence"/>.
/// </summary>
public static class CoverageTabWording
{
    /// <summary>The key of the one line that is not the tab's own words: the refusal's sentence.</summary>
    public const string RefusedReason = "refusedReason";

    /// <summary>Each <c>words</c> key and this app's sentence, as the contract writes it (placeholders unfilled).</summary>
    public static IReadOnlyDictionary<string, string> ByKey { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["tabCoverage"] = "Coverage",
        ["asOf"] = "Made when this section was last built, {when}.",
        ["asOfNoTime"] = "Made when this section was last built.",
        ["olderMap"] = "This map is from an earlier build, {when}. The latest build could not make a new one. Make the Map Again to try once more.",
        ["olderMapNoTime"] = "This map is from an earlier build. The latest build could not make a new one. Make the Map Again to try once more.",
        ["olderMapWhileBuilding"] = "This map is from an earlier build, {when}.",
        ["olderMapWhileBuildingNoTime"] = "This map is from an earlier build.",
        ["making"] = "Making the map again with a new build of this section…",
        ["makingWithThePreview"] = "Making the map again with a new build of this section… Its preview starts again when the build is done, at the page you were last reading.",
        ["previewRestarts"] = "Making the map again starts this section’s preview again, at the page you were last reading.",
        ["browserReload"] = "If this section’s preview is open in your web browser, reload it there once the build is done.",
        ["couldNotMakeAgain"] = "The map could not be made again this time.",
        ["couldNotMake"] = "The map could not be made this time.",
        ["changedSince"] = "Pages in the course have changed since then, so the map may be out of date.",
        ["settingsChangedSince"] = "The course’s settings have changed since then, so the map may be out of date.",
        ["mayBeOutOfDate"] = "Plantoir cannot tell whether pages have changed since then, so the map may be out of date.",
        ["deploying"] = "This section is being deployed. If its website is built again, the map is made again with it.",
        ["elsewhere"] = "Another program is building this course just now. If it builds this section, the map is made again with it.",
        ["otherWindow"] = "This section is being previewed in another window. Make the map again from there.",
        ["clickHint"] = "Click a code to open its page in Obsidian.",
        ["noObsidian"] = "Obsidian is not on this {machine}, so clicking a code opens nothing.",
        ["pageGone"] = "The page for {code} is no longer in the course. Make the map again to bring it up to date.",
        ["pageOutside"] = "The page for {code} is not inside the course folder, so it was not opened.",
        ["makeTheMap"] = "Make the Map",
        ["makeTheMapAgain"] = "Make the Map Again",
        ["makeHelp"] = "Builds this section’s preview again, which makes the map again. You stay on this tab.",
        ["emptyTitle"] = "No Coverage Map Yet",
        ["emptyDescription"] = "The map is made each time this section is previewed or deployed. Make it now to see what the course would cover once every page is published.",
        ["emptyOtherVersion"] = "This section’s map was made by another version of Plantoir. Make it again to see it here.",
        ["emptyNoCurriculum"] = "The last build of this section found no curriculum expectations to map. If you have added them since, make the map again.",
        ["cannotShowTitle"] = "The Map Can’t Be Shown",
        ["cannotShowDescription"] = "Plantoir could not get ready to show the map on this {machine}. Quitting Plantoir and opening it again may be enough.",
        ["cautionLabel"] = "Caution",
    };

    /// <summary>The lines drawn as a caution (<c>coverageTab.tab.cautionLines</c>): each says the map on screen may be out of date.</summary>
    public static readonly IReadOnlySet<string> CautionLines =
        new HashSet<string>(StringComparer.Ordinal) { "olderMap", "olderMapNoTime", "changedSince", "settingsChangedSince", "mayBeOutOfDate" };

    /// <summary>
    /// The sentence for <paramref name="key"/> as a teacher reads it, its
    /// places filled; for <see cref="RefusedReason"/>, <paramref name="reason"/> itself.
    /// </summary>
    public static string Sentence(string key, string when = "", string code = "", string reason = "") =>
        key == RefusedReason ? reason : MachineWord.Fill(ByKey[key]).Replace("{when}", when).Replace("{code}", code);

    /// <summary><c>{when}</c>: the moment on this computer's clock, written as the Problems tab writes one; empty for none.</summary>
    public static string When(DateTime? momentUtc) =>
        momentUtc is { } moment ? moment.ToLocalTime().ToString("d MMM yyyy, h:mm tt", CultureInfo.CurrentCulture) : "";
}

/// <summary>
/// The Coverage tab's trail lines, verbatim from <c>coverageTab.tab.trailWords</c>,
/// after the course and section, which <c>ActivityTrail.Note</c> adds. Counts and
/// states only: never an expectation's words, a page's words or a path, except
/// the place of the page a click opened.
/// </summary>
public static class CoverageTabTrail
{
    /// <summary>Each <c>trailWords</c> key and this app's words.</summary>
    public static IReadOnlyDictionary<string, string> ByKey { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["looked"] = "looked at the Coverage tab: {what}",
        ["oneMap"] = "1 map",
        ["maps"] = "{n} maps",
        ["counts"] = "{maps}, {e} expectations, {u} not yet addressed if every page were published; made {stamp}",
        ["changedSince"] = "; pages have changed since",
        ["notThisBuild"] = "; the latest build did not make it again",
        ["noMapYet"] = "no map made yet",
        ["otherVersion"] = "the map was made by another version of Plantoir",
        ["noCurriculum"] = "the last build found no curriculum to map",
        ["couldNotShow"] = "the Coverage tab showed nothing: Plantoir could not keep the map's page off the internet",
        ["asked"] = "asked to make the coverage map again from the Coverage tab",
        ["madeAgain"] = "the coverage map was made again",
        ["didNotFinish"] = "the coverage map could not be made again: the build ended before it was made",
        ["refused"] = "the coverage map could not be made again: the preview could not start",
        ["leftBeforeItsBuild"] = "the coverage map was not made again: the section was left before its build started",
        ["opened"] = "asked Obsidian to open {place}, curriculum expectation {code}, from the Coverage tab",
        ["didNotOpen"] = "did not open {code} from the Coverage tab: {why}",
        ["whyGone"] = "its page is no longer there",
        ["whyOutside"] = "its page is not inside the course folder",
        ["whyOlder"] = "the map on screen was older than its record",
        ["whyNotListed"] = "the map names no page for it",
        ["whyNoObsidian"] = "Obsidian is not installed",
    };

    /// <summary>The line for one look at the tab (<c>looked at a section's curriculum coverage</c>).</summary>
    public static string LookedText(CoverageTab.Reading reading, CoverageChange changed, bool couldShow)
    {
        if (!couldShow) return ByKey["couldNotShow"];
        string what = reading.Kind switch
        {
            CoverageTab.RecordKind.OtherVersion => ByKey["otherVersion"],
            CoverageTab.RecordKind.NoMaps => ByKey["noCurriculum"],
            CoverageTab.RecordKind.ThisBuild or CoverageTab.RecordKind.AnotherBuild when reading.Record is { } record =>
                CountsText(record, reading.Kind, changed),
            _ => ByKey["noMapYet"],
        };
        return ByKey["looked"].Replace("{what}", what);
    }

    private static string CountsText(CoverageTabRecord record, CoverageTab.RecordKind kind, CoverageChange changed)
    {
        string Number(int count) => count.ToString(CultureInfo.InvariantCulture);
        string maps = record.Maps.Count == 1 ? ByKey["oneMap"] : ByKey["maps"].Replace("{n}", Number(record.Maps.Count));
        string stamp = record.StartedAtUtc is { } started
            ? DateText.Invariant(started.ToLocalTime(), "yyyy-MM-dd HH:mm")
            : "at an unknown time";
        string text = ByKey["counts"]
            .Replace("{maps}", maps)
            .Replace("{e}", Number(record.Maps.Sum(map => map.Expectations)))
            .Replace("{u}", Number(record.Maps.Sum(map => map.NotYetAddressed)))
            .Replace("{stamp}", stamp);
        if (changed == CoverageChange.Pages) text += ByKey["changedSince"];
        if (kind == CoverageTab.RecordKind.AnotherBuild) text += ByKey["notThisBuild"];
        return text;
    }

    /// <summary>The line for a click on a code (<c>page opened in Obsidian</c>).</summary>
    public static string ClickText(CoverageItem.Outcome outcome, string code) => outcome.Result switch
    {
        CoverageItem.Result.Open => ByKey["opened"].Replace("{code}", code).Replace("{place}", outcome.Place),
        CoverageItem.Result.Reload => DidNotOpenText(code, "whyOlder"),
        CoverageItem.Result.NotListed => DidNotOpenText(code, "whyNotListed"),
        CoverageItem.Result.Gone => DidNotOpenText(code, "whyGone"),
        _ => DidNotOpenText(code, "whyOutside"),
    };

    /// <summary>The line for a click that opened nothing; <paramref name="whyKey"/> is one of the <c>why…</c> keys.</summary>
    public static string DidNotOpenText(string code, string whyKey) =>
        ByKey["didNotOpen"].Replace("{code}", code).Replace("{why}", ByKey[whyKey]);
}
