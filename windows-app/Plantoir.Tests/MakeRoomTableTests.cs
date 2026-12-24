using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Mcp;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// Make Room for Classes… as a table (#1151; the mac's
/// <c>MakeRoomTableTests</c>): every page it would change is one row, under
/// the name it has now. The cases are <c>class-planning.json</c> →
/// <c>insertion.table</c>, each through the real planner and the menu's
/// server, on a course built on disk.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class MakeRoomTableTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private readonly List<string> _folders = new();

    // ---- Computed properties -------------------------------------------------------

    private static JsonNode Rule => ContractLoader.LoadJson("class-planning.json")["insertion"]!["table"]!;

    // ---- Functions -----------------------------------------------------------------

    public void Dispose()
    {
        foreach (string folder in _folders)
        {
            try { Directory.Delete(folder, recursive: true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    /// <summary>What a surface's server answers to the plan of a case.</summary>
    private AssistToolAnswer Plan(JsonNode c, AssistSurface surface)
    {
        var naming = ClassPlanningContractTests.NamingOf(c, "word");
        string folder = Directory.CreateTempSubdirectory("make-room-table").FullName;
        _folders.Add(folder);
        var timetable = c["timetable"]!.AsArray().Select(date => DateOnly.Parse(date!.ToString())).ToList();
        ClassPlanningContractTests.ScratchCourse(folder, naming, c["existingClasses"]!.AsArray(), timetable);
        foreach (var page in c["existingClasses"]!.AsArray())
        {
            if (page!["body"] is not { } body) continue;
            File.AppendAllText(Path.Combine(folder, "courses", "ICS3U", "section1", "All Classes", page["title"] + ".md"), "\n" + body + "\n");
        }
        var tools = new PlantoirTools(new AssistWorkspace(folder, new FakeLauncher()) { Surface = surface });
        int unit = naming.IsNumbered ? 1 : c["insertAtUnit"]!.GetValue<int>();
        int day = (naming.IsNumbered ? c["insertAtNumber"] : c["insertAtDay"])!.GetValue<int>();
        var answer = tools.PlanMakeRoomForClasses("ICS3U", 1, unit, day, c["count"]!.GetValue<int>());
        return AssistToolAnswer.FromResult(answer.Detail(), answer.Meta);
    }

    /// <summary>
    /// Every case: the sentences above, each row in the order the table opens
    /// in, and the line under it or none. MUST FAIL with a renamed page's
    /// move a row of its own, a page under its new name, or a line for no links.
    /// </summary>
    [Fact]
    public void EveryCaseIsDrawnAsTheContractSays()
    {
        var cases = Rule["cases"]!.AsArray();
        Assert.True(cases.Count >= 8, $"insertion.table lost cases: {cases.Count}");
        foreach (var c in cases)
        {
            string name = c!["name"]!.ToString();
            AssistToolAnswer plan = Plan(c, AssistSurface.Menu);
            if (c["expectNoTable"]?.GetValue<bool>() == true)
            {
                Assert.False(plan.IsPlan, name);
                Assert.True(plan.ReDateTable is null, name);
                Assert.StartsWith("Nothing would change in ICS3U Section 1.", plan.Summary);
                continue;
            }
            Assert.True(plan.IsPlan, $"{name}: {plan.Summary}");
            Assert.True(plan.ReDateTable is not null, name);
            ReDateTable table = plan.ReDateTable!;
            var above = c["expectAbove"]!.AsArray().Select(sentence => sentence!.ToString()).ToList();
            var expected = c["expectRows"]!.AsArray()
                .Select(row => string.Join(" | ", row!.AsArray().Select(cell => cell!.ToString()))).ToList();
            var drawn = table.Rows.Select(row => string.Join(" | ", row.Title, row.DateNow, row.NewDate, row.Why)).ToList();
            Assert.Equal(above, table.Sentences);
            Assert.Equal(expected, drawn);
            Assert.Equal(c["expectUnder"]?.ToString() ?? "", table.Note);
            Assert.Equal(table.Rows, ReDateTableOrder.Sorted(table.Rows, ReDateTableOrder.Opening.Column, ReDateTableOrder.Opening.Ascending));
            Assert.Empty(plan.OtherChanges);
        }
    }

    /// <summary>The four headings, the last What changes; Re-date's stays Why. MUST FAIL with the heading lost on the way to the window.</summary>
    [Fact]
    public void TheHeadingsAreTheContracts()
    {
        var wording = ContractLoader.LoadJson("assist-wording.json")["wording"]!;
        var headings = Rule["columns"]!.AsArray().Select(key => wording[key!.ToString()]!.ToString()).ToList();
        ReDateTable table = Plan(Rule["cases"]![0]!, AssistSurface.Menu).ReDateTable!;
        Assert.Equal(new[] { AssistWording.MenuPlanPageColumn, AssistWording.MenuDateNowColumn, AssistWording.MenuNewDateColumn, table.LastHeading }, headings);
        Assert.Equal(AssistWording.MenuWhyColumn, new ReDateTable([], [], "").LastHeading);
        Assert.NotEqual(table, table with { SaysWhatChanges = false });
    }

    /// <summary>The new page's words, about 236 wide, fit What changes at every dialog width, and the columns fill the table. MUST FAIL with Re-date's widths.</summary>
    [Fact]
    public void WhatChangesHasRoomForTheNewPagesWords()
    {
        foreach (double width in new[] { 680.0, 800, 980 })
        {
            var (page, date, changes) = PageTableLayout.ReDateColumns(width, saysWhatChanges: true);
            Assert.True(changes >= 245, $"What changes is {changes} wide at {width}");
            Assert.Equal(PageTableLayout.CellsWidth(width), page + 2 * date + changes + 3 * PageTableLayout.ColumnSpacing, 3);
        }
    }

    /// <summary>An assistant, in the window or outside, is sent no rows, and reads the same card. MUST FAIL with the rows sent to every surface.</summary>
    [Fact]
    public void OnlyTheMenuIsGivenTheTable()
    {
        JsonNode c = Rule["cases"]![0]!;
        string card = Plan(c, AssistSurface.Menu).Summary;
        foreach (AssistSurface surface in new[] { AssistSurface.LocalWindow, AssistSurface.Outside })
        {
            AssistToolAnswer plan = Plan(c, surface);
            Assert.True(plan.IsPlan);
            Assert.Null(plan.ReDateTable);
            Assert.Equal(card, plan.Summary);
        }
    }

    /// <summary>A long plan has every row; the card stops at ten. MUST FAIL with the rows cut short.</summary>
    [Fact]
    public void EveryPageHasARow()
    {
        var first = new DateOnly(2026, 9, 8);
        var classes = new JsonArray();
        var days = new JsonArray();
        for (int day = 1; day <= 30; day++)
        {
            string date = DateText.Iso(first.AddDays(day - 1));
            classes.Add(new JsonObject { ["title"] = $"Unit 1, Day {day}", ["date"] = date });
            days.Add(date);
        }
        days.Add(DateText.Iso(first.AddDays(30)));
        var c = new JsonObject { ["existingClasses"] = classes, ["timetable"] = days, ["insertAtUnit"] = 1, ["insertAtDay"] = 1, ["count"] = 1 };
        Assert.Equal(31, Plan(c, AssistSurface.Menu).ReDateTable!.Rows.Count);
    }
}
