using Plantoir.Core.Assist;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// The duplicate's twelve sentences, as the mac's #163 made them contract keys
/// (#200 item 1): each rendering asserted against
/// <c>assist-wording.json</c>, with the contract's placeholders and its
/// LITERAL date and backup name.
/// </summary>
public class DuplicationWordingTests
{
    private static readonly System.Text.Json.Nodes.JsonNode Wording =
        ContractLoader.LoadJson("assist-wording.json")["wording"]!;

    private static string Key(string name) => Wording[name]!.ToString();

    private const string Backup = @"C:\x\{course}_backup_2026-09-08_190000.zip";
    private static readonly DateOnly TheDate = new(2026, 9, 14);

    [Fact]
    public void EveryDuplicateSentenceIsTheContracts()
    {
        Assert.Equal(Key("duplicated"), ClassChangeWording.Duplicated("{page}", "{copy}"));
        Assert.Equal(Key("copiedTo"), ClassChangeWording.CopiedTo("{page}", "{copy}", TheDate));
        Assert.Equal(Key("wouldBeCopiedTo"), ClassChangeWording.WouldBeCopiedTo("{page}", "{copy}", TheDate));
        Assert.Equal(Key("theCopyStartsHidden"), ClassChangeWording.TheCopyStartsHidden);
        Assert.Equal(Key("otherClassesWouldMoveAndLinksFollow"), ClassChangeWording.OtherClassesWouldMove(2, 1));
        Assert.Equal(Key("otherClassesWouldMoveKeepingTheirNames"), ClassChangeWording.OtherClassesWouldMove(2, 0));
        // Round 37 number 5: the first sentence dropped (held as said differently, ContractTests).
        Assert.Equal("The copy made before any of it is in Plantoir's Backups list.", ClassChangeWording.OtherClassesMoved(null));
        Assert.Equal(Key("notANumberedClassPage"), ClassChangeWording.NotANumberedClassPage("{page}"));
        Assert.Equal(Key("thePlaceForTheCopyIsStillTaken"), ClassChangeWording.ThePlaceForTheCopyIsStillTaken("{copy}", null));
        Assert.Equal(Key("thePlaceForTheCopyIsStillTakenNamingTheBackup"),
            ClassChangeWording.ThePlaceForTheCopyIsStillTakenNamingTheBackup("{copy}", Backup));
        Assert.Equal(Key("theCopyCouldNotBeMadeHidden"),
            ClassChangeWording.TheCopyCouldNotBeMadeHidden("{page}", "{copy}", null));
        Assert.Equal(Key("theCopyCouldNotBeMadeHiddenNamingTheBackup"),
            ClassChangeWording.TheCopyCouldNotBeMadeHiddenNamingTheBackup("{page}", "{copy}", Backup));
    }
    /// <summary>#346: the seven sentences the mac's #174/#185 made keys, rendered as the contract renders them.</summary>
    [Fact]
    public void TheAlreadyAndMakingRoomSentencesAreTheContracts()
    {
        Assert.Equal(Key("alreadyPublishedOne"), AssistWording.AlreadyPublishedOne);
        Assert.Equal(Key("alreadyHiddenOne"), AssistWording.AlreadyHiddenOne);
        Assert.Equal(Key("alreadyPublishedSeveral"), AssistWording.AlreadyPublishedSeveral);
        Assert.Equal(Key("alreadyHiddenSeveral"), AssistWording.AlreadyHiddenSeveral);
        Assert.Equal(Key("unitAlreadyPublished"), AssistWording.UnitAlreadyPublished("Unit", 4));
        Assert.Equal(Key("unitAlreadyHidden"), AssistWording.UnitAlreadyHidden("Unit", 4));
        Assert.Equal(Key("lookTheSectionOverBeforePublishing"), AssistWording.LookTheSectionOverBeforePublishing);
        Assert.Equal(Key("makingRoomCannotBeUndone"), AssistWording.MakingRoomCannotBeUndone);
        // The plan's key is the one class-planning.json -> duplication.undoRule.planWarns names.
        Assert.Equal("wording.makingRoomCannotBeUndone",
            ContractLoader.LoadJson("class-planning.json")["duplication"]!["undoRule"]!["planWarns"]!.ToString());
    }
}
