using Plantoir.Core.Scripting;

namespace Plantoir.Tests;

/// <summary>
/// A problem report that cannot be saved is answered, never thrown: Help >
/// Report a Problem says so, and nothing half-made is left at the place chosen
/// (#1172's review, M1).
/// </summary>
public sealed class ProblemReportSaveTests : IDisposable
{
    private readonly string _root = RunOwnedTempFolders.Create("plantoir-report-save-");

    private string Logs => Path.Combine(_root, "logs");
    private string RunFile => Path.Combine(Logs, "runs", "2026-08-16-15-00-00-deploy.txt");
    private string Chosen => Path.Combine(_root, "desktop", "report.zip");

    public ProblemReportSaveTests()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(RunFile)!);
        Directory.CreateDirectory(Path.GetDirectoryName(Chosen)!);
        File.WriteAllText(RunFile, "deploy output");
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private ProblemReportBuilder.SaveEnding Save() =>
        new ProblemReportBuilder(new ProblemReportStore(Logs)).SaveAt(Chosen, includingAssistantPrompts: false);

    private string[] OnTheDesktop() => Directory.GetFileSystemEntries(Path.GetDirectoryName(Chosen)!);

    [Fact]
    public void AReportIsSavedOverTheEmptyFileTheSavePanelMade()
    {
        File.WriteAllBytes(Chosen, Array.Empty<byte>());
        Assert.Equal(ProblemReportBuilder.SaveEnding.Saved, Save());
        Assert.Equal(new[] { Chosen }, OnTheDesktop());
        Assert.True(new FileInfo(Chosen).Length > 0);
    }

    [Fact]
    public void AFileInUseIsNotWrittenOverAndStaysAsItWas()
    {
        File.WriteAllText(Chosen, "an earlier report");
        using (new FileStream(Chosen, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.Equal(ProblemReportBuilder.SaveEnding.CouldNotBeSaved, Save());
        }
        Assert.Equal(new[] { Chosen }, OnTheDesktop());
        Assert.Equal("an earlier report", File.ReadAllText(Chosen));
    }

    /// <summary>Stopped with the report half written: a task's file is held by another program.</summary>
    [Fact]
    public void OneThatStopsPartWayLeavesNothingBehind()
    {
        File.WriteAllBytes(Chosen, Array.Empty<byte>());
        using (new FileStream(RunFile, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.Equal(ProblemReportBuilder.SaveEnding.CouldNotBeSaved, Save());
        }
        Assert.Empty(OnTheDesktop());
    }

    [Fact]
    public void WithNothingToReportNoEmptyFileIsLeft()
    {
        File.Delete(RunFile);
        File.WriteAllBytes(Chosen, Array.Empty<byte>());
        Assert.Equal(ProblemReportBuilder.SaveEnding.NothingToReport, Save());
        Assert.Empty(OnTheDesktop());
    }

    /// <summary>The window asks the one save that answers, and gives each ending its own alert.</summary>
    [Fact]
    public void TheWindowShowsTheAlertForASaveThatFailed()
    {
        string source = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "MainWindow.xaml.cs"));
        Assert.DoesNotContain(".BuildZip(", source);
        Assert.Matches(@"SaveEnding\.CouldNotBeSaved\)\s+\{\s+if \(offer is not null\) ReportOffer\.NoteAnswered\(ReportOffer\.CouldNotBeSaved\);\s+" +
                       @"await ShowOnceTheOtherDialogHasGone\(\(\) => DialogHelp\.With\(new ContentDialog\s+\{\s+Title = ReportOffer\.CouldNotBeSavedTitle,", source);
        Assert.Matches(@"SaveEnding\.NothingToReport\)\s+\{\s+if \(offer is not null\) ReportOffer\.NoteAnswered\(ReportOffer\.NothingToReport\);\s+" +
                       @"await SayThereIsNothingToReport\(\);", source);
    }
}
