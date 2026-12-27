using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Tools;
using Plantoir.Core.Models;

namespace Plantoir.UiTests;

/// <summary>
/// The New Course wizard's Create button, pressed in a running app.
///
/// <para><b>Why this suite exists at all.</b> Creating a course was proven
/// "underneath" long before it was proven through the interface: the
/// <c>setup.ps1</c> plus answer-pump path ran to completion through
/// <c>PtyDriver</c>, and the app carries <c>--auto-createcourse CODE</c>
/// (<c>MainWindow.RunAutomationHooks</c>), which reaches the same code by
/// calling <c>NewCourseDialog.AutoCreate</c> — and <c>AutoCreate</c> runs
/// <c>StartCreation()</c> from the dialog's <c>Opened</c> event, so the BUTTON
/// is never pressed. That gap was handoff item 35. **A later reader must not
/// "simplify" TheCreateButtonReallyMakesACourse into `--auto-createcourse`:
/// doing so deletes the only coverage of the button and leaves a test with the
/// same name that proves what was already proven.**</para>
///
/// <para><b>This was the first UI test that runs a LAUNCHER.</b> Why setup.ps1
/// was safe is in <c>documentation/12-windows-app.md</c> under "The flags the
/// app answers"; since bundle 11 other tests run preview and deploy too, and
/// what they owe is under "Driving the real interface". A scheduled deploy is
/// still never run from a test.</para>
///
/// <para>Serialised with the rest: one real application at a time.</para>
/// </summary>
[Collection("drives the real app")]
public class NewCourseWizardUiTests
{
    /// <summary>
    /// A course code the fixture folder does not already have, and which has
    /// no <c>support/example_content</c> payload — so Create takes the
    /// skeleton path (the wizard's <c>_startsFromSkeleton</c> ships ON) rather
    /// than copying a whole ready-made course. That is both the quicker run
    /// and the one most teachers get, since 38 codes have payloads and about
    /// 1,900 do not.
    /// </summary>
    private const string FreshCode = "MFM2P";

    /// <summary>
    /// How long Create is given. The whole thing took <b>16 seconds</b> when
    /// driven by hand on 2026-09-07 (Lenovo 20QES70500, Intel Core i5-8365U
    /// @ 1.60 GHz, 16 GB) — this is that with room for a machine under load,
    /// not an estimate. It is separate from <c>DrivenApp.Patience</c>, whose
    /// 30 seconds is for the interface catching up rather than for a launcher
    /// answering prompts at 600 ms of settle each.
    /// </summary>
    private static readonly TimeSpan LongEnoughToCreateACourse = TimeSpan.FromMinutes(4);

    // ---- 1. Can a teacher get into the wizard at all? ---------------------

