using System.Text;
using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using Plantoir.Core.Models;

namespace Plantoir.UiTests;

/// <summary>
/// A course kept for reference, through the real window (#241): what is
/// WITHHELD is absent (not disabled), the summary replaces the settings form,
/// the calm note comes before Obsidian, the pages are LOCKED on disk, Keep a
/// Copy for Reference… makes one (a second for the same year is
/// <see cref="ReferenceNameTakenUiTests"/>'), and a reference course is never a place Copy a Page puts
/// anything. The marked course is made by writing its settings; the app locks
/// it when it reads the folder, as it does every reference course.
/// </summary>
[Collection("drives the real app")]
public class ReferenceCourseUiTests
{
    private const string Folder = "ICS3U-2025";

    private readonly Xunit.Abstractions.ITestOutputHelper _output;
    public ReferenceCourseUiTests(Xunit.Abstractions.ITestOutputHelper output) => _output = output;

    internal static void WriteCourses(string coursesDir)
    {
        foreach (var (folder, config) in new[]
                 {
                     ("ICS3U", new JsonObject { ["course_code"] = "ICS3U", ["course_name"] = "Computer Science" }),
                     (Folder, new JsonObject
                     {
                         ["course_code"] = "ICS3U", ["course_name"] = "Computer Science",
                         ["kept_for_reference"] = true, ["reference_school_year"] = 2025,
                         ["deploy_target"] = "local_folder", ["deploy_folder_path"] = "",
                     }),
                 })
        {
            config["num_sections"] = 1;
            config["section_numbers"] = new JsonArray(1);
            config["shared_folders"] = new JsonArray("Concepts");
            config["per_section_folders"] = new JsonArray();
            config["shared_files"] = new JsonArray();
            config["per_section_files"] = new JsonArray();
            string dir = Path.Combine(coursesDir, folder);
            Directory.CreateDirectory(Path.Combine(dir, "section1"));
            Directory.CreateDirectory(Path.Combine(dir, "Concepts"));
            File.WriteAllText(Path.Combine(dir, "section1", "index.md"), "# Section 1\n", new UTF8Encoding(false));
            // A page in a shared folder, so Copy a Page has something to offer
            // and its answer about DESTINATIONS is the one being asked.
            File.WriteAllText(Path.Combine(dir, "Concepts", "Recursion.md"), "---\ntitle: Recursion\n---\nBody\n", new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(dir, "course_config.json"), config.ToJsonString(), new UTF8Encoding(false));
        }
    }

    private static string NeverDeployed() =>
        EndToEnd.Say(EndToEnd.ReferenceWording["neverDeployed"]!, ("course", "ICS3U"));

    private static void Click(DrivenApp app, string automationId, string describedAs) =>
        app.ClickOnceShown(automationId, describedAs);

    [UiFact]
    public void AReferenceCourseHasNoDeployButtonAndNoRepairButton()
    {
        using var app = new DrivenApp(WriteCourses);

        Click(app, "sidebar-" + Folder, "the reference course's row");
        var summary = app.Find("referenceSummary", "the read-only summary");
        var said = DrivenApp.TextsUnder(summary);
        Assert.Contains(NeverDeployed(), said);
        Assert.Contains(EndToEnd.ReferenceWording["pagesAreLocked"]!.ToString(), said);   // it says so
        app.AssertAbsent("courseSettingsForm", "the Course Settings form");             // the form is not drawn

        app.SelectSection(Folder, 1, shownCode: "ICS3U");
        // "deployButton", the id the XAML sets — before bundle 11 this looked
        // for "DeployButton", which matches nothing, so "absent" passed whether
        // or not the button was drawn.
        app.AssertAbsent("deployButton", "the Deploy button on a reference course");     // ABSENT, not disabled
        Assert.Contains(NeverDeployed(), DrivenApp.TextsUnder(app.Window));

        // And the live course of the same code still has its button.
        app.SelectSection("ICS3U", 1);
        Assert.NotNull(app.FindOrNull("deployButton", DrivenApp.LongEnough));
    }

    [UiFact]
    public void ItsPagesAreLockedOnDiskAndTheLiveCoursesAreNot()
    {
        using var app = new DrivenApp(WriteCourses);
        string kept = Path.Combine(app.WorkspacePath, "courses", Folder, "Concepts", "Recursion.md");
        string live = Path.Combine(app.WorkspacePath, "courses", "ICS3U", "Concepts", "Recursion.md");
        // Locked off the interface's thread when the folder is read, so waited for.
        Assert.True(Retry.WhileFalse(() => EndToEnd.WritingIsRefused(kept), DrivenApp.LongEnough, TimeSpan.FromMilliseconds(500)).Result,
                    $"a page of the reference course could still be written: {kept}");
        Assert.False(EndToEnd.WritingIsRefused(live), "a page of the course being taught was locked");
    }

