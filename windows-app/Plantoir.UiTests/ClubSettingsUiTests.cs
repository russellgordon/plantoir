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
        Assert.False(app.Find("renameUnitWordButton", "Rename…").IsEnabled,
                     "Rename… is enabled for a numbered course; a club's word is chosen once, in the wizard.");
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
        Assert.True(app.Find("renameUnitWordButton", "Rename…").IsEnabled);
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
        void Reads(string text, string when) =>
            Assert.True(Retry.WhileFalse(() => Box().Text == text, TimeSpan.FromSeconds(10)).Result, $"{when}: the box reads \"{Box().Text}\"");
        void Empty()
        {
            Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_A);
            Keyboard.Type(VirtualKeyShort.DELETE);
            Reads("", "emptied");
        }

        app.BringToFront();
        Box().Focus();
        Assert.True(Retry.WhileFalse(() => Box().Properties.HasKeyboardFocus.ValueOrDefault, TimeSpan.FromSeconds(10)).Result, "the box never took the keyboard");
        Empty();
        // The last key typed is one that is taken, so each wait is for all the keys before it.
        Keyboard.Type("Robotics Club");
        Keyboard.Type(VirtualKeyShort.BACK);
        Keyboard.Type("b");
        Reads("Robotics Clb", "a 13th at the end");

        Keyboard.Type(VirtualKeyShort.HOME);
        Keyboard.Type("X");
        Keyboard.Type(VirtualKeyShort.DELETE);
        Keyboard.Type("C");
        Reads("Cobotics Clb", "a 13th at the start");

        // Typed as a paste arrives, in one change: cut, then pasted twice over.
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_A);
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_X);
        Reads("", "cut");
        Keyboard.Type("ab");
        Keyboard.Type(VirtualKeyShort.LEFT);
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_V);
        Reads("aCobotics Cb", "a longer paste in the middle");
        Keyboard.Type(VirtualKeyShort.BACK);
        Keyboard.Type("Z");
        Reads("aCobotics Zb", "the caret after the paste");

        // What was not taken never comes back through the box's own Undo and Redo.
        Empty();
        Keyboard.Type("Robotics Club");
        Reads("Robotics Clu", "a full box");
        foreach (VirtualKeyShort key in new[] { VirtualKeyShort.KEY_Z, VirtualKeyShort.KEY_Z, VirtualKeyShort.KEY_Y, VirtualKeyShort.KEY_Y })
        {
            Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, key);
            Wait.UntilInputIsProcessed();
            Assert.True(Box().Text.Length <= 12, $"after {key} the box reads \"{Box().Text}\"");
        }

        Empty();
        Keyboard.Type("Robotics Cl🤖u");
        Keyboard.Type(VirtualKeyShort.HOME);
        Keyboard.Type(VirtualKeyShort.DELETE);
        Keyboard.Type("r");
        Reads("robotics Cl🤖", "an emoji as the twelfth");
    }
}
