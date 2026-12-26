using System.Text.Json;
using System.Text.RegularExpressions;
using Plantoir.Core.Assist;
using Plantoir.Core.Catalogs;
using Plantoir.Core.Models;
using Item = Plantoir.Core.Models.SubjectMenuRules.Item;

namespace Plantoir.Tests;

/// <summary>
/// The menu paths and shortcuts Plantoir Help shows a PC's teacher
/// (<c>help/menu-paths.json</c> → <c>windows</c>, <c>windowsKey</c>, #886) are
/// this app's menu bar's. <c>help/build_help.py</c> checks the mac's column
/// against the mac's menu golden and reads no C#, so the Windows column is
/// checked here: Section and Classes against <see cref="SubjectMenuLayout"/>,
/// which draws them, and the other menus against the lines of
/// <c>MainWindow.Menus.cs</c> and <c>MainWindow.EditMenu.cs</c> that build them.
/// </summary>
public class HelpMenuWordsTests
{
    private const string Separator = " ▸ ";

    /// <summary>
    /// The entries Windows has no menu item for: Plantoir has no Quit item on
    /// Windows. An item that is built
    /// leaves this list and gets its path in the same commit.
    /// </summary>
    private static readonly string[] NotOnWindows =
        ["plantoirQuitPlantoir"];

    /// <summary>What a title written as a name in the source says.</summary>
    internal static readonly Dictionary<string, string> NamedTitles = new()
    {
        ["UpdateWording.MenuItem"] = UpdateWording.MenuItem,
        ["CopyPageWording.Templates[\"menuItem\"]"] = CopyPageWording.Templates["menuItem"],
        ["ReferenceCourse.SetSchoolYearMenuItem"] = ReferenceCourse.SetSchoolYearMenuItem,
        ["ReferenceCourse.KeepACopyMenuItem"] = ReferenceCourse.KeepACopyMenuItem,
        ["ReferenceGroupWording.Wording[\"renameGroupMenuItem\"]"] = ReferenceGroupWording.Wording["renameGroupMenuItem"],
        ["ReferenceGroupWording.Wording[\"removeGroupMenuItem\"]"] = ReferenceGroupWording.Wording["removeGroupMenuItem"],
        ["AssistWording.PublishingAndDeployingTitle"] = AssistWording.PublishingAndDeployingTitle,
    };

    private static string Source(string name) =>
        File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", name));

    /// <summary>Every path in the menu bar, with the key it carries or null.</summary>
    private static Dictionary<string, string?> MenuBar()
    {
        var paths = new Dictionary<string, string?>();
        string menus = Source("MainWindow.Menus.cs");
        string source = menus + Source("MainWindow.EditMenu.cs");

        // File, Edit, Course, View and Help: one Add(...) statement for each item.
        foreach (Match line in Regex.Matches(source, @"\bAdd\((file|edit|course|view|help), ([^;]*?), ""\w+"", ([^;]*);"))
        {
            string menu = line.Groups[1].Value;
            string written = line.Groups[2].Value;
            string title = written.StartsWith('"') ? written.Trim('"') : NamedTitles[written];
            var key = Regex.Match(line.Groups[3].Value, @"""((?:Ctrl|Alt)\+[^""]+|F\d+)""");
            paths[char.ToUpperInvariant(menu[0]) + menu[1..] + Separator + title] = key.Success ? key.Groups[1].Value : null;
        }

        // The submenus of File and Course, each made on a line of its own.
        Assert.Contains("_openRecentMenu = new MenuFlyoutSubItem { Text = \"Open Recent\" };", menus);
        Assert.Contains("new MenuFlyoutItem { Text = \"Clear Menu\"", menus);
        paths["File ▸ Open Recent"] = null;
        paths["File ▸ Open Recent ▸ Clear Menu"] = null;
        Assert.Contains("_moveToGroupMenu = new MenuFlyoutSubItem { Text = ReferenceGroupWording.Wording[\"moveToGroupMenuItem\"] };", menus);
        paths["Course ▸ " + ReferenceGroupWording.Wording["moveToGroupMenuItem"]] = null;
        Assert.Contains("AddReviseWith(course, \"course\", \"Revise With\",", menus);
        AddReviseWith(paths, "Course ▸ Revise With", menus);

        // Section and Classes: the layout that draws them.
        foreach (var menu in Enum.GetValues<SubjectMenuLayout.Menu>())
        {
            string title = SubjectMenuLayout.Title(menu, ClassNoun.Class);
            foreach (var group in SubjectMenuLayout.Groups(menu))
                foreach (var entry in group)
                    switch (entry)
                    {
                        case SubjectMenuLayout.Entry.OfItem(var item):
                            paths[title + Separator + SubjectMenuLayout.TitleHere(item, ClassNoun.Class)] = LayoutKey(menus, item);
                            break;
                        case SubjectMenuLayout.Entry.OfSubmenu(var submenu):
                            AddReviseWith(paths, title + Separator + SubjectMenuLayout.Title(submenu), menus);
                            break;
                    }
        }
        Assert.Contains("_previewAlternate = Add(into, \"Preview at Last Viewed\", \"sectionPreviewAlternate\", Item.Preview,", menus);
        paths["Section ▸ Preview at Last Viewed"] = null;

        // Course ▸ Open in Obsidian's key is made after the item, not in its Add.
        Assert.Matches(@"_courseObsidianKey = Key\([^;]*""Ctrl\+Shift\+O""\)", menus);
        Assert.True(paths.ContainsKey("Course ▸ Open in Obsidian"));
        paths["Course ▸ Open in Obsidian"] = "Ctrl+Shift+O";

        // So is Course ▸ Rename's, which Rename Group… takes while a group is selected (ruling 213.8).
        Assert.Matches(@"_courseRenameKey = Key\([^;]*""F2""\)", menus);
        Assert.Contains("rename.KeyboardAccelerators.Add(_courseRenameKey);", menus);
        Assert.True(paths.ContainsKey("Course ▸ Rename"));
        paths["Course ▸ Rename"] = "F2";
        return paths;
    }

