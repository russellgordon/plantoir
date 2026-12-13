using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// #1079 (the mac's #912 pm-8, Russell's round 1 of 2026-12-12: "Saving a copy"): while the
/// links checklist saves its safety copy after Publish, a small spinning wheel beside Publish
/// speaks <c>linksChecklist.wording.wheel</c> to a screen reader, read through
/// <c>LinksChecklistWording.Wheel</c>; Publish and Not Now are greyed and the sheet cannot be
/// closed until the press answers. A source read of the dialog; the UI class
/// <c>LinksChecklistSavingACopyUiTests</c> drives it.
/// </summary>
public sealed class LinksChecklistWheelTests
{
    // MARK: - Stored properties

    private const string DialogFile = "Plantoir/Views/LinksChecklistDialog.cs";

    // MARK: - Computed properties

    private static string Dialog =>
        UndoWriterScanTests.WithoutComments(File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", DialogFile)), DialogFile);

    private static string WheelWords =>
        ContractLoader.LoadJson("shared-rules.json")!["linksChecklist"]!["wording"]!["wheel"]!.ToString();

    // MARK: - Functions

    /// <summary>The wheel is a real ProgressRing, named from the contract by its member, with its own AutomationId.</summary>
    [Fact]
    public void TheWheelBesidePublishIsNamedFromTheContract()
    {
        string code = Dialog;
        Assert.Contains("new ProgressRing", code, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetName(_wheel, LinksChecklistWording.Wheel)", code, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetAutomationId(_wheel, SavingACopyAutomationId)", code, StringComparison.Ordinal);
        Assert.Contains("SavingACopyAutomationId = \"linksChecklistSavingACopy\"", code, StringComparison.Ordinal);
    }

    /// <summary>The words are written once, in <c>LinksChecklistWording.cs</c>; no other Windows file spells them.</summary>
    [Fact]
    public void TheWheelsWordsAreWrittenOnlyInTheWordingFile()
    {
        string quoted = "\"" + WheelWords + "\"";
        string root = Path.Combine(ContractLoader.RepositoryRoot, "windows-app");
        var spelledIn = new List<string>();
        foreach (string project in new[] { "Plantoir", "Plantoir.Core" })
        {
            foreach (string file in Directory.EnumerateFiles(Path.Combine(root, project), "*.cs", SearchOption.AllDirectories))
            {
                string relative = Path.GetRelativePath(root, file).Replace('\\', '/');
                if (relative.Contains("/bin/", StringComparison.Ordinal) || relative.Contains("/obj/", StringComparison.Ordinal)) continue;
                if (File.ReadAllText(file).Contains(quoted, StringComparison.Ordinal)) spelledIn.Add(relative);
            }
        }
        Assert.Equal(new[] { "Plantoir.Core/Assist/LinksChecklistWording.cs" }, spelledIn);
    }

    /// <summary>
    /// Publish keeps the sheet up (its click is cancelled and the sheet hidden once the press
    /// answers); while it saves, the wheel turns, Publish and Not Now are greyed, the ticks are
    /// held, and a close (Escape) is refused.
    /// </summary>
    [Fact]
    public void WhileTheCopyIsSavedPublishAndNotNowAreGreyedAndTheSheetStaysUp()
    {
        string code = Dialog;
        int show = code.IndexOf("private void ShowSavingACopy(bool saving)", StringComparison.Ordinal);
        Assert.True(show >= 0, "the dialog has no ShowSavingACopy(bool saving)");
        int end = code.IndexOf("\n    }", show, StringComparison.Ordinal);
        string body = code.Substring(show, end - show);
        Assert.Contains("_wheel.IsActive = saving", body, StringComparison.Ordinal);
        Assert.Contains("DialogButtons.EnablePrimary(_dialog, !saving && ", body, StringComparison.Ordinal);
        Assert.Contains("\"CloseButton\"", body, StringComparison.Ordinal);
        Assert.Contains("IsEnabled = !saving", body, StringComparison.Ordinal);
        Assert.Contains("args.Cancel = true", code, StringComparison.Ordinal);
        Assert.Contains("_dialog.Closing += ", code, StringComparison.Ordinal);
        Assert.Contains("if (_saving) args.Cancel = true", code, StringComparison.Ordinal);
    }
}
