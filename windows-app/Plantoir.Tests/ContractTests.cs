using System.Globalization;
using System.Reflection;
using System.Text.Json.Nodes;
using Plantoir.Core;
using Plantoir.Core.Assist;
using Plantoir.Core.Catalogs;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Tests;

public class ContractTests
{
    /// <summary>
    /// One hand-compared sentence of <c>assist-wording.json</c>: equal to the
    /// file, unless <see cref="NamedGapLedger.AssistWordingSaidDifferently"/>
    /// holds the key, and then it must still DIFFER (the entry fails, saying
    /// to delete it, the day the words match). For a sentence this app has a
    /// member for and says in older words, which the
    /// <see cref="NamedGapLedger.AssistWordingKeys"/> walk cannot hold, since
    /// the member exists.
    /// </summary>
    internal static void SaidAsTheContract(JsonObject wording, string key, string said, ISet<string>? heldAndAsked = null,
                                           IEnumerable<NamedGapLedger.Entry>? entries = null)
    {
        string expected = wording[key]!.ToString();
        if (NamedGapLedger.Holding(NamedGapLedger.AssistWordingSaidDifferently, key, entries ?? NamedGapLedger.All) is { } owed)
        {
            heldAndAsked?.Add(key);
            Assert.False(expected == said, NamedGapLedger.ClosedMessage(owed));
            return;
        }
        Assert.Equal(expected, said);
    }

