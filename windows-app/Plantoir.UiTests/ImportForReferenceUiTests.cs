using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using Plantoir.Core.Models;

namespace Plantoir.UiTests;

/// <summary>
/// End to end, ruling U2 (2): File › Import Courses for Reference…, the
/// WINDOWS folder picker driven like a teacher drives it, the sheet, Import,
/// the done screen in the contract's words, and the result read back — the
/// course in the sidebar under Reference Courses with its section, its pages
/// on disk and LOCKED, last year's built website left behind, and the folder
/// it came from untouched. Then the two refusals a teacher meets most.
/// </summary>
[Collection("drives the real app")]
public class ImportForReferenceUiTests
{
    private const string Code = "UIREF4";

    /// <summary>Last year's working folder, beside this run's: its pages last changed in February 2026, so the year proposed is 2025–26.</summary>
    private static string WriteLastYear(DrivenApp app, string marker)
    {
        string lastYear = app.Scratch("last year");
        string courses = Path.Combine(lastYear, "courses");
        string dir = EndToEnd.WriteCourse(courses, Code, "Last Year's Course", new[] { "Concepts" });
        EndToEnd.WritePage(Path.Combine(dir, "Concepts", "Loops.md"), "title: Loops", $"From last year: {marker}");
        // Last year's built website, which is never copied (importing.leftBehind).
        Directory.CreateDirectory(Path.Combine(dir, ".merged_output", "section1", "public"));
        File.WriteAllText(Path.Combine(dir, ".merged_output", "section1", "public", "index.html"), "<html>old build</html>");
        var february = new DateTime(2026, 2, 10, 12, 0, 0);
        foreach (string file in Directory.EnumerateFiles(dir, "*.md", SearchOption.AllDirectories))
            File.SetLastWriteTime(file, february);
        return lastYear;
    }

