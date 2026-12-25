using Plantoir.Core.Models;
using Plantoir.Mcp;
using Item = Plantoir.Core.Models.SubjectMenuRules.Item;

namespace Plantoir.Tests;

/// <summary>
/// #949 E10 (the mac's u7-21 and u7-27): Edit ▸ Undo is the only Undo a
/// teacher reaches in Plantoir's own windows. Section ▸ Undo Last Change and
/// Section ▸ Undo Getting Ready for the Start of the Year are gone from the
/// Section menu and the row's context menu, the menu's own undo route is
/// gone, and the outside assistants keep their <c>undo_last_change</c>
/// (Round 27 number 5).
/// </summary>
public class SubjectMenuLayoutTests
{
    private static string AppFolder => Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir");
    private static string CoreFolder => Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir.Core");

    private static string AppFile(params string[] parts) => File.ReadAllText(Path.Combine(AppFolder, Path.Combine(parts)));

    /// <summary>The mac's <c>testTheSectionMenuHasNoUndoItemsOfItsOwn</c>: no item, no title, no group entry.</summary>
    [Fact]
    public void TheSectionMenuHasNoUndoItemsOfItsOwn()
    {
        foreach (string name in Enum.GetNames<Item>())
        {
            Assert.False(name == "UndoLastChange" || name == "UndoGettingReady",
                $"SubjectMenuRules.Item still has {name}: Edit ▸ Undo is the only Undo (#949 E10)");
        }
        foreach (var group in SubjectMenuLayout.SectionGroups)
        {
            foreach (var entry in group)
            {
                if (entry is SubjectMenuLayout.Entry.OfItem shown)
                {
                    string title = SubjectMenuLayout.TitleHere(shown.Item, ClassNoun.Class);
                    Assert.False(title.StartsWith("Undo", StringComparison.Ordinal),
                        $"the Section menu still draws “{title}”");
                }
            }
        }
    }

    /// <summary>The section row's context menu offers no "Undo Getting Ready…", and nothing in the app opens Get Ready's own undo from a menu.</summary>
    [Fact]
    public void TheRowsContextMenuHasNoUndoGettingReady()
    {
        string sidebar = AppFile("Views", "SidebarPane.xaml.cs") + AppFile("Views", "SidebarPane.Menus.cs");
        Assert.DoesNotContain("StartOfYearWording.UndoMenuItem", sidebar);
        Assert.DoesNotContain("UndoStartOfYear(course", sidebar);
        Assert.DoesNotContain("Undo Getting Ready", sidebar);
        Assert.DoesNotContain("Undo Getting Ready", File.ReadAllText(Path.Combine(CoreFolder, "Assist", "StartOfYear.cs")));
    }

    /// <summary>The menu's route no longer reaches <c>undo_last_change</c>: no item, no call, no title.</summary>
    [Fact]
    public void TheMenusRouteReachesNoUndoOfItsOwn()
    {
        string route = AppFile("MainWindow.Verbs.cs") + AppFile("MainWindow.Menus.cs") + AppFile("Views", "SectionVerbDialog.cs");
        Assert.DoesNotContain("UndoLastChange", route);
        string verbs = File.ReadAllText(Path.Combine(CoreFolder, "Assist", "SectionVerbs.cs"));
        Assert.DoesNotContain("\"undo_last_change\"", verbs);
        string wording = File.ReadAllText(Path.Combine(CoreFolder, "Assist", "AssistWording.Menu.cs"));
        Assert.DoesNotContain("MenuUndoLastChangeTitle", wording);
        Assert.DoesNotContain("FromTheMenu(string whatHappened", wording);
        Assert.DoesNotContain("Section ▸ Undo Last Change", wording);
    }

    /// <summary>The finished Get Ready sheet has no Undo button: it says Round 33's sentence (<c>FinishedText</c>) and Go is its only press.</summary>
    [Fact]
    public void TheFinishedGetReadySheetHasNoUndoButton()
    {
        string dialog = AppFile("Views", "StartOfYearDialog.cs");
        int offer = dialog.IndexOf("public static async Task<string?> OfferAsync(", StringComparison.Ordinal);
        int finished = dialog.IndexOf("return StartOfYearWording.FinishedText(outcome.Message, backupName);", StringComparison.Ordinal);
        Assert.True(offer >= 0 && finished > offer, "the Get Ready sheet's flow was not found");
        string flow = dialog.Substring(offer, finished - offer);
        Assert.DoesNotContain("UndoButton", flow);
        Assert.DoesNotContain("UndoAsync(", flow);
        // Go and Cancel only (#949 E10b): what stopped Go takes a second button away, and never gives one a name here.
        Assert.DoesNotMatch("""SecondaryButtonText = (?!"";)""", flow);
    }

    /// <summary>Round 27 number 5: the outside assistants keep <c>undo_last_change</c>.</summary>
    [Fact]
    public void TheOutsideAssistantsKeepTheirUndo()
    {
        Assert.NotNull(typeof(PlantoirTools).GetMethod("UndoLastChange"));
        string tools = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir.Mcp", "PlantoirTools.cs"));
        Assert.Contains("[McpServerTool(Name = \"undo_last_change\"", tools);
    }
}