    /// <summary>
    /// <c>assist-wording.json</c> → <c>wording</c> is THE list (#157): every key
    /// is walked by reflection, in both directions, rather than named here one
    /// line at a time. A key the mac adds with no member here goes red naming
    /// itself; a member here with no key goes red too, unless it is one of the
    /// sentences this app says and the mac says differently
    /// (<see cref="WindowsOnlyWording"/>). A key this app does not carry yet is
    /// held open BY NAME in <see cref="NamedGapLedger"/> against the issue that
    /// owns it, and the ledger fails the day it starts existing.
    ///
    /// <para>What is compared. A key is resolved to a public static member of
    /// the same name (first letter upper-cased) on <c>AssistWording</c>, then on
    /// <c>ClassChangeWording</c>, where the duplicate-and-copy sentences live. A
    /// constant is compared with the file WHOLE. A method cannot be compared
    /// generically — its example values live in the file, not in its
    /// signature — so the methods keep their hand-written calls below, with the
    /// placeholder convention of the generator ("{course}", "{section}", 2).</para>
    /// </summary>
    [Fact]
    public void AssistWording_MatchesContract()
    {
        var doc = ContractLoader.LoadJson("assist-wording.json");
        var wording = doc["wording"]!.AsObject();

        // ---- The methods, by hand: their example values come from the file.
        Assert.Equal(wording["deployed"]!.ToString(), AssistWording.Deployed("{course}", "{section}"));
        Assert.Equal(wording["couldNotBuildBeforeDeploying"]!.ToString(), AssistWording.CouldNotBuildBeforeDeploying("{course}", "{section}"));
        Assert.Equal(wording["deployDidNotFinish"]!.ToString(), AssistWording.DeployDidNotFinish("{course}", "{section}"));
        Assert.Equal(wording["sectionIsBusy"]!.ToString(), AssistWording.SectionIsBusy("{course}", "{section}"));
        Assert.Equal(wording["courseIsBusy"]!.ToString(), AssistWording.CourseIsBusy("{course}"));
        var heldAndAsked = new HashSet<string>(StringComparer.Ordinal);
        SaidAsTheContract(wording, "courseIsBeingBuiltElsewhere", AssistWording.CourseIsBeingBuiltElsewhere("{course}"), heldAndAsked);
        Assert.Equal(wording["sectionIsBeingBuiltElsewhere"]!.ToString(), AssistWording.SectionIsBeingBuiltElsewhere("{course}", "{section}"));
        Assert.Equal(wording["deployWentOutTo"]!.ToString(), AssistWording.DeployWentOutTo("{destinations}"));

        Assert.Equal(wording["previewIsRebuilding"]!.ToString(), AssistWording.PreviewIsRebuilding("{course}", "{section}"));
        Assert.Equal(wording["builtWithNoWindowOpen"]!.ToString(), AssistWording.BuiltWithNoWindowOpen("{course}", "{section}"));
        Assert.Equal(wording["rebuiltForACallerWithNoWindow"]!.ToString(), AssistWording.RebuiltForACallerWithNoWindow("{course}", "{section}"));
        Assert.Equal(wording["previewDidNotBuild"]!.ToString(), AssistWording.PreviewDidNotBuild("{course}", "{section}"));
        Assert.Equal(wording["previewDidNotBuildForACallerWithNoWindow"]!.ToString(),
                     AssistWording.PreviewDidNotBuildForACallerWithNoWindow("{course}", "{section}"));
        Assert.Equal(wording["previewDidNotBuildBecause"]!.ToString(),
                     AssistWording.PreviewDidNotBuildBecause("{course}", "{section}", "{reason}"));

        Assert.Equal(wording["undid"]!.ToString(), AssistWording.Undid("{change}"));
        Assert.Equal(wording["undidPartly"]!.ToString(), AssistWording.UndidPartly("{change}", 2));
        Assert.Equal(wording["couldNotUndo"]!.ToString(), AssistWording.CouldNotUndo("{change}", 2));
        // The assistant window's replies to "undo that" and "redo that" (#1090).
        Assert.Equal(wording["editUndoDone"]!.ToString(), AssistWording.EditUndoDone("{title}"));
        Assert.Equal(wording["editRedoDone"]!.ToString(), AssistWording.EditRedoDone("{title}"));
        // After Cancel at the Obsidian question (Round 37 number 3): {step} is the title less its verb.
        Assert.Equal(wording["editUndoCancelled"]!.ToString(), AssistWording.EditUndoCancelled("Undo {step}"));
        Assert.Equal(wording["editRedoCancelled"]!.ToString(), AssistWording.EditRedoCancelled("Redo {step}"));

        // Ruling 132: hiding pages, and the section check when every link works.
        Assert.Equal(wording["pageIsNowHidden"]!.ToString(), AssistWording.PagesAreNowHidden(1));
        Assert.Equal(wording["pagesAreNowHidden"]!.ToString(), AssistWording.PagesAreNowHidden(3));
        Assert.Equal(wording["everyLinkWorks"]!.ToString(), AssistWording.EveryLinkWorks);

        // Both said straight to a teacher now that "back up this course" and
        // "what does publishing mean?" are fixed phrasings, matched in code.
        Assert.Equal(wording["backedUpCourse"]!.ToString().Replace("{when}", Plantoir.Core.SharedMedia.SharedMediaWording.ShownInBackups("{course}_backup_2026-09-08_190000.zip").When),
                     AssistWording.BackedUpCourse("{course}", "{course}_backup_2026-09-08_190000.zip"));
        // Ruling 223.3: said by the assistant window's Restore Section N.
        Assert.Equal(wording["backupCouldNotBeRead"]!.ToString().Replace("{when}", Plantoir.Core.SharedMedia.SharedMediaWording.ShownInBackups("{course}_backup_2026-09-08_190000.zip").When),
                     AssistWording.BackupCouldNotBeRead("{course}_backup_2026-09-08_190000.zip"));
        Assert.Equal(wording["publishingAlreadyExplained"]!.ToString(),
                     AssistWording.PublishingAlreadyExplained("{course}", "{section}"));

        // The two with a value in them carry the generator's own example.
        Assert.Equal(wording["rolloverStartedANewWebsite"]!.ToString(),
                     AssistWording.RolloverStartedANewWebsite(
                         ".netlify_sites/section1.previous-2026-09-08_071500.json"));
        Assert.Equal(wording["rolloverCouldNotStartANewWebsite"]!.ToString(),
                     AssistWording.RolloverCouldNotStartANewWebsite(".netlify_sites/section1.json"));
        Assert.Equal(wording["rolloverCouldNotTell"]!.ToString(), AssistWording.RolloverCouldNotTell);
        // The assistants' reply when a new address needs a word (#915, ruling 209.5).
        Assert.Equal(wording["rolloverNeedsAWord"]!.ToString(), AssistWording.RolloverNeedsAWord("{example}"));
        Assert.Equal(wording["rolloverSayTheWord"]!.ToString(), AssistWording.RolloverSayTheWord("{example}"));

        // The class-planning sentences hoisted on 2026-09-30, with the
        // generator's own examples.
        Assert.Equal(wording["madeRoom"]!.ToString(), AssistWording.MadeRoom(1, "Unit 3, Day 4"));
        Assert.Equal(wording["movedToLaterDays"]!.ToString(), AssistWording.MovedToLaterDays(3));
        Assert.Equal(wording["movesAndBecomesADraft"]!.ToString(), AssistWording.MovesAndBecomesADraft("{page}", "2026-12-15"));
        Assert.Equal(wording["publishedTheClassOn"]!.ToString(), AssistWording.PublishedTheClassOn("2026-09-14"));
        Assert.Equal(wording["reDatingOntoTheDatesOnFile"]!.ToString(), AssistWording.ReDatingOntoTheDatesOnFile("{course}", "{section}"));
        Assert.Equal(wording["theNextWouldFallOn"]!.ToString(), AssistWording.TheNextWouldFallOn("2026-09-14", "Monday"));

        // #352 (mac #197) and #203 / #342 (mac #173 / #201): methods, so the
        // value walk below cannot see them; rendered here with the
        // contract's own placeholders and literal titles.
        Assert.Equal(wording["everyPageIsNotAPageToPublish"]!.ToString(), AssistWording.EveryPageIsNotAPageToPublish("{example}"));
        Assert.Equal(wording["everyPageIsNotAPageToHide"]!.ToString(), AssistWording.EveryPageIsNotAPageToHide("{example}"));
        Assert.Equal(wording["noPageCalled"]!.ToString(), AssistWording.NoPageCalled("{course}", "{section}", "{page}"));
        Assert.Equal(wording["noPagesCalled"]!.ToString(), AssistWording.NoPagesCalled("{course}", "{section}", "{pages}"));
        Assert.Equal(wording["linkedClassWasLeftAlone"]!.ToString(), AssistWording.LinkedClassWasLeftAlone(new[] { "Unit 2, Day 4" }));
        Assert.Equal(wording["linkedClassesWereLeftAlone"]!.ToString(),
                     AssistWording.LinkedClassesWereLeftAlone(new[] { "Unit 2, Day 4", "Unit 2, Day 5" }));
        Assert.Equal(wording["linkedClassStaysVisible"]!.ToString(), AssistWording.LinkedClassStaysVisible("Unit 2, Day 4"));
        // #305 (mac #167): the links answer.
        Assert.Equal(wording["pageLinksTo"]!.ToString(), AssistWording.PageLinksTo("{page}"));
        Assert.Equal(wording["pageLinksToNothing"]!.ToString(), AssistWording.PageLinksToNothing("{page}"));
        Assert.Equal(wording["morePagesThanOneAreCalled"]!.ToString(), AssistWording.MorePagesThanOneAreCalled("{course}", "{section}", "{page}"));
        Assert.Equal(wording["pageCouldNotBeRead"]!.ToString(), AssistWording.PageCouldNotBeRead("{page}"));

        // #281/#288: rendered by running this app's own functions on the
        // inputs the generator used, so the keys test the code path rather
        // than a template.
        Assert.Equal(wording["morningOrEvening"]!.ToString(),
                     AssistWording.MorningOrEvening(AssistCardCommand.MorningOrEvening("deploy at 6:30")!));
        Assert.Equal(wording["sayTheTimeAs"]!.ToString(),
                     AssistWording.SayTheTimeAs(AssistCardCommand.TimeToSayAs("deploy at 6.30 pm")!));
        Assert.Equal(wording["sayTheTimeAsWithoutTheComma"]!.ToString(),
                     AssistWording.SayTheTimeAs(AssistCardCommand.TimeToSayAs("deploy at 6:30 pm,")!));

        // #180: a call the model made for another course.
        Assert.Equal(wording["askedAboutAnotherCourse"]!.ToString(),
                     AssistWording.AskedAboutAnotherCourse("{course}", "{otherCourse}"));
        Assert.Equal(wording["askedAboutACourseThatIsNotHere"]!.ToString(),
                     AssistWording.AskedAboutACourseThatIsNotHere("{course}", "{otherCourse}"));

        // #274 (mac #267): the class/meeting pairs, each rendered with the
        // generator's own example values. The meeting form is the TEACHER's
        // copy only — ClubNounTests pins that it never reaches the model.
        void Pair(string key, string forAClass, string forAMeeting)
        {
            Assert.Equal(wording[key]!.ToString(), forAClass);
            Assert.Equal(wording[key + "ForAMeeting"]!.ToString(), forAMeeting);
        }
        // #392 (mac #379).
        Assert.Equal(wording["linksIntoHiddenPagesWillBeOffered"]!.ToString(),
                     AssistWording.LinksIntoHiddenPagesWillBeOffered("{course}", "{section}"));
        Pair("addedTheNextPage", AssistWording.AddedTheNextPage, AssistWording.AddedTheNextPageForAMeeting);
        Pair("allScheduledDatesHaveConcluded",
             AssistWording.AllScheduledDatesHaveConcluded(12, "{course}", "{section}", "Tuesday", "2026-12-15"),
             AssistWording.AllScheduledDatesHaveConcludedForAMeeting(12, "{course}", "{section}", "Tuesday", "2026-12-15"));
        Pair("datesForTheNextPage", AssistWording.DatesForTheNextPage, AssistWording.DatesForTheNextPageForAMeeting);
        Pair("datesNotGivenYet", AssistWording.DatesNotGivenYet, AssistWording.DatesNotGivenYetForAMeeting);
        Pair("datesToDuplicate", AssistWording.DatesToDuplicate, AssistWording.DatesToDuplicateForAMeeting);
        Pair("datesToFindADaysPage", AssistWording.DatesToFindADaysPage, AssistWording.DatesToFindADaysPageForAMeeting);
        Pair("datesToReDate", AssistWording.DatesToReDate, AssistWording.DatesToReDateForAMeeting);
        Pair("datesToReplace", AssistWording.DatesToReplace("{course}", "{section}"),
             AssistWording.DatesToReplaceForAMeeting("{course}", "{section}"));
        Pair("everyDateIsSpokenFor", AssistWording.EveryDateIsSpokenFor, AssistWording.EveryDateIsSpokenForForAMeeting);
        Assert.Equal(wording["linkedClassStaysVisibleForAMeeting"]!.ToString(), AssistWording.LinkedClassStaysVisibleForAMeeting("Week 4"));
        Assert.Equal(wording["linkedClassWasLeftAloneForAMeeting"]!.ToString(), AssistWording.LinkedClassWasLeftAloneForAMeeting(new[] { "Week 4" }));
        Assert.Equal(wording["linkedClassesWereLeftAloneForAMeeting"]!.ToString(),
                     AssistWording.LinkedClassesWereLeftAloneForAMeeting(new[] { "Week 4", "Week 5" }));
        Assert.Equal(wording["madeRoomForAMeeting"]!.ToString(), AssistWording.MadeRoomForAMeeting(1, "Week 5"));
        Pair("mayIAskForYourDates", AssistWording.MayIAskForYourDates, AssistWording.MayIAskForYourDatesForAMeeting);
        Pair("movedToLaterDays", AssistWording.MovedToLaterDays(3), AssistWording.MovedToLaterDaysForAMeeting(3));
        Pair("movesAndBecomesADraft", AssistWording.MovesAndBecomesADraft("{page}", "2026-12-15"),
             AssistWording.MovesAndBecomesADraftForAMeeting("{page}", "2026-12-15"));
        Pair("movesToTheFirstDay", AssistWording.MovesToTheFirstDay("{page}", "2026-09-08"),
             AssistWording.MovesToTheFirstDayForAMeeting("{page}", "2026-09-08"));
        Pair("otherClassesWouldMoveAndLinksFollow", ClassChangeWording.OtherClassesWouldMoveAndLinksFollow(2),
             ClassChangeWording.OtherClassesWouldMoveAndLinksFollowForAMeeting(2));
        Pair("otherClassesWouldMoveKeepingTheirNames", ClassChangeWording.OtherClassesWouldMoveKeepingTheirNames(2),
             ClassChangeWording.OtherClassesWouldMoveKeepingTheirNamesForAMeeting(2));
        Pair("pagesAcrossTheDates", AssistWording.PagesAcrossTheDates("{course}", "{section}", 4, 12, 8),
             AssistWording.PagesAcrossTheDatesForAMeeting("{course}", "{section}", 4, 12, 8));
        Pair("pagesRunFrom", AssistWording.PagesRunFrom(12, "2026-09-08", "Tuesday", "2026-12-15", "Tuesday"),
             AssistWording.PagesRunFromForAMeeting(12, "2026-09-08", "Tuesday", "2026-12-15", "Tuesday"));
        Pair("pagesWithNoDayOfTheirOwn", AssistWording.PagesWithNoDayOfTheirOwn(2, "2026-12-15"),
             AssistWording.PagesWithNoDayOfTheirOwnForAMeeting(2, "2026-12-15"));
        Pair("publishedTheClassOn", AssistWording.PublishedTheClassOn("2026-09-14"), AssistWording.PublishedTheClassOnForAMeeting("2026-09-14"));
        // Ruling 223.13: more than one class published by its date.
        Pair("publishedTheClassesOn", AssistWording.PublishedTheClassesOn(2, "2026-09-14"),
             AssistWording.PublishedTheClassesOnForAMeeting(2, "2026-09-14"));
        Pair("publishedTheClassOn", AssistWording.PublishedTheClassesOn(1, "2026-09-14"),
             AssistWording.PublishedTheClassesOnForAMeeting(1, "2026-09-14"));
        Pair("reDated", AssistWording.ReDated(12, 5), AssistWording.ReDatedForAMeeting(12, 5));
        Pair("reDatedOnlyPagesTheyUse", AssistWording.ReDatedOnlyPagesTheyUse(3), AssistWording.ReDatedOnlyPagesTheyUseForAMeeting(3));
        Pair("reDatingOntoTheDatesOnFile", AssistWording.ReDatingOntoTheDatesOnFile("{course}", "{section}"),
             AssistWording.ReDatingOntoTheDatesOnFileForAMeeting("{course}", "{section}"));
        Pair("linkedOnlyFromHiddenClasses", AssistWording.LinkedOnlyFromHiddenClasses(2), AssistWording.LinkedOnlyFromHiddenClassesForAMeeting(2));
        Pair("linkedOnlyFromHiddenClassesWhatToDo", AssistWording.LinkedOnlyFromHiddenClassesWhatToDo(),
             AssistWording.LinkedOnlyFromHiddenClassesWhatToDoForAMeeting());
        Pair("sharingTheLastDay", AssistWording.SharingTheLastDay, AssistWording.SharingTheLastDayForAMeeting);
        Pair("spareDatesAfterThese", AssistWording.SpareDatesAfterThese(3, "timetable.xlsx, block H"),
             AssistWording.SpareDatesAfterTheseForAMeeting(3, "timetable.xlsx, block H"));
        Pair("theNextWouldFallOn", AssistWording.TheNextWouldFallOn("2026-09-14", "Monday"),
             AssistWording.TheNextWouldFallOnForAMeeting("2026-09-14", "Monday"));
        Pair("theSemesterBegins", AssistWording.TheSemesterBegins("Tuesday", "2026-09-08", 3),
             AssistWording.TheSemesterBeginsForAMeeting("Tuesday", "2026-09-08", 3));
        Pair("wouldAddPages", AssistWording.WouldAddPages(1, "Unit 4", "{course}", "{section}"),
             AssistWording.WouldAddPagesForAMeeting(1, "{course}", "{section}"));
        Pair("wouldMakeRoom", AssistWording.WouldMakeRoom(2, "Unit 3, Day 4", "{course}", "{section}"),
             AssistWording.WouldMakeRoomForAMeeting(2, "Week 5", "{course}", "{section}"));
        Pair("yourNextUpcoming", AssistWording.YourNextUpcoming(3, "{course}", "{section}"),
             AssistWording.YourNextUpcomingForAMeeting(3, "{course}", "{section}"));

        // #241: a course kept for reference.
        Assert.Equal(wording["askedAboutAReferenceCourse"]!.ToString(),
                     AssistWording.AskedAboutAReferenceCourse("{course}", "{otherCourse}"));
        Assert.Equal(wording["deployRefusedForAReferenceCourse"]!.ToString(),
                     AssistWording.DeployRefusedForAReferenceCourse("{course}"));

        // #308 (mac #186): the pages the writer declined, named — rendered with
        // the generator's own example titles (one; five, of which three are named).
        var five = new[] { "Unit 2, Day 4", "Unit 2, Day 5", "Unit 2, Day 6", "Unit 2, Day 7", "Unit 2, Day 8" };
        Assert.Equal(wording["pagesWhoseSettingsCannotBeAddedTo"]!.ToString(),
                     AssistWording.PagesWhoseSettingsCannotBeAddedTo(new[] { "Unit 2, Day 4" }));
        Assert.Equal(wording["pagesWhoseSettingsCannotBeAddedToNamingSeveral"]!.ToString(),
                     AssistWording.PagesWhoseSettingsCannotBeAddedToNamingSeveral(five));
        Assert.Equal(wording["pagesWhoseSettingsCannotBeAddedToNamingSeveral"]!.ToString(),
                     AssistWording.PagesWhoseSettingsCannotBeAddedTo(five));
        Assert.Equal(wording["pageWhoseNewDateCouldNotBeSet"]!.ToString(),
                     AssistWording.PageWhoseNewDateCouldNotBeSet("Unit 2, Day 4"));
        Assert.Equal(wording["pagesWhoseNewDatesCouldNotBeSet"]!.ToString(),
                     AssistWording.PagesWhoseNewDatesCouldNotBeSet(new[] { "Unit 2, Day 4", "Unit 2, Day 5" }));

        // #436 (mac #433 / #412 / #425): what an outside assistant meets, a
        // publish that stopped part way, and making room's unfinished pages —
        // rendered with the contract's own placeholders and example titles.
        Assert.Equal(wording["courseIsBeingBuilt"]!.ToString(), AssistWording.CourseIsBeingBuilt("{course}"));
        Assert.Equal(wording["changesAreSavedPreviewShowsTheOldPages"]!.ToString(),
                     AssistWording.ChangesAreSavedPreviewShowsTheOldPages("{course}", "{section}"));
        Assert.Equal(wording["changesAreSavedWhileTheCourseIsBuilt"]!.ToString(),
                     AssistWording.ChangesAreSavedWhileTheCourseIsBuilt("{course}", "{section}"));
        Assert.Equal(wording["deployClosedAnOpenPreview"]!.ToString(),
                     AssistWording.DeployClosedAnOpenPreview("{course}", "{section}"));
        Assert.Equal(wording["publishStoppedPartWay"]!.ToString(), AssistWording.PublishStoppedPartWay("{what}", "{problem}"));
        SaidAsTheContract(wording, "restoreSectionPutsItBack", AssistWording.RestoreSectionPutsItBack("{section}"), heldAndAsked);
        // Round 34 number 2 (#949 E3d): the note is its first sentence alone until the mac's half.
        SaidAsTheContract(wording, "laterClassesKeptNote", AssistWording.LaterClassesKeptNote, heldAndAsked);
        SaidAsTheContract(wording, "laterClassesKeptNoteForAMeeting", AssistWording.LaterClassesKeptNoteForAMeeting, heldAndAsked);
        Assert.Equal(wording["otherClassesMoved"]!.ToString(), ClassChangeWording.OtherClassesMoved(null));
        Assert.Equal(wording["openEndedPublishRefused"]!.ToString(), AssistWording.OpenEndedPublishRefused("{day}"));
        Assert.Equal(wording["pagesAChangeCouldNotFinish"]!.ToString(),
                     AssistWording.PagesAChangeCouldNotFinish(new[] { "Unit 1, Day 3" }));
        Assert.Equal(wording["pagesAChangeCouldNotFinishNamingSeveral"]!.ToString(),
                     AssistWording.PagesAChangeCouldNotFinish(new[] { "Unit 1, Day 3", "Unit 1, Day 4" }));
        Assert.Equal(wording["pagesAChangeCouldNotFinishNamingSeveral"]!.ToString(),
                     AssistWording.PagesAChangeCouldNotFinishNamingSeveral(new[] { "Unit 1, Day 3", "Unit 1, Day 4" }));

        // #440: settler S3's pointer — the contract holds the INSTANCE for a
        // latest unit of 2 (the generator's fixture, mac AssistContract.swift),
        // never a template, so each form is built with that unit here.
        Assert.Equal(wording["nextClassNeedsItsOwnPhrasing"]!.ToString(),
                     AssistWording.NextClassNeedsItsOwnPhrasing(ClassNoun.Class, 2));
        Assert.Equal(wording["nextClassNeedsItsOwnPhrasingInAModuleCourse"]!.ToString(),
                     AssistWording.NextClassNeedsItsOwnPhrasingInAModuleCourse("Module", ClassNoun.Class, 2));
        Assert.Equal(wording["nextClassNeedsItsOwnPhrasingInANumberedCourse"]!.ToString(),
                     AssistWording.NextClassNeedsItsOwnPhrasingInANumberedCourse(ClassNoun.Meeting));

        // #468 (mac #458): both doors hold the course — rendered with the
        // contract's own placeholder, and the generator's count of 2.
        Assert.Equal(wording["courseIsAlreadyBeingRevised"]!.ToString(), AssistWording.CourseIsAlreadyBeingRevised("{course}"));
        // Since the mac's #783 these nine carry {assistant}, filled by
        // OutsideAssistantNaming (doorCourseHold.naming; DoorCourseHoldTests).
        Assert.Equal(wording["availableOnceYouFinishRevisingWithClaude"]!.ToString(), AssistWording.AvailableOnceYouFinishRevisingWithClaude("{assistant}"));
        Assert.Equal(wording["finishTheClaudeSessionFirst"]!.ToString(), AssistWording.FinishTheClaudeSessionFirst("{assistant}"));
        Assert.Equal(wording["claudeIsRevisingTheCourseRename"]!.ToString(), AssistWording.ClaudeIsRevisingTheCourseRename("{course}", "{assistant}"));
        Assert.Equal(wording["claudeIsRevisingTheCourseRestore"]!.ToString(), AssistWording.ClaudeIsRevisingTheCourseRestore("{course}", "{assistant}"));
        Assert.Equal(wording["claudeIsRevisingTheCourseAddSection"]!.ToString(), AssistWording.ClaudeIsRevisingTheCourseAddSection("{course}", "{assistant}"));
        Assert.Equal(wording["backupKeptForAClaudeSession"]!.ToString(), AssistWording.BackupKeptForAClaudeSession("{course}", "{assistant}"));
        Assert.Equal(wording["backupsKeptForAClaudeSession"]!.ToString(), AssistWording.BackupsKeptForAClaudeSession("{course}", 2, "{assistant}"));
        Assert.Equal(wording["finishTheClaudeSessionToDeleteItsBackup"]!.ToString(),
                     AssistWording.FinishTheClaudeSessionToDeleteItsBackup("{course}", "{assistant}"));
        Assert.Equal(wording["finishTheClaudeSessionToDeleteItsBackups"]!.ToString(),
                     AssistWording.FinishTheClaudeSessionToDeleteItsBackups("{course}", "{assistant}"));

        // #467 (mac #439): a deploy refused while its section was still being deployed.
        SaidAsTheContract(wording, "deployRefusedWhileALaterDeployWorks",
                          AssistWording.DeployRefusedWhileALaterDeployWorks("{course}", "{section}"), heldAndAsked);
        Assert.Equal(wording["deployRefusedWhileItsSectionDeploys"]!.ToString(),
                     AssistWording.DeployRefusedWhileItsSectionDeploys("{course}", "{section}"));
        // #828 (mac #729): another build of the section was in the way.
        Assert.Equal(wording["deployRefusedWhileItsSectionIsBeingBuilt"]!.ToString(),
                     AssistWording.DeployRefusedWhileItsSectionIsBeingBuilt("{course}", "{section}"));

        // #489 (mac #457 batch B): the Section menu's twins and its dialog's
        // words, rendered with the contract's placeholders and the generator's
        // own example titles, counts and day (Monday, 2026-09-14).
        Assert.Equal(wording["changedWhileSavingACopyFromTheMenu"]!.ToString(),
                     AssistWording.ChangedWhileSavingACopyFromTheMenu("{course}", "{section}"));
        Assert.Equal(wording["pagesWhoseSettingsCannotBeAddedToFromTheMenu"]!.ToString(),
                     AssistWording.PagesWhoseSettingsCannotBeAddedToFromTheMenu(new[] { "Unit 2, Day 4" }));
        Assert.Equal(wording["pagesWhoseSettingsCannotBeAddedToFromTheMenuNamingSeveral"]!.ToString(),
                     AssistWording.PagesWhoseSettingsCannotBeAddedToFromTheMenuNamingSeveral(five));
        Assert.Equal(wording["pagesWhoseSettingsCannotBeAddedToFromTheMenuNamingSeveral"]!.ToString(),
                     AssistWording.PagesWhoseSettingsCannotBeAddedToFromTheMenu(five));
        Assert.Equal(wording["pageWhoseNewDateCouldNotBeSetFromTheMenu"]!.ToString(),
                     AssistWording.PageWhoseNewDateCouldNotBeSetFromTheMenu("Unit 2, Day 4"));
        Assert.Equal(wording["pagesWhoseNewDatesCouldNotBeSetFromTheMenu"]!.ToString(),
                     AssistWording.PagesWhoseNewDatesCouldNotBeSetFromTheMenu(new[] { "Unit 2, Day 4", "Unit 2, Day 5" }));
        Assert.Equal(wording["noPageCalledFromTheMenu"]!.ToString(), AssistWording.NoPageCalledFromTheMenu("{page}", "{course}", "{section}"));
        Assert.Equal(wording["noPagesCalledFromTheMenu"]!.ToString(), AssistWording.NoPagesCalledFromTheMenu("{pages}", "{course}", "{section}"));
        Pair("noClassOnFromTheMenu",
             AssistWording.NoClassOnFromTheMenu(new DateOnly(2026, 9, 14), "{course}", "{section}"),
             AssistWording.NoClassOnFromTheMenuForAMeeting(new DateOnly(2026, 9, 14), "{course}", "{section}"));
        Assert.Equal(wording["courseIsBeingCopiedFromTheMenu"]!.ToString(), AssistWording.CourseIsBeingCopiedFromTheMenu("{course}"));
        Assert.Equal(wording["pagesAChangeCouldNotFinishFromTheMenu"]!.ToString(),
                     AssistWording.PagesAChangeCouldNotFinishFromTheMenu(new[] { "Unit 1, Day 3" }));
        Assert.Equal(wording["pagesAChangeCouldNotFinishFromTheMenuNamingSeveral"]!.ToString(),
                     AssistWording.PagesAChangeCouldNotFinishFromTheMenu(new[] { "Unit 1, Day 3", "Unit 1, Day 4" }));
        Assert.Equal(wording["pagesAChangeCouldNotFinishFromTheMenuNamingSeveral"]!.ToString(),
                     AssistWording.PagesAChangeCouldNotFinishFromTheMenuNamingSeveral(new[] { "Unit 1, Day 3", "Unit 1, Day 4" }));
        Assert.Equal(wording["sectionIsChangingFromTheMenu"]!.ToString(), AssistWording.SectionIsChangingFromTheMenu("{course}", "{section}", ClassNoun.Class));
        Assert.Equal(wording["sectionIsChangingFromTheMeetingsMenu"]!.ToString(), AssistWording.SectionIsChangingFromTheMeetingsMenu("{course}", "{section}"));
        // #1027: named from the selected section's course, the Meetings menu in a club.
        Assert.Equal(wording["menuPublishPagesTitle"]!.ToString(), AssistWording.MenuPublishPagesTitle("{course}", "{section}"));
        Assert.Equal(wording["menuHidePagesTitle"]!.ToString(), AssistWording.MenuHidePagesTitle("{course}", "{section}"));
        Pair("menuPublishClassTitle", AssistWording.MenuPublishClassTitle("{course}", "{section}"),
             AssistWording.MenuPublishClassTitleForAMeeting("{course}", "{section}"));
        Pair("menuReDateTitle", AssistWording.MenuReDateTitle("{course}", "{section}"),
             AssistWording.MenuReDateTitleForAMeeting("{course}", "{section}"));
        Pair("menuMakeRoomTitle", AssistWording.MenuMakeRoomTitle("{course}", "{section}"),
             AssistWording.MenuMakeRoomTitleForAMeeting("{course}", "{section}"));
        Assert.Equal(wording["menuNoHiddenPages"]!.ToString(), AssistWording.MenuNoHiddenPages("{course}", "{section}"));
        Assert.Equal(wording["menuNoVisiblePages"]!.ToString(), AssistWording.MenuNoVisiblePages("{course}", "{section}"));
        Assert.Equal(wording["menuSavingACopy"]!.ToString(), AssistWording.MenuSavingACopy("{course}"));

        // #1027 round 3 (review 2): the twins of sentences a club's teacher reads.
        Assert.Equal(wording["addClassesNeedsAUnitForAMeeting"]!.ToString(), AssistWording.AddClassesNeedsAUnitForAMeeting);
        Assert.Equal(wording["addClassesNeedsACountForAMeeting"]!.ToString(), AssistWording.AddClassesNeedsACountForAMeeting);
        Assert.Equal(wording["menuPickPagesToPublishForAMeeting"]!.ToString(), AssistWording.MenuPickPagesToPublishForAMeeting);
        Pair("addClassCountsNext", AssistWording.AddClassCountsNext(), AssistWording.AddClassCountsNextForAMeeting());
        Pair("addClassCountsAsACopy", AssistWording.AddClassCountsAsACopy(), AssistWording.AddClassCountsAsACopyForAMeeting());
        Pair("untickedAtDeployCounts", AssistWording.UntickedAtDeployCounts(3), AssistWording.UntickedAtDeployCountsForAMeeting(3));
        Assert.Equal(wording["timetableTooShortFrom"]!.ToString(), AssistWording.TimetableTooShortFrom(4, "2026-12-08", 2));
        Assert.Equal(wording["timetableTooShortFromForAMeeting"]!.ToString(), AssistWording.TimetableTooShortFromForAMeeting(4, "2026-12-08", 2));
        Assert.Equal(wording["timetableTooShortAfter"]!.ToString(), AssistWording.TimetableTooShortAfter(3, "2026-12-08", 2));
        Assert.Equal(wording["timetableTooShortAfterForAMeeting"]!.ToString(), AssistWording.TimetableTooShortAfterForAMeeting(3, "2026-12-08", 2));
        Pair("noDaysAfterTheLastPage", AssistWording.NoDaysAfterTheLastPage(), AssistWording.NoDaysAfterTheLastPageForAMeeting());
        // #1027 round 4: the planners' refusals.
        Pair("askForAtLeastOneClass", AssistWording.AskForAtLeastOneClass(), AssistWording.AskForAtLeastOneClassForAMeeting());
        Pair("cannotMoveClassesWithoutDates", AssistWording.CannotMoveClassesWithoutDates("COMP", 2), AssistWording.CannotMoveClassesWithoutDatesForAMeeting("COMP", 2));
        Pair("cannotDateNewClassesWithoutDates", AssistWording.CannotDateNewClassesWithoutDates("COMP", 2), AssistWording.CannotDateNewClassesWithoutDatesForAMeeting("COMP", 2));
        Pair("cannotDateANewClassWithoutDates", AssistWording.CannotDateANewClassWithoutDates("COMP", 2), AssistWording.CannotDateANewClassWithoutDatesForAMeeting("COMP", 2));
        Pair("cannotReDateWithoutDates", AssistWording.CannotReDateWithoutDates("COMP", 2), AssistWording.CannotReDateWithoutDatesForAMeeting("COMP", 2));
        Pair("noNumberedClassPagesToReDate", AssistWording.NoNumberedClassPagesToReDate("COMP", 2), AssistWording.NoNumberedClassPagesToReDateForAMeeting("COMP", 2));
        Pair("noClassOnThatDay", AssistWording.NoClassOnThatDay("Tuesday", "2026-12-08", "COMP", 2), AssistWording.NoClassOnThatDayForAMeeting("Tuesday", "2026-12-08", "COMP", 2));
        Pair("noClassDateLeftForTheCopy", AssistWording.NoClassDateLeftForTheCopy(), AssistWording.NoClassDateLeftForTheCopyForAMeeting());
        Pair("whichDayShouldTheNewClassTake", AssistWording.WhichDayShouldTheNewClassTake(), AssistWording.WhichDayShouldTheNewClassTakeForAMeeting());
        Pair("unusedDatesRunShort", AssistWording.UnusedDatesRunShort(1, 2), AssistWording.UnusedDatesRunShortForAMeeting(1, 2));
        Assert.Equal(wording["pagesNotNamedTheCoursesWay"]!.ToString(), AssistWording.PagesNotNamedTheCoursesWay(2, "Unit N, Day N"));
        Assert.Equal(wording["pagesNotNamedTheCoursesWayForAMeeting"]!.ToString(), AssistWording.PagesNotNamedTheCoursesWayForAMeeting(2, "Week N"));
        Pair("workedOutTheClassDates", AssistWording.WorkedOutTheClassDates(), AssistWording.WorkedOutTheClassDatesForAMeeting());
        Pair("rememberedTheClassDates", AssistWording.RememberedTheClassDates(12, "{course} Section {section}"),
             AssistWording.RememberedTheClassDatesForAMeeting(12, "{course} Section {section}"));
        Assert.Equal(wording["deployHasClassesDatedLaterForAMeeting"]!.ToString(),
                     AssistWording.DeployHasClassesDatedLaterForAMeeting("{course}", "{section}", new[] { "Week 5" }));
        Assert.Equal(wording["deployHasClassesDatedLaterNamingSeveralForAMeeting"]!.ToString(),
                     AssistWording.DeployHasClassesDatedLaterNamingSeveralForAMeeting("{course}", "{section}", new[] { "Week 5", "Week 6" }));
        Assert.Equal(wording["deployHasClassesDatedLaterAndNoWindowForAMeeting"]!.ToString(),
                     AssistWording.DeployHasClassesDatedLaterAndNoWindowForAMeeting("{course}", "{section}", new[] { "Week 5" }));
        Assert.Equal(wording["notANumberedClassPageForAMeeting"]!.ToString(), ClassChangeWording.NotANumberedClassPageForAMeeting("{page}"));
        Assert.Equal(wording["thePlaceForTheCopyIsStillTakenForAMeeting"]!.ToString(),
                     ClassChangeWording.ThePlaceForTheCopyIsStillTakenForAMeeting("{copy}", null));
        Assert.Equal(wording["thePlaceForTheCopyIsStillTakenNamingTheBackupForAMeeting"]!.ToString().Replace("{when}", Plantoir.Core.SharedMedia.SharedMediaWording.ShownInBackups("{course}_backup_2026-09-08_190000.zip").When),
                     ClassChangeWording.ThePlaceForTheCopyIsStillTakenNamingTheBackupForAMeeting("{copy}", "{course}_backup_2026-09-08_190000.zip"));
        Assert.Equal(wording["theCopyCouldNotBeMadeHiddenForAMeeting"]!.ToString(),
                     ClassChangeWording.TheCopyCouldNotBeMadeHiddenForAMeeting("{page}", "{copy}", null));
        Assert.Equal(wording["theCopyCouldNotBeMadeHiddenNamingTheBackupForAMeeting"]!.ToString().Replace("{when}", Plantoir.Core.SharedMedia.SharedMediaWording.ShownInBackups("{course}_backup_2026-09-08_190000.zip").When),
                     ClassChangeWording.TheCopyCouldNotBeMadeHiddenNamingTheBackupForAMeeting("{page}", "{copy}", "{course}_backup_2026-09-08_190000.zip"));

        // #1031: the clauses and lines with a club twin, with the generator's examples.
        Pair("nothingToAddEveryClassExists", AssistWording.NothingToAddEveryClassExists("{where}"), AssistWording.NothingToAddEveryClassExistsForAMeeting("{where}"));
        Pair("theClassesThisDeployCarries", AssistWording.TheClassesThisDeployCarries(), AssistWording.TheClassesThisDeployCarriesForAMeeting());
        Pair("couldBeWellAfterTheClass", AssistWording.CouldBeWellAfterTheClass(), AssistWording.CouldBeWellAfterTheClassForAMeeting());
        Pair("partWayTheClassDates", AssistWording.PartWayTheClassDates(), AssistWording.PartWayTheClassDatesForAMeeting());
        Pair("partWayTheClasses", AssistWording.PartWayTheClasses(), AssistWording.PartWayTheClassesForAMeeting());
        Pair("partWayTheClassesAndTheCopy", AssistWording.PartWayTheClassesAndTheCopy(), AssistWording.PartWayTheClassesAndTheCopyForAMeeting());
        Pair("partWayTheCopyOfTheClass", AssistWording.PartWayTheCopyOfTheClass(), AssistWording.PartWayTheCopyOfTheClassForAMeeting());
        Pair("partWayTheSectionsClassDates", AssistWording.PartWayTheSectionsClassDates(), AssistWording.PartWayTheSectionsClassDatesForAMeeting());
        Pair("partWayTheClassesYouMadeRoomAmong", AssistWording.PartWayTheClassesYouMadeRoomAmong(), AssistWording.PartWayTheClassesYouMadeRoomAmongForAMeeting());
        Pair("partWayTheClassesYouAskedFor", AssistWording.PartWayTheClassesYouAskedFor(), AssistWording.PartWayTheClassesYouAskedForForAMeeting());
        Pair("undoneReDatedWhatTheClassesUse", AssistWording.UndoneReDatedWhatTheClassesUse(), AssistWording.UndoneReDatedWhatTheClassesUseForAMeeting());
        Pair("undoneReDatedTheClasses", AssistWording.UndoneReDatedTheClasses(3), AssistWording.UndoneReDatedTheClassesForAMeeting(3));
        Pair("undoneAddedTheClassPage", AssistWording.UndoneAddedTheClassPage("{page}"), AssistWording.UndoneAddedTheClassPageForAMeeting("{page}"));
        Pair("undoneAddedTwoClassPages", AssistWording.UndoneAddedTwoClassPages("{first}", "{second}"),
             AssistWording.UndoneAddedTwoClassPagesForAMeeting("{first}", "{second}"));
        Pair("undoneAddedClassPages", AssistWording.UndoneAddedClassPages(new[] { "1", "2", "3" }),
             AssistWording.UndoneAddedClassPagesForAMeeting(new[] { "1", "2", "3" }));
        Pair("undoneAddedTheClassPage", AssistWording.UndoneAddedClassPages(new[] { "{page}" }), AssistWording.UndoneAddedClassPagesForAMeeting(new[] { "{page}" }));
        Pair("undoneAddedTwoClassPages", AssistWording.UndoneAddedClassPages(new[] { "{first}", "{second}" }),
             AssistWording.UndoneAddedClassPagesForAMeeting(new[] { "{first}", "{second}" }));
        Pair("trailChoseToAddTheNextClass", AssistWording.TrailChoseToAddTheNextClass("{asked}"), AssistWording.TrailChoseToAddTheNextClassForAMeeting("{asked}"));

        // #1027: the Class Dates dialog's own sentences, with the generator's examples.
        Pair("classDatesCourseMissing", AssistWording.ClassDatesCourseMissing("{course}"),
             AssistWording.ClassDatesCourseMissingForAMeeting("{course}"));
        Pair("classDatesNoneGiven", AssistWording.ClassDatesNoneGiven("{course}", "{section}"),
             AssistWording.ClassDatesNoneGivenForAMeeting("{course}", "{section}"));
        Pair("classDatesNotWrittenAsDates", AssistWording.ClassDatesNotWrittenAsDates(new[] { "2026-13-01" }, "{course}", "{section}"),
             AssistWording.ClassDatesNotWrittenAsDatesForAMeeting(new[] { "2026-13-01" }, "{course}", "{section}"));
        Pair("classDatesOnFileUnreadable",
             AssistWording.ClassDatesOnFileUnreadable("{course}", "{section}"),
             AssistWording.ClassDatesOnFileUnreadableForAMeeting("{course}", "{section}"));
        Pair("classDatesTooFarFromToday", AssistWording.ClassDatesTooFarFromToday(new[] { "2569-09-08" }, "{course}", "{section}"),
             AssistWording.ClassDatesTooFarFromTodayForAMeeting(new[] { "2569-09-08" }, "{course}", "{section}"));
        Pair("classDatesCouldNotBeSaved", AssistWording.ClassDatesCouldNotBeSaved("{course}", "{section}"),
             AssistWording.ClassDatesCouldNotBeSavedForAMeeting("{course}", "{section}"));
        Pair("classDatesAreRemembered", AssistWording.ClassDatesAreRemembered("{course}", "{section}"),
             AssistWording.ClassDatesAreRememberedForAMeeting("{course}", "{section}"));
        Pair("classDatesSetAside", AssistWording.ClassDatesSetAside("2569-09-08"), AssistWording.ClassDatesSetAsideForAMeeting("2569-09-08"));
        Pair("classDatesAlreadyRecorded", AssistWording.ClassDatesAlreadyRecorded(12, "{course}", "{section}"),
             AssistWording.ClassDatesAlreadyRecordedForAMeeting(12, "{course}", "{section}"));
        Assert.Equal(wording["classDatesCameFrom"]!.ToString(), AssistWording.ClassDatesCameFrom("{source}"));
        Assert.Equal(wording["classDatesReplace"]!.ToString(), AssistWording.ClassDatesReplace(12, "2026-09-01", "{source}"));
        Assert.Equal(wording["classDatesReplaceNamingOne"]!.ToString(), AssistWording.ClassDatesReplace(1, "2026-09-01", "{source}"));
        Assert.Equal(wording["classDatesReplaceNamingOne"]!.ToString(), AssistWording.ClassDatesReplaceNamingOne("2026-09-01", "{source}"));
        Assert.Equal(wording["classDatesReplaceWithNoDay"]!.ToString(), AssistWording.ClassDatesReplace(12, null, "{source}"));
        Assert.Equal(wording["classDatesReplaceWithNoDay"]!.ToString(), AssistWording.ClassDatesReplaceWithNoDay(12, "{source}"));
        Pair("classDatesToRemember",
             AssistWording.ClassDatesToRemember(12, "{course}", "{section}", "2026-09-08 (Tuesday)", "2026-12-15 (Tuesday)"),
             AssistWording.ClassDatesToRememberForAMeeting(12, "{course}", "{section}", "2026-09-08 (Tuesday)", "2026-12-15 (Tuesday)"));
        Pair("classDatesHalfRead", AssistWording.ClassDatesHalfRead(new[] { "2026-13-01" }, "the pasted dates"),
             AssistWording.ClassDatesHalfReadForAMeeting(new[] { "2026-13-01" }, "the pasted dates"));

        // #927 (the mac's #897 piece A): Classes ▸ Add Class…'s dialog, with
        // the generator's examples (a module course's word; 2026-09-14).
        Pair("menuAddClassTitle", AssistWording.MenuAddClassTitle("{course}", "{section}"),
             AssistWording.MenuAddClassTitleForAMeeting("{course}", "{section}"));
        Pair("menuHowToAddAClass", AssistWording.MenuHowToAddAClass, AssistWording.MenuHowToAddAClassForAMeeting);
        Pair("menuAddClassNextInThisUnit", AssistWording.MenuAddClassNextInThisUnit, AssistWording.MenuAddClassNextInThisUnitForAMeeting);
        Pair("menuAddClassNextInANumberedCourse", AssistWording.MenuAddClassNextInANumberedCourse,
             AssistWording.MenuAddClassNextInANumberedCourseForAMeeting);
        Pair("menuAddClassInANewUnit", AssistWording.MenuAddClassInANewUnit, AssistWording.MenuAddClassInANewUnitForAMeeting);
        Pair("menuAddClassAsACopy", AssistWording.MenuAddClassAsACopy, AssistWording.MenuAddClassAsACopyForAMeeting);
        Assert.Equal(wording["menuAddClassInANewUnitInAModuleCourse"]!.ToString(), AssistWording.MenuAddClassInANewUnitInAModuleCourse);
        Assert.Equal(wording["menuAddClassInANewUnitInAModuleCourse"]!.ToString(), AddClassWords.InANewUnit(ClassNoun.Class, "module"));
        Assert.Equal(wording["menuAddClassNextInThisUnitInAModuleCourse"]!.ToString(), AssistWording.MenuAddClassNextInThisUnitInAModuleCourse);
        Pair("menuAddClassGreyedNoUnits", AssistWording.MenuAddClassGreyedNoUnits, AssistWording.MenuAddClassGreyedNoUnitsForAMeeting);
        Pair("menuAddClassGreyedNothingToCopy", AssistWording.MenuAddClassGreyedNothingToCopy,
             AssistWording.MenuAddClassGreyedNothingToCopyForAMeeting);
        Pair("menuAddClassGreyedRenameUnfinished", AssistWording.MenuAddClassGreyedRenameUnfinished,
             AssistWording.MenuAddClassGreyedRenameUnfinishedForAMeeting);
        Pair("menuAddClassGreyedRenameHoldsACopyInANumberedCourse", AssistWording.MenuAddClassGreyedRenameHoldsACopyInANumberedCourse,
             AssistWording.MenuAddClassGreyedRenameHoldsACopyInANumberedCourseForAMeeting);
        Assert.Equal(wording["menuAddClassGreyedRenameHoldsANewUnit"]!.ToString(), AssistWording.MenuAddClassGreyedRenameHoldsANewUnit);
        Pair("menuNeedsClassDatesFirst", AssistWording.MenuNeedsClassDatesFirst, AssistWording.MenuNeedsClassDatesFirstForAMeeting);
        Pair("menuPickClassToDuplicate", AssistWording.MenuPickClassToDuplicate, AssistWording.MenuPickClassToDuplicateForAMeeting);
        Pair("menuUnitWordRenameUnfinished", AssistWording.MenuUnitWordRenameUnfinished, AssistWording.MenuUnitWordRenameUnfinishedForAMeeting);

        // #954 (the mac's #897 piece B): Classes ▸ Roll Over…,
        // with the generator's examples (2026-09-08 to 2027-06-24; the
        // section-1 Netlify marker). The constants are the value walk's.
        Assert.Equal(wording["menuRollOverTitle"]!.ToString(), AssistWording.MenuRollOverTitle("{course}", "{section}"));
        // #957 and #958: the class dates' row, the last step's table and rows, and what is said when it cannot finish.
        Assert.Equal(wording["menuClassDatesValue"]!.ToString(), AssistWording.MenuClassDatesValue("{first}", "{last}"));
        Pair("menuClassDatesLabel", RollOverWords.ClassDatesLabel(ClassNoun.Class), RollOverWords.ClassDatesLabel(ClassNoun.Meeting));
        Assert.Equal(wording["menuPagesWouldMove"]!.ToString(), AssistWording.MenuPagesWouldMove(5));
        Assert.Equal(wording["menuPagesWouldMoveOnePage"]!.ToString(), AssistWording.MenuPagesWouldMove(1));
        // #900: a unit's or a folder's count, and the ticks a search hides.
        Assert.Equal(wording["menuPageGroupTickedCount"]!.ToString(), AssistWording.MenuPageGroupTickedCount(5, 12));
        Assert.Equal(wording["menuTickedButNotShown"]!.ToString(), AssistWording.MenuTickedButNotShown(2));
        Assert.Equal(wording["menuTickedButNotShownOnePage"]!.ToString(), AssistWording.MenuTickedButNotShown(1));
        // #1151: Make Room's table.
        Assert.Equal(wording["menuMakeRoomBecomes"]!.ToString(), AssistWording.MenuMakeRoomBecomes("{page}"));
        Assert.Equal(wording["menuMakeRoomLinks"]!.ToString(), AssistWording.MenuMakeRoomLinks(2));
        Assert.Equal(wording["menuMakeRoomLinksOneLink"]!.ToString(), AssistWording.MenuMakeRoomLinks(1));
        Assert.Equal(wording["menuWhyWithItsClass"]!.ToString(), AssistWording.MenuWhyWithItsClass("{page}"));
        Assert.Equal(wording["menuRollOverStudentsWillOpen"]!.ToString(), AssistWording.MenuRollOverStudentsWillOpen("{address}"));
        Assert.Equal(wording["menuRollOverDomainRemovedValue"]!.ToString(), AssistWording.MenuRollOverDomainRemovedValue("{address}"));
        Assert.Equal(wording["menuRollOverDomainKeptValue"]!.ToString(), AssistWording.MenuRollOverDomainKeptValue("{domain}", "{service}"));
        Assert.Equal(wording["menuRollOverDomainChangedValue"]!.ToString(), AssistWording.MenuRollOverDomainChangedValue("{domain}", "{service}"));
        Pair("menuRollOverSameAddressValue", RollOverWords.SameAddressValue(ClassNoun.Class), RollOverWords.SameAddressValue(ClassNoun.Meeting));
        Assert.Equal(wording["rollOverStoppedTitle"]!.ToString(), AssistWording.RollOverStoppedTitle("{course}", "{section}"));
        Pair("rollOverStoppedAtClassesKept", RollOverWords.StoppedAtClassesKept(ClassNoun.Class), RollOverWords.StoppedAtClassesKept(ClassNoun.Meeting));
        // #957: the custom domain's step.
        Assert.Equal(wording["rollOverStoppedAtAPage"]!.ToString(), AssistWording.RollOverStoppedAtAPage("{page}"));
        Assert.Equal(wording["rollOverPageReadOnlyOnWindows"]!.ToString(), AssistWording.RollOverPageReadOnlyOnWindows("{page}"));
        Assert.Equal(wording["rollOverDomainLabelOnAService"]!.ToString(), AssistWording.RollOverDomainLabelOnAService("{service}"));
        Assert.Equal(wording["rollOverDomainTitle"]!.ToString(), AssistWording.RollOverDomainTitle("{domain}"));
        Assert.Equal(wording["rollOverDomainExplanation"]!.ToString(), AssistWording.RollOverDomainExplanation("{service}"));
        Assert.Equal(wording["rollOverDomainRemoveLine"]!.ToString(), AssistWording.RollOverDomainRemoveLine("{address}"));
        Assert.Equal(wording["rollOverDomainKeepLine"]!.ToString(), AssistWording.RollOverDomainKeepLine("{service}"));
        Assert.Equal(wording["rollOverDomainChangeLine"]!.ToString(), AssistWording.RollOverDomainChangeLine("{service}"));
        Pair("rollOverDomainNeedsTheMenu", AssistWording.RollOverDomainNeedsTheMenu, AssistWording.RollOverDomainNeedsTheMenuForAMeeting);
        // Ruling 201: a club's question and line are about the new club.
        Pair("rolloverWebsiteQuestion", RollOverWords.WebsiteQuestion(ClassNoun.Class), RollOverWords.WebsiteQuestion(ClassNoun.Meeting));
        Pair("menuRollOverKeepWebsiteLine", RollOverWords.KeepWebsiteLine(ClassNoun.Class), RollOverWords.KeepWebsiteLine(ClassNoun.Meeting));
        Pair("menuRollOverDatesAreOld", AssistWording.MenuRollOverDatesAreOld, AssistWording.MenuRollOverDatesAreOldForAMeeting);
        Assert.Equal(wording["rolloverCouldNotStartANewWebsiteFromTheMenu"]!.ToString(),
                     AssistWording.RolloverCouldNotStartANewWebsiteFromTheMenu(".netlify_sites/section1.json"));
        Assert.Equal(wording["rolloverCouldNotTellFromTheMenu"]!.ToString(), AssistWording.RolloverCouldNotTellFromTheMenu);
        Assert.Equal(wording["rolloverCouldNotUpdateThePublishedPagesRecord"]!.ToString(), AssistWording.RolloverCouldNotUpdateThePublishedPagesRecord);
        Assert.Equal(wording["rolloverStartedANewWebsiteFromTheMenu"]!.ToString(),
                     AssistWording.RolloverStartedANewWebsiteFromTheMenu(".netlify_sites/section1.previous-2026-09-08_071500.json"));
        Assert.Equal(wording["rolloverStartedANewWebsiteFromTheMenuDeployingToAFolder"]!.ToString(),
                     AssistWording.RolloverStartedANewWebsiteFromTheMenuDeployingToAFolder(".netlify_sites/section1.previous-2026-09-08_071500.json"));
        Assert.Equal(wording["menuAddButton"]!.ToString(), AssistWording.MenuAddButton);
        Assert.Equal(wording["menuDuplicateButton"]!.ToString(), AssistWording.MenuDuplicateButton);
        Assert.Equal(wording["duplicatedFromTheMenu"]!.ToString(), AssistWording.DuplicatedFromTheMenu("{page}", "{copy}", "2026-09-14"));
        Assert.Equal(wording["theCopyCouldNotBeMadeHiddenFromTheMenu"]!.ToString(), AssistWording.TheCopyCouldNotBeMadeHiddenFromTheMenu("{page}"));
        Assert.Equal(wording["menuTheNextPageIsAlreadyThere"]!.ToString(), AssistWording.MenuTheNextPageIsAlreadyThere("{copy}"));

        // #475 (the rest of #489): the question about classes dated after the
        // next class, with the generator's own examples — the next class on
        // Friday, 2026-10-09, a row on Wednesday, 2026-10-14, Unit 2, Day 5
        // (and Day 6) named. Asked at Deploy only since #726 (the mac's #694):
        // laterClassesAtPublish and leaveOutAndContinueButton were retired, and
        // the constants (deployTickedButton, the titles, the notes) are
        // compared by the value walk below.
        Pair("laterClassesAtDeploy", AssistWording.LaterClassesAtDeploy(new DateOnly(2026, 10, 9)),
             AssistWording.LaterClassesAtDeployForAMeeting(new DateOnly(2026, 10, 9)));
        Assert.Equal(wording["laterClassesDay"]!.ToString(), AssistWording.LaterClassesDay(new DateOnly(2026, 10, 14)));
        Assert.Equal(wording["deployHasClassesDatedLater"]!.ToString(),
                     AssistWording.DeployHasClassesDatedLater("{course}", "{section}", new[] { "Unit 2, Day 5" }));
        Assert.Equal(wording["deployHasClassesDatedLaterNamingSeveral"]!.ToString(),
                     AssistWording.DeployHasClassesDatedLater("{course}", "{section}", new[] { "Unit 2, Day 5", "Unit 2, Day 6" }));
        Assert.Equal(wording["deployHasClassesDatedLaterNamingSeveral"]!.ToString(),
                     AssistWording.DeployHasClassesDatedLaterNamingSeveral("{course}", "{section}", new[] { "Unit 2, Day 5", "Unit 2, Day 6" }));
        Assert.Equal(wording["deployHasClassesDatedLaterAndNoWindow"]!.ToString(),
                     AssistWording.DeployHasClassesDatedLaterAndNoWindow("{course}", "{section}", new[] { "Unit 2, Day 5" }));
        Assert.Equal(wording["deployWaitsForAnOpenQuestion"]!.ToString(),
                     AssistWording.DeployWaitsForAnOpenQuestion("{course}", "{section}"));

        // #548 (mac #524): the plan's one-page pieces and the menu's plan table.
        // The constants are compared by the value walk below; the methods here.
        Assert.Equal(wording["planWillBecomeVisibleWithTheDateOf"]!.ToString(),
                     AssistWording.PlanWillBecomeVisibleWithTheDateOf(new[] { "Unit 4, Day 24" }));
        Assert.Equal(wording["planWillBecomeVisibleWithTheDateOf"]!.ToString(),
                     AssistWording.PlanWillBecome(true, new[] { "Unit 4, Day 24" }));
        Assert.Equal(wording["planWillBecomeVisible"]!.ToString(), AssistWording.PlanWillBecome(true, Array.Empty<string>()));
        Assert.Equal(wording["planWillBecomeHidden"]!.ToString(), AssistWording.PlanWillBecome(false, Array.Empty<string>()));
        Assert.Equal(wording["planStaysVisibleBecause"]!.ToString(),
                     AssistWording.PlanStaysVisibleBecause(AssistWorkspace.KeptBecauseInKeyLinks));
        Assert.Equal(wording["menuPlanSummary"]!.ToString(), AssistWording.MenuPlanSummary(8, 8, publishing: true));
        Assert.Equal(wording["menuPlanSummaryHiding"]!.ToString(), AssistWording.MenuPlanSummaryHiding(3, 2));
        Assert.Equal(wording["menuPlanSummaryHiding"]!.ToString(), AssistWording.MenuPlanSummary(3, 2, publishing: false));
        Assert.Equal(wording["menuPlanSummaryOnePage"]!.ToString(), AssistWording.MenuPlanSummary(1, 0, publishing: true));
        Assert.Equal(wording["planNothingWouldChange"]!.ToString(), AssistWording.MenuPlanSummary(0, 5, publishing: true));
        // Ruling 223.12: a plan's first line, and a whole unit's.
        Assert.Equal(wording["planPublishingPages"]!.ToString(), AssistWording.PlanPublishingPages("{course}", "{section}"));
        Assert.Equal(wording["planHidingPages"]!.ToString(), AssistWording.PlanHidingPages("{course}", "{section}"));
        Assert.Equal(wording["planPublishingAUnit"]!.ToString(), AssistWording.PlanPublishingAUnit("{course}", "{section}", "Unit 4"));
        Assert.Equal(wording["planHidingAUnit"]!.ToString(), AssistWording.PlanHidingAUnit("{course}", "{section}", "Unit 4"));
        Assert.Equal(wording["workedOutPublishingAUnit"]!.ToString(), AssistWording.WorkedOutPublishingAUnit("Unit 4"));
        Assert.Equal(wording["workedOutHidingAUnit"]!.ToString(), AssistWording.WorkedOutHidingAUnit("Unit 4"));
        // #1001, the last sweep: sentences the answers typed where they were said.
        const string place = "{course} Section {section}";
        Assert.Equal(wording["foundPages"]!.ToString(), AssistWording.FoundPages(12, place));
        Assert.Equal(wording["foundPagesNamingOne"]!.ToString(), AssistWording.FoundPages(1, place));
        Assert.Equal(wording["nothingMatchedInASection"]!.ToString(), AssistWording.NothingMatchedInASection(place));
        Assert.Equal(wording["sectionHasNoPages"]!.ToString(), AssistWording.SectionHasNoPages(place));
        Assert.Equal(wording["noPageMatches"]!.ToString(), AssistWording.NoPageMatches("Day 3", place));
        Assert.Equal(wording["studentsWouldSee"]!.ToString(), AssistWording.StudentsWouldSee(12, place));
        Assert.Equal(wording["studentsWouldSeeNamingOne"]!.ToString(), AssistWording.StudentsWouldSee(1, place));
        Assert.Equal(wording["linksToAPageThatIsNotThere"]!.ToString(), AssistWording.LinksToAPageThatIsNotThere(12));
        Assert.Equal(wording["linksToAPageThatIsNotThereNamingOne"]!.ToString(), AssistWording.LinksToAPageThatIsNotThere(1));
        Assert.Equal(wording["previewIsBuildingNow"]!.ToString(), AssistWording.PreviewIsBuildingNow(12));
        Assert.Equal(wording["previewIsBuildingNowNamingOne"]!.ToString(), AssistWording.PreviewIsBuildingNow(1));
        Assert.Equal(wording["noDeployScheduled"]!.ToString(), AssistWording.NoDeployScheduled(place));
        Assert.Equal(wording["noDeployScheduledSoNothingToCallOff"]!.ToString(), AssistWording.NoDeployScheduledSoNothingToCallOff(place));
        Assert.Equal(wording["cancelledTheScheduledDeploy"]!.ToString(), AssistWording.CancelledTheScheduledDeploy(place));
        Assert.Equal(wording["everyDateOnFile"]!.ToString(), AssistWording.EveryDateOnFile(place));
        Assert.Equal(wording["thereAreMoreDates"]!.ToString(), AssistWording.ThereAreMoreDates(3));
        Assert.Equal(wording["thereAreMoreDatesNamingOne"]!.ToString(), AssistWording.ThereAreMoreDates(1));
        Assert.Equal(wording["foundPagesNamingOne"]!.ToString(), AssistWording.FoundPagesNamingOne(place));
        Assert.Equal(wording["studentsWouldSeeNamingOne"]!.ToString(), AssistWording.StudentsWouldSeeNamingOne(place));
        Assert.Equal(wording["linksToAPageThatIsNotThereNamingOne"]!.ToString(), AssistWording.LinksToAPageThatIsNotThereNamingOne());
        Assert.Equal(wording["previewIsBuildingNowNamingOne"]!.ToString(), AssistWording.PreviewIsBuildingNowNamingOne());
        Assert.Equal(wording["thereAreMoreDatesNamingOne"]!.ToString(), AssistWording.ThereAreMoreDatesNamingOne());
        // #1001, same words, one entry: the plans and what carrying one out says.
        Assert.Equal(wording["planPagesWouldChange"]!.ToString(), AssistWording.PlanPagesWouldChange(3));
        Assert.Equal(wording["planPagesWouldChangeNamingOne"]!.ToString(), AssistWording.PlanPagesWouldChangeNamingOne());
        Assert.Equal(wording["andSoManyMore"]!.ToString(), AssistWording.AndSoManyMore(5));
        Assert.Equal(wording["planPagesAlreadyPublished"]!.ToString(), AssistWording.PlanPagesAlreadyPublished(3));
        Assert.Equal(wording["planPagesAlreadyPublishedNamingOne"]!.ToString(), AssistWording.PlanPagesAlreadyPublishedNamingOne());
        Assert.Equal(wording["planPagesAlreadyHidden"]!.ToString(), AssistWording.PlanPagesAlreadyHidden(3));
        Assert.Equal(wording["planPagesAlreadyHiddenNamingOne"]!.ToString(), AssistWording.PlanPagesAlreadyHiddenNamingOne());
        Assert.Equal(wording["planLinkedPagesStayPublished"]!.ToString(), AssistWording.PlanLinkedPagesStayPublished(2));
        Assert.Equal(wording["planLinkedPagesStayPublishedNamingOne"]!.ToString(), AssistWording.PlanLinkedPagesStayPublishedNamingOne());
        Assert.Equal(wording["staysLinkedFrom"]!.ToString(), AssistWording.StaysLinkedFrom("{page}"));
        Assert.Equal(wording["planTakesTheSameDateAs"]!.ToString(), AssistWording.PlanTakesTheSameDateAs("Unit 2, Day 4", "“{page}”"));
        Assert.Equal(wording["noPageInThisSectionIsCalled"]!.ToString(), AssistWording.NoPageInThisSectionIsCalled("“Unit 9, Day 9” and “Unit 9, Day 10”"));
        Assert.Equal(wording["aWholeUnitWasPublished"]!.ToString(), AssistWording.AWholeUnitWasPublished("Unit 4"));
        Assert.Equal(wording["aWholeUnitWasHidden"]!.ToString(), AssistWording.AWholeUnitWasHidden("Unit 4"));
        Assert.Equal(wording["reDatePagesWouldMove"]!.ToString(), AssistWording.ReDatePagesWouldMove(3));
        Assert.Equal(wording["reDatePagesWouldMoveNamingOne"]!.ToString(), AssistWording.ReDatePagesWouldMoveNamingOne());
        Assert.Equal(wording["movesToADay"]!.ToString(), AssistWording.MovesToADay("{page}", "2026-12-15"));
        Assert.Equal(wording["movesToADayWithItsClass"]!.ToString(), AssistWording.MovesToADayWithItsClass("{page}", "2026-12-15", "Unit 2, Day 4"));
        Assert.Equal(wording["recordedDatesLeftOver"]!.ToString(), AssistWording.RecordedDatesLeftOver(8));
        Assert.Equal(wording["recordedDatesLeftOverNamingOne"]!.ToString(), AssistWording.RecordedDatesLeftOverNamingOne());
        Assert.Equal(wording["makeRoomWouldChangeNothing"]!.ToString(), AssistWording.MakeRoomWouldChangeNothing(place));
        Assert.Equal(wording["makeRoomPlanRenamed"]!.ToString(), AssistWording.MakeRoomPlanRenamed(3));
        Assert.Equal(wording["makeRoomPlanRenamedNamingOne"]!.ToString(), AssistWording.MakeRoomPlanRenamedNamingOne());
        Assert.Equal(wording["makeRoomPlanLinks"]!.ToString(), AssistWording.MakeRoomPlanLinks(4));
        Assert.Equal(wording["makeRoomPlanLinksNamingOne"]!.ToString(), AssistWording.MakeRoomPlanLinksNamingOne());
        Assert.Equal(wording["noPagesToMakeRoomIn"]!.ToString(), AssistWording.NoPagesToMakeRoomIn(place, "Unit N, Day N"));
        Assert.Equal(wording["madeRoomByRenamingAndMoving"]!.ToString(), AssistWording.MadeRoomByRenamingAndMoving(3, 5, 2));
        Assert.Equal(wording["madeRoomByRenamingAndMovingNamingOneLink"]!.ToString(), AssistWording.MadeRoomByRenamingAndMovingNamingOneLink(3, 5));
        Assert.Equal(wording["pagesAlreadyThereLeftAlone"]!.ToString(), AssistWording.PagesAlreadyThereLeftAlone(["Unit 4, Day 1", "Unit 4, Day 2"]));
        // Rulings 304.9 and 304.11, and Restore Section's lines: one entry each.
        Assert.Equal(wording["noSuchSection"]!.ToString(), AssistWording.NoSuchSection("{course}", 4, [1, 2]));
        Assert.Equal(wording["noSuchSectionNamingOne"]!.ToString(), AssistWording.NoSuchSectionNamingOne("{course}", 4, 1));
        Assert.Equal(wording["alreadyPointsAt"]!.ToString(), AssistWording.AlreadyPointsAt("{page}", ["A1.1", "A2.2"]));
        Assert.Equal(wording["expectationsAlreadyThere"]!.ToString(), AssistWording.ExpectationsAlreadyThere(["A1.1", "A2.2"]));
        Assert.Equal(wording["addedExpectations"]!.ToString(), AssistWording.AddedExpectations(["A1.1", "A2.2"], "{page}"));
        Assert.Equal(wording["addedExpectationsNamingOne"]!.ToString(), AssistWording.AddedExpectationsNamingOne("A1.1", "{page}"));
        Assert.Equal(wording["createdClassPages"]!.ToString(), AssistWording.CreatedClassPages(3, "Unit 4 of " + place, "2026-12-15", "2026-12-17"));
        Assert.Equal(wording["createdClassPagesNamingOne"]!.ToString(), AssistWording.CreatedClassPagesNamingOne("Unit 4 of " + place, "2026-12-15"));
        Assert.Equal(wording["pagesArePublished"]!.ToString(), AssistWording.PagesArePublished(3));
        Assert.Equal(wording["pagesArePublishedNamingOne"]!.ToString(), AssistWording.PagesArePublishedNamingOne());
        Assert.Equal(wording["publishedThePage"]!.ToString(), AssistWording.PublishedThePage("{page}"));
        Assert.Equal(wording["thePageIsNowHidden"]!.ToString(), AssistWording.ThePageIsNowHidden("{page}"));
        Assert.Equal(wording["sectionRestoreNothingToPutBack"]!.ToString(), AssistWording.SectionRestoreNothingToPutBack);
        Assert.Equal(wording["sectionRestoreNoWorkingFolder"]!.ToString(), AssistWording.SectionRestoreNoWorkingFolder);
        Assert.Equal(wording["sectionRestoreBannerTitle"]!.ToString(), AssistWording.SectionRestoreBannerTitle("{section}"));
        Assert.Equal(wording["sectionRestoreBannerDetail"]!.ToString(), AssistWording.SectionRestoreBannerDetail);
        Assert.Equal(wording["sectionRestoreDone"]!.ToString(), AssistWording.SectionRestoreDone("{course}", "{section}"));
        Assert.Equal(wording["sectionRestoreEditUndoTakesItBack"]!.ToString(), AssistWording.SectionRestoreEditUndoTakesItBack);
        Assert.Equal(wording["pagesAlreadyThereLeftAloneNamingOne"]!.ToString(), AssistWording.PagesAlreadyThereLeftAloneNamingOne("Unit 4, Day 1"));
        Assert.Equal(wording["nothingToAddToThePage"]!.ToString(), AssistWording.NothingToAddToThePage("{page}"));
        Assert.Equal(wording["wouldAddExpectations"]!.ToString(), AssistWording.WouldAddExpectations(2, "{page}", place));
        Assert.Equal(wording["wouldAddExpectationsNamingOne"]!.ToString(), AssistWording.WouldAddExpectationsNamingOne("{page}", place));
        Assert.Equal(wording["notExpectationsInTheCourse"]!.ToString(), AssistWording.NotExpectationsInTheCourse("A1.9, A2.9", 2, "{course}"));
        Assert.Equal(wording["notExpectationsInTheCourseNamingOne"]!.ToString(), AssistWording.NotExpectationsInTheCourseNamingOne("A1.9", "{course}"));
        Assert.Equal(wording["noExpectationMatches"]!.ToString(), AssistWording.NoExpectationMatches("A1", "{course}"));
        Assert.Equal(wording["courseHasNoExpectations"]!.ToString(), AssistWording.CourseHasNoExpectations("{course}"));
        Assert.Equal(wording["addedThePageDated"]!.ToString(), AssistWording.AddedThePageDated("Unit 4, Day 3", "2026-12-15"));
        Assert.Equal(wording["codeIsShownByOneKeptForReference"]!.ToString(), AssistWording.CodeIsShownByOneKeptForReference("{course}", "ICS3U 2"));
        Assert.Equal(wording["codeIsShownBySeveralKeptForReference"]!.ToString(), AssistWording.CodeIsShownBySeveralKeptForReference("{course}", "ICS3U 2, ICS3U 3"));
        Assert.Equal(wording["pageUnreadableNothingChanged"]!.ToString(), AssistWording.PageUnreadableNothingChanged("{page}"));
        Assert.Equal(wording["scheduledADeploy"]!.ToString(), AssistWording.ScheduledADeploy(place, "{destination}", "{moment}"));
        Assert.Equal(wording["morePagesThanListed"]!.ToString(), AssistWording.MorePagesThanListed(40, 240));
        Assert.Equal(wording["planClassesWouldBePublished"]!.ToString(), AssistWording.PlanClassesWouldBePublished(3, "Unit 4, Day 3"));
        Assert.Equal(wording["planClassesWouldBeHidden"]!.ToString(), AssistWording.PlanClassesWouldBeHidden(3, "Unit 4, Day 1"));

        // #634 (mac #608, #622): the picker's Date column, and the checkbox
        // (a disclosure until #655) that folds the pages already right — one dispatcher, four keys.
        Assert.Equal(wording["menuPickDateColumn"]!.ToString(), AssistWording.MenuPickDateColumn);
        Assert.Equal(wording["menuPlanShowAlready"]!.ToString(), AssistWording.MenuPlanShowAlready(16, publishing: true));
        Assert.Equal(wording["menuPlanShowAlreadyHiding"]!.ToString(), AssistWording.MenuPlanShowAlready(2, publishing: false));
        Assert.Equal(wording["menuPlanShowAlreadyHiding"]!.ToString(), AssistWording.MenuPlanShowAlreadyHiding(2));
        Assert.Equal(wording["menuPlanShowAlreadyOnePage"]!.ToString(), AssistWording.MenuPlanShowAlready(1, publishing: true));
        Assert.Equal(wording["menuPlanShowAlreadyOnePageHiding"]!.ToString(), AssistWording.MenuPlanShowAlready(1, publishing: false));

        // #690 (the mac's #610): the assistant's Open in Obsidian, and since
        // #720 (the mac's #698) the failed press's sentence and the
        // no-Obsidian sentence with {machine} filled as this app fills it.
        Assert.Equal(wording["openedThePageInObsidian"]!.ToString(), AssistWording.OpenedThePageInObsidian("{page}"));
        Assert.Equal(wording["openedTheSectionNoPageShowing"]!.ToString(), AssistWording.OpenedTheSectionNoPageShowing("{course}", "{section}"));
        Assert.Equal(wording["openedTheSectionPageNotFound"]!.ToString(), AssistWording.OpenedTheSectionPageNotFound("{course}", "{section}"));
        Assert.Equal(wording["obsidianOpensAfterTheQuestion"]!.ToString(), AssistWording.ObsidianOpensAfterTheQuestion("{course}", "{section}"));
        Assert.Equal(wording["obsidianIsAlreadyOpening"]!.ToString(), AssistWording.ObsidianIsAlreadyOpening("{course}"));
        Assert.Equal(wording["openInObsidianIsInTheSectionWindow"]!.ToString(), AssistWording.OpenInObsidianIsInTheSectionWindow("{course}", "{section}"));
        Assert.Equal(wording["openInObsidianFoundNoWindow"]!.ToString(), AssistWording.OpenInObsidianFoundNoWindow("{course}", "{section}"));
        Assert.Equal(wording["openInObsidianDidNotOpen"]!.ToString(), AssistWording.OpenInObsidianDidNotOpen("{course}", "{section}"));
        Assert.Equal(MachineWord.Fill(wording["obsidianIsNotOnThisMachine"]!.ToString()), AssistWording.ObsidianIsNotOnThisMachine());

        // Rulings 283, 211.F3 and 211.19: one wording for both computers. The
        // three with a platform's own words in them are compared filled.
        string AsAPcSaysIt(string key)
        {
            var records = ContractLoader.LoadJson("shared-rules.json")["specialNames"]!["platformWording"]!;
            string sentence = wording[key]!.ToString();
            foreach (string record in new[] { "machine", "awakeThen", "assistantSettings" })
                sentence = sentence.Replace(records[record]!["placeholder"]!.ToString(), records[record]!["windows"]!.ToString());
            return sentence;
        }
        Assert.Equal(wording["noSuchCourse"]!.ToString(), AssistWording.NoSuchCourse("{otherCourse}", new[] { "ICS3U", "MPM2D" }));
        Assert.Equal(wording["noSuchCourseNamingOne"]!.ToString(), AssistWording.NoSuchCourseNamingOne("{otherCourse}", "ICS3U"));
        Assert.Equal(AsAPcSaysIt("scheduledDeployNeedsTheComputerAwake"), AssistWording.ScheduledDeployNeedsTheComputerAwake());
        Assert.Equal(AsAPcSaysIt("scheduleDeployCard"),
                     AssistWording.ScheduleDeployCard("{course} Section {section}", "{destination}", "{moment}"));
        Assert.Equal(AsAPcSaysIt("stopAskingOffer"), AssistWording.StopAskingOffer());
        Assert.Equal(wording["stopAskingOfferTitle"]!.ToString(), AssistWording.StopAskingOfferTitle);
        Assert.Equal(wording["stopAskingOfferJustDoIt"]!.ToString(), AssistWording.StopAskingOfferJustDoIt);
        Assert.Equal(wording["stopAskingOfferKeepChecking"]!.ToString(), AssistWording.StopAskingOfferKeepChecking);
        Assert.Equal(wording["unreadableTime"]!.ToString(), AssistWording.UnreadableTime("{given}"));
        Assert.Equal(wording["unreadableDate"]!.ToString(), AssistWording.UnreadableDate("{given}", "{argument}"));
        Assert.Equal(wording["noClassPagesInTheUnit"]!.ToString(), AssistWording.NoClassPagesInTheUnit("Unit", 9, "{course} Section {section}"));
        Assert.Equal(wording["visiblePagesLinkedFromNowhere"]!.ToString(), AssistWording.VisiblePagesLinkedFromNowhere(2));
        Assert.Equal(wording["visiblePagesLinkedFromNowhereNamingOne"]!.ToString(), AssistWording.VisiblePagesLinkedFromNowhereNamingOne());
        Assert.Equal(wording["doNotKnowWhenItMeets"]!.ToString(), AssistWording.DoNotKnowWhenItMeets("{course} Section {section}"));

        // A sentence held as said differently here must be one this test
        // compares by hand, or its entry would hold nothing open.
        NamedGapLedger.StillNamed(NamedGapLedger.AssistWordingSaidDifferently, wording.Select(pair => pair.Key));
        foreach (var entry in NamedGapLedger.All.Where(entry => entry.Area == NamedGapLedger.AssistWordingSaidDifferently))
            Assert.True(heldAndAsked.Contains(entry.Key),
                $"NamedGapLedger holds \"{entry.Key}\" as said differently here, and AssistWording_MatchesContract " +
                "does not compare it through SaidAsTheContract, so the entry holds nothing open.");

        // ---- The walk: the file is the list.
        var keys = wording.Select(pair => pair.Key).ToList();
        var here = keys.Where(key => WordingMember(key) is not null).ToList();
        var deferred = NamedGapLedger.GapsIn(NamedGapLedger.AssistWordingKeys, keys, here);

        // #1105: a sentence said only on the Mac is in the contract, has no member here, and is not owed.
        foreach (string macOnly in SaidOnlyOnTheMac)
        {
            Assert.True(keys.Contains(macOnly), $"{macOnly} is held as said only on the Mac, and assist-wording.json no longer has it: take it out of SaidOnlyOnTheMac.");
            Assert.True(WordingMember(macOnly) is null, $"{macOnly} is said only on the Mac, and AssistWording has a member for it.");
            Assert.False(deferred.Contains(macOnly), $"{macOnly} is Mac only and also owed in NamedGapLedger: delete the ledger's entry.");
        }
        var unresolved = keys
            .Where(key => WordingMember(key) is null && !deferred.Contains(key) && Array.IndexOf(SaidOnlyOnTheMac, key) < 0)
            .ToList();
        Assert.True(unresolved.Count == 0,
            "assist-wording.json names sentences with no member of the same name on AssistWording or " +
            "ClassChangeWording, and no NamedGapLedger entry holding them open: " +
            string.Join(", ", unresolved) + ". Add the member (the mac owns the words; copy them), or " +
            "ledger the key by name against the open issue that owns it.");

        // ---- The other direction: a member of AssistWording with no key.
        var keySet = keys.ToHashSet(StringComparer.Ordinal);
        var members = typeof(AssistWording)
            .GetMembers(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)
            .Where(member => member is FieldInfo or MethodInfo { IsSpecialName: false })
            .Select(member => member.Name)
            .Distinct()
            .ToList();
        foreach (var (name, why) in WindowsOnlyWording)
        {
            Assert.True(members.Contains(name),
                $"WindowsOnlyWording names {name}, which AssistWording no longer has: delete the entry ({why}).");
            Assert.False(keySet.Contains(char.ToLowerInvariant(name[0]) + name[1..]),
                $"WindowsOnlyWording names {name}, and assist-wording.json now carries it as a key: delete " +
                "the entry so the walk compares it.");
        }
        // A sentence the contract withdrew (the mac's u7-27) that this app
        // still says: held by name, and checked to be gone there and here still.
        var everyMemberAsAKey = typeof(AssistWording)
            .GetMembers(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)
            .Select(member => char.ToLowerInvariant(member.Name[0]) + member.Name[1..]);
        var withdrawnStillHere = NamedGapLedger.StillHereAfterTheContractWithdrewIt(
            NamedGapLedger.AssistWordingStillHere, keys, everyMemberAsAKey);
        var keyless = members
            .Where(name => !keySet.Contains(char.ToLowerInvariant(name[0]) + name[1..]))
            .Where(name => !withdrawnStillHere.Contains(char.ToLowerInvariant(name[0]) + name[1..]))
            .Where(name => !WindowsOnlyWording.ContainsKey(name))
            .ToList();
        Assert.True(keyless.Count == 0,
            "AssistWording carries sentences assist-wording.json does not name: " + string.Join(", ", keyless) +
            ". The mac owns the sentence (CLAUDE.md rule 2): propose the key on a `mac` issue, or say here " +
            "why the two apps word it differently.");

        // ---- Values last, so a sentence that differs cannot hide a missing key.
        var differs = here
            .Select(key => (key, member: WordingMember(key)))
            .Where(entry => entry.member is FieldInfo { FieldType: var type } && type == typeof(string))
            // A held constant is compared above, where it must still differ.
            .Where(entry => !heldAndAsked.Contains(entry.key))
            .Where(entry => (string?)((FieldInfo)entry.member!).GetValue(null) != wording[entry.key]!.ToString())
            .Select(entry => $"{entry.key}: contract \"{wording[entry.key]}\", here \"{((FieldInfo)entry.member!).GetValue(null)}\"")
            .ToList();
        Assert.True(differs.Count == 0,
            "These sentences differ from assist-wording.json:\n" + string.Join("\n", differs));
    }

