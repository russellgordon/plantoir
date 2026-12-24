using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// #987: the removal questions say the contract's words, and none puts up a
/// default button. Removing a scheduled deploy
/// (<c>scheduledDeployCancellation.removingOne</c>) asks nothing since #949
/// S6b (Round 37 number 9), only its menu item's words are said; removing a downloaded
/// assistant is <c>assistantModelChoice.removal</c> (asksFirst, words). The
/// dialogs are WinUI, so the source that puts each one up is what is asserted
/// on, the way <see cref="DefaultButtonScanTests"/> does. The mac pins the
/// same words in <c>ScheduledDeployCleanupTests</c> and
/// <c>SharedRulesContractTests.testAssistantModelRemoval</c>.
/// </summary>
public class RemovalQuestionsContractTests
{
    private static JsonNode SharedRules => ContractLoader.LoadJson("shared-rules.json");

    private static string Source(params string[] parts) =>
        File.ReadAllText(Path.Combine(new[] { ContractLoader.RepositoryRoot, "windows-app", "Plantoir" }.Concat(parts).ToArray()))
            .Replace("\r\n", "\n");

    private static string Between(string text, string start, string end)
    {
        int from = text.IndexOf(start, StringComparison.Ordinal);
        Assert.True(from >= 0, $"\"{start}\" is not in the source");
        int to = text.IndexOf(end, from + start.Length, StringComparison.Ordinal);
        Assert.True(to > from, $"\"{end}\" does not follow \"{start}\"");
        return text.Substring(from, to - from);
    }

    [Fact]
    public void RemovingAScheduledDeploy_SaysTheContractsMenuItem()
    {
        var words = SharedRules["scheduledDeployCancellation"]!["removingOne"]!["words"]!;
        Assert.Equal(words["menuItem"]!.ToString(), ScheduledDeployRemovalWording.MenuItem);
        // Its question's words are gone from the contract (ruling 211.F15).
        Assert.Single(words.AsObject());
    }

    /// <summary>Round 37 number 9 (#949 S6b): Remove Scheduled Deploy asks nothing first; it is one Undo step.</summary>
    [Fact]
    public void RemovingAScheduledDeploy_AsksNothingFirst()
    {
        string sidebar = Source("Views", "SidebarPane.xaml.cs");
        string removal = Between(sidebar, "private async void RemoveScheduledDeploy(", "    /// <summary>");
        Assert.DoesNotContain("ContentDialog", removal);
        Assert.DoesNotContain("ShowDialogSafelyAsync(", removal);
        Assert.Contains("CancelScheduledDeployAsAStep(", removal);
        Assert.DoesNotContain("ConfirmCancelScheduledDeploy", sidebar);
        // Both doors to it say the command's words.
        Assert.Contains("MenuItem(ScheduledDeployRemovalWording.MenuItem,", sidebar);
        // The menu bar draws Section ▸ from SubjectMenuLayout since #990: the item's words are its title
        // there in every course, and no club retitles it (#1027).
        foreach (var noun in new[] { ClassNoun.Class, ClassNoun.Meeting })
            Assert.Equal(ScheduledDeployRemovalWording.MenuItem,
                         SubjectMenuLayout.TitleHere(SubjectMenuRules.Item.CancelScheduledDeploy, noun));
        Assert.Null(SubjectMenuLayout.TitleSayingTheNoun(SubjectMenuRules.Item.CancelScheduledDeploy, ClassNoun.Meeting));
        Assert.Contains("LayoutTitle(Item item, ClassNoun noun) => SubjectMenuLayout.TitleHere(item, noun)", Source("MainWindow.Menus.cs"));
        // ...and the Section menu's items, this one among them, are added through it (#1027 review 3, low 11).
        Assert.Contains("Add(into, LayoutTitle(item, ClassNoun.Class), id, item);", Source("MainWindow.Menus.cs"));
    }

    [Fact]
    public void RemovingADownloadedAssistant_AsksFirstInTheContractsWords()
    {
        var removal = SharedRules["assistantModelChoice"]!["removal"]!;
        Assert.True(removal["asksFirst"]!.GetValue<bool>());
        var words = removal["words"]!;
        string pc = SharedRules["specialNames"]!["platformWording"]!["machine"]!["windows"]!.ToString();
        foreach (var tier in new[] { AssistModelTier.Small, AssistModelTier.Large })
        {
            Assert.Equal(words["question"]!.ToString().Replace("{assistant}", tier.DisplayName()),
                         AssistModelRemovalWording.Question(tier));
        }
        Assert.Equal(words["message"]!.ToString().Replace("{machine}", pc), AssistModelRemovalWording.Message);
        Assert.Equal(words["removeButton"]!.ToString(), AssistModelRemovalWording.RemoveButton);

        // The button beside a download asks; it no longer removes on a click.
        string pane = Source("Views", "AssistantSettingsPane.cs");
        Assert.Contains("button.Content = AssistModelRemovalWording.RemoveCommand;", pane);
        Assert.Contains("await AskThenRemove(", pane);
        Assert.DoesNotContain("button.Click += (_, _) => store.Remove();", pane);
        string question = Between(pane, "private static async Task AskThenRemove(", "store.Remove();");
        // The one dialog with facts (#1000): no default, the focus on Cancel (#979).
        Assert.Contains("FactsQuestionDialog.Make(", question);
        Assert.Contains("AssistModelRemovalWording.RemovalQuestion(tier, FormatBytes(tier.DownloadBytes()))", question);
        Assert.Contains("!= ContentDialogResult.Primary) return;", question);
    }
}
