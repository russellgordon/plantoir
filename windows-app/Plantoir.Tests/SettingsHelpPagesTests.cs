using System.Reflection;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// Every pane of Settings has the round Help button at its lower right, and it
/// and F1 open the page about that pane (#886, rulings 274.2 and 271). Which
/// page is <c>help/outline.json</c>'s (<c>opensFrom</c>). The window is read
/// from the source; <c>SettingsHelpUiTests</c> presses the button and F1.
/// </summary>
public class SettingsHelpPagesTests
{
    // MARK: - Stored properties

    /// <summary>The outline's page for a pane, while that page is not written: Help would open on "being written".</summary>
    private static readonly Dictionary<string, string> PageNotWritten = new(StringComparer.Ordinal)
    {
        ["tips"] = "settings: the tips switch (#851)",   // General
    };

    // MARK: - Computed properties

    private static string Root => ContractLoader.RepositoryRoot;

    private static List<DialogHelpPage> Pages
    {
        get
        {
            var pages = new List<DialogHelpPage>();
            foreach (FieldInfo field in typeof(SettingsHelpPages).GetFields(BindingFlags.Public | BindingFlags.Static))
                pages.Add((DialogHelpPage)field.GetValue(null)!);
            return pages;
        }
    }

    // MARK: - Functions

    private static string Source(string file) =>
        File.ReadAllText(Path.Combine(Root, "windows-app", "Plantoir", "Views", file)).Replace("\r\n", "\n");

    /// <summary>The outline's lines for a pane of Settings and the pages here agree, both ways.</summary>
    [Fact]
    public void EachPaneOpensThePageTheOutlineGivesIt()
    {
        var owed = new List<string>();
        JsonNode outline = JsonNode.Parse(File.ReadAllText(Path.Combine(Root, "help", "outline.json")))!;
        foreach (JsonNode? section in outline["sections"]!.AsArray())
            foreach (JsonNode? page in section!["pages"]!.AsArray())
                if (page!["opensFrom"] is JsonArray lines)
                    foreach (JsonNode? line in lines)
                        if (line!.ToString().StartsWith("settings: ", StringComparison.Ordinal)) owed.Add($"{page["id"]} {line}");

        var here = new List<string>();
        foreach (DialogHelpPage page in Pages)
            foreach (string line in page.OpensFrom) here.Add($"{page.Id} {line}");
        foreach ((string id, string line) in PageNotWritten) here.Add($"{id} {line}");

        owed.Sort(StringComparer.Ordinal);
        here.Sort(StringComparer.Ordinal);
        Assert.Equal(owed, here);
    }

    /// <summary>
    /// A button opens a written page. When General's page is written this
    /// fails: give the pane its page in <see cref="SettingsHelpPages"/> and
    /// take it off the list here.
    /// </summary>
    [Fact]
    public void EveryPageAButtonOpensIsWritten()
    {
        foreach (DialogHelpPage page in Pages)
            Assert.True(File.Exists(Path.Combine(Root, "help", "pages", page.Id + ".md")), $"{page.Id} is not written");
        foreach (string id in PageNotWritten.Keys)
            Assert.False(File.Exists(Path.Combine(Root, "help", "pages", id + ".md")), $"{id} is written now: its pane needs its Help button");
    }

    [Theory]
    [InlineData("assistant", "local-assistant")]
    [InlineData("preview", "preview")]
    [InlineData("obsidian", "obsidian-addons")]
    [InlineData("deploying", "deploy-tokens")]
    [InlineData("backups", "backups")]
    [InlineData("otherAssistants", "set-up-assistant")]
    [InlineData("general", null)]
    public void EachPaneHasItsOwnPage(string pane, string? id) => Assert.Equal(id, SettingsHelpPages.For(pane)?.Id);

    /// <summary>Every pane the window can show is one the table above was asked about.</summary>
    [Fact]
    public void NoPaneOfTheWindowIsLeftOut()
    {
        string window = Source("SettingsWindow.cs");
        int begins = window.IndexOf("string remembered = section switch", StringComparison.Ordinal);
        Assert.True(begins > 0);
        var names = new List<string>();
        foreach (Match name in Regex.Matches(window[begins..window.IndexOf("};", begins, StringComparison.Ordinal)], "=> \"(\\w+)\"")) names.Add(name.Groups[1].Value);
        names.Sort(StringComparer.Ordinal);
        Assert.Equal(new[] { "assistant", "backups", "deploying", "general", "obsidian", "otherAssistants", "preview" }, names);
        Assert.Contains("ShowTheHelpButton(SettingsHelpPages.For(remembered));", window);
    }

    /// <summary>
    /// One button at a time, at the lower right, under the pane and so after it
    /// for Tab; made by the one place the dialogs' is. A pane with no page has none.
    /// </summary>
    [Fact]
    public void TheButtonIsAtTheLowerRightUnderThePane()
    {
        string window = Source("SettingsWindow.cs");
        Assert.Contains("_helpSlot.Child = page is null ? null : DialogHelp.ButtonFor(page, HelpButtonId);", window);
        Assert.Contains("HorizontalAlignment = HorizontalAlignment.Right,", window);
        Assert.Contains("Grid.SetRow(_helpSlot, 1);", window);
        int pane = window.IndexOf("_frame.Children.Add(_paneSlot);", StringComparison.Ordinal);
        Assert.True(pane > 0 && window.IndexOf("_frame.Children.Add(_helpSlot);", StringComparison.Ordinal) > pane, "Tab would reach Help before the pane");
        Assert.Contains("_navigation.Content = _frame;", window);
    }
}