    /// <summary>
    /// Sentences AssistWording carries that the contract deliberately does not,
    /// each with its reason. Mend-checked both ways by the test above.
    /// </summary>
    /// <summary>
    /// #1105: assist-wording.json sentences that are never said on Windows (one
    /// mechanism with SharedMediaWordingContractTests.MacOnlyKeys): not owed,
    /// so not in NamedGapLedger. Task Scheduler has no next-login state (#949 S7a).
    /// workedOutHidingPages and previewNotRebuiltForAHiddenPage (#1001): a plan for pages
    /// is answered here with the plan alone, and an added class without a word of the preview.
    /// </summary>
    internal static readonly string[] SaidOnlyOnTheMac = ["undoScheduleStartsAtTheNextLogin", "rollOverPageLocked", "rollOverPageReadOnly", "backedUpFirstThenTheWayBack",
        "workedOutHidingPages", "previewNotRebuiltForAHiddenPage",
        // #1001, the last sweep: twelve plan summaries only the Mac makes.
        "workedOutPublishingAClassOnADay", "workedOutPublishingPages", "workedOutTheStartOfTheYear",
        "workedOutSchedulingADeploy", "workedOutTheNextClassPage", "workedOutDuplicatingAPage",
        "workedOutRollingOver", "workedOutReDating", "workedOutMakingRoom", "workedOutPointingAtExpectations",
        "workedOutWhereHowITeachGoes", "workedOutReplacingHowITeach"];