    /// <summary>
    /// The button in the course list opens the wizard, and Create is not yet
    /// available.
    ///
    /// <para>`DrivenApp`'s constructor already waits for `addCourseButton` to
    /// EXIST — that is how it knows the working folder was accepted — but
    /// existing and opening something are different claims, and only the
    /// second is what a teacher does with it.</para>
    ///
    /// <para>The disabled state is <c>RefreshCreateEnabled</c>'s rule, which no
    /// unit test can see through a window: an empty code is not-ready-yet
    /// rather than an error, so the wizard opens with nothing said and nothing
    /// to press.</para>
    /// </summary>
    [UiFact]
    public void TheAddCourseButtonOpensTheWizardWithCreateNotYetAvailable()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth);
        OpenWizard(app);

        var create = app.Find("PrimaryButton", "the wizard's Create button");
        // Contract data since 2026-09-08: shared-rules.json -> wizard
        // .createCourseButton. This assertion earns its place for what it
        // alone can see — that the button is REACHABLE and that the label is
        // actually RENDERED, neither of which a contract test can — so it
        // compares against the contract rather than against a literal, which
        // is a copy that keeps passing after the product's words change.
        //
        // WizardWordingTests pins the same key in an ordinary [Fact], so the
        // label now has a gate on this side; that one pins the CONSTANT, this
        // one pins the button. See issue #119.
        Assert.Equal(Plantoir.Core.Models.WizardWording.CreateCourseButton, create.Name);
        Assert.False(create.IsEnabled, "Create was available before a code had been typed");

        // And there is a way out that is not the Create button.
        Assert.True(app.FindOrNull("CloseButton") is not null, "the wizard offered no Cancel");
    }

    // ---- 2. A greyed-out Create button is never a mystery -----------------

    /// <summary>
    /// Typing a code the folder already has explains itself beside the field,
    /// and Create stays unavailable.
    ///
    /// <para><b>What this does NOT re-prove.</b> Every case in
    /// <c>course-management.json</c> → <c>courseCode.problems</c> is already
    /// run against <c>CourseCodeValidator</c> by <c>ContractTests</c>; putting
    /// that sweep through a real window would re-prove a pure function slowly.
    /// What is new here is that the sentence REACHES the teacher — that it is
    /// rendered next to the box rather than computed and dropped — and that
    /// the button it explains really is still off.</para>
    ///
    /// <para>The expected sentence is computed by calling the same rule rather
    /// than copied out of the contract: a quoted copy, or a copy made by
    /// substituting a code into another case's sentence, is the one that keeps
    /// passing after the product's words change.</para>
    /// </summary>
    [UiFact]
    public void ADuplicateCodeIsExplainedBesideTheFieldAndCreateStaysUnavailable()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth);
        OpenWizard(app);
        PutCodeIn(app, CourseFixtures.Renamed);   // the folder already has this one

        string expected = CourseCodeValidator.Problem(
            CourseFixtures.Renamed,
            new[] { CourseFixtures.Renamed, CourseFixtures.NeverAsked })
            ?? throw new Xunit.Sdk.XunitException(
                "the fixture no longer produces a duplicate-code problem, so this test checks nothing");

        // The warning is collapsed until there is something to say, so the
        // wait is on the SENTENCE arriving rather than on the element.
        string lastSeen = "";
        var said = Retry.WhileFalse(() =>
        {
            var warning = app.FindOrNull("newCourseCodeWarning", TimeSpan.FromMilliseconds(400));
            lastSeen = warning is null ? "<not shown>" : (warning.Name ?? "");
            return lastSeen == expected;
        }, TimeSpan.FromSeconds(15), TimeSpan.FromMilliseconds(250));

        Assert.True(said.Result,
            $"the wizard never explained the duplicate code beside the field. Expected \"{expected}\", saw \"{lastSeen}\".");

        Assert.False(app.Find("PrimaryButton", "the wizard's Create button").IsEnabled,
            "Create was available for a course code that already exists");
    }

    // ---- 3. The button really makes a course ------------------------------

    /// <summary>
    /// The headline, and the whole reason handoff item 35 existed: press
    /// Create, and a course exists on disk and in the sidebar.
    ///
    /// <para>Note WHICH file proves what. <c>course_config.json</c> is written
    /// by the APP into the hidden staged folder before the launcher is started
    /// (<c>NewCourseCreator.CreateCourse</c>), and the folder is taken in at
    /// <c>courses/&lt;CODE&gt;</c> by one rename only once the run has finished
    /// (#899 Win-6), so its presence there proves the course landed. The
    /// content <c>setup.ps1</c> makes and the app does not (the section folder
    /// with its front page, and every shared folder the configuration named)
    /// proves it ran to the end.</para>
    /// </summary>
    [UiFact]
    public void TheCreateButtonReallyMakesACourse()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth);
        OpenWizard(app);
        PutCodeIn(app, FreshCode);

        var create = app.Find("PrimaryButton", "the wizard's Create button");
        Assert.True(Retry.WhileFalse(() => create.IsEnabled,
                                     TimeSpan.FromSeconds(15), TimeSpan.FromMilliseconds(250)).Result,
                    $"Create never became available for {FreshCode}");
        create.AsButton().Invoke();

        WaitForTheWorkToFinish(app);

        // On disk, in the temp working folder — never the teacher's own.
        string courseDir = Path.Combine(app.WorkspacePath, "courses", FreshCode);
        string configPath = Path.Combine(courseDir, "course_config.json");
        Assert.True(File.Exists(configPath), $"no course_config.json under {courseDir}");

        var written = JsonNode.Parse(File.ReadAllText(configPath))!;
        Assert.Equal(FreshCode, written["course_code"]!.ToString());
        // #739 item 1: the dialog WRITES the new-course default, untouched by
        // the teacher — read from the contract, not from the app's constant,
        // so a drift on either side fails here. This run's settings hold no
        // Account ID, so Create having been available at all is item 2: a
        // missing ID no longer refuses it.
        Assert.Equal(EndToEnd.Contract("app-rules.json")["publishingDestinations"]!["newCourseDefault"]!.ToString(),
                     written["deploy_target"]?.ToString());

        Assert.True(Directory.Exists(Path.Combine(courseDir, "section1")),
                    "the launcher never made section1 — the app's own configuration file is all that exists");
        Assert.True(File.Exists(Path.Combine(courseDir, "section1", "index.md")),
                    "section1 has no front page, so setup.ps1 did not finish");

        // Read from the configuration rather than from a list typed here: the
        // folders come from MFM2P's skeleton, and pinning their names would
        // fail the day the skeleton is regenerated, about a feature that had
        // not changed.
        foreach (JsonNode? folder in written["shared_folders"]!.AsArray())
        {
            string name = folder!.ToString();
            Assert.True(Directory.Exists(Path.Combine(courseDir, name)),
                        $"the configuration names a shared folder \"{name}\" that was never made");
        }

        // Cancel is gone, which is FinishProgress emptying CloseButtonText —
        // the affirmative button becoming usable again is already what
        // WaitForTheWorkToFinish waited for, so it is not re-asserted here.
        // (Asserting the button's LABEL would prove nothing either way:
        // BeginProgress renames it to "Close" the instant Create is pressed.)
        // This does lean on the ContentDialog template dropping a button whose
        // text is empty rather than showing a blank one — true today, and the
        // thing to suspect first if this line ever fails on its own.
        app.AssertAbsent("CloseButton", "Cancel, after the course had been made");

        create.AsButton().Invoke();

        // And the course list caught up: closing the wizard reloads the
        // workspace and selects what was just made (SidebarPane.OpenNewCourseWizard).
        Assert.True(Retry.WhileNull(() => app.FindOrNull("sidebar-" + FreshCode, TimeSpan.FromSeconds(1)),
                                    TimeSpan.FromSeconds(20), TimeSpan.FromMilliseconds(250)).Result is not null,
                    $"{FreshCode} was made on disk but never appeared in the course list");
        // Opened, with its Section 1 selected (#1165, ruling 211.13).
        Assert.True(Retry.WhileFalse(() => app.FindOrNull("sidebar-" + FreshCode + "-section1", TimeSpan.FromSeconds(1)) is { } row
                                           && !row.IsOffscreen && row.Patterns.SelectionItem.Pattern.IsSelected.ValueOrDefault,
                                     TimeSpan.FromSeconds(20), TimeSpan.FromMilliseconds(250)).Result,
                    $"Section 1 of {FreshCode} is not selected in the course list");
    }

    // ---- 4. Declining the ready-made pages (GitHub issues #250, #349) -------

    /// <summary>The wizard's half of shared-rules.json, read rather than retyped.</summary>
    private static JsonNode WizardContract =>
        JsonNode.Parse(File.ReadAllText(
            Path.Combine(AppContext.BaseDirectory, "contracts", "shared-rules.json")))!["wizard"]!;

    /// <summary>
    /// ICS4U has ready-made pages. Turning them DOWN must offer the subject's
    /// skeleton — the toggle every one of the 38 payload codes hid until #250
    /// — rendered with its label and the caption written for a DECLINED
    /// payload (the other caption's "There is no ready-made course for this
    /// code" would be false one question after offering one).
    /// </summary>
    [UiFact]
    public void ADeclinedPayloadOffersTheSubjectsSkeleton()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth);
        OpenWizard(app);
        PutCodeIn(app, "ICS4U");
        TurnOff(app, "prepopulateToggle", "the pre-populate toggle");

        app.Find("skeletonToggle", "the skeleton toggle offered once the ready-made pages are declined");
        // computer-science reads "a computer studies": no proper noun, a consonant sound.
        Assert.Equal("Start from a computer studies skeleton",
            app.Find("skeletonToggleLabel", "the skeleton toggle's label").Name);
        Assert.Equal(WizardContract["skeletonToggleCaptionWhenExampleContentIsDeclined"]!.ToString(),
            app.Find("skeletonToggleCaptionWhenExampleContentIsDeclined", "the declined-payload caption").Name);
    }

    /// <summary>
    /// #986 f: the one folder that counts for marks is greyed only while the
    /// coverage map is on, and the Marks list shows it the moment a switch
    /// moves; a second folder ticked frees the first.
    /// </summary>
    [UiFact]
    public void TheMarksListFollowsTheCurriculumSwitchesAndItsOwnTicks()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth);
        OpenWizard(app);
        PutCodeIn(app, "ICS4U");
        TurnOff(app, "prepopulateToggle", "the pre-populate toggle");
        TickIsLive(app, "Tasks", false, "the only folder that counts, with the map on");

        TurnOff(app, "curriculumCoverageToggle", "the coverage map switch");
        TickIsLive(app, "Tasks", true, "the map is off");
        TurnOn(app, "curriculumCoverageToggle", "the coverage map switch");
        TickIsLive(app, "Tasks", false, "the map is on again");
        TurnOff(app, "curriculumToggle", "the curriculum pages switch");
        TickIsLive(app, "Tasks", true, "the curriculum pages are off");
        TurnOn(app, "curriculumToggle", "the curriculum pages switch");
        TurnOn(app, "curriculumCoverageToggle", "the coverage map switch");
        TickIsLive(app, "Tasks", false, "both are on again");

        // The rows of one list: a second folder ticked frees the first, and unticked greys it.
        app.Find($"member:{GradedFolderRule.ListTitle}:Projects", "the Projects tick").AsCheckBox().Toggle();
        TickIsLive(app, "Tasks", true, "Projects counts as well");
        app.Find($"member:{GradedFolderRule.ListTitle}:Projects", "the Projects tick").AsCheckBox().Toggle();
        TickIsLive(app, "Tasks", false, "Projects no longer counts");
        Assert.Equal("Why Tasks cannot be unticked", MarksInfoButton(app)?.Name);
    }

    /// <summary>Whether a folder's tick in the Marks list can be pressed, once the list has been drawn again.</summary>
    private static void TickIsLive(DrivenApp app, string folder, bool live, string when) =>
        Assert.True(Retry.WhileFalse(() => app.FindOrNull($"member:{GradedFolderRule.ListTitle}:{folder}", TimeSpan.Zero)?.IsEnabled == live,
                                     TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(100), ignoreException: true).Result,
                    $"{when}, and the {folder} tick is {(live ? "still greyed" : "not greyed")}");

    /// <summary>The info button beside a greyed tick, by the word only that button uses: a folder list's own says "removed".</summary>
    private static AutomationElement? MarksInfoButton(DrivenApp app) =>
        app.Window.FindAllDescendants(cf => cf.ByAutomationId("blockedReason:Tasks"))
           .FirstOrDefault(button => button.Name.EndsWith("unticked", StringComparison.Ordinal));

    /// <summary>
    /// Declining the ready-made pages AND the skeleton: the course starts
    /// empty, and the note says so WITHOUT "isn't available for this course
    /// code yet" — found by its own automation id, which is why it has one.
    /// </summary>
    [UiFact]
    public void TheNoStartingContentNoteIsRendered()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth);
        OpenWizard(app);
        PutCodeIn(app, "ICS4U");
        TurnOff(app, "prepopulateToggle", "the pre-populate toggle");
        TurnOff(app, "skeletonToggle", "the skeleton toggle");

        Assert.Equal(WizardContract["noStartingContentNote"]!.ToString(),
            app.Find("noStartingContentNote", "the note for a course starting with nothing at all").Name);
        app.AssertAbsent("noExampleContentNote", "the no-example-content note", TimeSpan.FromSeconds(1));
    }

    /// <summary>
    /// MCMPR11 — British Columbia's one payload — falls to the GENERAL family,
    /// whose own label "This Course" rendered "Start from a this course
    /// skeleton". It reads its own sentence.
    /// </summary>
    [UiFact]
    public void AGeneralFamilyCodeReadsItsOwnLabel()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth);
        OpenWizard(app);
        PutCodeIn(app, "MCMPR11");
        TurnOff(app, "prepopulateToggle", "the pre-populate toggle");

        Assert.Equal(WizardContract["skeletonToggleLabelForAGeneralSkeleton"]!.ToString(),
            app.Find("skeletonToggleLabel", "the skeleton toggle's label").Name);
    }

    /// <summary>
    /// #349: the article follows the SOUND and English keeps its capital.
    /// ENG1D has no ready-made pages, so the toggle is there from the start;
    /// the expected sentence is the contract's own case for the english family.
    /// </summary>
    [UiFact]
    public void TheArticleFollowsTheSound()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth);
        OpenWizard(app);
        PutCodeIn(app, "ENG1D");

        string expected = WizardContract["skeletonToggleLabelSubject"]!["cases"]!.AsArray()
            .Single(c => c!["family"]!.ToString() == "english")!["expect"]!.ToString();
        Assert.Equal(expected, app.Find("skeletonToggleLabel", "the skeleton toggle's label").Name);
    }

    /// <summary>Turn a toggle off through its Toggle pattern, and wait for it to report off.</summary>
    private static void TurnOff(DrivenApp app, string automationId, string describedAs)
    {
        var toggle = app.Find(automationId, describedAs);
        var pattern = toggle.Patterns.Toggle.Pattern;
        if (pattern.ToggleState.Value == ToggleState.On) pattern.Toggle();
        Assert.True(Retry.WhileFalse(() => pattern.ToggleState.Value == ToggleState.Off,
                                     TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(200)).Result,
                    $"{describedAs} never turned off");
    }

    private static void TurnOn(DrivenApp app, string automationId, string describedAs)
    {
        Assert.True(Retry.WhileFalse(() => app.Find(automationId, describedAs).IsEnabled, TimeSpan.FromSeconds(10)).Result, $"{describedAs} stayed greyed");
        var pattern = app.Find(automationId, describedAs).Patterns.Toggle.Pattern;
        if (pattern.ToggleState.Value == ToggleState.Off) pattern.Toggle();
        Assert.True(Retry.WhileFalse(() => pattern.ToggleState.Value == ToggleState.On, TimeSpan.FromSeconds(10)).Result, $"{describedAs} never turned on");
    }

    /// <summary>
    /// "Did you mean ICS2O, with the letter O?" (#1019): offered under the code
    /// box, changing nothing until its button is pressed; pressed, the code is
    /// in the box, the box has the keyboard and the offer is gone. It follows
    /// the province, and typing on takes it away.
    /// </summary>
    [UiFact]
    public void ACodeThatLooksLikeASlipIsOfferedCorrected()
    {
        JsonNode rules = EndToEnd.Contract("course-management.json")["courseCode"]!["didYouMean"]!;
        using var app = new DrivenApp(CourseFixtures.WriteBoth);
        OpenWizard(app);
        AutomationElement Box() => app.Find("newCourseCodeBox", "the course-code picker")
            .FindFirstDescendant(cf => cf.ByControlType(ControlType.Edit))!;
        AutomationElement OfferOf(string typed)
        {
            JsonNode said = rules["cases"]!.AsArray().First(c => c!["typed"]!.ToString() == typed && c["province"]!.ToString() == "ON")!;
            Assert.True(Retry.WhileFalse(() => app.FindOrNull("courseCodeDidYouMean", TimeSpan.Zero)?.Name == said["expectSentence"]!.ToString()
                                               && app.FindOrNull("useTheCodeMeantButton", TimeSpan.Zero)?.Name == said["expectButton"]!.ToString(),
                                         TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(100), ignoreException: true).Result,
                        $"{typed} was never offered corrected");
            return app.Find("useTheCodeMeantButton", "the button that uses the code meant");
        }
        void NothingIsOffered(string when) =>
            Assert.True(Retry.WhileFalse(() => app.FindOrNull("useTheCodeMeantButton", TimeSpan.Zero) is null,
                                         TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(100)).Result, $"{when}, and the offer is still there");

        PutCodeIn(app, "MPMID");
        OfferOf("MPMID");
        PutCodeIn(app, "MPMIDX");
        NothingIsOffered("typed on");

        PutCodeIn(app, "ICS20");
        OfferOf("ICS20");
        app.Find("newCourseProvinceBox", "the province").AsComboBox().Select(1);
        NothingIsOffered("British Columbia chosen");
        app.Find("newCourseProvinceBox", "the province").AsComboBox().Select(0);
        AutomationElement use = OfferOf("ICS20");
        Assert.Equal("ICS20", Box().Patterns.Value.Pattern.Value.Value);
        Assert.True(use.BoundingRectangle.Top >= Box().BoundingRectangle.Bottom, "the offer is not under the code box");

        use.AsButton().Invoke();
        Assert.True(Retry.WhileFalse(() => Box().Patterns.Value.Pattern.Value.Value == "ICS2O",
                                     TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(100)).Result, "the code meant never reached the box");
        NothingIsOffered("used");
        Assert.True(Retry.WhileFalse(() => Box().Properties.HasKeyboardFocus.ValueOrDefault,
                                     TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(100)).Result, "the code box does not have the keyboard");
    }

    /// <summary>
    /// #1176: every part below the code is greyed until a code is typed, and
    /// again once the box is emptied; the province and the code never are.
    /// </summary>
    [UiFact]
    public void WhatIsBelowTheCodeIsGreyedUntilACodeIsTyped()
    {
        string[] below = ["clubToggle", "newCourseNameBox", "newCourseSectionsBox", "newCourseColourScheme",
                          "lcsTerminologyToggle", "structureDisclosure", "footerEditor", "advancedDisclosure"];
        using var app = new DrivenApp(CourseFixtures.WriteBoth);
        OpenWizard(app);
        void AllAre(bool live, string when)
        {
            foreach (string id in below)
                Assert.True(Retry.WhileFalse(() => app.Find(id, id).IsEnabled == live, TimeSpan.FromSeconds(10)).Result,
                            $"{when}: {id} is {(live ? "greyed" : "live")}");
            Assert.True(app.Find("newCourseCodeBox", "the course-code picker").IsEnabled, $"{when}: the code box is greyed");
        }

        AllAre(live: false, "just opened");
        PutCodeIn(app, "MFM2P");
        AllAre(live: true, "with a code");
        PutCodeIn(app, "");
        AllAre(live: false, "with the code taken out");
    }

    /// <summary>Advanced is folded when the wizard opens, and folds down to Language and region, as on the Mac.</summary>
    [UiFact]
    public void AdvancedFoldsDownToLanguageAndRegion()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth);
        OpenWizard(app);
        PutCodeIn(app, "MFM2P");   // greyed until there is a code (#1176)
        var advanced = app.Find("advancedDisclosure", "Advanced").Patterns.ExpandCollapse.Pattern;
        Assert.Equal(ExpandCollapseState.Collapsed, advanced.ExpandCollapseState.Value);
        app.AssertAbsent("newCourseLocalePicker", "Language and region, with Advanced folded");
        advanced.Expand();
        Assert.Equal(CourseSettingsWording.LocaleLabel, app.Find("newCourseLocalePicker", "Language and region").Name);
    }

    /// <summary>
    /// #920: the terminology switch says the contract's words and nothing
    /// else, moves the lists a teacher sees, and never puts a curriculum
    /// folder into a club. Grove Colours is offered once.
    /// </summary>
    [UiFact]
    public void TheGroveSwitchStandsAloneAndNeverGivesAClubACurriculumFolder()
    {
        const string toggle = "lcsTerminologyToggle";
        const string described = "the terminology switch";
        using var app = new DrivenApp(CourseFixtures.WriteBoth);
        OpenWizard(app);

        // Greyed until there is a code (#1176); its skeleton declined, so the
        // lists are the wizard's own.
        PutCodeIn(app, "MFM2P");
        TurnOff(app, "skeletonToggle", "the skeleton toggle");

        string label = WizardContract["terminologySwitchLabel"]!.ToString();
        Assert.Equal(label, app.Find(toggle, described).Name.Trim());
        List<string> said = DrivenApp.TextsUnder(app.Window);
        Assert.Contains(label, said);
        Assert.DoesNotContain(said, text => text.Contains("Grove Time", StringComparison.Ordinal));
        app.Find("structureDisclosure", "Folders and files").Patterns.ExpandCollapse.Pattern.Expand();
        ListHolds(app, "Shared folders", ["Ontario Curriculum"], ["College Board Curriculum"], "a new course");

        TurnOn(app, toggle, described);
        ListHolds(app, "Shared folders", ["Ontario Curriculum", "College Board Curriculum"], [], "the switch on");
        ListHolds(app, "Shared files", ["Grove Time", "SIC Drop-In Sessions"], ["Extra Help"], "the switch on");

        TurnOn(app, "clubToggle", "This is a club");
        ListHolds(app, "Shared folders", ["Concepts"], ["Ontario Curriculum", "College Board Curriculum"], "a club");
        TurnOff(app, toggle, described);
        ListHolds(app, "Shared files", ["Extra Help"], ["Grove Time"], "a club, the switch off");
        ListHolds(app, "Shared folders", ["Concepts"], ["Ontario Curriculum", "College Board Curriculum"], "a club, the switch off");
        TurnOn(app, toggle, described);
        ListHolds(app, "Shared files", ["Grove Time"], ["Extra Help"], "a club, the switch on");
        ListHolds(app, "Shared folders", ["Concepts"], ["Ontario Curriculum", "College Board Curriculum"], "a club, the switch on");

        var schemes = app.Find("newCourseColourScheme", "Colour scheme").AsComboBox();
        Assert.Single(schemes.Items, item => item.Name == "Grove Colours");
        schemes.Collapse();
    }

    /// <summary>What one folder or file list shows, once it has been drawn again.</summary>
    private static void ListHolds(DrivenApp app, string title, string[] present, string[] absent, string when)
    {
        List<string> shown = [];
        Assert.True(Retry.WhileFalse(() =>
        {
            shown = DrivenApp.TextsUnder(app.Find("list:" + title, title));
            return present.All(shown.Contains) && !absent.Any(shown.Contains);
        }, TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(200), ignoreException: true).Result,
        $"{when}: {title} shows {string.Join(", ", shown)}");
    }

    /// <summary>
    /// Round 43 ruling 84: a code never fills in the name. The empty box shows
    /// the code's title, or a club's own code, as its placeholder, and follows
    /// the code; a suggested name goes when the code changes, a typed one stays;
    /// and a club made with no name has none in its file.
    /// </summary>
    [UiFact]
    public void TheNameStaysEmptyWithAPlaceholderThatFollowsTheCode()
    {
        const string name = "newCourseNameBox";
        using var app = new DrivenApp(CourseFixtures.WriteBoth);
        OpenWizard(app);
        PutCodeIn(app, "ICS3U");
        CourseSettingsAutosaveUiTests.IsEmptyAndHints(app, name, "Intro to Comp Sci", "with ICS3U typed");

        const string suggested = "Introduction to Computer Science, Grade 11, U";
        var button = Retry.WhileNull(() => app.Window.FindFirstDescendant(cf => cf.ByControlType(ControlType.Button).And(cf.ByName(suggested))),
                                     TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(200)).Result;
        Assert.True(button is not null, "the suggested name's button never came");
        button!.AsButton().Invoke();
        Assert.True(Retry.WhileFalse(() => app.Find(name, "the name box").AsTextBox().Text == suggested, TimeSpan.FromSeconds(10)).Result, "the suggested name was not filled in");

        PutCodeIn(app, "MFM2P");
        CourseSettingsAutosaveUiTests.IsEmptyAndHints(app, name, "Foundations of Math", "with the code changed to MFM2P");

        app.Find(name, "the name box").Patterns.Value.Pattern.SetValue("My own name");
        PutCodeIn(app, "CHESS");
        Assert.True(Retry.WhileNull(() => app.FindOrNull("clubToggle", TimeSpan.Zero) is { } box
                                          && box.Patterns.Toggle.Pattern.ToggleState.Value == ToggleState.On ? box : null, TimeSpan.FromSeconds(10)).Result is not null,
                    "CHESS never ticked the club box");
        Assert.Equal("My own name", app.Find(name, "the name box").AsTextBox().Text);
        app.Find(name, "the name box").Patterns.Value.Pattern.SetValue("");
        CourseSettingsAutosaveUiTests.IsEmptyAndHints(app, name, "CHESS", "with a club's code");

        var create = app.Find("PrimaryButton", "the wizard's Create button");
        Assert.True(Retry.WhileFalse(() => create.IsEnabled, TimeSpan.FromSeconds(15), TimeSpan.FromMilliseconds(250)).Result, "Create never became available");
        create.AsButton().Invoke();
        WaitForTheWorkToFinish(app);
        var made = JsonNode.Parse(File.ReadAllText(Path.Combine(app.WorkspacePath, "courses", "CHESS", "course_config.json")))!;
        Assert.Equal("", made["course_name"]?.ToString());
    }

    /// <summary>#1131: the course made has the name the box shows after an Undo inside it.</summary>
    [UiFact]
    public void ANameUndoneInTheBoxIsTheNameTheCourseHas()
    {
        const string name = "newCourseNameBox";
        using var app = new DrivenApp(CourseFixtures.WriteBoth);
        OpenWizard(app);
        PutCodeIn(app, "CHESS");
        CourseSettingsAutosaveUiTests.TypeInTwoSteps(app, name, "Chess", " Club");
        CourseSettingsAutosaveUiTests.Control(FlaUI.Core.WindowsAPI.VirtualKeyShort.KEY_Z);
        CourseSettingsAutosaveUiTests.Reads(app, name, "Chess", "after Ctrl+Z");

        var create = app.Find("PrimaryButton", "the wizard's Create button");
        Assert.True(Retry.WhileFalse(() => create.IsEnabled, TimeSpan.FromSeconds(15), TimeSpan.FromMilliseconds(250)).Result, "Create never became available");
        create.AsButton().Invoke();
        WaitForTheWorkToFinish(app);
        var made = JsonNode.Parse(File.ReadAllText(Path.Combine(app.WorkspacePath, "courses", "CHESS", "course_config.json")))!;
        Assert.Equal("Chess", made["course_name"]?.ToString());
    }

    /// <summary>
    /// Escape is never trapped (#491 item 1): the wizard opens with the cursor
    /// in Course code (the mac's order), typing draws the list, the first
    /// Escape closes only the list, and the next closes the wizard — which,
    /// measured before the fix, no Escape could do. See CopyAPageEscapeUiTests
    /// for why each press brings the app to the front first.
    /// </summary>
    [UiFact]
    public void EscapeClosesTheCodeListThenTheWizard()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth);
        OpenWizard(app);
        var box = app.Find("newCourseCodeBox", "the course-code picker");
        var edit = Retry.WhileNull(() => box.FindFirstDescendant(cf => cf.ByControlType(ControlType.Edit)),
                                   TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(200)).Result!;
        Assert.True(Retry.WhileFalse(() => edit.Properties.HasKeyboardFocus.ValueOrDefault, TimeSpan.FromSeconds(5),
                                     TimeSpan.FromMilliseconds(200)).Result,
                    "the wizard did not open with the cursor in Course code");
        Assert.False(CopyAPageEscapeUiTests.ListIsDrawn(app), "the code list was drawn before anything was typed");

        // The cursor is already in Course code (asserted above); the click
        // only puts the app in front for the typing. On a 1920 x 1080 screen
        // at 150% the harness's window is short and the box can sit below
        // its edge (measured 2026-10-15: "TextBox is off screen", twice), so
        // there the app is brought forward without the click.
        if (edit.IsOffscreen) app.BringToFront();
        else app.ClickMiddleOf(edit);
        FlaUI.Core.Input.Keyboard.Type("MFM");
        Assert.True(Retry.WhileFalse(() => CopyAPageEscapeUiTests.ListIsDrawn(app), TimeSpan.FromSeconds(5),
                                     TimeSpan.FromMilliseconds(200)).Result, "typing a code drew no list");

        CopyAPageEscapeUiTests.PressEscape(app);
        Assert.False(CopyAPageEscapeUiTests.ListIsDrawn(app), "the first Escape left the code list drawn");
        Assert.NotNull(app.FindOrNull("newCourseDialog", TimeSpan.FromSeconds(1)));

        CopyAPageEscapeUiTests.PressEscape(app);
        Assert.True(Retry.WhileFalse(() => app.FindOrNull("newCourseDialog", TimeSpan.FromMilliseconds(300)) is null,
                                     TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(200)).Result,
                    "Escape with no list drawn did not close the wizard (the code field trapped it)");
    }

    /// <summary>
    /// #838, ruling 257.1: the code typed is one already here, so the list
    /// closes and the sentence that says so can be seen; it opens again when
    /// the code is changed.
    /// </summary>
    [UiFact]
    public void TheCodeListClosesWhenTheCodeTypedIsAlreadyHere()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth);
        OpenWizard(app);
        AutomationElement edit = Retry.WhileNull(() => app.Find("newCourseCodeBox", "the course-code picker").FindFirstDescendant(cf => cf.ByControlType(ControlType.Edit)),
                                                 TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(200)).Result!;
        Assert.True(Retry.WhileFalse(() => edit.Properties.HasKeyboardFocus.ValueOrDefault, TimeSpan.FromSeconds(5),
                                     TimeSpan.FromMilliseconds(200)).Result, "the wizard did not open with the cursor in Course code");
        bool TheListBecomes(bool drawn) => Retry.WhileFalse(() => CopyAPageEscapeUiTests.ListIsDrawn(app) == drawn,
                                                            TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(100)).Result;
        CopyAPageEscapeUiTests.Front(app);
        FlaUI.Core.Input.Keyboard.Type(CourseFixtures.Renamed[..^1]);
        Assert.True(TheListBecomes(drawn: true), "typing part of a code drew no list, so this test checks nothing");

        FlaUI.Core.Input.Keyboard.Type(CourseFixtures.Renamed[^1..]);
        Assert.True(Retry.WhileFalse(() => app.FindOrNull("newCourseCodeWarning", TimeSpan.Zero)?.Name == CourseCodeValidator.AlreadyExists(CourseFixtures.Renamed),
                                     TimeSpan.FromSeconds(15), TimeSpan.FromMilliseconds(100), ignoreException: true).Result, "the code was never refused as one already here");
        Assert.True(TheListBecomes(drawn: false), "the list lies over the sentence that says why the code is refused");

        FlaUI.Core.Input.Keyboard.Type(FlaUI.Core.WindowsAPI.VirtualKeyShort.BACK);
        Assert.True(TheListBecomes(drawn: true), "the list did not open again once the code was changed");
    }

    // ---- Driving the wizard -----------------------------------------------

    /// <summary>Press the button in the course list and wait for the wizard.</summary>
    internal static AutomationElement OpenWizard(DrivenApp app)
    {
        // Invoked rather than clicked: a physical click can land while
        // something else briefly holds the foreground, and this button offers
        // Invoke, so there is no reason to take that risk. (The sidebar's
        // course entries are the exception — they act on TreeView.ItemInvoked,
        // which only a mouse raises; see DrivenApp.SelectCourse.)
        app.Find("addCourseButton", "the button that adds a course").AsButton().Invoke();

        var wizard = Retry.WhileNull(() => app.FindOrNull("newCourseDialog", TimeSpan.FromSeconds(1)),
                                     TimeSpan.FromSeconds(20), TimeSpan.FromMilliseconds(250)).Result;
        Assert.True(wizard is not null, "pressing the add-course button opened no wizard");
        return wizard!;
    }

    /// <summary>
    /// Put a course code into the picker the way a teacher's typing would.
    ///
    /// <para>The value goes into the AutoSuggestBox's inner Edit, not into the
    /// box itself: UIA offers ValuePattern on the text control inside, and the
    /// wizard's whole form hangs off that box's <c>TextChanged</c>. Measured
    /// on 2026-09-07 rather than assumed — setting the Edit really does raise
    /// it, and the name suggestions appear, so the code that follows can rely
    /// on the same refreshes a teacher gets.</para>
    ///
    /// <para><b>Not keystrokes.</b> This suite has already paid for that once:
    /// a keystroke goes to whatever holds the foreground, and an earlier
    /// version of <c>SpecialFoldersHelpUiTests</c> failed a DIFFERENT test each
    /// run for a reason unrelated to what that test checked.</para>
    /// </summary>
    internal static void PutCodeIn(DrivenApp app, string code)
    {
        var box = app.Find("newCourseCodeBox", "the course-code picker");
        var edit = Retry.WhileNull(() => box.FindFirstDescendant(cf => cf.ByControlType(ControlType.Edit)),
                                   TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(200)).Result;
        Assert.True(edit is not null, "the course-code picker has no text control inside it");
        edit!.Patterns.Value.Pattern.SetValue(code);

        // Wait for the box to REPORT the code back before going on. Every
        // later assertion is about something downstream of this, and a race
        // here would fail them saying something untrue about the product.
        Assert.True(Retry.WhileFalse(() => (edit.Patterns.Value.Pattern.Value.Value ?? "") == code,
                                     TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(200)).Result,
                    $"the course-code picker never took \"{code}\"");
    }

    /// <summary>
    /// Wait for the wizard's progress view to reach an ending, and say what
    /// went wrong in the language the teacher was given if it is the wrong one.
    ///
    /// <para>"Done" is <c>TaskProgressView</c>'s own word for a launcher that
    /// exited zero. A bare timeout here would report "never found
    /// taskPhaseLabel", which is a sentence about the test rather than about
    /// the failure, so the app's own explanation and the tail of its console
    /// are pulled into the message instead.</para>
    /// </summary>
    internal static void WaitForTheWorkToFinish(DrivenApp app)
    {
        // Wait for the work to have STARTED before waiting for it to end.
        // Without this the next wait is racy in the direction that lies:
        // InvokePattern.Invoke is asynchronous by contract, so a first poll of
        // IsEnabled can still see the TRUE that Create had before
        // BeginProgress disabled it — and the test would then fail complaining
        // about the ending rather than about a click that had not landed.
        // The progress view only exists once BeginProgress has swapped it in.
        Assert.True(Retry.WhileNull(() => app.FindOrNull("taskPhaseLabel", TimeSpan.FromSeconds(1)),
                                    TimeSpan.FromSeconds(15), TimeSpan.FromMilliseconds(200)).Result is not null,
                    "Create was pressed but the wizard never started work");

        // The ENDING is "the closing button became usable", not "the label says
        // Done": FinishProgress re-enables it however the launcher exited, so
        // waiting on it stops the moment the work stops. Waiting on the word
        // "Done" alone would sit out the whole timeout on a failure and then
        // report a timeout, which is a sentence about the test rather than
        // about what broke.
        var create = app.Find("PrimaryButton", "the wizard's closing button");
        bool ended = Retry.WhileFalse(() => create.IsEnabled,
                                      LongEnoughToCreateACourse, TimeSpan.FromMilliseconds(500)).Result;

        var phase = app.FindOrNull("taskPhaseLabel", TimeSpan.FromSeconds(2));
        string said = phase?.Name ?? "<nothing>";
        if (ended && said == "Done") return;

        throw new Xunit.Sdk.XunitException(
            (ended
                ? $"creating a course ended, but not well: the wizard said \"{said}\"."
                : $"creating a course never finished within {LongEnoughToCreateACourse.TotalMinutes} minutes; "
                  + $"the wizard last said \"{said}\".")
            + Explanation(app) + ConsoleTail(app));
    }

    /// <summary>The app's own words for the failure, when it has any.</summary>
    internal static string Explanation(DrivenApp app)
    {
        string why = app.FindOrNull("failureExplanation", TimeSpan.FromSeconds(1))?.Name ?? "";
        return why.Length > 0 ? $" It explained it as \"{why}\"." : " It explained nothing.";
    }

    /// <summary>
    /// The end of what the launcher printed, which is where the real reason
    /// usually is. Opened by pressing the app's own "Show details" rather than
    /// read from a file, because the console is only in the visual tree once
    /// that pane is open.
    /// </summary>
    internal static string ConsoleTail(DrivenApp app)
    {
        try
        {
            if (app.FindOrNull("consoleText", TimeSpan.FromMilliseconds(500)) is null)
                app.FindOrNull("taskDetailsDisclosure", TimeSpan.FromSeconds(2))?.AsButton().Invoke();
            string text = app.FindOrNull("consoleText", TimeSpan.FromSeconds(5))?.Name ?? "";
            if (text.Length == 0) return " Its console said nothing.";
            var lines = text.Replace("\r", "").Split('\n');
            int from = Math.Max(0, lines.Length - 25);
            return "\nThe last of what it printed:\n  " + string.Join("\n  ", lines[from..]);
        }
        catch (Exception error)
        {
            return $" (Its console could not be read: {error.Message})";
        }
    }
}