    [UiFact]
    public void AnOldWorkingFolderIsImportedShelvedByYearAndLocked()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth);
        string marker = EndToEnd.Marker("Imported");
        string lastYear = WriteLastYear(app, marker);
        string sourcePage = Path.Combine(lastYear, "courses", Code, "Concepts", "Loops.md");
        var sourceStamp = File.GetLastWriteTimeUtc(sourcePage);
        var wording = EndToEnd.ImportWording;

        EndToEnd.PressMenuBarItem(app, "File", "fileImportForReference");
        ChooseAFolder(app, lastYear);

        // The sheet: everything ticked (a working folder was chosen), Import offered.
        var import = Retry.WhileNull(() => app.OpenDialog()?.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton")),
                                     DrivenApp.LongEnough, TimeSpan.FromMilliseconds(300)).Result
                     ?? throw new Xunit.Sdk.XunitException("the import sheet never opened");
        Assert.Equal(wording["importButton"]!.ToString(), import.Name);
        var sheet = DrivenApp.TextsUnder(app.OpenDialog()!);
        Assert.Contains(wording["explanation"]!.ToString(), sheet);
        Assert.Contains(wording["builtWebsitesAreNotCopied"]!.ToString(), sheet);
        Assert.True(Retry.WhileFalse(() => import.IsEnabled, DrivenApp.LongEnough).Result, "Import was not offered for a ticked course");
        TheSheetIsLaidOutAsTheMacs(app, import, wording["tickSomething"]!.ToString());
        import.AsButton().Invoke();

        // The done screen, in the contract's words.
        string doneTitle = wording["doneTitle"]!.ToString();
        string where = wording["whereTheyAre"]!.ToString();
        string importedOpening = EndToEnd.Say(wording["imported"]!, ("course", Code)).Split("{year}")[0];
        Assert.True(Retry.WhileFalse(() => app.OpenDialog() is { } d && DrivenApp.TextsUnder(d).Contains(where),
                                     TimeSpan.FromSeconds(120), TimeSpan.FromMilliseconds(500)).Result,
                    $"the import never said \"{where}\"");
        var done = app.OpenDialog()!;
        var doneSaid = DrivenApp.TextsUnder(done);
        Assert.Contains(doneTitle, doneSaid.Append(done.Name));
        Assert.Contains(doneSaid, line => line.StartsWith(importedOpening, StringComparison.Ordinal));
        done.FindFirstDescendant(cf => cf.ByAutomationId("CloseButton"))!.AsButton().Invoke();

        // The sidebar: Reference Courses › 2025–26 › the course, with its section.
        string folder = $"{Code}-2025";   // importing.folderNameProduced, for the year its pages were changed in
        Assert.NotNull(app.FindOrNull("referenceGroup", DrivenApp.LongEnough));
        Assert.NotNull(app.FindOrNull("referenceYear-2025", DrivenApp.LongEnough));
        Assert.NotNull(app.FindOrNull("sidebar-" + folder, DrivenApp.LongEnough));
        Assert.NotNull(app.FindOrNull($"sidebar-{folder}-section1", DrivenApp.LongEnough));

        // On disk: marked and filed, its page there and locked, the old build left behind.
        string copied = Path.Combine(app.WorkspacePath, "courses", folder);
        var config = JsonNode.Parse(File.ReadAllText(Path.Combine(copied, "course_config.json")))!;
        Assert.True(config["kept_for_reference"]!.GetValue<bool>());
        Assert.Equal(2025, config["reference_school_year"]!.GetValue<int>());
        Assert.Equal(Code, config["course_code"]!.ToString());
        string page = Path.Combine(copied, "Concepts", "Loops.md");
        Assert.Contains(marker, File.ReadAllText(page));
        Assert.True(EndToEnd.WritingIsRefused(page), "an imported page could be written to");
        Assert.False(Directory.Exists(Path.Combine(copied, ".merged_output")), "last year's built website was copied");

        // The folder it came from is exactly as it was.
        Assert.Equal(sourceStamp, File.GetLastWriteTimeUtc(sourcePage));
        Assert.False(EndToEnd.WritingIsRefused(sourcePage), "the folder imported FROM was locked");
        Assert.False(File.ReadAllText(Path.Combine(lastYear, "courses", Code, "course_config.json")).Contains("kept_for_reference"),
                     "the folder imported FROM was marked");

        // And the summary a teacher opens says what it is.
        app.ClickMiddleOf(app.Find("sidebar-" + folder, "the imported course's row"));
        var summary = DrivenApp.TextsUnder(app.Find("referenceSummary", "the read-only summary"));
        Assert.Contains(EndToEnd.Say(EndToEnd.ReferenceWording["neverDeployed"]!, ("course", Code)), summary);
    }

    [UiFact]
    public void TheOpenFolderAndAnEmptyFolderAreRefusedInTheContractsWords()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth);
        var wording = EndToEnd.ImportWording;

        // The working folder already open: route 1's job, said by name.
        EndToEnd.PressMenuBarItem(app, "File", "fileImportForReference");
        ChooseAFolder(app, app.WorkspacePath);
        ExpectRefusal(app, wording["thatIsTheFolderYouHaveOpen"]!.ToString());

        // A folder with no course in it.
        string empty = app.Scratch("nothing here");
        File.WriteAllText(Path.Combine(empty, "September.md"), "notes\n");
        EndToEnd.PressMenuBarItem(app, "File", "fileImportForReference");
        ChooseAFolder(app, empty);
        ExpectRefusal(app, EndToEnd.Say(wording["noCoursesThere"]!, ("folder", "nothing here")));

        app.AssertAbsent("referenceGroup", "the Reference Courses group", TimeSpan.FromSeconds(1));   // nothing was shelved
    }

    /// <summary>The question first, in the contract's sentence, then the folder picker its first button opens.</summary>
    private static void ChooseAFolder(DrivenApp app, string folder)
    {
        AutomationElement button = TheQuestionsButton(app, "PrimaryButton");
        Assert.Equal(ReferenceImport.ChooseAFolder, button.Name);
        Assert.Contains(EndToEnd.ImportWording["chooserMessage"]!.ToString(), DrivenApp.TextsUnder(app.OpenDialog()!));
        Assert.Equal(ReferenceImport.ChooseABackupOrArchive, TheQuestionsButton(app, "SecondaryButton").Name);
        button.AsButton().Invoke();
        EndToEnd.ChooseInFolderPicker(app, folder);
    }

    private static AutomationElement TheQuestionsButton(DrivenApp app, string id) =>
        Retry.WhileNull(() => app.OpenDialog()?.FindFirstDescendant(cf => cf.ByAutomationId(id)),
                        DrivenApp.LongEnough, TimeSpan.FromMilliseconds(300)).Result
        ?? throw new Xunit.Sdk.XunitException("the import never asked what to choose");

    /// <summary>#823: Import for Reference… on a backup's row opens the same sheet with that backup's course, and it lands beside the live one.</summary>
    [UiFact]
    public void ABackupIsImportedForReferenceFromItsOwnRow()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth);
        string code = CourseFixtures.Renamed;
        EndToEnd.BackUpNow(app, code);
        string backup = EndToEnd.BackupRow(app, code);
        app.PressRowMenuItem(backup, EndToEnd.ImportWording["importForReferenceMenuItem"]!.ToString());

        AutomationElement import = TheQuestionsButton(app, "PrimaryButton");
        Assert.Equal(EndToEnd.ImportWording["importButton"]!.ToString(), import.Name);   // the sheet at once, no question first
        Assert.Contains(EndToEnd.ImportWording["explanation"]!.ToString(), DrivenApp.TextsUnder(app.OpenDialog()!));
        import.AsButton().Invoke();
        string where = EndToEnd.ImportWording["whereTheyAre"]!.ToString();
        Assert.True(Retry.WhileFalse(() => app.OpenDialog() is { } d && DrivenApp.TextsUnder(d).Contains(where),
                                     TimeSpan.FromSeconds(120), TimeSpan.FromMilliseconds(500)).Result, "the import never finished");
        app.OpenDialog()!.FindFirstDescendant(cf => cf.ByAutomationId("CloseButton"))!.AsButton().Invoke();
        Assert.NotNull(app.FindOrNull("referenceGroup", DrivenApp.LongEnough));
        Assert.True(Directory.Exists(Path.Combine(app.WorkspacePath, "courses", code)), "the live course is gone");
    }

    /// <summary>
    /// Ruling 284: the code over the name, the year at the right and live only
    /// for a ticked course, and, with no course ticked, Import grey and the
    /// sentence that says so last, whole and with no mark. The course is ticked again after.
    /// </summary>
    private static void TheSheetIsLaidOutAsTheMacs(DrivenApp app, AutomationElement import, string tickSomething)
    {
        AutomationElement Text(string words) => app.OpenDialog()!.FindFirstDescendant(cf => cf.ByName(words).And(cf.ByControlType(FlaUI.Core.Definitions.ControlType.Text)))
                                                ?? throw new Xunit.Sdk.XunitException($"the sheet does not say \"{words}\" on a line of its own");
        var tick = app.Find("importTick-" + Code, "the course's tick box").AsCheckBox();
        var year = app.Find("importYear-" + Code, "the school year");
        Assert.Equal($"{Code} — Last Year's Course", tick.Name);
        Assert.True(Text("Last Year's Course").BoundingRectangle.Top >= Text(Code).BoundingRectangle.Bottom, "the name is not under the code");
        Assert.True(year.BoundingRectangle.Left >= Text("Last Year's Course").BoundingRectangle.Right, "the year is not at the right");
        Assert.True(year.IsEnabled, "a ticked course's year is grey");
        Assert.Null(app.FindOrNull("importProblem", TimeSpan.FromMilliseconds(400)));

        tick.Toggle();
        var waits = app.Find("importProblem", "what Import waits for");
        Assert.Equal(tickSomething, waits.Name);
        Assert.True(Retry.WhileFalse(() => !import.IsEnabled && !year.IsEnabled, DrivenApp.LongEnough).Result, "Import or the year is live with nothing ticked");
        Assert.Null(LineMark.Before(app, waits));
        Assert.True(waits.BoundingRectangle.Top >= Text(ReferenceCourse.PagesAreLocked).BoundingRectangle.Bottom, "the sentence is not after the notes");
        Assert.True(Retry.WhileFalse(() => !waits.IsOffscreen && waits.BoundingRectangle.Bottom <= import.BoundingRectangle.Top, DrivenApp.LongEnough).Result, "the sentence is cut off");

        tick.Toggle();
        Assert.True(Retry.WhileFalse(() => import.IsEnabled, DrivenApp.LongEnough).Result, "Import is not live again");
    }

    private static void ExpectRefusal(DrivenApp app, string sentence)
    {
        Assert.True(Retry.WhileFalse(() => app.OpenDialog() is { } d && DrivenApp.TextsUnder(d).Contains(sentence),
                                     DrivenApp.LongEnough, TimeSpan.FromMilliseconds(300)).Result,
                    $"the import never refused with \"{sentence}\"; the dialog said: "
                    + (app.OpenDialog() is { } d ? string.Join(" | ", DrivenApp.TextsUnder(d)) : "<no dialog>"));
        app.OpenDialog()!.FindFirstDescendant(cf => cf.ByAutomationId("CloseButton"))!.AsButton().Invoke();
        Assert.True(Retry.WhileFalse(() => app.OpenDialog() is null, DrivenApp.LongEnough).Result, "the refusal would not close");
    }
}