    private static readonly Dictionary<string, string> WindowsOnlyWording = new(StringComparer.Ordinal)
    {
        ["DeployedToMultipleDestinations"] =
            "this app's own sentence for a deploy to more than one destination; the mac says " +
            "wording.deployed; the multi-destination sentences are the same on both apps but not generated into the contract",
        ["DeployPartiallySucceeded"] =
            "this app's own sentence for a deploy that reached some destinations; the mac's shape is " +
            "the same sentence (not generated into the contract); wording.deployWentOutTo follows #391's needs-an-answer sentence",
        ["DeployToMultipleDestinationsDidNotFinish"] =
            "this app's own sentence for a deploy that reached none of several destinations; owed on #400",
        ["PlanWillBecome"] =
            "the mac's planWillBecome(visible:withTheDatesOf:) — the dispatcher over planWillBecomeVisible, " +
            "planWillBecomeHidden and planWillBecomeVisibleWithTheDateOf, which the contract samples under those " +
            "keys; neither app gives the dispatcher a key of its own (#548, mac #524)",
        ["PartWay"] =
            "the mac's PartWayWhat.said(noun:): the dispatcher over the partWay… keys, each a member here; " +
            "neither app gives the dispatcher a key of its own (#1031)",
        ["NothingNamedForAMeeting"] =
            "the mac's own sentence (AssistPublishPlan, a publish that names nothing), said there inline and so " +
            "generated into no contract; here only a club's teacher reads it (#1031; ClubNounTests)",
        // ScheduleADeployNeedsATime left this list with #466: the mac
        // implemented #424's frames (#449) and the key is generated now.
    };

