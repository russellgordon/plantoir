using System.Text.RegularExpressions;

namespace Plantoir.Core.Models;

/// <summary>What one reading of the pages looks for: a tip's feature, in a working folder, on pages changed since counting began.</summary>
public sealed record PagesToRead(string TipId, string WorkingFolder, DateTime CountingBeganAtUtc);

/// <summary>
/// Whether a tip about something written on a page has been used, read from
/// the pages (#1194; <c>contracts/shared-rules.json</c> →
/// <c>tips.subjectTips.usedInPages</c>). It counts whoever typed it, but not on
/// a page that is as Plantoir wrote it.
/// </summary>
public static class PageUses
{
    // ---- Stored properties -----------------------------------------------------------

    /// <summary>
    /// What a page holds, by the tip about it (<c>holds</c>), given the page as
    /// <see cref="PagesAsTheyCame.TextOf"/> reads it. A tip that waits for its
    /// feature has no reader: the piece that finishes the feature adds one.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, Func<string, bool>> Readers = new Dictionary<string, Func<string, bool>>
    {
        ["printAPageAsAHandout"] = page => PagesAsTheyCame.IsOn("printable", page),
        ["showAStatisticalPlot"] = page => HoldsABlock(page, "plot"),
        ["addAGeoGebraSketch"] = page => HoldsABlock(page, "geogebra"),
        ["writeChemicalFormulas"] = HoldsAChemicalFormula,
        ["addAScienceSimulation"] = page => HoldsABlock(page, "phet"),
        ["letStudentsRunAProgram"] = page => PagesAsTheyCame.IsOn("codeRunner", page) && CodeRunnerBlocks.AreOn(page),
        ["showA3DModel"] = page => HoldsABlock(page, "3d") || ModelEmbeds.AreOn(page),
        ["letStudentsChangeACircuit"] = page => HoldsABlock(page, "circuit"),
        ["writeMusicStudentsCanHear"] = page => HoldsABlock(page, "abc") || HoldsABlock(page, "music-abc"),
        ["putAVideoOnAPage"] = VideoAddresses.AreOn,
        ["drawATimeline"] = HoldsATimeline,
    };

    private static readonly Regex ChemicalFormula = new(@"\\ce\{", RegexOptions.CultureInvariant);

    private static readonly Regex Timeline = new(@"^[ \t]*timeline(?:[ \t]|$)", RegexOptions.CultureInvariant);

    // ---- What a page holds -----------------------------------------------------------

    /// <summary>The tips whose use is read from the pages.</summary>
    public static IEnumerable<string> TipsReadFromPages => Readers.Keys;

    /// <summary>Whether the use of this tip's feature is read from the pages.</summary>
    public static bool IsReadFromPages(string tipId) => Readers.ContainsKey(tipId);

    /// <summary>Whether a page's bytes hold what the tip is about. One that is not UTF-8 holds nothing.</summary>
    public static bool Holds(string tipId, byte[] page) =>
        PagesAsTheyCame.TextOf(page) is { } text && Readers.TryGetValue(tipId, out var holdsIt) && holdsIt(text);

    private static bool HoldsABlock(string page, string language) =>
        FigureFenceScan.Blocks(page).Any(block => !block.Nested && block.Lang == language);

    private static bool HoldsAChemicalFormula(string page) =>
        page.Contains("\\ce{", StringComparison.Ordinal) && MarkdownCode.MatchesOutside(ChemicalFormula, page).Count > 0;

    private static bool HoldsATimeline(string page) =>
        page.Contains("timeline", StringComparison.Ordinal)
        && FigureFenceScan.Blocks(page).Any(block => !block.Nested && block.Lang == "mermaid" && IsATimeline(block.Lines));

    /// <summary>Whether a diagram's first line says it is a timeline, past blank lines, its own settings and its comments.</summary>
    private static bool IsATimeline(IReadOnlyList<string> diagram)
    {
        bool isInSettings = false, metAnything = false;
        foreach (string line in diagram)
        {
            string bare = line.Trim();
            if (bare == "---" && (isInSettings || !metAnything))
            {
                isInSettings = !isInSettings;
                metAnything = true;
                continue;
            }
            if (isInSettings || bare.Length == 0 || bare.StartsWith("%%", StringComparison.Ordinal)) continue;
            return Timeline.IsMatch(line);
        }
        return false;
    }

    // ---- Which pages count -----------------------------------------------------------

    /// <summary>
    /// Whether a page that counts holds what the tip is about (<c>countsCases</c>):
    /// a page of any course in the working folder but one kept for reference,
    /// changed since counting began, and not as it came. Never on the thread
    /// that draws, and never the reason a page is brought down from the cloud.
    /// </summary>
    public static bool IsUsed(PagesToRead reading)
    {
        foreach (Course course in Workspace.DiscoverCourses(reading.WorkingFolder))
        {
            if (ReferenceCourse.IsKeptForReference(course)) continue;
            IReadOnlySet<string>? asTheyCame = null;
            foreach (string path in PagePaths.MarkdownPages(course.DirectoryPath))
            {
                if (ReadIfChanged(path, reading.CountingBeganAtUtc) is not { } page || !Holds(reading.TipId, page)) continue;
                asTheyCame ??= PagesAsTheyCame.DigestsIn(ReadIfHere(PagesAsTheyCame.RecordPath(course.DirectoryPath)));
                if (!PagesAsTheyCame.IsAsItCame(page, asTheyCame)) return true;
            }
        }
        return false;
    }

    /// <summary>A page's bytes when its file was changed after <paramref name="sinceUtc"/>; null otherwise, and when it cannot be read.</summary>
    private static byte[]? ReadIfChanged(string path, DateTime sinceUtc)
    {
        try { return File.GetLastWriteTimeUtc(path) > sinceUtc ? ReadIfHere(path) : null; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>
    /// A file's bytes when it is on this computer and can be read, else null:
    /// one kept online only is never opened, which would bring it down. Whoever
    /// else has it open may go on writing.
    /// </summary>
    internal static byte[]? ReadIfHere(string path)
    {
        try
        {
            if (OneDriveFile.IsOnlineOnly(File.GetAttributes(path))) return null;
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var bytes = new MemoryStream();
            file.CopyTo(bytes);
            return bytes.ToArray();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
    }
}
