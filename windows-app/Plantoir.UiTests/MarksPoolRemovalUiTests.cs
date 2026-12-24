using System.Text;
using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using Plantoir.Core.Models;

namespace Plantoir.UiTests;

/// <summary>
/// Removing a folder in Course Settings, driven through the real interface,
/// and read back off the file the teacher's build will use.
///
/// <para><b>What no unit test here can see.</b>
/// <c>GradedFolderChoicesTests.WhatARemovalDoesToTheMarksPoolMatchesTheContract</c>
/// plays the six contract cases through
/// <c>FolderRemoval.RemoveFolderFromCourse</c>, which proves the RULE. It
/// cannot prove that the gesture a teacher makes reaches that rule: the remove
/// button could be wired to something else, and the write could hold a pool the
/// form invented. That whole path — click, file on disk — is what this drives, and the assertion is the
/// one the rule exists for: a course nobody has asked about marks still has no
/// <c>graded_folders</c> key afterwards.</para>
///
/// <para>Its own fixture rather than <c>CourseFixtures.WriteBoth</c>, for two
/// reasons. The floor that refuses to leave a course with nothing counting for
/// marks would GREY the remove button if the
/// course had only a single inferred marks folder, so this course has two
/// (<c>Tasks</c> and <c>Thinking Tasks</c>) — and the second one is also what
/// makes the never-asked case interesting, since the historical rule counts it
/// and a frozen pool would not. And adding a course to the shared fixture
/// would change what every other suite in this project sees.</para>
///
/// <para>Nothing here previews or schedules anything: the app is driven with
/// <c>--state-dir</c>, and the only writes are to the run's own working folder.
/// See <c>DrivenApp</c> for what a test that drives Preview owes in
/// clean-up (bundle 11).</para>
///
/// <para><b>Mutation-measured 2026-09-18, because a UI test that pins nothing
/// is worse than none.</b> Restoring the pre-fix body in full — the walk taken
/// before the exclusion, materialised over, then <c>RemoveAll</c> — fails this
/// test with <c>graded_folders: ["Thinking Tasks"]</c> written to the file,
/// which is the teacher-visible damage itself. What this test guards is
/// therefore the ORDER reaching the file, not the pool arithmetic: the old
/// arithmetic ALONE, over a correct post-exclusion walk, leaves it green,
/// because <c>InferredPool</c> then returns no name that is no longer among
/// the choices.</para>
///
/// <para><b>That is a limit of this test, not permission to simplify the
/// code.</b> Read <c>FolderRemoval.RemoveFolderFromCourse</c>'s comment on the
/// never-asked guard before touching either half: the guard looks redundant
/// only while the still-offered test and the drop ask with the SAME comparer,
/// and settling <see href="https://github.com/russellgordon/plantoir/issues/172">issue
/// #172</see> the mac's way would make it the only thing standing between a
/// never-asked course and a frozen empty pool. Neither this test nor the
/// contract's six cases would notice.</para>
///
/// <para>Serialised with the other suites that drive the app: two at once would
/// fight over the foreground window.</para>
/// </summary>
[Collection("drives the real app")]
public class MarksPoolRemovalUiTests
{
    private const string Code = "SPH3U";

    /// <summary>
    /// A course that has NEVER been asked about marks — no
    /// <c>graded_folders</c> key at all — with two folders the historical rule
    /// counts.
    /// </summary>
    private static void WriteNeverAskedCourse(string coursesDir) => WriteCourse(coursesDir, _ => { });

