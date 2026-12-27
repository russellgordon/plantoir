using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Plantoir.Core.Assist;
using Plantoir.Core.Catalogs;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Tests;

/// <summary>
/// #1031: in a club every sentence says the club's word, by one rule (the
/// <c>ForAMeeting</c> twin beside the class form, <c>shared-rules.json</c> →
/// <c>clubWords</c>); an ordinary course reads the class form, letter for
/// letter. Each pair is asked of the code that says it, once per noun, and
/// compared with the contract's two sentences.
/// </summary>
public sealed class ClubWordsTests
{
    private static readonly Regex TheOrdinaryWord = new(@"\b[Cc]lass(es)?\b");

    private static JsonNode Rules => ContractLoader.LoadJson("shared-rules.json");
    private static JsonNode Assist => ContractLoader.LoadJson("assist-wording.json")["wording"]!;

    /// <summary>Both nouns of one sentence: the contract's class form, its twin, and no "class" left in the twin.</summary>
    private static void Pair(JsonNode holder, string key, Func<ClassNoun, string> said)
    {
        string inAClub = holder[key + "ForAMeeting"]!.ToString();
        Assert.Equal(holder[key]!.ToString(), said(ClassNoun.Class));
        Assert.Equal(inAClub, said(ClassNoun.Meeting));
        Assert.DoesNotMatch(TheOrdinaryWord, inAClub);
    }

    private static CourseConfiguration Course(string? noun)
    {
        string recorded = noun is null ? "" : $", \"class_noun\": \"{noun}\", \"class_page_scheme\": \"numbered\"";
        string json = "{\"course_code\": \"CODING\", \"course_name\": \"N\", \"section_numbers\": [1], \"unit_word\": \"Week\"" + recorded + "}";
        return CourseConfiguration.FromBytes(Encoding.UTF8.GetBytes(json));
    }

    private static CourseConfiguration CourseFor(ClassNoun noun) => Course(noun == ClassNoun.Meeting ? "meeting" : null);

    private static JsonNode TrailRow(string @event)
    {
        foreach (var row in Rules["activityTrail"]!["mustRecord"]!.AsArray())
            if (row!["event"]!.ToString() == @event) return row;
        throw new Xunit.Sdk.XunitException($"no trail row called {@event}");
    }

    [Fact]
    public void ThePartWayWordsAreTheCoursesOwn()
    {
        var words = new Dictionary<string, PartWayWhat>
        {
            ["partWayTheClassDates"] = PartWayWhat.TheClassDates,
            ["partWayTheClasses"] = PartWayWhat.TheClasses,
            ["partWayTheClassesAndTheCopy"] = PartWayWhat.TheClassesAndTheCopy,
            ["partWayTheCopyOfTheClass"] = PartWayWhat.TheCopyOfTheClass,
            ["partWayTheSectionsClassDates"] = PartWayWhat.TheSectionsClassDates,
            ["partWayTheClassesYouMadeRoomAmong"] = PartWayWhat.TheClassesYouMadeRoomAmong,
            ["partWayTheClassesYouAskedFor"] = PartWayWhat.TheClassesYouAskedFor,
        };
        Assert.Equal(Enum.GetValues<PartWayWhat>().Length, words.Count);
        foreach (var (key, what) in words) Pair(Assist, key, noun => AssistWording.PartWay(what, noun));
    }

    /// <summary>The four sentences only Windows says (<c>clubWords.onWindows</c>): the block holds these and no other.</summary>
    [Fact]
    public void TheWordsSaidOnlyOnWindowsAreTheCoursesOwn()
    {
        JsonObject words = Rules["clubWords"]!["onWindows"]!.AsObject();
        Pair(words, "noClassBetweenTheseDays", noun => AssistWording.NoClassBetweenTheseDays("{from}", "{until}", noun));
        Pair(words, "classDatesInUseElsewhere", AssistWording.ClassDatesInUseElsewhere);
        Pair(words, "classDatesNotRead", AssistWording.ClassDatesNotRead);
        Pair(words, "classDatesNotReadWindowsSaid", noun => AssistWording.ClassDatesNotReadWindowsSaid("{reason}", noun));
        Assert.Equal(9, words.Count);
    }

    [Fact]
    public void TheAssistantsOtherWordsAreTheCoursesOwn()
    {
        Pair(Assist, "undoneReDatedWhatTheClassesUse", noun => AssistWorkspace.WhatAReDateDid(0, noun));
        Pair(Assist, "undoneReDatedTheClasses", noun => AssistWorkspace.WhatAReDateDid(3, noun));
        Pair(Assist, "trailChoseToAddTheNextClass", noun =>
            AssistAgent.NextClassPointedLine(AssistNextClassUnits.Kind.NewUnit, noun).Replace("asked for a new unit", "{asked}"));
    }