    /// <summary>The public static member a wording key names, or null.</summary>
    private static MemberInfo? WordingMember(string key)
    {
        string name = char.ToUpperInvariant(key[0]) + key[1..];
        return new[] { typeof(AssistWording), typeof(ClassChangeWording) }
            .Select(home => home.GetMember(name, BindingFlags.Public | BindingFlags.Static).FirstOrDefault())
            .FirstOrDefault(member => member is not null);
    }

    [Fact]
    public void FileFormats_PageVisibilityReadingCases()
    {
        var doc = ContractLoader.LoadJson("file-formats.json");
        var cases = doc["pageVisibility"]!["readingCases"]!.AsArray();

        foreach (var c in cases)
        {
            string pageText = c!["page"]!.ToString();
            bool expectedVisible = c["expectVisible"]!.GetValue<bool>();
            int section = c["section"]?.GetValue<int>() ?? 1;

            string fullFrontmatter = $"---\n{pageText}\n---\n# Content";

            bool actualVisible = !PageFrontmatter.IsDraft(fullFrontmatter, section);

            Assert.True(actualVisible == expectedVisible,
                $"Case '{pageText}' (section {section}) expected visible={expectedVisible} but got {actualVisible}");
        }
    }

    [Fact]
    public void CourseManagement_GradeLabels_MatchesContract()
    {
        var doc = ContractLoader.LoadJson("course-management.json");
        var cases = doc["gradeLabels"]!["cases"]!.AsArray();

        foreach (var c in cases)
        {
            if (c is null) continue;
            string code = c["code"]!.ToString();
            string expectedLabel = c["expect"]!.ToString();
            string actual = SectionAdder.GradeLabel(code);
            Assert.Equal(expectedLabel, actual);
        }
    }

