using System.Runtime.InteropServices;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Tools;
using Plantoir.Core.Assist;

namespace Plantoir.UiTests;

/// <summary>
/// #1064: Class Dates' two presses through the real window. Read the Dates
/// shows the dates and stays open; Remember These Dates saves them and closes.
/// While a Google Sheet is being read both are greyed, and a sheet that is no
/// longer asked for when it answers is not used. The sheet is a file named by
/// the Debug build's <c>--class-dates-sheet-answers-from-for-tests</c>: Google
/// is never asked, and the read waits until the file is there.
/// </summary>
[Collection("drives the real app")]
public sealed class ClassDatesPressesUiTests : IDisposable
{
    // MARK: - Stored properties

    private const string Code = "UIDATES";
    private const string AnswersFrom = "--class-dates-sheet-answers-from-for-tests";
    private static readonly TimeSpan Patience = DrivenApp.LongEnough;
    private readonly string _answers = Path.Combine(Path.GetTempPath(), "plantoir-ui-class-dates-" + Guid.NewGuid().ToString("N"));

    // MARK: - Computed properties

    private string AnswerFile => Path.Combine(_answers, "sheet.csv");

    // MARK: - Initializer

    public ClassDatesPressesUiTests()
    {
        Directory.CreateDirectory(_answers);
    }

    // MARK: - Functions

    public void Dispose()
    {
        try { Directory.Delete(_answers, recursive: true); } catch { }
    }

    /// <summary>The whole answer appears at once: written beside, then given its name.</summary>
    private void TheSheetAnswers(params string[] dates)
    {
        string beside = Path.Combine(_answers, "not-yet.tmp");
        File.WriteAllText(beside, string.Join("\n", dates) + "\n");
        File.Move(beside, AnswerFile);
    }

    private static void WriteTheCourse(string courses) => EndToEnd.WriteCourse(courses, Code, "Class Dates", new[] { "Concepts" });

    private static AutomationElement Open(DrivenApp app)
    {
        app.SelectSection(Code, 1);
        EndToEnd.PressMenuBarItem(app, "Classes", "classesClassDates");
        return MenuBar.Dialog(app, "Classes > Class Dates…");
    }

    private static AutomationElement? Part(DrivenApp app, string automationId)
    {
        try { return app.OpenDialog()?.FindFirstDescendant(cf => cf.ByAutomationId(automationId)); }
        catch (COMException) { return null; }
    }

    private static bool Enabled(DrivenApp app, string automationId)
    {
        try { return Part(app, automationId) is { IsEnabled: true }; }
        catch (COMException) { return false; }
    }

    private static bool Comes(Func<bool> what) => Retry.WhileFalse(what, Patience, TimeSpan.FromMilliseconds(150)).Result;

    private static bool Says(DrivenApp app, string words)
    {
        try { return app.OpenDialog() is { } dialog && DrivenApp.TextsUnder(dialog).Any(text => text.Contains(words, StringComparison.Ordinal)); }
        catch (COMException) { return false; }
    }

    private static void Choose(AutomationElement dialog, string route) =>
        (dialog.FindFirstDescendant(cf => cf.ByName(route).And(cf.ByControlType(ControlType.RadioButton)))
         ?? throw new Xunit.Sdk.XunitException($"the dialog offers no route \"{route}\"")).Patterns.SelectionItem.Pattern.Select();

    private static void Fill(DrivenApp app, string automationId, string text)
    {
        Assert.True(Comes(() => Part(app, automationId) is not null), $"the dialog has no {automationId}");
        Part(app, automationId)!.Patterns.Value.Pattern.SetValue(text);
    }

    private static void Press(DrivenApp app, string automationId)
    {
        Assert.True(Comes(() => Enabled(app, automationId)), $"{automationId} never became available");
        Part(app, automationId)!.AsButton().Invoke();
    }

