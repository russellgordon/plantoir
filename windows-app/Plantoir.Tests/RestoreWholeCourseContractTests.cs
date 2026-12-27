using Plantoir.Core.Scripting;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.SharedMedia;

namespace Plantoir.Tests;

/// <summary>
/// <c>course-management.json → backups.restoreWholeCourse</c> (#873, the
/// mac's #909 and its <c>RestoreWholeCourseContractTests.runFaultCase</c>):
/// every <c>faultCases</c> row replayed on scratch folders through the staged
/// engine, its fixture the contract's <c>faultFixture</c>. A row a later piece
/// owns is held by name in <see cref="NamedGapLedger.RestoreWholeCourseFaultCases"/>
/// and must still stop at the fault or key this replay does not know yet.
/// </summary>
[Collection(SharedActivityState.Name)]
public class RestoreWholeCourseContractTests : IDisposable
{
    private const string Code = "ICS3U";

    /// <summary>The fault keys this replay lays; any other stops the case at "a fault this replay does not lay".</summary>
    private static readonly HashSet<string> FaultsLaid = new(StringComparer.Ordinal)
    {
        "failForward", "failBack", "intruder", "noCourse", "backupSettingsUnreadable",
        "readOnlyCourseFolder", "lockedAtTop", "readOnlyAtTop", "lockedInside", "heldByAnotherRestore", "deeperLeftOut",
        "refusedBeforeTheSwap", "smallBackupNoPicturesFound",
    };

