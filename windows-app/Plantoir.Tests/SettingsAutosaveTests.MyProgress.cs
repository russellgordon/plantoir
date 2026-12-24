using System.Text.Json.Nodes;
using Newtonsoft.Json.Linq;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #595: "My progress" in Course Settings, the list of headings over the real
/// autosave and the real write (<c>shared-rules.json</c> →
/// <c>myProgress.settings</c>).
/// </summary>
public sealed partial class SettingsAutosaveTests
{
    // ---- Computed properties -------------------------------------------------------

    private static JsonNode ProgressRule => ContractLoader.LoadJson("shared-rules.json")["myProgress"]!["settings"]!;

    private const string Headings = SuccessCriteriaHeadingsList.Key;

    // ---- Functions -----------------------------------------------------------------

    private static List<string> Words(JsonNode? list) => list is null ? new List<string>() : list.AsArray().Select(one => one!.ToString()).ToList();

    private SuccessCriteriaHeadingsList OpenTheList(JsonNode? before)
    {
        var file = new JObject();
        if (before is not null) file[Headings] = Token(before);
        Open(file);
        return ListOf(_course, _autosave);
    }

    private static SuccessCriteriaHeadingsList ListOf(Course course, SettingsAutosave autosave) => new(() => course.Configuration, autosave);

    private SuccessCriteriaHeadingsList OpenTheList(params string[] before) => OpenTheList(new JsonArray(before.Select(one => (JsonNode)one).ToArray()));

    /// <summary>Types in the row that is highlighted and open.</summary>
    private static void TypeHeading(SuccessCriteriaHeadingsList list, string text) => list.Type(text, list.Current!.Id);

    private static void Begin(SuccessCriteriaHeadingsList list, JsonNode one)
    {
        if (one["add"] is { } added)
        {
            list.Add();
            TypeHeading(list, added.ToString());
        }
        else if (one["rename"] is { } renamed)
        {
            list.Rename(renamed[0]!.ToString());
            TypeHeading(list, renamed[1]!.ToString());
        }
    }

    private static IEnumerable<string> Ids(JsonNode? rows) => Words(rows).Select(SuccessCriteriaHeadingsList.RowIdOf);

    private static string Said(IEnumerable<string> words) => string.Join("|", words);

    private static string Stored(JToken? value) => value?.ToString(Newtonsoft.Json.Formatting.None) ?? "absent";

    // ---- The rules -----------------------------------------------------------------

    [Fact]
    public void WhatIsTheSameHeadingAndTheOrderAreTheContracts()
    {
        var wrong = new List<string>();
        foreach (JsonNode? one in ContractLoader.LoadJson("shared-rules.json")["myProgress"]!["headings"]!["cases"]!.AsArray())
        {
            List<string> headings = one!["headings"] is { } named ? Words(named) : CourseConfiguration.DefaultSuccessCriteriaHeadings.ToList();
            bool counts = SuccessCriteriaHeadings.OtherRowRepeatedBy(one["heading"]!.ToString(), null, headings) is not null;
            if (counts != (bool)one["counts"]!) wrong.Add(one.ToJsonString());
        }
        foreach (JsonNode? one in ProgressRule["order"]!["cases"]!.AsArray())
        {
            string order = Said(SuccessCriteriaHeadings.InOrder(Words(one!["headings"])));
            if (order != Said(Words(one["inOrder"]))) wrong.Add($"{one["name"]}: {order}");
        }
        Assert.True(wrong.Count == 0, string.Join(" ; ", wrong));
    }

    /// <summary><c>cases</c>: one whole action, what is then in the file, shown, selected and marked.</summary>
    [Fact]
    public async Task EveryActionOnTheHeadingsLeavesWhatTheContractSays()
    {
        var wrong = new List<string>();
        foreach (JsonNode? one in ProgressRule["cases"]!.AsArray())
        {
            SuccessCriteriaHeadingsList list = OpenTheList(one!["before"]);
            int steps = Steps().Count;
            await InTheWindow(() =>
            {
                Begin(list, one);
                if (one["remove"] is { } removed)
                {
                    list.Select(Ids(removed));
                    list.RemoveSelected();
                }
                else list.EndEdit(list.Current!.Id);
            });
            string expected = Stored(one["after"] is { } after ? Token(after) : null);
            bool changes = expected != Stored(one["before"] is { } before ? Token(before) : null);
            IReadOnlyList<SuccessCriteriaHeadingsList.Row> rows = list.Rows();
            string seen = $"file {Stored(OnDisk()[Headings])}, steps {Steps().Count - steps}, shown {Said(rows.Select(row => row.Name))}, "
                          + $"grey {rows.All(row => row.IsPlaceholder)}, selected {Said(list.Selected.Order())}, marked {Said(list.RepeatedHeadings)}";
            string wanted = $"file {expected}, steps {(changes ? 1 : 0)}, shown {Said(Words(one["shown"]))}, "
                            + $"grey {(bool)one["placeholders"]!}, selected {Said(Words(one["selected"]).Order())}, marked {one["marked"]?.ToString() ?? ""}";
            if (seen != wanted) wrong.Add($"{one["name"]}: {seen}; not {wanted}");
        }
        Assert.True(wrong.Count == 0, string.Join(" ; ", wrong));
    }