    [Fact]
    public void CourseManagement_CourseCode_Normalized_And_Problems_MatchesContract()
    {
        var doc = ContractLoader.LoadJson("course-management.json");
        var normalizedCases = doc["courseCode"]!["normalized"]!.AsArray();

        foreach (var c in normalizedCases)
        {
            string typed = c!["typed"]!.ToString();
            string expected = c["expect"]!.ToString();
            Assert.Equal(expected, CourseCodeValidator.Normalize(typed));
        }

        var problemCases = doc["courseCode"]!["problems"]!.AsArray();
        foreach (var c in problemCases)
        {
            string typed = c!["typed"]!.ToString();
            var existing = c["existing"]!.AsArray().Select(e => e!.ToString()).ToList();
            string? currentCode = c["currentCode"]?.ToString();
            string? expectProblem = c["expectProblem"]?.ToString();
            string? expectShort = c["expectShort"]?.ToString();

            var (problem, shortProblem) = CourseCodeValidator.Validate(typed, existing, currentCode);
            Assert.Equal(expectProblem, problem);
            Assert.Equal(expectShort, shortProblem);
        }
    }

    [Fact]
    public void CourseManagement_ClubDetection_MatchesContract()
    {
        string onFile = ContractLoader.GetSupportPath("ontario_secondary_courses.json");
        string bcFile = ContractLoader.GetSupportPath("british_columbia_secondary_courses.json");
        var catalog = CourseNameCatalog.Load(onFile, bcFile);

        var doc = ContractLoader.LoadJson("course-management.json");
        var cases = doc["courseCode"]!["clubDetection"]!["cases"]!.AsArray();

        foreach (var c in cases)
        {
            string code = c!["code"]!.ToString();
            bool expectClub = c["expectClub"]!.GetValue<bool>();
            Assert.Equal(expectClub, ClubCodeRule.IsClub(code, catalog));
        }
    }

    [Fact]
    public void CourseManagement_DefaultCourseName_MatchesContract()
    {
        string onFile = ContractLoader.GetSupportPath("ontario_secondary_courses.json");
        string bcFile = ContractLoader.GetSupportPath("british_columbia_secondary_courses.json");
        var catalog = CourseNameCatalog.Load(onFile, bcFile);

        var doc = ContractLoader.LoadJson("course-management.json");
        var cases = doc["defaultCourseName"]!["cases"]!.AsArray();

        foreach (var c in cases)
        {
            string code = c!["code"]!.ToString();
            string? expect = c["expect"]?.ToString();
            string? actual = catalog.DefaultName(code);
            Assert.Equal(expect, actual);
        }
    }

    [Fact]
    public void CourseManagement_SectionNumbers_MatchesContract()
    {
        var doc = ContractLoader.LoadJson("course-management.json");
        var sectionNumbers = doc["sectionNumbers"]!.AsObject();

        // suggested
        var suggested = sectionNumbers["suggested"]!.AsArray();
        foreach (var s in suggested)
        {
            var existing = s!["existing"]!.AsArray().Select(x => x!.GetValue<int>()).ToList();
            int expect = s["expect"]!.GetValue<int>();
            Assert.Equal(expect, SectionAdder.SuggestedNumber(existing));
        }

        // addable
        var addable = sectionNumbers["addable"]!.AsArray();
        foreach (var a in addable)
        {
            string entry = a!["entry"]!.ToString();
            var existing = a["existing"]!.AsArray().Select(x => x!.GetValue<int>()).ToList();
            bool expect = a["expect"]!.GetValue<bool>();
            Assert.Equal(expect, SectionAdder.EntryIsAddable(entry, existing));
        }

        // entryProblems
        var entryProblems = sectionNumbers["entryProblems"]!.AsArray();
        foreach (var ep in entryProblems)
        {
            string entry = ep!["entry"]!.ToString();
            var existing = ep["existing"]!.AsArray().Select(x => x!.GetValue<int>()).ToList();
            string? expect = ep["expectProblem"]?.ToString();
            Assert.Equal(expect, SectionAdder.EntryProblem(entry, existing, "ICS3U"));
        }
    }

