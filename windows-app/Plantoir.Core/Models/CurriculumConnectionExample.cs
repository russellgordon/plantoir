namespace Plantoir.Core.Models;

/// <summary>
/// What the two pictures in Course Settings' Curriculum connections show
/// (#1070, rulings 92 and 234.2; <c>shared-rules.json</c> →
/// <c>curriculumRules.connectionForms.courseSettings</c>, <c>preview</c> and
/// <c>fixedSet</c>; the mac's <c>CurriculumConnectionExample</c>): the first
/// three of the course's own expectations, in the order and the words the
/// site's coverage map gives them, or three plain ones for a course with none.
/// </summary>
public static class CurriculumConnectionExample
{
    // ---- Types -----------------------------------------------------------------------

    /// <summary>One expectation in a picture.</summary>
    public sealed record Expectation(string Code, string Text);

    /// <summary>
    /// Where a code stands on the coverage map (<c>curriculumRules.coverageMapOrder</c>):
    /// letters first, then skills (<c>1.A</c>), then learning objectives
    /// (<c>CRD-1.A</c>), and by number inside each.
    /// </summary>
    private sealed record PlaceOnTheMap(int Kind, string Column, int Number, int NumberAfterTheDot, string LetterAfterTheDot);

    // ---- Stored properties -----------------------------------------------------------

    private const int MostShown = 3;

    /// <summary>Ruling 234.2, word for word (<c>courseSettings.fixedSet</c>).</summary>
    public static readonly IReadOnlyList<Expectation> FixedSet = Array.AsReadOnly(new[]
    {
        new Expectation("A1.1", "explain how a key idea in the course is used outside school"),
        new Expectation("A1.2", "ask questions, and plan ways to answer them"),
        new Expectation("B1.1", "share findings clearly, in words and in pictures"),
    });

    // ---- Functions -------------------------------------------------------------------

    /// <summary>What the pictures of <paramref name="course"/> show. Call it on the thread the course belongs to; the disk is read off it.</summary>
    public static Task<IReadOnlyList<Expectation>> ShownAsync(Course course)
    {
        string courseFolder = course.DirectoryPath;
        List<string> declared = course.Configuration.CurriculumFolders.ToList();
        List<string> sharedFolders = course.Configuration.SharedFolders.ToList();
        return Task.Run(() => Shown(courseFolder, declared, sharedFolders));
    }

    /// <summary>The first expectations of the course's coverage maps, the primary map's first. A page that cannot be read is passed over.</summary>
    internal static IReadOnlyList<Expectation> Shown(string courseFolder, IReadOnlyList<string> declared, IReadOnlyList<string> sharedFolders)
    {
        var (withPages, withLetterFirstPages) = CurriculumFolderRule.FoldersWithPages(courseFolder, sharedFolders);
        var shown = new List<Expectation>();
        foreach (string folder in CurriculumFolderRule.Resolve(declared, sharedFolders, withPages, withLetterFirstPages).Mapped)
        {
            Dictionary<string, string> pages = ExpectationPages(Path.Combine(courseFolder, folder));
            foreach (string code in InMapOrder(pages.Keys))
            {
                if (shown.Count == MostShown) return shown;
                try { shown.Add(new Expectation(code, CurriculumRules.ExpectationWording(File.ReadAllText(pages[code])))); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            }
        }
        return shown.Count > 0 ? shown : FixedSet;
    }

    /// <summary>
    /// Every expectation page of a curriculum folder, by its code. Of two pages
    /// with one code the map keeps the one in the fewest folders, then the first
    /// by path, and so does this.
    /// </summary>
    private static Dictionary<string, string> ExpectationPages(string folder)
    {
        var pages = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        List<string> found;
        try { found = Directory.EnumerateFiles(folder, "*.md", SearchOption.AllDirectories).ToList(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return pages; }
        foreach (string page in found.OrderBy(PlacesDown).ThenBy(page => page, StringComparer.Ordinal))
        {
            string code = Path.GetFileNameWithoutExtension(page);
            bool isHidden = Path.GetRelativePath(folder, page).Split(Path.DirectorySeparatorChar).Any(part => part.StartsWith('.'));
            if (!isHidden && CurriculumRules.IsExpectationCode(code)) pages.TryAdd(code, page);
        }
        return pages;
    }

    private static int PlacesDown(string path) => path.Split(Path.DirectorySeparatorChar).Length;

    /// <summary>The codes as the coverage map lays them out, column by column.</summary>
    internal static List<string> InMapOrder(IEnumerable<string> codes) => codes
        .Select(code => (Code: code, Place: PlaceOf(code.Trim())))
        .OrderBy(one => one.Place.Kind)
        .ThenBy(one => one.Place.Column, StringComparer.Ordinal)
        .ThenBy(one => one.Place.Number)
        .ThenBy(one => one.Place.NumberAfterTheDot)
        .ThenBy(one => one.Place.LetterAfterTheDot, StringComparer.Ordinal)
        .Select(one => one.Code)
        .ToList();

    /// <summary><c>code_sort_key</c> of <c>scripts/build_site.py</c>, for a code <see cref="CurriculumRules.IsExpectationCode"/> accepts.</summary>
    private static PlaceOnTheMap PlaceOf(string code)
    {
        if (CurriculumRules.IsLetterFirstCode(code))
        {
            string[] numbers = code[1..].Split('.');
            return new PlaceOnTheMap(0, code[..1].ToUpperInvariant(), NumberIn(numbers[0]), NumberIn(numbers[1]), "");
        }
        int hyphen = code.IndexOf('-');
        string[] parts = code[(hyphen + 1)..].Split('.');
        return hyphen < 0
            ? new PlaceOnTheMap(1, "", NumberIn(parts[0]), 0, parts[1].ToUpperInvariant())
            : new PlaceOnTheMap(2, code[..hyphen], NumberIn(parts[0]), 0, parts[1].ToUpperInvariant());
    }

    private static int NumberIn(string digits) =>
        int.TryParse(digits, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int number) ? number : int.MaxValue;
}
