using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;

namespace Plantoir.UiTests;

/// <summary>
/// A club's LOCKED rows in Course Settings (#274 item 6, #387 item 3; mac
/// #376), read off the real window: drawn for a club that recorded them, with
/// the recorded values, the caption under them and Rename… disabled — and
/// NOT drawn at all for an ordinary course. A unit test proves the rule
/// (<c>ClubWizardTests.TheLockedRowsAreShownOnlyWhenRecorded</c>); only this
/// proves a teacher sees it. Written 2026-10-01 with the desktop locked:
/// UNPROVEN until its first run on an unlocked desktop.
/// </summary>
[Collection("drives the real app")]
public class ClubSettingsUiTests
{
    private static JsonNode SettingsRows() =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "contracts", "shared-rules.json")))!
            ["wizard"]!["clubToggle"]!["settingsRows"]!;

    [UiFact]
    public void AClubsLockedRowsAreDrawnWithWhatItRecorded()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBothAndAClub);
        app.SelectCourse(CourseFixtures.Club);

        Assert.Equal("Most Recent Meeting", app.Find("clubLockedRow_frontPageHeading", "the front page heading row").Name);
        Assert.Equal("“Week 1”", app.Find("clubLockedRow_pageNaming", "the page naming row").Name);
        Assert.Equal("meeting", app.Find("clubLockedRow_noun", "the noun row").Name);
        // Read off the whole window: the rows' group is a StackPanel, and a
        // panel has no automation peer, so its id "clubLockedRows" never
        // reaches the tree (measured on the first unlocked run, bundle 11).
        Assert.Contains(SettingsRows()["lockedCaption"]!.ToString(), DrivenApp.TextsUnder(app.Window));
        Assert.Contains("Meeting Pages", DrivenApp.TextsUnder(app.Window));
        Assert.DoesNotContain("Class Pages", DrivenApp.TextsUnder(app.Window));
        Assert.False(app.Find("renameUnitWordButton", "Rename…").IsEnabled,
                     "Rename… is enabled for a numbered course; a club's word is chosen once, in the wizard.");
    }

    /// <summary>
    /// #1031, ruling 221.15: the third blank in a club is Meeting #, in the
    /// switch's label, the sketch of the corners and the trail's line, as on
    /// its paper.
    /// </summary>
    [UiFact]
    public void AClubsPrintedBlankIsMeeting()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBothAndAClub);
        app.SelectCourse(CourseFixtures.Club);
        app.Find("printBlank_class_number", "the third blank's switch").AsToggleButton().Toggle();
        Assert.Contains("Meeting #", DrivenApp.TextsUnder(app.Window));
        string Corner() => app.Find("printCornersSketch_topRight", "the corner sketch's top right").Properties.Name.ValueOrDefault ?? "";
        Assert.True(Retry.WhileFalse(() => Corner().Contains("Meeting #"), TimeSpan.FromSeconds(10)).Result,
                    "the corner sketch never showed Meeting #: " + Corner());
        const string line = "printing: blanks Name, Date → Name, Date, Meeting #";
        Assert.True(Retry.WhileFalse(() => MenuBar.Trail(app).Contains(line), TimeSpan.FromSeconds(10)).Result,
                    "the trail never said: " + line + " | It said: " + MenuBar.Trail(app));
    }

    [UiFact]
    public void AnOrdinaryCourseHasNoLockedRows()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBothAndAClub);
        app.SelectCourse(CourseFixtures.NeverAsked);

        // Not "clubLockedRows" (a panel, never in the tree, so it passed
        // vacuously): the rows themselves, and the caption.
        app.AssertAbsent("clubLockedRow_noun", "a club's noun row");
        Assert.DoesNotContain(SettingsRows()["lockedCaption"]!.ToString(), DrivenApp.TextsUnder(app.Window));
        Assert.DoesNotContain("Class Pages", DrivenApp.TextsUnder(app.Window));
        Assert.DoesNotContain("Meeting Pages", DrivenApp.TextsUnder(app.Window));
        Assert.True(app.Find("renameUnitWordButton", "Rename…").IsEnabled);
    }

    /// <summary>
    /// The unit word's sheet is closed by the rename itself once it has ended
    /// (#1064): the press never closes it, and holds no deferral meanwhile.
    /// </summary>
    [UiFact]
    public void TheUnitWordsSheetClosesOnceTheRenameHasEnded()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBothAndAClub);
        app.SelectCourse(CourseFixtures.NeverAsked);
        app.Find("renameUnitWordButton", "Rename…").AsButton().Invoke();
        app.Find("renameUnitWordField", "the new word").AsTextBox().Text = "Chapter";
        // Narrator reads the row as its label and its value, in the word typed (ruling 225.1).
        AutomationElement names = app.Find("renameUnitWordRow1", "the row of names");
        Assert.True(Retry.WhileFalse(() => names.Name.Contains(", “") && names.Name.Contains("“Chapter 1, Day 1”"), TimeSpan.FromSeconds(10)).Result,
                    $"the row does not follow the box: {names.Name}");
        var rename = app.Find("PrimaryButton", "the sheet's Rename");
        Assert.True(Retry.WhileFalse(() => rename.IsEnabled, TimeSpan.FromSeconds(10)).Result, "Rename never became available");
        rename.AsButton().Invoke();

        Assert.True(Retry.WhileFalse(() => app.FindOrNull("renameUnitWordField", TimeSpan.Zero) is null, TimeSpan.FromSeconds(60)).Result,
                    "the sheet stayed up after the rename");
        string path = Path.Combine(app.WorkspacePath, "courses", CourseFixtures.NeverAsked, "course_config.json");
        Assert.Equal("Chapter", (string?)JsonNode.Parse(File.ReadAllText(path))!["unit_word"]);
    }

    /// <summary>#1215: Rename… is greyed from its press until its sheet has gone, and then has the keyboard again.</summary>
    [UiFact]
    public void TheUnitWordsRenameHasTheKeyboardAgainOnceItsSheetHasGone()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBothAndAClub);
        app.SelectCourse(CourseFixtures.NeverAsked);
        bool HasTheKeyboard() => Retry.WhileFalse(() => app.Find("renameUnitWordButton", "Rename…") is { IsEnabled: true } rename
                                                        && rename.Properties.HasKeyboardFocus.ValueOrDefault,
                                                  TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(100), ignoreException: true).Result;
        CopyAPageEscapeUiTests.Front(app);
        app.Find("renameUnitWordButton", "Rename…").Focus();
        Assert.True(HasTheKeyboard(), "Rename… never had the keyboard: " + WhoHasTheKeyboard(app));
        app.Find("renameUnitWordButton", "Rename…").AsButton().Invoke();
        app.Find("renameUnitWordField", "the new word");
        Assert.False(app.Find("renameUnitWordButton", "Rename…").IsEnabled, "Rename… is lit under its own sheet");
        app.OpenDialog()!.FindFirstDescendant(cf => cf.ByAutomationId("CloseButton")).AsButton().Invoke();
        Assert.True(HasTheKeyboard(), "Rename… does not have the keyboard after Cancel: " + WhoHasTheKeyboard(app));
    }

    /// <summary>For a failure only: tells keys another window took from keys the box did not take.</summary>
    private static string WhoHasTheKeyboard(DrivenApp app)
    {
        AutomationElement? on = app.Window.Automation.FocusedElement();
        return (app.IsInFront ? "Plantoir is in front" : "Plantoir is NOT in front") + ", the keyboard is in " +
               (on is null ? "nothing" : $"\"{on.Properties.Name.ValueOrDefault}\" ({on.Properties.AutomationId.ValueOrDefault}, process {on.Properties.ProcessId.ValueOrDefault}; Plantoir is {app.ProcessId})");
    }

    /// <summary>
    /// The rows of the unit word's sheet stay where they are as she types: when
    /// the refusal goes and comes back, and when the word makes its row the
    /// widest thing in the sheet.
    /// </summary>
    [UiFact]
    public void TheUnitWordsRowsStayWhereTheyAre()
    {
        using var app = new DrivenApp(courses =>
        {
            CourseFixtures.WriteBothAndAClub(courses);
            // With a page to rename, the row of names has both words in it.
            File.WriteAllText(Path.Combine(courses, CourseFixtures.NeverAsked, "section1", "All Classes", "Unit 1, Day 1.md"), "# Unit 1, Day 1\n");
        });
        app.SelectCourse(CourseFixtures.NeverAsked);
        app.Find("renameUnitWordButton", "Rename…").AsButton().Invoke();
        // It opens on the present word, which is refused.
        app.Find("renameUnitWordProblem", "the refusal of the present word");

        // Where the first row is once it has stopped moving: two readings in a
        // row the same. WinUI draws a dialog a little large as it opens, and
        // shrinks it to its size.
        System.Drawing.Point Place()
        {
            System.Drawing.Point? before = null;
            System.Drawing.Point now = default;
            Assert.True(Retry.WhileFalse(() =>
            {
                System.Drawing.Rectangle row = app.Find("renameUnitWordRow0", "the first row").BoundingRectangle;
                now = new System.Drawing.Point(row.Left, row.Top);
                bool isStill = row.Width > 0 && before == now;
                before = now;
                return isStill;
            }, TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(200)).Result, "the first row never stopped moving");
            return now;
        }

        System.Drawing.Point opened = Place();
        foreach (string word in new[] { "Module", "Research Investigation", "" })
        {
            app.Find("renameUnitWordField", "the new word").AsTextBox().Text = word;
            bool refused = word.Length == 0;
            string shown = refused ? "Unit" : word;
            Assert.True(Retry.WhileFalse(() => app.Find("renameUnitWordRow1", "the row of names").Name.Contains($"becomes “{shown} 1, Day 1”")
                                               && (app.FindOrNull("renameUnitWordProblem", TimeSpan.Zero) is not null) == refused, TimeSpan.FromSeconds(10)).Result,
                        $"the sheet never followed \"{word}\"");
            Assert.Equal(opened, Place());
        }
    }

    /// <summary>
    /// The short label's box takes no 13th character (Round 43 ruling 74).
    /// What only WinUI's own box can show: where the caret is told to be, and
    /// an emoji counted as one.
    /// </summary>
    [UiFact]
    public void TheShortLabelTakesNoThirteenthCharacter()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBothAndAClub);
        app.SelectCourse(CourseFixtures.Club);
        TextBox Box() => app.Find("clubShortLabelField", "the short label").AsTextBox();
        void Reads(string text, string when)
        {
            if (Retry.WhileFalse(() => Box().Text == text, TimeSpan.FromSeconds(10)).Result) return;
            Assert.Fail($"{when}: the box reads \"{Box().Text}\"; {WhoHasTheKeyboard(app)}");
        }
        // Real keys go to whatever is in front: another program's window can come up between two steps.
        void Type(string keys)
        {
            app.BringToFront();
            Keyboard.Type(keys);
        }
        void Empty()
        {
            app.BringToFront();
            Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_A);
            Keyboard.Type(VirtualKeyShort.DELETE);
            Reads("", "emptied");
        }

        app.BringToFront();
        Box().Focus();
        Assert.True(Retry.WhileFalse(() => Box().Properties.HasKeyboardFocus.ValueOrDefault, TimeSpan.FromSeconds(10)).Result, "the box never took the keyboard");
        Empty();
        // The last key typed is one that is taken, so each wait is for all the keys before it.
        Type("Robotics Club");
        Keyboard.Type(VirtualKeyShort.BACK);
        Type("b");
        Reads("Robotics Clb", "a 13th at the end");

        Keyboard.Type(VirtualKeyShort.HOME);
        Type("X");
        Keyboard.Type(VirtualKeyShort.DELETE);
        Type("C");
        Reads("Cobotics Clb", "a 13th at the start");

        // Typed as a paste arrives, in one change: cut, then pasted twice over.
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_A);
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_X);
        Reads("", "cut");
        Type("ab");
        Keyboard.Type(VirtualKeyShort.LEFT);
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_V);
        Reads("aCobotics Cb", "a longer paste in the middle");
        Keyboard.Type(VirtualKeyShort.BACK);
        Type("Z");
        Reads("aCobotics Zb", "the caret after the paste");

        // What was not taken never comes back through the box's own Undo and Redo.
        Empty();
        Type("Robotics Club");
        Reads("Robotics Clu", "a full box");
        foreach (VirtualKeyShort key in new[] { VirtualKeyShort.KEY_Z, VirtualKeyShort.KEY_Z, VirtualKeyShort.KEY_Y, VirtualKeyShort.KEY_Y })
        {
            Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, key);
            Wait.UntilInputIsProcessed();
            Assert.True(Box().Text.Length <= 12, $"after {key} the box reads \"{Box().Text}\"");
        }

        Empty();
        Type("Robotics Cl🤖u");
        Keyboard.Type(VirtualKeyShort.HOME);
        Keyboard.Type(VirtualKeyShort.DELETE);
        Type("r");
        Reads("robotics Cl🤖", "an emoji as the twelfth");
    }

    /// <summary>
    /// The box's own Undo and Redo give back what the box held (the review's W1): a
    /// longer label from a hand edit, whole.
    /// </summary>
    [UiFact]
    public void TheShortLabelsOwnUndoGivesTheEarlierTextBack()
    {
        const string longer = "Robotics and Coding";
        using var app = new DrivenApp(courses =>
        {
            CourseFixtures.WriteBothAndAClub(courses);
            string path = Path.Combine(courses, CourseFixtures.Club, "course_config.json");
            JsonNode config = JsonNode.Parse(File.ReadAllText(path))!;
            config["custom_short_name"] = longer;
            File.WriteAllText(path, config.ToJsonString());
        });
        app.SelectCourse(CourseFixtures.Club);
        TextBox Box() => app.Find("clubShortLabelField", "the short label").AsTextBox();
        var wrong = new List<string>();
        void Reads(string text, string when)
        {
            if (!Retry.WhileFalse(() => Box().Text == text, TimeSpan.FromSeconds(5)).Result) wrong.Add($"{when}: the box reads \"{Box().Text}\", not \"{text}\"");
        }
        void Control(VirtualKeyShort key) => Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, key);

        app.BringToFront();
        Box().Focus();
        Assert.True(Retry.WhileFalse(() => Box().Properties.HasKeyboardFocus.ValueOrDefault, TimeSpan.FromSeconds(10)).Result, "the box never took the keyboard");
        Reads(longer, "opened");
        Keyboard.Type(VirtualKeyShort.END);
        Keyboard.Type(VirtualKeyShort.BACK);
        Reads("Robotics and Codin", "one letter deleted");
        Control(VirtualKeyShort.KEY_Z);
        Reads(longer, "one letter deleted, then Undo");
        Control(VirtualKeyShort.KEY_Y);
        Reads("Robotics and Codin", "one letter deleted, then Undo and Redo");
        Control(VirtualKeyShort.KEY_Z);
        Reads(longer, "one letter deleted, then Undo, Redo and Undo");

        Control(VirtualKeyShort.KEY_A);
        Keyboard.Type(VirtualKeyShort.DELETE);
        Reads("", "all deleted");
        Control(VirtualKeyShort.KEY_Z);
        Reads(longer, "all deleted, then Undo");

        // Only what the box has held: a longer label still takes nothing more.
        Keyboard.Type(VirtualKeyShort.END);
        Keyboard.Type("s");
        Keyboard.Type(VirtualKeyShort.BACK);
        Reads("Robotics and Codin", "a letter added to a longer label, then one deleted");

        // Cut, so that the clipboard has a text too long for the box.
        Control(VirtualKeyShort.KEY_A);
        Control(VirtualKeyShort.KEY_X);
        Reads("", "cut");
        Control(VirtualKeyShort.KEY_Z);
        Reads("Robotics and Codin", "cut, then Undo");
        Control(VirtualKeyShort.KEY_A);
        Control(VirtualKeyShort.KEY_X);
        Reads("", "cut again");
        Keyboard.Type("Go");
        Reads("Go", "a label typed");
        Control(VirtualKeyShort.KEY_V);
        Reads("GoRobotics a", "a longer paste");
        Control(VirtualKeyShort.KEY_Z);
        // Measured, 2026-12-23: after a paste cut to fit, the box's own Undo does
        // nothing. That is not asked for here, only that the box never holds more
        // than 12. The Backspace changes the text whatever the Undo did.
        Keyboard.Type(VirtualKeyShort.BACK);
        string after = "GoRobotics a";
        if (!Retry.WhileFalse(() => (after = Box().Text) != "GoRobotics a", TimeSpan.FromSeconds(5)).Result) wrong.Add("a longer paste, then Undo, then one letter deleted: the box never changed");
        if (after.Length > 12) wrong.Add($"a longer paste, then Undo: the box reads \"{after}\", more than 12");
        Assert.True(wrong.Count == 0, string.Join("; ", wrong));
    }
}