    [Fact]
    public void CourseManagement_ZipNames_MatchesContract()
    {
        var doc = ContractLoader.LoadJson("course-management.json");
        var zipNames = doc["zipNames"]!.AsObject();
        string courseCode = zipNames["courseCode"]!.ToString();
        var cases = zipNames["cases"]!.AsArray();

        // Each case runs on its own, so one this app owes (the Section menu's
        // backups, #489) is held open by NAME against its issue rather than
        // stopping the cases after it; the ledger fails the day it passes.
        var failures = new List<(string Name, string Why)>();
        foreach (var c in cases)
        {
            string name = c!["name"]!.ToString();
            if (Record.Exception(() => CheckOne(c)) is { } failure)
                failures.Add((name, failure.Message));
        }

        var names = cases.Select(c => c!["name"]!.ToString()).ToList();
        var failing = failures.Select(f => f.Name).ToHashSet();
        var deferred = NamedGapLedger.GapsIn(
            NamedGapLedger.ZipNameCases, names, names.Where(n => !failing.Contains(n)));
        var unexplained = failures.Where(f => !deferred.Contains(f.Name)).Select(f => $"{f.Name}: {f.Why}").ToList();
        Assert.True(unexplained.Count == 0, string.Join("\n", unexplained));

        void CheckOne(JsonNode c)
        {
            string kind = c["kind"]!.ToString();
            string name = c["name"]!.ToString();
            string filePath = $@"C:\folder\_backups\{courseCode}\{name}";

            var backup = BackupItem.From(filePath, courseCode);
            var archive = ArchivedItem.From(filePath, courseCode);

            // #161: the moment each name stands for, taken apart field by
            // field against the GREGORIAN calendar. Never re-formatted with our
            // own writer: a round trip through the same code stays green while
            // both halves are wrong (a Buddhist-calendar year reads back fine).
            if (c["moment"]?.ToString() is string moment && kind is "backup" or "archive")
            {
                DateTime expected = DateTime.ParseExact(moment, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                DateTime actual = kind == "backup" ? backup!.BackedUpAt : archive!.ArchivedAt;
                var gregorian = new GregorianCalendar();
                Assert.True(
                    gregorian.GetYear(actual) == expected.Year && gregorian.GetMonth(actual) == expected.Month
                    && gregorian.GetDayOfMonth(actual) == expected.Day && actual.Hour == expected.Hour
                    && actual.Minute == expected.Minute && actual.Second == expected.Second,
                    $"{name} read as {actual:O}, the contract says {moment}.");
            }

            switch (kind)
            {
                case "backup":
                    Assert.NotNull(backup);
                    Assert.Null(archive);
                    string expectedMaker = c["maker"]?.ToString() ?? "teacher";
                    if (expectedMaker == "teacher")
                    {
                        Assert.IsType<BackupMaker.Teacher>(backup!.Maker);
                    }
                    else if (expectedMaker == "assistant")
                    {
                        Assert.IsType<BackupMaker.Assistant>(backup!.Maker);
                        int expectedSection = c["section"]!.GetValue<int>();
                        Assert.Equal(expectedSection, ((BackupMaker.Assistant)backup.Maker).SectionNumber);
                    }
                    else if (expectedMaker == "menu")
                    {
                        var menu = Assert.IsType<BackupMaker.Menu>(backup!.Maker);
                        Assert.Equal(c["section"]!.GetValue<int>(), menu.SectionNumber);
                        // #990: which menu made it rides in the name, and the Backups list says so.
                        string menuName = c["menu"]?.ToString() ?? "section";
                        Assert.Equal(menuName, SubjectMenuLayout.ContractName(menu.InMenu));
                        if (c["description"]?.ToString() is { } words)
                        {
                            // In a course whose pages are meetings, a club, the menus are named as its menu bar titles them (#990).
                            var noun = ClassPageSchemes.NounReading(c["noun"]?.ToString());
                            Assert.Equal(words, menu.DescriptionFor(noun));
                            Assert.Equal(c["kept"]!.ToString(), backup.KeptDescription);
                            Assert.Equal(name, "ICS3U_backup_2026-08-11_221530" + menu.NameSuffix + ".zip");
                        }
                    }
                    else
                    {
                        Assert.Fail($"a maker this runner does not know: {expectedMaker}");
                    }
                    break;
                case "archive":
                    Assert.NotNull(archive);
                    Assert.Null(backup);
                    if (c["section"] is JsonNode secNode)
                    {
                        Assert.Equal(secNode.GetValue<int>(), archive!.SectionNumber);
                    }
                    else
                    {
                        Assert.Null(archive!.SectionNumber);
                    }
                    break;
                case "neither":
                    Assert.Null(backup);
                    Assert.Null(archive);
                    break;
            }
        }
    }

    [Fact]
    public void SharedRules_FollowingLinks_MatchesContract()
    {
        var doc = ContractLoader.LoadJson("shared-rules.json");
        var following = doc["followingLinks"]!.AsObject();

        Assert.True(following["publishing"]!["takesLinkedPages"]!.GetValue<bool>());
        Assert.True(following["publishing"]!["transitive"]!.GetValue<bool>());
        Assert.True(following["publishing"]!["disclosedInThePlan"]!.GetValue<bool>());

        Assert.True(following["unpublishing"]!["takesALinkedPageOnlyWhenNothingElseNeedsIt"]!.GetValue<bool>());
        Assert.True(following["unpublishing"]!["aReferrerCountsOnlyWhenVisible"]!.GetValue<bool>());

        var exclusions = following["neverTakenDownByFollowingLinks"]!.AsArray();
        Assert.Equal(3, exclusions.Count);
    }

    [Fact]
    public void SharedRules_ActivityTrailEvents_Exist()
    {
        var doc = ContractLoader.LoadJson("shared-rules.json");
        var events = doc["activityTrail"]!["mustRecord"]!.AsArray();

        // `appliesOn` names the platforms an event belongs to; an entry
        // without it belongs to both. Honouring it is not a loosening: the
        // assertion below is still equality, so an event this app records
        // and the contract does not still fails. Without it, "built site
        // moved out of the working folder" (appliesOn: mac) held this test
        // red on Windows no matter what was implemented here, and a test
        // that cannot go green stops being read.
        var contractKeys = events
            .Where(e => e!["appliesOn"] is null
                        || e!["appliesOn"]!.AsArray().Any(p => p!.ToString() == "windows"))
            .Select(e => e!["event"]!.ToString())
            .ToHashSet();

        var codeKeys = Enum.GetValues<ActivityTrail.Event>()
            .Select(ActivityTrail.KeyFor)
            .ToHashSet();

        // `appliesOn` above is for a difference that is permanent and
        // deliberate. This is the other case: an event Windows OWES and has
        // not built yet, named in the ledger with the issue and the milestone
        // that own it. Everything not in the ledger is still compared for
        // equality, and the ledger itself fails if the event starts existing
        // here or stops being in the contract. See NamedGapLedger for why this
        // is not written into the contract as `appliesOn`.
        var deferred = NamedGapLedger.GapsIn(
            NamedGapLedger.ActivityTrailEvents, contractKeys, codeKeys);

        Assert.Equal(contractKeys.Except(deferred).ToHashSet(), codeKeys);
    }

    [Fact]
    public void AppRules_PreviewPorts_MatchesContract()
    {
        var doc = ContractLoader.LoadJson("app-rules.json");
        var previewPorts = doc["previewPorts"]!;
        int wsOffset = previewPorts["websocketOffset"]!.GetValue<int>();
        Assert.Equal(1000, wsOffset);
    }

    [Fact]
    public void SharedRules_WorkingFolderPathBar_MatchesContract()
    {
        var doc = ContractLoader.LoadJson("shared-rules.json");
        var bar = doc["workingFolderPathBar"]!;
        var actions = bar["actions"]!.AsArray();

        var revealAction = actions.FirstOrDefault(a => a?["action"]?.ToString() == "reveal");
        Assert.NotNull(revealAction);
        Assert.Equal("Show in File Explorer", revealAction["windowsLabel"]?.ToString());

        var openAction = actions.FirstOrDefault(a => a?["action"]?.ToString() == "open");
        Assert.NotNull(openAction);
        Assert.Equal("Open Folder", openAction["windowsLabel"]?.ToString());

        // The ancestor crumbs were hand-typed here until 2026-09-06 and are
        // now DATA: shared-rules.json → workingFolderPathBar.ancestorPaths
        // gained `windowsCases`, and SharedRuleContractTests runs them. A copy
        // kept here as well would be the thing contracts/ exists to end.
    }

    [Fact]
    public void AppRules_CredentialPrompts_MatchesContract()
    {
        var doc = ContractLoader.LoadJson("app-rules.json");
        var cases = doc["credentialPrompts"]!["cases"]!.AsArray();

        // A prompt this app has no request for yet (#709's unit-plan prompts,
        // owed by #824) is held open by the prompt's own text. A held prompt
        // must match NOTHING here (plan review M2): the gap is "no request
        // yet", and matching the wrong request is a second fault the entry
        // must not hide. Every other prompt is compared exactly as before.
        var failing = new List<string>();
        var named = new List<string>();
        foreach (var c in cases)
        {
            if (c is null) continue;
            string prompt = c["prompt"]!.ToString();
            string expectRequest = c["expectRequest"]!.ToString();
            named.Add(prompt);

            var match = CredentialRequests.MatchPrompt(prompt);
            string actualName = match?.Name ?? "";
            if (actualName != expectRequest) failing.Add(prompt);
            if (actualName != expectRequest && NamedGapLedger.Holding(NamedGapLedger.CredentialPromptCases, prompt) is { } owed)
                Assert.True(match is null,
                    $"\"{prompt}\" is ledgered as having no request here yet (issue #{owed.Issue}), and it " +
                    $"matches \"{actualName}\" instead of \"{expectRequest}\": a wrong request, not a missing one.");
        }
        var deferred = NamedGapLedger.GapsIn(NamedGapLedger.CredentialPromptCases, named, named.Except(failing));
        var unexplained = failing.Where(prompt => !deferred.Contains(prompt)).ToList();
        Assert.True(unexplained.Count == 0, "prompts matched wrongly: " + string.Join(" | ", unexplained));
    }

    [Fact]
    public void AppRules_CredentialRequests_MatchesContract()
    {
        var doc = ContractLoader.LoadJson("app-rules.json");
        var requests = doc["credentialRequests"]!["requests"]!.AsArray();

        var codeRequests = new Dictionary<string, CredentialRequest>
        {
            ["netlifyToken"] = CredentialRequests.NetlifyToken,
            ["cloudflareToken"] = CredentialRequests.CloudflareToken,
            ["githubToken"] = CredentialRequests.GitHubToken,
            ["cloudflareAccountID"] = CredentialRequests.CloudflareAccountID,
            ["cloudflareAccountIDHelp"] = CredentialRequests.CloudflareAccountIDHelp,
            ["teacherSurname"] = CredentialRequests.TeacherSurname,
            ["siteName"] = CredentialRequests.SiteName,
            ["siteNameConflict"] = CredentialRequests.SiteNameConflict,
            ["repositoryNameConflict"] = CredentialRequests.RepositoryNameConflict,
            ["unitPlanUsername"] = CredentialRequests.UnitPlanUsername,
            ["unitPlanPassword"] = CredentialRequests.UnitPlanPassword,
        };

        // A request this app does not have yet (#709's unit-plan username and
        // password, owed by #824) is held open by name. "Has it here" is any
        // public CredentialRequest on CredentialRequests, not only this
        // dictionary, so the entry closes the day the request is written
        // even if this list is not extended; every other request is compared
        // field by field as before.
        var defined = typeof(CredentialRequests).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Select(field => field.GetValue(null)).OfType<CredentialRequest>().Select(request => request.Name)
            .Concat(codeRequests.Keys);
        var named = requests.Select(r => r!["name"]!.ToString()).ToList();
        var deferred = NamedGapLedger.GapsIn(NamedGapLedger.CredentialRequestNames, named, defined);
        // A request this app has and says in older words (#696's TTL step,
        // owed by #921) is held
        // by name: its title, label, secrecy, link and number of steps are
        // still compared exactly, and its explanation and steps together must
        // still differ from the contract's, so the entry fails the day they
        // match. The day the contract drops the request, the entry fails too.
        NamedGapLedger.StillNamed(NamedGapLedger.CredentialRequestsSaidDifferently, named);
        int saidDifferently = 0;

        foreach (var req in requests)
        {
            if (req is null) continue;
            string name = req["name"]!.ToString();
            if (deferred.Contains(name)) continue;
            Assert.True(codeRequests.TryGetValue(name, out var codeReq), $"Missing request definition for {name}");

            Assert.Equal(req["title"]!.ToString(), codeReq!.Title);
            Assert.Equal(req["fieldLabel"]!.ToString(), codeReq.FieldLabel);
            Assert.Equal(req["isSecret"]!.GetValue<bool>(), codeReq.IsSecret);
            // GitHub's link carries the days to the token's end date, so only
            // the page it opens is the same on every day (#669); the rest is
            // compared in GitHubPagesContractTests.
            if (name == "githubToken")
                Assert.Equal(req["linkAddress"]!.ToString().Split('?')[0], codeReq.LinkAddress!.Split('?')[0]);
            else
                Assert.Equal(req["linkAddress"]!.ToString(), codeReq.LinkAddress);
            Assert.Equal(req["linkTitle"]!.ToString(), codeReq.LinkTitle);

            var expectSteps = req["steps"]!.AsArray().Select(s => s!.ToString()).ToList();
            if (NamedGapLedger.Holding(NamedGapLedger.CredentialRequestsSaidDifferently, name) is { } held)
            {
                saidDifferently++;
                Assert.Equal(expectSteps.Count, codeReq.Steps.Count);
                bool same = req["explanation"]!.ToString() == codeReq.Explanation && expectSteps.SequenceEqual(codeReq.Steps);
                Assert.False(same, NamedGapLedger.ClosedMessage(held));
                continue;
            }

            // The explanation is the LONGEST thing a teacher reads in one of
            // these dialogs and was the one field this sweep did not check —
            // found 2026-09-07 while writing the hand-driven procedure for the
            // new-site dialog, which told the checker not to eyeball it
            // "because the contract pins it". It did not. It does now.
            Assert.Equal(MachineWord.Fill(req["explanation"]!.ToString()), codeReq.Explanation);
            Assert.Equal(expectSteps, codeReq.Steps);
        }
        Assert.Equal(NamedGapLedger.All.Count(entry => entry.Area == NamedGapLedger.CredentialRequestsSaidDifferently), saidDifferently);
    }

    [Fact]
    public void SharedRules_CurriculumRules_MatchesContract()
    {
        var doc = ContractLoader.LoadJson("shared-rules.json");
        var rules = doc["curriculumRules"]!;

        // expectationWording
        var wordingCases = rules["expectationWording"]!["cases"]!.AsArray();
        foreach (var c in wordingCases)
        {
            if (c is null) continue;
            string body = c["body"]!.ToString();
            string expect = c["expect"]!.ToString();
            string actual = CurriculumRules.ExpectationWording(body);
            Assert.Equal(expect, actual);
        }

        // isCurriculumPage
        var pageCases = rules["isCurriculumPage"]!["cases"]!.AsArray();
        foreach (var c in pageCases)
        {
            if (c is null) continue;
            string path = c["path"]!.ToString();
            bool expect = c["expect"]!.GetValue<bool>();
            // #614: what the course declares in curriculum_folders; absent means none.
            var declared = (c["curriculumFolders"]?.AsArray() ?? new JsonArray()).Select(n => n!.ToString()).ToList();
            bool actual = CurriculumRules.IsCurriculumPage(path, declared);
            Assert.True(expect == actual, $"isCurriculumPage “{path}” (declared: {string.Join(", ", declared)}) should be {expect}.");
        }

        // isExpectationCode
        var codeCases = rules["isExpectationCode"]!["cases"]!.AsArray();
        foreach (var c in codeCases)
        {
            if (c is null) continue;
            string code = c["code"]!.ToString();
            bool expect = c["expect"]!.GetValue<bool>();
            bool actual = CurriculumRules.IsExpectationCode(code);
            Assert.Equal(expect, actual);
        }
    }

    [Fact]
    public void SharedRules_AssistantModelChoice_MatchesContract()
    {
        var doc = ContractLoader.LoadJson("shared-rules.json");
        var modelChoice = doc["assistantModelChoice"]!;

        Assert.Equal("automatic", modelChoice["defaultChoice"]!.ToString());

        var choices = modelChoice["choices"]!.AsArray();
        var choiceKeys = choices.Select(c => c!["key"]!.ToString()).ToList();
        Assert.Equal(new[] { "automatic", "smaller", "larger" }, choiceKeys);

        foreach (var c in choices)
        {
            string key = c!["key"]!.ToString();
            string expectLabel = c["label"]!.ToString();
            Assert.Equal(expectLabel, AssistModelChoice.Label(key));
        }

        // Automatic choice resolves at point of use based on budget
        var budget8Gb = new AssistHardwareBudget(8L * 1024 * 1024 * 1024);
        var budget16Gb = new AssistHardwareBudget(16L * 1024 * 1024 * 1024);

        Assert.Equal(AssistModelTier.Small, AssistModelChoice.Resolved(AssistModelChoice.Automatic, budget8Gb));
        Assert.Equal(AssistModelTier.Large, AssistModelChoice.Resolved(AssistModelChoice.Automatic, budget16Gb));

        // Automatic never produces a caution
        Assert.Null(AssistModelChoice.Caution(AssistModelChoice.Automatic, budget8Gb));
        Assert.Null(AssistModelChoice.Caution(AssistModelChoice.Automatic, budget16Gb));

        // Hand-picked larger choice on 8 GB machine produces caution naming memory numbers
        string? caution = AssistModelChoice.Caution(AssistModelChoice.Larger, budget8Gb);
        Assert.NotNull(caution);
        Assert.Contains("8 GB", caution);
        Assert.Contains(AssistModelTier.Large.DisplayName(), caution);
        Assert.Contains(AssistModelTier.Large.MemoryDescription(), caution);
    }

    [Fact]
    public void SharedRules_AssistantModelChoice_NamesNoModel()
    {
        var doc = ContractLoader.LoadJson("shared-rules.json");
        var jargonList = doc["assistantModelChoice"]!["namesNoModel"]!["jargon"]!
            .AsArray()
            .Select(j => j!.ToString().ToLowerInvariant())
            .ToList();

        var budget = new AssistHardwareBudget(8L * 1024 * 1024 * 1024);

        var allStrings = new List<string>
        {
            AssistModelTier.Small.DisplayName(),
            AssistModelTier.Large.DisplayName(),
            AssistModelTier.Small.ChoiceLabel(),
            AssistModelTier.Large.ChoiceLabel(),
            AssistModelTier.Small.SizeGuidance(),
            AssistModelTier.Large.SizeGuidance(),
            AssistModelChoice.Label(AssistModelChoice.Automatic),
            AssistModelChoice.Detail(AssistModelChoice.Automatic, budget),
            AssistModelChoice.Detail(AssistModelChoice.Smaller, budget),
            AssistModelChoice.Detail(AssistModelChoice.Larger, budget),
            AssistModelChoice.Caution(AssistModelChoice.Larger, budget) ?? "",
        };

        foreach (string text in allStrings)
        {
            string lower = text.ToLowerInvariant();
            foreach (string jargon in jargonList)
            {
                Assert.False(
                    lower.Contains(jargon),
                    $"User-facing string '{text}' contains forbidden model jargon '{jargon}'");
            }
        }
    }

    /// <summary>Every tool name <c>plantoir-mcp</c> declares.</summary>
    private static readonly HashSet<string> PlantoirToolNames = typeof(Plantoir.Mcp.PlantoirTools)
        .GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance)
        .Select(method => method
            .GetCustomAttribute<ModelContextProtocol.Server.McpServerToolAttribute>())
        .Where(attribute => attribute is not null)
        .Select(attribute => attribute!.Name!)
        .ToHashSet(StringComparer.OrdinalIgnoreCase);

