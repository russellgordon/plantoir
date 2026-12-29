using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// A dialog's title that is a whole sentence ends with its full stop (ruling
/// 211.F4; <c>problemMessages.aTitleThatIsASentence</c>): in the source, and in
/// the contract. The mac's twin is in <c>AlertLookTests</c>.
/// </summary>
public class AlertTitleFullStopTests
{
    private static readonly Regex Verb = new(
        @"(?<!\S)(is|are|was|were|wasn’t|did|didn’t|could|couldn’t|cannot|can’t|has|have|may|will)(?!\S)");

    private static readonly Regex Start = new(
        @"\b\w*[Tt]itle\w*\s*(\([^)]*\))?\s*(=>|=(?!=))|\bShowError\(\s*\$?""|\btitle: \$?""");

    private static readonly Regex Literal = new(@"""((?:[^""\\]|\\.)*)""");

    /// <summary>
    /// A sentence is told by its verb, in small letters: "Could not
    /// restore" and "Cannot Deploy Yet" have none, and are no sentences.
    /// </summary>
    private static bool LacksItsFullStop(string title)
    {
        string text = title.Replace('\'', '’').Trim();
        return Verb.IsMatch(text) && !".?…".Contains(text[^1]);
    }

    /// <summary>The words each title in the source is given; words joined with + are one title.</summary>
    private static List<(int Line, string Words)> Titles(string source)
    {
        string[] lines = source.Replace("\r\n", "\n").Split('\n');
        var found = new List<(int, string)>();
        for (int index = 0; index < lines.Length; index++)
        {
            if (lines[index].TrimStart().StartsWith("//", StringComparison.Ordinal)) continue;
            Match start = Start.Match(lines[index]);
            if (!start.Success) continue;
            string text = lines[index][start.Index..];
            int next = index + 1;
            while (next < lines.Length && next < index + 4 && !text.Contains('"')) text += lines[next++];
            while (next < lines.Length && GoesOn(text, lines[next])) text += lines[next++];
            string joined = Regex.Replace(text, @"""\s*\+\s*\$?""", "");
            foreach (Match literal in Literal.Matches(joined)) found.Add((index + 1, literal.Groups[1].Value));
        }
        return found;
    }

    private static bool GoesOn(string text, string line)
    {
        string start = line.TrimStart();
        return text.TrimEnd().EndsWith('+') || start.StartsWith("+ ", StringComparison.Ordinal)
            || start.StartsWith("? ", StringComparison.Ordinal) || start.StartsWith(": ", StringComparison.Ordinal);
    }

    /// <summary>No dialog's title in the app is a sentence without its full stop.</summary>
    [Fact]
    public void NoTitleInTheSourceIsASentenceWithoutItsFullStop()
    {
        // No dialog's titles: a banner, a setting's name, a line of the activity record, and the
        // assistant's card after fifteen plans, whose words are ruled (286.1).
        var notADialogs = new HashSet<string>(StringComparer.Ordinal)
        {
            "Your scheduled deploy did not go out",
            "How late a scheduled deploy may still run",
            "the build put quotes around the title of the front page ({Page}) so it could be read",
            "There is a setting for this",
        };
        int read = 0;
        var found = new List<string>();
        foreach (string project in new[] { "Plantoir", "Plantoir.Core" })
        {
            string folder = Path.Combine(ContractLoader.RepositoryRoot, "windows-app", project);
            foreach (string file in Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories))
            {
                string relative = Path.GetRelativePath(folder, file).Replace('\\', '/');
                if (relative.StartsWith("obj/", StringComparison.Ordinal) || relative.StartsWith("bin/", StringComparison.Ordinal)) continue;
                foreach (var (line, words) in Titles(File.ReadAllText(file)))
                {
                    read++;
                    if (LacksItsFullStop(words) && !notADialogs.Contains(words)) found.Add($"{relative}:{line}: {words}");
                }
            }
        }
        Assert.True(read > 200, $"the scan read only {read} titles");
        Assert.Empty(found);
    }

    /// <summary>The titles Windows alone shows, and the two after a rename, are the contract's, each with its full stop.</summary>
    [Fact]
    public void TheTitlesAreTheContracts()
    {
        JsonNode table = ContractLoader.LoadJson("shared-rules.json")["problemMessages"]!;
        var here = new Dictionary<string, string>
        {
            ["sectionNotDeployed"] = AlertTitles.SectionNotDeployed,
            ["sectionNotDeployedYet"] = AlertTitles.SectionNotDeployedYet,
            ["backedUp"] = AlertTitles.BackedUp("{course}"),
            ["courseBusyNow"] = AlertTitles.CourseBusyNow("{course}"),
            ["backupKept"] = AlertTitles.BackupKept,
            ["backupsKept"] = AlertTitles.BackupsKept,
            ["notScheduled"] = AlertTitles.NotScheduled,
            ["notCancelled"] = AlertTitles.NotCancelled,
            ["schoolYearNotChanged"] = AlertTitles.SchoolYearNotChanged,
            ["noCopyMade"] = AlertTitles.NoCopyMade,
            ["turnedOff"] = CourseRenamer.ScheduledDeploysTurnedOffTitle,
            ["mayStillRun"] = CourseRenamer.ScheduledDeployMayStillRunTitle,
        };
        var there = new Dictionary<string, string>();
        foreach (string group in new[] { "titlesOnWindowsAlone", "afterRenamingACourse" })
        {
            foreach (var (key, words) in table[group]!.AsObject())
            {
                if (key != "note") there[key] = words!.ToString();
            }
        }
        Assert.Equal(there.OrderBy(row => row.Key, StringComparer.Ordinal), here.OrderBy(row => row.Key, StringComparer.Ordinal));
        foreach (string words in there.Values) Assert.EndsWith(".", words);
        Assert.EndsWith(".", ReportOffer.CouldNotBeSavedTitle);
    }

    /// <summary>The scan itself: a title in each of its places, and one that is no sentence.</summary>
    [Fact]
    public void TheScanFindsASentenceWithoutItsFullStop()
    {
        const string source = "Title = \"The report could not be saved\",\n" +
                              "await ShowError(\"This backup is kept\", why);\n" +
                              "public static string OpenTitle(string course) =>\n    $\"{course} is open\";\n" +
                              "await ShowError(\"Could not restore\", why);\n" +
                              "public const string DoneTitle = \"Your report is saved.\";\n";
        var found = Titles(source).Where(title => LacksItsFullStop(title.Words)).Select(title => title.Words).ToList();
        Assert.Equal(new[] { "The report could not be saved", "This backup is kept", "{course} is open" }, found);
    }
}