    /// <summary><c>whileTypingCases</c>: a row is being typed in, and one thing happens.</summary>
    [Fact]
    public async Task WhatHappensWhileAHeadingIsTypedLeavesWhatTheContractSays()
    {
        var wrong = new List<string>();
        foreach (JsonNode? one in ProgressRule["whileTypingCases"]!.AsArray())
        {
            SuccessCriteriaHeadingsList list = OpenTheList(one!["before"]);
            SuccessCriteriaHeadingsList? other = null;
            await InTheWindow(() =>
            {
                Begin(list, one);
                string typing = list.Current!.Id;
                if (one["returnFirst"] is not null) list.EndEdit(typing);
                if (one["clickFirst"] is { } first) list.Select(Ids(first));
                switch (one["then"]!.ToString())
                {
                    case "escape": list.CancelEdit(typing); break;
                    case "minus": list.RemoveSelected(); break;
                    case "click": list.Select(Ids(one["rows"])); break;
                    case "menuRemove": list.RemoveFromTheRowMenu(Words(one["rows"])); break;
                    case "plus": list.Add(); break;
                    case "menuRename": list.Rename(Words(one["rows"]).Single()); break;
                    case "type": list.EndEdit(typing); list.Type(one["typed"]!.ToString(), typing); break;
                    case "switchOff": list.FinishTheRowBeingTyped(); break;
                    case "goesAway": list.CloseEveryRow(); break;
                    case "anotherCourse":
                        list.CloseEveryRow();
                        var course = new Course("ICS3U", CourseFolder, CourseConfiguration.FromDictionary(new JObject { [Headings] = Token(one["rows"]) }));
                        other = ListOf(course, _autosave);
                        list.Type("late", typing);
                        list.CancelEdit(typing);
                        break;
                    default: throw new InvalidOperationException("a thing this runner does not know: " + one["then"]);
                }
                if (one["finishes"] is { } finished)
                {
                    TypeHeading(list, finished.ToString());
                    list.EndEdit(list.Current!.Id);
                }
            });
            // The settings, not the file: a row being typed in is not written yet.
            string? nowTyping = one["nowTyping"]?.ToString();
            var waiting = list.OpenRows.Where(row => row.Repeats is not null && (nowTyping is null || row.Id != (list.Current ?? row).Id)).Select(row => row.Text);
            string? inTheBox = nowTyping is null ? null : (list.Current ?? list.OpenRows.LastOrDefault())?.Text;
            var selected = other is null ? list.Selected.Order() : other.Selected.Order();
            string seen = $"{Stored(Values[Headings])}, selected {Said(selected)}, typing {inTheBox ?? (list.RowBeingTyped is null ? "none" : "a row")}, "
                          + $"marked {Said(list.RepeatedHeadings)}, waiting {Said(waiting)}";
            string wanted = $"{Stored(one["after"] is { } after ? Token(after) : null)}, selected {Said(Words(one["selected"]).Order())}, typing {nowTyping ?? "none"}, "
                            + $"marked {one["marked"]?.ToString() ?? ""}, waiting {Said(Words(one["waiting"]))}";
            if (seen != wanted) wrong.Add($"{one["name"]}: {seen}; not {wanted}");
            if (list.RowBeingTyped is null && Stored(OnDisk()[Headings]) != Stored(Values[Headings])) wrong.Add($"{one["name"]}: not written, {Stored(OnDisk()[Headings])}");
            if (other is not null && Said(other.Rows().Select(row => row.Name)) != Said(Words(one["rows"]))) wrong.Add($"{one["name"]}: the other course changed");
        }
        Assert.True(wrong.Count == 0, string.Join(" ; ", wrong));
    }

    // ---- When it is written ----------------------------------------------------------

    /// <summary>Ruling 207, 1a: the removal is a step while the marked row waits, and the row saved because of it is the next one.</summary>
    [Fact]
    public async Task AMarkedRowWaitsWhileAnotherIsRemovedAndIsSavedAsAStepOfItsOwn()
    {
        SuccessCriteriaHeadingsList list = OpenTheList("A", "B", "C");
        await InTheWindow(() => { list.Rename("A"); TypeHeading(list, "b"); list.EndEdit(list.Current!.Id); });
        Assert.Empty(Steps());

        await InTheWindow(() => { list.Select(Ids(new JsonArray("C"))); list.RemoveSelected(); });
        Assert.Single(Steps());
        Assert.Equal("""["A","B"]""", Stored(OnDisk()[Headings]));
        Assert.Equal("b", list.OpenRows.Single().Text);

        await InTheWindow(() => { list.Select(Ids(new JsonArray("B"))); list.RemoveSelected(); });
        Assert.Equal(3, Steps().Count);
        Assert.Equal("""["b"]""", Stored(OnDisk()[Headings]));
        Assert.Empty(list.OpenRows);
        Assert.Equal(UndoOutcomeKind.Undone, Door().Undo().Kind);
        Assert.Equal("""["A"]""", Stored(OnDisk()[Headings]));
    }