    private static void WriteCourse(string coursesDir, Action<JsonObject> more)
    {
        var config = new JsonObject
        {
            ["course_code"] = Code,
            ["course_name"] = "Physics",
            ["shared_folders"] = new JsonArray("Concepts", "Tasks", "Thinking Tasks"),
            ["per_section_folders"] = new JsonArray("All Classes"),
            ["shared_files"] = new JsonArray(),
            ["per_section_files"] = new JsonArray(),
            ["num_sections"] = 1,
            ["section_numbers"] = new JsonArray(1),
        };
        more(config);

        string dir = Path.Combine(coursesDir, Code);
        Directory.CreateDirectory(Path.Combine(dir, "section1"));
        // The folders must EXIST: the marks list is drawn from what is on disk
        // as well as from the lists, and the rule under test re-walks the
        // course after the removal is recorded.
        foreach (var name in config["shared_folders"]!.AsArray())
            Directory.CreateDirectory(Path.Combine(dir, name!.ToString()));
        foreach (var name in config["per_section_folders"]!.AsArray())
            Directory.CreateDirectory(Path.Combine(dir, "section1", name!.ToString()));
        File.WriteAllText(Path.Combine(dir, "section1", "index.md"), $"# {Code}\n", new UTF8Encoding(false));

        File.WriteAllText(Path.Combine(dir, "course_config.json"),
                          config.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }),
                          new UTF8Encoding(false));
    }

    [UiFact]
    public void RemovingAFolderLeavesANeverAskedCourseWithNoMarksPool()
    {
        using var app = new DrivenApp(WriteNeverAskedCourse);
        app.SelectCourse(Code);

        string configPath = Path.Combine(app.WorkspacePath, "courses", Code, "course_config.json");
        string opened = File.ReadAllText(configPath);
        Assert.DoesNotContain("graded_folders", opened);   // the fixture, proved

        // Since #269 the list is a table: select the row, then press − at its
        // lower left (the ids FormBuilders.StringListEditor gives them).
        app.Find("row:Shared folders (all sections):Tasks", "the shared folder Tasks").AsListBoxItem().Select();
        app.Find("remove:Shared folders (all sections)", "− under the shared folders").AsButton().Invoke();

        // Nothing is asked, though the folder counts for marks (#986 f).
        // Read back what was WRITTEN, waiting for it: the write is asynchronous and
        // an immediate read would test the fixture rather than the gesture.
        var written = Retry.WhileNull(() =>
        {
            var parsed = JsonNode.Parse(File.ReadAllText(configPath))!.AsObject();
            return parsed["shared_folders"]!.AsArray()
                       .Any(f => f!.ToString() == "Tasks") ? null : parsed;
        }, TimeSpan.FromSeconds(15), TimeSpan.FromMilliseconds(250)).Result;
        Assert.True(written is not null, "the removal never reached course_config.json");

        // The whole point: no key, rather than a key holding an empty list or
        // the historical rule's answer minus one folder.
        // The message is built from what is THERE — an assertion message that
        // reads the missing key crashes on the passing path, which is how the
        // first version of this test failed.
        Assert.False(written!.ContainsKey("graded_folders"),
            "a removal froze the marks pool on a course that had never been asked: "
            + (written["graded_folders"]?.ToJsonString() ?? "(absent)"));

        // And the removal itself really happened, so the assertion above is not
        // passing because nothing did.
        Assert.Contains("Tasks",
            written["excluded_items"]!["shared"]!.AsArray().Select(n => n!.ToString()));
        Assert.Null(app.OpenDialog());

        // One Undo takes all of it back, and Redo makes it again.
        string removed = File.ReadAllText(configPath);
        EndToEnd.PressMenuBarItem(app, "Edit", "editUndo");
        Assert.True(Retry.WhileFalse(() => Holds(configPath, opened), TimeSpan.FromSeconds(15)).Result, "Undo did not give the file back: " + File.ReadAllText(configPath));
        app.Find("row:Shared folders (all sections):Tasks", "Tasks, back in the list");
        EndToEnd.PressMenuBarItem(app, "Edit", "editRedo");
        Assert.True(Retry.WhileFalse(() => Holds(configPath, removed), TimeSpan.FromSeconds(15)).Result, "Redo did not take the folder off again");
        app.AssertAbsent("row:Shared folders (all sections):Tasks", "Tasks after Redo", TimeSpan.FromSeconds(10));
    }

    /// <summary>
    /// #986 f: what the course needs is greyed, − and tick alike, with the
    /// reason on the row's info button; ticking a second folder frees the first.
    /// </summary>
    [UiFact]
    public void TheLastFolderThatCountsForMarksGreysRemoveAndItsTickUntilAnotherIsTicked()
    {
        const string list = "Shared folders (all sections)";
        string tick(string name) => $"member:{GradedFolderRule.ListTitle}:{name}";
        using var app = new DrivenApp(courses => WriteCourse(courses, config =>
        {
            config["graded_folders"] = new JsonArray("Tasks");
            config["include_curriculum_coverage"] = new JsonObject { ["sections"] = new JsonObject { ["section1"] = true } };
        }));
        app.SelectCourse(Code);
        bool RemoveIsLive(string row)
        {
            app.Find($"row:{list}:{row}", row).AsListBoxItem().Select();
            return app.Find("remove:" + list, "−").IsEnabled;
        }
        Assert.False(app.Find("remove:" + list, "− with nothing selected").IsEnabled);
        Assert.True(RemoveIsLive("Concepts"));
        Assert.False(RemoveIsLive("Tasks"));
        app.Find($"row:{list}:Tasks", "Tasks").Focus();
        FlaUI.Core.Input.Keyboard.Type(FlaUI.Core.WindowsAPI.VirtualKeyShort.DELETE);
        FlaUI.Core.Input.Wait.UntilInputIsProcessed();
        Assert.NotNull(app.Find($"row:{list}:Tasks", "Tasks after Delete"));
        Assert.NotNull(app.Find("blockedReason:Tasks", "the info button"));
        Assert.False(app.Find(tick("Tasks"), "the tick of Tasks").IsEnabled);

        app.Find(tick("Concepts"), "the tick of Concepts").AsCheckBox().Toggle();
        Assert.True(Retry.WhileFalse(() => app.Find(tick("Tasks"), "the tick of Tasks").IsEnabled, TimeSpan.FromSeconds(10)).Result,
                    "a second folder ticked did not free the first");
        Assert.True(Retry.WhileFalse(() => RemoveIsLive("Tasks"), TimeSpan.FromSeconds(10)).Result, "− stayed greyed for Tasks");
        app.Find(tick("Concepts"), "the tick of Concepts").AsCheckBox().Toggle();
        Assert.True(Retry.WhileFalse(() => !app.Find(tick("Tasks"), "the tick of Tasks").IsEnabled, TimeSpan.FromSeconds(10)).Result,
                    "the one left was not greyed again");
    }

    /// <summary>
    /// A folder's row, as on the Mac: a double-click opens Rename; its
    /// right-click menu holds Rename… and Remove, without Remove for a folder
    /// the course needs; the Menu key opens it on the row with the keyboard,
    /// and Remove takes that row away though another is selected.
    /// </summary>
    [UiFact]
    public void AFoldersRowHasAMenuAndADoubleClickRenames()
    {
        const string list = "Shared folders (all sections)";
        string rename(string name) => $"rowMenuRename:{list}:{name}";
        string remove(string name) => $"rowMenuRemove:{list}:{name}";
        using var app = new DrivenApp(courses => WriteCourse(courses, config =>
        {
            config["graded_folders"] = new JsonArray("Tasks");
            config["include_curriculum_coverage"] = new JsonObject { ["sections"] = new JsonObject { ["section1"] = true } };
        }));
        app.SelectCourse(Code);
        AutomationElement Row(string name) => app.ShowInCourseSettings($"row:{list}:{name}", name);
        void MenuCloses(string id) => Assert.True(Retry.WhileFalse(() => app.FindOrNull(id, TimeSpan.Zero) is null, TimeSpan.FromSeconds(10)).Result, "the menu stayed open");

        AutomationElement concepts = Row("Concepts");
        app.BringToFront();
        FlaUI.Core.Input.Mouse.DoubleClick(DrivenApp.MiddleOf(concepts, app.Window.BoundingRectangle));
        Assert.Equal("Concepts", app.Find("renameField", "the Rename sheet's box").AsTextBox().Text);
        MenuBar.CloseDialog(app);

        app.RightClickMiddleOf(Row("Tasks"));
        app.Find(rename("Tasks"), "Rename… on the folder the course needs");
        app.AssertAbsent(remove("Tasks"), "Remove on the folder the course needs");
        DrivenApp.PressMenuItem(app.Find(rename("Tasks"), "Rename…"));
        Assert.Equal("Tasks", app.Find("renameField", "the Rename sheet's box").AsTextBox().Text);
        MenuBar.CloseDialog(app);

        Row("Thinking Tasks").AsListBoxItem().Select();
        app.BringToFront();
        Row("Concepts").Focus();
        FlaUI.Core.Input.Keyboard.Type(FlaUI.Core.WindowsAPI.VirtualKeyShort.APPS);
        app.Find(rename("Concepts"), "Rename… from the Menu key");
        DrivenApp.PressMenuItem(app.Find(remove("Concepts"), "Remove from the Menu key"));
        MenuCloses(remove("Concepts"));
        string configPath = Path.Combine(app.WorkspacePath, "courses", Code, "course_config.json");
        string Listed()
        {
            try { return JsonNode.Parse(File.ReadAllText(configPath))!["shared_folders"]!.ToJsonString(); }
            catch (Exception error) when (error is IOException or System.Text.Json.JsonException) { return "not readable now"; }
        }
        Assert.True(Retry.WhileFalse(() => Listed() == """["Tasks","Thinking Tasks"]""", TimeSpan.FromSeconds(15)).Result, "after Remove the file lists " + Listed());
        // The keyboard stays in the table, on a row that is still there,
        // looked at once the change is written: the form has been drawn again by then.
        Assert.True(Retry.WhileFalse(() => app.Window.Automation.FocusedElement()?.Properties.AutomationId.ValueOrDefault is { } at && at.StartsWith("row:" + list + ":", StringComparison.Ordinal),
                                     TimeSpan.FromSeconds(10)).Result, "after Remove the keyboard is on no row of the table");
    }

    /// <summary>The same settings, however Undo spells the lines it puts back; false while a write holds the file.</summary>
    private static bool Holds(string path, string settings)
    {
        try { return JsonNode.DeepEquals(JsonNode.Parse(File.ReadAllText(path)), JsonNode.Parse(settings)); }
        catch (Exception error) when (error is IOException or System.Text.Json.JsonException) { return false; }
    }
}