    [Fact]
    public void AScheduledDeploysPlanIsInTheCoursesWord()
    {
        var plan = new ScheduledDeploy
        {
            CourseCode = "CODING", SectionNumber = 1, When = new DateTime(2099, 1, 1, 6, 30, 0), Destination = "Cloudflare Pages",
            ClassesNamed = new[] { ("Week 2", (bool?)true) },
        };
        Assert.Equal(plan.Describe(), plan.Describe(ClassNoun.Class));
        const string key = "theClassesThisDeployCarries";
        Assert.Contains(Assist[key]!.ToString(), plan.Describe());
        Assert.Contains(Assist[key + "ForAMeeting"]!.ToString(), plan.Describe(ClassNoun.Meeting));
        Assert.DoesNotMatch(TheOrdinaryWord, plan.Describe(ClassNoun.Meeting));
    }

    [Fact]
    public void AnUndoSaysTheTeachersWordsAndKeepsTheModels()
    {
        string file = Path.Combine(Path.GetTempPath(), "club-words-" + Guid.NewGuid().ToString("N") + ".md");
        File.WriteAllText(file, "after");
        try
        {
            var history = new UndoHistory();
            using (var recording = UndoHistory.Record(history, "re-dated 3 classes and what they use"))
            {
                recording.Describe("re-dated 3 classes and what they use", "re-dated 3 meetings and what they use");
                history.Touch(file, "before");
                history.Wrote(file, "after");
                recording.Done();
            }
            UndoResult result = history.Undo();
            Assert.Equal("re-dated 3 classes and what they use", result.Description);
            Assert.Equal("re-dated 3 meetings and what they use", result.DescriptionForTheTeacher);
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public void TheLinksSheetSaysTheCoursesWord()
    {
        JsonNode wording = Rules["linksChecklist"]!["wording"]!;
        foreach (string key in new[] { "fromAClassHeading", "classesHeading", "firstUsedIn", "classRow", "comesWithAClass", "frontPageStaysPut", "datedAsTheFirstClass" })
            Assert.DoesNotMatch(TheOrdinaryWord, wording[key + "ForAMeeting"]!.ToString());

        LinksChecklistSheet Sheet(ClassNoun noun) => new()
        {
            CourseCode = "CODING", Section = 1, Noun = noun, Rows = Array.Empty<LinksChecklistRow>(),
            Ticks = new Dictionary<string, bool>(), Brings = new Dictionary<string, IReadOnlyList<string>>(),
            BringsCount = new Dictionary<string, int>(), RowTitles = new Dictionary<string, string>(), NameOf = place => place,
        };
        var row = new LinksChecklistRow("Week 2", LinksChecklist.ClassGroup, Ticked: false, DependsOn: Array.Empty<string>());
        Pair(wording, "classRow", noun => Sheet(noun).SecondLine(row));
    }

    [Fact]
    public void CopyingAPageSaysTheWordOfTheCourseCopiedFrom()
    {
        JsonNode wording = Rules["copyingAPageBetweenCourses"]!["wording"]!;
        foreach (string key in new[]
                 {
                     "aClassPageWillBeLeftAlone", "aPageInsideOneSectionsFolderWillNotBeCopied",
                     "aClassPageWasLeftAlone", "aPageInsideOneSectionsFolderIsNotCopied",
                 })
            Pair(wording, key, noun => CopyPageWording.Templates[CopyPageWording.KeyFor(key, noun)]);
        Assert.Equal("nothingWasCopied", CopyPageWording.KeyFor("nothingWasCopied", ClassNoun.Meeting));
    }

    [Fact]
    public void RestoringOneSectionSaysTheCoursesWord()
    {
        JsonNode block = ContractLoader.LoadJson("course-management.json")["backups"]!["restoreOneSection"]!;
        Pair(block["questionRows"]![2]!, "value", noun => OneSectionRestoreWording.Rows("CODING", 1, "before", "when", noun)[2].Value);
        Pair(block["wording"]!, "namingChanged", noun =>
            OneSectionRestoreWording.NamingChanged(1, "CODING", noun).Replace("Section 1 ", "Section {N} ").Replace("CODING", "{CODE}"));
    }

    [Fact]
    public void CourseSettingsSaysTheCoursesWord()
    {
        Pair(Rules["wizard"]!["clubToggle"]!["settingsRows"]!, "pageNaming", noun =>
            ClassPageSchemes.Say(noun, ClubSettingsRows.PageNamingLabel, ClubSettingsRows.PageNamingLabelForAMeeting));
        Assert.Equal(ClubSettingsRows.PageNamingLabelForAMeeting, ClubSettingsRows.Shown(Course("meeting"))[0].Label);
        Pair(Rules["specialNames"]!["renameUnitWord"]!, "rowCaptionNumbered", noun => UnitWordRenameWording.RowCaptionNumbered("{word}", noun));
        Pair(Rules["specialFoldersHelp"]!["rows"]![0]!, "why", noun => SpecialFoldersHelp.Entries(CourseFor(noun))[0].Why);
        Pair(Rules["specialNames"]!["lastPerSectionFolderBlocked"]!, "reason", noun =>
            ClassPageSchemes.Say(noun, SpecialNames.LastPerSectionFolderBlocked, SpecialNames.LastPerSectionFolderBlockedForAMeeting));
        Pair(Rules["specialNames"]!["classFolderBlocked"]!, "reason", noun => SpecialNames.ClassFolderBlockedFor("{folder}", noun));
        Pair(Rules["courseSettingsWording"]!, "printingBlankClassNumber", noun => CourseSettingsWording.PrintingBlank("class_number", noun));
        Pair(Rules["printablePages"]!["words"]!, "blankClassNumber", noun => CourseSettingsWording.PrintingBlank("class_number", noun));
        foreach (ClassNoun noun in new[] { ClassNoun.Class, ClassNoun.Meeting })
            Assert.Equal(noun, CourseSettingsProtection.For(CourseFor(noun), Array.Empty<WalkedFolder>()).Noun);
    }

    [Fact]
    public void TheSectionPreviewSaysTheCoursesWord()
    {
        JsonNode wording = Rules["courseSettingsWording"]!;
        Pair(wording, "sectionPreviewWelcome", noun =>
            ClassPageSchemes.Say(noun, CourseSettingsWording.SectionPreviewWelcome, CourseSettingsWording.SectionPreviewWelcomeForAMeeting));
        Pair(wording, "sectionPreviewWelcomeLink", noun =>
            ClassPageSchemes.Say(noun, CourseSettingsWording.SectionPreviewWelcomeLink, CourseSettingsWording.SectionPreviewWelcomeLinkForAMeeting));
        // The welcome link is drawn by finding it in the welcome sentence.
        Assert.Contains(CourseSettingsWording.SectionPreviewWelcomeLinkForAMeeting, CourseSettingsWording.SectionPreviewWelcomeForAMeeting);
        var sidebar = new List<string>();
        foreach (var name in wording["sectionPreviewSidebarForAMeeting"]!.AsArray()) sidebar.Add(name!.ToString());
        Assert.Equal(sidebar, CourseSettingsWording.SectionPreviewSidebarForAMeeting);
        Assert.Equal(ClassNoun.Meeting, SectionPreviewLook.For(Course("meeting"), 1, Array.Empty<ColourScheme>()).Noun);
        Assert.Equal(ClassNoun.Class, SectionPreviewLook.For(Course(null), 1, Array.Empty<ColourScheme>()).Noun);
    }

    [Fact]
    public void TheTrailSaysTheCoursesWord()
    {
        JsonNode copy = TrailRow("class copy not made");
        Pair(copy, "lineThePlaceIsTaken", ActivityTrail.CopyPlaceTakenLine);
        Pair(copy, "lineNotCertainlyHidden", ActivityTrail.CopyNotCertainlyHiddenLine);
        JsonNode left = TrailRow("page settings left as they were");
        Pair(left, "actMakingRoom", ActivityTrail.MakingRoomAct);
        Pair(left, "actReDating", ActivityTrail.ReDatingAct);

        Assert.Equal("asked about classes dated after the next class at Deploy — 3 flagged, 1 hidden, 2 kept published",
                     ClassesDatedLater.AskedLine("Deploy", 3, 1, 2));
        Assert.Equal("asked about meetings dated after the next meeting at Deploy — 3 flagged, 1 hidden, 2 kept published",
                     ClassesDatedLater.AskedLine("Deploy", 3, 1, 2, ClassNoun.Meeting));
        Assert.Equal("asked about meetings dated after the next meeting at Deploy — 3 flagged, cancelled",
                     ClassesDatedLater.CancelledLine("Deploy", 3, ClassNoun.Meeting));
        Assert.Equal("a deploy was held back for classes dated after the next class — 1 class with no answer",
                     ClassesDatedLater.HeldBackLine(1));
        Assert.Equal("a deploy was held back for meetings dated after the next meeting — 2 meetings with no answer",
                     ClassesDatedLater.HeldBackLine(2, ClassNoun.Meeting));
        Assert.Equal("3 meetings", StartOfYearWording.ClassesCounted(3, ClassNoun.Meeting));
        Assert.Equal("1 class", StartOfYearWording.ClassesCounted(1));
    }

    [Fact]
    public void TheBuildsReportAndThePreviewSayTheCoursesWord()
    {
        const string report = "PLANTOIR_DATED: {\"course\": \"CODING\", \"section\": 1, \"pages\": [\"Tasks/One\"]";
        Assert.Equal("the build gave 1 page the date of their class: Tasks/One",
                     PagesDatedByTheBuild.Parse(report + "}")!.TrailSentence);
        Assert.Equal("the build gave 1 page the date of their meeting: Tasks/One",
                     PagesDatedByTheBuild.Parse(report + ", \"noun\": \"meeting\"}")!.TrailSentence);
        Pair(Rules["previewStartPage"]!["cases"]![8]!, "trail", noun =>
            PreviewStartPage.Decide(atLastViewed: true, remembered: "Unit-1", answer: null, frontPageWasJustChanged: true, noun).Trail!);
    }
}
