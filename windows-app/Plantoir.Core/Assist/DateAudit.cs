using System.Text.RegularExpressions;

using Plantoir.Core.Models;

namespace Plantoir.Core.Assist;

/// <summary>
/// Dates that would confuse a student, or that betray a copy-paste nobody
/// finished.
///
/// A class page's date is not decoration: the All Classes listing sorts by it,
/// and every category listing sorts by the date its pages inherited. So a date
/// that is wrong does not look wrong — it looks like a lesson filed in the
/// wrong week, which is much harder to notice and much worse to live with.
/// </summary>
public static class DateAudit
{
    /// <summary>
    /// How far a linked page's date may sit from the class using it before it
    /// is worth mentioning. Generous on purpose: a teacher may deliberately
    /// date material a little ahead of or behind the lesson, and being nagged
    /// about a fortnight would make the real findings invisible.
    /// </summary>
    private const int ToleranceDays = 21;

    /// <summary>
    /// Every problem worth a teacher's attention, in plain words.
    /// </summary>
    /// <param name="classPages">Class pages, in the order they are taught.</param>
    /// <param name="dateOf">A page's date, or null when it has none.</param>
    /// <param name="name">A page path as the teacher should see it.</param>
    public static List<string> Run(
        IReadOnlyList<string> classPages,
        LinkGraph graph,
        Func<string, DateOnly?> dateOf,
        Func<string, string> name,
        ClassPageNaming? naming = null)
    {
        var problems = new List<string>();
        // A class the graph leaves out, not UTF-8, is not one without a date (#1187).
        var inTheGraph = new HashSet<string>(graph.Pages, StringComparer.OrdinalIgnoreCase);
        classPages = classPages.Where(p => inTheGraph.Contains(Path.GetFullPath(p))).ToList();
        var dated = classPages.Where(p => dateOf(p) is not null).ToList();

        // ---- Classes with no date at all ---------------------------------
        foreach (string page in classPages)
            if (dateOf(page) is null)
                problems.Add($"“{Title(page)}” has no date, so it will not sort with the other classes.");

        // ---- Two classes on one day --------------------------------------
        foreach (var sameDay in dated.GroupBy(p => dateOf(p)!.Value).Where(g => g.Count() > 1))
            problems.Add($"{sameDay.Count()} classes share {DateText.Iso(sameDay.Key)}: " +
                         string.Join(", ", sameDay.Select(p => "“" + Title(p) + "”")) + ".");

        // ---- Classes filed out of teaching order -------------------------
        // Only checked when every class names its unit and day, because
        // otherwise the intended order is not something to guess at.
        var numbered = new List<(int Unit, int Day, string Page)>();
        bool allNumbered = true;
        foreach (string page in dated)
        {
            // The course's own word: in a Module course a literal "Unit"
            // pattern misses the first page, `allNumbered` goes false, and the
            // whole check is silently skipped for exactly the courses it was
            // meant to help.
            var parsed = (naming ?? ClassPageNaming.Standard).Parse(Title(page));
            if (parsed is null) { allNumbered = false; break; }
            numbered.Add((parsed.Value.Unit, parsed.Value.Day, page));
        }
        if (allNumbered && numbered.Count > 1)
        {
            var inOrder = numbered.OrderBy(n => n.Unit).ThenBy(n => n.Day).ToList();
            for (int i = 1; i < inOrder.Count; i++)
            {
                DateOnly earlier = dateOf(inOrder[i - 1].Page)!.Value;
                DateOnly later = dateOf(inOrder[i].Page)!.Value;
                if (later < earlier)
                    problems.Add($"“{Title(inOrder[i].Page)}” ({DateText.Iso(later)}) is dated BEFORE " +
                                 $"“{Title(inOrder[i - 1].Page)}” ({DateText.Iso(earlier)}), so the classes " +
                                 "would appear out of order.");
            }
        }

        // ---- Material dated nowhere near any class that uses it ----------
        //
        // The copy-paste case: a page duplicated for a new lesson, edited, and
        // its date left on last term's value. Checked against EVERY class that
        // links to the page, not just the first — a concept genuinely revisited
        // in June is dated for the September lesson that introduced it, and
        // that is correct, not a mistake.
        foreach (string page in graph.Pages)
        {
            if (IsIgnored(page)) continue;
            if (dateOf(page) is not { } pageDate) continue;
            var linkers = graph.SourcesOf(page)
                .Where(s => dateOf(s) is not null && classPages.Contains(s))
                .ToList();
            if (linkers.Count == 0) continue;

            int nearest = int.MaxValue;
            string nearestClass = "";
            foreach (string linker in linkers)
            {
                int gap = Math.Abs(dateOf(linker)!.Value.DayNumber - pageDate.DayNumber);
                if (gap < nearest) { nearest = gap; nearestClass = linker; }
            }
            if (nearest <= ToleranceDays) continue;

            DateOnly classDate = dateOf(nearestClass)!.Value;
            string direction = pageDate < classDate ? "earlier" : "later";
            problems.Add(
                $"“{Title(nearestClass)}” ({DateText.Iso(classDate)}) links to “{Title(page)}”, which is dated " +
                $"{DateText.Iso(pageDate)} — {Gap(nearest)} {direction}, and no class that links to it falls near " +
                "that date. A page copied for a new lesson whose date was never changed looks like this.");
        }

        return problems;
    }