    [UiFact]
    public void KeepACopyMakesALockedReferenceCourse()
    {
        using var app = new DrivenApp(WriteCourses);
        var today = DateOnly.FromDateTime(DateTime.Now);

        app.PressRowMenuItem("sidebar-ICS3U", EndToEnd.ReferenceWording["keepACopyMenuItem"]!.ToString());
        var name = Retry.WhileNull(() => app.OpenDialog()?.FindFirstDescendant(cf => cf.ByControlType(ControlType.Edit)),
                                   DrivenApp.LongEnough, TimeSpan.FromMilliseconds(250)).Result
                   ?? throw new Xunit.Sdk.XunitException("Keep a Copy offered no folder name");
        string folder = name.Patterns.Value.Pattern.Value.Value;
        Assert.Equal($"ICS3U-{SchoolYear.StartingYear(today)}", folder);   // referenceCourses.importing.folderNameProduced
        app.Find("PrimaryButton", "Keep a Copy").AsButton().Invoke();

        Assert.NotNull(Retry.WhileNull(() => app.FindOrNull("sidebar-" + folder, TimeSpan.FromSeconds(1)),
                                       TimeSpan.FromSeconds(60), TimeSpan.FromMilliseconds(500)).Result);
        string copy = Path.Combine(app.WorkspacePath, "courses", folder);
        var config = JsonNode.Parse(File.ReadAllText(Path.Combine(copy, "course_config.json")))!;
        Assert.True(config["kept_for_reference"]!.GetValue<bool>());
        Assert.Equal("ICS3U", config["course_code"]!.ToString());
        Assert.True(Retry.WhileFalse(() => EndToEnd.WritingIsRefused(Path.Combine(copy, "Concepts", "Recursion.md")),
                                     DrivenApp.LongEnough, TimeSpan.FromMilliseconds(500)).Result,
                    "the copy's pages are not locked");
        Assert.False(EndToEnd.WritingIsRefused(Path.Combine(app.WorkspacePath, "courses", "ICS3U", "Concepts", "Recursion.md")),
                     "keeping a copy locked the course being taught");
    }

    [UiFact]
    public void AReferenceCourseIsReadByCopyAPageButNeverWrittenTo()
    {
        using var app = new DrivenApp(WriteCourses);
        var wording = EndToEnd.CopyPageWording;

        // From the course being taught: the only other course is kept for
        // reference, so there is nowhere to copy into.
        app.PressRowMenuItem("sidebar-ICS3U", wording["menuItem"]!.ToString());
        string nowhere = wording["thereIsNoCourseToCopyInto"]!.ToString();
        Assert.True(Retry.WhileFalse(() => app.OpenDialog() is { } d && DrivenApp.TextsUnder(d).Contains(nowhere),
                                     DrivenApp.LongEnough, TimeSpan.FromMilliseconds(300)).Result,
                    $"Copy a Page never said \"{nowhere}\"");
        EndToEnd.CloseCopyAPage(app);

        // From the reference course: offered (it only READS the course), and
        // the course being taught is where a page would go.
        app.PressRowMenuItem("sidebar-" + Folder, wording["menuItem"]!.ToString());
        var into = app.Find("copyPageDestination", "Copy into").AsComboBox();
        into.Expand();   // a closed WinUI combo box reports no items
        var offered = Retry.WhileEmpty(() => into.Items, DrivenApp.LongEnough, TimeSpan.FromMilliseconds(250)).Result;
        string[] names = offered?.Select(i => i.Text).ToArray() ?? Array.Empty<string>();
        into.Collapse();
        Assert.Equal(new[] { "ICS3U" }, names);
        // By its documented id only. Runs 17 and 18 of bundle 11 found this
        // Cancel carrying the template's "CloseButton": the app set its id once
        // at Opened, and it did not always stick. Fixed in CopyAPageDialog
        // (re-tagged on every layout pass), so a missing id is a failure again.
        EndToEnd.CloseCopyAPage(app);
    }

    [UiFact]
    public void TheCalmNoteIsShownBeforeObsidianOpens()
    {
        using var app = new DrivenApp(WriteCourses);
        var row = app.Find("sidebar-" + Folder, "the reference course's row");
        app.RightClickMiddleOf(row);
        var desktop = app.Window.Automation.GetDesktop();
        AssertTheMenuIsOpen(desktop);
        // Left out where Obsidian is not installed (#1014).
        var item = desktop.FindFirstDescendant(cf => cf.ByName("Open in Obsidian").And(cf.ByControlType(ControlType.MenuItem)));
        // The withheld items are not in the menu at all.
        foreach (string withheld in new[] { "Rename", "Revise With", "Add Section…", "Keep a Copy for Reference…" })
            Assert.Null(desktop.FindFirstDescendant(cf => cf.ByName(withheld).And(cf.ByControlType(ControlType.MenuItem))));
        // Removing the whole course stays, last (#491 item 6).
        Assert.NotNull(desktop.FindFirstDescendant(cf => cf.ByName("Remove Course").And(cf.ByControlType(ControlType.MenuItem))));
        if (item is null)
        {
            Keyboard.Type(FlaUI.Core.WindowsAPI.VirtualKeyShort.ESCAPE);
            return;   // no Obsidian on this machine: the note is reached only through it
        }
        DrivenApp.PressMenuItem(item);
        var note = app.FindOrNull("referenceCalmNote", TimeSpan.FromSeconds(5))
                   ?? Retry.WhileNull(() => desktop.FindFirstDescendant(cf => cf.ByName("About this course’s pages")),
                       DrivenApp.LongEnough, TimeSpan.FromMilliseconds(200)).Result;
        Assert.NotNull(note);
        var cancel = desktop.FindFirstDescendant(cf => cf.ByName("Cancel").And(cf.ByControlType(ControlType.Button)));
        cancel?.AsButton().Invoke();
    }