    /// <summary>
    /// Read the Dates is greyed until the way chosen has something to read, and
    /// no sentence asks for it (the mac's <c>canRead</c>, #1234). A look that is
    /// not answered is looked at again, never read as greyed.
    /// </summary>
    [UiFact]
    public void ReadIsGreyedWithNoWordsUntilThereIsSomethingToRead()
    {
        using var app = new DrivenApp(WriteTheCourse);
        var dialog = Open(app);
        void ReadIs(bool live, string when) =>
            DrivenApp.Until(() => (Part(app, "SecondaryButton") ?? throw new InvalidOperationException("Read the Dates was not found")).IsEnabled == live,
                            $"Read the Dates was {(live ? "greyed" : "live")} {when}");

        ReadIs(live: false, "with nothing typed");
        Fill(app, "sectionScheduleTypedField", "2026-09-08");
        ReadIs(live: true, "with a date typed");
        Fill(app, "sectionScheduleTypedField", "   ");
        ReadIs(live: false, "with only spaces typed");
        Fill(app, "sectionScheduleTypedField", "2026-09-08");
        ReadIs(live: true, "with a date typed again");
        Choose(dialog, "A file");
        ReadIs(live: false, "with no file chosen");
        Choose(dialog, "A Google Sheet");
        Fill(app, "sectionScheduleGoogleSheetField", "https://docs.google.com/spreadsheets/d/abc123/edit");
        ReadIs(live: true, "with a sheet's address given");
        Fill(app, "sectionScheduleGoogleSheetField", "");
        ReadIs(live: false, "with no address given");
        Assert.DoesNotContain(DrivenApp.TextsUnder(app.OpenDialog()!), text => text.Contains("Please", StringComparison.Ordinal));
        MenuBar.CloseDialog(app);
    }

    [UiFact]
    public void ReadShowsTheDatesAndStays_RememberSavesThemAndCloses()
    {
        using var app = new DrivenApp(WriteTheCourse);
        Open(app);
        Assert.False(Enabled(app, "PrimaryButton"), "Remember was live with nothing read");
        Fill(app, "sectionScheduleTypedField", "2026-09-08\r\n2026-09-10");
        // No sentence explains the dialog, and no command asked for the dates (ruling 225.4).
        Assert.False(Says(app, "Give Plantoir the"), "the dialog explains what the dates are for");
        Assert.False(Says(app, "kept inside the course folder"), "the dialog explains where the dates are kept");
        Assert.Null(Part(app, "sectionScheduleReason"));

        Press(app, "SecondaryButton");
        Assert.True(Comes(() => Says(app, "Dates, 2, from Tuesday 8 September to Thursday 10 September 2026")), "Read the Dates did not show what it read");
        Assert.Null(TimetableMemory.Read(app.WorkspacePath, Code, 1));

        Press(app, "PrimaryButton");
        Assert.True(Comes(() => app.OpenDialog() is null), "Remember These Dates did not close the dialog");
        Assert.Equal(new[] { new DateOnly(2026, 9, 8), new DateOnly(2026, 9, 10) }, TimetableMemory.Read(app.WorkspacePath, Code, 1)?.Dates);
    }

    /// <summary>
    /// #1022: with no dates on file, Re-date Classes… asks for them first, and
    /// its own dialog comes up once Class Dates has closed. MUST FAIL when that
    /// dialog is not shown. It does not show the WAITING: a dialog that gave up
    /// while another had the place came up here all the same (2026-12-28), as
    /// WinUI had given the place back by then. DialogLineTests has the waiting.
    /// </summary>
    [UiFact]
    public void ReDateClassesComesUpAsClassDatesCloses()
    {
        using var app = new DrivenApp(courses =>
        {
            WriteTheCourse(courses);
            foreach (int day in new[] { 1, 2 })
                EndToEnd.WritePage(Path.Combine(courses, Code, "section1", "All Classes", $"Unit 1, Day {day}.md"),
                                   $"title: Unit 1, Day {day}\npublish: true\ncreated: 2026-09-0{day}T07:00:00.000-0400", "A class.");
        });
        app.SelectSection(Code, 1);
        EndToEnd.PressMenuBarItem(app, "Classes", "classesReDateClasses");
        Fill(app, "sectionScheduleTypedField", "2026-09-14\r\n2026-09-16");
        Press(app, "SecondaryButton");
        Press(app, "PrimaryButton");

        bool isUp = Comes(() => Part(app, "sectionVerbReDateTable") is not null);
        string[] log = Log(app);
        string refusals = string.Join(Environment.NewLine, log.Where(line => line.Contains("a dialog keeps its turn", StringComparison.Ordinal)));
        // More than one for this dialog: the wait belongs on the closing dialog's own Closed (notes/3n-waits.md).
        Console.WriteLine($"refused before it came up: {(refusals.Length == 0 ? "never" : refusals)}");
        Assert.True(isUp, "Re-date Classes… never came up once the dates were remembered. startup.log ends:\n" + string.Join("\n", log.TakeLast(20)));
        Assert.DoesNotContain(log, line => line.Contains("a dialog could not be shown at its turn", StringComparison.Ordinal));
        MenuBar.CloseDialog(app);
    }