    /// <summary>
    /// Pages left outside the taught range by a rollover, summarised as one
    /// finding rather than one per page.
    ///
    /// These are almost always the pages NO class links to — a unit written
    /// ahead, or last year's material — so nothing anchored them when the
    /// classes moved. One line naming the cause is worth more than fifty lines
    /// naming files, and fifty lines would bury the findings that need
    /// individual attention.
    ///
    /// Index pages and _DUPLICATE ME template pages are skipped: they are
    /// navigation/templates rather than teaching content.
    ///
    /// When the re-date left a class out, that class may link to the page, so
    /// the line speaks of the classes that moved instead (ruling 350.5).
    /// </summary>
    public static List<string> Stragglers(
        IReadOnlyList<string> pages, DateOnly firstClass, DateOnly lastClass,
        Func<string, DateOnly?> dateOf, Func<string, string> name,
        IReadOnlyList<DateOnly> daysOfTheClassesMoved, int classesInAll)
    {
        var left = new List<string>();
        foreach (string page in pages)
        {
            if (IsIgnored(page)) continue;
            if (dateOf(page) is not { } date) continue;
            if (date >= firstClass.AddDays(-ToleranceDays) && date <= lastClass.AddDays(ToleranceDays)) continue;
            left.Add(page);
        }
        if (left.Count == 0) return new List<string>();

        bool onePage = left.Count == 1;
        string them = onePage ? "it" : "them";
        string examples = string.Join(", ", left.Take(3).Select(Title)) + (left.Count > 3 ? ", …" : "");

        string place = $"outside the course ({DateText.Iso(firstClass)} to {DateText.Iso(lastClass)})";
        string reason = $"No class links to {them}, so nothing moved {them} with the lessons.";
        bool someWereLeftOut = daysOfTheClassesMoved.Count < classesInAll;
        if (someWereLeftOut && daysOfTheClassesMoved.Count > 1)
        {
            place = $"outside the days of the classes that moved ({DateText.Iso(daysOfTheClassesMoved.Min())} to {DateText.Iso(daysOfTheClassesMoved.Max())})";
            reason = onePage ? "It did not move with them." : "Those pages did not move with the classes.";
        }
        else if (someWereLeftOut && daysOfTheClassesMoved.Count == 1 && onePage)
        {
            // Several pages with one class moved have no words of their own
            // yet, so they keep the line above.
            place = $"outside the day of the class that moved ({DateText.Iso(daysOfTheClassesMoved[0])})";
            reason = "It did not move with it.";
        }
        return new List<string>
        {
            $"{left.Count} page{(onePage ? " is" : "s are")} still dated {place} — for example {examples}. {reason} " +
            "Run check_section to see them all.",
        };
    }

    /// <summary>
    /// Templates, system pages, and index pages are not teaching content and
    /// must be ignored by date auditing.
    /// </summary>
    public static bool IsIgnored(string path)
    {
        string fileName = Path.GetFileName(path);
        string stem = Path.GetFileNameWithoutExtension(path);
        if (string.Equals(fileName, "index.md", StringComparison.OrdinalIgnoreCase)) return true;
        if (string.Equals(stem, "_DUPLICATE ME", StringComparison.OrdinalIgnoreCase)) return true;
        if (fileName.StartsWith("._", StringComparison.Ordinal)) return true;
        if (fileName.StartsWith("_", StringComparison.Ordinal)) return true;
        return false;
    }

    /// <summary>"7 months", "3 weeks" — the size of the gap, the way a person would say it.</summary>
    private static string Gap(int days)
    {
        if (days >= 60) return $"about {Math.Round(days / 30.4)} months";
        if (days >= 14) return $"about {Math.Round(days / 7.0)} weeks";
        return $"{days} days";
    }

    private static string Title(string path) => Path.GetFileNameWithoutExtension(path);
}
