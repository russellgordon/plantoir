using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// The window's half of the website check (#1233), read from its source, which
/// this project cannot load. Comment lines are taken out, so a comment that
/// names a member cannot satisfy a scan for the code.
/// </summary>
public sealed class WebsiteCheckSourceTests
{
    private static string Source(params string[] parts) =>
        string.Join("\n", File.ReadAllText(Path.Combine(new[] { ContractLoader.RepositoryRoot, "windows-app", "Plantoir" }.Concat(parts).ToArray()))
            .Replace("\r\n", "\n").Split('\n').Where(line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal)));

    private static string Body(string source, string signature)
    {
        int start = source.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(start >= 0, $"no {signature}");
        int end = source.IndexOf("\n    }\n", start, StringComparison.Ordinal);
        Assert.True(end > start, $"no end to {signature}");
        return source[start..end];
    }

    /// <summary>The deploy tells the check at both of its ends, whichever way it ends, and the second only once the section has been given back.</summary>
    [Fact]
    public void TheWindowsDeployBeginsItsCheck()
    {
        string deploy = Body(Source("Views", "SectionDetailView.xaml.cs"), "Task<string?> DeployAsync(");
        int held = deploy.IndexOf("run.Hold(CourseActivity.BeginPublish(", StringComparison.Ordinal);
        int begins = deploy.IndexOf("WebsiteChecks.Shared.ADeployBegins(", StringComparison.Ordinal);
        int givenBack = deploy.LastIndexOf("run.EndPublish()", StringComparison.Ordinal);
        int inTheEnd = deploy.LastIndexOf("        finally\n", StringComparison.Ordinal);
        int ended = deploy.IndexOf("WebsiteChecks.Shared.ADeployEnded(", StringComparison.Ordinal);
        Assert.True(held > 0 && held < begins, "the check stops once the deploy holds the section");
        Assert.True(begins < givenBack && givenBack < ended, "the check begins only once the section has been given back");
        Assert.True(inTheEnd > 0 && inTheEnd < ended, "a deploy that stops badly is asked about too");
    }

    /// <summary>The check that a deploy began is under that deploy's address and nowhere else; the menu's is in the band, above the tabs.</summary>
    [Fact]
    public void EachCheckIsDrawnInItsOwnPlace()
    {
        string views = Source("Views", "WebsiteCheckViews.cs");
        Assert.Contains("run is { Why: WebsiteCheckReason.Command }", views);
        Assert.Contains("_websiteCheck is { Why: WebsiteCheckReason.Deploy }", Source("Views", "TaskProgressView.xaml.cs"));
        string panel = Source("Views", "TaskProgressView.xaml");
        Assert.True(panel.IndexOf("x:Name=\"LiveLink\"", StringComparison.Ordinal) < panel.IndexOf("x:Name=\"WebsiteCheckPlace\"", StringComparison.Ordinal));
        Assert.Contains("Notices.Children.Add(_websiteCheckBand);", Source("Views", "SectionDetailView.WebsiteCheck.cs"));
        string page = Source("Views", "SectionDetailView.xaml");
        Assert.True(page.IndexOf("x:Name=\"Notices\"", StringComparison.Ordinal) < page.IndexOf("x:Name=\"SectionTabs\"", StringComparison.Ordinal));
        // The owed check is nowhere on the page: its rows are what it says.
        Assert.DoesNotContain("WebsiteCheckReason.Owed", views + Source("Views", "SectionDetailView.WebsiteCheck.cs"));
    }

    /// <summary>Every word on the screen is the contract's: the views type none of their own.</summary>
    [Fact]
    public void TheViewsTypeNoWordOfTheirOwn()
    {
        string views = Source("Views", "WebsiteCheckViews.cs");
        foreach (System.Text.RegularExpressions.Match typed in System.Text.RegularExpressions.Regex.Matches(views, "\"([^\"]*)\""))
            Assert.True(typed.Groups[1].Value is "" or " " || !typed.Groups[1].Value.Contains(' '), $"a sentence typed in the view: {typed.Value}");
        foreach (string word in new[] { "Cancel", "Done", "TitleFor", "ProgressFor", "Summary", "WebsiteNotReached" })
            Assert.Contains("WebsiteCheckWording." + word, views + Source("Views", "SectionDetailView.WebsiteCheck.cs"));
        Assert.Contains("StatusColour.WithItsMark(_notReached)", views);
    }

    /// <summary>No control for the check can be there and not be seen: each one hidden is out of the page (Collapsed), never faded or of no size.</summary>
    [Fact]
    public void NothingIsThereAndNotSeen()
    {
        string views = Source("Views", "WebsiteCheckViews.cs");
        foreach (string hidden in new[] { "Opacity", "IsHitTestVisible", "KeyboardAccelerator", "Width = 0", "Height = 0" }) Assert.DoesNotContain(hidden, views);
    }

    /// <summary>The menu's item begins the section's check, and is greyed by the situation, never refused after a press.</summary>
    [Fact]
    public void TheMenusItemIsWired()
    {
        string menus = Source("MainWindow.Menus.cs");
        Assert.Contains("case Item.CheckWebsite: detail?.CheckTheWebsite(); return;", menus);
        Assert.Contains("HasWebsiteToCheck = websiteCheck?.Website is not null,", menus);
        Assert.Contains("WebsiteCheckIsRunning = websiteCheck?.IsRunning == true,", menus);
        Assert.Contains("WebsiteChecks.Shared.StartTheOwedAsync(", Body(Source("MainWindow.xaml.cs"), "private void ReadTheProblems(bool throttled)"));
        Assert.Contains("PreviewChromeChanged?.Invoke(", Body(Source("Views", "SectionDetailView.WebsiteCheck.cs"), "private void OnWebsiteCheckMoved("));
    }

    /// <summary>The page lets go of the checks, which outlive it.</summary>
    [Fact]
    public void ThePageLetsGoOfTheChecks()
    {
        string view = Source("Views", "SectionDetailView.xaml.cs");
        Assert.Equal(1, view.Split("WebsiteChecks.Shared.Changed += OnWebsiteCheckMoved;").Length - 1);
        Assert.Equal(2, view.Split("WebsiteChecks.Shared.Changed -= OnWebsiteCheckMoved;").Length - 1);
    }

    /// <summary>
    /// The three scripts are the shared ones and are beside the app; and the
    /// browser is the previews' own, with nothing sent to Microsoft, silent,
    /// and able to ask or open nothing out of the teacher's sight.
    /// </summary>
    [Fact]
    public void TheAppHasTheSharedScriptsAndAQuietBrowser()
    {
        Assert.NotNull(WebsiteCheckScripts.ReadFrom(Path.Combine(ContractLoader.RepositoryRoot, WebsiteCheckScripts.FolderName)));
        Assert.Contains("<Content Include=\"..\\..\\website-check\\*.js\" Link=\"website-check\\%(Filename)%(Extension)\" CopyToOutputDirectory=\"PreserveNewest\" />",
                        Source("Plantoir.csproj"));
        string app = Source("App.xaml.cs");
        Assert.Contains("Views.PreviewBrowserEnvironment.GetAsync, Views.PreviewBrowserEnvironment.ApplyViewSettings,", app);
        Assert.Contains("Path.Combine(AppContext.BaseDirectory, WebsiteCheckScripts.FolderName)", app);

        string made = Body(Source("Views", "WebsiteCheckBrowser.cs"), "private async Task<CoreWebView2Controller> NewControllerAsync(");
        foreach (string quiet in new[]
        {
            "options.IsInPrivateModeEnabled = true;", "_settings(core);", "core.IsMuted = true;", "core.Settings.AreDefaultScriptDialogsEnabled = false;",
            "core.NewWindowRequested += (_, asked) => asked.Handled = true;", "asked.State = CoreWebView2PermissionState.Deny;",
            "core.LaunchingExternalUriScheme += (_, asked) => asked.Cancel = true;",
        }) Assert.Contains(quiet, made);
        Assert.Contains("core.DownloadStarting += (_, asked) => { asked.Cancel = true;", made);
    }

    /// <summary>
    /// What earlier checks left is removed on the first use of the browser in a
    /// session: before it is made, off the interface thread, and in the one folder
    /// the browser is given.
    /// </summary>
    [Fact]
    public void WhatEarlierChecksLeftIsRemovedBeforeTheBrowserIsMade()
    {
        string make = Body(Source("Views", "PreviewBrowserEnvironment.cs"), "private static async Task<CoreWebView2Environment> MakeAsync(");
        int removed = make.IndexOf("await Task.Run(() => WebsiteCheckProfiles.RemoveLeftovers(AppDataRoot.PreviewBrowserData));", StringComparison.Ordinal);
        int made = make.IndexOf("CoreWebView2Environment.CreateWithOptionsAsync(", StringComparison.Ordinal);
        Assert.True(removed > 0 && removed < made, "removed before the browser's environment is made");
        string program = Source("Program.cs");
        Assert.Contains("string webView2Dir = Plantoir.Core.Models.AppDataRoot.PreviewBrowserData;", program);
        Assert.Contains("Environment.SetEnvironmentVariable(\"WEBVIEW2_USER_DATA_FOLDER\", webView2Dir);", program);
    }

    /// <summary>Every view of a try is made in the profile that <see cref="WebsiteCheckProfiles"/> named for it, and in no other.</summary>
    [Fact]
    public void EachTryIsInTheProfileNamedForIt()
    {
        string browser = Source("Views", "WebsiteCheckBrowser.cs");
        Assert.Contains("string profile = WebsiteCheckProfiles.Take();", Body(browser, "public async Task<IWebsiteCheckPages?> OpenAsync("));
        Assert.Contains("options.ProfileName = profile;", Body(browser, "private async Task<CoreWebView2Controller> NewControllerAsync("));
        Assert.Contains("when (WebsiteCheckProfiles.IsStillBeingDeleted(refusal))", Body(browser, "public async Task<IWebsiteCheckPages?> OpenAsync("));
        Assert.Equal(1, browser.Split("ProfileName").Length - 1);
        Assert.Equal(1, browser.Split("string profile = ").Length - 1);
    }
}
