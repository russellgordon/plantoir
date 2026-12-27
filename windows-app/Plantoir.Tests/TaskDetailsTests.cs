using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>Ruling 269.3: "Show Details" and "Hide Details" everywhere (<c>shared-rules.json</c> → <c>taskDetails</c>), the mac's <c>TaskDetailsTests</c>.</summary>
public sealed class TaskDetailsTests
{
    private static readonly string[] Parts = { "Plantoir", "Plantoir.Core", "Plantoir.UiTests", "Plantoir.UiTests.FirstInstall" };

    [Fact]
    public void TheWordsAreTheContracts()
    {
        var words = ContractLoader.LoadJson("shared-rules.json")["taskDetails"]!;
        Assert.Equal(words["show"]!.ToString(), TaskDetailsWording.For(isOpen: false));
        Assert.Equal(words["hide"]!.ToString(), TaskDetailsWording.For(isOpen: true));
        // The notice about a synced folder has its own button, and says the same.
        Assert.Equal(TaskDetailsWording.Show, CloudSyncWording.ShowDetailsButton);
        Assert.Equal(TaskDetailsWording.Hide, CloudSyncWording.HideDetailsButton);
    }

    /// <summary>The panel of a task and the share's dialog take the words from there, before the first press too.</summary>
    [Fact]
    public void BothButtonsTakeTheirWordsFromThere()
    {
        string views = Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views");
        string panel = File.ReadAllText(Path.Combine(views, "TaskProgressView.xaml.cs"));
        Assert.Contains("DisclosureLabel.Text = TaskDetailsWording.For(isOpen: false);", panel);
        Assert.Contains("DisclosureLabel.Text = TaskDetailsWording.For(open);", panel);
        Assert.Contains("words.Content = TaskDetailsWording.For(open);", File.ReadAllText(Path.Combine(views, "PlanShareDialog.cs")));
    }

    /// <summary>The form with a small d is nowhere in the app or in what drives it, comments included.</summary>
    [Fact]
    public void TheOlderFormIsNowhere()
    {
        int read = 0;
        foreach (string part in Parts)
        {
            string folder = Path.Combine(ContractLoader.RepositoryRoot, "windows-app", part);
            foreach (string file in Directory.EnumerateFiles(folder, "*.*", SearchOption.AllDirectories))
            {
                string relative = Path.GetRelativePath(folder, file).Replace('\\', '/');
                if (relative.StartsWith("obj/", StringComparison.Ordinal) || relative.StartsWith("bin/", StringComparison.Ordinal)) continue;
                if (Path.GetExtension(file) is not (".cs" or ".xaml")) continue;
                string source = File.ReadAllText(file);
                read++;
                Assert.False(source.Contains("Show details", StringComparison.Ordinal) || source.Contains("Hide details", StringComparison.Ordinal), $"{part}/{relative}");
            }
        }
        Assert.True(read > 200, $"only {read} files were read");
    }
}
