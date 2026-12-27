using System.Text.RegularExpressions;

namespace Plantoir.Tests;

/// <summary>
/// Help opens in Plantoir's own window (#886, the owner's ruling of
/// 2026-11-13), read from the source: a window cannot be made in a unit test.
/// <c>PlantoirHelpUiTests</c> opens the real one.
/// </summary>
public class HelpWindowWiringTests
{
    // MARK: - Stored properties

    private static string AppFolder => Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir");

    private static string Window => Source("Views", "HelpWindow.cs");

    // MARK: - Functions

    private static string Source(params string[] parts) =>
        File.ReadAllText(Path.Combine([AppFolder, .. parts])).Replace("\r\n", "\n");

    [Fact]
    public void TheMenusTwoItemsOpenTheWindow()
    {
        string menus = Source("MainWindow.Menus.cs");
        Assert.Contains("HelpWindow.ShowContents();", menus);
        Assert.Contains("HelpWindow.ShowPage(PlantoirHelp.PublishingAndDeployingPageId)", menus);
        Assert.DoesNotContain("ExternalLinks.Open", menus);
    }

    [Fact]
    public void ATipsButtonAndTheAssistantsLinksOpenTheWindow()
    {
        Assert.Contains("tip.ButtonOpensHelpPage is { } page) HelpWindow.ShowPage(page);", Source("Views", "WindowTips.cs"));
        string assistants = Source("Views", "OtherAssistantsSettingsPane.cs");
        Assert.Contains("HelpWindow.ShowPage(AssistantSetUp.HelpAnchor);", assistants);
        Assert.Contains("HelpWindow.ShowPage(educationPage)", assistants);
    }

    /// <summary>One window for the app: a second asking uses the one that is open.</summary>
    [Fact]
    public void ThereIsOneWindow()
    {
        Assert.Single(Regex.Matches(Window, @"new HelpWindow\("));
        Assert.Contains("if (_open is not { } window)", Window);
        Assert.Contains("if (ReferenceEquals(_open, this)) _open = null;", Window);
    }

    /// <summary>The guards go on before a page is asked for, in the environment that reaches no network.</summary>
    [Fact]
    public void NoPageIsAskedForBeforeTheGuardsAreInPlace()
    {
        int environment = Window.IndexOf("await LocalPagesEnvironment.GetAsync()", StringComparison.Ordinal);
        int attach = Window.IndexOf("GuardedSite.Attach(core, environment, _book.Guard,", StringComparison.Ordinal);
        int first = Window.IndexOf("            AskForThePage(core);", StringComparison.Ordinal);
        Assert.Single(Regex.Matches(Window, @"\.Navigate\("));
        Assert.True(environment > 0 && attach > environment && first > attach, "the page is asked for before the guards");
        Assert.DoesNotContain("SetVirtualHostNameToFolderMapping(", Window);
    }

    [Fact]
    public void BackAndForwardAreGreyUntilTheyCanAct()
    {
        Assert.Contains("core.HistoryChanged += (_, _) => ShowWhatTheButtonsCanDo();", Window);
        Assert.Contains("_back.IsEnabled = core?.CanGoBack == true;", Window);
        Assert.Contains("_forward.IsEnabled = core?.CanGoForward == true;", Window);
    }

    /// <summary>A browser that stopped by itself is made again, on the page last asked for, never left as an empty window.</summary>
    [Fact]
    public void BackOnAStoppedBrowserBringsThePageBack()
    {
        Assert.Contains("private void GoBack() => GoOrComeBack(", Window);
        Assert.Contains("private void GoForward() => GoOrComeBack(", Window);
        Assert.Contains("if (!InTheView(go)) GoTo(_wanted, _wantedId);", Window);
    }

    /// <summary>Scripts and the browser's own keys are the installed Help's alone: no plan and no coverage map is ever given them.</summary>
    [Fact]
    public void OnlyHelpsPagesRunScriptsAndKeepTheBrowsersKeys()
    {
        var given = new List<string>();
        foreach (string file in Directory.EnumerateFiles(AppFolder, "*.cs", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(AppFolder, file).Replace(Path.DirectorySeparatorChar, '/');
            if (relative.StartsWith("obj/", StringComparison.Ordinal) || relative.StartsWith("bin/", StringComparison.Ordinal)) continue;
            // GuardedSite.cs is where the option is; any other file that names it gives it.
            if (relative != "Views/GuardedSite.cs" && File.ReadAllText(file).Contains("PagesArePlantoirsOwn")) given.Add(relative);
        }
        Assert.Equal(new[] { "Views/HelpWindow.cs" }, given);

        string guarded = Source("Views", "GuardedSite.cs");
        Assert.Contains("bool PagesArePlantoirsOwn = false);", guarded);
        Assert.Contains("settings.IsScriptEnabled = options.PagesArePlantoirsOwn;", guarded);
        Assert.Contains("settings.AreBrowserAcceleratorKeysEnabled = options.PagesArePlantoirsOwn;", guarded);
    }

    /// <summary>The pages' light and dark follow the app, now and at a change.</summary>
    [Fact]
    public void ThePagesFollowTheAppsAppearance()
    {
        Assert.Contains("root.ActualThemeChanged += (_, _) => FollowTheTheme();", Window);
        Assert.Contains("        _site = site;\n            FollowTheTheme();\n".TrimStart(), Window);
    }
}
