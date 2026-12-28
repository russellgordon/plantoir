using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// #873-9d3 (Russell's ruling 6, the mac's <c>SectionDetailView</c>
/// <c>previewButtonIsEnabled</c> 405 to 411 and <c>deployIsAvailable</c> 578
/// to 589, both reading <c>WorkspaceModel.isBeingCopied</c> 2446): while this
/// Plantoir saves a copy of a course (9d1's one mark, <c>SidebarPane.IsZipping</c>),
/// that course's Preview and Deploy are greyed, a running preview stays live
/// as Stop Preview, the tooltips are unchanged (ruling 7), and every way in
/// answers as the mac's does before anything is stopped. The views are not in
/// the test project, so their order is pinned from the source, as
/// <c>FolderRenameRefusalTests</c> does.
/// </summary>
public sealed class CopyGreysPreviewAndDeployTests
{
    // MARK: - Computed properties

    private const string ViewFile = "Plantoir/Views/SectionDetailView.xaml.cs";

    private static string ViewText =>
        File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", ViewFile));

    // MARK: - Functions

    // 1. The two looks.

    [Fact]
    public void CopyingGreysPreviewAndDeployWithTheOrdinaryTips()
    {
        var preview = SectionButtons.Preview(running: false, busy: false, building: false, notReady: null, renamingAFolder: false, copying: true, courseCode: "ICS3U");
        Assert.False(preview.Enabled);
        Assert.Equal(SectionButtons.PreviewOrdinaryHelp, preview.Tip);
        Assert.Equal("", preview.HelpText);

        var deploy = SectionButtons.Deploy(deployUnderWay: false, heldElsewhere: DeployHold.Nothing, notReady: null, renamingAFolder: false, copying: true, courseCode: "ICS3U");
        Assert.False(deploy.Enabled);
        Assert.Equal(SectionButtons.DeployOrdinaryHelp, deploy.Tip);
        Assert.Equal("", deploy.HelpText);
    }

    [Fact]
    public void ARunningPreviewStaysLiveAsStopPreviewWhileCopying()
    {
        var running = SectionButtons.Preview(running: true, busy: false, building: false, notReady: null, renamingAFolder: false, copying: true, courseCode: "ICS3U");
        Assert.True(running.Enabled);
        Assert.Equal(SectionButtons.StopPreviewHelp, running.Tip);
        Assert.Equal("", running.HelpText);
    }

    [Fact]
    public void NotCopyingChangesNothing()
    {
        var preview = SectionButtons.Preview(running: false, busy: false, building: false, notReady: null, renamingAFolder: false, copying: false, courseCode: "ICS3U");
        Assert.True(preview.Enabled);
        Assert.Equal(SectionButtons.PreviewOrdinaryHelp, preview.Tip);
        var deploy = SectionButtons.Deploy(deployUnderWay: false, heldElsewhere: DeployHold.Nothing, notReady: null, renamingAFolder: false, copying: false, courseCode: "ICS3U");
        Assert.True(deploy.Enabled);
        Assert.Equal(SectionButtons.DeployOrdinaryHelp, deploy.Tip);

        // The reasons that already said why still say it while copying.
        var renaming = SectionButtons.Deploy(deployUnderWay: false, heldElsewhere: DeployHold.Nothing, notReady: "not ready", renamingAFolder: false, copying: true, courseCode: "ICS3U");
        Assert.Equal("not ready", renaming.Tip);
    }

    // 2. The fact and the redraw.

    [Fact]
    public void RefreshChromePassesTheOneCopyFactToBothButtons()
    {
        string body = MethodBody(ViewText, "private void RefreshChrome(");
        Assert.Contains("bool copying = CourseIsBeingCopied;", body);
        Assert.Contains("SectionButtons.Deploy(DeployIsUnderWay || _isReadingTheTokens, heldElsewhere, notReady, renaming, copying || undoing || away, _course.Code, held,", body);
        Assert.Contains("SectionButtons.Preview(running, IsBusy, building, notReady, renaming, copying || undoing || away, _course.Code, held, deployingElsewhere)", body);
        // The one fact: this program's own mark (9d1), the mac's isBeingCopied.
        Assert.Contains("private bool CourseIsBeingCopied =>", ViewText);
        Assert.Contains("SidebarPane.IsZipping(copyingIn, _course.Code)", ViewText);
    }

    [Fact]
    public void TheViewHearsTheCopyMarkAndLetsGoOfIt()
    {
        string text = ViewText;
        Assert.Contains("SidebarPane.CopyMarkChanged += OnCopyMarkChanged;", text);
        string unloaded = MethodBody(text, "private void OnUnloaded(");
        Assert.Contains("SidebarPane.CopyMarkChanged -= OnCopyMarkChanged;", unloaded);
        string handler = MethodBody(text, "private void OnCopyMarkChanged(");
        Assert.Contains("DispatcherQueue", handler);
        Assert.Contains("RefreshChrome()", handler);
    }

    // 873-9d3f (review 3e MEDIUM 1): the window's menu reads the buttons, so it is set again AFTER RefreshChrome,
    // as OnDeployedFolderShowsChanged does; otherwise Section > Preview and Deploy... (and Ctrl+Shift+P, Ctrl+Shift+D,
    // which WinUI does not invoke on a disabled item) stay greyed when the copy or the rename ends.
    [Theory]
    [InlineData("private void OnCopyMarkChanged(")]
    [InlineData("private void OnFolderRenameChanged(")]
    public void TheMenuIsSetAgainAfterTheButtonsAreRedrawn(string handler)
    {
        string body = MethodBody(ViewText, handler);
        int redraw = body.IndexOf("RefreshChrome();", StringComparison.Ordinal);
        int menu = body.IndexOf("_window.ApplyMenuEnablement();", StringComparison.Ordinal);
        Assert.True(redraw >= 0, $"{handler} no longer redraws the buttons");
        Assert.True(menu >= 0, $"{handler} does not set the window's menu again");
        Assert.True(menu > redraw, $"{handler} sets the menu before the buttons it reads are redrawn");
    }