    /// <summary>
    /// Open in Obsidian locks the pages again FIRST (#491 item 4): a page
    /// unlocked since the folder was read is locked before anything opens, and
    /// the trail says so. Never launches Obsidian — the line is written before
    /// the calm note, and the note is cancelled. Returns early where Obsidian is
    /// not installed, as the test above does (the route is reached only
    /// through it).
    /// </summary>
    [UiFact]
    public void OpenInObsidianLocksAnUnlockedPageAgainFirst()
    {
        using var app = new DrivenApp(WriteCourses);
        string kept = Path.Combine(app.WorkspacePath, "courses", Folder, "Concepts", "Recursion.md");
        Assert.True(Retry.WhileFalse(() => EndToEnd.WritingIsRefused(kept), DrivenApp.LongEnough, TimeSpan.FromMilliseconds(500)).Result,
                    $"the reference course was never locked: {kept}");
        ReferenceLock.Unlock(kept);
        Assert.False(EndToEnd.WritingIsRefused(kept), "unlocking the page by hand did not take");
        const string line = "locked 1 page of ICS3U again";
        Assert.DoesNotContain(line, MenuBar.Trail(app));

        var row = app.Find("sidebar-" + Folder, "the reference course's row");
        app.RightClickMiddleOf(row);
        var desktop = app.Window.Automation.GetDesktop();
        AssertTheMenuIsOpen(desktop);
        var item = desktop.FindFirstDescendant(cf => cf.ByName("Open in Obsidian").And(cf.ByControlType(ControlType.MenuItem)));
        if (item is null)
        {
            Keyboard.Type(FlaUI.Core.WindowsAPI.VirtualKeyShort.ESCAPE);
            _output.WriteLine("no Obsidian on this machine: the route is reached only through it");
            return;
        }
        DrivenApp.PressMenuItem(item);
        var note = app.FindOrNull("referenceCalmNote", DrivenApp.LongEnough);
        Assert.NotNull(note);   // shown once per course, and this run's state folder is new
        Assert.True(EndToEnd.WritingIsRefused(kept), "the page was still writable when the note came up");
        Assert.Contains(line, MenuBar.Trail(app));
        var cancel = desktop.FindFirstDescendant(cf => cf.ByName("Cancel").And(cf.ByControlType(ControlType.Button)));
        Assert.NotNull(cancel);
        cancel!.AsButton().Invoke();   // Obsidian is never launched
    }

    /// <summary>
    /// A reference course's SECTION offers no Remove Section (#491 item 6;
    /// <c>interface.whatIsWithheld</c> — "removing the whole course stays"),
    /// while the live course's section row offers it, last.
    /// </summary>
    [UiFact]
    public void AReferenceSectionOffersNoRemoveSection()
    {
        using var app = new DrivenApp(WriteCourses);
        var desktop = app.Desktop;
        MenuItemNamed MenuOf(string rowId)
        {
            app.RightClickMiddleOf(app.Find(rowId, $"the row {rowId}"));
            AssertTheMenuIsOpen(desktop);
            return name => desktop.FindFirstDescendant(cf => cf.ByName(name).And(cf.ByControlType(ControlType.MenuItem)));
        }

        var live = MenuOf("sidebar-ICS3U-section1");
        Assert.NotNull(live("Remove Section"));
        Keyboard.Type(FlaUI.Core.WindowsAPI.VirtualKeyShort.ESCAPE);
        DrivenApp.Until(() => live("Show in File Explorer") is null, "the live course's menu stayed");

        var reference = MenuOf($"sidebar-{Folder}-section1");
        Assert.Null(reference("Remove Section"));
        Assert.Null(reference("Remove Course"));
        Keyboard.Type(FlaUI.Core.WindowsAPI.VirtualKeyShort.ESCAPE);
    }

    private delegate AutomationElement? MenuItemNamed(string name);

    /// <summary>Show in File Explorer is in every row's menu, whatever is left out of it.</summary>
    private static void AssertTheMenuIsOpen(AutomationElement desktop) =>
        Assert.NotNull(Retry.WhileNull(() => desktop.FindFirstDescendant(cf => cf.ByName("Show in File Explorer").And(cf.ByControlType(ControlType.MenuItem))),
                                       DrivenApp.LongEnough, TimeSpan.FromMilliseconds(200)).Result);
}