    private static void AddReviseWith(Dictionary<string, string?> paths, string submenu, string menus)
    {
        Assert.Contains("LocalAssistantMenuItemTitle = \"Local AI Assistant…\";", menus);
        Assert.Contains("Add(sub.Items, AssistantSetUpWording.MenuItem, prefix + \"ReviseWithSetUpAnAssistant\", null, run: SetUpAnAssistant);", menus);
        paths[submenu] = null;
        foreach (string title in new[] { ClaudeCodeLauncher.MenuItemTitle, CodexLauncher.MenuItemTitle, CopilotLauncher.MenuItemTitle, "Local AI Assistant…",
                                            Plantoir.Core.Models.SetUp.AssistantSetUpWording.MenuItem })
            paths[submenu + Separator + title] = null;
    }

    /// <summary>The key <c>AddLayoutItem</c> gives an item of Section or Classes, or null.</summary>
    private static string? LayoutKey(string menus, Item item)
    {
        int start = menus.IndexOf($"case Item.{item}:", menus.IndexOf("void AddLayoutItem(", StringComparison.Ordinal), StringComparison.Ordinal);
        if (start < 0) return null;
        string lines = menus[start..menus.IndexOf("return;", start, StringComparison.Ordinal)];
        var key = Regex.Match(lines, @"""(Ctrl\+[^""]+)""");
        return key.Success ? key.Groups[1].Value : null;
    }

    private static string? Text(JsonElement entry, string field) =>
        entry.TryGetProperty(field, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    [Fact]
    public void EveryMenuPathAndKeyHelpShowsIsThisMenuBars()
    {
        var menuBar = MenuBar();
        using var registry = JsonDocument.Parse(File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "help", "menu-paths.json")));
        var wrong = new List<string>();
        var absent = new List<string>();
        foreach (var entry in registry.RootElement.GetProperty("entries").EnumerateObject())
        {
            string? path = Text(entry.Value, "windows");
            string? key = Text(entry.Value, "windowsKey");
            if (path is null)
            {
                absent.Add(entry.Name);
                continue;
            }
            if (!menuBar.TryGetValue(path, out string? drawnKey))
                wrong.Add($"{entry.Name}: the menu bar has no \"{path}\"");
            else if (drawnKey != key)
                wrong.Add($"{entry.Name}: \"{path}\" carries {drawnKey ?? "no key"} in the menu bar and {key ?? "no key"} in Help");
        }
        Assert.True(wrong.Count == 0, "help/menu-paths.json is not this app's menu bar:\n" + string.Join("\n", wrong));
        absent.Sort(StringComparer.Ordinal);
        Assert.Equal(NotOnWindows, absent);
    }
}
