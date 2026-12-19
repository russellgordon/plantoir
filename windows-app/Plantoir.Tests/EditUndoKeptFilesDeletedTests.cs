using System.Text.Json.Nodes;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #1071 eve batch 3 (Windows), Round 39 number 7 of 2026-12-12-RULINGS-pm
/// (2026-12-18): an Edit ▸ Undo or Redo refused because the files Plantoir
/// keeps for Undo are gone (<see cref="UndoRefusalKind.ContentMissing"/>) says
/// <c>editUndoKeptFilesDeleted</c> or <c>editRedoKeptFilesDeleted</c>, whatever
/// file the refusal names or if it names none; a Settings change says "this
/// change". The same sentences on the same occasions as the mac's batch 2.
/// </summary>
public sealed class EditUndoKeptFilesDeletedTests
{
    // MARK: - Stored properties

    private static readonly JsonObject UndoWording = ContractLoader.LoadJson("shared-rules.json")!["undo"]!["wording"]!.AsObject();

    // MARK: - Functions

    private static UndoMenuJudged Judged(bool backward, string? name = "Publish Pages") =>
        new() { Backward = backward, IsEnabled = true, Name = name, Seq = 7, Course = "TST1O", Section = 1 };

    private static UndoOutcome Missing(string? path, bool clearedTheList = false) =>
        new(UndoOutcomeKind.Refused, 7, new UndoRefusal(UndoRefusalKind.ContentMissing, path), clearedTheList);

    /// <summary>The contract's row with the action put in.</summary>
    private static string Expected(string key, string action) =>
        UndoWording[key]!.GetValue<string>().Replace("{action}", action, StringComparison.Ordinal);

    private static void AssertSays(string expected, EditUndoSaid? said)
    {
        Assert.NotNull(said);
        Assert.True(said!.TitleIsTheFirstSentence);
        Assert.Equal(expected, said.Title + " " + said.Message);
        Assert.EndsWith("deleted from this working folder.", said.Title);
    }

    [Fact]
    public void APageWhoseKeptFilesAreGoneSaysSo()
    {
        UndoOutcome missing = Missing("courses/TST1O/section1/Unit 1, Day 1.md", clearedTheList: true);
        AssertSays(Expected("editUndoKeptFilesDeleted", "Publish Pages"), EditUndoWording.WhatToSay(missing, true, Judged(true)));
        AssertSays(Expected("editUndoKeptFilesDeleted", "Publish Pages"), EditUndoWording.WhatToSay(Missing("courses/TST1O/section1"), true, Judged(true)));
    }

    [Fact]
    public void AFileOfPlantoirsOwnWhoseKeptFilesAreGoneSaysSo()
    {
        foreach (string path in new[] { "courses/TST1O/course_config.json", "courses/TST1O/.obsidian/app.json", "website:TST1O/section1/github" })
        {
            AssertSays(Expected("editUndoKeptFilesDeleted", "Publish Pages"), EditUndoWording.WhatToSay(Missing(path), true, Judged(true)));
        }
    }

    [Fact]
    public void ARefusalNamingNoFileSaysSo()
    {
        AssertSays(Expected("editUndoKeptFilesDeleted", "Publish Pages"), EditUndoWording.WhatToSay(Missing(null), true, Judged(true)));
        AssertSays(Expected("editUndoKeptFilesDeleted", "Publish Pages"), EditUndoWording.WhatToSay(Missing(""), true, Judged(true)));
    }

    [Fact]
    public void RedoSaysCouldNotRedo()
    {
        foreach (string? path in new[] { "courses/TST1O/section1/Unit 1, Day 1.md", "courses/TST1O/course_config.json", null })
        {
            EditUndoSaid? said = EditUndoWording.WhatToSay(Missing(path), false, Judged(false));
            AssertSays(Expected("editRedoKeptFilesDeleted", "Publish Pages"), said);
            Assert.StartsWith("Plantoir could not redo Publish Pages,", said!.Title);
        }
    }

    [Fact]
    public void ASettingsChangeSaysThisChange()
    {
        foreach (string? path in new[] { "settings.json", null })
        {
            AssertSays(Expected("editUndoKeptFilesDeleted", EditUndoWording.SettingsChangeAction), EditUndoWording.WhatToSay(Missing(path), true, Judged(true, name: null)));
            AssertSays(Expected("editRedoKeptFilesDeleted", EditUndoWording.SettingsChangeAction), EditUndoWording.WhatToSay(Missing(path), false, Judged(false, name: null)));
        }
    }

    [Theory]
    [InlineData("editUndoKeptFilesDeleted", EditUndoWording.UndoKeptFilesDeleted)]
    [InlineData("editRedoKeptFilesDeleted", EditUndoWording.RedoKeptFilesDeleted)]
    public void TheSentencesAreTheContracts(string key, string here)
    {
        Assert.Equal(UndoWording[key]!.GetValue<string>(), here);
    }
}
