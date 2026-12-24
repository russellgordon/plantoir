using System.IO.Compression;
using Plantoir.Core.Scripting;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// #781 item 5: a problem report carries the newest installer log, under 30
/// days old, with no name in it and its files counted. The lines are Inno
/// Setup 6.7.3's own.
/// </summary>
public sealed class InstallerLogForReportTests
{
    private const string Stamp = "2026-12-24 08:15:30.123   ";
    private static readonly DateTime Now = new(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc);

    private static string Log(params string[] texts) => string.Concat(texts.Select(text => Stamp + text + "\r\n"));

    private static string[] UsualFile(string name) => new[]
    {
        "-- File entry --", $@"Dest filename: C:\Users\Pat Lee\AppData\Local\Programs\Plantoir\{name}",
        "Time stamp of our file: 2026-12-20 10:00:00.000", "Installing the file.", "Successfully installed the file.",
    };

    private static string[] LinesOf(string text) => text.TrimEnd('\n').Split('\n').Select(line => line.StartsWith(Stamp, StringComparison.Ordinal) ? line[Stamp.Length..] : line).ToArray();

    // MARK: - Files counted

    [Fact]
    public void FilesThatWentAsUsualAreCountedAndTheRestIsKept()
    {
        string log = Log(new[] { "Running work: nothing under C:\\app is running; going ahead", "Starting the installation process." }
            .Concat(UsualFile("a.dll")).Concat(UsualFile("b.dll")).Concat(UsualFile("c.dll"))
            .Append("-- Icon entry --").Append("Installation process succeeded.").ToArray());
        Assert.Equal(new[]
        {
            "Running work: nothing under C:\\app is running; going ahead", "Starting the installation process.",
            "-- File entry -- (3)", "-- Icon entry --", "Installation process succeeded.",
        }, LinesOf(InstallerLogForReport.Collapsing(log)));
    }

    [Fact]
    public void AFileThatDidNotGoAsUsualKeepsEveryLine()
    {
        string[] held =
        {
            "-- File entry --", @"Dest filename: C:\app\Plantoir.exe", "Dest file exists.", "Installing the file.",
            "The existing file appears to be in use (32). Retrying.", "Successfully installed the file.",
        };
        string log = Log(UsualFile("a.dll").Concat(UsualFile("b.dll")).Concat(held).Concat(UsualFile("c.dll")).Concat(UsualFile("d.dll")).ToArray());
        Assert.Equal(new[] { "-- File entry -- (2)" }.Concat(held).Append("-- File entry -- (2)"), LinesOf(InstallerLogForReport.Collapsing(log)));
    }

    [Fact]
    public void DeletionsAreCountedAndTheOneThatFailedIsNamed()
    {
        string log = Log(@"Deleting file: C:\app\1", @"Deleting file: C:\app\2", @"Deleting directory: C:\app\d", @"Deleting file: C:\app\3",
                         "Failed to delete the file; it may be in use (5).", "Rolling back changes.");
        Assert.Equal(new[]
        {
            "Deleting file: (2)", @"Deleting directory: C:\app\d", @"Deleting file: C:\app\3",
            "Failed to delete the file; it may be in use (5).", "Rolling back changes.",
        }, LinesOf(InstallerLogForReport.Collapsing(log)));
    }

    // MARK: - Which log

    [Fact]
    public void OnlyTheNewestLogUnderThirtyDaysOldIsCarried()
    {
        string folder = NewFolder();
        try
        {
            Assert.Null(InstallerLogForReport.Newest(folder, Now));
            Assert.Null(InstallerLogForReport.Newest(Path.Combine(folder, "not there"), Now));
            Write(folder, "installer-20261101-000000.log", "older", Now.AddDays(-40));
            Assert.Null(InstallerLogForReport.Newest(folder, Now));
            Write(folder, "installer-20261220-000000.log", "newer", Now.AddDays(-4));
            Write(folder, "something-else.log", "not one", Now.AddDays(-1));
            Assert.Equal("installer-20261220-000000.log", InstallerLogForReport.Newest(folder, Now)?.Name);
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    // MARK: - In the report

    [Fact]
    public void TheReportCarriesTheLogWithoutANameAndSaysSo()
    {
        string folder = NewFolder();
        try
        {
            File.WriteAllText(Path.Combine(folder, "activity.txt"), "2026-12-24 08:00:00 · task started\n");
            Write(folder, "installer-20261224-081530.log", Log(@"Setup command line: /VERYSILENT ""/RETURNTO=C:\Users\Pat Lee\AppData\Local\Programs\Plantoir\Plantoir.exe"""), Now.AddHours(-4));
            var (about, log) = Report(folder, "installer-20261224-081530.log");
            Assert.Contains("\n  · What the installer did the last time Plantoir was updated\n", about);
            Assert.NotNull(log);
            Assert.Contains("/VERYSILENT", log);
            Assert.DoesNotContain("Pat", log);
            Assert.DoesNotContain("Lee", log);
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    [Fact]
    public void AReportWithNoRecentLogDoesNotSpeakOfOne()
    {
        string folder = NewFolder();
        try
        {
            File.WriteAllText(Path.Combine(folder, "activity.txt"), "2026-12-24 08:00:00 · task started\n");
            Write(folder, "installer-20261101-000000.log", Log("old"), Now.AddDays(-30));
            var (about, log) = Report(folder, "installer-20261101-000000.log");
            Assert.DoesNotContain(ProblemReportBuilder.InstallerLogLine, about);
            Assert.Null(log);
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    private static (string About, string? Log) Report(string folder, string logName)
    {
        string zipPath = Path.Combine(folder, "report.zip");
        Assert.True(new ProblemReportBuilder(new ProblemReportStore(folder)).BuildZip(zipPath, false, Now.ToLocalTime()));
        using var zip = ZipFile.OpenRead(zipPath);
        string? TextOf(string name)
        {
            var entry = zip.Entries.SingleOrDefault(candidate => candidate.Name == name);
            if (entry is null) return null;
            using var reader = new StreamReader(entry.Open());
            return reader.ReadToEnd();
        }
        return (TextOf(ProblemReportBuilder.AboutFileName)!, TextOf(logName));
    }

    private static string NewFolder()
    {
        string folder = Path.Combine(Path.GetTempPath(), "plantoir-781-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(folder);
        return folder;
    }

    private static void Write(string folder, string name, string text, DateTime utc)
    {
        string path = Path.Combine(folder, name);
        File.WriteAllText(path, text);
        File.SetLastWriteTimeUtc(path, utc);
    }
}