    // 873-9d3f (review 3e LOW 2): since 9d2 a holder never let go keeps its lease file until Plantoir quits, so the
    // start lets go of the two it may still hold before it takes them again.
    [Fact]
    public void TheStartLetsGoOfTheLeasesItHeldBeforeTakingThemAgain()
    {
        string body = MethodBody(ViewText, "private bool TookTheStart(");
        int letGoBuild = body.IndexOf("_buildWork?.Dispose();", StringComparison.Ordinal);
        int letGoPreview = body.IndexOf("_previewWork?.Dispose();", StringComparison.Ordinal);
        int takeBuild = body.IndexOf("_buildWork = WorkLease.Take(", StringComparison.Ordinal);
        int takePreview = body.IndexOf("_previewWork = WorkLease.Take(", StringComparison.Ordinal);
        Assert.True(takeBuild >= 0 && takePreview >= 0, "TookTheStart no longer takes the two work leases");
        Assert.True(letGoBuild >= 0 && letGoBuild < takeBuild, "TookTheStart takes the build lease without letting go of the one it held");
        Assert.True(letGoPreview >= 0 && letGoPreview < takePreview, "TookTheStart takes the preview lease without letting go of the one it held");
    }

    // 3. Every way in.

    [Fact]
    public void PreviewsPressReturnsSayingNothingAfterTheStopLine()
    {
        string body = MethodBody(ViewText, "private async Task PressPreviewAsync(");
        int stop = body.IndexOf("if (_previewRunner.IsRunning) { StopPreview(); return; }", StringComparison.Ordinal);
        int copy = body.IndexOf("if (CourseIsBeingCopied) return;", StringComparison.Ordinal);
        int rename = body.IndexOf("FolderRenameRefusal(", StringComparison.Ordinal);
        Assert.True(stop >= 0, "PressPreviewAsync no longer stops a running preview first");
        Assert.True(copy > stop, "PressPreviewAsync does not return at the copy after the Stop line");
        Assert.True(copy < rename, "PressPreviewAsync asks the rename before the copy");
    }

    [Fact]
    public void DeploySaysCannotDeployYetWithTheCopySentenceBeforeTheRename()
    {
        string body = MethodBody(ViewText, "private async Task<string?> DeployAsync(");
        int copy = body.IndexOf("AssistWording.CourseIsBeingCopied(_course.Code)", StringComparison.Ordinal);
        int rename = body.IndexOf("FolderRenameRefusal(", StringComparison.Ordinal);
        int stop = body.IndexOf("StopPreview", StringComparison.Ordinal);
        Assert.True(copy >= 0, "DeployAsync does not refuse while a copy of the course is saved");
        Assert.True(copy < rename, "DeployAsync asks the rename before the copy");
        Assert.True(stop < 0 || copy < stop, "DeployAsync stops the preview before it asks the copy");
        string refusal = body.Substring(copy, rename - copy);
        Assert.Contains("return copying;", refusal);
        string before = body.Substring(0, rename);
        Assert.Contains("Title = \"Cannot Deploy Yet\",\n                    Content = copying,", before.Replace("\r\n", "\n"));

        // The assistant's deploy: the sentence handed back, no dialog, and its
        // question about later classes skipped (the mac's deployWillBeRefused).
        string automated = MethodBody(ViewText, "public Task<string?> StartDeployForAutomationAsync(");
        Assert.Contains("AssistWording.CourseIsBeingCopied(_course.Code)", automated);
        Assert.DoesNotContain("ContentDialog", automated);
        string willBeRefused = MethodBody(ViewText, "internal bool DeployWillBeRefused(");
        Assert.Contains("if (CourseIsBeingCopied) return true;", willBeRefused);
    }

    [Theory]
    [InlineData("private async void RunTheAutomatedStart(", "StopPreview();")]
    [InlineData("public async Task<PreviewAnswer> RebuildPreviewAsync(", "StopPreviewIfRunningAsync(")]
    public void TheAssistantsPreviewAndRebuildAnswerTheCopyWithNoDialogBeforeAnythingIsStopped(string method, string stopCall)
    {
        string body = MethodBody(ViewText, method);
        int copy = body.IndexOf("if (CourseIsBeingCopied)", StringComparison.Ordinal);
        int rename = body.IndexOf("FolderRenameRefusal(", StringComparison.Ordinal);
        int stop = body.IndexOf(stopCall, StringComparison.Ordinal);
        Assert.True(copy >= 0, $"{method} does not answer the copy");
        Assert.True(copy < rename, $"{method} asks the rename before the copy");
        Assert.True(copy < stop, $"{method} stops something before it asks the copy");
        string branch = body.Substring(copy, rename - copy);
        Assert.Contains("AssistWording.CourseIsBeingCopied(_course.Code)", branch);
        Assert.DoesNotContain("ShowPreviewRefusal(", branch);
        Assert.DoesNotContain("ContentDialog", branch);
    }

    private static string MethodBody(string text, string method)
    {
        int start = text.IndexOf(method, StringComparison.Ordinal);
        Assert.True(start >= 0, $"{method} is not in {ViewFile}");
        int end = text.IndexOf("\n    }\n", start, StringComparison.Ordinal);
        if (end < 0) end = text.IndexOf("\n    }\r\n", start, StringComparison.Ordinal);
        Assert.True(end > start, $"{method} in {ViewFile} has no end");
        return text.Substring(start, end - start);
    }
}