    /// <summary>Nothing is written at a keystroke or beside another setting's change; switching app writes what is typed, and Escape then puts it back.</summary>
    [Fact]
    public async Task AHeadingIsWrittenOnlyWhenItsEditEndsOrPlantoirLeavesTheFront()
    {
        SuccessCriteriaHeadingsList list = OpenTheList((JsonNode?)null);
        await InTheWindow(() => { list.Add(); TypeHeading(list, "I can"); Set("show_reading_time", true); });
        Assert.Null(OnDisk()[Headings]);
        Assert.Single(Steps());

        await InTheWindow(() => _autosave.EveryEditEnded());
        Assert.Equal("""["I can"]""", Stored(OnDisk()[Headings]));
        Assert.Equal("I can", list.RowBeingTyped!.Text);

        await InTheWindow(() => list.CancelEdit(list.RowBeingTyped!.Id));
        Assert.Null(OnDisk()[Headings]);
        Assert.Equal(3, Steps().Count);
        Assert.True(list.ShowsPlaceholders);
    }

    /// <summary>What an Undo brings back is selected, and a marked row that repeats nothing after it is saved.</summary>
    [Fact]
    public async Task AnUndoSelectsWhatCameBackAndAsksTheMarkedRowsAgain()
    {
        SuccessCriteriaHeadingsList list = OpenTheList("A", "B", "C");
        void ReadAgain()
        {
            Assert.True(_course.Configuration.RereadIfNothingUnsaved(ConfigPath));
            list.SettingsWereReadAgain();
            _autosave.SettingsWereReadAgain();
        }
        await InTheWindow(() => { list.Select(Ids(new JsonArray("A", "C"))); list.RemoveSelected(); });
        Assert.Equal(UndoOutcomeKind.Undone, Door().Undo().Kind);
        await InTheWindow(ReadAgain);
        Assert.Equal("A|C", Said(list.Selected.Order()));

        // D is added; a new row repeats it; Undo takes D away.
        await InTheWindow(() => { list.Add(); TypeHeading(list, "D"); list.EndEdit(list.Current!.Id); });
        await InTheWindow(() => { list.Add(); TypeHeading(list, "d:"); list.EndEdit(list.Current!.Id); });
        Assert.Equal("D", Said(list.RepeatedHeadings));
        Assert.Equal(UndoOutcomeKind.Undone, Door().Undo().Kind);
        await InTheWindow(ReadAgain);
        Assert.Empty(list.OpenRows);
        Assert.Equal("""["A","B","C","d:"]""", Stored(OnDisk()[Headings]));
    }

    /// <summary>The course read again whole: a marked row waits on in the new page's list.</summary>
    [Fact]
    public async Task AMarkedRowIsHandedToThePageThatTakesThisOnesPlace()
    {
        SuccessCriteriaHeadingsList earlier = OpenTheList("A", "B");
        await InTheWindow(() => { earlier.Rename("A"); TypeHeading(earlier, "b"); earlier.EndEdit(earlier.Current!.Id); });
        SuccessCriteriaHeadingsList now = ListOf(_course, _autosave);
        await InTheWindow(() => now.TakeTheMarkedRowsOf(earlier));
        Assert.Equal("b", now.OpenRows.Single().Text);
        Assert.Equal("B", Said(now.RepeatedHeadings));
    }

    // ---- The settings and the page ---------------------------------------------------

    [Fact]
    public async Task TheSwitchWritesOneBooleanAndTheDefaultsAreNeverTheTeachersOwn()
    {
        Open(new JObject { ["include_my_progress"] = new JObject { ["sections"] = new JObject { ["section1"] = false } } });
        Assert.False(_course.Configuration.IncludesMyProgress(1));
        Assert.Empty(_course.Configuration.OwnSuccessCriteriaHeadings);
        await InTheWindow(() => { _course.Configuration.SetIncludesMyProgress(true); _autosave.ValuesChanged(); });
        Assert.Equal("true", Stored(OnDisk()["include_my_progress"]));
        Assert.Null(OnDisk()[Headings]);
        Assert.Single(Steps());
    }

    [Fact]
    public void ThePageHasMyProgressRightAfterMarksAndEndsItsEditsAsItGoes()
    {
        int marks = View.IndexOf("SectionHeaderWithCaption(\"Marks\"", StringComparison.Ordinal);
        int progress = View.IndexOf("SectionHeaderWithCaption(CourseSettingsWording.MyProgressHeader", StringComparison.Ordinal);
        int sections = View.IndexOf("        BuildSectionSettings();", StringComparison.Ordinal);
        Assert.True(marks > 0 && marks < progress && progress < sections);
        Assert.Contains("_headings.CloseEveryRow();\n        _autosave.EveryFieldWasLeft();", View);
        Assert.Contains("_headings.TakeTheMarkedRowsOf(earlier._headings);", View);
        Assert.Contains("_headings.SettingsWereReadAgain();", View);
        // A press on − leaves the keyboard in the row, or the click would end the edit first.
        Assert.Contains("AllowFocusOnInteraction = false,", AppSource("Views", "MyProgressSettingsView.cs"));
    }
}
