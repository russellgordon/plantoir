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

    /// <summary>The app's name has a curly apostrophe; what was heard of it has a plain one (2027-01-01).</summary>
    [Fact]
    public void AnApostropheIsTheSameCurlyOrPlain()
    {
        const string name = "Page settings, Lesson 1, Can\u2019t be read, Unit 1/Lesson 1";
        const string heard = "16:20:29.301\tMPM2D Section 3 window, Problems list, Page settings, Lesson 1, Can't be read, Unit 1/Lesson 1, 1 of 2, selected, on, ";
        Assert.Equal("", SpokenWords.WhatIsMissing(SpokenChange.ViewOpened, name, SpokenTick.On, null, Said(heard)));
        Assert.True(SpokenWords.Names(name, Said(heard.Replace('\'', '\u2019'))));
        Assert.True(SpokenWords.Names(name, Said(heard.Replace('\'', '\u2018'))));
    }

    [Fact]
    public void QuotationMarksAreTheSameCurlyOrPlain()
    {
        const string curly = "Hide \u201CAngles\u201D", plain = "Hide \"Angles\"";
        Assert.True(SpokenWords.Names(curly, Said($"x\t{plain}, 1 of 2, ")));
        Assert.True(SpokenWords.Names(plain, Said($"x\t{curly}, 1 of 2, ")));
    }

    /// <summary>Only the mark's shape is let pass: one left out, or the other kind, is another name.</summary>
    [Fact]
    public void AMarkLeftOutIsStillAnotherName()
    {
        const string name = "Can\u2019t be read";
        Assert.False(SpokenWords.Names(name, Said("x\tCant be read, 1 of 2, ")));
        Assert.False(SpokenWords.Names(name, Said("x\tCan\"t be read, 1 of 2, ")));
        Assert.False(SpokenWords.Names(name, Said("x\tCan be read, 1 of 2, ")));
    }

    /// <summary>A second saying is counted whichever mark it has.</summary>
    [Fact]
    public void WordsWithAnApostropheAreCountedCurlyOrPlain()
    {
        Assert.Equal(2, SpokenWords.TimesSaid("Can\u2019t be read", Said("x\tCan't be read, on, ", "x\tCan\u2019t be read"), isAsked: false));
    }

    /// <summary>A count said with the row and again by itself is said twice; Narrator's own answers, when it was asked, are not.</summary>
    [Fact]
    public void ACountSaidAgainIsSaidTwice()
    {
        List<string> once = Said("x\tSpace", "x\tUnit 1, 3 of 3 ticked, 1 of 5, selected, on, collapsed, ");
        List<string> twice = Said("x\tUnit 1, 3 of 3 ticked, 1 of 5, selected, on, collapsed, ", "x\tUnit 1 3 of 3 ticked");
        Assert.Equal(1, SpokenWords.TimesSaid("3 of 3 ticked", once, isAsked: false));
        Assert.Equal(2, SpokenWords.TimesSaid("3 of 3 ticked", twice, isAsked: false));
        Assert.Equal(1, SpokenWords.TimesSaid("3 of 3 ticked", twice, isAsked: true));
        Assert.Equal(2, SpokenWords.TimesSaid("3 of 3 ticked", Said("x\tUnit 1, 3 of 3 ticked, 3 of 3 ticked, on, "), isAsked: true));
        Assert.Equal(0, SpokenWords.TimesSaid("3 of 3 ticked", Said("x\tUnit 1, 13 of 3 ticked, 3 of 3, on, "), isAsked: false));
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

    private static string OwedOfATick(params string[] lines) => SpokenWords.WhatIsMissing(SpokenChange.Ticked, Row, SpokenTick.Off, null, Said(lines));

    private static bool IsSilent(params string[] lines) => SpokenWords.IsSilent(Row, Said(lines), Said(lines));

    /// <summary>After Space alone Narrator has said nothing of the row: it may be asked. Once it has said the row, right or wrong, it may not.</summary>
    [Fact]
    public void OnlySilenceIsAskedAbout()
    {
        const string space = "14:55:15.000\tSpace", withoutItsState = $"14:55:15.059\t{Row}, 1 of 2, selected, ";
        Assert.Contains("neither that nor another state", OwedOfATick(space));
        Assert.True(IsSilent(space), "only the key was said");

        Assert.Contains("and said On", OwedOfATick(space, Landed));
        Assert.False(IsSilent(space, Landed), "a wrong state was said");

        Assert.Contains("neither that nor another state", OwedOfATick(space, withoutItsState));
        Assert.False(IsSilent(space, withoutItsState), "the row was said without its state");

        Assert.Equal("", OwedOfATick(space, Unticked));
    }

    /// <summary>A control called by another name is not said, and is never asked about: the right name would cover it up.</summary>
    [Fact]
    public void AnotherNameIsNeverTheRightOne()
    {
        Assert.Contains($"did not say \"{Row}\", but \"", SpokenWords.WhatIsMissing(SpokenChange.Reached, Row, SpokenTick.On, null, Said(NextRow)));
        Assert.Contains($"did not say \"{Row}\", but \"", SpokenWords.WhatIsMissing(SpokenChange.ViewOpened, Row, SpokenTick.On, null, Said(NextRow)));
    }

    [Fact]
    public void AWrongNameIsNeverAskedAbout() => Assert.False(IsSilent(NextRow), "another row was named");

    /// <summary>Asked, Narrator said the desktop's Recycle Bin first and the right row after the next asking (2027-01-01).</summary>
    [Fact]
    public void WhereNarratorWasWhenAskedIsNotAWrongName()
    {
        List<string> none = Said(), answer = Said("12:05:10.000\tRecycle Bin, 1 of 3, non-selected, ");
        Assert.True(SpokenWords.IsSilent(Row, answer, none));
        Assert.False(SpokenWords.IsSilent(Row, Said(Landed), none), "it has answered of the row itself");
    }

    /// <summary>One change said only when asked is Narrator's silence; every one of them is a fault.</summary>
    [Fact]
    public void AKindOfStepNeverSaidByItselfIsAFault()
    {
        var steps = new List<(SpokenChange, bool)> { (SpokenChange.Ticked, false), (SpokenChange.Reached, false), (SpokenChange.Ticked, true) };
        Assert.Equal("", SpokenWords.NeverSaidByItself(steps));
        steps[0] = (SpokenChange.Ticked, true);
        Assert.Contains("no step of the kind Ticked by itself", SpokenWords.NeverSaidByItself(steps));
    }

    /// <summary>A view that opens in silence every time is a fault, however many rows are said by themselves after it.</summary>
    [Fact]
    public void AViewThatAlwaysOpensInSilenceIsAFault()
    {
        var steps = new List<(SpokenChange, bool)>
        {
            (SpokenChange.ViewOpened, true), (SpokenChange.Reached, false), (SpokenChange.ViewOpened, true), (SpokenChange.Reached, false), (SpokenChange.Reached, false),
        };
        Assert.Contains("no step of the kind ViewOpened by itself", SpokenWords.NeverSaidByItself(steps));
        steps[2] = (SpokenChange.ViewOpened, false);
        Assert.Equal("", SpokenWords.NeverSaidByItself(steps));
    }

    /// <summary>The step after an asked one may have heard the second answer to the asking.</summary>
    [Fact]
    public void TheStepAfterAnAskedOneIsNotSaidByItself()
    {
        var steps = new List<(SpokenChange, bool)> { (SpokenChange.Ticked, true), (SpokenChange.Ticked, false) };
        Assert.Contains("no step of the kind Ticked by itself", SpokenWords.NeverSaidByItself(steps));
        steps.Add((SpokenChange.Ticked, false));
        Assert.Equal("", SpokenWords.NeverSaidByItself(steps));
    }
}
