namespace Plantoir.UiTests;

/// <summary>
/// How Narrator's strings are read (#1217), on strings it really said on
/// 2026-12-27 and 2026-12-31. Plain facts: no desktop, no Narrator.
/// </summary>
public class SpokenWordsRuleTests
{
    private const string Row = "Page settings, Lesson 1, Unit 1/Lesson 1";
    private const string Landed = "14:55:12.469\tProblems list, Page settings, Lesson 1, Unit 1/Lesson 1, 1 of 2, selected, on, ";
    private const string Unticked = "14:55:15.059\tPage settings, Lesson 1, Unit 1/Lesson 1, 1 of 2, selected, off, ";
    private const string NextRow = "14:55:18.321\tPage settings, Lesson 2, Unit 1/Lesson 2, 2 of 2, selected, on, ";

    private const string PartTickedOpen = "Unit 1, 1 of 7, selected, indeterminate, expanded, ";
    private const string PartTickedClosed = "Unit 1, 1 of 4, selected, indeterminate, collapsed, ";
    private const string OnABox = "Publish pages in UISAID Section 1 window, Tick the pages to publish. The pages they link to are published with them, as far as the next class. list, Unit 2 check box unchecked, ";

    private static List<string> Said(params string[] lines)
    {
        var words = new List<string>();
        foreach (string line in lines) words.Add(SpokenWords.WordsOf(line));
        return words;
    }

    [Fact]
    public void TheTickIsReadAfterTheName()
    {
        Assert.Equal(SpokenTick.On, SpokenWords.LastTick(Row, Said(Landed)));
        Assert.Equal(SpokenTick.Off, SpokenWords.LastTick(Row, Said(Unticked)));
    }

    /// <summary>A stale state said first is put right by what is said last, and the other way about.</summary>
    [Fact]
    public void WhatIsSaidLastCounts()
    {
        Assert.Equal(SpokenTick.Off, SpokenWords.LastTick(Row, Said(Landed, "14:55:15.059\tSpace", Unticked)));
        Assert.Equal(SpokenTick.On, SpokenWords.LastTick(Row, Said(Unticked, Landed)));
    }

    [Fact]
    public void AnotherControlsStateIsNotThisOnes()
    {
        Assert.Null(SpokenWords.LastTick(Row, Said(NextRow)));
        Assert.False(SpokenWords.Names(Row, Said(NextRow)));
        Assert.Null(SpokenWords.LastTick("Unit 1", Said("x\tUnit 10, 2 of 3, selected, on, ")));
    }

    [Fact]
    public void ATickIsNotHeardInsideAnotherWord()
    {
        Assert.Null(SpokenWords.LastTick("Section 1", Said("14:53:59.169\tSection 1, 1 of 2 level 3, selected, ")));
        Assert.Null(SpokenWords.LastTick("MPM2D", Said("14:54:05.747\tnon-selected")));
    }

    /// <summary>A unit with only some of its pages ticked, as its row was heard open and closed.</summary>
    [Fact]
    public void APartTickedUnitIsReadAsPartTicked()
    {
        Assert.Equal(SpokenTick.Mixed, SpokenWords.LastTick("Unit 1", Said(PartTickedOpen)));
        Assert.True(SpokenWords.LastOpen("Unit 1", Said(PartTickedOpen)));
        Assert.Equal(SpokenTick.Mixed, SpokenWords.LastTick("Unit 1", Said(PartTickedClosed)));
        Assert.False(SpokenWords.LastOpen("Unit 1", Said(PartTickedClosed)));
    }

    /// <summary>A box's name and state are said with no comma between, and both are needed.</summary>
    [Fact]
    public void ABoxIsReadByItsNameAndItsState()
    {
        string box = SpokenWords.BoxCalled("Unit 2");
        Assert.True(SpokenWords.Names(box, Said(OnABox)));
        Assert.Equal(SpokenTick.Off, SpokenWords.LastTick(box, Said(OnABox)));
        Assert.False(SpokenWords.Names(SpokenWords.BoxCalled("Unit 1"), Said(OnABox)));
        Assert.Null(SpokenWords.LastTick(box, Said("Unit 2 check box, ")));
    }

    /// <summary>Space on a box: Narrator said the new state alone. Reached again, the box is named with it.</summary>
    [Fact]
    public void ABoxesStateIsReadAlsoWhenItIsSaidAlone()
    {
        string box = SpokenWords.BoxCalled("Slopes");
        Assert.Equal(SpokenTick.On, SpokenWords.LastTick(box, Said("Slopes check box checked, ")));
        Assert.Equal(SpokenTick.Off, SpokenWords.LastTick(box, Said("Slopes check box checked, ", "Space", "unchecked  ")));
        Assert.Equal(SpokenTick.On, SpokenWords.LastTick(SpokenWords.BoxCalled("Unit 2"), Said(OnABox, "Space", "checked  ")));
    }

    [Fact]
    public void ABoxAndItsRowAreNotTakenForEachOther()
    {
        Assert.False(SpokenWords.Names("Unit 2", Said(OnABox)));
        Assert.Null(SpokenWords.LastTick("Unit 2", Said(OnABox)));
        Assert.False(SpokenWords.Names(SpokenWords.BoxCalled("Unit 1"), Said(PartTickedOpen)));
        Assert.Null(SpokenWords.LastTick(SpokenWords.BoxCalled("Unit 1"), Said(PartTickedOpen)));
    }

    /// <summary>
    /// A failure says which control was named in place of the one meant, and
    /// that none was when Narrator only read the dialog (heard 2027-01-01).
    /// </summary>
    [Fact]
    public void TheControlNamedLastIsToldFromADialogBeingRead()
    {
        const string sentence = "Tick the pages to publish. The pages they link to are published with them, as far as the next class.";
        Assert.Null(SpokenWords.LastControl(Said(sentence, "Page", "Folder", "Date", sentence)));
        Assert.Equal("Unit 1", SpokenWords.LastControl(Said(sentence, PartTickedOpen, sentence)));
        Assert.Equal("Row", SpokenWords.LastControl(Said(PartTickedOpen, sentence + " list, Row, 2 of 4, off, expanded, ")));
        Assert.Equal(SpokenWords.BoxCalled("Unit 2"), SpokenWords.LastControl(Said(OnABox, sentence)));
    }

    /// <summary>The physical PC must never make a sound: a listener there changes nothing.</summary>
    [Fact]
    public void NarratorIsStartedOnlyInAVirtualMachineThatIsListening()
    {
        Assert.NotNull(NarratorFactAttribute.WhyNotHere(isAVirtualMachine: false, isListenedFor: true));
        Assert.NotNull(NarratorFactAttribute.WhyNotHere(isAVirtualMachine: true, isListenedFor: false));
        Assert.Null(NarratorFactAttribute.WhyNotHere(isAVirtualMachine: true, isListenedFor: true));
    }

    [Fact]
    public void OpenIsReadFromTheControlOrSaidAlone()
    {
        Assert.True(SpokenWords.LastOpen("MPM2D", Said("14:54:05.747\tMPM2D, 1 of 1 level 2, expanded, selected, ")));
        Assert.False(SpokenWords.LastOpen("MPM2D", Said("14:54:05.747\tMPM2D, 1 of 1 level 2, expanded, selected, ", "x\tcollapsed, ")));
    }
}