    /// <summary>The case keys this replay checks; any other stops the case at "a key this replay does not check".</summary>
    private static readonly HashSet<string> KeysChecked = new(StringComparer.Ordinal)
    {
        "name", "fault", "expectMoves", "settingsInTheCourse", "course", "kept", "staging", "says", "trail", "lockedName", "keptIn",
    };

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"plantoir-restore-whole-{Guid.NewGuid():N}");

    public RestoreWholeCourseContractTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        Denies.RemoveEvery(_root);
        try { CourseRestorer.DeleteTree(_root); } catch { }
    }

    private static JsonObject Whole =>
        ContractLoader.LoadJson("course-management.json")["backups"]!["restoreWholeCourse"]!.AsObject();

    private static JsonObject Wording => Whole["wording"]!.AsObject();

    public static IEnumerable<object[]> Cases()
    {
        foreach (var faultCase in Whole["faultCases"]!.AsArray())
            yield return new object[] { faultCase!["name"]!.GetValue<string>() };
    }

    // #912 n1aw (round 8 Q11): differentCourseCases, replayed by name through the one rule.
    public static IEnumerable<object[]> DifferentCourseCases()
    {
        foreach (var row in Whole["differentCourseCases"]!.AsArray())
            yield return new object[] { row!["name"]!.GetValue<string>() };
    }

    [Fact]
    public void TheContractHoldsTheDifferentCourseCases() =>
        Assert.True(DifferentCourseCases().Count() >= 8, "differentCourseCases has shrunk");

    [Theory]
    [MemberData(nameof(DifferentCourseCases))]
    public void EveryDifferentCourseCase(string name)
    {
        JsonObject row = Whole["differentCourseCases"]!.AsArray().Single(found => found!["name"]!.GetValue<string>() == name)!.AsObject();
        string expected = row["expectedCode"]!.GetValue<string>();
        string folderName = row["folderName"]!.GetValue<string>();
        string? settingsCode = row["settingsCode"]?.GetValue<string>();
        bool refused = row["refused"]!.GetValue<bool>();
        Assert.Equal(refused, CourseRestorer.HoldsADifferentCourse(folderName, settingsCode, expected));
    }

    [Fact]
    public void TheContractHoldsTheFaultCases()
    {
        // 19 when 873-1a was written; a count that falls is a contract change to read.
        Assert.True(Whole["faultCases"]!.AsArray().Count >= 19);
        Assert.Equal(Whole["faultCases"]!.AsArray().Count, Cases().Count());
    }

    [Fact]
    public void EveryHeldFaultCaseIsStillInTheContract() =>
        NamedGapLedger.StillNamed(NamedGapLedger.RestoreWholeCourseFaultCases, Cases().Select(row => (string)row[0]));

    [Theory]
    [MemberData(nameof(Cases))]
    public void EveryFaultCase(string name)
    {
        if (NamedGapLedger.Holding(NamedGapLedger.RestoreWholeCourseFaultCases, name) is { } held)
        {
            NamedGapLedger.HeldCaseStillStopsAtItsGap(held, () => RunFaultCase(name),
                "a fault this replay does not lay", "this replay does not check");
            return;
        }
        RunFaultCase(name);
    }

    // ---- The settle rule (873-4a): recoveryCases and recoveryWaits

    /// <summary>The <c>facts</c> keys the rule reads; any other key fails its row, never skipped.</summary>
    private static readonly HashSet<string> FactKeys = new(StringComparer.Ordinal)
    {
        "hasRecord", "phase", "ownerIsAlive", "claimedByALiveSettler", "writtenHere", "ageSeconds",
        "holdsOnlyAnUnpack", "anOriginalIsAtNeitherEnd",
    };

    public static IEnumerable<object[]> RecoveryCaseNames()
    {
        foreach (var recoveryCase in Whole["recoveryCases"]!.AsArray())
            yield return new object[] { recoveryCase!["name"]!.GetValue<string>() };
    }

    [Fact]
    public void TheContractHoldsTheRecoveryCases() =>
        // 13 when 873-4a was written; a count that falls is a contract change to read.
        Assert.True(Whole["recoveryCases"]!.AsArray().Count >= 13);

    [Theory]
    [MemberData(nameof(RecoveryCaseNames))]
    public void EveryRecoveryCase(string name)
    {
        var recoveryCase = Whole["recoveryCases"]!.AsArray()
            .Single(row => row!["name"]!.GetValue<string>() == name)!.AsObject();
        var facts = recoveryCase["facts"]!.AsObject();
        foreach (var (key, _) in facts)
            Assert.True(FactKeys.Contains(key), $"{name}: a fact key this replay does not know: {key}");
        foreach (var key in FactKeys)
            Assert.True(facts.ContainsKey(key), $"{name}: the fact {key} is missing");

        var phaseNode = facts["phase"];
        var phase = phaseNode?.GetValue<string>();
        if (phase is not null)
            Assert.Contains(phase, new[] { RestoreRecord.Unpacking, RestoreRecord.Swapping, RestoreRecord.Done, RestoreRecord.Stopped });

        var decided = RestoreSettleRule.Decide(new RestoreSettleRule.Facts
        {
            HasRecord = facts["hasRecord"]!.GetValue<bool>(),
            Phase = phase,
            OwnerIsAlive = facts["ownerIsAlive"]!.GetValue<bool>(),
            ClaimedByALiveSettler = facts["claimedByALiveSettler"]!.GetValue<bool>(),
            WrittenHere = facts["writtenHere"]!.GetValue<bool>(),
            AgeSeconds = facts["ageSeconds"]!.GetValue<double>(),
            HoldsOnlyAnUnpack = facts["holdsOnlyAnUnpack"]!.GetValue<bool>(),
            AnOriginalIsAtNeitherEnd = facts["anOriginalIsAtNeitherEnd"]!.GetValue<bool>(),
        });

        Assert.Equal(recoveryCase["action"]!.GetValue<string>(), ContractKey(decided.Action.ToString()));
        Assert.Equal(recoveryCase["says"]?.GetValue<string>(),
            decided.Says is { } says ? ContractKey(says.ToString()) : null);

        // A row marked kind section (#899 u7-6a) also needs the record a section restore writes.
        if (recoveryCase["kind"]?.GetValue<string>() == "section")
        {
            if (NamedGapLedger.Holding(NamedGapLedger.RestoreWholeCourseRecoveryCases, name) is { } held)
            {
                NamedGapLedger.HeldCaseStillStopsAtItsGap(held, TheRecordCarriesASection, "a section record key this app does not write");
                return;
            }
            TheRecordCarriesASection();
        }
    }

    [Fact]
    public void EveryHeldRecoveryCaseIsStillInTheContract() =>
        NamedGapLedger.StillNamed(NamedGapLedger.RestoreWholeCourseRecoveryCases, RecoveryCaseNames().Select(row => (string)row[0]));

    /// <summary>
    /// The record a section restore writes names its section and its route
    /// (file-formats.json → restoreRecord.fields.section, route): both keys
    /// must be properties of <see cref="RestoreRecord"/>.
    /// </summary>
    private static void TheRecordCarriesASection()
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in typeof(RestoreRecord).GetProperties())
        {
            var attribute = property.GetCustomAttributes(typeof(System.Text.Json.Serialization.JsonPropertyNameAttribute), false);
            if (attribute.Length == 1)
                keys.Add(((System.Text.Json.Serialization.JsonPropertyNameAttribute)attribute[0]).Name);
        }
        foreach (var key in new[] { "section", "route" })
            Assert.True(keys.Contains(key), $"a section record key this app does not write: {key}");
    }

    [Fact]
    public void TheWaitsAreTheContracts()
    {
        var waits = Whole["recoveryWaits"]!.AsObject();
        Assert.Equal(waits["unrecordedSeconds"]!.GetValue<double>(), RestoreSettleRule.UnrecordedWaitSeconds);
        Assert.Equal(waits["anotherComputersSeconds"]!.GetValue<double>(), RestoreSettleRule.AnotherComputersWaitSeconds);
    }

    /// <summary>A C# member name as the contract spells its key: <c>PutBack</c> is <c>putBack</c>.</summary>
    private static string ContractKey(string memberName) =>
        char.ToLowerInvariant(memberName[0]) + memberName[1..];

    // ---- The wording and the names

    [Fact]
    public void LeftAsItWasIsTheContractsSentence()
    {
        string template = Wording["leftAsItWas"]!.GetValue<string>();
        string expected = template.Replace("{CODE}", "MPM2D").Replace("{REASON}", "the disk is not responding.");
        Assert.Equal(expected, RestoreWholeCourseWording.LeftAsItWas("MPM2D", "the disk is not responding."));
    }

    /// <summary>The keys 873-1b says, each filled from its template and from the app.</summary>
    public static IEnumerable<object[]> SaidKeys() =>
        new[] { "stoppedPartWay", "stoppedPartWayNothingToOpen", "notInTheSidebar", "restoreAgainToPutItRight", "newcomersKept" }
            .Select(key => new object[] { key });

    [Theory]
    [MemberData(nameof(SaidKeys))]
    public void EachSentenceOfTheWayBackIsTheContracts(string key)
    {
        string kept = "courses\\_backups\\ICS3U\\ICS3U before a restore 2026-12-07_101500";
        string expected = Wording[key]!.GetValue<string>().Replace("{CODE}", Code).Replace("{KEPT}", kept);
        string said = key switch
        {
            "stoppedPartWay" => RestoreWholeCourseWording.StoppedPartWay(Code, kept),
            "stoppedPartWayNothingToOpen" => RestoreWholeCourseWording.StoppedPartWayNothingToOpen(Code),
            "notInTheSidebar" => RestoreWholeCourseWording.NotInTheSidebar(Code),
            "restoreAgainToPutItRight" => RestoreWholeCourseWording.RestoreAgainToPutItRight(Code),
            "newcomersKept" => RestoreWholeCourseWording.NewcomersKept(Code, kept),
            _ => throw new InvalidOperationException(key),
        };
        Assert.Equal(expected, said);
    }

    // ---- The alert a restore that worked shows when it kept files (873-9a, the mac's restoredTitle and sentenceForWhatWasKept)

    /// <summary>The page of a section inside an archived course (ruling 269.1).</summary>
    [Fact]
    public void RestoreTheCourseForThisSectionIsTheContracts() =>
        Assert.Equal(Wording["restoreTheCourseForThisSection"]!.GetValue<string>().Replace("{CODE}", Code), RestoreWholeCourseWording.RestoreTheCourseForThisSection(Code));

    [Fact]
    public void RestoredTitleIsTheContracts() =>
        Assert.Equal(Wording["restoredTitle"]!.GetValue<string>().Replace("{CODE}", Code), RestoreWholeCourseWording.RestoredTitle(Code));

    /// <summary>
    /// #912 W9 (the mac's <c>testBackupCouldNotBeOpenedIsRussellsWords</c>): the title and message a
    /// restore refused because the backup will not unpack says, Russell's words of ruling 9
    /// (2026-12-07), by key and letter for letter.
    /// </summary>
    [Fact]
    public void BackupCouldNotBeOpenedIsRussellsWords()
    {
        Assert.Equal(Wording["backupCouldNotBeOpenedTitle"]!.GetValue<string>(), RestoreWholeCourseWording.BackupCouldNotBeOpenedTitle);
        Assert.Equal(Wording["backupCouldNotBeOpened"]!.GetValue<string>(), RestoreWholeCourseWording.BackupCouldNotBeOpened);
        Assert.Equal("This backup could not be opened.", RestoreWholeCourseWording.BackupCouldNotBeOpenedTitle);
        Assert.Equal(
            "Your course has not been changed. The backup file is damaged or incomplete, which can happen when a sync "
            + "service such as iCloud Drive or OneDrive has not finished downloading it. Wait a few minutes and try "
            + "again, or choose another backup.",
            RestoreWholeCourseWording.BackupCouldNotBeOpened);
    }

    /// <summary>
    /// #912 night 1w (the mac's <c>testThreeUnreadableBackupsAreRussellsWords</c>): the three
    /// messages under "This backup could not be opened.", by key and byte for byte, {CODE} the
    /// course being restored (Russell's pm round 2, 2a to 2c, 2026-12-12).
    /// </summary>
    [Fact]
    public void ThreeUnreadableBackupsAreRussellsWords()
    {
        Assert.Equal(Wording["backupHoldsNoCopy"]!.GetValue<string>().Replace("{CODE}", Code), RestoreWholeCourseWording.BackupHoldsNoCopy(Code));
        Assert.Equal(Wording["backupSettingsUnreadable"]!.GetValue<string>().Replace("{CODE}", Code), RestoreWholeCourseWording.BackupSettingsUnreadable(Code));
        Assert.Equal(Wording["backupPictureListUnreadable"]!.GetValue<string>().Replace("{CODE}", Code), RestoreWholeCourseWording.BackupPictureListUnreadable(Code));
    }

    private const string KeptWhole = "courses\\_backups\\ICS3U\\ICS3U before restoring again 2026-12-07_101500";
    private const string KeptSome = "courses\\_backups\\ICS3U\\ICS3U not in the archive 2026-12-07_101500";

    private static string Kept(string key, string keptAt) =>
        Wording[key]!.GetValue<string>().Replace("{CODE}", Code).Replace("{KEPT}", keptAt);

    [Fact]
    public void ARestoreThatKeptNothingSaysNothing() =>
        Assert.Null(RestoreWholeCourseWording.WhatWasKept(new RestoreSwap.Restored(3, false, null, null), Code));

    [Fact]
    public void WhatWasInTheFolderAloneIsItsOneSentence() =>
        Assert.Equal(Kept("keptWhatWasInTheFolder", KeptWhole),
            RestoreWholeCourseWording.WhatWasKept(new RestoreSwap.Restored(3, false, KeptWhole, null), Code));

    [Fact]
    public void WhatTheArchiveMayNotHoldAloneIsItsOneSentence() =>
        Assert.Equal(Kept("keptWhatTheArchiveMayNotHold", KeptSome),
            RestoreWholeCourseWording.WhatWasKept(new RestoreSwap.Restored(3, false, null, KeptSome), Code));

    /// <summary>Both, in the contract's order, each after a blank line (<c>joins</c>; the mac joins with "\n\n").</summary>
    [Fact]
    public void BothAreSaidInTheContractsOrderWithOneBlankLineBetween() =>
        Assert.Equal(Kept("keptWhatWasInTheFolder", KeptWhole) + "\n\n" + Kept("keptWhatTheArchiveMayNotHold", KeptSome),
            RestoreWholeCourseWording.WhatWasKept(new RestoreSwap.Restored(3, false, KeptWhole, KeptSome), Code));

    // ---- The pictures a restore could not find (#912 night 3w, the mac's #785 pm-3): rows of one dialog, never a sentence

    private const string DiagramPath = "Media/diagram.png";
    private const string GraphPath = "Media/unit 2/graph.png";

    /// <summary>The dialog's four words are Russell's, letter for letter from the contract (rounds 5 and 6 of 2026-12-12).</summary>
    [Fact]
    public void TheMissingPicturesDialogsWordsAreTheContracts()
    {
        Assert.Equal(Wording["picturesMissingTitle"]!.GetValue<string>(), RestoreWholeCourseWording.PicturesMissingTitle);
        Assert.Equal(Wording["picturesMissing"]!.GetValue<string>(), RestoreWholeCourseWording.PicturesMissing);
        Assert.Equal(Wording["picturesMissingColumn"]!.GetValue<string>(), RestoreWholeCourseWording.PicturesMissingColumn);
        Assert.Equal(Wording["copyListButton"]!.GetValue<string>(), RestoreWholeCourseWording.CopyListButton);
    }

    /// <summary>The two retired sentences that named a picture are gone from the contract and from the C# (pm-3 retired them).</summary>
    [Fact]
    public void TheSentencesThatNamedAPictureAreRetired()
    {
        Assert.Null(Wording["picturesNotPutBack"]);
        Assert.Null(Wording["onePictureNotPutBack"]);
        Assert.Null(typeof(RestoreWholeCourseWording).GetMethod("PicturesNotPutBack"));
        Assert.Null(typeof(RestoreWholeCourseWording).GetMethod("OnePictureNotPutBack"));
    }

    /// <summary>What was kept never names a picture: the kept sentences alone, in the contract's order, even when pictures are missing.</summary>
    [Fact]
    public void WhatWasKeptNamesNoPicture()
    {
        var both = new RestoreSwap.Restored(3, false, KeptWhole, KeptSome) { PicturesNotPutBack = [DiagramPath, GraphPath] };
        Assert.Equal(Kept("keptWhatWasInTheFolder", KeptWhole) + "\n\n" + Kept("keptWhatTheArchiveMayNotHold", KeptSome),
            RestoreWholeCourseWording.WhatWasKept(both, Code));
        var onePicture = new RestoreSwap.Restored(3, false, null, null) { PicturesNotPutBack = [GraphPath] };
        Assert.Null(RestoreWholeCourseWording.WhatWasKept(onePicture, Code));
    }

    /// <summary>A guard, green on the base: every picture put back and nothing kept says nothing (the mac's <c>testAllPicturesPutBackSaysNothingAboutPictures</c>).</summary>
    [Fact]
    public void AllPicturesPutBackSaysNothingAboutPictures() =>
        Assert.Null(RestoreWholeCourseWording.WhatWasKept(new RestoreSwap.Restored(3, false, null, null) { PicturesNotPutBack = [] }, Code));

    private const string UnpackerRow = "the unpacker's own words, which name the backup's file, are not shown";

    [Fact]
    public void ReasonWhenTheUnpackerFailsIsTheContracts() =>
        Assert.Equal(ReasonCases.First(node => node!["name"]!.GetValue<string>() == UnpackerRow)!["reason"]!.GetValue<string>(),
            RestoreSwap.ReasonWhenTheUnpackerFails);

    // ---- The whole-course question's last paragraph (873-9b, the mac's wholeCourseRestoreConfirmation(for:))

    // ---- Files a cut-short restore set aside, in Russell's approved words (#873 R2w, ruling 2 and its two answers)

    [Fact]
    public void SetAsideFilesKeptIsTheContracts() =>
        Assert.Equal(Wording["setAsideFilesKept"]!.GetValue<string>().Replace("{CODE}", Code), RestoreWholeCourseWording.SetAsideFilesKept(Code));

    [Fact]
    public void SetAsideFilesKeptCourseUnknownIsTheContracts() =>
        Assert.Equal(Wording["setAsideFilesKeptCourseUnknown"]!.GetValue<string>(), RestoreWholeCourseWording.SetAsideFilesKeptCourseUnknown);

    [Fact]
    public void SetAsideFilesKeptBeforeARestoreIsTheContracts() =>
        Assert.Equal(Wording["setAsideFilesKeptBeforeARestore"]!.GetValue<string>().Replace("{CODE}", Code),
            RestoreWholeCourseWording.SetAsideFilesKeptBeforeARestore(Code));

    [Fact]
    public void DidNotFinishTitleIsTheContracts() =>
        Assert.Equal(Wording["didNotFinishTitle"]!.GetValue<string>(), UnfinishedRestoreAlert.Title);

    /// <summary>#873 R3w: the button's words, the contract's, which are the working-folder path bar's reveal on Windows.</summary>
    /// <summary>#873 R10w: Check Again's words, the contract's (the mac's testCheckAgainButtonIsTheContractsWords).</summary>
    [Fact]
    public void CheckAgainButtonIsTheContracts()
    {
        Assert.Equal(Wording["checkAgainButton"]!.GetValue<string>(), RestoreWholeCourseWording.CheckAgainButton);
        Assert.Equal("Check Again", RestoreWholeCourseWording.CheckAgainButton);
    }

    [Fact]
    public void ShowSetAsideFolderButtonOnWindowsIsTheContracts()
    {
        Assert.Equal(Wording["showSetAsideFolderButtonOnWindows"]!.GetValue<string>(), RestoreWholeCourseWording.ShowSetAsideFolderButtonOnWindows);
        Assert.Equal("Show in File Explorer", RestoreWholeCourseWording.ShowSetAsideFolderButtonOnWindows);
    }

    [Fact]
    public void DidNotFinishCauseIsTheContracts() =>
        Assert.Equal(Wording["didNotFinishCause"]!.GetValue<string>(), RestoreWholeCourseWording.DidNotFinishCause);

    [Fact]
    public void ConfirmMessageIsTheContracts() =>
        Assert.Equal(Wording["confirmMessage"]!.GetValue<string>().Replace("{CODE}", Code), RestoreWholeCourseWording.ConfirmMessage(Code));

    /// <summary>The three ways a course can be as the question is asked: listed, a folder that is not listed, no folder.</summary>
    public static IEnumerable<object[]> CourseAsItIs() =>
        new[] { "listed", "folderNotListed", "noFolder" }.Select(way => new object[] { way });

    private static (Fixture Fixture, Course? Current) CourseThatIs(string root, string way)
    {
        var fixture = new Fixture(root, noCourse: way == "noFolder", backupSettingsUnreadable: false);
        string folder = Path.Combine(fixture.Courses, Code);
        Course? current = way == "listed"
            ? new Course(Code, folder, CourseConfiguration.Load(Path.Combine(folder, "course_config.json")))
            : null;
        return (fixture, current);
    }

    /// <summary>
    /// The question's fact about the course as it is now is the contract's row whose <c>when</c> is what
    /// truly happens: <c>listed</c>, <c>folderNotListed</c>, or <c>noFolder</c>, which says what it comes back as (#1163).
    /// </summary>
    [Theory]
    [MemberData(nameof(CourseAsItIs))]
    public void TheFactAboutTheCourseNowIsPickedByWhatHappensToTheCourse(string way)
    {
        var (fixture, current) = CourseThatIs(_root, way);
        var whatHappens = CourseRestorer.WhatHappensToTheCourseNow(current, fixture.Courses, Code);
        var row = Whole["questionRows"]!.AsArray().SingleOrDefault(fact => fact!["when"]?.GetValue<string>() == way);
        Assert.NotNull(row);
        string label = row["label"]!.GetValue<string>().Replace("{CODE}", Code);
        var said = RestoreWholeCourseWording.ConfirmRows(Code, new BackupMaker.Teacher(), ClassNoun.Class, "then", whatHappens)
            .SingleOrDefault(fact => fact.Label == label);
        Assert.Equal(row["value"]!.GetValue<string>().Replace("{CODE}", Code), said?.Value);
    }

    /// <summary>The question and the restore decide "archived first" alike: the restore archives exactly when the pick says so.</summary>
    [Theory]
    [MemberData(nameof(CourseAsItIs))]
    public void TheRestoreArchivesExactlyWhenTheQuestionSaysItWill(string way)
    {
        var (fixture, current) = CourseThatIs(_root, way);
        var whatHappens = CourseRestorer.WhatHappensToTheCourseNow(current, fixture.Courses, Code);
        string workingFolder = Path.GetDirectoryName(fixture.Courses)!;
        int archivedBefore = Workspace.FindArchivedItems(workingFolder).Count;

        // The trail line the restore writes goes to the test's own folder.
        ActivityTrail.SetCustomLogPathForTesting(Path.Combine(fixture.Place, "activity.txt"));
        try { CourseRestorer.RestoreWholeCourse(new BackupItem(Code, DateTime.Now, fixture.Zip), current, fixture.Courses).GetAwaiter().GetResult(); }
        finally { ActivityTrail.SetCustomLogPathForTesting(null); }

        bool archived = Workspace.FindArchivedItems(workingFolder).Count > archivedBefore;
        Assert.Equal(whatHappens == CourseRestorer.WhatHappensToTheCourse.ArchivedFirst, archived);
        Assert.Equal(way == "listed", archived);
    }

    /// <summary>The keys 873-2 says, each filled from its template (and unlockIt from the Windows placeholder) and from the app.</summary>
    public static IEnumerable<object[]> LockKeys() =>
        new[] { "leftAsItWasLocked", "leftAsItWasFolderLocked", "leftAsItWasInUse", "unlockIt" }
            .Select(key => new object[] { key });

    /// <summary><c>placeholders.unlockInTheFileManager.windows</c>, read by key.</summary>
    private static string UnlockInTheFileManager =>
        Whole["placeholders"]!["unlockInTheFileManager"]!["windows"]!.GetValue<string>();

    private static string Filled(string key, string name) =>
        Wording[key]!.GetValue<string>().Replace("{CODE}", Code).Replace("{NAME}", name)
            .Replace("{unlockInTheFileManager}", UnlockInTheFileManager);

    /// <summary>What the replay's refusal before the swap says: a refusal's own sentence, by key.</summary>
    private static string TheReplaysRefusal => RestoreWholeCourseWording.AnotherRestoreUnderWay(Code);

    /// <summary>The sheet for an earlier restore's leftovers that could not be tidied up (#1163): title, two paragraphs, Done.</summary>
    [Fact]
    public void TheEarlierRestoresSheetIsTheContracts()
    {
        Assert.Equal(Filled("earlierRestoreNotTidiedTitle", ""), RestoreWholeCourseWording.EarlierRestoreNotTidiedTitle(Code));
        Assert.Equal(Filled("earlierRestoreNotTidied", ""), RestoreWholeCourseWording.EarlierRestoreNotTidied(Code));
        Assert.Equal(Wording["doneButton"]!.GetValue<string>(), RestoreWholeCourseWording.DoneButton);
        var said = RestoreWholeCourseWording.AlertForARefusedRestore(Code, new CourseRestorer.EarlierRestoreNotTidiedException(Code));
        Assert.Equal(Filled("earlierRestoreNotTidiedTitle", ""), said.Title);
        Assert.Equal(Filled("earlierRestoreNotTidied", ""), said.Message);
    }

    /// <summary>A restore from Archived stopped by a folder with the course's name (#1162, ruling 217 number 3): title and message.</summary>
    [Fact]
    public void AFolderInTheWayIsSaidInTheContractsWords()
    {
        Assert.Equal(Filled("folderInTheWayTitle", ""), RestoreWholeCourseWording.FolderInTheWayTitle(Code));
        Assert.Equal(Filled("folderInTheWay", ""), RestoreWholeCourseWording.FolderInTheWay(Code));
    }

    // ---- The space check (spaceCases, 873-6b)

    /// <summary>The <c>spaceCases</c> keys the arithmetic reads; any other key fails its row (lesson 5).</summary>
    private static readonly HashSet<string> SpaceKeys = new(StringComparer.Ordinal)
    {
        "name", "courseBytes", "unpackedBytes", "free", "shortfall",
    };

    private static JsonArray SpaceCases => Whole["spaceCases"]!.AsArray();

    public static IEnumerable<object[]> SpaceCaseNames()
    {
        foreach (var row in SpaceCases)
            yield return new object[] { row!["name"]!.GetValue<string>() };
    }

    [Fact]
    public void TheContractHoldsTheSpaceCases() =>
        // 4 when 873-6b was written; a count that falls is a contract change to read.
        Assert.True(SpaceCases.Count >= 4, "spaceCases has shrunk");

    /// <summary>Every <c>spaceCases</c> row by name through the one arithmetic (the mac's <c>shortfall</c>).</summary>
    [Theory]
    [MemberData(nameof(SpaceCaseNames))]
    public void EverySpaceCase(string name)
    {
        JsonObject row = SpaceCases.First(node => node!["name"]!.GetValue<string>() == name)!.AsObject();
        foreach (var pair in row)
            Assert.True(SpaceKeys.Contains(pair.Key), $"{name}: a key this replay does not check: {pair.Key}");
        long? courseBytes = row["courseBytes"]?.GetValue<long>();
        long unpackedBytes = row["unpackedBytes"]!.GetValue<long>();
        long free = row["free"]!.GetValue<long>();
        long? expected = row["shortfall"]?.GetValue<long>();
        Assert.Equal(expected, CourseRestorer.Shortfall(courseBytes, unpackedBytes, free));
    }

    /// <summary><c>notEnoughSpace</c>, filled from its template and from the app; <c>{SIZE}</c> written as Explorer writes a size.</summary>
    [Fact]
    public void NotEnoughSpaceIsTheContracts()
    {
        string expected = Wording["notEnoughSpace"]!.GetValue<string>()
            .Replace("{CODE}", Code).Replace("{SIZE}", ReferenceImport.Size(50_000_000));
        Assert.Equal(expected, RestoreWholeCourseWording.NotEnoughSpace(Code, 50_000_000));
    }

    /// <summary>
    /// <c>courseBytes</c>: the fault fixture's course with a <c>.git</c> at the
    /// top, a <c>node_modules</c> and a <c>.DS_Store</c> below it, a
    /// <c>.merged_output</c>, and a link to a folder outside, counts only the
    /// files an archive would hold.
    /// </summary>
    [Fact]
    public void WhatAnArchiveWouldHoldCountsOnlyItsOwnFiles()
    {
        var fixture = new Fixture(_root, noCourse: false, backupSettingsUnreadable: false);
        string course = Path.Combine(fixture.Courses, Code);
        long expected = 0;
        foreach (var pair in fixture.CourseFiles())
            if (!pair.Key.StartsWith(".git/", StringComparison.Ordinal))
                expected += new FileInfo(Path.Combine(course, pair.Key.Replace('/', Path.DirectorySeparatorChar))).Length;
        Fixture.Write(Path.Combine(course, "Concepts", "node_modules", "left", "out.js"), new string('n', 5000));
        Fixture.Write(Path.Combine(course, "Concepts", "Unit 1", ".DS_Store"), new string('d', 700));
        Fixture.Write(Path.Combine(course, ".merged_output", "index.html"), new string('m', 9000));
        string outside = Path.Combine(fixture.Place, "outside");
        Fixture.Write(Path.Combine(outside, "big.bin"), new string('o', 20000));
        ReferenceFixtures.Junction(Path.Combine(course, "section1", "linked"), outside);

        Assert.Equal(expected, CourseArchiver.SizeOfWhatAnArchiveHolds(course));
    }

    /// <summary>
    /// A folder of the course that cannot be read while the count runs (873-5f,
    /// review 2c's LOW 1) is left out of the count, as the mac's walker skips
    /// it, and the count goes on: no raw error leaves the restore. Made
    /// unlistable for this account with a deny entry, removed afterwards.
    /// </summary>
    [Fact]
    public void AFolderThatCannotBeReadIsLeftOutOfTheCount()
    {
        if (!OperatingSystem.IsWindows()) return;
        var fixture = new Fixture(_root, noCourse: false, backupSettingsUnreadable: false);
        string course = Path.Combine(fixture.Courses, Code);
        long expected = CourseArchiver.SizeOfWhatAnArchiveHolds(course);
        string unreadable = Path.Combine(course, "Concepts", "Unreadable");
        Fixture.Write(Path.Combine(unreadable, "hidden.md"), new string('h', 3000));
        var me = System.Security.Principal.WindowsIdentity.GetCurrent().User!;
        var deny = new System.Security.AccessControl.FileSystemAccessRule(me,
            System.Security.AccessControl.FileSystemRights.ListDirectory,
            System.Security.AccessControl.AccessControlType.Deny);
        var info = new DirectoryInfo(unreadable);
        var acl = System.IO.FileSystemAclExtensions.GetAccessControl(info);
        acl.AddAccessRule(deny);
        System.IO.FileSystemAclExtensions.SetAccessControl(info, acl);
        try
        {
            Assert.Equal(expected, CourseArchiver.SizeOfWhatAnArchiveHolds(course));
        }
        finally
        {
            acl.RemoveAccessRule(deny);
            System.IO.FileSystemAclExtensions.SetAccessControl(info, acl);
        }
    }

    /// <summary><c>unpackedBytes</c>: the fixture's backup's total is the sum of its entries' uncompressed lengths, read by 3b2's listing.</summary>
    [Fact]
    public void TheUnpackedTotalIsTheSumOfTheEntriesLengths()
    {
        var fixture = new Fixture(_root, noCourse: false, backupSettingsUnreadable: false);
        long expected = 0;
        using (var archive = System.IO.Compression.ZipFile.OpenRead(fixture.Zip))
            foreach (var entry in archive.Entries)
                expected += entry.Length;
        Assert.True(expected > 0);

        Assert.Equal(expected, RestoreSwap.ArchiveListing.Read(fixture.Zip)!.UncompressedBytes);
    }

    /// <summary><c>anotherRestoreUnderWay</c>, filled from its template and from the app (873-3).</summary>
    [Fact]
    public void AnotherRestoreUnderWayIsTheContracts() =>
        Assert.Equal(Filled("anotherRestoreUnderWay", ""), RestoreWholeCourseWording.AnotherRestoreUnderWay(Code));

    [Theory]
    [MemberData(nameof(LockKeys))]
    public void EachSentenceOfALockIsTheContracts(string key)
    {
        string said = key switch
        {
            "leftAsItWasLocked" => RestoreWholeCourseWording.LeftAsItWasLocked(Code, "index.md"),
            "leftAsItWasFolderLocked" => RestoreWholeCourseWording.LeftAsItWasFolderLocked(Code),
            "leftAsItWasInUse" => RestoreWholeCourseWording.LeftAsItWasInUse(Code, "index.md"),
            "unlockIt" => RestoreWholeCourseWording.UnlockIt,
            _ => throw new InvalidOperationException(key),
        };
        Assert.Equal(Filled(key, "index.md"), said);
    }

    [Fact]
    public void TheKeptFoldersAreNamedAsTheContractNamesThem()
    {
        var names = Whole["keptFolders"]!["names"]!;
        Assert.Equal(names["stoppedPartWay"]!.GetValue<string>().Replace("<CODE>", Code), RestoreSwap.StoppedRestoreName(Code));
        Assert.Equal(names["newcomers"]!.GetValue<string>().Replace("<CODE>", Code), RestoreSwap.NewcomersKeptName(Code));
        Assert.Equal(KeptWhatWasReplacedName, RestoreSwap.KeptBeforeRestoringAgainName(Code));
        Assert.Equal(names["notInTheArchive"]!.GetValue<string>().Replace("<CODE>", Code), RestoreSwap.NotInTheArchiveName(Code));
    }

    /// <summary>
    /// <c>keptFolders.leftOutNamesKeptAtAnyDepth</c> and
    /// <c>leftOutNamesMadeAgain</c> are the engine's, and together they are
    /// exactly the names an archive leaves out (<see cref="CourseArchiver.ExcludedFromArchives"/>,
    /// the mac's replay 439 and 466), so a name added to one side alone goes red.
    /// </summary>
    [Fact]
    public void TheNamesLeftOutAreTheContractsAndTheArchivesNames()
    {
        var kept = Whole["keptFolders"]!;
        var keptAtAnyDepth = kept["leftOutNamesKeptAtAnyDepth"]!.AsArray().Select(name => name!.GetValue<string>()).ToList();
        var madeAgain = kept["leftOutNamesMadeAgain"]!.AsArray().Select(name => name!.GetValue<string>()).ToList();
        Assert.Equal(keptAtAnyDepth, RestoreSwap.LeftOutNamesKeptAtAnyDepth);
        Assert.Equal(madeAgain, RestoreSwap.LeftOutNamesMadeAgain);
        var both = keptAtAnyDepth.Concat(madeAgain).ToHashSet(StringComparer.Ordinal);
        Assert.True(both.SetEquals(CourseArchiver.ExcludedFromArchives) && both.Count == CourseArchiver.ExcludedFromArchives.Count,
            "ExcludedFromArchives: " + string.Join(", ", CourseArchiver.ExcludedFromArchives));
    }

    [Fact]
    public void EveryOtherWordingKeyIsHeldByName()
    {
        var said = SaidKeys().Concat(LockKeys()).Select(row => (string)row[0]).ToHashSet(StringComparer.Ordinal);
        said.Add("anotherRestoreUnderWay");
        said.UnionWith(["earlierRestoreNotTidiedTitle", "earlierRestoreNotTidied", "doneButton"]);
        said.UnionWith(["folderInTheWayTitle", "folderInTheWay"]);   // AFolderInTheWayIsSaidInTheContractsWords
        // An archived section whose course is not in the sidebar (#1162, RestoreFromArchivedOverACourseTests.EveryCaseOfWhatRestoreInArchivedDoesWithASection).
        said.Add("sectionNeedsItsCourse");
        // The page of a section inside an archived course (ruling 269.1, RestoreTheCourseForThisSectionIsTheContracts).
        said.Add("restoreTheCourseForThisSection");
        said.Add("notEnoughSpace");
        said.Add("ranOutOfSpace");
        // Said by the settle at the next reading since 873-4b, 873-4c and 873-5 (RestoreSettleTests.TheSentencesAreTheContracts).
        said.UnionWith(["didNotFinish", "didNotFinishFromArchived", "setAsideFilesKept", "keptWhatWasInTheFolder", "keptWhatTheArchiveMayNotHold", "unfinishedOnAnotherComputer"]);
        // The two forms of setAsideFilesKept Russell's answers added (#873 R2w, SetAsideFilesKeptCourseUnknownIsTheContracts, SetAsideFilesKeptBeforeARestoreIsTheContracts).
        said.UnionWith(["setAsideFilesKeptCourseUnknown", "setAsideFilesKeptBeforeARestore"]);
        // The title of the alert a restore that worked shows when it kept files (873-9a, RestoredTitleIsTheContracts).
        said.Add("restoredTitle");
        // The dialog of a restore that could not find some pictures (#912 night 3w, TheMissingPicturesDialogsWordsAreTheContracts).
        said.UnionWith(["picturesMissingTitle", "picturesMissing", "picturesMissingColumn", "copyListButton"]);
        // A backup that will not unpack, at Restore… and Restore Section N (#912 W9, BackupCouldNotBeOpenedIsRussellsWords).
        said.UnionWith(["backupCouldNotBeOpenedTitle", "backupCouldNotBeOpened"]);
        // Three backups that cannot be opened, each saying why (#912 night 1w, ThreeUnreadableBackupsAreRussellsWords).
        said.UnionWith(["backupHoldsNoCopy", "backupSettingsUnreadable", "backupPictureListUnreadable"]);
        // The likely cause, once at the end of the next reading's alert (#873 R1w, DidNotFinishCauseIsTheContracts).
        said.Add("didNotFinishCause");
        // The title of the alert at the next reading (#873-9c, DidNotFinishTitleIsTheContracts).
        said.Add("didNotFinishTitle");
        // The set-aside alert's button (#873 R3w, ShowSetAsideFolderButtonOnWindowsIsTheContracts); showSetAsideFolderButton is the Mac's words for the same button.
        said.UnionWith(["showSetAsideFolderButtonOnWindows", "showSetAsideFolderButton"]);
        // The held-file alert (#873 R5w, Russell's rulings 5 and 9; SafetyCopyHeldFileTests).
        said.UnionWith(["notRestoredTitle", "safetyCopyBlockedByAnOpenFile", "tryAgainButton"]);
        // Check Again on another computer's unfinished restore (#873 R10w, ruling 10; CheckAgainButtonIsTheContracts).
        said.Add("checkAgainButton");
        // The whole-course question's one sentence (#1002 f, ConfirmMessageIsTheContracts).
        said.Add("confirmMessage");
        var keys = new List<string>();
        foreach (var pair in Wording)
        {
            // leftAsItWas and the way back's keys are said (above); joins says how sentences join, and is no sentence.
            if (pair.Key is "leftAsItWas" or "joins" || said.Contains(pair.Key)) continue;
            keys.Add(pair.Key);
            Assert.True(NamedGapLedger.Holding(NamedGapLedger.RestoreWholeCourseWording, pair.Key) is not null,
                $"wording.{pair.Key} is neither said here nor held by name in the ledger");
        }
        NamedGapLedger.StillNamed(NamedGapLedger.RestoreWholeCourseWording, keys);
    }

    [Fact]
    public void KeptInPlaceIsTheContracts()
    {
        var contract = Whole["keptInPlace"]!.AsArray().Select(name => name!.GetValue<string>()).ToHashSet(StringComparer.Ordinal);
        Assert.True(contract.SetEquals(RestoreSwap.KeptInPlace),
            "keptInPlace: " + string.Join(", ", RestoreSwap.KeptInPlace));
    }

    [Fact]
    public void AReasonThatNamesAStagingFolderIsNotShown()
    {
        var row = Whole["reasonCases"]!.AsArray()[1]!;
        string message = row["error"]!["message"]!.GetValue<string>();
        Assert.True(RestoreSwap.MentionsStaging(message));
        Assert.Equal(row["reason"]!.GetValue<string>(), RestoreSwap.ReasonWithoutStagingPaths(new IOException(message)));
    }

    // ---- 873-7a: the reason names no path, and a disk that fills is said as that

    private static JsonArray ReasonCases => Whole["reasonCases"]!.AsArray();

    public static IEnumerable<object[]> ReasonCaseNames()
    {
        foreach (var row in ReasonCases)
            yield return new object[] { row!["name"]!.GetValue<string>() };
    }

    /// <summary>
    /// Every <c>reasonCases</c> row by name through the one reason function:
    /// through its <c>windows</c> form when it has one (the error as Windows
    /// meets it), else its own; an error Windows does not meet fails the row.
    /// A Win32 code is thrown with a message naming a staging folder, so the
    /// code must be asked first.
    /// </summary>
    [Theory]
    [MemberData(nameof(ReasonCaseNames))]
    public void EveryReasonCase(string name)
    {
        if (NamedGapLedger.Holding(NamedGapLedger.RestoreWholeCourseReasonCases, name) is { } held)
        {
            NamedGapLedger.HeldCaseStillStopsAtItsGap(held, () => RunReasonCase(name), "an error Windows does not meet");
            return;
        }
        RunReasonCase(name);
    }

    [Fact]
    public void EveryHeldReasonCaseIsStillInTheContract() =>
        NamedGapLedger.StillNamed(NamedGapLedger.RestoreWholeCourseReasonCases,
            ReasonCases.Select(node => node!["name"]!.GetValue<string>()));

    private static void RunReasonCase(string name)
    {
        JsonObject row = ReasonCases.First(node => node!["name"]!.GetValue<string>() == name)!.AsObject();
        JsonObject asWindowsMeetsIt = row["windows"]?.AsObject() ?? row;
        JsonObject error = asWindowsMeetsIt["error"]!.AsObject();
        if (error["unpacker"] is { } unpackerSaid)
        {
            // The unpacker's own words, thrown from the unpack as ZipFile throws them, through the one function
            // every unpacking door's error comes through (#912 W8b): the row's reason, and none of its words.
            string words = unpackerSaid.GetValue<string>();
            CourseRestorer.RestoreException said = RestoreSwap.WhatAFailedUnpackSays(new InvalidDataException(words), Code);
            Assert.Equal(CourseRestorer.ArchiveUnreadable(asWindowsMeetsIt["reason"]!.GetValue<string>()), said.Message);
            Assert.Equal(words, said.Data[RestoreSwap.UnpackerSaid]);
            return;
        }
        foreach (var pair in error)
            Assert.True(pair.Key is "win32" or "message", $"{name}: an error Windows does not meet: {pair.Key}");
        Exception thrown = error["win32"] is { } code
            ? new IOException(@"C:\Users\t\Teaching\courses\.internal\restoring\1\as-it-was\ICS3U could not be moved",
                unchecked((int)0x80070000) | code.GetValue<int>())
            : new IOException(error["message"]!.GetValue<string>());
        Assert.Equal(asWindowsMeetsIt["reason"]!.GetValue<string>(), RestoreSwap.ReasonWithoutStagingPaths(thrown));
    }

    public static IEnumerable<object[]> DiskFullRows()
    {
        for (int index = 0; index < Whole["diskFullCases"]!.AsArray().Count; index++)
            yield return new object[] { index + 1 };
    }

    /// <summary>Every <c>diskFullCases</c> row through its <c>windows</c> form (a Win32 code), as the error and as an inner one.</summary>
    [Theory]
    [MemberData(nameof(DiskFullRows))]
    public void EveryDiskFullCase(int row)
    {
        JsonObject diskFullCase = Whole["diskFullCases"]![row - 1]!.AsObject();
        Assert.True(diskFullCase["windows"] is not null, $"diskFullCases row {row}: no windows form");
        int code = diskFullCase["windows"]!["win32"]!.GetValue<int>();
        var error = new IOException("the unpack failed", unchecked((int)0x80070000) | code);
        bool expected = diskFullCase["diskFull"]!.GetValue<bool>();
        Assert.Equal(expected, RestoreSwap.SaysTheDiskIsFull(error));
        Assert.Equal(expected, RestoreSwap.SaysTheDiskIsFull(new InvalidOperationException("wrapped", error)));
    }

    /// <summary><c>summaryCases</c> pin the text the mac's unpacker prints; Windows reads the zip's central directory (873-6b).</summary>
    [Fact]
    public void EverySummaryCaseIsTheMacs()
    {
        int row = 0;
        foreach (var summaryCase in Whole["summaryCases"]!.AsArray())
        {
            row++;
            Assert.True(summaryCase!["appliesOn"]?.GetValue<string>() == "mac", $"summaryCases row {row} does not say appliesOn mac");
        }
    }

    [Fact]
    public void RanOutOfSpaceIsTheContracts()
    {
        string expected = Wording["ranOutOfSpace"]!.GetValue<string>().Replace("{CODE}", Code);
        Assert.Equal(expected, RestoreWholeCourseWording.RanOutOfSpace(Code));
    }

    /// <summary>A disk that fills while the backup is unpacked: <c>ranOutOfSpace</c>, the staging gone, the course as it was.</summary>
    [Fact]
    public void ADiskThatFillsWhileUnpackingSaysRanOutOfSpace()
    {
        var fixture = new Fixture(_root, noCourse: false, backupSettingsUnreadable: false);
        string course = Path.Combine(fixture.Courses, Code);
        var before = BytesIn(course);
        var hooks = RestoreSwap.Hooks.Real with
        {
            UnpackedAnEntry = _ => throw new IOException(
                @"C:\Users\t\Teaching\courses\.internal\restoring\1\backup\ICS3U\a.md: There is not enough space on the disk.",
                unchecked((int)0x80070070)),
        };

        var refused = Assert.Throws<CourseRestorer.RestoreException>(
            () => CourseRestorer.RestoreWholeCourseFrom(fixture.Zip, Code, fixture.Courses, hooks));

        Assert.Equal(RestoreWholeCourseWording.RanOutOfSpace(Code), refused.Message);
        AssertNoStagingLeft(fixture.Courses);
        AssertSameBytes(before, BytesIn(course));
    }

    /// <summary>A staging folder that cannot be made (a FILE named .internal in courses\): leftAsItWas, a reason with no path, the course as it was.</summary>
    [Fact]
    public void AStagingFolderThatCannotBeMadeLeavesTheCourseAsItWas()
    {
        var fixture = new Fixture(_root, noCourse: false, backupSettingsUnreadable: false);
        string course = Path.Combine(fixture.Courses, Code);
        string internalFolder = Path.Combine(fixture.Courses, ".internal");
        if (Directory.Exists(internalFolder)) CourseRestorer.DeleteTree(internalFolder);
        File.WriteAllText(internalFolder, "a file where the folder would be");
        var before = BytesIn(course);

        var refused = Assert.Throws<CourseRestorer.RestoreException>(
            () => CourseRestorer.RestoreWholeCourseFrom(fixture.Zip, Code, fixture.Courses, RestoreSwap.Hooks.Real));

        AssertLeftAsItWasWithNoPath(refused.Message);
        Assert.True(File.Exists(internalFolder), "the file named .internal is gone");
        AssertSameBytes(before, BytesIn(course));
    }

    /// <summary>A record that cannot be written (its flush throws): leftAsItWas, a reason with no path, the staging gone, the course as it was.</summary>
    [Fact]
    public void ARecordThatCannotBeWrittenLeavesTheCourseAsItWas()
    {
        var fixture = new Fixture(_root, noCourse: false, backupSettingsUnreadable: false);
        string course = Path.Combine(fixture.Courses, Code);
        var before = BytesIn(course);
        var hooks = RestoreSwap.Hooks.Real with
        {
            Flushed = flushed => throw new UnauthorizedAccessException($"Access to the path '{flushed}' is denied."),
        };

        var refused = Assert.Throws<CourseRestorer.RestoreException>(
            () => CourseRestorer.RestoreWholeCourseFrom(fixture.Zip, Code, fixture.Courses, hooks));

        AssertLeftAsItWasWithNoPath(refused.Message);
        AssertNoStagingLeft(fixture.Courses);
        AssertSameBytes(before, BytesIn(course));
    }

    /// <summary>A reason made from an UnauthorizedAccessException naming a course path holds no path.</summary>
    [Fact]
    public void AReasonFromADeniedCoursePathHoldsNoPath()
    {
        string reason = RestoreSwap.ReasonWithoutStagingPaths(
            new UnauthorizedAccessException(@"Access to the path 'C:\Users\t\Teaching\courses\ICS3U\index.md' is denied."));
        Assert.DoesNotContain("\\", reason);
        Assert.DoesNotContain("ICS3U", reason);
    }

    private static void AssertLeftAsItWasWithNoPath(string said)
    {
        string opening = RestoreWholeCourseWording.LeftAsItWas(Code, "");
        Assert.StartsWith(opening, said, StringComparison.Ordinal);
        string reason = said.Substring(opening.Length);
        Assert.False(string.IsNullOrWhiteSpace(reason), "no reason was given");
        Assert.DoesNotContain("\\", reason);
        Assert.DoesNotContain(".internal", reason);
    }

    private static void AssertNoStagingLeft(string courses)
    {
        string restoring = Path.Combine(courses, ".internal", RestoreSwap.RestoringName);
        Assert.True(!Directory.Exists(restoring) || Directory.GetFileSystemEntries(restoring).Length == 0,
            "a staging folder was left: " + (Directory.Exists(restoring) ? string.Join(", ", Directory.GetFileSystemEntries(restoring)) : ""));
    }

    private static SortedDictionary<string, string> BytesIn(string folder)
    {
        var found = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (string file in Directory.GetFiles(folder, "*", SearchOption.AllDirectories))
            found[Path.GetRelativePath(folder, file)] = Convert.ToBase64String(File.ReadAllBytes(file));
        return found;
    }

    private static void AssertSameBytes(SortedDictionary<string, string> before, SortedDictionary<string, string> after)
    {
        Assert.Equal(before.Keys, after.Keys);
        foreach (var pair in before)
            Assert.True(after[pair.Key] == pair.Value, $"{pair.Key} changed");
    }

    // ---- Own facts

    /// <summary>Every move's two ends, forward and back, are inside courses\, and the staging folder is under courses\.internal\restoring\.</summary>
    [Fact]
    public void EveryMoveStaysInsideTheCourses()
    {
        var fixture = new Fixture(_root, noCourse: false, backupSettingsUnreadable: false);
        var ends = new List<string>();
        int forward = 0;
        var hooks = new RestoreSwap.Hooks(
            (from, to) =>
            {
                ends.Add(from); ends.Add(to);
                forward++;
                if (forward == 7) throw new IOException("a forward move the replay made fail");
                CourseRestorer.MoveEntry(from, to);
            },
            (from, to) => { ends.Add(from); ends.Add(to); CourseRestorer.MoveEntry(from, to); });

        try { CourseRestorer.RestoreWholeCourseFrom(fixture.Zip, Code, fixture.Courses, hooks); }
        catch (CourseRestorer.RestoreException) { }

        Assert.True(ends.Count > 14, $"the swap made {ends.Count / 2} moves");
        string courses = Path.GetFullPath(fixture.Courses) + Path.DirectorySeparatorChar;
        string restoring = Path.Combine(courses, ".internal", "restoring") + Path.DirectorySeparatorChar;
        foreach (string end in ends)
            Assert.StartsWith(courses, Path.GetFullPath(end), StringComparison.OrdinalIgnoreCase);
        foreach (string end in ends)
        {
            string full = Path.GetFullPath(end);
            if (full.StartsWith(Path.Combine(courses, Code) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) continue;
            Assert.StartsWith(restoring, full, StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>A top-level FILE another program holds open (FileShare.None): the course as it was, and the file named as in use.</summary>
    [Fact]
    public void ATopLevelFileHeldOpenIsNamedAsInUse()
    {
        var fixture = new Fixture(_root, noCourse: false, backupSettingsUnreadable: false);
        var before = fixture.CourseFiles();
        string archive = fixture.ArchiveTheCourse();
        string? said;
        using (File.Open(Path.Combine(fixture.Courses, Code, "index.md"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            said = RestoreSaid(fixture, archive);
        AssertSameFiles(before, fixture.CourseFiles(), "the course as it was");
        Assert.Equal(Filled("leftAsItWasInUse", "index.md"), said);
    }

    /// <summary>
    /// A top-level FOLDER with a file inside held open: Windows refuses the
    /// folder's rename with access denied (measured 2026-11-14 and again in
    /// 873-2), and no deny entry says lock, so the folder is named as in use,
    /// never as locked.
    /// </summary>
    [Fact]
    public void ATopLevelFolderWithAFileHeldOpenInsideIsNamedAsInUse()
    {
        var fixture = new Fixture(_root, noCourse: false, backupSettingsUnreadable: false);
        var before = fixture.CourseFiles();
        string archive = fixture.ArchiveTheCourse();
        string? said;
        using (File.Open(Path.Combine(fixture.Courses, Code, "Concepts", "Unit 1", "Concept 1.md"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            said = RestoreSaid(fixture, archive);
        AssertSameFiles(before, fixture.CourseFiles(), "the course as it was");
        Assert.Equal(Filled("leftAsItWasInUse", "Concepts"), said);
    }

    /// <summary>
    /// The read-only attribute alone on a top-level file: measured in 873-2,
    /// a rename of such a file succeeds, so the restore goes ahead, the course
    /// is the backup's and nothing is named.
    /// </summary>
    [Fact]
    public void TheReadOnlyAttributeAloneAtTheTopIsNoObstacle()
    {
        var fixture = new Fixture(_root, noCourse: false, backupSettingsUnreadable: false);
        var before = fixture.CourseFiles();
        string archive = fixture.ArchiveTheCourse();
        string index = Path.Combine(fixture.Courses, Code, "index.md");
        File.SetAttributes(index, File.GetAttributes(index) | FileAttributes.ReadOnly);

        string? said = RestoreSaid(fixture, archive);

        Assert.True(said is null, "the restore said: " + said);
        var expected = new SortedDictionary<string, string>(fixture.BackupFiles(), StringComparer.Ordinal);
        expected[".git/HEAD"] = before[".git/HEAD"];
        AssertSameFiles(expected, fixture.CourseFiles(), "the backup's course with .git where it was");
        string restoring = Path.Combine(fixture.Courses, ".internal", RestoreSwap.RestoringName);
        Assert.False(Directory.Exists(restoring) && Directory.EnumerateFileSystemEntries(restoring).Any(),
            "something was left in courses\\.internal\\restoring");
    }

    /// <summary>What a restore said, run as the door runs it: with the course's archive made first.</summary>
    private static string? RestoreSaid(Fixture fixture, string archive)
    {
        try { CourseRestorer.RestoreWholeCourseFrom(fixture.Zip, Code, fixture.Courses, RestoreSwap.Hooks.Real, archivedFirst: archive); }
        catch (CourseRestorer.RestoreException refused) { return refused.Message; }
        return null;
    }

    /// <summary>An Archived whole course whose settings do not read is refused before anything arrives.</summary>
    [Fact]
    public void AnArchivedCourseWhoseSettingsDoNotReadIsRefused()
    {
        var fixture = new Fixture(_root, noCourse: true, backupSettingsUnreadable: true);
        string archived = Path.Combine(CourseArchiver.BackupsDirectory(fixture.Courses, Code), "ICS3U archived.zip");
        Directory.CreateDirectory(Path.GetDirectoryName(archived)!);
        File.Move(fixture.Zip, archived);
        var item = new ArchivedItem(Code, null, DateTime.Now, archived);

        // Restore from Archived keeps the archive's own words letter for letter (#912 night 1w, the mac's review M1).
        var refused = Assert.ThrowsAny<CourseRestorer.RestoreException>(
            () => CourseRestorer.Restore(item, fixture.Courses, Array.Empty<Course>()));
        Assert.Equal("The archive could not be opened: its course settings could not be read", refused.Message);

        Assert.StartsWith(CourseRestorer.ArchiveUnreadable(""), refused.Message, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.Combine(fixture.Courses, Code)), "a course arrived from an archive whose settings do not read");
        Assert.True(File.Exists(archived), "the archive went although nothing was restored");
    }

    /// <summary>
    /// The way back's stop at the backup's settings: a forward failure after
    /// the backup's course_config.json had moved in (the rename landed, then
    /// an error), and that settings file will not move back out. The way back
    /// stops there, so the course is the backup's whole, under its settings,
    /// rather than a mix.
    /// </summary>
    [Fact]
    public void TheBackupsSettingsThatWillNotLeaveStopTheWayBack()
    {
        var fixture = new Fixture(_root, noCourse: false, backupSettingsUnreadable: false);
        int forward = 0;
        int back = 0;
        var hooks = new RestoreSwap.Hooks(
            (from, to) =>
            {
                forward++;
                CourseRestorer.MoveEntry(from, to);
                if (forward == 10) throw new IOException("an error after the last move in had landed");
            },
            (from, to) =>
            {
                back++;
                if (back == 1) throw new IOException("a move back the test made fail");
                CourseRestorer.MoveEntry(from, to);
            });

        var stopped = Assert.Throws<CourseRestorer.RestoreException>(
            () => CourseRestorer.RestoreWholeCourseFrom(fixture.Zip, Code, fixture.Courses, hooks));

        var expected = new SortedDictionary<string, string>(fixture.BackupFiles(), StringComparer.Ordinal);
        expected[".git/HEAD"] = "ref: refs/heads/main\n";
        AssertSameFiles(expected, fixture.CourseFiles(), "the backup's course, whole, under its settings");
        Assert.Equal(1, back);
        Assert.StartsWith(StoppedPartWayUpToTheStamp(), stopped.Message, StringComparison.Ordinal);
        Assert.True(KeptFiles(fixture.Courses).ContainsKey("course_config.json"), "the course's own settings were not kept");
    }

    /// <summary>A stopped restore whose kept folder holds only .obsidian names it: hidden files count (joins, the review's M-c).</summary>
    [Fact]
    public void AKeptFolderHoldingOnlyHiddenFilesIsNamed()
    {
        var fixture = new Fixture(_root, noCourse: false, backupSettingsUnreadable: false);
        string course = Path.Combine(fixture.Courses, Code);
        foreach (string entry in Directory.EnumerateFileSystemEntries(course))
            if (Path.GetFileName(entry) is not (".obsidian" or ".git")) CourseRestorer.DeleteTree(entry);
        int forward = 0;
        int back = 0;
        var hooks = new RestoreSwap.Hooks(
            (from, to) =>
            {
                forward++;
                if (forward == 2) throw new IOException("a forward move the test made fail");
                CourseRestorer.MoveEntry(from, to);
            },
            (from, to) =>
            {
                back++;
                if (back == 1) throw new IOException("a move back the test made fail");
                CourseRestorer.MoveEntry(from, to);
            });

        var stopped = Assert.Throws<CourseRestorer.RestoreException>(
            () => CourseRestorer.RestoreWholeCourseFrom(fixture.Zip, Code, fixture.Courses, hooks));

        Assert.StartsWith(StoppedPartWayUpToTheStamp(), stopped.Message, StringComparison.Ordinal);
        Assert.True(KeptFiles(fixture.Courses).ContainsKey(".obsidian/app.json"), "the course's .obsidian was not kept");
    }

    /// <summary>A kept folder's name already taken in courses\_backups\ICS3U\ gets " (2)", and nothing there is moved over.</summary>
    [Fact]
    public void ANameAlreadyTakenInTheBackupsFolderGetsANumber()
    {
        string courses = Path.Combine(_root, "taken", "courses");
        string shelf = Path.Combine(courses, "_backups", Code);
        string taken = Path.Combine(shelf, RestoreSwap.StoppedRestoreName(Code) + " 2026-12-07_101500");
        Directory.CreateDirectory(taken);
        File.WriteAllText(Path.Combine(taken, "first.md"), "first\n");
        string item = Path.Combine(courses, ".internal", "restoring", "X", RestoreSwap.AsideName);
        Directory.CreateDirectory(item);
        File.WriteAllText(Path.Combine(item, "second.md"), "second\n");

        string? kept = RestoreSwap.MoveToTheBackupsFolder(item, Code, RestoreSwap.StoppedRestoreName(Code), courses, "2026-12-07_101500");

        Assert.Equal(taken + " (2)", kept);
        Assert.Equal("first\n", File.ReadAllText(Path.Combine(taken, "first.md")));
        Assert.Equal("second\n", File.ReadAllText(Path.Combine(taken + " (2)", "second.md")));
    }

    /// <summary>With the course archived first, the stopped sentence ends with stoppedPartWayArchived (joins).</summary>
    [Fact]
    public void AStoppedRestoreOfAnArchivedCourseSaysWhereItIs()
    {
        string kept = "courses\\_backups\\ICS3U\\ICS3U before a restore 2026-12-07_101500";
        string said = RestoreWholeCourseWording.Problem(new RestoreSwap.Failure.StoppedPartWay(kept, true), Code, settingsAreBack: false, archived: true).Message;
        Assert.Equal(
            RestoreWholeCourseWording.StoppedPartWay(Code, kept) + " " + RestoreWholeCourseWording.NotInTheSidebar(Code) + " "
            + RestoreWholeCourseWording.RestoreAgainToPutItRight(Code) + " " + OneSectionRestoreWording.StoppedPartWayArchived,
            said);
        string settingsBack = RestoreWholeCourseWording.Problem(new RestoreSwap.Failure.StoppedPartWay(kept, false), Code, settingsAreBack: true, archived: false).Message;
        Assert.Equal(RestoreWholeCourseWording.StoppedPartWayNothingToOpen(Code), settingsBack);
    }

    // ---- What was replaced is kept (873-3b1, the mac's keptFolders)

    /// <summary><c>keptFolders.names.keptWhatWasReplaced</c>, filled for ICS3U.</summary>
    private static string KeptWhatWasReplacedName =>
        Whole["keptFolders"]!["names"]!["keptWhatWasReplaced"]!.GetValue<string>().Replace("<CODE>", Code);

    /// <summary>The course's files a restore moves aside: every file but those under a name kept in place.</summary>
    private static SortedDictionary<string, string> MovedAside(IDictionary<string, string> course)
    {
        var aside = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var pair in course)
            if (!RestoreSwap.KeptInPlace.Contains(pair.Key.Split('/')[0])) aside[pair.Key] = pair.Value;
        return aside;
    }

    /// <summary>The folders under courses\_backups\ICS3U\ whose name is the filled keptWhatWasReplaced, a space and more.</summary>
    private static List<string> KeptWhatWasReplacedFolders(string courses)
    {
        string shelf = CourseArchiver.BackupsDirectory(courses, Code);
        var found = new List<string>();
        if (!Directory.Exists(shelf)) return found;
        foreach (string folder in Directory.EnumerateDirectories(shelf))
            if (Path.GetFileName(folder).StartsWith(KeptWhatWasReplacedName + " ", StringComparison.Ordinal)) found.Add(folder);
        return found;
    }

    /// <summary>Hooks that move as the app moves, and read restore.json as it is at the first move: the swapping record.</summary>
    private static RestoreSwap.Hooks ReadingTheSwappingRecord(string courses, Action<JsonObject> read)
    {
        bool first = true;
        return new RestoreSwap.Hooks(
            (from, to) =>
            {
                if (first)
                {
                    first = false;
                    string record = Directory.GetFiles(Path.Combine(courses, ".internal", RestoreSwap.RestoringName),
                        RestoreRecord.FileName, SearchOption.AllDirectories).Single();
                    read(JsonNode.Parse(File.ReadAllText(record))!.AsObject());
                }
                CourseRestorer.MoveEntry(from, to);
            },
            CourseRestorer.MoveEntry);
    }

    private static bool StagingIsEmpty(string courses)
    {
        string restoring = Path.Combine(courses, ".internal", RestoreSwap.RestoringName);
        return !(Directory.Exists(restoring) && Directory.EnumerateFileSystemEntries(restoring).Any());
    }

    /// <summary>
    /// Must-fail 1's: a restore with NO archive over a course folder that is
    /// there keeps every file of the old course, at its path inside the
    /// course, in one folder named keptWhatWasReplaced and its stamp; the
    /// course is the backup's, and the restore says where it kept them.
    /// </summary>
    [Fact]
    public void ARestoreWithNoArchiveOverACourseKeepsWhatWasReplacedWhole()
    {
        var fixture = new Fixture(_root, noCourse: false, backupSettingsUnreadable: false);
        var before = fixture.CourseFiles();

        var restored = CourseRestorer.RestoreWholeCourseFrom(fixture.Zip, Code, fixture.Courses, RestoreSwap.Hooks.Real);

        var expected = new SortedDictionary<string, string>(fixture.BackupFiles(), StringComparer.Ordinal);
        expected[".git/HEAD"] = before[".git/HEAD"];
        AssertSameFiles(expected, fixture.CourseFiles(), "the backup's course with .git where it was");
        var kept = KeptWhatWasReplacedFolders(fixture.Courses);
        Assert.True(kept.Count == 1, $"{kept.Count} folders named '{KeptWhatWasReplacedName} <stamp>'");
        var keptFiles = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (string file in Directory.EnumerateFiles(kept[0], "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 }))
            keptFiles[Path.GetRelativePath(kept[0], file).Replace('\\', '/')] = File.ReadAllText(file);
        AssertSameFiles(MovedAside(before), keptFiles, "every file of the old course, at its path");
        string workingFolder = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(fixture.Courses)))!;
        Assert.Equal(Path.GetRelativePath(workingFolder, kept[0]), restored.KeptWhatWasReplacedAt);
        Assert.Null(restored.KeptWhatTheArchiveMayNotHoldAt);
        Assert.False(restored.LeftTidyingForLater);
        Assert.True(StagingIsEmpty(fixture.Courses), "something was left in courses\\.internal\\restoring");
    }

    /// <summary>Must-fail 3's: an arrival keeps nothing, and its swapping record carries no keepsWhatWasReplaced.</summary>
    [Fact]
    public void AnArrivalKeepsNothing()
    {
        var fixture = new Fixture(_root, noCourse: true, backupSettingsUnreadable: false);
        JsonObject? swapping = null;

        var restored = CourseRestorer.RestoreWholeCourseFrom(fixture.Zip, Code, fixture.Courses,
            ReadingTheSwappingRecord(fixture.Courses, record => swapping = record));

        AssertSameFiles(fixture.BackupFiles(), fixture.CourseFiles(), "the backup's course");
        Assert.NotNull(swapping);
        Assert.Equal(RestoreRecord.Swapping, swapping!["phase"]!.GetValue<string>());
        Assert.False(swapping.ContainsKey("keepsWhatWasReplaced"), "an arrival's record says keepsWhatWasReplaced");
        Assert.Empty(KeptWhatWasReplacedFolders(fixture.Courses));
        Assert.Null(restored.KeptWhatWasReplacedAt);
        Assert.True(StagingIsEmpty(fixture.Courses), "something was left in courses\\.internal\\restoring");
    }

    /// <summary>The swapping record says keepsWhatWasReplaced: true with no archive over a course folder, and carries no such key when the course was archived first.</summary>
    [Fact]
    public void TheSwappingRecordSaysKeepsWhatWasReplacedOnlyWhenNoArchiveWasMade()
    {
        var fixture = new Fixture(_root, noCourse: false, backupSettingsUnreadable: false);
        JsonObject? withNoArchive = null;
        CourseRestorer.RestoreWholeCourseFrom(fixture.Zip, Code, fixture.Courses,
            ReadingTheSwappingRecord(fixture.Courses, record => withNoArchive = record));
        Assert.NotNull(withNoArchive);
        Assert.True(withNoArchive!["keepsWhatWasReplaced"]?.GetValue<bool>() == true,
            "with no archive: " + withNoArchive.ToJsonString());

        fixture = new Fixture(_root, noCourse: false, backupSettingsUnreadable: false);
        string archive = fixture.ArchiveTheCourse();
        JsonObject? archived = null;
        var restored = CourseRestorer.RestoreWholeCourseFrom(fixture.Zip, Code, fixture.Courses,
            ReadingTheSwappingRecord(fixture.Courses, record => archived = record), archivedFirst: archive);
        Assert.NotNull(archived);
        Assert.False(archived!.ContainsKey("keepsWhatWasReplaced"), "archived first: " + archived.ToJsonString());
        Assert.Empty(KeptWhatWasReplacedFolders(fixture.Courses));
        Assert.Null(restored.KeptWhatWasReplacedAt);
    }

    // ---- The copy reaches Undo's seam before it goes (873-8b, the contract's undoSeam, the mac's 1314)

    /// <summary>The files under a folder, by their path inside it with <c>/</c>, hidden ones included.</summary>
    private static SortedDictionary<string, string> FilesUnder(string folder)
    {
        var files = new SortedDictionary<string, string>(StringComparer.Ordinal);
        if (!Directory.Exists(folder)) return files;
        foreach (string file in Directory.EnumerateFiles(folder, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 }))
            files[Path.GetRelativePath(folder, file).Replace('\\', '/')] = File.ReadAllText(file);
        return files;
    }

    /// <summary>
    /// A restore archived first hands Undo's seam the set-aside copy once,
    /// while every file of the old course is still in it, and the copy is
    /// gone after (must-fail 1 of 873-8b: the seam called after the removal).
    /// </summary>
    [Fact]
    public void ARestoreArchivedFirstHandsUndosSeamTheSetAsideCopyOnceBeforeItGoes()
    {
        var fixture = new Fixture(_root, noCourse: false, backupSettingsUnreadable: false);
        var before = fixture.CourseFiles();
        string archive = fixture.ArchiveTheCourse();
        var handed = new List<string>();
        var inTheCopyWhenHanded = new SortedDictionary<string, string>(StringComparer.Ordinal);
        var hooks = RestoreSwap.Hooks.Real with
        {
            KeepingWhatWasReplaced = copy =>
            {
                handed.Add(copy);
                inTheCopyWhenHanded = FilesUnder(copy);
            },
        };

        var restored = CourseRestorer.RestoreWholeCourseFrom(fixture.Zip, Code, fixture.Courses, hooks, archivedFirst: archive);

        string handedCopy = Assert.Single(handed);
        AssertSameFiles(MovedAside(before), inTheCopyWhenHanded, "every file of the old course, in the copy handed to Undo");
        Assert.False(Directory.Exists(handedCopy), "the copy handed to Undo is still there after the restore");
        Assert.False(restored.LeftTidyingForLater);
        Assert.True(StagingIsEmpty(fixture.Courses), "something was left in courses\\.internal\\restoring");
    }

    /// <summary>
    /// A restore with no archive over a course folder that is there keeps the
    /// copy whole and never hands it to Undo's seam (must-fail 2 of 873-8b).
    /// </summary>
    [Fact]
    public void ARestoreWithNoArchiveOverACourseNeverHandsUndosSeamTheCopy()
    {
        var fixture = new Fixture(_root, noCourse: false, backupSettingsUnreadable: false);
        int calls = 0;
        var hooks = RestoreSwap.Hooks.Real with { KeepingWhatWasReplaced = copy => calls++ };

        var restored = CourseRestorer.RestoreWholeCourseFrom(fixture.Zip, Code, fixture.Courses, hooks);

        Assert.NotNull(restored.KeptWhatWasReplacedAt);
        Assert.Equal(0, calls);
    }

    /// <summary>
    /// Must-fail 2's: with the backups folder refusing a new folder (a deny
    /// entry of AddSubdirectory for this account, removed in teardown), the
    /// keep fails: the restore still counts as done, the set-aside copy and
    /// a done record stay in the staging folder, and nothing of the copy is
    /// removed.
    /// </summary>
    [Fact]
    public void WhenTheKeepFailsNothingOfTheCopyIsRemoved()
    {
        var fixture = new Fixture(_root, noCourse: false, backupSettingsUnreadable: false);
        var before = fixture.CourseFiles();
        string shelf = CourseArchiver.BackupsDirectory(fixture.Courses, Code);
        Directory.CreateDirectory(shelf);
        RestoreSwap.Restored restored;
        try
        {
            Denies.Lay(shelf, FileSystemRights.CreateDirectories, InheritanceFlags.None, PropagationFlags.None);
            restored = CourseRestorer.RestoreWholeCourseFrom(fixture.Zip, Code, fixture.Courses, RestoreSwap.Hooks.Real);
        }
        finally { Denies.RemoveEvery(_root); }

        var expected = new SortedDictionary<string, string>(fixture.BackupFiles(), StringComparer.Ordinal);
        expected[".git/HEAD"] = before[".git/HEAD"];
        AssertSameFiles(expected, fixture.CourseFiles(), "the backup's course: the restore happened");
        Assert.True(restored.LeftTidyingForLater, "the restore says it tidied");
        Assert.Null(restored.KeptWhatWasReplacedAt);
        Assert.Empty(KeptWhatWasReplacedFolders(fixture.Courses));
        string staging = Directory.GetDirectories(Path.Combine(fixture.Courses, ".internal", RestoreSwap.RestoringName)).Single();
        Assert.Equal(RestoreRecord.Done, RestoreRecord.Read(Path.Combine(staging, RestoreRecord.FileName))?.Phase);
        var aside = new SortedDictionary<string, string>(StringComparer.Ordinal);
        string asideFolder = Path.Combine(staging, RestoreSwap.AsideName);
        foreach (string file in Directory.EnumerateFiles(asideFolder, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 }))
            aside[Path.GetRelativePath(asideFolder, file).Replace('\\', '/')] = File.ReadAllText(file);
        AssertSameFiles(MovedAside(before), aside, "the set-aside copy, whole, in the staging folder");
    }

    /// <summary>
    /// Must-fail 4's (review LOW 1): an unpack that fails on an entry already
    /// there (a zip that holds index.md twice) says archiveUnreadable with a
    /// reason that names no staging folder.
    /// </summary>
    [Fact]
    public void AnUnpackThatFailsNamesNoStagingFolder()
    {
        var fixture = new Fixture(_root, noCourse: true, backupSettingsUnreadable: false);
        using (var zip = System.IO.Compression.ZipFile.Open(fixture.Zip, System.IO.Compression.ZipArchiveMode.Update))
        {
            using var writer = new StreamWriter(zip.CreateEntry(Code + "/index.md").Open());
            writer.Write("a second index.md\n");
        }

        // A backup that will not unpack, told apart by its type since #912 W9.
        var refused = Assert.Throws<CourseRestorer.BackupWillNotUnpack>(
            () => CourseRestorer.RestoreWholeCourseFrom(fixture.Zip, Code, fixture.Courses, RestoreSwap.Hooks.Real));

        Assert.StartsWith(CourseRestorer.ArchiveUnreadable(""), refused.Message, StringComparison.Ordinal);
        Assert.False(RestoreSwap.MentionsStaging(refused.Message), "the sentence names a staging folder: " + refused.Message);
        Assert.False(Directory.Exists(Path.Combine(fixture.Courses, Code)), "a course arrived");
    }

    /// <summary>Review LOW 2: a file moved onto a name already there is refused with ERROR_ALREADY_EXISTS (183), and both files stay.</summary>
    [Fact]
    public void AFileMovedOntoANameAlreadyThereIsRefusedAndBothStay()
    {
        string from = Path.Combine(_root, "from.md");
        string onto = Path.Combine(_root, "onto.md");
        File.WriteAllText(from, "from\n");
        File.WriteAllText(onto, "onto\n");

        var error = Assert.ThrowsAny<IOException>(() => CourseRestorer.MoveEntry(from, onto));

        Assert.Equal(unchecked((int)0x800700B7), error.HResult);
        Assert.Equal("from\n", File.ReadAllText(from));
        Assert.Equal("onto\n", File.ReadAllText(onto));
    }

    /// <summary>Review LOW 2: a file another program holds open (FileShare.None) is refused through MoveEntry with a sharing violation (32), which WhatRefused reads as in use.</summary>
    [Fact]
    public void AFileHeldOpenIsRefusedThroughMoveEntryAsASharingViolation()
    {
        string from = Path.Combine(_root, "held.md");
        File.WriteAllText(from, "held\n");
        IOException error;
        using (File.Open(from, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            error = Assert.ThrowsAny<IOException>(() => CourseRestorer.MoveEntry(from, Path.Combine(_root, "moved.md")));
        Assert.Equal(unchecked((int)0x80070020), error.HResult);
        Assert.True(File.Exists(from));
    }

    /// <summary>
    /// Must-fail 5's (review LOW 2): MoveEntry moves a file by a rename that
    /// never copies (UndoSwap.Rename: MoveFileEx with no MOVEFILE_COPY_ALLOWED),
    /// never by File.Move, which copies and deletes across volumes.
    /// </summary>
    [Fact]
    public void MoveEntryMovesAFileByARenameNeverByACopy()
    {
        string source = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir.Core", "Models", "CourseRestorer.cs"))
            .Replace("\r\n", "\n");
        int start = source.IndexOf("public static void MoveEntry(", StringComparison.Ordinal);
        Assert.True(start >= 0, "MoveEntry was not found");
        int end = source.IndexOf("\n    }\n", start, StringComparison.Ordinal);
        string body = source[start..end];
        Assert.DoesNotContain("File.Move(", body, StringComparison.Ordinal);
        Assert.Contains("UndoSwap.Rename(", body, StringComparison.Ordinal);
    }

    /// <summary>A live course kept for reference, its lock laid as the app lays it.</summary>
    private static void KeepForReference(Fixture fixture)
    {
        string course = Path.Combine(fixture.Courses, Code);
        File.WriteAllText(Path.Combine(course, RestoreSwap.SettingsFileName),
            $"{{\"course_code\": \"{Code}\", \"tag\": \"LIVE\", \"kept_for_reference\": true}}");
        ReferenceLock.Lock(course);
        Assert.True(ReferenceLock.IsLocked(Path.Combine(course, "index.md")), "the reference lock was not laid");
    }

    /// <summary>
    /// Must-fail 6's (review LOW 3): on a course kept for reference, an out
    /// move of index.md refused with access denied is judged before the
    /// reference lock is put back, so the app's own lock is not read as the
    /// teacher's: the file is named as in use, and the course is locked again.
    /// </summary>
    [Fact]
    public void WhatRefusedIsReadBeforeTheReferenceLockIsPutBack()
    {
        var fixture = new Fixture(_root, noCourse: false, backupSettingsUnreadable: false);
        KeepForReference(fixture);
        var before = fixture.CourseFiles();
        var hooks = new RestoreSwap.Hooks(
            (from, to) =>
            {
                if (Path.GetFileName(from) == "index.md" && Path.GetFileName(Path.GetDirectoryName(to)) == RestoreSwap.AsideName)
                    throw new UnauthorizedAccessException("Access to the path is denied.") { HResult = unchecked((int)0x80070005) };
                CourseRestorer.MoveEntry(from, to);
            },
            CourseRestorer.MoveEntry);

        var refused = Assert.Throws<CourseRestorer.RestoreException>(
            () => CourseRestorer.RestoreWholeCourseFrom(fixture.Zip, Code, fixture.Courses, hooks));

        Assert.Equal(Filled("leftAsItWasInUse", "index.md"), refused.Message);
        AssertSameFiles(before, fixture.CourseFiles(), "the course as it was");
        Assert.True(ReferenceLock.IsLocked(Path.Combine(fixture.Courses, Code, "index.md")), "the course was not locked again");
    }

    /// <summary>
    /// Must-fail 7's (review LOW 6): a throw at the moment just before the
    /// swap (after the reference lock is taken off and the built sites
    /// thrown away) takes the way back with no move made: the course as it
    /// was and locked again, the staging folder gone, and leftAsItWas with
    /// a reason that names no staging folder.
    /// </summary>
    [Fact]
    public void AThrowJustBeforeTheSwapTakesTheWayBack()
    {
        var fixture = new Fixture(_root, noCourse: false, backupSettingsUnreadable: false);
        KeepForReference(fixture);
        var before = fixture.CourseFiles();
        var hooks = RestoreSwap.Hooks.Real with
        {
            JustBeforeTheSwap = () => throw new IOException("the moment before the swap the test made fail"),
        };

        var refused = Assert.Throws<CourseRestorer.RestoreException>(
            () => CourseRestorer.RestoreWholeCourseFrom(fixture.Zip, Code, fixture.Courses, hooks));

        Assert.StartsWith(RestoreWholeCourseWording.LeftAsItWas(Code, ""), refused.Message, StringComparison.Ordinal);
        Assert.False(RestoreSwap.MentionsStaging(refused.Message), "the sentence names a staging folder: " + refused.Message);
        AssertSameFiles(before, fixture.CourseFiles(), "the course as it was");
        Assert.True(ReferenceLock.IsLocked(Path.Combine(fixture.Courses, Code, "index.md")), "the course was not locked again");
        Assert.True(StagingIsEmpty(fixture.Courses), "something was left in courses\\.internal\\restoring");
    }

    /// <summary>The filled stoppedPartWay for ICS3U up to the kept folder's stamp.</summary>
    private static string StoppedPartWayUpToTheStamp() =>
        UpToTheStamp(RestoreWholeCourseWording.StoppedPartWay(Code, "\0"), RestoreSwap.StoppedRestoreName(Code));

    /// <summary>The filled newcomersKept for ICS3U up to the kept folder's stamp.</summary>
    private static string NewcomersKeptUpToTheStamp() =>
        UpToTheStamp(RestoreWholeCourseWording.NewcomersKept(Code, "\0"), RestoreSwap.NewcomersKeptName(Code));

    private static string UpToTheStamp(string filledWithAMarker, string keptName) =>
        filledWithAMarker[..filledWithAMarker.IndexOf('\0')] + Path.Combine("courses", "_backups", Code, keptName) + " ";

    /// <summary>Every file kept in a folder under courses\_backups\ICS3U\, by its path inside the course (the mac's everythingKept).</summary>
    private static Dictionary<string, string> KeptFiles(string courses)
    {
        var all = new Dictionary<string, string>(StringComparer.Ordinal);
        string shelf = CourseArchiver.BackupsDirectory(courses, Code);
        if (!Directory.Exists(shelf)) return all;
        foreach (string folder in Directory.EnumerateDirectories(shelf))
            foreach (string file in Directory.EnumerateFiles(folder, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 }))
                all[Path.GetRelativePath(folder, file).Replace('\\', '/')] = File.ReadAllText(file);
        return all;
    }

    /// <summary>Every file kept under courses\_backups\ICS3U\ in folders whose name starts with <paramref name="prefix"/>, by its path inside the course (the mac's keptIn).</summary>
    private static SortedDictionary<string, string> KeptIn(string courses, string prefix)
    {
        var all = new SortedDictionary<string, string>(StringComparer.Ordinal);
        string shelf = CourseArchiver.BackupsDirectory(courses, Code);
        if (!Directory.Exists(shelf)) return all;
        foreach (string folder in Directory.EnumerateDirectories(shelf))
        {
            if (!Path.GetFileName(folder).StartsWith(prefix, StringComparison.Ordinal)) continue;
            foreach (string file in Directory.EnumerateFiles(folder, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 }))
                all[Path.GetRelativePath(folder, file).Replace('\\', '/')] = File.ReadAllText(file);
        }
        return all;
    }

    // ---- What the archive holds (keptFolders.notInTheArchive, the mac's round four)

    private static JsonArray NotInTheArchiveCases => Whole["keptFolders"]!["notInTheArchiveCases"]!.AsArray();

    public static IEnumerable<object[]> NotInTheArchiveCaseNames()
    {
        foreach (var row in NotInTheArchiveCases)
            yield return new object[] { row!["name"]!.GetValue<string>() };
    }

    [Fact]
    public void TheContractHoldsTheNotInTheArchiveCases() =>
        // 11 when 873-3b2 was written; a count that falls is a contract change to read.
        Assert.True(NotInTheArchiveCases.Count >= 11, "notInTheArchiveCases has shrunk");

    /// <summary>
    /// Every <c>keptFolders.notInTheArchiveCases</c> row as
    /// <c>notInTheArchiveCasesShape</c> says (the mac's
    /// <c>runNotInTheArchiveCase</c>): faultFixture's course, the act, the
    /// course archived as CourseArchiver archives it with archiveBegan taken
    /// just before, the act that comes after, the restore with that archive,
    /// and exactly the paths the row names found in the notInTheArchive folder.
    /// </summary>
    [Theory]
    [MemberData(nameof(NotInTheArchiveCaseNames))]
    public void EveryNotInTheArchiveCase(string name)
    {
        JsonObject row = NotInTheArchiveCases.First(node => node!["name"]!.GetValue<string>() == name)!.AsObject();
        foreach (var pair in row)
            if (pair.Key is not ("name" or "act" or "kept"))
                throw new InvalidOperationException("a key this replay does not check: " + pair.Key);
        string act = row["act"]!.GetValue<string>();
        var fixture = new Fixture(_root, noCourse: false, backupSettingsUnreadable: false);
        string course = Path.Combine(fixture.Courses, Code);
        var everyFile = new SortedDictionary<string, string>(fixture.CourseFiles(), StringComparer.Ordinal);
        everyFile.Remove(".git/HEAD");
        string outside = Path.Combine(fixture.Place, "Downloads");
        string Inside(string inside) => Path.Combine(course, inside.Replace('/', Path.DirectorySeparatorChar));
        // A file made outside the course, made and changed an hour before the archive began.
        string OldDated(string text, DateTime began)
        {
            string source = Path.Combine(outside, Guid.NewGuid().ToString("N"));
            Fixture.Write(source, text);
            File.SetCreationTimeUtc(source, began.AddHours(-1));
            File.SetLastWriteTimeUtc(source, began.AddHours(-1));
            return source;
        }
        // Moved in by a rename, on the same volume, onto whatever is there (the mac's rename(2)).
        void MoveIn(string source, string inside)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Inside(inside))!);
            if (Directory.Exists(source)) Directory.Move(source, Inside(inside));
            else File.Move(source, Inside(inside), overwrite: true);
        }

        // Acts BEFORE the archive.
        switch (act)
        {
            case "deeperLeftOutName":
                Fixture.Write(Inside("section1/Sample App/.git/HEAD"), "ref: refs/heads/sample\n");
                break;
            case "deeperMadeAgainName":
                Fixture.Write(Inside("section1/.DS_Store"), "finder\n");
                break;
            case "addOnLeftOutOnPurpose":
                Fixture.Write(Inside(".obsidian/plugins/tikzjax/main.js"), "add-on\n");
                Fixture.Write(Inside(".obsidian/plugins/tikzjax/" + ObsidianFigureAddOns.MarkerName), "marker\n");
                break;
            case "hiddenEditedAfterTheArchive":
                Fixture.Write(Inside(".internal/timetable/section1.json"), "{\"days\": 4}\n");
                // Hidden on Windows is an attribute, not only a leading dot: the folder carries it too.
                File.SetAttributes(Inside(".internal"), File.GetAttributes(Inside(".internal")) | FileAttributes.Hidden);
                break;
        }
        string archive = fixture.ArchiveTheCourse();
        DateTime began = fixture.ArchiveBegan;
        // Acts AFTER the archive.
        switch (act)
        {
            case "nothing" or "deeperLeftOutName" or "deeperMadeAgainName" or "addOnLeftOutOnPurpose":
                break;
            case "editInPlaceAfterTheArchive":
                File.WriteAllText(Inside("Concepts/Unit 1/Concept 1.md"), "LIVE concept, edited after the archive\n");
                break;
            case "movedInWithOldDates":
                MoveIn(OldDated("moved in\n", began), "Concepts/Dropped.md");
                break;
            case "folderMovedInWithOldDates":
                string unit9 = Path.Combine(outside, "Unit 9");
                Directory.CreateDirectory(unit9);
                for (int index = 1; index <= 2; index++)
                    File.Move(OldDated($"lesson {index}\n", began), Path.Combine(unit9, $"Lesson {index}.md"));
                MoveIn(unit9, "section1/Unit 9");
                break;
            case "movedToTheTopWithOldDates":
                MoveIn(OldDated("a handout\n", began), "Handout.md");
                break;
            case "replacedBySameSizeWithOldDates":
                MoveIn(OldDated("XXXX front page\n", began), "index.md");
                break;
            case "hiddenEditedAfterTheArchive":
                File.WriteAllText(Inside(".internal/timetable/section1.json"), "{\"days\": 5}\n");
                break;
            case "archiveUnreadable":
                File.WriteAllBytes(archive, System.Text.Encoding.UTF8.GetBytes("not a zip"));
                break;
            default:
                throw new InvalidOperationException("an act this replay does not lay: " + act);
        }
        var before = fixture.CourseFiles();

        CourseRestorer.RestoreWholeCourseFrom(fixture.Zip, Code, fixture.Courses, RestoreSwap.Hooks.Real,
            archivedFirst: archive, archiveBegan: began);

        var found = KeptIn(fixture.Courses, RestoreSwap.NotInTheArchiveName(Code) + " ");
        if (row["kept"] is JsonValue everything && everything.GetValue<string>() == "everyFile")
        {
            AssertSameFiles(everyFile, found, name);
            return;
        }
        var expected = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var path in row["kept"]!.AsArray())
            expected[path!.GetValue<string>()] = before[path.GetValue<string>()];
        AssertSameFiles(expected, found, name);
        Assert.True(StagingIsEmpty(fixture.Courses), name + ": something was left in courses\\.internal\\restoring");
    }

    /// <summary>
    /// Must-fail's size row: a file of the same path and the same times as
    /// the archive holds it but another size is not held, so it is kept (no
    /// contract row changes only the size).
    /// </summary>
    [Fact]
    public void AFileOfTheSamePathAndTimesButAnotherSizeIsKept()
    {
        var fixture = new Fixture(_root, noCourse: false, backupSettingsUnreadable: false);
        string index = Path.Combine(fixture.Courses, Code, "index.md");
        string archive = fixture.ArchiveTheCourse();
        DateTime made = File.GetCreationTimeUtc(index);
        DateTime changed = File.GetLastWriteTimeUtc(index);
        File.WriteAllText(index, "LIVE front page, longer now\n");
        File.SetCreationTimeUtc(index, made);
        File.SetLastWriteTimeUtc(index, changed);

        var restored = CourseRestorer.RestoreWholeCourseFrom(fixture.Zip, Code, fixture.Courses, RestoreSwap.Hooks.Real,
            archivedFirst: archive, archiveBegan: fixture.ArchiveBegan);

        var expected = new SortedDictionary<string, string>(StringComparer.Ordinal) { ["index.md"] = "LIVE front page, longer now\n" };
        AssertSameFiles(expected, KeptIn(fixture.Courses, RestoreSwap.NotInTheArchiveName(Code) + " "), "the longer index.md");
        Assert.NotNull(restored.KeptWhatTheArchiveMayNotHoldAt);
        Assert.StartsWith(Path.Combine("courses", "_backups", Code, RestoreSwap.NotInTheArchiveName(Code)) + " ", restored.KeptWhatTheArchiveMayNotHoldAt!, StringComparison.Ordinal);
    }

    /// <summary>
    /// Must-fail's archiveBegan row: a file whose path, size and last write
    /// time are as the listing holds them, but made AT the moment the archive
    /// began (a copy of the same size over it keeps its last write time and
    /// is made anew), is not held, so it is kept. No contract row turns on
    /// archiveBegan alone: an edit in place after the archive is also
    /// recorded a minute away from its last write time in this replay.
    /// </summary>
    [Fact]
    public void AFileMadeAsTheArchiveBeganIsKeptThoughTheListingMatchesIt()
    {
        var fixture = new Fixture(_root, noCourse: false, backupSettingsUnreadable: false);
        string index = Path.Combine(fixture.Courses, Code, "index.md");
        string archive = fixture.ArchiveTheCourse();
        DateTime changed = File.GetLastWriteTimeUtc(index);
        File.WriteAllText(index, "XXXX front page\n"); // the same size as LIVE front page
        File.SetLastWriteTimeUtc(index, changed);
        File.SetCreationTimeUtc(index, fixture.ArchiveBegan);

        CourseRestorer.RestoreWholeCourseFrom(fixture.Zip, Code, fixture.Courses, RestoreSwap.Hooks.Real,
            archivedFirst: archive, archiveBegan: fixture.ArchiveBegan);

        var expected = new SortedDictionary<string, string>(StringComparer.Ordinal) { ["index.md"] = "XXXX front page\n" };
        AssertSameFiles(expected, KeptIn(fixture.Courses, RestoreSwap.NotInTheArchiveName(Code) + " "), "the index.md made as the archive began");
    }

    /// <summary>
    /// The listing of a Windows-made archive (CourseArchiver.ZipFolder) names
    /// each file of the course by its path inside it, in composed form, with
    /// its size, a recorded time within two seconds of its last write time,
    /// and every folder those paths pass through; nothing is unpacked.
    /// </summary>
    [Fact]
    public void TheListingOfAWindowsMadeArchiveNamesEachFileWithItsSize()
    {
        var fixture = new Fixture(_root, noCourse: false, backupSettingsUnreadable: false);
        string course = Path.Combine(fixture.Courses, Code);
        string decomposed = "Concepts/Café.md";
        Fixture.Write(Path.Combine(course, decomposed.Replace('/', Path.DirectorySeparatorChar)), "accented\n");
        string archive = fixture.ArchiveTheCourse();

        var listing = RestoreSwap.ArchiveListing.Read(archive);

        Assert.NotNull(listing);
        var files = fixture.CourseFiles();
        files.Remove(".git/HEAD"); // left out of every archive
        foreach (var pair in files)
        {
            var entry = listing!.FileAt(pair.Key);
            Assert.True(entry is not null, "the listing does not name " + pair.Key);
            string full = Path.Combine(course, pair.Key.Replace('/', Path.DirectorySeparatorChar));
            Assert.Equal(new FileInfo(full).Length, entry!.Size);
            Assert.NotNull(entry.RecordedUtc);
            double apart = Math.Abs((entry.RecordedUtc!.Value - File.GetLastWriteTimeUtc(full)).TotalSeconds);
            Assert.True(apart <= RestoreSwap.ZipTimeRoundingSeconds, $"{pair.Key}: recorded {apart} s from its last write time");
        }
        Assert.NotNull(listing!.FileAt("Concepts/Café.md"));
        Assert.Null(listing.FileAt(".git/HEAD"));
        Assert.True(listing.HoldsAnything("Concepts/Unit 1"));
        Assert.True(listing.HoldsAnything("section1"));
        Assert.False(listing.HoldsAnything("section2"));
    }

    [Fact]
    public void AnArchiveCutShortReadsAsNoListing()
    {
        var fixture = new Fixture(_root, noCourse: false, backupSettingsUnreadable: false);
        string archive = fixture.ArchiveTheCourse();
        byte[] whole = File.ReadAllBytes(archive);
        File.WriteAllBytes(archive, whole[..(whole.Length / 2)]);

        Assert.Null(RestoreSwap.ArchiveListing.Read(archive));
        Assert.Null(RestoreSwap.ArchiveListing.Read(Path.Combine(fixture.Place, "no such archive.zip")));
    }

    /// <summary>
    /// The unpacking record of a restore archived first carries archiveBegan,
    /// the moment rounded DOWN to the millisecond, and, for a course with
    /// Plantoir's add-on folder, leftOutOnPurpose (paths inside the course);
    /// a restore with no archive carries neither.
    /// </summary>
    [Fact]
    public void TheRecordOfAnArchivedRestoreSaysWhenTheArchiveBeganAndWhatItLeftOut()
    {
        var fixture = new Fixture(_root, noCourse: false, backupSettingsUnreadable: false);
        string plugin = Path.Combine(fixture.Courses, Code, ".obsidian", "plugins", "tikzjax");
        Fixture.Write(Path.Combine(plugin, "main.js"), "add-on\n");
        Fixture.Write(Path.Combine(plugin, ObsidianFigureAddOns.MarkerName), "marker\n");
        string archive = fixture.ArchiveTheCourse();
        // 0.9999 ms past a millisecond: rounded down, never up.
        DateTime began = new DateTime(2026, 12, 7, 10, 15, 0, 123, DateTimeKind.Utc).AddTicks(9_999);
        JsonObject? unpacking = null;
        var hooks = RestoreSwap.Hooks.Real with
        {
            Reached = step =>
            {
                if (step != "unpack") return;
                string record = Directory.GetFiles(Path.Combine(fixture.Courses, ".internal", RestoreSwap.RestoringName),
                    RestoreRecord.FileName, SearchOption.AllDirectories).Single();
                unpacking = JsonNode.Parse(File.ReadAllText(record))!.AsObject();
            },
        };

        CourseRestorer.RestoreWholeCourseFrom(fixture.Zip, Code, fixture.Courses, hooks, archivedFirst: archive, archiveBegan: began);

        Assert.NotNull(unpacking);
        Assert.Equal("2026-12-07T10:15:00.123Z", unpacking!["archiveBegan"]?.GetValue<string>());
        Assert.Equal(new[] { ".obsidian/plugins/tikzjax" },
            unpacking["leftOutOnPurpose"]!.AsArray().Select(node => node!.GetValue<string>()).ToArray());

        var second = new Fixture(_root, noCourse: false, backupSettingsUnreadable: false);
        JsonObject? plain = null;
        CourseRestorer.RestoreWholeCourseFrom(second.Zip, Code, second.Courses, RestoreSwap.Hooks.Real with
        {
            Reached = step =>
            {
                if (step != "unpack") return;
                plain = JsonNode.Parse(File.ReadAllText(Directory.GetFiles(Path.Combine(second.Courses, ".internal", RestoreSwap.RestoringName),
                    RestoreRecord.FileName, SearchOption.AllDirectories).Single()))!.AsObject();
            },
        });
        Assert.NotNull(plain);
        Assert.False(plain!.ContainsKey("archiveBegan"), "a restore with no archive says when an archive began");
        Assert.False(plain.ContainsKey("leftOutOnPurpose"), "a restore with no archive names what an archive left out");
    }

    /// <summary>
    /// Must-fail's refused-folder row: with the backups folder refusing a new
    /// folder (a deny entry of AddSubdirectory for this account, removed in
    /// teardown), what the archive does not hold cannot be kept: the restore
    /// still counts as done, and the set-aside copy, whole, and the done
    /// record stay in the staging folder; nothing is removed.
    /// </summary>
    [Fact]
    public void WhenTheNotInTheArchiveFolderIsRefusedNothingOfTheCopyIsRemoved()
    {
        var fixture = new Fixture(_root, noCourse: false, backupSettingsUnreadable: false);
        string archive = fixture.ArchiveTheCourse();
        File.WriteAllText(Path.Combine(fixture.Courses, Code, "index.md"), "LIVE front page, edited after the archive\n");
        var before = fixture.CourseFiles();
        string shelf = CourseArchiver.BackupsDirectory(fixture.Courses, Code);
        RestoreSwap.Restored restored;
        try
        {
            Denies.Lay(shelf, FileSystemRights.CreateDirectories, InheritanceFlags.None, PropagationFlags.None);
            restored = CourseRestorer.RestoreWholeCourseFrom(fixture.Zip, Code, fixture.Courses, RestoreSwap.Hooks.Real,
                archivedFirst: archive, archiveBegan: fixture.ArchiveBegan);
        }
        finally { Denies.RemoveEvery(_root); }

        Assert.True(restored.LeftTidyingForLater, "the restore says it tidied");
        Assert.Null(restored.KeptWhatTheArchiveMayNotHoldAt);
        Assert.Empty(KeptIn(fixture.Courses, RestoreSwap.NotInTheArchiveName(Code) + " "));
        string staging = Directory.GetDirectories(Path.Combine(fixture.Courses, ".internal", RestoreSwap.RestoringName)).Single();
        Assert.Equal(RestoreRecord.Done, RestoreRecord.Read(Path.Combine(staging, RestoreRecord.FileName))?.Phase);
        var aside = new SortedDictionary<string, string>(StringComparer.Ordinal);
        string asideFolder = Path.Combine(staging, RestoreSwap.AsideName);
        foreach (string file in Directory.EnumerateFiles(asideFolder, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 }))
            aside[Path.GetRelativePath(asideFolder, file).Replace('\\', '/')] = File.ReadAllText(file);
        AssertSameFiles(MovedAside(before), aside, "the set-aside copy, whole, in the staging folder");
    }

    // ---- The replay

    private void RunFaultCase(string name)
    {
        JsonObject faultCase = Whole["faultCases"]!.AsArray().First(row => row!["name"]!.GetValue<string>() == name)!.AsObject();
        var fault = faultCase["fault"] as JsonObject;
        if (fault is not null)
            foreach (var pair in fault)
                if (!FaultsLaid.Contains(pair.Key))
                    throw new InvalidOperationException("a fault this replay does not lay: " + pair.Key);
        foreach (var pair in faultCase)
            if (!KeysChecked.Contains(pair.Key))
                throw new InvalidOperationException("a key this replay does not check: " + pair.Key);

        bool noCourse = fault?["noCourse"]?.GetValue<bool>() == true;
        bool unreadable = fault?["backupSettingsUnreadable"]?.GetValue<bool>() == true;
        int failForward = fault?["failForward"]?.GetValue<int>() ?? 0;
        int failBack = fault?["failBack"]?.GetValue<int>() ?? 0;
        string? intruder = fault?["intruder"]?.GetValue<string>();

        string says = faultCase["says"]?.GetValue<string>() ?? "";
        if (says is not ("" or "leftAsItWas" or "backupSettingsUnreadable" or "stoppedPartWay+notInTheSidebar" or "leftAsItWas+newcomersKept"
                         or "leftAsItWasLocked" or "leftAsItWasFolderLocked" or "anotherRestoreUnderWay" or "the refusal"
                         or "backups.sharedMedia mediaNotPutBack"))
            throw new InvalidOperationException("a key this replay does not check: says " + says);
        string? trail = faultCase["trail"]?.GetValue<string>();
        if (trail is not (null or "course restore left as it was" or "course restore stopped part way"))
            throw new InvalidOperationException("a key this replay does not check: trail " + trail);

        var fixture = new Fixture(_root, noCourse, unreadable,
            smallBackupNoPicturesFound: fault?["smallBackupNoPicturesFound"]?.GetValue<bool>() == true);
        // deeperLeftOut: each path written into the live course before the archive (the mac's replay).
        var deeper = new SortedDictionary<string, string>(StringComparer.Ordinal);
        if (fault?["deeperLeftOut"] is JsonArray deeperPaths)
        {
            foreach (var node in deeperPaths)
            {
                string inside = node!.GetValue<string>();
                deeper[inside] = "left out by backups: " + inside + "\n";
                Fixture.Write(Path.Combine(fixture.Courses, Code, inside.Replace('/', Path.DirectorySeparatorChar)), deeper[inside]);
            }
        }
        var before = fixture.CourseFiles();
        // As the door runs it (the mac's replay): the course archived first when its folder is there. With no
        // archive over a folder that is there the engine keeps the old copy whole (keptFolders), and row 1's
        // kept: false is the door's restore, not that one (873-3b1).
        string? archivedFirst = Directory.Exists(Path.Combine(fixture.Courses, Code)) ? fixture.ArchiveTheCourse() : null;
        // heldByAnotherRestore: the hold taken through the engine's own function on a DEDICATED thread
        // (a mutex is re-entrant on the thread that owns it), let go on that thread after the case.
        using var anotherRestore = fault?["heldByAnotherRestore"]?.GetValue<bool>() == true
            ? new HoldOnAnotherThread(Code, fixture.Courses)
            : null;
        try
        {
            LayTheLocks(fault, Path.Combine(fixture.Courses, Code));
            ReplayAndCheck(faultCase, fixture, before, says, failForward, failBack, intruder, archivedFirst,
                refusedBeforeTheSwap: fault?["refusedBeforeTheSwap"]?.GetValue<bool>() == true);
            switch (faultCase["keptIn"]?.GetValue<string>())
            {
                case null:
                    break;
                case "notInTheArchive":
                    // Exactly the deeper paths, by their content, under the folder(s) named notInTheArchive and a space.
                    AssertSameFiles(deeper, KeptIn(fixture.Courses, RestoreSwap.NotInTheArchiveName(Code) + " "), "keptIn notInTheArchive");
                    break;
                case var other:
                    throw new InvalidOperationException("a key this replay does not check: keptIn " + other);
            }
            if (anotherRestore is not null)
                Assert.False(Directory.Exists(Path.Combine(fixture.Courses, ".internal", RestoreSwap.RestoringName)),
                    "a refused restore staged something");
        }
        finally
        {
            // Every deny entry the replay laid goes, whatever happened.
            Denies.RemoveEvery(_root);
        }
    }

    /// <summary>
    /// The contract's Mac words are chmod 0555 and the Finder's Locked; on
    /// Windows a lock is a deny entry for this account, never the read-only
    /// attribute (which a rename ignores, measured) and never ReferenceLock's
    /// own shape (its Unlock, run before the first move, would take it off):
    /// every folder entry here inherits to subfolders, so it is not that shape.
    /// </summary>
    private static void LayTheLocks(JsonObject? fault, string course)
    {
        if (fault is null) return;
        if (fault["readOnlyCourseFolder"]?.GetValue<bool>() == true)
        {
            // No entry may be added to the course folder or removed from it.
            Denies.Lay(course, FileSystemRights.WriteData | FileSystemRights.AppendData | FileSystemRights.DeleteSubdirectoriesAndFiles,
                InheritanceFlags.ContainerInherit, PropagationFlags.None);
            Denies.Lay(course, FileSystemRights.Delete,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.InheritOnly);
        }
        foreach (string key in new[] { "lockedAtTop", "readOnlyAtTop" })
        {
            if (fault[key]?.GetValue<string>() is not { } name) continue;
            // The item refuses its own Delete; the course folder refuses deleting a child whose own Delete is refused, so its siblings still move.
            Denies.Lay(Path.Combine(course, name.Replace('/', Path.DirectorySeparatorChar)), FileSystemRights.Delete, InheritanceFlags.None, PropagationFlags.None);
            Denies.Lay(course, FileSystemRights.DeleteSubdirectoriesAndFiles, InheritanceFlags.ContainerInherit, PropagationFlags.None);
        }
        if (fault["lockedInside"]?.GetValue<string>() is { } inside)
        {
            string deep = Path.Combine(course, inside.Replace('/', Path.DirectorySeparatorChar));
            Denies.Lay(deep, FileSystemRights.Delete, InheritanceFlags.None, PropagationFlags.None);
            Denies.Lay(Path.GetDirectoryName(deep)!, FileSystemRights.DeleteSubdirectoriesAndFiles, InheritanceFlags.ContainerInherit, PropagationFlags.None);
        }
    }

    private void ReplayAndCheck(JsonObject faultCase, Fixture fixture, SortedDictionary<string, string> before,
        string says, int failForward, int failBack, string? intruder, string? archivedFirst, bool refusedBeforeTheSwap)
    {
        var moves = new List<string>();
        int forward = 0;
        int back = 0;
        bool intruded = false;
        var hooks = new RestoreSwap.Hooks(
            (from, to) =>
            {
                bool goesAside = Path.GetFileName(Path.GetDirectoryName(to)) == RestoreSwap.AsideName;
                moves.Add(goesAside ? "out " + Path.GetFileName(from) : "in " + Path.GetFileName(to));
                forward++;
                // The mac's hooks: an intruder written into the course just before the first move in.
                // On Windows that move then meets an existing folder and fails, as a rename onto one does.
                if (!goesAside && intruder is not null && !intruded)
                {
                    intruded = true;
                    string intruding = Path.Combine(fixture.Courses, Code, intruder.Replace('/', Path.DirectorySeparatorChar));
                    Directory.CreateDirectory(Path.GetDirectoryName(intruding)!);
                    File.WriteAllText(intruding, "intruder\n");
                }
                if (forward == failForward) throw new IOException("a forward move the replay made fail");
                CourseRestorer.MoveEntry(from, to);
            },
            (from, to) =>
            {
                back++;
                if (back == failBack) throw new IOException("a move back the replay made fail");
                CourseRestorer.MoveEntry(from, to);
            });
        // refusedBeforeTheSwap: the one seam the engine asks immediately before the swapping record (sequence 13,
        // the mac's replay 91 to 95), given this restore's own staging folder; the replay's refusal is a throw.
        bool? seamSawItsOwnRecord = null;
        if (refusedBeforeTheSwap)
            hooks = hooks with
            {
                BeforeTheSwap = staging =>
                {
                    seamSawItsOwnRecord = File.Exists(Path.Combine(staging, RestoreRecord.FileName));
                    // As RefuseIfAnyApplies throws it: its line is written where it was asked, never by the engine (873-7b).
                    var refusal = new CourseRestorer.RestoreException(TheReplaysRefusal);
                    refusal.Data[WholeCourseRestoreTrail.Kind] = WholeCourseRestoreTrail.Refusal;
                    throw refusal;
                },
            };

        string? said = null;
        Exception? refusedWith = null;
        string trailPath = Path.Combine(_root, "trail " + Guid.NewGuid().ToString("N") + ".txt");
        ActivityTrail.SetCustomLogPathForTesting(trailPath);
        try
        {
            CourseRestorer.RestoreWholeCourseFrom(fixture.Zip, Code, fixture.Courses, hooks, archivedFirst: archivedFirst,
                archiveBegan: archivedFirst is null ? null : fixture.ArchiveBegan);
        }
        catch (CourseRestorer.RestoreException refused) { said = refused.Message; refusedWith = refused; }
        catch (SharedMediaProblem problem) { said = problem.Message; refusedWith = problem; }   // the pictures' own sentence keeps its kind (#912 W8a)
        finally { ActivityTrail.SetCustomLogPathForTesting(null); }

        // trail (873-7b): exactly one line of the event the case names, and never the other; none when it names none.
        string? trail = faultCase["trail"]?.GetValue<string>();
        string name = faultCase["name"]!.GetValue<string>();
        string[] trailLines = File.Exists(trailPath) ? File.ReadAllLines(trailPath) : [];
        int leftLines = trailLines.Count(line => line.Contains("did not go ahead, and the course was left as it was", StringComparison.Ordinal));
        int stoppedLines = trailLines.Count(line => line.Contains("a whole-course restore stopped part way", StringComparison.Ordinal));
        Assert.True(leftLines == (trail == "course restore left as it was" ? 1 : 0), $"{name}: {leftLines} 'left as it was' lines");
        Assert.True(stoppedLines == (trail == "course restore stopped part way" ? 1 : 0), $"{name}: {stoppedLines} 'stopped part way' lines");

        if (faultCase["expectMoves"] is JsonArray expectMoves)
            Assert.Equal(expectMoves.Select(move => move!.GetValue<string>()).ToList(), moves);

        if (faultCase["settingsInTheCourse"] is JsonNode settingsNode)
        {
            // The implementation review's I1: a course that is a mix never has its settings.
            bool settings = File.Exists(Path.Combine(fixture.Courses, Code, RestoreSwap.SettingsFileName));
            Assert.True(settingsNode.GetValue<bool>() == settings, $"settingsInTheCourse: expected {settingsNode.GetValue<bool>()}, found {settings}");
        }

        switch (faultCase["course"]?.GetValue<string>())
        {
            case "asItWas":
                AssertSameFiles(before, fixture.CourseFiles(), "the course as it was");
                break;
            case "theBackup":
                var expected = new SortedDictionary<string, string>(fixture.BackupFiles(), StringComparer.Ordinal);
                if (before.TryGetValue(".git/HEAD", out string? head)) expected[".git/HEAD"] = head;
                AssertSameFiles(expected, fixture.CourseFiles(), "the backup's course with .git where it was");
                break;
            case "mix":
                var now = fixture.CourseFiles();
                var theBackup = new SortedDictionary<string, string>(fixture.BackupFiles(), StringComparer.Ordinal);
                if (before.TryGetValue(".git/HEAD", out string? liveHead)) theBackup[".git/HEAD"] = liveHead;
                Assert.False(SameFiles(before, now), "a mix: the course is as it was");
                Assert.False(SameFiles(theBackup, now), "a mix: the course is the backup's");
                // Nothing lost: every original is in the course or in a kept folder, at its path inside the course.
                var kept = KeptFiles(fixture.Courses);
                foreach (var pair in before)
                {
                    bool inTheCourse = now.TryGetValue(pair.Key, out string? text) && text == pair.Value;
                    bool keptAside = kept.TryGetValue(pair.Key, out string? keptText) && keptText == pair.Value;
                    Assert.True(inTheCourse || keptAside, $"a mix: {pair.Key} is in neither the course nor a kept folder");
                }
                break;
            case null:
                break;
            case var other:
                throw new InvalidOperationException("a key this replay does not check: course " + other);
        }

        if (faultCase["kept"] is JsonNode keptNode)
        {
            string backups = CourseArchiver.BackupsDirectory(fixture.Courses, Code);
            bool kept = Directory.Exists(backups) && Directory.EnumerateDirectories(backups).Any();
            Assert.True(keptNode.GetValue<bool>() == kept, $"kept: expected {keptNode.GetValue<bool>()}, found {kept}");
            if (keptNode.GetValue<bool>() && intruder is not null)
            {
                // The newcomer itself, by its content, at its path inside the course, in the
                // newcomers' kept folder (keptFolders.names.newcomers): kept, never deleted.
                string newcomer = intruder.Replace('/', Path.DirectorySeparatorChar);
                bool newcomerKept = Directory.EnumerateDirectories(backups)
                    .Where(folder => Path.GetFileName(folder).StartsWith(RestoreSwap.NewcomersKeptName(Code) + " ", StringComparison.Ordinal))
                    .Select(folder => Path.Combine(folder, newcomer))
                    .Any(file => File.Exists(file) && File.ReadAllText(file) == "intruder\n");
                Assert.True(newcomerKept, $"the newcomer {intruder} is not in a '{RestoreSwap.NewcomersKeptName(Code)} <stamp>' folder");
            }
        }

        if (faultCase["staging"]?.GetValue<string>() == "removed")
        {
            string restoring = Path.Combine(fixture.Courses, ".internal", RestoreSwap.RestoringName);
            Assert.False(Directory.Exists(restoring) && Directory.EnumerateFileSystemEntries(restoring).Any(),
                "something was left in courses\\.internal\\restoring");
        }

        switch (says)
        {
            case "":
                Assert.True(said is null, "the restore said: " + said);
                break;
            case "leftAsItWas":
                Assert.NotNull(said);
                Assert.StartsWith(RestoreWholeCourseWording.LeftAsItWas(Code, ""), said, StringComparison.Ordinal);
                Assert.False(RestoreSwap.MentionsStaging(said), "the sentence names a staging folder: " + said);
                break;
            case "backupSettingsUnreadable":
                // What the Backups doors show (#912 night 1w): Russell's 2b under "This backup could not be opened.",
                // told apart by the failure's kind; the exception keeps the archive's sentence for Restore from Archived.
                Assert.NotNull(refusedWith);
                Assert.Equal((RestoreWholeCourseWording.BackupCouldNotBeOpenedTitle, RestoreWholeCourseWording.BackupSettingsUnreadable(Code)),
                    RestoreWholeCourseWording.AlertForARefusedRestore(Code, refusedWith!));
                Assert.Equal(CourseRestorer.ArchiveUnreadable(CourseRestorer.SettingsCouldNotBeRead), said);
                break;
            case "stoppedPartWay+notInTheSidebar":
                Assert.NotNull(said);
                Assert.StartsWith(StoppedPartWayUpToTheStamp(), said, StringComparison.Ordinal);
                Assert.Contains(RestoreWholeCourseWording.NotInTheSidebar(Code) + " " + RestoreWholeCourseWording.RestoreAgainToPutItRight(Code), said, StringComparison.Ordinal);
                break;
            case "leftAsItWas+newcomersKept":
                Assert.NotNull(said);
                Assert.StartsWith(RestoreWholeCourseWording.LeftAsItWas(Code, ""), said, StringComparison.Ordinal);
                Assert.Contains(NewcomersKeptUpToTheStamp(), said, StringComparison.Ordinal);
                break;
            case "leftAsItWasLocked":
                // The filled leftAsItWasLocked for the course and lockedName, a space, unlockIt.
                string lockedName = faultCase["lockedName"]!.GetValue<string>();
                Assert.Equal(Filled("leftAsItWasLocked", lockedName) + " " + Filled("unlockIt", ""), said);
                break;
            case "leftAsItWasFolderLocked":
                Assert.Equal(Filled("leftAsItWasFolderLocked", "") + " " + Filled("unlockIt", ""), said);
                break;
            case "anotherRestoreUnderWay":
                Assert.Equal(Filled("anotherRestoreUnderWay", ""), said);
                break;
            case "backups.sharedMedia mediaNotPutBack":
                // The contract's mediaNotPutBack (W3's SharedMediaWording), filled with the small backup.
                Assert.Equal(SharedMediaProblem.MediaNotPutBack(Path.GetFileName(fixture.Zip)).Message, said);
                Assert.Contains(WholeCourseRestoreTrail.Phrase(WholeCourseRestoreTrail.DidNotGoAhead.MediaNotPutBack),
                    string.Join("\n", trailLines), StringComparison.Ordinal);
                break;
            case "the refusal":
                Assert.Equal(TheReplaysRefusal, said);
                Assert.True(seamSawItsOwnRecord == true, "the seam was not given this restore's staging folder, its record written");
                break;
        }
    }

    /// <summary>
    /// Another restore's hold on a course: taken through the engine's own
    /// function on a dedicated thread, which holds it until disposed and lets
    /// go on that same thread (873-3).
    /// </summary>
    internal sealed class HoldOnAnotherThread : IDisposable
    {
        private readonly ManualResetEventSlim _taken = new();
        private readonly ManualResetEventSlim _letGo = new();
        private readonly Thread _thread;
        private Exception? _error;

        public HoldOnAnotherThread(string courseCode, string courses)
        {
            _thread = new Thread(() =>
            {
                try
                {
                    var hold = RestoreSwap.HoldTheCourse(courseCode, courses)
                        ?? throw new InvalidOperationException("the course was already held");
                    _taken.Set();
                    _letGo.Wait();
                    RestoreSwap.LetGo(hold);
                }
                catch (Exception error) { _error = error; _taken.Set(); }
            }) { IsBackground = true };
            _thread.Start();
            _taken.Wait();
            if (_error is not null) throw new InvalidOperationException("the hold was not taken", _error);
        }

        public void Dispose()
        {
            _letGo.Set();
            _thread.Join();
            _taken.Dispose();
            _letGo.Dispose();
        }
    }

    /// <summary>The deny entries a test lays for this account, and their removal, pass or fail.</summary>
    internal static class Denies
    {
        private static SecurityIdentifier Me => WindowsIdentity.GetCurrent().User!;

        public static void Lay(string path, FileSystemRights rights, InheritanceFlags inheritance, PropagationFlags propagation)
        {
            var rule = new FileSystemAccessRule(Me, rights, inheritance, propagation, AccessControlType.Deny);
            if (Directory.Exists(path))
            {
                var info = new DirectoryInfo(path);
                var security = info.GetAccessControl(AccessControlSections.Access);
                security.AddAccessRule(rule);
                info.SetAccessControl(security);
            }
            else
            {
                var info = new FileInfo(path);
                var security = info.GetAccessControl(AccessControlSections.Access);
                security.AddAccessRule(rule);
                info.SetAccessControl(security);
            }
        }

        /// <summary>Takes every explicit deny entry for this account off everything under <paramref name="root"/>, links not followed.</summary>
        public static void RemoveEvery(string root)
        {
            if (!Directory.Exists(root)) return;
            var pending = new Stack<string>();
            pending.Push(root);
            while (pending.Count > 0)
            {
                string folder = pending.Pop();
                RemoveFrom(new DirectoryInfo(folder));
                FileSystemInfo[] entries;
                try { entries = new DirectoryInfo(folder).GetFileSystemInfos("*", ReferenceLock.Unfiltered); }
                catch { continue; }
                foreach (var entry in entries)
                {
                    if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
                    if (entry is DirectoryInfo) pending.Push(entry.FullName);
                    else RemoveFrom(entry);
                }
            }
        }

        private static void RemoveFrom(FileSystemInfo entry)
        {
            try
            {
                FileSystemSecurity security = entry is DirectoryInfo folder
                    ? folder.GetAccessControl(AccessControlSections.Access)
                    : ((FileInfo)entry).GetAccessControl(AccessControlSections.Access);
                bool changed = false;
                foreach (FileSystemAccessRule rule in security.GetAccessRules(true, false, typeof(SecurityIdentifier)))
                {
                    if (rule.AccessControlType != AccessControlType.Deny || !rule.IdentityReference.Equals(Me)) continue;
                    security.RemoveAccessRuleSpecific(rule);
                    changed = true;
                }
                if (!changed) return;
                if (entry is DirectoryInfo directory) directory.SetAccessControl((DirectorySecurity)security);
                else ((FileInfo)entry).SetAccessControl((FileSecurity)security);
            }
            catch { /* gone already */ }
        }
    }

    private static bool SameFiles(IDictionary<string, string> expected, IDictionary<string, string> found) =>
        expected.Count == found.Count && expected.All(pair => found.TryGetValue(pair.Key, out var text) && text == pair.Value);

    private static void AssertSameFiles(IDictionary<string, string> expected, IDictionary<string, string> found, string what)
    {
        Assert.True(expected.Count == found.Count && expected.All(pair => found.TryGetValue(pair.Key, out var text) && text == pair.Value),
            $"{what}: expected [{string.Join("; ", expected.Select(pair => pair.Key + "=" + pair.Value.Trim()))}] " +
            $"found [{string.Join("; ", found.Select(pair => pair.Key + "=" + pair.Value.Trim()))}]");
    }

    /// <summary>The contract's <c>faultFixture</c>: a live ICS3U with .git, and a backup of it made as CourseArchiver makes one, outside courses\.</summary>
    private sealed class Fixture
    {
        public string Courses { get; }
        public string Zip { get; }

        /// <summary>The fixture's own folder, outside courses\ (the mac's rootURL): somewhere to make a file before it is moved in.</summary>
        public string Place { get; }
        private readonly string _source;

        /// <summary>
        /// <paramref name="smallBackupNoPicturesFound"/> makes the backup a REAL small backup of a
        /// course holding <c>Media/diagram.png</c>, written by the store into courses\_backups\ICS3U\,
        /// whose store's files\ folder is then emptied: none of its pictures can be found (faultFixture).
        /// </summary>
        public Fixture(string root, bool noCourse, bool backupSettingsUnreadable, bool smallBackupNoPicturesFound = false)
        {
            string place = Path.Combine(root, Guid.NewGuid().ToString("N"));
            Place = place;
            Courses = Path.Combine(place, "Teaching", "courses");
            Directory.CreateDirectory(Courses);
            _source = Path.Combine(place, "then", Code);
            WriteCourse(_source, "BACKUP");
            if (backupSettingsUnreadable) File.WriteAllText(Path.Combine(_source, "course_config.json"), "not settings");
            if (smallBackupNoPicturesFound)
            {
                Write(Path.Combine(_source, "Media", "diagram.png"), "BACKUP diagram\n");
                var store = new SharedMediaStore(Courses);
                Zip = store.WriteSmallBackup(_source, Code, "ICS3U_backup_2026-11-13_201500_menu-section1_shared-media.zip").ZipPath;
                Directory.Delete(store.FilesFolder, recursive: true);
                Directory.CreateDirectory(store.FilesFolder);
            }
            else
            {
                Zip = Path.Combine(place, "ICS3U backup.zip");
                CourseArchiver.ZipFolder(_source, Zip);
            }
            if (!noCourse)
            {
                string course = Path.Combine(Courses, Code);
                WriteCourse(course, "LIVE");
                Write(Path.Combine(course, ".git", "HEAD"), "ref: refs/heads/main\n");
            }
        }

        public SortedDictionary<string, string> CourseFiles() => FilesIn(Path.Combine(Courses, Code));

        /// <summary>The mac's <c>secondsBeforeTheStart</c>: how much older than the archive's start every file of the course is dated.</summary>
        public const int SecondsBeforeTheStart = 60;

        /// <summary>
        /// The course archived into courses\_backups\ICS3U\, as the door archives it before a restore
        /// (the mac's <c>archiveTheCourse</c>): every file of the course dated <see cref="SecondsBeforeTheStart"/>
        /// before the archive's start (made and changed), so the archive holds each as clearly older.
        /// </summary>
        /// <summary>The moment the last <see cref="ArchiveTheCourse"/> began, to the second (the mac's <c>began</c>), UTC.</summary>
        public DateTime ArchiveBegan { get; private set; }

        public string ArchiveTheCourse()
        {
            string course = Path.Combine(Courses, Code);
            string shelf = CourseArchiver.BackupsDirectory(Courses, Code);
            Directory.CreateDirectory(shelf);
            string archive = Path.Combine(shelf, "ICS3U_2026-11-14_031500.zip");
            DateTime now = DateTime.UtcNow;
            DateTime began = new(now.Year, now.Month, now.Day, now.Hour, now.Minute, now.Second, DateTimeKind.Utc);
            ArchiveBegan = began;
            DateTime older = began.AddSeconds(-SecondsBeforeTheStart);
            foreach (string file in Directory.EnumerateFiles(course, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 }))
            {
                File.SetCreationTimeUtc(file, older);
                File.SetLastWriteTimeUtc(file, older);
            }
            CourseArchiver.ZipFolder(course, archive);
            return archive;
        }

        public SortedDictionary<string, string> BackupFiles() => FilesIn(_source);

        private static SortedDictionary<string, string> FilesIn(string folder)
        {
            var files = new SortedDictionary<string, string>(StringComparer.Ordinal);
            if (!Directory.Exists(folder)) return files;
            foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
                files[Path.GetRelativePath(folder, file).Replace('\\', '/')] = File.ReadAllText(file);
            return files;
        }

        private static void WriteCourse(string folder, string tag)
        {
            Write(Path.Combine(folder, "course_config.json"), $"{{\"course_code\": \"{Code}\", \"tag\": \"{tag}\"}}");
            Write(Path.Combine(folder, ".obsidian", "app.json"), $"{{\"tag\": \"{tag}\"}}");
            Write(Path.Combine(folder, "Concepts", "Unit 1", "Concept 1.md"), tag + " concept\n");
            Write(Path.Combine(folder, "index.md"), tag + " front page\n");
            Write(Path.Combine(folder, "section1", "All Classes", "Unit 1, Day 1.md"), tag + " class\n");
        }

        public static void Write(string path, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text);
        }
    }
}
