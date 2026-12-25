using System.Globalization;
using System.IO.Compression;
using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Tests;

/// <summary>
/// #1084 (Round 31), Windows: the report offered after a crash or End task.
/// The words of both dialogs are the contract's (<c>problemReport.wording</c>),
/// one code for the offer and Help's Report a Problem; the offer and the
/// answer are written to the trail; Windows' own record of a crash (the
/// Application log's "Application Error" entry) counts as a crash record; and
/// the report carries the crash records the trail names, cleaned.
/// </summary>
public sealed class ReportOfferTests : IDisposable
{
    private readonly string _logs = Path.Combine(Path.GetTempPath(), "plantoir-tests", "offer-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_logs, recursive: true); } catch (IOException) { }
    }

    private static JsonNode Wording => ContractLoader.LoadJson("shared-rules.json")["problemReportDialog"]!["wording"]!;

    private static EndedByItself.EndedRun ARun => new(4711, new DateTime(2026, 12, 16, 21, 12, 3), new DateTime(2026, 12, 16, 21, 40, 0));

    /// <summary>Every word of both dialogs is the contract's. MUST FAIL if one drifts.</summary>
    [Fact]
    public void TheWordsAreTheContracts()
    {
        Assert.Equal(Wording["helpTitle"]!.ToString(), ReportOffer.HelpTitle);
        Assert.Equal(Wording["quitUnexpectedlyTitle"]!.ToString(), ReportOffer.QuitUnexpectedlyTitle);
        Assert.Equal(Wording["forcedToQuitTitle"]!.ToString(), ReportOffer.ForcedToQuitTitle);
        Assert.Equal(Wording["saveReportButton"]!.ToString(), ReportOffer.SaveReportButton);
        Assert.Equal(Wording["cancelButton"]!.ToString(), ReportOffer.CancelButton);
        Assert.Equal(Wording["notNowButton"]!.ToString(), ReportOffer.NotNowButton);
        Assert.Equal(Wording["savedTitle"]!.ToString(), ReportOffer.SavedTitle);
        Assert.Equal(Wording["doneButton"]!.ToString(), ReportOffer.DoneButton);
        Assert.Equal(Wording["showInFileExplorerButton"]!.ToString(), ReportOffer.ShowInFileExplorerButton);
        Assert.Equal(Wording["savedText"]!.ToString().Replace("{fileName}", "Plantoir Report.zip"), ReportOffer.SavedText("Plantoir Report.zip"));
        // The one Mac word, "what kind of Mac this is", is Windows' own in the shipped Help dialog.
        Assert.Equal(Wording["usualParagraphs"]!.ToString().Replace("what kind of Mac this is", "what kind of Windows this is"), ReportOffer.UsualParagraphs);
    }

