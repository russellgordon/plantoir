namespace Plantoir.UiTests;

/// <summary>
/// How Narrator's strings are read (#1217), on strings it really said on
/// 2026-12-27. Plain facts: no desktop, no Narrator.
/// </summary>
public class SpokenWordsRuleTests
{
    private const string Row = "Page settings, Lesson 1, Unit 1/Lesson 1";
    private const string Landed = "14:55:12.469\tProblems list, Page settings, Lesson 1, Unit 1/Lesson 1, 1 of 2, selected, on, ";
    private const string Unticked = "14:55:15.059\tPage settings, Lesson 1, Unit 1/Lesson 1, 1 of 2, selected, off, ";
    private const string NextRow = "14:55:18.321\tPage settings, Lesson 2, Unit 1/Lesson 2, 2 of 2, selected, on, ";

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
