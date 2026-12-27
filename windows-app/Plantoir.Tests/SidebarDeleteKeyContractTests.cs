using System.Text.Json.Nodes;
using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// <c>contracts/shared-rules.json</c> → <c>sidebarDeleteKey</c> (#491 items 5–6,
/// the mac's #457): the Delete key runs the menu item the row names, under that
/// item's own enablement. The − button follows the same rule for removal only,
/// and its enablement is pinned against every <c>subjectMenus</c> case whose row
/// is a course, a section or a group — so a reference SECTION (whose cases withhold
/// removeSection, <c>interface.whatIsWithheld</c>) greys it, which before #491
/// removed the whole course instead.
/// </summary>
public class SidebarDeleteKeyContractTests
{
    private static JsonNode Rule => ContractLoader.LoadJson("shared-rules.json")["sidebarDeleteKey"]!;

    private static SubjectMenuRules.Row RowNamed(string name) =>
        Enum.GetValues<SubjectMenuRules.Row>().Single(row => SubjectMenuRules.ContractName(row) == name);

    [Fact]
    public void EveryRowRunsTheItemTheContractNames()
    {
        var cases = Rule["cases"]!.AsArray().Select(c => c!).ToList();
        Assert.Equal(9, cases.Count);
        foreach (var c in cases)
        {
            var row = RowNamed(c["row"]!.ToString());
            string? expected = c["item"]?.ToString();
            var actual = SidebarDeleteKey.ItemFor(row);
            Assert.Equal(expected, actual is { } item ? SubjectMenuRules.ContractName(item) : null);
        }
        // Every row kind is a case: nothing here the contract does not decide.
        Assert.Equal(Enum.GetValues<SubjectMenuRules.Row>().Select(SubjectMenuRules.ContractName).OrderBy(n => n),
                     cases.Select(c => c["row"]!.ToString()).OrderBy(n => n));
    }

    [Fact]
    public void WhatWasRejected_IsWrittenDown() =>
        Assert.NotEmpty(Rule["rejected"]!.AsArray());

    private static JsonArray CasesOf(string rule) => Rule[rule]!["cases"]!.AsArray();

    /// <summary>The item the contract gives the − button, by kind of row.</summary>
    private static Dictionary<SubjectMenuRules.Row, string?> MinusItems() =>
        CasesOf("minusButton").ToDictionary(c => RowNamed(c!["row"]!.ToString()), c => c!["item"]?.ToString());

    /// <summary>Ruling 213.9: the − button removes a group too; a backup and an archive never. One case for each kind of row.</summary>
    [Fact]
    public void TheMinusButton_RunsTheItemTheContractNames()
    {
        var items = MinusItems();
        Assert.Equal(Enum.GetValues<SubjectMenuRules.Row>().OrderBy(row => row), items.Keys.OrderBy(row => row));
        foreach (var (row, expected) in items)
            Assert.Equal(expected, SidebarDeleteKey.MinusButtonItem(row) is { } item ? SubjectMenuRules.ContractName(item) : null);
    }