    /// <summary>
    /// The two titles both platforms share by ruling 220.16 are the contract's
    /// rows, and the dialogs use them. MUST FAIL if either drifts.
    /// </summary>
    [Fact]
    public void TheTwoSharedTitlesAreTheContracts()
    {
        var says = new Dictionary<string, string>();
        var saysForAClub = new Dictionary<string, string>();
        foreach (JsonNode? row in ContractLoader.LoadJson("shared-rules.json")["problemMessages"]!["messages"]!.AsArray())
        {
            says[row!["id"]!.ToString()] = row["says"]!.ToString();
            if (row["saysForAClub"] is { } club) saysForAClub[row["id"]!.ToString()] = club.ToString();
        }
        Assert.Equal(says["nothingToReportYet"], ReportOffer.NothingToReportYetTitle);
        Assert.Equal(says["reportCouldNotBeSaved"], ReportOffer.CouldNotBeSavedTitle);
        Assert.Equal(says["couldNotRename"], Plantoir.Core.Models.CourseRenamer.CouldNotRenameTitle);
        Assert.Equal(new Dictionary<string, string> { ["couldNotRename"] = Plantoir.Core.Models.CourseRenamer.CouldNotRenameClubTitle }, saysForAClub);
        Assert.Contains("Title = ReportOffer.NothingToReportYetTitle,", File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "MainWindow.xaml.cs")));
        Assert.Contains("ShowError(CourseRenamer.CouldNotRenameTitleFor(course.Code, CourseNameCatalogs.Shared), ex.Message, waitForTheSlot: true)", File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "SidebarPane.xaml.cs")));
    }

    /// <summary>
    /// Ruling 222.13: every code of the contract's club table has its title,
    /// letter for letter. MUST FAIL with a club told "course" (CODING), or a
    /// course told "club" (MTEL-12, whose fourth character is no digit).
    /// </summary>
    [Fact]
    public void AClubThatCouldNotBeRenamedIsCalledAClub()
    {
        JsonArray cases = ContractLoader.LoadJson("course-management.json")["courseCode"]!["clubDetection"]!["cases"]!.AsArray();
        Assert.True(cases.Count > 8);
        foreach (JsonNode? row in cases)
        {
            Assert.Equal(
                row!["expectClub"]!.GetValue<bool>() ? "Could not rename club" : "Could not rename course",
                Plantoir.Core.Models.CourseRenamer.CouldNotRenameTitleFor(row["code"]!.ToString(), Plantoir.Core.Catalogs.CourseNameCatalog.Shared));
        }
    }

    /// <summary>A crash, End task and Help each have their title. MUST FAIL if End task is titled as a crash.</summary>
    [Fact]
    public void EachWayInHasItsTitle()
    {
        Assert.Equal(ReportOffer.QuitUnexpectedlyTitle, ReportOffer.Title(EndedByItself.Ending.QuitUnexpectedly));
        Assert.Equal(ReportOffer.ForcedToQuitTitle, ReportOffer.Title(EndedByItself.Ending.ForcedToQuit));
        Assert.Equal(ReportOffer.HelpTitle, ReportOffer.Title(null));
    }

    /// <summary>The first paragraph is the contract's example for 9:40 PM on December 16. MUST FAIL if the date or time is left out.</summary>
    [Fact]
    public void TheHappenedParagraphIsTheContractsExample()
    {
        string paragraph = ReportOffer.HappenedParagraph(new DateTime(2026, 12, 16, 21, 40, 0));
        Assert.Equal(Wording["happenedExample"]!.ToString(), paragraph);
    }

    /// <summary>
    /// The 1084 review's L3: the month and time are spelled as in every other
    /// English sentence with a date, whatever Windows' own language. MUST
    /// FAIL with the paragraph spelled in the teacher's culture.
    /// </summary>
    [Fact]
    public void TheHappenedParagraphIsEnglishUnderAFrenchWindows()
    {
        CultureInfo before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-CA");
            Assert.Equal(Wording["happenedExample"]!.ToString(), ReportOffer.HappenedParagraph(new DateTime(2026, 12, 16, 21, 40, 0)));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    /// <summary>The offer and the answer are the contract's two lines, under its event. MUST FAIL if the offer is not written.</summary>
    [Fact]
    public void TheOfferAndTheAnswerAreTheContractsLines()
    {
        JsonNode row = TrailRow("report offered after it ended by itself");
        string[] parts = row["line"]!.ToString().Split(" / ");
        Assert.Equal(parts[0], ReportOffer.OfferedLine(ARun));
        Assert.Equal(parts[1], ReportOffer.AnsweredLine(ReportOffer.Saved("Plantoir Report.zip")));
        Assert.Equal("the offered report: Not Now", ReportOffer.AnsweredLine(ReportOffer.NotNow));
        Assert.Equal("report offered after it ended by itself", ActivityTrail.KeyFor(ActivityTrail.Event.ReportOfferedAfterItEndedByItself));
    }

    private static JsonNode TrailRow(string eventName)
    {
        foreach (JsonNode? row in ContractLoader.LoadJson("shared-rules.json")["activityTrail"]!["mustRecord"]!.AsArray())
        {
            if (row?["event"]?.ToString() == eventName) return row;
        }
        throw new InvalidOperationException("no row " + eventName);
    }

    /// <summary>Windows' record names the run by its process id in hex. MUST FAIL if another run's record is taken.</summary>
    [Fact]
    public void WindowsRecordIsMatchedByItsProcessId()
    {
        var values = new List<string> { "Plantoir.exe", "2.0.0.0", "6760a1b2", "ntdll.dll", "10.0.26100.1", "00000000", "c0000005", "0000000000000000", "0x1267", "0x1db4f4", "C:\\Users\\Ann Lee\\AppData\\Local\\Plantoir\\Plantoir.exe", "unknown", "a1b2", "", "" };
        Assert.True(EndedByItself.IsWindowsRecordOf(values, 0x1267));
        Assert.False(EndedByItself.IsWindowsRecordOf(values, 0x1268));
        Assert.False(EndedByItself.IsWindowsRecordOf(new List<string> { "Other.exe" }, 0x1267));
    }

    /// <summary>Windows' record alone makes a crash, and the file holds it with no home folder. MUST FAIL if a crash Plantoir never saw reads as End task.</summary>
    [Fact]
    public void WindowsRecordAloneIsACrash()
    {
        var values = new List<string> { "Plantoir.exe", "2.0.0.0", "6760a1b2", "Microsoft.ui.xaml.dll", "3.1.6.0", "00000000", "c000027b", "00000000002f1a3c", "4711", "0x1db4f4", "C:\\Users\\Ann Lee\\AppData\\Local\\Plantoir\\Plantoir.exe", "C:\\Program Files\\WindowsApps\\Microsoft.ui.xaml.dll", "a1b2", "", "" };
        Assert.True(EndedByItself.IsWindowsRecordOf(values, 4711)); // decimal, as Windows 11 26300 writes it (measured)
        string? record = EndedByItself.CrashRecordContent(null, EndedByItself.WindowsRecordText(values));
        Assert.NotNull(record);
        Assert.Contains("c000027b", record);
        Assert.Contains("Microsoft.ui.xaml.dll", record);
        Assert.Equal(EndedByItself.Ending.QuitUnexpectedly, EndedByItself.Judge(ARun.LastLine, DateTime.MinValue, "crash-4711.txt"));
        Assert.Null(EndedByItself.CrashRecordContent(null, null));
    }

    /// <summary>The report carries each crash record the trail names, cleaned, under "crash reports". MUST FAIL if the record is left out or keeps the account name.</summary>
    [Fact]
    public void TheReportCarriesTheCrashRecordCleaned()
    {
        Directory.CreateDirectory(_logs);
        string ended = DateText.Stamp(ARun.LastLine) + " · " + EndedByItself.EndedLine(ARun, EndedByItself.Ending.QuitUnexpectedly, "crash-4711.txt");
        File.WriteAllText(Path.Combine(_logs, ProblemReportStore.ActivityFileName), ended + "\n");
        File.WriteAllText(Path.Combine(_logs, "crash-4711.txt"), "AppPath: C:\\Users\\Ann Lee\\AppData\\Local\\Plantoir\\Plantoir.exe\nc0000005\n");
        File.WriteAllText(Path.Combine(_logs, "crash-9999.txt"), "not named by the trail\n");
        string zipPath = Path.Combine(_logs, "out", "Plantoir Report.zip");

        Assert.True(new ProblemReportBuilder(new ProblemReportStore(_logs)).BuildZip(zipPath, false, new DateTime(2026, 12, 17, 9, 0, 0)));

        using ZipArchive zip = ZipFile.OpenRead(zipPath);
        ZipArchiveEntry? entry = null;
        bool otherTaken = false;
        foreach (ZipArchiveEntry candidate in zip.Entries)
        {
            if (candidate.FullName.EndsWith("/crash reports/crash-4711.txt", StringComparison.Ordinal)) entry = candidate;
            if (candidate.FullName.Contains("crash-9999", StringComparison.Ordinal)) otherTaken = true;
        }
        Assert.NotNull(entry);
        Assert.False(otherTaken);
        using var reader = new StreamReader(entry!.Open());
        string text = reader.ReadToEnd();
        Assert.Contains("c0000005", text);
        Assert.DoesNotContain("Ann Lee", text);
    }

    /// <summary>The names come from the trail's "app ended by itself" lines only, never a path. MUST FAIL if a named record is missed.</summary>
    [Fact]
    public void CrashRecordNamesComeFromTheTrail()
    {
        string trail = DateText.Stamp(ARun.LastLine) + " · " + EndedByItself.EndedLine(ARun, EndedByItself.Ending.QuitUnexpectedly, "crash-4711.txt") + "\n"
            + DateText.Stamp(ARun.LastLine) + " · " + EndedByItself.EndedLine(ARun, EndedByItself.Ending.ForcedToQuit, null) + "\n";
        Assert.Equal(new[] { "crash-4711.txt" }, EndedByItself.CrashRecordNames(trail));
    }
}
