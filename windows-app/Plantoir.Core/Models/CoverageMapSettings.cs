using System.Text.Json;

namespace Plantoir.Core.Models;

/// <summary>
/// The course's settings that a section's coverage map is made from, as a
/// <c>course_config.json</c> says them (#811, ruling 269.6; the mac's
/// <c>CoverageMapSettings</c>). <c>shared-rules.json</c> →
/// <c>coverageTab.tab.settingsTheMapIsMadeFrom</c> lists them and says how each
/// is compared. Any other setting (a colour, a place to deploy to) is not here,
/// and neither are the lists of what the website copies: a build adds a folder
/// it finds to those after its map has started, so a map just made would read
/// as out of date.
/// </summary>
/// <param name="Marks">The folders ticked under Marks, or null when the course was never asked. An empty list is an answer.</param>
/// <param name="Curriculum">The curriculum folders the course declares, primary first, or null when it declares none.</param>
/// <param name="ClassPages">The folder written down as holding class pages, or null.</param>
/// <param name="TakenOutShared">The folders and files taken out of the website, from the course.</param>
/// <param name="TakenOutPerSection">The same, from its sections.</param>
public sealed record CoverageMapSettings(IReadOnlyList<string>? Marks, IReadOnlyList<string>? Curriculum, string? ClassPages,
                                         IReadOnlyList<string> TakenOutShared, IReadOnlyList<string> TakenOutPerSection)
{
    public static CoverageMapSettings From(CourseConfiguration settings)
    {
        List<string> declared = settings.CurriculumFolders;
        string classFolder = settings.ClassFolder.Trim();
        return new CoverageMapSettings(settings.GradedFolders, declared.Count == 0 ? null : declared, classFolder.Length == 0 ? null : classFolder,
                                       settings.ExcludedItems("shared"), settings.ExcludedItems("per_section"));
    }
}

/// <summary>
/// What a coverage map was made with, as its build wrote it: <c>madeWith</c> in
/// <c>about.json</c> (<c>file-formats.json</c> → <c>coverageTabMap</c>). The
/// settings as they were, and, for a setting that said nothing, the folders the
/// build went by instead, so that a tick taken back is not called a change.
/// </summary>
/// <param name="Settings">What each setting said.</param>
/// <param name="MarksUsed">The folders with a page in them that counted for marks.</param>
/// <param name="CurriculumUsed">The curriculum folders on the map, primary first.</param>
/// <param name="ClassPagesUsed">The folders the class pages were taken from.</param>
public sealed record CoverageMapMadeWith(CoverageMapSettings Settings, IReadOnlyList<string> MarksUsed,
                                         IReadOnlyList<string> CurriculumUsed, IReadOnlyList<string> ClassPagesUsed)
{
    /// <summary><c>madeWith</c> in the map's record, or null when it is not there or is not one.</summary>
    internal static CoverageMapMadeWith? In(JsonElement record)
    {
        if (ObjectIn(record, "madeWith") is not { } madeWith
            || ObjectIn(madeWith, "marks") is not { } marks
            || ObjectIn(madeWith, "curriculum") is not { } curriculum
            || ObjectIn(madeWith, "classPages") is not { } classPages
            || ObjectIn(madeWith, "takenOut") is not { } takenOut) return null;
        var settings = new CoverageMapSettings(
            CoverageTabRecord.NamesIn(marks, "chosen"),
            CoverageTabRecord.NamesIn(curriculum, "chosen"),
            CoverageTabRecord.TextIn(classPages, "chosen"),
            CoverageTabRecord.NamesIn(takenOut, "shared") ?? [],
            CoverageTabRecord.NamesIn(takenOut, "perSection") ?? []);
        return new CoverageMapMadeWith(settings, CoverageTabRecord.NamesIn(marks, "used") ?? [],
                                       CoverageTabRecord.NamesIn(curriculum, "used") ?? [], CoverageTabRecord.NamesIn(classPages, "used") ?? []);
    }

    private static JsonElement? ObjectIn(JsonElement owner, string key) =>
        owner.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.Object ? value : null;

    /// <summary>
    /// Whether a setting the map is made from has changed since the map was
    /// made: the course's settings on the disk now against these, no file's
    /// time asked. Settings that cannot be read say nothing. Off the window's
    /// thread: the read waits for a file another program holds.
    /// </summary>
    public bool HasChanged(string courseFolder)
    {
        CoverageMapSettings now;
        try { now = CoverageMapSettings.From(CourseConfiguration.Load(Path.Combine(courseFolder, "course_config.json"))); }
        catch (Exception) { return false; }
        return IsChangedBy(now);
    }

    /// <summary><c>settingsTheMapIsMadeFrom.howEachIsCompared</c>, setting by setting.</summary>
    internal bool IsChangedBy(CoverageMapSettings now) =>
        MarksAreChangedBy(now.Marks)
        || CurriculumIsChangedBy(now.Curriculum)
        || ClassPagesAreChangedBy(now.ClassPages)
        || !HaveTheSameNames(now.TakenOutShared, Settings.TakenOutShared, StringComparer.Ordinal)
        || !HaveTheSameNames(now.TakenOutPerSection, Settings.TakenOutPerSection, StringComparer.Ordinal);

    private bool MarksAreChangedBy(IReadOnlyList<string>? now)
    {
        if (now is null) return Settings.Marks is not null;
        if (Settings.Marks is { } then) return !HaveTheSameNames(now, then, StringComparer.OrdinalIgnoreCase);
        // Never asked when the map was made: every folder whose name mentions
        // tasks counted. An answer naming those and no other counts the same pages.
        foreach (string name in now)
            if (!name.Contains(GradedFolderRule.HistoricalSubstring, StringComparison.OrdinalIgnoreCase)) return true;
        foreach (string name in MarksUsed)
            if (!now.Contains(name, StringComparer.OrdinalIgnoreCase)) return true;
        return false;
    }

    private bool CurriculumIsChangedBy(IReadOnlyList<string>? now)
    {
        if (now is null) return Settings.Curriculum is not null;
        // In order: the first folder's map has the plain title.
        return !now.SequenceEqual(Settings.Curriculum ?? CurriculumUsed, StringComparer.OrdinalIgnoreCase);
    }

    private bool ClassPagesAreChangedBy(string? now)
    {
        if (now is null) return Settings.ClassPages is not null;
        if (Settings.ClassPages is { } then) return !now.Equals(then, StringComparison.OrdinalIgnoreCase);
        return !ClassPagesUsed.Contains(now, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The same names in both, in any order.</summary>
    private static bool HaveTheSameNames(IReadOnlyList<string> one, IReadOnlyList<string> other, StringComparer comparer) =>
        new HashSet<string>(one, comparer).SetEquals(other);
}