    /// <summary>The button's tooltip and its accessible name are the contract's words.</summary>
    [Fact]
    public void TheMinusButton_SaysTheContractsWords()
    {
        string help = Rule["minusButton"]!["help"]!.ToString();
        string pane = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "SidebarPane.xaml"));
        Assert.Contains($"ToolTipService.ToolTip=\"{help}\"", pane);
        Assert.Contains($"AutomationProperties.Name=\"{help}\"", pane);
    }

    /// <summary>Ruling 213.8: F2 opens Rename Group… on a group, and what it is beside is greyed where it does nothing.</summary>
    [Fact]
    public void TheRenameKey_RunsTheItemTheContractNames()
    {
        Assert.Equal("F2", Rule["renameKey"]!["keys"]!["windows"]!.ToString());
        foreach (var c in CasesOf("renameKey").Select(c => c!.AsObject()))
        {
            var situation = new SubjectMenuRules.Situation
            {
                HasFolder = true,
                Row = RowNamed(c["row"]!.ToString()),
                KeptForReference = c["keptForReference"]?.GetValue<bool>() ?? false,
                GroupKind = c["groupKind"] is { } named
                    ? Enum.GetValues<SubjectMenuRules.GroupKind>().Single(kind => SubjectMenuRules.ContractName(kind) == named.ToString())
                    : SubjectMenuRules.GroupKind.None,
            };
            string? expected = (c.ContainsKey("itemOnWindows") ? c["itemOnWindows"] : c["item"])?.ToString();
            var item = SidebarDeleteKey.RenameKeyItem(situation.Row);
            Assert.True(expected == (SubjectMenuRules.Enabled(situation).Contains(item) ? SubjectMenuRules.ContractName(item) : null), c["why"]!.ToString());
        }
    }

    /// <summary>The − button is enabled exactly when the menu's removal item is, on every course, section and group case, and never for a row that is not in the list.</summary>
    [Fact]
    public void TheMinusButton_FollowsTheMenusRemoval()
    {
        int checkedCases = 0;
        foreach (var c in SubjectMenusContractTests.Rule["cases"]!.AsArray().Select(c => c!))
        {
            // A situation this app cannot be in yet is held open by name (#889).
            if (!SubjectMenusContractTests.CanBeIn(c["situation"]!.AsObject())) continue;
            var situation = SubjectMenusContractTests.Situation(c["situation"]!.AsObject());
            if (situation.Row is not (SubjectMenuRules.Row.Course or SubjectMenuRules.Row.Section or SubjectMenuRules.Row.ReferenceGroup)) continue;
            string item = MinusItems()[situation.Row]!;
            bool expected = c["enabled"]!.AsArray().Any(n => n!.ToString() == item);
            Assert.True(expected == SidebarDeleteKey.MinusButtonIsEnabled(situation, rowIsInTheList: true), $"{c["why"]}: − should be {(expected ? "enabled" : "greyed")}");
            Assert.False(SidebarDeleteKey.MinusButtonIsEnabled(situation, rowIsInTheList: false), $"{c["why"]}: − acts on a row that is not in the list");
            checkedCases++;
        }
        Assert.True(checkedCases >= 10, $"only {checkedCases} course, section and group cases");
    }

    [Theory]
    [InlineData(SubjectMenuRules.Row.Backup)]
    [InlineData(SubjectMenuRules.Row.Archived)]
    [InlineData(SubjectMenuRules.Row.ArchivedGroup)]
    [InlineData(SubjectMenuRules.Row.ArchivedSection)]
    [InlineData(SubjectMenuRules.Row.AllBackups)]
    [InlineData(SubjectMenuRules.Row.None)]
    public void TheMinusButton_NeverDeletes(SubjectMenuRules.Row row)
    {
        Assert.Null(SidebarDeleteKey.MinusButtonItem(row));
        Assert.False(SidebarDeleteKey.MinusButtonIsEnabled(new SubjectMenuRules.Situation { HasFolder = true, Row = row }, rowIsInTheList: true));
    }

    [Fact]
    public void RowOf_ReadsTheSelection()
    {
        Assert.Equal(SubjectMenuRules.Row.Course, SidebarDeleteKey.RowOf(new SidebarSelection.CourseItem("ICS3U"), false));
        Assert.Equal(SubjectMenuRules.Row.Section, SidebarDeleteKey.RowOf(new SidebarSelection.SectionItem("ICS3U", 2), false));
        Assert.Equal(SubjectMenuRules.Row.Backup, SidebarDeleteKey.RowOf(new SidebarSelection.BackupEntry("b"), false));
        Assert.Equal(SubjectMenuRules.Row.Archived, SidebarDeleteKey.RowOf(new SidebarSelection.ArchivedEntry("a"), false));
        Assert.Equal(SubjectMenuRules.Row.ReferenceGroup, SidebarDeleteKey.RowOf(new SidebarSelection.ReferenceGroup("made-g-1"), false));
        Assert.Equal(SubjectMenuRules.Row.ArchivedGroup, SidebarDeleteKey.RowOf(new SidebarSelection.ArchivedGroup("g-1"), false));
        Assert.Equal(SubjectMenuRules.Row.ArchivedSection, SidebarDeleteKey.RowOf(new SidebarSelection.ArchivedSection("a.zip", 2), false));
        Assert.Equal(SubjectMenuRules.Row.AllBackups, SidebarDeleteKey.RowOf(null, true));
        Assert.Equal(SubjectMenuRules.Row.None, SidebarDeleteKey.RowOf(null, false));
    }
}