    [Fact]
    public void AssistCases_Tools_MatchesContract()
    {
        var doc = ContractLoader.LoadJson("assist-cases.json");
        var tools = doc["tools"]!.AsObject();

        var localTools = tools["local"]!.AsArray().Select(t => t!.ToString()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Assert.Equal(localTools, AssistAgent.ForTheLocalModel);

        var needsApproval = tools["needsApproval"]!.AsArray().Select(t => t!.ToString()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Assert.Equal(needsApproval, AssistAgent.DeploysToStudents);

        // The tools the CONTRACT says the mac shows an MCP client and not its
        // local model. It went from three to ten on 2026-09-08, when the mac
        // built the six this app had had all along plus their plan twins — see
        // issue #70. What changed for Windows was not the tools, which were
        // already served, but the FIXED PHRASINGS that reach them.
        // MCP-only means the local MODEL is not SHOWN a tool. Asserted about
        // THIS app rather than by retyping the contract's list: an inline copy
        // goes red only when the contract moves, and the fix is always to
        // retype it — which is the pattern issue #146 called out and CLAUDE.md
        // means by "deserialise, don't retype".
        //
        // The two halves are the whole meaning of the word. Nothing MCP-only
        // may be in the local surface, which is what protects the measured
        // routing accuracy of the thirteen; and every one of them must still
        // be reachable, because MCP-only says nothing about whether a teacher
        // may ask for it — six of these ten are reached by a fixed phrasing,
        // matched in code, that no model ever sees (issue #70).
        var mcpOnly = tools["mcpOnly"]!.AsArray().Select(t => t!.ToString()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Assert.NotEmpty(mcpOnly);

        foreach (string tool in mcpOnly)
        {
            Assert.False(AssistAgent.ForTheLocalModel.Contains(tool),
                $"{tool} is MCP-only in the contract and this app shows it to the local model, " +
                "which spends routing accuracy the measurement was taken against.");

            Assert.True(PlantoirToolNames.Contains(tool),
                $"{tool} is MCP-only in the contract and this server does not offer it at all, " +
                "so nothing here can reach it — by a fixed phrasing or otherwise.");
        }
    }

    /// <summary>
    /// Every write the LOCAL MODEL can reach and that has a plan_ twin must
    /// be in <see cref="AssistAgent.PlanTwins"/>, or the confirmation setting
    /// silently does nothing for it — a teacher who asked to be shown what
    /// would happen is shown nothing, and only for some requests.
    ///
    /// Deliberately scoped to the local surface: the contract lists twins for
    /// writes the local model is never offered, and this loop cannot check
    /// what it does not route.
    ///
    /// <para><b>It is a floor, not a ceiling, and the difference matters.</b>
    /// "The local model is never offered it" does NOT mean nothing reaches it
    /// — a FIXED PHRASING reaches a tool no model is shown, and then wants the
    /// same gate. <c>re_date_classes</c> has been in
    /// <see cref="AssistAgent.PlanTwins"/> for exactly that reason, and
    /// <c>make_room_for_classes</c> joined it on 2026-09-09 (issue #70). So
    /// the loop below skips what it cannot judge; the check underneath it,
    /// that nothing is gated behind a twin the CONTRACT does not know, is what
    /// keeps the additions honest.</para>
    /// </summary>
    [Fact]
    public void PlanTwins_CoverEveryLocalWriteThatHasOne()
    {
        var tools = ContractLoader.LoadJson("assist-cases.json")!["tools"]!.AsObject();
        var local = tools["local"]!.AsArray().Select(t => t!.ToString()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var twins = tools["planTwins"]!.AsObject();

        foreach (var (write, twin) in twins)
        {
            if (!local.Contains(write)) continue;

            // Deploying waits on its own button whatever the setting says, so
            // its twin is never the thing a teacher is shown.
            if (AssistAgent.NeedsApproval(write)) continue;

            Assert.True(AssistAgent.PlanTwins.ContainsKey(write),
                $"{write} is a local write with a plan twin, but the confirmation gate does not know it");
            Assert.Equal(twin!.ToString(), AssistAgent.PlanTwins[write]);
        }

        // And nothing is gated behind a twin that is not in the contract.
        foreach (var (write, twin) in AssistAgent.PlanTwins)
            Assert.Equal(twin, twins[write]!.ToString());
    }

    [Fact]
    public void AssistantConfirmation_MatchesContract()
    {
        var doc = ContractLoader.LoadJson("shared-rules.json");
        var conf = doc["assistantConfirmation"]!.AsObject();

        bool defaultsToOn = conf["defaultsToOn"]!.GetValue<bool>();
        Assert.True(defaultsToOn);

        int plansBeforeMention = conf["mentionedAfter"]!["plansAccepted"]!.GetValue<int>();
        Assert.Equal(plansBeforeMention, AssistStopAskingOffer.PlansBeforeMentioning);

        // NeedsApproval only applies to DeploysToStudents (deploy_section, schedule_deploy)
        Assert.True(AssistAgent.NeedsApproval("deploy_section"));
        Assert.True(AssistAgent.NeedsApproval("schedule_deploy"));
        Assert.False(AssistAgent.NeedsApproval("publish_pages"));
        Assert.False(AssistAgent.NeedsApproval("list_pages"));
        Assert.False(AssistAgent.NeedsApproval("cancel_scheduled_deploy"));
    }

    [Fact]
    public void AppRules_DeployArguments_MatchesContract()
    {
        var doc = ContractLoader.LoadJson("app-rules.json");
        var cases = doc["deployArguments"]!["cases"]!.AsArray();

        foreach (var c in cases)
        {
            if (c is null) continue;
            string name = c["name"]!.ToString();
            string course = c["course"]!.ToString();
            int section = c["section"]!.GetValue<int>();
            string cloudflareAccountID = c["cloudflareAccountID"]?.ToString() ?? "";
            var configJson = c["configuration"]!.ToJsonString();
            var config = CourseConfiguration.FromBytes(System.Text.Encoding.UTF8.GetBytes(configJson));

            // A case carrying `unattended` is the SCHEDULED deploy's shape, and
            // nothing else passes it — the Deploy button, the assistant and an
            // MCP client all leave it off, because a question they raise
            // becomes a dialog somebody is there to answer. Read rather than
            // assumed: a case added on the mac with this key set arrives here
            // as a real assertion instead of being silently ignored, which is
            // what happened while this app appended the flag in its own
            // scheduled wrapper instead.
            bool unattended = c["unattended"]?.GetValue<bool>() ?? false;

            var actual = DeployCommand.Arguments(course, section, config, cloudflareAccountID, unattended);
            var expected = c["expectArguments"]!.AsArray().Select(x => x!.ToString()).ToList();

            Assert.Equal(expected, actual);
        }
    }

    [Fact]
    public void AppRules_ConfigurationRules_MatchesContract()
    {
        var doc = ContractLoader.LoadJson("app-rules.json");
        var rules = doc["configurationRules"]!.AsObject();

        foreach (var c in rules["cloudflareAccountID"]!.AsArray())
        {
            if (c is null) continue;
            string input = c["input"]!.ToString();
            string? expect = c["expectProblem"]?.ToString();
            Assert.Equal(expect, CourseConfiguration.CloudflareAccountProblem(input));
        }

        foreach (var c in rules["customDomain"]!.AsArray())
        {
            if (c is null) continue;
            string input = c["input"]!.ToString();
            string expect = c["expectNormalized"]!.ToString();
            Assert.Equal(expect, CourseConfiguration.NormalizedCustomDomain(input));
        }

        string tempDir = Directory.CreateTempSubdirectory("contract-deployfolder").FullName;
        try
        {
            string realFile = Path.Combine(tempDir, "not-a-folder.txt");
            File.WriteAllText(realFile, "x");
            string missing = Path.Combine(tempDir, "nope");

            foreach (var c in rules["deployFolder"]!.AsArray())
            {
                if (c is null) continue;
                string input = c["input"]!.ToString()
                    .Replace("@MISSING@", missing)
                    .Replace("@FILE@", realFile)
                    .Replace("@FOLDER@", tempDir);
                string? expect = c["expectProblem"]?.ToString();
                Assert.Equal(expect, CourseConfiguration.DeployFolderProblem(input));
            }
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void AppRules_FailureExplanations_MatchesContract()
    {
        var doc = ContractLoader.LoadJson("app-rules.json");
        var cases = doc["failureExplanations"]!["cases"]!.AsArray();

        // Every case is played and every mismatch reported, rather than
        // stopping at the first: this list grows from the mac, and a red that
        // names only its first case hides which issues own the rest.
        //
        // A case this app does not recognise yet (#696's token refusals, owed
        // by #921) is held by its `why` up
        // to the first colon, the cases having no name. A held case must name
        // exactly one case and be explained by NOTHING here, the contract's
        // honest fallback (the raw output is shown): never by another
        // sentence, and the entry fails the day this app says the contract's.
        var keys = cases.Select(c => c?["why"]?.ToString().Split(':')[0] ?? "").ToList();
        NamedGapLedger.StillNamed(NamedGapLedger.FailureExplanationCases, keys);
        int heldCases = 0;
        var mismatches = new List<string>();
        for (int index = 0; index < cases.Count; index++)
        {
            var c = cases[index];
            if (c is null) continue;
            string? expect = c["expect"]?.ToString();
            string? actual = FailureExplainer.Explanation(c["output"]!.ToString());
            if (NamedGapLedger.Holding(NamedGapLedger.FailureExplanationCases, keys[index]) is { } held && keys[index].Length > 0)
            {
                heldCases++;
                Assert.Equal(1, keys.Count(key => key == keys[index]));
                Assert.False(expect == actual, NamedGapLedger.ClosedMessage(held));
                Assert.True(actual is null, $"case {index} is held as not recognised here (#{held.Issue}), and this app explains it as \"{actual}\": a wrong explanation, not a missing one");
                continue;
            }
            if (expect != actual)
                mismatches.Add($"case {index}: expected \"{expect ?? "null"}\", got \"{actual ?? "null"}\"");
        }
        Assert.Equal(NamedGapLedger.All.Count(entry => entry.Area == NamedGapLedger.FailureExplanationCases), heldCases);
        Assert.True(mismatches.Count == 0,
            "app-rules.json → failureExplanations: " + mismatches.Count + " of " + cases.Count +
            " cases explained differently here:\n" + string.Join("\n", mismatches));
    }

    [Fact]
    public void AppRules_LauncherFlags_MatchesContract()
    {
        var doc = ContractLoader.LoadJson("app-rules.json");
        var section = doc["launcherFlags"]!.AsObject();

        string repoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        string previewScript = File.ReadAllText(Path.Combine(repoRoot, "preview.ps1"));
        string setupScript = File.ReadAllText(Path.Combine(repoRoot, "setup.ps1"));
        string deployScript = File.ReadAllText(Path.Combine(repoRoot, "deploy.ps1"));

        var previewFlags = section["preview"]!.AsArray().Select(x => x!["flag"]!.ToString().Split(' ')[0]).ToList();
        // A flag preview.ps1 does not take yet is held open by name; it
        // closes the day preview.ps1 carries it (#729's --for-deploy was,
        // until #828 landed).
        var deferred = NamedGapLedger.GapsIn(NamedGapLedger.PreviewLauncherFlags, previewFlags,
            previewFlags.Where(flag => previewScript.Contains(flag, StringComparison.OrdinalIgnoreCase)));
        foreach (var flag in previewFlags.Where(flag => !deferred.Contains(flag)))
        {
            Assert.Contains(flag, previewScript, StringComparison.OrdinalIgnoreCase);
        }

        var setupFlags = section["setup"]!.AsArray().Select(x => x!["flag"]!.ToString().Split(' ')[0]).ToList();
        foreach (var flag in setupFlags)
        {
            Assert.Contains(flag, setupScript, StringComparison.OrdinalIgnoreCase);
        }

        var deployFlags = new[] { "--target", "--account", "--to-folder" };
        foreach (var flag in deployFlags)
        {
            Assert.Contains(flag, deployScript, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void SharedRules_PageNaming_MatchesContract()
    {
        var doc = ContractLoader.LoadJson("shared-rules.json");
        var cases = doc["pageNaming"]!["cases"]!.AsArray();

        foreach (var c in cases)
        {
            if (c is null) continue;
            string file = c["file"]!.ToString();
            string? frontmatterTitle = c["frontmatterTitle"]?.ToString();
            string expected = c["shown"]!.ToString();

            string pageText = frontmatterTitle is not null
                ? $"---\ntitle: {frontmatterTitle}\n---\nBody"
                : "Body without frontmatter";

            string actual = PagePaths.DisplayTitle(file, pageText);
            Assert.Equal(expected, actual);
        }
    }

    [Fact]
    public void SharedRules_SidebarFilter_MatchesContract()
    {
        var doc = ContractLoader.LoadJson("shared-rules.json");
        var section = doc["sidebarFilter"]!.AsObject();

        var coursesData = section["courses"]!.AsArray();
        var courses = coursesData.Select(cd =>
        {
            string code = cd!["code"]!.ToString();
            string name = cd["name"]!.ToString();
            // code is the folder; a course may carry its own course_code, the
            // reference marker and a copy number (#1002, "HSP3U 2").
            string courseCode = cd["courseCode"]?.ToString() ?? code;
            string kept = cd["keptForReference"]?.GetValue<bool>() == true ? ", \"kept_for_reference\": true" : "";
            string copy = cd["copyNumber"] is { } number ? $", \"reference_copy_number\": {number}" : "";
            var config = CourseConfiguration.FromBytes(System.Text.Encoding.UTF8.GetBytes(
                $$"""{"course_code": "{{courseCode}}", "course_name": "{{name}}", "section_numbers": [1]{{kept}}{{copy}}}"""));
            return new Course(code, Path.Combine("C:\\test\\courses", code), config);
        }).ToList();

        var cases = section["cases"]!.AsArray();
        foreach (var c in cases)
        {
            if (c is null) continue;
            string filter = c["filter"]!.ToString();
            var expect = c["expect"]!.AsArray().Select(x => x!.ToString()).ToList();

            var matches = Workspace.Filter(courses, filter).Select(x => x.Code).ToList();
            Assert.Equal(expect, matches);
        }
    }

    [Fact]
    public void SharedRules_TranscriptStripping_MatchesContract()
    {
        var doc = ContractLoader.LoadJson("shared-rules.json");
        var cases = doc["transcriptStripping"]!["cases"]!.AsArray();

        foreach (var c in cases)
        {
            if (c is null) continue;
            string input = c["input"]!.ToString();
            string expect = c["expect"]!.ToString();

            string actual = TranscriptBuilder.StripControlSequences(input);
            Assert.Equal(expect, actual);
        }
    }

    [Fact]
    public void SharedRules_ScheduledDeployRefusals_MatchesContract()
    {
        var doc = ContractLoader.LoadJson("shared-rules.json");
        var cases = doc["scheduledDeployRefusals"]!["cases"]!.AsArray();

        var now = new DateTime(2026, 8, 18, 12, 0, 0);

        foreach (var c in cases)
        {
            if (c is null) continue;
            string name = c["name"]!.ToString();
            string? expectRefusal = c["expectRefusal"]?.ToString();
            var given = c["given"]!.AsObject();

            bool isPast = given["whenIsInThePast"]?.GetValue<bool>() ?? false;
            DateTime when = isPast ? now.AddHours(-1) : now.AddHours(2);

            string target = given["target"]?.ToString() ?? "netlify";
            string folderPath = given["folderProblem"]?.GetValue<bool>() == true ? "" : "C:\\Sites\\valid";
            string cloudflareAccountID = given["cloudflareAccountID"]?.ToString() ?? "0123456789abcdef0123456789abcdef";
            bool hasDeployed = given["hasDeployedBefore"]?.GetValue<bool>() ?? true;

            // An ADDITIONAL destination — present only on the cases entry
            // 305 added. additionalTargetHasDeployedBefore defaults to true
            // so the "never deployed" case fires only when a scenario asks
            // for it explicitly.
            string? additionalTarget = given["additionalTarget"]?.ToString();
            string additionalFolderPath = given["additionalFolderProblem"]?.GetValue<bool>() == true ? "" : "C:\\Sites\\additional";
            bool additionalHasDeployed = given["additionalTargetHasDeployedBefore"]?.GetValue<bool>() ?? true;

            string tempDir = Directory.CreateTempSubdirectory("contract-sched-deploy").FullName;
            try
            {
                string additionalTargetsJson = additionalTarget is null
                    ? "[]"
                    : $$"""[{"type": "{{additionalTarget}}", "path": "{{additionalFolderPath.Replace("\\", "\\\\")}}"}]""";
                var config = CourseConfiguration.FromBytes(System.Text.Encoding.UTF8.GetBytes($$"""
                {
                    "course_code": "ICS3U",
                    "course_name": "Computer Science",
                    "section_numbers": [1],
                    "deploy_target": "{{target}}",
                    "deploy_folder_path": "{{folderPath.Replace("\\", "\\\\")}}",
                    "additional_deploy_targets": {{additionalTargetsJson}}
                }
                """));
                var course = new Course("ICS3U", tempDir, config);

                if (hasDeployed)
                {
                    if (target == "cloudflare_pages")
                    {
                        Directory.CreateDirectory(Path.Combine(tempDir, ".cloudflare_sites"));
                        File.WriteAllText(Path.Combine(tempDir, ".cloudflare_sites", "section1.json"), "{}");
                    }
                    else if (target == "netlify" || target == "local_folder")
                    {
                        Directory.CreateDirectory(Path.Combine(tempDir, ".netlify_sites"));
                        File.WriteAllText(Path.Combine(tempDir, ".netlify_sites", "section1.json"), "{}");
                    }
                }
                if (additionalTarget is not null && additionalHasDeployed)
                {
                    string folderName = additionalTarget == "cloudflare_pages" ? ".cloudflare_sites" : ".netlify_sites";
                    Directory.CreateDirectory(Path.Combine(tempDir, folderName));
                    File.WriteAllText(Path.Combine(tempDir, folderName, "section1.json"), "{}");
                }

                string? problem = ScheduledDeploy.Problem(course, 1, when, now, cloudflareAccountID);

                if (expectRefusal is null)
                {
                    Assert.Null(problem);
                }
                else
                {
                    Assert.NotNull(problem);
                    switch (expectRefusal)
                    {
                        case "hasAlreadyPassed":
                            Assert.Contains("has already passed", problem);
                            break;
                        case "deployFolderNeedsAttention":
                            Assert.Contains("needs attention first", problem);
                            break;
                        case "cloudflareAccountMissing":
                            // The one text every way to deploy says (#1129).
                            Assert.Equal(DeployAccountNeed.First(config.AllDeployDestinations, cloudflareAccountID, SavedDeployTokens.Unknown)!.AsText, problem);
                            break;
                        case "neverDeployed":
                        case "additionalDestinationNeverDeployed":
                            // Compared WHOLE (#344 / mac #322): both contain
                            // "has never been deployed to", so a substring
                            // cannot tell the primary's from an additional's.
                            string rendered = ContractLoader.LoadJson("shared-rules.json")!
                                ["scheduledDeployRefusals"]!["wording"]![expectRefusal]!.ToString()
                                .Replace("{course}", "ICS3U").Replace("{section}", "1")
                                .Replace("{destination}", c["destinationNamed"]!.ToString());
                            Assert.Equal(rendered, problem);
                            break;
                        case "additionalDeployFolderNeedsAttention":
                            Assert.Contains("also deploys to a folder", problem);
                            Assert.Contains("needs attention first", problem);
                            break;
                        case "additionalCloudflareAccountMissing":
                            // The one text every way to deploy says (#1129).
                            Assert.Equal(DeployAccountNeed.First(config.AllDeployDestinations, cloudflareAccountID, SavedDeployTokens.Unknown)!.AsText, problem);
                            break;
                        default:
                            Assert.Fail($"Unknown refusal case: {expectRefusal}");
                            break;
                    }
                }
            }
            finally
            {
                try { Directory.Delete(tempDir, recursive: true); } catch { }
            }
        }
    }

    [Fact]
    public void FileFormats_CourseConfigKeys_MatchesContract()
    {
        var doc = ContractLoader.LoadJson("file-formats.json");
        var keys = doc["courseConfigKeys"]!["keys"]!.AsArray().Select(k => k!["key"]!.ToString()).ToList();

        string repoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        string source = File.ReadAllText(Path.Combine(repoRoot, "windows-app", "Plantoir.Core", "Models", "CourseConfiguration.cs"));

        // A key this app does not carry yet is held open by name against the
        // issue that owns it (NamedGapLedger, on that issue's milestone), and
        // the ledger fails the day the key appears in CourseConfiguration.cs.
        var here = keys.Where(key => source.Contains($"\"{key}\"")).ToList();
        var deferred = NamedGapLedger.GapsIn(NamedGapLedger.CourseConfigKeys, keys, here);

        var missing = keys.Where(key => !here.Contains(key) && !deferred.Contains(key)).ToList();
        Assert.True(missing.Count == 0,
            "file-formats.json → courseConfigKeys names keys CourseConfiguration.cs does not: " +
            string.Join(", ", missing));
    }

    private sealed class ScriptedModel : IChatModel
    {
        public Task<ModelReply?> Ask(JsonArray messages, JsonArray tools, CancellationToken cancellation) =>
            Task.FromResult<ModelReply?>(null);
    }

    private sealed class DummyTools : IToolServer
    {
        public Task<AssistToolAnswer> CallTool(string name, JsonObject arguments, Action<string>? progress = null, CancellationToken cancellation = default) =>
            Task.FromResult(AssistToolAnswer.Same("OK"));
    }

    /// <summary>
    /// <c>app-rules.json</c> → <c>outsideAgents.agents[].menuItem</c> (#491 item 8;
    /// <c>menuItemWhy</c>): the item's title inside Revise With ▸, in the menu bar
    /// and every row's menu. Until #491 no Windows test read this key, so the
    /// mac's rename from "Revise with Claude…" to "Claude…" turned nothing red.
    /// </summary>
    [Fact]
    public void TheOutsideAgentsMenuTitles_AreTheContracts()
    {
        var agents = ContractLoader.LoadJson("app-rules.json")["outsideAgents"]!["agents"]!.AsArray();
        string Title(string key) => agents.Single(a => a!["key"]!.ToString() == key)!["menuItem"]!.ToString();
        Assert.Equal(Title("claude"), ClaudeCodeLauncher.MenuItemTitle);
        Assert.Equal(Title("codex"), CodexLauncher.MenuItemTitle);
        Assert.Equal(Title("copilot"), CopilotLauncher.MenuItemTitle);
        var held = NamedGapLedger.OutsideDoorsHeld(agents.Select(a => a!["key"]!.ToString()));
        Assert.Equal(3, agents.Count - held.Count);
    }

    /// <summary>
    /// #912 night-5w (rulings round 3, pm round 3): a name another window is
    /// making is no longer refused, so "A copy called … is already being made"
    /// is retired from the contract and is said nowhere here.
    /// </summary>
    [Fact]
    public void SharedRules_CopyAlreadyBeingMade_IsRetired()
    {
        var wording = ContractLoader.LoadJson("shared-rules.json")["referenceCourses"]!["wording"]!.AsObject();
        Assert.False(wording.ContainsKey("copyAlreadyBeingMade"), "the contract still names copyAlreadyBeingMade");
        Assert.False(ReferenceCourse.Wording.ContainsKey("copyAlreadyBeingMade"), "Windows still says copyAlreadyBeingMade");
    }
}