    private static string[] Log(DrivenApp app)
    {
        // Plantoir may be adding a line at this moment: read so that neither shuts the other out.
        using var open = new FileStream(Path.Combine(app.StateDirectory, "startup.log"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(open);
        return reader.ReadToEnd().Split('\n').Select(line => line.TrimEnd('\r')).ToArray();
    }

    /// <summary>With dates already remembered, the plan says where the new ones came from, as the box is typed in, and what they replace.</summary>
    [UiFact]
    public void ThePlanSaysWhereTheDatesCameFromAndWhatTheyReplace()
    {
        using var app = new DrivenApp(WriteTheCourse);
        Open(app);
        Fill(app, "sectionScheduleTypedField", "2026-09-08\r\n2026-09-10");
        Fill(app, "sectionScheduleSourceField", "timetable.xlsx");
        Press(app, "SecondaryButton");
        Assert.True(Comes(() => Says(app, "From, timetable.xlsx")), "the plan does not say where the dates came from");
        Assert.False(Says(app, "Replaces, "), "the plan replaces dates nobody gave");
        Press(app, "PrimaryButton");
        Assert.True(Comes(() => app.OpenDialog() is null), "Remember These Dates did not close the dialog");

        Open(app);
        Fill(app, "sectionScheduleTypedField", "2026-09-14");
        Press(app, "SecondaryButton");
        Assert.True(Comes(() => Says(app, "Replaces, 2 dates remembered on ")), "the plan does not say what it replaces");
        Assert.True(Says(app, ", from timetable.xlsx"), "the plan does not say where the replaced dates came from");
        Fill(app, "sectionScheduleSourceField", "a new calendar");
        Assert.True(Comes(() => Says(app, "From, a new calendar")), "the plan did not follow the source box");
        MenuBar.CloseDialog(app);
        Assert.Equal(2, TimetableMemory.Read(app.WorkspacePath, Code, 1)?.Dates.Count);
    }

    /// <summary>The same dates from the same place: one sentence, and Remember These Dates is greyed until the source is changed.</summary>
    [UiFact]
    public void RememberIsGreyedWhenNothingWouldChange()
    {
        using var app = new DrivenApp(WriteTheCourse);
        var dates = new[] { new DateOnly(2026, 9, 8), new DateOnly(2026, 9, 10) };
        Assert.True(TimetableMemory.Write(app.WorkspacePath, Code, 1, dates, "timetable.xlsx", DateOnly.FromDateTime(DateTime.Now)));
        Open(app);
        Fill(app, "sectionScheduleTypedField", "2026-09-08\r\n2026-09-10");
        Fill(app, "sectionScheduleSourceField", "timetable.xlsx");
        Press(app, "SecondaryButton");
        Assert.True(Comes(() => Says(app, "so nothing would change.")), "the dialog does not say that nothing would change");
        Assert.True(Comes(() => Enabled(app, "SecondaryButton")), "Read the Dates did not come back after the read");
        Assert.False(Enabled(app, "PrimaryButton"), "Remember was live though it would do nothing");
        Assert.True(Enabled(app, "CloseButton"), "Cancel is greyed");

        Fill(app, "sectionScheduleSourceField", "a new calendar");
        Assert.True(Comes(() => Enabled(app, "PrimaryButton")), "Remember stayed greyed though the source is new");
        Assert.True(Says(app, "From, a new calendar"), "the rows did not come when the source was changed");
        MenuBar.CloseDialog(app);
    }

    [UiFact]
    public void WhileASheetIsReadBothPressesAreGreyed_AndThenItsDatesAreShown()
    {
        using var app = new DrivenApp(WriteTheCourse, extraArguments: new[] { AnswersFrom, AnswerFile });
        var dialog = Open(app);
        Choose(dialog, "A Google Sheet");
        Fill(app, "sectionScheduleGoogleSheetField", "https://docs.google.com/spreadsheets/d/abc123/edit");
        Press(app, "SecondaryButton");
        Assert.True(Comes(() => Part(app, "SecondaryButton") is not null && !Enabled(app, "SecondaryButton")),
                    "Read the Dates stayed live while a sheet was being read");
        Assert.False(Enabled(app, "PrimaryButton"), "Remember was live while a sheet was being read");

        TheSheetAnswers("2026-09-14", "2026-09-16");
        Assert.True(Comes(() => Says(app, "Wednesday 16 September 2026")), "the sheet's dates were never shown");
        Assert.True(Comes(() => Enabled(app, "SecondaryButton") && Enabled(app, "PrimaryButton")), "the buttons did not come back after the read");
        MenuBar.CloseDialog(app);
        Assert.Null(TimetableMemory.Read(app.WorkspacePath, Code, 1));
    }

    /// <summary>With the source box left empty, a sheet's dates say so, and which way round the teacher said they are.</summary>
    [UiFact]
    public void ASheetsDatesSayTheyCameFromASheetAndWhichWayRoundTheyAre()
    {
        using var app = new DrivenApp(WriteTheCourse, extraArguments: new[] { AnswersFrom, AnswerFile });
        var dialog = Open(app);
        Choose(dialog, "A Google Sheet");
        Fill(app, "sectionScheduleGoogleSheetField", "https://docs.google.com/spreadsheets/d/abc123/edit");
        TheSheetAnswers("08/09/2026", "10/09/2026");
        Press(app, "SecondaryButton");

        AutomationElement? dayFirst = Retry.WhileNull(() => app.OpenDialog()?.FindFirstDescendant(
            cf => cf.ByName("Day First (8 September)").And(cf.ByControlType(ControlType.Button))), Patience).Result;
        Assert.True(dayFirst is not null, "the dialog did not ask which way round the dates are");
        app.ClickMiddleOf(dayFirst!);
        Assert.True(Comes(() => Says(app, "From, a Google Sheet, day first")), "the plan does not say the dates came from a Google Sheet, day first");
        Press(app, "PrimaryButton");
        Assert.True(Comes(() => app.OpenDialog() is null), "Remember These Dates did not close the dialog");
        Assert.Equal("a Google Sheet, day first", TimetableMemory.Read(app.WorkspacePath, Code, 1)?.Source);
    }

    [UiFact]
    public void ASheetNoLongerAskedForIsNotUsedWhenItAnswers()
    {
        using var app = new DrivenApp(WriteTheCourse, extraArguments: new[] { AnswersFrom, AnswerFile });
        var dialog = Open(app);
        Choose(dialog, "A Google Sheet");
        Fill(app, "sectionScheduleGoogleSheetField", "https://docs.google.com/spreadsheets/d/abc123/edit");
        Press(app, "SecondaryButton");
        Assert.True(Comes(() => Part(app, "SecondaryButton") is not null && !Enabled(app, "SecondaryButton")), "the sheet's read never began");

        // The teacher changes to typing while the sheet is being read.
        Choose(dialog, "Type or paste");
        Fill(app, "sectionScheduleTypedField", "2026-09-08");
        Assert.False(Enabled(app, "SecondaryButton"), "a second read could start beside the first");

        TheSheetAnswers("2026-09-14", "2026-09-16");
        Assert.True(Comes(() => Enabled(app, "SecondaryButton")), "Read the Dates never came back");
        Assert.False(Enabled(app, "PrimaryButton"), "the sheet's dates could be remembered though typed dates are asked for");
        Assert.False(Says(app, "16 September 2026"), "the sheet's dates were shown though typed dates are asked for");

        Press(app, "SecondaryButton");
        Assert.True(Comes(() => Says(app, "Dates, 1, on Tuesday 8 September 2026")), "the typed dates were not read");
        MenuBar.CloseDialog(app);
    }
}
