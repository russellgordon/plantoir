using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Newtonsoft.Json.Linq;
using Plantoir.Core.Catalogs;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Services;

namespace Plantoir.Views;

/// <summary>
/// The New Course or Club wizard. The form collects the teacher's choices;
/// Create writes them as course_config.json and runs the REAL setup
/// launcher, whose prompts are answered with their now-correct defaults.
/// A "New to this?" panel installs the complete example course instead.
/// </summary>
public sealed class NewCourseDialog : ContentDialog
{
    public string? CreatedCourseCode { get; private set; }

    private readonly MainWindow _window;
    private readonly NewCourseCreator _creator;
    private readonly TaskProgressView _progress = new();

    // A searchable picker, not a plain field: matches the mac wizard's own
    // course-code combo box (contracts don't cover this — it's visual, see
    // documentation/12-windows-app.md "The course-code picker is a hand-built combo box").
    // WinUI's AutoSuggestBox draws a rich per-row template natively, which is
    // exactly the thing the mac had to hand-build NSComboBox's replacement
    // for — so the real control is used here rather than a custom flyout.
    private readonly AutoSuggestBox _codeBox = new()
    {
        PlaceholderText = "e.g. ICS3U",
        TextMemberPath = "Code",
    };

    // Which province's catalog the picker searches — narrows the SUGGESTION
    // list only, the same way the mac's segmented Province picker does; it
    // never gates typing a code straight through, since a club code or a
    // code from neither list is still perfectly valid.
    private readonly ComboBox _provinceBox = new() { MinWidth = 220 };
    private string _province = "ON";

    private readonly RefusedEntry _codeEntry;

    // "Did you mean ICS2O, with the letter O?" and its button, directly under
    // the code box while the code typed looks like a slip (#1019).
    private readonly Grid _codeOffer = new() { ColumnSpacing = 12, Margin = new Thickness(0, 4, 0, 0), Visibility = Visibility.Collapsed };
    private readonly TextBlock _codeOfferSentence = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _useTheCodeMeant = new() { MinWidth = 120, HorizontalAlignment = HorizontalAlignment.Right };
    private CourseCodeSlip? _codeSlip;

    private readonly TextBox _nameBox = new();
    private readonly TextBox _shortBox = FormBuilders.ClubShortLabelBox("");
    private readonly StackPanel _shortRow;
    private readonly TextBox _sectionsBox = new() { Text = "1" };
    // What this course calls a unit. Asked of EVERY course, ready-made ones
    // included: a payload is poured in the teacher's word rather than renamed
    // afterwards, because renaming a course already in use means rewriting
    // every wikilink to every renamed page, and a half-finished pass leaves a
    // broken site with no way back.
    private readonly TextBox _unitWordBox = new() { PlaceholderText = ClassPageTerm.DefaultWord };
    private readonly TextBlock _unitWordCaption = FormBuilders.ExampleCaption(
        ClassPageTerm.Caption(null));
    private readonly RefusedEntry _unitWordEntry;
    private readonly RefusedEntry _sectionsEntry;
    private readonly TextBlock _sectionsCaption;

    // ---- "This is a club" (#274, mac #267; #390, mac #368) ----------------
    // Shown for EVERY code, pre-ticked by ClubCodeRule until the teacher
    // touches it. The panel's words follow THE BOX, never the code.
    private readonly CheckBox _clubBox = new() { Content = WizardWording.ClubToggleLabel };
    private bool _clubTouched;
    private bool _settingClubInCode;
    private readonly StackPanel _clubRows = new() { Spacing = 4, Visibility = Visibility.Collapsed };
    private readonly TextBox _classFolderBox = new() { Text = ClubVocabulary.Course.ClassFolder };
    private readonly RefusedEntry _classFolderEntry;
    private readonly TextBox _headingBox = new() { Text = ClubVocabulary.Course.FrontPageHeading };
    private readonly ComboBox _nounBox = new() { MinWidth = 160, Items = { "class", "meeting" }, SelectedIndex = 0 };
    private TextBlock? _codeLabel, _nameLabel, _unitWordLabel, _markerCaption, _gradeCaption, _namingHeading;

    /// <summary>Whether the teacher is making a club — the BOX, never the code.</summary>
    private bool IsClub => _clubBox.IsChecked == true;

    private ClassNoun ChosenNoun => _nounBox.SelectedIndex == 1 ? ClassNoun.Meeting : ClassNoun.Class;
    private readonly ComboBox _localeBox = new() { MinWidth = 300 };
    private readonly StackPanel _suggestionsRow = new() { Spacing = 4, Visibility = Visibility.Collapsed };
    private readonly TextBlock _validationText;

    /// <summary>Why nothing can be made yet: the working folder is still being got ready (#1234).</summary>
    private readonly TextBlock _waitingLine = new()
    {
        TextWrapping = TextWrapping.Wrap,
        Visibility = Visibility.Collapsed,
    };
    private readonly Button _exampleButton = new() { Content = "Add Example Course", HorizontalAlignment = HorizontalAlignment.Left };
    private bool _theFolderIsBeingGotReady;
    private readonly ScrollViewer _formScroll;
    private readonly StackPanel _root;

    private string _emoji = WizardDefaults.DefaultEmoji;
    private string _schemeId = WizardDefaults.DefaultColourSchemeId;
    private bool _showsMarker = true;
    private bool _showsGrade = true;
    /// <summary>The teacher's own setting of the grade switch, once made; until then it follows "This is a club".</summary>
    private bool? _teachersGradeChoice;
    private ToggleSwitch? _gradeToggle;
    private bool _expandOnFolderClick;
    private bool _showReadingTime;
    private string _footerHtml = "";
    private FontChoice _fontChoice = FontChoice.SystemDefault;
    private List<string> _sharedFolders = WizardDefaults.SharedFolders.ToList();
    private List<string> _sharedFiles = WizardDefaults.SharedFiles.ToList();
    private List<string> _perSectionFolders = WizardDefaults.PerSectionFolders.ToList();
    private List<string> _perSectionFiles = WizardDefaults.PerSectionFiles.ToList();

    /// <summary>
    /// Which of this course's folders will count for marks, written to
    /// `graded_folders` on Create.
    ///
    /// <para>Null until the Marks list is first built, then reconciled against
    /// the folder lists on every rebuild - a name the teacher removes from the
    /// structure must not survive in the pool, which is the wizard half of
    /// `setup_course.py:graded_folders_for`.</para>
    /// </summary>
    private List<string>? _gradedFolders;
    /// <summary>The name a suggested-name button filled in, and the code it was suggested for.</summary>
    private (string Name, string Code)? _suggestedName;
    private readonly CourseNameCatalog _nameCatalog;
    private readonly TextBlock _gradeWarningSlot;
    private bool _started;

    // Starting Content (rows 92–94, 130): the ready-made pages and their
    // toggles, plus the terminology switch for the factory structure.
    private bool _prepopulate = true;
    /// <summary>
    /// Whether a course with no ready-made pages starts from its subject's
    /// skeleton. Ships ON, matching <c>file-formats.json</c>'s
    /// <c>defaultWhenAbsent</c> for <c>use_skeleton</c> and the mac's
    /// <c>startsFromSkeleton</c>; it only means anything for a code that has
    /// a skeleton and no example content, and the key is written as
    /// <c>hasSkeleton &amp;&amp; teacherSaidYes</c> so a stale true can never
    /// mean anything.
    /// </summary>
    private bool _startsFromSkeleton = true;
    /// <summary>
    /// What the last adoption put into the editor, list by list, so that
    /// turning the toggle off can put the defaults back for exactly the lists
    /// the teacher has NOT edited since. Null until a skeleton is adopted.
    /// </summary>
    private WizardStructure.Lists? _adopted;
    private bool _includeCurriculum = true;
    private bool _includeCurriculumCoverage = true;
    private bool _includeCoverageNotes = true;
    private bool _useLcs;

    // ---- "Keep this course for reference" (#823, the mac's #572) -------------
    // A tick box, as "This is a club" is: it takes effect at Create. Which of
    // its four shapes the choice takes is ReferenceCreation.Offered's answer.
    private readonly CheckBox _referenceBox = new() { Content = ReferenceCreation.Wording["toggleLabel"] };
    private readonly ComboBox _referenceYearBox;
    private readonly StackPanel _referenceToggleRows = new() { Spacing = 4 };
    private readonly StackPanel _referenceOfferRow = new() { Spacing = 6 };
    private readonly TextBlock _referenceOffer = FormBuilders.ExampleCaption("");
    private readonly TextBlock _noReadyMadePages = FormBuilders.ExampleCaption("");
    /// <summary>Whether the wizard was opened from New Reference Course… on the shelf's heading.</summary>
    private readonly bool _cameForReference;
    /// <summary>The Deploying section: withheld for a course kept for reference, which is never deployed.</summary>
    private readonly StackPanel _deployingArea = new() { Spacing = 6 };

    private bool KeepsForReference => _referenceBox.IsChecked == true;

    private int? ReferenceYear => (_referenceYearBox.SelectedItem as ComboBoxItem)?.Tag as int?;

    private List<string> CourseFolderNamesHere => _window.Workspace.Courses.Select(course => course.Code).ToList();

    /// <summary>The Group picker (#827), beside the school year while the choice is on; drawn only when there is a group to choose.</summary>
    private readonly ComboBox _referenceGroupBox = new() { Header = ReferenceGroupWording.Wording["groupPickerLabel"], MinWidth = 220 };

    /// <summary>The group chosen, or null for "Its school year".</summary>
    private ReferenceShelf.MadeGroup? ReferenceGroup => (_referenceGroupBox.SelectedItem as ComboBoxItem)?.Tag as ReferenceShelf.MadeGroup;

    private ReferenceChoice OfferedChoice => ReferenceCreation.Offered(NormalizedCode,
        hasReadyMadePages: ExampleContentCatalog.HasContent(ExampleContentRoot, NormalizedCode),
        isClub: IsClub,
        takenByACourseHere: ReferenceCreation.IsTakenByACourseHere(NormalizedCode, CourseFolderNamesHere),
        keepsForReference: KeepsForReference,
        cameForReference: _cameForReference);

    /// <summary>
    /// Whether Create makes a course for reference: the choice is on AND it is
    /// offered for this code. A code changed to one without ready-made pages
    /// makes an ordinary course, and the button says so.
    /// </summary>
    private bool MakesAReferenceCourse => KeepsForReference && OfferedChoice == ReferenceChoice.Toggle;

    // Publishing (rows 101–102). Cloudflare Pages unless the teacher picks
    // another (#739, the mac's #668), and ALWAYS written as deploy_target: an
    // absent key still means Netlify for every course made before
    // (PublishingDestinations.WhenTheKeyIsAbsent, the contract's whyTheyDiffer).
    private string _deployTarget = PublishingDestinations.NewCourseDefault;
    private string _deployFolderPath = "";
    private List<CourseConfiguration.AdditionalDeployTarget> _additionalDeployTargets = new();
    private PublishingChoiceView? _publishingChoice;
    private readonly StackPanel _startingContentBody = new() { Spacing = 6 };
    private readonly TextBlock _structureCaption;
    private readonly TextBlock _structureLockedNote;
    private readonly StackPanel _structureEditorArea = new() { Spacing = 6 };
    private readonly StackPanel _marksArea = new() { Spacing = 4, Margin = new Thickness(0, 12, 0, 0) };
    private readonly Expander _structureExpander = new()
    {
        Header = "Folders and files",
        HorizontalAlignment = HorizontalAlignment.Stretch,
        HorizontalContentAlignment = HorizontalAlignment.Stretch,
    };

    /// <summary>
    /// The font sample shows the course's OWN site title once there is one —
    /// computed exactly as the build will compute it, so the grade and
    /// section-marker switches are reflected too. The stand-in remains for
    /// the blank-form moment only.
    /// </summary>
    private TextBlock? _fontSampleHeader;

    private string SampleHeaderText()
    {
        if (TypedName.Length == 0 && _codeBox.Text.Trim().Length == 0)
            return "Grade 11 Computer Science";
        int firstSection = ParsedSectionNumbers(_sectionsBox.Text).FirstOrDefault();
        if (firstSection == 0) firstSection = 1;
        return CourseConfiguration.ComputedSiteTitle(
            CourseConfiguration.NameShown(TypedName, NormalizedCode, _nameCatalog.DefaultName), _codeBox.Text, firstSection, _showsGrade, _showsMarker);
    }

    private void RefreshFontSample()
    {
        if (_fontSampleHeader is not null) _fontSampleHeader.Text = SampleHeaderText();
    }

    private static string ExampleContentRoot => BundledToolchain.SupportPath("example_content");
    private static string SkeletonsRoot => BundledToolchain.SupportPath("skeletons");
    private string NormalizedCode => _codeBox.Text.Trim().ToUpperInvariant();

    /// <summary>
    /// The name typed, as the course is made with it: cleaned BEFORE it is
    /// trimmed (#821, courseNameCharacters.noTrimming), so one that is only a
    /// line break or a NUL is no name.
    /// </summary>
    private string TypedName => OneLineText.CourseName(_nameBox.Text).Trim();

    /// <summary>
    /// The skeleton the typed code would start from, or null when there is
    /// none — or when there is example content, which always wins.
    /// </summary>
    private SkeletonCatalog.Family? SkeletonForCode() =>
        SkeletonCatalog.HasSkeleton(ExampleContentRoot, SkeletonsRoot, NormalizedCode, TakingExampleContent)
            ? SkeletonCatalog.GetFamily(SkeletonsRoot, NormalizedCode)
            : null;

    /// <summary>
    /// True when the example content, not the teacher, decides the course's
    /// folders and files — the pages were written for one exact layout, and
    /// a hand-edited structure would strand their links.
    /// </summary>
    private bool StructureComesFromExampleContent => TakingExampleContent;

    /// <summary>
    /// Whether the teacher is TAKING the ready-made pages: they exist for the
    /// typed code and the pre-populate toggle is on. The question #250 is
    /// about — "does example content exist?" was asked where this belongs.
    /// </summary>
    private bool TakingExampleContent =>
        NewCourseAnswers.TakesExampleContent(ExampleContentRoot, NormalizedCode, _prepopulate);

    public NewCourseDialog(MainWindow window, bool forReference = false)
    {
        _window = window;
        _cameForReference = forReference;
        DialogHelp.Give(this, forReference ? DialogHelpPages.ImportForReference : DialogHelpPages.NewCourse);
        _referenceBox.IsChecked = forReference;
        ReferenceShelf.Arrangement shelf = window.SidebarPane.ShelfNow().Arrangement;
        _referenceYearBox = SidebarPane.YearPicker(SchoolYear.StartingYear(DateOnly.FromDateTime(DateTime.Now)), shelf.NoYearTitle);
        _referenceGroupBox.Items.Add(new ComboBoxItem { Content = ReferenceGroupWording.Wording["groupPickerDefault"] });
        foreach (ReferenceShelf.MadeGroup group in ReferenceShelf.MadeGroupsInOrder(shelf.Groups))
            _referenceGroupBox.Items.Add(new ComboBoxItem { Content = group.Name, Tag = group });
        _referenceGroupBox.SelectedIndex = 0;
        _creator = new NewCourseCreator(new ScriptRunner(System.Threading.SynchronizationContext.Current))
        {
            SkeletonsRoot = SkeletonsRoot,
            // A reference course is then being locked and put in place: nothing is left to stop.
            WhenSetupHasEnded = () => IsSecondaryButtonEnabled = false,
        };
        _nameCatalog = CourseNameCatalogs.Shared;
        _codeBox.ItemTemplate = BuildCodeSuggestionTemplate();
        // AutoSuggestBox does NOT write the chosen row's text into Text by
        // itself once a custom ItemTemplate is in play — TextMemberPath only
        // controls the box's own (unused, since we template it) default
        // rendering. Without this, clicking or arrowing-to-and-pressing-Enter
        // on a suggestion does nothing: the typed search text stays put and
        // none of the downstream refreshes (the name's placeholder, club row, grade
        // warning...) ever see the picked code.
        _codeBox.SuggestionChosen += (sender, args) =>
        {
            if (args.SelectedItem is CourseCodeSuggestion chosen) sender.Text = chosen.Code;
        };
        // Escape is never trapped (#491 item 1): measured, the AutoSuggestBox
        // swallows every Escape. With its list drawn the press closes the list;
        // otherwise the wizard closes by its Cancel route, discarding what was
        // typed (the HIG's answer for a Cancel with no question; the mac's too).
        _codeBox.PreviewKeyDown += (_, args) =>
        {
            if (args.Key != Windows.System.VirtualKey.Escape) return;
            if (PickerEscape.For(_codeBox.IsSuggestionListOpen) != PickerEscape.Result.LetTheDialogHaveIt) return;
            args.Handled = true;
            if (_creator.IsCreating) _creator.Runner.StopByUser();   // what OnCloseButton does
            Hide();
        };

        Title = "New Course or Club";
        // From Plantoir.Core, not a literal, so an ordinary `dotnet test` run
        // can compare it to shared-rules.json -> wizard.createCourseButton.
        // This project is not reachable from Plantoir.Tests at all — different
        // target framework, and a ContentDialog cannot be built off a XAML
        // thread — so a string that must FAIL when it drifts has to live there.
        PrimaryButtonText = WizardWording.Panel(isClub: false).CreateButton;
        CloseButtonText = "Cancel";
        // Create Course is the default only once the form is complete, and
        // never while the course-code list is drawn (#979, the mac's D32 and
        // the #987 review; QuestionKeys.CreateCourseIsTheDefault). Until then
        // it takes no Enter: as the default from the start, an Enter typed in
        // the code field created a course named by the code with the rest of
        // the form unread (#491 item 2, measured on the mac 2026-10-08). It
        // wears the accent only while it is the default (RefreshCreateEnabled;
        // the #979 review, as #987 on the mac).
        DefaultButton = ContentDialogButton.None;
        PrimaryButtonClick += OnPrimaryButton;
        // The cursor starts in Course code, as on the mac and as Copy a Page
        // opens; the suggestion list stays closed until something is typed.
        Opened += (_, _) => _codeBox.Focus(FocusState.Programmatic);
        // Static, so followed only while the wizard is open. It opens again after a question.
        Opened += (_, _) =>
        {
            ToolchainReadiness.Changed += OnReadinessChanged;
            FollowTheFolder();
        };
        Closed += (_, _) => ToolchainReadiness.Changed -= OnReadinessChanged;
        // Escape does nothing while the course is being made (Russell,
        // 2026-11-18, on the mac's #987 review); a click on the visible Cancel
        // still stops it. No key is caught for it (#979 review): WinUI's
        // Escape closes a ContentDialog with no answer (Result None) whether
        // or not it has a Close button, so while the work runs Cancel is the
        // SECONDARY button (BeginProgress), whose click is an answer, and a
        // close with no answer is refused here. The Windows form of the mac's
        // .interactiveDismissDisabled(creator.isCreating).
        Closing += (_, args) =>
        {
            if (args.Result == ContentDialogResult.None
                && !QuestionKeys.WizardEscapeIsCancel(suggestionsAreShown: false, isCreating: _creator.IsCreating))
                args.Cancel = true;
        };
        SecondaryButtonClick += OnCancelWhileMaking;
        CloseButtonClick += OnCloseButton;
        // The list being drawn or put away changes whether Create Course takes Enter.
        _codeBox.RegisterPropertyChangedCallback(AutoSuggestBox.IsSuggestionListOpenProperty, (_, _) => RefreshCreateEnabled());

        _validationText = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Visibility = Visibility.Collapsed,
        };
        _sectionsCaption = FormBuilders.ExampleCaption("e.g. 1,3 — comma-separated");
        // What is refused in a box is marked in it, one way everywhere (#1154).
        _codeEntry = new RefusedEntry(_codeBox, "newCourseCodeWarning");
        _codeEntry.PutUnderTheBox(BuildCodeOffer());
        _sectionsEntry = new RefusedEntry(_sectionsBox, "newCourseSectionsProblem");
        _unitWordEntry = new RefusedEntry(_unitWordBox, "newCourseUnitWordProblem");
        _classFolderEntry = new RefusedEntry(_classFolderBox, "clubClassFolderProblem");
        _gradeWarningSlot = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
        _structureCaption = FormBuilders.ExampleCaption("Defaults are fine for most courses");
        _structureLockedNote = FormBuilders.ExampleCaption(WizardWording.StructureFromExampleNote);
        _structureLockedNote.Visibility = Visibility.Collapsed;
        AutomationProperties.SetAutomationId(_structureLockedNote, "structureFromExampleNote");
        _shortRow = FormBuilders.LabeledRow("Short label", _shortBox);
        _shortRow.Children.Add(FormBuilders.ExampleCaption("Shown beside the emoji — 12 characters at most"));
        _shortRow.Visibility = Visibility.Collapsed;

        // Named for the UI suite, which is the only thing that reads these:
        // NewCourseWizardUiTests drives Create through a real window, and
        // before this the only controls the wizard named were its toggles.
        // Nothing a teacher sees changes — an automation id is not a label,
        // and every one of these controls already has its own.
        AutomationProperties.SetAutomationId(this, "newCourseDialog");
        AutomationProperties.SetAutomationId(_provinceBox, "newCourseProvinceBox");
        AutomationProperties.SetAutomationId(_codeBox, "newCourseCodeBox");
        AutomationProperties.SetAutomationId(_nameBox, "newCourseNameBox");
        AutomationProperties.SetAutomationId(_sectionsBox, "newCourseSectionsBox");
        AutomationProperties.SetAutomationId(_validationText, "newCourseValidation");
        AutomationProperties.SetAutomationId(_waitingLine, "newCourseWaits");
        AutomationProperties.SetAutomationId(_exampleButton, "newCourseAddExample");
        AutomationProperties.SetAutomationId(_suggestionsRow, "newCourseSuggestions");

        // Pin the whole dialog to a fixed width so the form and the progress
        // view share the same size and the "Step x of y" label can't be
        // clipped off the right edge (issue 3). ContentDialog width is driven
        // by these theme resources, not by the content's own Width.
        Resources["ContentDialogMinWidth"] = 600.0;
        Resources["ContentDialogMaxWidth"] = 600.0;
        _root = new StackPanel { Spacing = 8 };
        _formScroll = new ScrollViewer
        {
            Content = BuildForm(),
            MaxHeight = 520,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollMode = ScrollMode.Disabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
        _progress.HorizontalAlignment = HorizontalAlignment.Stretch;
        _root.Children.Add(_formScroll);
        _root.Children.Add(StatusColour.WithItsMarkWhenItFailed(_validationText));
        StatusColour.SayWhyItWaits(_waitingLine, ToolchainReadiness.GettingReadyMessage);
        _root.Children.Add(_waitingLine);
        Content = _root;
        RefreshCreateEnabled();
    }

    /// <summary>Smoke-test entry: fill the code (and optional sections) and press Create.</summary>
    public void AutoCreate(string code, string? sections = null)
    {
        _codeBox.Text = code;
        if (sections is not null) _sectionsBox.Text = sections;
        CreateOnceOpened(answer: null);
    }

    /// <summary>Presses Create at the next opening, and at that one only: the wizard opens again after a question.</summary>
    private void CreateOnceOpened(ReferenceReplacer.Answer? answer)
    {
        void Begin(ContentDialog sender, ContentDialogOpenedEventArgs args)
        {
            Opened -= Begin;
            _ = StartCreation(answer);
        }
        Opened += Begin;
    }

    // ---- A reference course whose name is taken (#1002) -------------------

    /// <summary>The question the wizard has closed to have asked, until it is taken.</summary>
    private ReferenceReplacer.NameIsTaken? _questionToAsk;

    /// <summary>True while the question is being put together, so a second press starts nothing beside it.</summary>
    private bool _isPuttingTheQuestionTogether;

    /// <summary>The code and the group the last refused replace was about: its sentence goes when either is another.</summary>
    private (string Code, ReferenceShelf.Place Place)? _notReplaced;
    private bool _saysWhyNotReplaced;

    /// <summary>The question this dialog stepped aside for, once; null when it closed for good.</summary>
    internal ReferenceReplacer.NameIsTaken? TakeTheQuestion()
    {
        var question = _questionToAsk;
        _questionToAsk = null;
        return question;
    }

    /// <summary>The answer, before the wizard is shown again: null is Stop, and it opens as it was.</summary>
    internal void GoOnWith(ReferenceReplacer.Answer? answer)
    {
        if (answer is not null) CreateOnceOpened(answer);
    }

    /// <summary>What a reference course's name is judged by: its code, and the group chosen for it.</summary>
    private (string Code, ReferenceShelf.Place Place) NameAskedFor =>
        (CourseCodeValidator.Normalize(_codeBox.Text), ReferenceCreation.PlaceFor(ReferenceYear, ReferenceGroup));

    /// <summary>
    /// Before anything of a reference course is made: asks about a name that
    /// is taken, and refuses a Replace that cannot be done now. True when the
    /// course may be made; false when the wizard has stepped aside to ask, or
    /// says why not, with Create still live.
    /// </summary>
    private async System.Threading.Tasks.Task<bool> TheNameIsSettled(ReferenceReplacer.Answer? answer, string coursesDirectory)
    {
        if (answer is ReferenceReplacer.Answer.KeepBoth) return true;
        _isPuttingTheQuestionTogether = true;
        try
        {
            var asked = NameAskedFor;
            var taken = ReferenceCourse.NameTaken(asked.Code, asked.Place, await SidebarPane.ShelfAtThePress(coursesDirectory));
            if (answer is null && taken is null) return true;
            if (answer is ReferenceReplacer.Answer.Replace replace)
            {
                var world = SidebarPane.ReplaceWorld();
                string? notNow = await System.Threading.Tasks.Task.Run(() => ReferenceReplacer.RefusalAtThePress(asked.Code, replace, taken, coursesDirectory, world));
                if (notNow is null) return true;
                ShowValidation(notNow);
                (_notReplaced, _saysWhyNotReplaced) = (asked, true);
                return false;
            }
            var question = await System.Threading.Tasks.Task.Run(() => ReferenceReplacer.QuestionAbout(taken!, coursesDirectory));
            if (question is null) return true;   // gone since: nothing is in the way
            _questionToAsk = question;
            Hide();
            return false;
        }
        finally
        {
            _isPuttingTheQuestionTogether = false;
        }
    }

    /// <summary>Whether the panel is making a club — read by the marketing scenes to refuse a wrong picture.</summary>
    public bool IsMakingAClub => IsClub;

    /// <summary>
    /// Fill the panel in for a marketing capture, as though a teacher had
    /// typed it.
    ///
    /// The refreshes are called by hand rather than left to TextChanged. The
    /// capturer stages this dialog before its content is ever in a live visual
    /// tree, and a TextBox that has not been templated yet takes a programmatic
    /// Text without raising the event — so the panel photographed with an empty
    /// Course name and no suggested names beneath it, for a code the catalog
    /// knows perfectly well. Nothing is wrong for a teacher, whose typing goes
    /// into a loaded control; this hook simply cannot rely on that.
    /// </summary>
    public void StageForCapture(string code, string? sections = null, bool club = false)
    {
        _codeBox.Text = code;
        RefreshBelowTheCode();
        RefreshCodeOffer();
        FollowTheCodeInTheName();
        RefreshClubRow();
        // "This is a club" ticked as a teacher ticks it, when the code alone
        // did not (CODING does on its own; the scene asks either way).
        if (club && !IsClub) _clubBox.IsChecked = true;
        RefreshGradeWarning();
        RefreshCodeValidation();
        RefreshStartingContent();
        AdoptSkeletonStructure();
        RefreshStructureArea();

        if (sections is not null)
        {
            _sectionsBox.Text = sections;
            RefreshSectionsValidation();
        }

        RefreshFontSample();
        RefreshCreateEnabled();
    }

    /// <summary>
    /// The Create button stays disabled until there is enough to make a course:
    /// a spaceless, non-duplicate code and a valid section-numbers list (issue 2).
    /// </summary>
    private void RefreshCreateEnabled()
    {
        if (_started) return;   // once running, the affirmative button becomes "Close"
        bool codeOk = _codeBox.Text.Trim().Length > 0 && CourseCodeProblem() is null;
        bool sectionsOk = SectionNumbersProblem(_sectionsBox.Text) is null;
        // A bad folder blocks Create (row 102); a course kept for reference is not asked where it deploys.
        bool publishingOk = MakesAReferenceCourse || _publishingChoice?.Problem is null;
        bool canCreate = codeOk && sectionsOk && publishingOk && UnitWordIsUsable && (!IsClub || ClubClassFolderProblem() is null);
        // The mac's formIsComplete: everything Create accepts, AND a name
        // typed or known from the code, AND a folder.
        bool formIsComplete = canCreate && CourseConfiguration.NameIsSettled(TypedName, NormalizedCode, _nameCatalog.DefaultName) && _window.Workspace.WorkspacePath is not null;
        DialogButtons.EnablePrimary(this, canCreate && !_theFolderIsBeingGotReady,
            QuestionKeys.CreateCourseIsTheDefault(formIsComplete, _codeBox.IsSuggestionListOpen)
                ? PrimaryKind.TakesEnterWhenEnabled
                : PrimaryKind.NotTheDefaultYet);
    }

    /// <summary>A copy into a working folder began or ended, on the copy's own thread.</summary>
    private void OnReadinessChanged(string folder) => DispatcherQueue.TryEnqueue(FollowTheFolder);

    private void FollowTheFolder() =>
        ShowWhetherTheFolderIsBeingGotReady(ToolchainReadiness.StateOf(_window.Workspace.WorkspacePath) == ToolchainReadiness.State.Copying);

    /// <summary>
    /// While the working folder is being got ready both buttons that make a
    /// course are greyed, as on the mac, and a grey line with no mark says why:
    /// a greyed button here opens no tooltip (rulings 273 and 281.3, #1234).
    /// </summary>
    private void ShowWhetherTheFolderIsBeingGotReady(bool waits)
    {
        if (_started) return;
        if (waits)
        {
            ClearValidation();   // what an earlier press said is not beside the wait
            DialogButtons.MoveTheKeyboardOffPrimary(this, _codeBox);
            DialogButtons.MoveTheKeyboardOff(this, _exampleButton, _codeBox);
        }
        _theFolderIsBeingGotReady = waits;
        _waitingLine.Visibility = waits ? Visibility.Visible : Visibility.Collapsed;
        _exampleButton.IsEnabled = !waits;
        RefreshCreateEnabled();
    }

    /// <summary>
    /// Asked at a press, which can land as a copy begins: a folder being got
    /// ready greys the buttons, and one that could not be got ready failed.
    /// </summary>
    private bool TheFolderIsReady(string workspacePath)
    {
        var state = ToolchainReadiness.StateOf(workspacePath);
        if (state == ToolchainReadiness.State.Copying) ShowWhetherTheFolderIsBeingGotReady(true);
        else if (ToolchainReadiness.RefusalFor(state) is { } notReady) ShowValidation(notReady);
        return ToolchainReadiness.ActionsEnabled(state);
    }

    /// <summary>
    /// Why the typed code can't be used — invalid characters, too long, or a
    /// clash with an existing course. Null means the code is fine (or still
    /// empty, which is simply not-ready-yet, not an error worth showing).
    /// Delegates to CourseCodeValidator, the shared rule both the wizard and
    /// course renaming must agree on (contracts/course-management.json ->
    /// courseCode.problems).
    /// </summary>
    private string? CourseCodeProblem() =>
        ReferenceCreation.CourseCodeProblem(_codeBox.Text, CourseFolderNamesHere, MakesAReferenceCourse);

    /// <summary>
    /// Explain the blocker next to the field, so a greyed-out Create button is
    /// never a mystery — a duplicate code is the usual reason a filled-in form
    /// still won't submit.
    /// </summary>
    private void RefreshCodeValidation()
    {
        string? problem = CourseCodeProblem();
        _codeEntry.Show(problem);
        // Why the course in one group was not replaced is not true of another group, or of another code.
        if (_saysWhyNotReplaced && (!MakesAReferenceCourse || _notReplaced != NameAskedFor)) ClearValidation();
    }

    // ---- A code that looks like a slip (#1019) ---------------------------

    private Grid BuildCodeOffer()
    {
        AutomationProperties.SetAutomationId(_codeOfferSentence, "courseCodeDidYouMean");
        AutomationProperties.SetLiveSetting(_codeOfferSentence, AutomationLiveSetting.Polite);
        AutomationProperties.SetAutomationId(_useTheCodeMeant, "useTheCodeMeantButton");
        _useTheCodeMeant.Click += (_, _) => UseTheCodeMeant();
        _codeOffer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _codeOffer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _codeOffer.Children.Add(_codeOfferSentence);
        Grid.SetColumn(_useTheCodeMeant, 1);
        _codeOffer.Children.Add(_useTheCodeMeant);
        return _codeOffer;
    }

    /// <summary>Offers the course that was likely meant, by the code typed now and the province chosen now; or puts the offer away.</summary>
    private void RefreshCodeOffer()
    {
        CourseCodeSlip? slip = CourseCodeSlip.Found(_codeBox.Text, _province, CourseNameCatalogs.ForProvince(_province));
        if (slip == _codeSlip) return;
        _codeSlip = slip;
        _codeOffer.Visibility = slip is null ? Visibility.Collapsed : Visibility.Visible;
        if (slip is null) return;
        _codeOfferSentence.Inlines.Clear();
        _codeOfferSentence.Inlines.Add(new Run { Text = slip.BeforeTheCode });
        _codeOfferSentence.Inlines.Add(new Run { Text = slip.Code, FontWeight = FontWeights.Bold });
        _codeOfferSentence.Inlines.Add(new Run { Text = slip.AfterTheCode });
        AutomationProperties.SetName(_codeOfferSentence, slip.Sentence);
        _useTheCodeMeant.Content = slip.ButtonTitle;
        if (_codeOfferSentence.IsLoaded)
            FrameworkElementAutomationPeer.CreatePeerForElement(_codeOfferSentence)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    /// <summary>
    /// "Use ICS2O" pressed: the code goes in the box as one chosen from the
    /// list does, and everything that follows the code follows it. The box
    /// takes the keyboard first, since the button is about to go.
    /// </summary>
    private void UseTheCodeMeant()
    {
        if (_codeSlip is not { } slip) return;
        _codeBox.ItemsSource = null;   // what the list offered was for the code typed wrong
        _codeBox.Focus(FocusState.Programmatic);
        _codeBox.Text = slip.Code;
    }

    // ---- Form ------------------------------------------------------------

    private StackPanel BuildForm()
    {
        var form = new StackPanel { Spacing = 6 };

        // "New to this?" — a finished course teaches more than an empty form.
        // Stacked vertically so the button never clips at any dialog width.
        var invitation = new StackPanel { Spacing = 8, Padding = new Thickness(12) };
        invitation.Children.Add(new TextBlock { Text = "New to this?", FontWeight = FontWeights.SemiBold });
        invitation.Children.Add(new TextBlock
        {
            Text = "Add a complete example course — a real Grade 9 science course you can explore, change, and remove whenever you like.",
            TextWrapping = TextWrapping.Wrap,
            FontSize = 12,
            Opacity = 0.7,
        });
        _exampleButton.Click += (_, _) => _ = StartExampleInstall();
        invitation.Children.Add(_exampleButton);
        form.Children.Add(new Border
        {
            Child = invitation,
            Background = (Brush)Application.Current.Resources["CardBackgroundFillColorDefaultBrush"],
            CornerRadius = new CornerRadius(8),
        });

        // -------- Basics --------
        form.Children.Add(FormBuilders.SectionHeaderWithCaption("Basics", null));

        _provinceBox.Items.Add("Ontario");
        _provinceBox.Items.Add("British Columbia");
        _provinceBox.SelectedIndex = 0;   // Ontario — the more common case, so nothing is disabled before a teacher has touched the form
        _provinceBox.SelectionChanged += (_, _) =>
        {
            _province = _provinceBox.SelectedIndex == 1 ? "BC" : "ON";
            RefreshCodeSuggestions();
            RefreshCodeOffer();
        };
        var provinceRow = FormBuilders.LabeledRow("Province", _provinceBox);
        provinceRow.Children.Add(FormBuilders.ExampleCaption("Narrows the course-code search below — typing a code straight through still works either way"));
        form.Children.Add(provinceRow);

        var codeRow = FormBuilders.LabeledRow(WizardWording.ForACourse.CodeLabel, _codeEntry);
        _codeLabel = (TextBlock)codeRow.Children[0];
        codeRow.Children.Add(FormBuilders.ExampleCaption(
            "e.g. ICS3U — or a club name like CODING. Start typing to search known course codes and names."));
        form.Children.Add(codeRow);
        form.Children.Add(BuildReferenceChoice());
        _belowTheCode.Content = BuildBelowTheCode();
        form.Children.Add(_belowTheCode);
        RefreshBelowTheCode();
        return form;
    }

    /// <summary>
    /// Everything below the code, greyed as one until a code is typed (#1176).
    /// A greyed <see cref="ContentControl"/> greys each control inside it and
    /// leaves each one's own answer alone, so a control greyed for a reason of
    /// its own is still greyed once this is live.
    /// </summary>
    private readonly ContentControl _belowTheCode = new()
    {
        HorizontalAlignment = HorizontalAlignment.Stretch,
        HorizontalContentAlignment = HorizontalAlignment.Stretch,
        IsTabStop = false,
    };

    private void RefreshBelowTheCode() => _belowTheCode.IsEnabled = NewCourseAnswers.ACourseIsNamed(_codeBox.Text);

    /// <summary>The form's parts that mean nothing before there is a code: the rest of Basics, and every part after it.</summary>
    private StackPanel BuildBelowTheCode()
    {
        var form = new StackPanel { Spacing = 6 };

        AutomationProperties.SetAutomationId(_clubBox, "clubToggle");
        var clubRow = new StackPanel { Spacing = 2, Margin = new Thickness(0, 6, 0, 0) };
        clubRow.Children.Add(_clubBox);
        clubRow.Children.Add(FormBuilders.ExampleCaption(WizardWording.ClubToggleCaption));
        form.Children.Add(clubRow);
        _clubBox.Checked += (_, _) => OnClubBoxChanged();
        _clubBox.Unchecked += (_, _) => OnClubBoxChanged();
        _codeBox.TextChanged += (_, args) =>
        {
            if (args.Reason == AutoSuggestionBoxTextChangeReason.UserInput) RefreshCodeSuggestions();
            RefreshBelowTheCode();
            RefreshCodeOffer();
            FollowTheCodeInTheName(); RefreshClubRow(); PreTickTheClubBox(); RefreshGradeWarning(); RefreshReferenceChoice(); RefreshCodeValidation(); RefreshCreateEnabled();
            RefreshStartingContent(); AdoptSkeletonStructure(); RefreshStructureArea(); RefreshFontSample();
        };

        var nameRow = FormBuilders.LabeledRow(WizardWording.ForACourse.NameLabel, _nameBox);
        _nameLabel = (TextBlock)nameRow.Children[0];
        nameRow.Children.Add(FormBuilders.ExampleCaption("e.g. Introduction to Computer Science"));
        nameRow.Children.Add(_suggestionsRow);
        form.Children.Add(nameRow);
        _nameBox.TextChanged += (_, _) => { RefreshGradeWarning(); RefreshFontSample(); RefreshCreateEnabled(); };

        form.Children.Add(_shortRow);

        var sectionsRow = FormBuilders.LabeledRow("Timetable section numbers", _sectionsEntry);
        sectionsRow.Children.Add(_sectionsCaption);
        form.Children.Add(sectionsRow);
        _sectionsBox.TextChanged += (_, _) => { RefreshSectionsValidation(); RefreshCreateEnabled(); RefreshFontSample(); };

        _namingHeading = new TextBlock { Text = WizardWording.ForAClub.NamingHeading, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 8, 0, 0) };
        _clubRows.Children.Add(_namingHeading);
        _clubRows.Children.Add(FormBuilders.ExampleCaption(WizardWording.ForAClub.NamingCaption));
        AutomationProperties.SetAutomationId(_classFolderBox, "clubClassFolderField");
        AutomationProperties.SetAutomationId(_headingBox, "clubFrontPageHeadingField");
        AutomationProperties.SetAutomationId(_nounBox, "clubNounPicker");
        var classFolderRow = FormBuilders.LabeledRow(WizardWording.ClubClassFolderRow, _classFolderEntry);
        _clubRows.Children.Add(classFolderRow);
        _clubRows.Children.Add(FormBuilders.LabeledRow(WizardWording.ClubFrontPageHeadingRow, _headingBox));
        _clubRows.Children.Add(FormBuilders.LabeledRow(WizardWording.ClubNounRow, _nounBox));
        // A needed row's reason is written when the row is drawn, and it says the chosen word.
        _nounBox.SelectionChanged += (_, _) => _redrawPerSectionFolders?.Invoke();
        form.Children.Add(_clubRows);
        _classFolderBox.TextChanged += (_, _) => { RenameClubClassFolder(); RefreshCreateEnabled(); };

        var unitWordRow = FormBuilders.LabeledRow("What do you call a unit?", _unitWordEntry);
        _unitWordLabel = (TextBlock)unitWordRow.Children[0];
        unitWordRow.Children.Add(_unitWordCaption);
        form.Children.Add(unitWordRow);
        _unitWordBox.TextChanged += (_, _) => { RefreshUnitWord(); RefreshCreateEnabled(); };
        RefreshUnitWord();

        // -------- Starting Content (offered per course code) --------
        form.Children.Add(FormBuilders.SectionHeaderWithCaption("Starting Content", null));
        form.Children.Add(_startingContentBody);
        RefreshStartingContent();

        // -------- Appearance --------
        form.Children.Add(FormBuilders.SectionHeaderWithCaption("Appearance",
            "Applied to every section — fine-tune later in Settings"));
        form.Children.Add(FormBuilders.EmojiChoiceField("Header emoji",
            () => _emoji, v => _emoji = v, () => { }));

        var schemes = ColourSchemeCatalog.SchemesToList(_schemeId,
            ColourSchemeCatalog.Load(BundledToolchain.Root));
        var schemeBox = new ComboBox { MinWidth = 300 };
        int schemeIndex = 0;
        for (int i = 0; i < schemes.Count; i++)
        {
            schemeBox.Items.Add(schemes[i].Name);
            if (schemes[i].Id == _schemeId) schemeIndex = i;
        }
        schemeBox.SelectedIndex = schemes.Count > 0 ? schemeIndex : -1;
        AutomationProperties.SetAutomationId(schemeBox, "newCourseColourScheme");
        var swatchRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        void RenderSchemeSwatches()
        {
            var scheme = schemes.FirstOrDefault(s => s.Id == _schemeId);
            FormBuilders.FillSwatchRow(swatchRow, scheme?.SwatchValues ?? Array.Empty<string>());
        }
        RenderSchemeSwatches();
        schemeBox.SelectionChanged += (_, _) =>
        {
            if (schemeBox.SelectedIndex >= 0) { _schemeId = schemes[schemeBox.SelectedIndex].Id; RenderSchemeSwatches(); }
        };
        var schemeRow = FormBuilders.LabeledRow("Colour scheme", schemeBox);
        schemeRow.Children.Add(FormBuilders.SampleBox(swatchRow));
        form.Children.Add(schemeRow);

        var pairings = FontCatalog.Pairings.ToList();
        var pairingBox = new ComboBox { MinWidth = 300 };
        foreach (var pairing in pairings)
            pairingBox.Items.Add(FontCatalog.PairingLabel(pairing.Header, pairing.Body));
        pairingBox.SelectedIndex = pairings.Count - 1;   // system default
        _fontSampleHeader = new TextBlock { Text = SampleHeaderText(), FontSize = 19 };
        var headerSample = _fontSampleHeader;
        var bodySample = new TextBlock { Text = "Body text on your site will look like this sentence does.", FontSize = 13 };
        var fontSample = new StackPanel { Spacing = 4 };
        fontSample.Children.Add(headerSample);
        fontSample.Children.Add(bodySample);
        void ApplyFontSample()
        {
            headerSample.FontFamily = FormBuilders.BundledFontFamily(_fontChoice.Header);
            bodySample.FontFamily = FormBuilders.BundledFontFamily(_fontChoice.Body);
        }
        ApplyFontSample();
        pairingBox.SelectionChanged += (_, _) =>
        {
            if (pairingBox.SelectedIndex >= 0)
            {
                var pairing = pairings[pairingBox.SelectedIndex];
                _fontChoice = _fontChoice with { Header = pairing.Header, Body = pairing.Body };
                ApplyFontSample();
            }
        };
        var pairingRow = FormBuilders.LabeledRow("Header & body fonts", pairingBox);
        pairingRow.Children.Add(FormBuilders.SampleBox(fontSample));
        form.Children.Add(pairingRow);

        var codeFonts = FontCatalog.CodeFonts.ToList();
        var codeFontBox = new ComboBox { MinWidth = 300 };
        foreach (string font in codeFonts) codeFontBox.Items.Add(font);
        codeFontBox.SelectedIndex = codeFonts.IndexOf(_fontChoice.Code);
        var codeSample = new TextBlock
        {
            Text = "for number in range(10):  # code samples use this font",
            FontSize = 12,
            FontFamily = FormBuilders.BundledFontFamily(_fontChoice.Code),
        };
        codeFontBox.SelectionChanged += (_, _) =>
        {
            if (codeFontBox.SelectedIndex >= 0)
            {
                _fontChoice = _fontChoice with { Code = codeFonts[codeFontBox.SelectedIndex] };
                codeSample.FontFamily = FormBuilders.BundledFontFamily(codeFonts[codeFontBox.SelectedIndex]);
            }
        };
        var codeFontRow = FormBuilders.LabeledRow("Code font", codeFontBox);
        codeFontRow.Children.Add(FormBuilders.SampleBox(codeSample));
        form.Children.Add(codeFontRow);

        var markerToggle = new ToggleSwitch { IsOn = _showsMarker, OnContent = "", OffContent = "" };
        markerToggle.Toggled += (_, _) => { _showsMarker = markerToggle.IsOn; RefreshFontSample(); };
        var markerRow = FormBuilders.LabeledRow("Show section marker in the site title", markerToggle);
        _markerCaption = FormBuilders.ExampleCaption(WizardWording.ForACourse.SectionMarkerCaption);
        markerRow.Children.Add(_markerCaption);
        form.Children.Add(markerRow);

        var gradeToggle = new ToggleSwitch { IsOn = _showsGrade, OnContent = "", OffContent = "" };
        _gradeToggle = gradeToggle;
        gradeToggle.Toggled += (_, _) =>
        {
            // Set by FollowTheClubInTheGrade, which has already said so: not the teacher's.
            if (gradeToggle.IsOn == _showsGrade) return;
            _showsGrade = gradeToggle.IsOn;
            _teachersGradeChoice = _showsGrade;
            RefreshGradeWarning();
            RefreshFontSample();
        };
        var gradeRow = FormBuilders.LabeledRow("Show the grade in the site title", gradeToggle);
        gradeRow.Children.Add(_gradeWarningSlot);
        _gradeCaption = FormBuilders.ExampleCaption(WizardWording.ForACourse.GradeCaption);
        gradeRow.Children.Add(_gradeCaption);
        form.Children.Add(gradeRow);

        // -------- Behaviour --------
        form.Children.Add(FormBuilders.SectionHeaderWithCaption("Behaviour", null));
        var expandBox = new ComboBox { MinWidth = 300 };
        expandBox.Items.Add("Chevron or folder name");
        expandBox.Items.Add("Chevron only (name opens the folder)");
        expandBox.SelectedIndex = _expandOnFolderClick ? 0 : 1;
        expandBox.SelectionChanged += (_, _) => _expandOnFolderClick = expandBox.SelectedIndex == 0;
        form.Children.Add(FormBuilders.LabeledRow("Sidebar folders expand when clicking", expandBox));

        var readTimeToggle = new ToggleSwitch { IsOn = _showReadingTime, OnContent = "", OffContent = "" };
        readTimeToggle.Toggled += (_, _) => _showReadingTime = readTimeToggle.IsOn;
        form.Children.Add(FormBuilders.LabeledRow("Show page read-time estimates to students", readTimeToggle));

        // -------- Publishing --------
        var deployingHeader = (StackPanel)FormBuilders.SectionHeaderWithCaption("Deploying", PublishingDestinations.WizardCaption);
        AutomationProperties.SetAutomationId(deployingHeader.Children[^1], "wizardDeployingCaption");
        _deployingArea.Children.Add(deployingHeader);
        form.Children.Add(_deployingArea);
        _publishingChoice = new PublishingChoiceView(_window,
            () => _deployTarget,
            v =>
            {
                _deployTarget = v;
                // A destination can never be both primary and additional at
                // once — the SAME guarantee CourseConfiguration.DeployTarget's
                // own setter gives an existing course, given live here since
                // this wizard's fields have no CourseConfiguration to route
                // through until Create is actually clicked.
                _additionalDeployTargets = CourseConfiguration.PruningAdditionalTargets(_additionalDeployTargets, v);
            },
            () => _deployFolderPath, v => _deployFolderPath = v,
            () => _additionalDeployTargets,
            v => _additionalDeployTargets = v.ToList(),
            onScreen: () => _publishingChoice);
        _publishingChoice.Changed += RefreshCreateEnabled;
        // A deploy folder found gone, or back, re-reads Create (#986).
        _publishingChoice.FoldersLookedAt += RefreshCreateEnabled;
        _deployingArea.Children.Add(_publishingChoice.Root);

        // -------- Structure (long lists stay collapsed) --------
        var structureHeader = new StackPanel { Spacing = 2, Margin = new Thickness(0, 18, 0, 4) };
        structureHeader.Children.Add(new TextBlock { Text = "Structure", FontSize = 18, FontWeight = FontWeights.SemiBold });
        structureHeader.Children.Add(_structureCaption);
        form.Children.Add(structureHeader);
        form.Children.Add(_structureLockedNote);

        var lcsToggle = new ToggleSwitch { IsOn = _useLcs, OnContent = "", OffContent = "" };
        lcsToggle.Toggled += (_, _) =>
        {
            bool wasLcs = _useLcs;
            if (lcsToggle.IsOn == wasLcs) return;
            _useLcs = lcsToggle.IsOn;
            _sharedFolders = ClubFill.SharedFoldersAfterTheTerminologySwitch(IsClub, _sharedFolders, _useLcs);
            _sharedFiles = WizardDefaults.SwitchingFactoryItems(_sharedFiles,
                _useLcs ? WizardDefaults.LcsSharedFiles : WizardDefaults.SharedFiles,
                wasLcs ? WizardDefaults.LcsSharedFiles : WizardDefaults.SharedFiles);
            RebuildStructureLists();   // the editors re-read the swapped lists
        };
        AutomationProperties.SetAutomationId(lcsToggle, "lcsTerminologyToggle");
        // The label is Russell's (ruling 105); it stands alone.
        _structureEditorArea.Children.Add(FormBuilders.LabeledRow(WizardWording.TerminologySwitchLabel, lcsToggle));
        AutomationProperties.SetAutomationId(_structureExpander, "structureDisclosure");
        _structureEditorArea.Children.Add(_structureExpander);
        // Marks sits OUTSIDE the "Folders and files" disclosure: a teacher who
        // never opens that expander still has to be able to say what counts.
        _structureEditorArea.Children.Add(_marksArea);
        RebuildStructureLists();
        form.Children.Add(_structureEditorArea);
        RefreshStructureArea();

        // -------- Footer --------
        form.Children.Add(FormBuilders.SectionHeaderWithCaption("Footer", null));
        form.Children.Add(FormBuilders.ExampleCaption(
            "Optional: type or paste HTML below to appear at the bottom of every page on your site — many teachers use a Creative Commons licence notice. Leave the box empty for no footer."));
        var footerBox = new TextBox
        {
            AcceptsReturn = true,
            MinHeight = 60,
            FontFamily = new FontFamily("Consolas"),
            PlaceholderText = "For example: This site is licensed under <a href=\"…\">CC BY 4.0</a>.",
        };
        // Named by its section's heading, as the mac's footer box is (#1012, #1020).
        AutomationProperties.SetName(footerBox, "Footer");
        AutomationProperties.SetAutomationId(footerBox, "footerEditor");
        footerBox.TextChanged += (_, _) => _footerHtml = footerBox.Text;
        form.Children.Add(footerBox);

        // -------- Advanced --------
        // Last and folded, the mac's: what a teacher rarely needs to touch
        // does not compete with what almost everyone sets.
        foreach (string code in LocaleCatalog.Codes) _localeBox.Items.Add(LocaleCatalog.DisplayName(code));
        _localeBox.SelectedIndex = LocaleCatalog.Codes.ToList().IndexOf(WizardDefaults.DefaultLocale);
        AutomationProperties.SetAutomationId(_localeBox, "newCourseLocalePicker");
        var advanced = new Expander
        {
            Header = "Advanced",
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Margin = new Thickness(0, 18, 0, 0),
            Content = FormBuilders.LabeledRow(CourseSettingsWording.LocaleLabel, _localeBox),
        };
        AutomationProperties.SetAutomationId(advanced, "advancedDisclosure");
        form.Children.Add(advanced);

        return form;
    }

    // ---- Keeping the course for reference (#823) --------------------------

    /// <summary>The choice under the course code: every shape it takes, one shown at a time (<see cref="RefreshReferenceChoice"/>).</summary>
    private StackPanel BuildReferenceChoice()
    {
        AutomationProperties.SetAutomationId(_referenceBox, "referenceToggle");
        AutomationProperties.SetAutomationId(_referenceYearBox, "referenceSchoolYearPicker");
        AutomationProperties.SetAutomationId(_referenceGroupBox, "referenceGroupPicker");
        AutomationProperties.SetAutomationId(_referenceOffer, "referenceOffer");
        AutomationProperties.SetAutomationId(_noReadyMadePages, "noReadyMadePagesForReference");

        _referenceToggleRows.Children.Add(_referenceBox);
        _referenceToggleRows.Children.Add(FormBuilders.ExampleCaption(ReferenceCreation.Wording["toggleCaption"]));
        _referenceToggleRows.Children.Add(_referenceYearBox);
        _referenceToggleRows.Children.Add(_referenceGroupBox);
        _referenceBox.Checked += (_, _) => OnReferenceBoxChanged();
        _referenceBox.Unchecked += (_, _) => OnReferenceBoxChanged();
        _referenceYearBox.SelectionChanged += (_, _) => { RefreshCodeValidation(); RefreshCreateEnabled(); };
        _referenceGroupBox.SelectionChanged += (_, _) => { RefreshCodeValidation(); RefreshCreateEnabled(); };

        var keepForReference = new Button { Content = ReferenceCreation.Wording["offerButton"], HorizontalAlignment = HorizontalAlignment.Left };
        AutomationProperties.SetAutomationId(keepForReference, "keepForReferenceButton");
        keepForReference.Click += (_, _) =>
        {
            _referenceBox.IsChecked = true;
            _referenceBox.Focus(FocusState.Programmatic);   // the button has just gone; the choice it made is where it was
        };
        _referenceOfferRow.Children.Add(_referenceOffer);
        _referenceOfferRow.Children.Add(keepForReference);

        var choice = new StackPanel();
        choice.Children.Add(_referenceToggleRows);
        choice.Children.Add(_referenceOfferRow);
        choice.Children.Add(_noReadyMadePages);
        RefreshReferenceChoice();
        return choice;
    }

    /// <summary>
    /// The choice went on or off. On takes the ready-made pages, which are the
    /// whole of a reference course, exactly as turning their own toggle on does.
    /// </summary>
    private void OnReferenceBoxChanged()
    {
        if (KeepsForReference && !_prepopulate)
        {
            _prepopulate = true;
            RestoreGenericStructure();
            RebuildStructureLists();
        }
        RefreshReferenceChoice();
        RefreshCodeValidation();
        RefreshStartingContent();
        RefreshStructureArea();
        RefreshCreateEnabled();
    }

    /// <summary>
    /// Draws the choice for the code typed now, withholds the Deploying
    /// section while it is on, and names the button for what it will make.
    /// </summary>
    private void RefreshReferenceChoice()
    {
        ReferenceChoice choice = OfferedChoice;
        static Visibility ShownWhen(bool shown) => shown ? Visibility.Visible : Visibility.Collapsed;
        _referenceToggleRows.Visibility = ShownWhen(choice == ReferenceChoice.Toggle);
        _referenceYearBox.Visibility = ShownWhen(KeepsForReference);
        _referenceGroupBox.Visibility = ShownWhen(KeepsForReference && _referenceGroupBox.Items.Count > 1);
        _referenceOfferRow.Visibility = ShownWhen(choice == ReferenceChoice.OfferUnderTheRefusal);
        _referenceOffer.Text = ReferenceCreation.Say("offerUnderTheRefusal", NormalizedCode);
        _noReadyMadePages.Visibility = ShownWhen(choice == ReferenceChoice.NoReadyMadePages);
        _noReadyMadePages.Text = ReferenceCreation.Say("noReadyMadePages", NormalizedCode);
        _deployingArea.Visibility = ShownWhen(!MakesAReferenceCourse);
        if (!_started)
            PrimaryButtonText = MakesAReferenceCourse
                ? ReferenceCreation.Wording["createButton"]
                : WizardWording.Panel(IsClub).CreateButton;
    }

    // ---- Starting content and structure ----------------------------------

    /// <summary>
    /// The Starting Content section follows the typed course code, in three
    /// blocks that are SIBLINGS rather than branches of one if (#250): the
    /// ready-made pages toggle when a payload exists for the code; the
    /// subject's skeleton whenever one is OFFERED — which, since #250, includes
    /// a code whose ready-made pages were just turned down; and the curriculum
    /// toggles below the skeleton toggle (#252), because a declined payload
    /// keeps its curriculum when the skeleton is kept. Rebuilt on every code
    /// change; toggle values survive in the fields.
    /// </summary>
    private void RefreshStartingContent()
    {
        _startingContentBody.Children.Clear();
        if (IsClub)
        {
            // No skeleton, no ready-made pages, no curriculum (#274): both are
            // Unit/Day pages, which a numbered course does not read as class pages.
            var note = FormBuilders.ExampleCaption(WizardWording.ClubStartingContentNote);
            AutomationProperties.SetAutomationId(note, "clubStartingContentNote");
            _startingContentBody.Children.Add(note);
            return;
        }
        bool hasContent = ExampleContentCatalog.HasContent(ExampleContentRoot, NormalizedCode);
        // Not asked of a course kept for reference: the ready-made pages are the whole of it.
        if (hasContent && !MakesAReferenceCourse)
        {
            var prepopToggle = new ToggleSwitch { IsOn = _prepopulate, OnContent = "", OffContent = "" };
            AutomationProperties.SetAutomationId(prepopToggle, "prepopulateToggle");
            var prepopRow = FormBuilders.LabeledRow("Pre-populate course with example content", prepopToggle);
            prepopRow.Children.Add(FormBuilders.ExampleCaption(
                "Working pages written for this course — keep, edit, or delete them as you build your own site. The example content also chooses the course's folders and files, so they fit the pages."));
            _startingContentBody.Children.Add(prepopRow);

            // The example-content toggle moves the editor exactly as the
            // skeleton toggle does, in both directions: OFF adopts the
            // skeleton it has just revealed, ON restores (wizard.skeletonToggle
            // → declineExampleContent / takeExampleContent). The way back is
            // not optional — without it a teacher who declines and then changes
            // their mind gets a different file from the one they would have got.
            prepopToggle.Toggled += (_, _) =>
            {
                if (prepopToggle.IsOn == _prepopulate) return;
                _prepopulate = prepopToggle.IsOn;
                if (_prepopulate) RestoreGenericStructure();
                else AdoptSkeletonStructure();
                RefreshSkeletonBlock();
                RefreshCurriculumBlock();
                RebuildStructureLists();   // whether the curriculum pages are offered moves what is needed
                RefreshStructureArea();
            };
        }
        _startingContentBody.Children.Add(_skeletonBlock);
        _startingContentBody.Children.Add(_curriculumBlock);
        RefreshSkeletonBlock();
        RefreshCurriculumBlock();
    }

    private readonly StackPanel _skeletonBlock = new() { Spacing = 6 };
    private readonly StackPanel _curriculumBlock = new() { Spacing = 6 };

    /// <summary>
    /// The skeleton toggle, shown whenever a skeleton is OFFERED
    /// (<see cref="SkeletonCatalog.HasSkeleton"/> with whether the teacher is
    /// taking the ready-made pages), and the note for a course starting empty.
    /// </summary>
    private void RefreshSkeletonBlock()
    {
        _skeletonBlock.Children.Clear();
        bool hasContent = ExampleContentCatalog.HasContent(ExampleContentRoot, NormalizedCode);
        if (TakingExampleContent) return;

        if (SkeletonForCode() is { } skeleton)
        {
            var skeletonToggle = new ToggleSwitch { IsOn = _startsFromSkeleton, OnContent = "", OffContent = "" };
            AutomationProperties.SetAutomationId(skeletonToggle, "skeletonToggle");
            var skeletonRow = FormBuilders.LabeledRow(SkeletonToggleLabel(skeleton), skeletonToggle);
            AutomationProperties.SetAutomationId(skeletonRow.Children[0], "skeletonToggleLabel");
            // The caption's opening clause ("There is no ready-made course for
            // this code") is false for a code whose pages were declined one
            // question ago, so that code reads its own sentence.
            var caption = FormBuilders.ExampleCaption(hasContent
                ? WizardWording.SkeletonToggleCaptionWhenExampleContentIsDeclined
                : WizardWording.SkeletonToggleCaption);
            AutomationProperties.SetAutomationId(caption, hasContent
                ? "skeletonToggleCaptionWhenExampleContentIsDeclined"
                : "skeletonToggleCaption");
            skeletonRow.Children.Add(caption);
            _skeletonBlock.Children.Add(skeletonRow);

            // With the toggle off the course starts empty, and says so.
            var offNote = CourseStartingEmptyNote(hasContent);
            offNote.Visibility = _startsFromSkeleton ? Visibility.Collapsed : Visibility.Visible;
            _skeletonBlock.Children.Add(offNote);

            skeletonToggle.Toggled += (_, _) =>
            {
                if (skeletonToggle.IsOn == _startsFromSkeleton) return;
                _startsFromSkeleton = skeletonToggle.IsOn;
                offNote.Visibility = _startsFromSkeleton ? Visibility.Collapsed : Visibility.Visible;
                if (_startsFromSkeleton) AdoptSkeletonStructure();
                else RestoreGenericStructure();
                RefreshCurriculumBlock();
                RebuildStructureLists();   // also when the lists are the teacher's own and stayed
            };
        }
        else
        {
            _skeletonBlock.Children.Add(CourseStartingEmptyNote(hasContent));
        }
    }

    /// <summary>
    /// "Start from a … skeleton" for a family. The GENERAL family reads its
    /// own sentence outright, since its label ("This Course") was written for
    /// the skeleton's pages and rendered "Start from a this course skeleton".
    /// </summary>
    private static string SkeletonToggleLabel(SkeletonCatalog.Family skeleton) =>
        WizardWording.SkeletonToggleLabel(skeleton.Name, skeleton.Label);

    /// <summary>
    /// The note for a course that will start with empty folders: THREE
    /// situations, TWO sentences (<c>wizard.whenTheNoteIsShown</c>). A code
    /// with ready-made pages that were declined, and whose skeleton was then
    /// declined too, reads <see cref="WizardWording.NoStartingContentNote"/> —
    /// "isn't available for this course code yet" is false to somebody who was
    /// offered it one question ago — under its OWN automation id, so a UI test
    /// can say which sentence a teacher is reading.
    /// </summary>
    private static TextBlock CourseStartingEmptyNote(bool readyMadePagesWereDeclined)
    {
        var note = FormBuilders.ExampleCaption(readyMadePagesWereDeclined
            ? WizardWording.NoStartingContentNote
            : WizardWording.NoExampleContentNote);
        AutomationProperties.SetAutomationId(note, readyMadePagesWereDeclined
            ? "noStartingContentNote"
            : "noExampleContentNote");
        return note;
    }

    /// <summary>
    /// Whether the curriculum pages are on offer for this course
    /// (<see cref="CourseConfiguration.CurriculumPagesOffered"/>, #252): taking
    /// the ready-made pages, or declining them and keeping the skeleton.
    /// </summary>
    private bool CurriculumPagesOffered => CourseConfiguration.CurriculumPagesOffered(
        ExampleContentRoot, SkeletonsRoot, NormalizedCode, TakingExampleContent, _startsFromSkeleton);

    /// <summary>
    /// The three curriculum toggles, for a code whose payload declares a
    /// curriculum folder. They sit BELOW the skeleton toggle (#252).
    /// </summary>
    private void RefreshCurriculumBlock()
    {
        _curriculumBlock.Children.Clear();
        if (!ExampleContentCatalog.IncludesCurriculum(ExampleContentRoot, NormalizedCode)) return;
        bool offered = CurriculumPagesOffered;

        var curriculumToggle = new ToggleSwitch
        {
            IsOn = _includeCurriculum,
            IsEnabled = offered,
            OnContent = "",
            OffContent = "",
        };
        AutomationProperties.SetAutomationId(curriculumToggle, "curriculumToggle");
        // Named by SpecialNames.CurriculumFolderBlockedByCurriculumPages,
        // so the label has to be built the same way the sentence is -
        // and it is per-province, because a BC teacher told to turn off
        // the Ontario switch has no such switch.
        var curriculumRow = FormBuilders.LabeledRow(
            SpecialNames.CurriculumPagesSwitchLabel(JurisdictionForCode()), curriculumToggle);
        curriculumRow.Children.Add(FormBuilders.ExampleCaption(
            "Every expectation as its own page, so lessons and tasks can link to exactly what they address"));
        _curriculumBlock.Children.Add(curriculumRow);

        var coverageToggle = new ToggleSwitch
        {
            IsOn = _includeCurriculumCoverage,
            IsEnabled = offered && _includeCurriculum,
            OnContent = "",
            OffContent = "",
        };
        AutomationProperties.SetAutomationId(coverageToggle, "curriculumCoverageToggle");
        // Named by SpecialNames.CurriculumFolderBlockedByCoverageMap and
        // LastGradedFolderBlockedWizard - see the note in CourseSettingsView.
        var coverageRow = FormBuilders.LabeledRow(SpecialNames.CoverageSwitchLabelInWizard, coverageToggle);
        coverageRow.Children.Add(FormBuilders.ExampleCaption(
            "Generates a page showing which specific and overall expectations are addressed"));
        _curriculumBlock.Children.Add(coverageRow);

        var coverageNotesToggle = new ToggleSwitch
        {
            IsOn = _includeCoverageNotes,
            IsEnabled = offered && _includeCurriculum && _includeCurriculumCoverage,
            OnContent = "",
            OffContent = "",
        };
        AutomationProperties.SetAutomationId(coverageNotesToggle, "curriculumCoverageNotesToggle");
        var coverageNotesRow = FormBuilders.LabeledRow("Explain the map on the page", coverageNotesToggle);
        coverageNotesRow.Children.Add(FormBuilders.ExampleCaption(
            "Shows “What counts” and “Reading it honestly” sections on the page"));
        _curriculumBlock.Children.Add(coverageNotesRow);

        curriculumToggle.Toggled += (_, _) =>
        {
            _includeCurriculum = curriculumToggle.IsOn;
            RebuildStructureLists();
            coverageToggle.IsEnabled = CurriculumPagesOffered && _includeCurriculum;
            if (!_includeCurriculum) coverageToggle.IsOn = false;
            coverageNotesToggle.IsEnabled = CurriculumPagesOffered && _includeCurriculum && _includeCurriculumCoverage;
            if (!_includeCurriculum) coverageNotesToggle.IsOn = false;
        };

        coverageToggle.Toggled += (_, _) =>
        {
            _includeCurriculumCoverage = coverageToggle.IsOn;
            // Named by the blocked sentences of the folder lists and of the
            // Marks list, so both are drawn again against the new answer.
            RebuildStructureLists();
            coverageNotesToggle.IsEnabled = CurriculumPagesOffered && _includeCurriculum && _includeCurriculumCoverage;
            if (!_includeCurriculumCoverage) coverageNotesToggle.IsOn = false;
        };

        coverageNotesToggle.Toggled += (_, _) => _includeCoverageNotes = coverageNotesToggle.IsOn;
    }

    /// <summary>
    /// When a course code with no example content is entered, offer the
    /// folders its SUBJECT wants rather than the school-neutral factory list —
    /// a music course opens with Repertoire and Warm-Ups, a chemistry course
    /// with Investigations and Safety in the Lab. The lists stay editable; a
    /// list the teacher has already changed is left alone
    /// (<see cref="SkeletonCatalog.StructureToAdopt"/>). Mirrors the mac's
    /// <c>adoptSkeletonStructure()</c>.
    ///
    /// <para>The editor must show what will actually be created. Writing the
    /// key while leaving the generic defaults on screen was rejected: a wizard
    /// that lies about what it is about to make is a worse product than one
    /// that never asked.</para>
    /// </summary>
    private void AdoptSkeletonStructure()
    {
        // The guard is HERE, at the entry point, not on the toggle: adoption
        // runs on every code change, so a teacher who declined the skeleton
        // and then corrected a typo must not be handed it back.
        if (!_startsFromSkeleton) return;
        if (IsClub) return;   // a club takes no skeleton (wizard.clubToggle.fillRule)
        var skeleton = SkeletonCatalog.StructureToAdopt(
            ExampleContentRoot, SkeletonsRoot, NormalizedCode, TakingExampleContent, _sharedFolders,
            WizardDefaults.SharedFolders, WizardDefaults.LcsSharedFolders);
        if (skeleton is null) return;
        _adopted = WizardStructure.Adopting(skeleton);
        ApplyLists(_adopted);
        RebuildStructureLists();
    }

    /// <summary>The editor's five lists, as the pure seam reads them.</summary>
    private WizardStructure.Lists CurrentLists() =>
        new(_sharedFolders, _sharedFiles, _perSectionFolders, _perSectionFiles, _gradedFolders);

    private void ApplyLists(WizardStructure.Lists lists)
    {
        _sharedFolders = lists.SharedFolders.ToList();
        _sharedFiles = lists.SharedFiles.ToList();
        _perSectionFolders = lists.PerSectionFolders.ToList();
        _perSectionFiles = lists.PerSectionFiles.ToList();
        _gradedFolders = lists.GradedFolders?.ToList();
    }

    /// <summary>
    /// The other direction: the toggle went off, so the skeleton's folders
    /// leave the editor and the generic defaults come back. A one-way
    /// adoption is this feature's bug in miniature — the editor would keep
    /// showing a subject's folders for a course about to be made without them.
    ///
    /// <para>List by list, against what the adoption put there: a list the
    /// teacher has edited since — a folder added or removed, a file renamed,
    /// the LCS switch flipped, a marks box unticked — is theirs and is left
    /// exactly as it is, and only the untouched ones go back to the defaults.
    /// (An earlier version asked a single question of the shared folders and
    /// replaced all five lists on the answer, which discarded an edited file
    /// list and, after an LCS flip, silently restored nothing at all.)</para>
    /// </summary>
    private void RestoreGenericStructure()
    {
        if (_adopted is null) return;
        ApplyLists(WizardStructure.RestoringDefaults(CurrentLists(), _adopted, _useLcs));
        _adopted = null;
        RebuildStructureLists();
    }

    /// <summary>
    /// Pre-populating LOCKS the structure: the editor (and the terminology
    /// switch) give way to a caption explaining that the example content
    /// chooses the layout, and return when the toggle goes off.
    /// </summary>
    private void RefreshStructureArea()
    {
        bool locked = StructureComesFromExampleContent;
        _structureLockedNote.Visibility = locked ? Visibility.Visible : Visibility.Collapsed;
        _structureEditorArea.Visibility = locked ? Visibility.Collapsed : Visibility.Visible;
        _structureCaption.Text = locked ? "Chosen by the example content" : WizardWording.Panel(IsClub).StructureCaption;
    }

    /// <summary>
    /// The marks pool as it stands, seeded from the folders the course
    /// currently has and reconciled whenever those change.
    ///
    /// <para>Seeded with the historical rule rather than left empty: a brand
    /// new course starts with exactly the marks it would have had before this
    /// key existed, written down explicitly instead of inferred every build.
    /// Reconciled so a folder the teacher removes in the wizard cannot survive
    /// in a pool that would then match nothing on disk.</para>
    /// </summary>
    private List<string> CurrentGradedFolders()
    {
        var actual = _sharedFolders.Concat(_perSectionFolders).ToList();
        _gradedFolders = _gradedFolders is null
            ? GradedFolderRule.InferredPool(actual)
            : GradedFolderRule.Reconciled(_gradedFolders, actual);
        return _gradedFolders;
    }

    /// <summary>
    /// The wizard's protection context.
    ///
    /// <para>The switch values are EFFECTIVE, not raw. A parent switch being
    /// off leaves its children disabled but still reading true, and blocking a
    /// removal on a disabled switch is a deadlock: the teacher is told to turn
    /// off a control they cannot reach. `include_curriculum_coverage` is
    /// computed exactly as `BuildConfiguration` writes it, and
    /// `include_curriculum_pages` likewise, so the rule and the file cannot
    /// disagree about what is on.</para>
    /// </summary>
    /// <summary>
    /// The wizard's curriculum folders: the payload's declared folder (and any
    /// the teacher ticked), counted as holding pages while the curriculum pages
    /// are being installed.
    /// </summary>
    private CurriculumFolderRule.Resolution WizardCurriculum()
    {
        string? declared = ExampleContentCatalog.CurriculumFolder(ExampleContentRoot, NormalizedCode);
        var withPages = CurriculumPagesOffered && _includeCurriculum && declared is not null
            ? new[] { declared } : Array.Empty<string>();
        return CurriculumFolderRule.Resolve(WizardCurriculumNames(), _sharedFolders, withPages);
    }

    /// <summary>The names the wizard's course will declare: the payload's folder, then whatever the teacher ticked.</summary>
    private List<string> WizardCurriculumNames()
    {
        string? declared = ExampleContentCatalog.CurriculumFolder(ExampleContentRoot, NormalizedCode);
        var names = (_curriculumFoldersChosen ?? new List<string>()).ToList();
        if (declared is not null && !names.Contains(declared, StringComparer.OrdinalIgnoreCase)) names.Insert(0, declared);
        return names;
    }

    /// <summary>The curriculum folders the teacher ticked in the wizard, or null when they never touched the list.</summary>
    private List<string>? _curriculumFoldersChosen;

    private ProtectionContext WizardProtection() => new(
        InWizard: true,
        CurriculumCoverageEnabled: CourseConfiguration.NewCourseCoverageEnabled(
            CurriculumPagesOffered, _includeCurriculum, _includeCurriculumCoverage),
        CurriculumPagesEnabled: CurriculumPagesOffered && _includeCurriculum,
        Jurisdiction: JurisdictionForCode(),
        // #345: the payload's DECLARED folder, not null — the wizard has no
        // disk, so it counts that folder as holding pages while they are being
        // installed (curriculumFoldersResolution), and protects it by name
        // (curriculumFolderProtection's DeclaredPayloadFolder).
        ResolvedCurriculumFolder: WizardCurriculum().Resolved.FirstOrDefault(),
        ResolvedCurriculumFolders: WizardCurriculum().Resolved,
        DeclaredPayloadFolder: ExampleContentCatalog.CurriculumFolder(ExampleContentRoot, NormalizedCode),
        GradedFolders: CurrentGradedFolders(),
        PerSectionFolders: _perSectionFolders,
        // The literal "All Classes" is always protected; besides it, only a
        // club's folder by the name its row gives (#267/#274), as the mac's
        // wizard does. Never the guess (#431): it protected the FIRST folder of
        // a list with no "class" in it, and missed "All Meetings" entirely.
        ResolvedClassFolder: IsClub ? ClassFolderRule.ProtectedName(_classFolderBox.Text) : null,
        // The word the teacher chose for the club, as the mac's wizard (#1031).
        Noun: IsClub ? ChosenNoun : ClassNoun.Class);

    /// <summary>
    /// Which province's curriculum the switch offers, so the blocked sentence
    /// names the switch a teacher can actually see rather than always saying
    /// "Ontario".
    ///
    /// <para>Read from the PROVINCE DROPDOWN, which is the control that decides
    /// what the wizard's own label says — so the label and the sentence always
    /// agree, which is the property that matters here. The mac derives it from
    /// the course CODE instead, so an Ontario-selected teacher typing a BC code
    /// sees a different sentence on each platform. Noted in documentation/12-windows-app.md.</para>
    /// </summary>
    private string JurisdictionForCode() =>
        _province == "BC" ? "British Columbia" : SpecialNames.DefaultJurisdiction;

    private void RecordWizardRemovalBlocked(string list, string name, string reason) =>
        ActivityTrail.Note(ActivityTrail.Event.RemovalBlocked,
            $"new course {NormalizedCode}: could not remove \u201C{name}\u201D from {list} - {reason}");

    /// <summary>
    /// Recreate the four list editors AND the marks list — for a change that
    /// altered which folders exist, or a switch that altered which are needed.
    /// </summary>
    private void RebuildStructureLists()
    {
        RebuildFolderEditors();
        RebuildMarksList();
    }

    /// <summary>Draws one folder list again: a folder taken off one list can make the last in the other needed.</summary>
    private Action? _redrawSharedFolders, _redrawPerSectionFolders;

    /// <summary>
    /// Just the four list editors, for a change that altered which rows are
    /// BLOCKED without altering which folders exist: a tick in the marks list. Rebuilding the marks list from inside its own
    /// checkbox handler would destroy the control mid-event.
    /// </summary>
    private void RebuildFolderEditors()
    {
        var lists = new StackPanel { Spacing = 4 };
        // No onRemoved/onAdded: a course that does not exist yet has nothing to
        // exclude from. The protection closures ARE passed, because the floors
        // they enforce are about the course being built, not about a build.
        lists.Children.Add(FormBuilders.StringListEditor("Shared folders", false,
            () => _sharedFolders, v => _sharedFolders = v, () => { RebuildMarksList(); _redrawPerSectionFolders?.Invoke(); },
            protectionFor: name => ItemProtectionRule.For(name, ItemList.SharedFolders, WizardProtection()),
            onRemovalBlocked: (name, reason) => RecordWizardRemovalBlocked("the shared folders", name, reason),
            givesRedraw: redraw => _redrawSharedFolders = redraw));
        lists.Children.Add(FormBuilders.StringListEditor("Shared files", true,
            () => _sharedFiles, v => _sharedFiles = v, () => { },
            protectionFor: name => ItemProtectionRule.For(name, ItemList.SharedFiles, WizardProtection()),
            onRemovalBlocked: (name, reason) => RecordWizardRemovalBlocked("the shared files", name, reason)));
        lists.Children.Add(FormBuilders.StringListEditor("Per-section folders", false,
            () => _perSectionFolders, v => _perSectionFolders = v, () => { RebuildMarksList(); _redrawSharedFolders?.Invoke(); },
            protectionFor: name => ItemProtectionRule.For(name, ItemList.PerSectionFolders, WizardProtection()),
            onRemovalBlocked: (name, reason) => RecordWizardRemovalBlocked("the per-section folders", name, reason),
            givesRedraw: redraw => _redrawPerSectionFolders = redraw));
        lists.Children.Add(FormBuilders.StringListEditor("Per-section files", true,
            () => _perSectionFiles, v => _perSectionFiles = v, () => { },
            protectionFor: name => ItemProtectionRule.For(name, ItemList.PerSectionFiles, WizardProtection()),
            onRemovalBlocked: (name, reason) => RecordWizardRemovalBlocked("the per-section files", name, reason)));
        _structureExpander.Content = lists;
    }

    /// <summary>
    /// The Marks checklist, rebuilt whenever the folder lists change so a
    /// folder that has just been added can be ticked and one that has gone
    /// stops being offered.
    /// </summary>
    private void RebuildMarksList()
    {
        _marksArea.Children.Clear();
        _marksArea.Children.Add(FormBuilders.MembershipToggleList(GradedFolderRule.ListTitle,
            _sharedFolders.Concat(_perSectionFolders).ToList(),
            CurrentGradedFolders,
            v => _gradedFolders = v,
            // A second ticked folder unblocks the first in the lists above.
            RebuildFolderEditors,
            name => ItemProtectionRule.For(name, ItemList.GradedFolders, WizardProtection()),
            (name, reason) => RecordWizardRemovalBlocked("the marks list", name, reason)));
        // Below the list, for the reason in GradedFolderRule.Caption.
        _marksArea.Children.Add(FormBuilders.ExampleCaption(WizardWording.Panel(IsClub).GradedFolderCaption));

        // Curriculum folders (#345, specialNames.curriculumFoldersOffer): only
        // with two or more candidates — an LCS course from scratch has Ontario
        // AND College Board — and nothing ticked for the teacher until they
        // tick it, since the wizard has no pages yet. The key is written only
        // when they touched the list (_curriculumFoldersChosen).
        var names = WizardCurriculumNames();
        var offered = CurriculumFoldersOffer.Offered(_sharedFolders, names);
        if (offered.Count > 0)
        {
            List<string> Ticked() => CurriculumFoldersOffer.Ticked(_sharedFolders, WizardCurriculumNames(), WizardCurriculum().Mapped);
            var list = FormBuilders.MembershipToggleList(CurriculumFoldersOffer.Label, offered, Ticked,
                v => _curriculumFoldersChosen = v.ToList(),
                RebuildFolderEditors,
                name =>
                {
                    var ticked = Ticked();
                    return ticked.Count == 1 && ticked.Contains(name, StringComparer.OrdinalIgnoreCase)
                        ? ItemProtection.Blocked(CurriculumFoldersOffer.LastStaysTicked)
                        : ItemProtection.Ordinary;
                },
                (name, reason) => RecordWizardRemovalBlocked("the curriculum folders", name, reason));
            AutomationProperties.SetAutomationId(list, "curriculumFoldersList");
            _marksArea.Children.Add(list);
            _marksArea.Children.Add(FormBuilders.ExampleCaption(CurriculumFoldersOffer.Caption));
        }
    }

    // ---- Validation and auto-fill ---------------------------------------

    /// <summary>
    /// Rows shown in the course-code picker's dropdown: a known code, its
    /// short name, and whether it carries a ready-made example course —
    /// enough for a teacher to find a code by typing part of its NAME rather
    /// than having to already know the code, the way the mac's flyout works.
    /// </summary>
    private sealed class CourseCodeSuggestion
    {
        public string Code { get; init; } = "";
        public string DisplayName { get; init; } = "";

        // A Visibility, not a bool: {Binding} needs no converter when the
        // source property already carries the target property's own type.
        public Visibility BadgeVisibility { get; init; } = Visibility.Collapsed;
    }

    /// <summary>
    /// A two-line row per suggestion — code bold on top, short name beneath,
    /// with an "Example content" badge when a ready-made course exists for
    /// it. Built from a XAML fragment via XamlReader rather than x:Bind,
    /// since this dialog has no .xaml file of its own to declare a
    /// DataTemplate in (WinUI's DataTemplate has no Func&lt;object&gt;
    /// factory constructor to build one purely in code).
    /// </summary>
    private static DataTemplate BuildCodeSuggestionTemplate()
    {
        const string xaml = """
            <DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                          xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <Grid Padding="4" ColumnSpacing="8">
                <Grid.ColumnDefinitions>
                  <ColumnDefinition Width="*"/>
                  <ColumnDefinition Width="Auto"/>
                </Grid.ColumnDefinitions>
                <StackPanel Grid.Column="0" Spacing="0">
                  <TextBlock Text="{Binding Code}" FontWeight="SemiBold"/>
                  <TextBlock Text="{Binding DisplayName}" FontSize="12" Opacity="0.7" TextTrimming="CharacterEllipsis"/>
                </StackPanel>
                <Border Grid.Column="1" Background="{ThemeResource AccentFillColorDefaultBrush}"
                        CornerRadius="8" Padding="6,1,6,1" VerticalAlignment="Center"
                        Visibility="{Binding BadgeVisibility}">
                  <TextBlock Text="Example content" FontSize="12" Foreground="White"/>
                </Border>
              </Grid>
            </DataTemplate>
            """;
        return (DataTemplate)XamlReader.Load(xaml);
    }

    /// <summary>
    /// Filters the CURRENTLY SELECTED province's catalog by whatever has
    /// been typed so far, matching against the code AND its names — so a
    /// teacher can find "ICS3U" by typing "computer science" just as easily
    /// as by typing the code itself. The province picker narrows this list
    /// only; it never gates typing a code straight through (CourseCodeValidator
    /// and ClubCodeRule below always consult the FULL merged catalog,
    /// regardless of which province is selected here) — matching the mac's
    /// own picker, whose province Picker "narrows its suggestion list, never
    /// gates typing a code straight through" (NewCourseWizardView.swift).
    /// </summary>
    private void RefreshCodeSuggestions()
    {
        string typed = _codeBox.Text.Trim();
        // Nothing is left to choose for a code already here, and the list lay over the
        // sentence that says so and over the button that helps (#838, ruling 257.1).
        // Its rows go too, since the box opens the list again whenever they change.
        bool isRefusedAsTaken = !MakesAReferenceCourse && ReferenceCreation.IsTakenByACourseHere(typed, CourseFolderNamesHere);
        if (typed.Length == 0 || isRefusedAsTaken)
        {
            _codeBox.ItemsSource = null;
            _codeBox.IsSuggestionListOpen = false;
            return;
        }

        var province = CourseNameCatalogs.ForProvince(_province);
        _codeBox.ItemsSource = CourseCatalog.Matching(province, typed, CourseCatalog.SearchResultLimit)
            .Select(e => new CourseCodeSuggestion
            {
                Code = e.Code,
                DisplayName = e.ShortName,
                BadgeVisibility = ExampleContentCatalog.HasContent(ExampleContentRoot, e.Code)
                    ? Visibility.Visible : Visibility.Collapsed,
            })
            .ToList();
    }

    /// <summary>
    /// Whether the "Short label" box shows, and is written: while "This is a
    /// club" is on, whatever the code (ruling 233.6), and for a club's code
    /// with no grade in it however the box is set.
    /// </summary>
    private bool HasAShortLabelBox(string code) =>
        ClubShortLabel.HasABox(code, IsClub, savedLabel: "", _nameCatalog);

    /// <summary>
    /// The box starts ticked for a code ClubCodeRule calls a club — until the
    /// teacher touches it; after that the box is theirs.
    /// </summary>
    private void PreTickTheClubBox()
    {
        // Never in New Reference Course… (#1144): the rule says why.
        bool club = ClubCodeRule.ClubBoxAfterTyping(NormalizedCode, _nameCatalog, IsClub, _clubTouched, _cameForReference);
        if (IsClub == club) return;
        _settingClubInCode = true;
        try { _clubBox.IsChecked = club; }
        finally { _settingClubInCode = false; }
    }

    /// <summary>
    /// The box moved: give up an adopted skeleton FIRST (the toggle's own
    /// restore), then fill the words the box carries (ClubFill — a field
    /// moves only while it still holds the other choice's value), then let
    /// every word on the panel follow the box (#390).
    /// </summary>
    private void OnClubBoxChanged()
    {
        if (!_settingClubInCode) _clubTouched = true;
        RefreshClubRow();
        FollowTheClubInTheGrade();
        if (IsClub) _referenceBox.IsChecked = false;   // a club takes no ready-made pages, so it is never kept for reference
        if (IsClub) RestoreGenericStructure();

        var filled = ClubFill.Applying(IsClub, new ClubFillFields(
            _sharedFolders, _perSectionFolders,
            IsClub ? ClassFolderRule.Name(null, _perSectionFolders) : _classFolderBox.Text.Trim(),
            ClassPageTerm.Cleaned(_unitWordBox.Text), _headingBox.Text, ChosenNoun), _useLcs);
        _sharedFolders = filled.SharedFolders.ToList();
        _perSectionFolders = filled.PerSectionFolders.ToList();
        _renamingClassFolderInCode = true;
        try { _classFolderBox.Text = filled.ClassFolder; }
        finally { _renamingClassFolderInCode = false; }
        _lastClassFolder = filled.ClassFolder;
        _unitWordBox.Text = filled.UnitWord == ClassPageTerm.DefaultWord && !IsClub ? "" : filled.UnitWord;
        _headingBox.Text = filled.FrontPageHeading;
        _nounBox.SelectedIndex = filled.Noun == ClassNoun.Meeting ? 1 : 0;

        if (!IsClub) AdoptSkeletonStructure();
        RebuildStructureLists();
        RefreshPanelWords();
        RefreshStartingContent();
        RefreshStructureArea();
        RefreshUnitWord();
        RefreshCreateEnabled();
    }

    /// <summary>The grade switch starts off for a club (ruling 238.6), until the teacher sets it.</summary>
    private void FollowTheClubInTheGrade()
    {
        _showsGrade = ClubFill.ShowsGradeInTitle(IsClub, _teachersGradeChoice);
        if (_gradeToggle is not null) _gradeToggle.IsOn = _showsGrade;
        RefreshGradeWarning();
        RefreshFontSample();
    }

    /// <summary>Every course-or-club word on the panel, from the BOX (#390).</summary>
    private void RefreshPanelWords()
    {
        var words = WizardWording.Panel(IsClub);
        if (!_started) PrimaryButtonText = words.CreateButton;
        RefreshReferenceChoice();
        if (_codeLabel is not null) _codeLabel.Text = words.CodeLabel;
        if (_nameLabel is not null) _nameLabel.Text = words.NameLabel;
        if (_markerCaption is not null) _markerCaption.Text = words.SectionMarkerCaption;
        if (_gradeCaption is not null) _gradeCaption.Text = words.GradeCaption;
        if (_unitWordLabel is not null) _unitWordLabel.Text = IsClub ? WizardWording.ClubPageWordRow : "What do you call a unit?";
        _clubRows.Visibility = IsClub ? Visibility.Visible : Visibility.Collapsed;
    }

    private bool _renamingClassFolderInCode;
    private string _lastClassFolder = ClubVocabulary.Course.ClassFolder;

    /// <summary>
    /// The club's class-folder field renames ITS entry in the per-section list
    /// in place, so the folder keeps its place and the recorded name follows.
    /// </summary>
    private void RenameClubClassFolder()
    {
        if (_renamingClassFolderInCode || !IsClub) return;
        string typed = _classFolderBox.Text.Trim();
        int at = _perSectionFolders.IndexOf(_lastClassFolder);
        if (typed.Length > 0 && at >= 0)
        {
            _perSectionFolders[at] = typed;
            _lastClassFolder = typed;
            RebuildStructureLists();
        }
        _classFolderEntry.Show(ClubClassFolderProblem());
    }

    /// <summary>
    /// The folder-rename checks on the club's class folder — empty, a
    /// separator, hidden, Media, section-like, another per-section folder's
    /// name (mac <c>NewCourseWizardView.clubClassFolderProblem</c>).
    /// </summary>
    private string? ClubClassFolderProblem()
    {
        string typed = _classFolderBox.Text.Trim();
        var others = _perSectionFolders.ToList();
        others.Remove(_lastClassFolder);
        return SpecialFolderRenamer.Problem(typed, "", others);
    }

    private void RefreshClubRow() =>
        _shortRow.Visibility = HasAShortLabelBox(_codeBox.Text.Trim().ToUpperInvariant())
            ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>
    /// The name box as the code changes (Round 43 ruling 84): nothing is ever
    /// filled in; its placeholder is the title of the code, else the code. A
    /// name one of the suggested-name buttons put there belongs to the code it
    /// was suggested for and goes with it; a teacher's own typing is never touched.
    /// </summary>
    private void FollowTheCodeInTheName()
    {
        if (_suggestedName is { } suggested && suggested.Code != NormalizedCode)
        {
            if (_nameBox.Text == suggested.Name) _nameBox.Text = "";
            _suggestedName = null;
        }
        _nameBox.PlaceholderText = CourseConfiguration.NameShown("", NormalizedCode, _nameCatalog.DefaultName);
        var names = _nameCatalog.Names(_codeBox.Text);
        _suggestionsRow.Children.Clear();
        if (names is null) { _suggestionsRow.Visibility = Visibility.Collapsed; return; }

        _suggestionsRow.Visibility = Visibility.Visible;
        _suggestionsRow.Children.Add(FormBuilders.ExampleCaption(
            $"Suggested names for {_codeBox.Text.Trim().ToUpperInvariant()}:"));
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        foreach (string suggestion in new[] { names.Short, names.Formal }.Distinct())
        {
            var button = new Button { Content = suggestion, FontSize = 12, Padding = new Thickness(8, 2, 8, 2) };
            button.Click += (_, _) => { _nameBox.Text = suggestion; _suggestedName = (suggestion, NormalizedCode); };
            buttons.Children.Add(button);
        }
        _suggestionsRow.Children.Add(buttons);
    }

    /// <summary>
    /// The live caption under the unit-word field, and its two refusals.
    ///
    /// <para>Shows the teacher what their word produces before they commit to
    /// it, because the word is chosen once — at creation — and renaming a
    /// course already in use is deliberately not offered.</para>
    /// </summary>
    private void RefreshUnitWord()
    {
        string typed = _unitWordBox.Text;
        _unitWordCaption.Text = IsClub
            ? WizardWording.ClubPageWordCaption(ClassPageTerm.Cleaned(typed))
            : ClassPageTerm.Caption(typed);
        _unitWordEntry.Show(ClassPageTerm.Problem(typed));
    }

    /// <summary>Whether the unit word is usable, for the Create button.</summary>
    private bool UnitWordIsUsable => ClassPageTerm.Problem(_unitWordBox.Text) is null;

    private void RefreshSectionsValidation()
    {
        string? problem = SectionNumbersProblem(_sectionsBox.Text);
        _sectionsEntry.Show(problem);
        // The sentence says how to write them, and stands in the example's place.
        _sectionsCaption.Visibility = problem is null ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RefreshGradeWarning()
    {
        string? warning = CourseConfiguration.GradeInTitleWarning(
            _nameBox.Text, _codeBox.Text.Trim().ToUpperInvariant(), _showsGrade);
        StatusColour.SayOrHide(_gradeWarningSlot, warning, StatusKind.Warning);
    }

    /// <summary>
    /// Written for the mistakes people actually make — load-bearing because
    /// the parser silently drops pieces it cannot read ("1,3 5" would
    /// quietly become just section 1).
    /// </summary>
    public static string? SectionNumbersProblem(string text) =>
        SectionNumbersRule.Problem(text);

    public static List<int> ParsedSectionNumbers(string text) =>
        SectionNumbersRule.Parse(text);

    // ---- Creation --------------------------------------------------------

    private void OnPrimaryButton(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        if (_started) return;   // "Close" after completion
        args.Cancel = true;
        _ = StartCreation();
    }

    private void OnCloseButton(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        // StopByUser, not Terminate: closing the dialog is an ending the
        // teacher asked for, and the trail must say so. The 2026-08-19
        // problem report logged this as "failed (exit code -1)", which sent
        // the investigation toward a launcher fault that never existed.
        if (_creator.IsCreating) _creator.Runner.StopByUser();
    }

    /// <summary>
    /// Cancel while the course is being made: the Secondary button then
    /// (BeginProgress), so its click is an answer the Closing rule lets
    /// through, where Escape's close with no answer is refused.
    /// </summary>
    private void OnCancelWhileMaking(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        if (_creator.IsCreating) _creator.Runner.StopByUser();   // StopByUser, as OnCloseButton says why
    }

    private async System.Threading.Tasks.Task StartCreation(ReferenceReplacer.Answer? answer = null)
    {
        if (_isPuttingTheQuestionTogether) return;
        ClearValidation();
        string code = CourseCodeValidator.Normalize(_codeBox.Text);
        if (code.Length == 0) { ShowValidation("Enter a course code."); return; }
        if (CourseCodeProblem() is { } codeProblem) { ShowValidation(codeProblem, withNoSign: true); return; }
        if (SectionNumbersProblem(_sectionsBox.Text) is { } problem) { ShowValidation(problem, withNoSign: true); return; }
        if (_window.Workspace.WorkspacePath is not { } workspacePath)
        { ShowValidation("No working folder is selected."); return; }
        // Asked BEFORE the progress view replaces the form (#473): a refusal
        // shown under a progress bar reads like a creation that started.
        if (!TheFolderIsReady(workspacePath)) return;

        if (MakesAReferenceCourse)
        {
            int? year = ReferenceYear;
            var configuration = BuildConfiguration(code, TypedName);
            string? group = ReferenceGroup?.Id;
            if (!await TheNameIsSettled(answer, Workspace.CoursesDirectory(workspacePath))) return;
            if (!TheFolderIsReady(workspacePath)) return;   // a copy may have begun during the wait above
            BeginProgress(ReferenceCreation.Wording["creatingTitle"]);
            string coursesDirectory = Workspace.CoursesDirectory(workspacePath);
            await _creator.CreateReferenceCourse(configuration, year, workspacePath,
                ReferenceReplacer.FolderNamesOnDisk(coursesDirectory),
                ReferenceReplacer.ShelvedOnDisk(coursesDirectory, DateOnly.FromDateTime(DateTime.Now)), group,
                answer, SidebarPane.ReplaceWorld());
            FinishProgress();   // made or not, only Close is left
            if (_creator.PreparationProblem is { } notMade) { ShowValidation(notMade); return; }
            CreatedCourseCode = _creator.MadeReferenceFolderName;
            NoteFrenchWasChosen();
            return;
        }

        BeginProgress(WizardWording.Panel(IsClub).CreatingTitle);
        await _creator.CreateCourse(BuildConfiguration(code, TypedName), workspacePath);
        if (_creator.PreparationProblem is { } preparationProblem)
        {
            // A course refused at its landing (#899 Win-6) comes after the run:
            // Close is made usable, with nothing created and no course selected.
            if (_creator.Runner.StartedAt is not null) FinishProgress();
            ShowValidation(preparationProblem);
            return;
        }
        // The code it landed under: "ICS3U 2" when another window was
        // making ICS3U (#899 night-5), never the field typed; null after a
        // failed or stopped run, so no course is selected (#899 Win-6).
        CreatedCourseCode = _creator.LandedCourseCode;
        NoteFrenchWasChosen();
        FinishProgress();
    }

    /// <summary>A course made with French for Language and region: the use of what that tip is about (#1194).</summary>
    private void NoteFrenchWasChosen()
    {
        if (CreatedCourseCode is null || _localeBox.SelectedIndex < 0) return;
        if (SubjectTips.IsFrench(LocaleCatalog.Codes[_localeBox.SelectedIndex])) App.Tips.Used("showDatesInFrench");
    }

    private async System.Threading.Tasks.Task StartExampleInstall()
    {
        if (_window.Workspace.WorkspacePath is not { } workspacePath)
        { ShowValidation("Choose a working folder first."); return; }
        if (!TheFolderIsReady(workspacePath)) return;   // #473
        BeginProgress("Adding the example course");
        await _creator.InstallExampleCourse(workspacePath);
        if (_creator.PreparationProblem is { } preparationProblem)
        {
            FinishProgress();   // Close, with nothing created and no course selected
            ShowValidation(preparationProblem);
            return;
        }
        CreatedCourseCode = _creator.InstalledExampleCode;
        FinishProgress();
    }

    private void BeginProgress(string title)
    {
        _started = true;
        _validationText.Visibility = Visibility.Collapsed;
        _waitingLine.Visibility = Visibility.Collapsed;
        _progress.Bind(_creator.Runner, title);
        // Drop the form's ScrollViewer entirely and stand the progress view in
        // its place with a bounded MaxHeight. Nesting the terminal inside a
        // ScrollViewer would measure its console with infinite height, so the
        // console could never clip, show a scrollbar, or follow its newest
        // line. Free-standing with a MaxHeight, the console pane is itself the
        // bounded, tail-following scroll region.
        _progress.MaxHeight = 520;
        _progress.VerticalAlignment = VerticalAlignment.Stretch;
        int slot = _root.Children.IndexOf(_formScroll);
        if (slot >= 0) _root.Children[slot] = _progress;
        else if (!_root.Children.Contains(_progress)) _root.Children.Insert(0, _progress);
        // The closing button is present throughout so the footer never
        // reflows; it becomes usable once the work ends.
        PrimaryButtonText = "Close";
        DialogButtons.EnablePrimary(this, false);
        // Cancel moves to the Secondary button while the work runs (#979
        // review), in the same place in the footer: its click is an answer,
        // and the Closing rule refuses Escape's close with none.
        CloseButtonText = "";
        SecondaryButtonText = "Cancel";
    }

    private void FinishProgress()
    {
        // The work is over and nothing is left to type: Close is the default now.
        DialogButtons.EnablePrimary(this, true);
        SecondaryButtonText = "";
        DialogButtons.FocusTheAnswer(this);
    }

    private void ClearValidation()
    {
        _saysWhyNotReplaced = false;
        _validationText.Visibility = Visibility.Collapsed;
    }

    /// <summary>Why nothing was made, after the red circle (ruling 282.2). What a marked box says already is said again with no sign: the box wears the one mark.</summary>
    private void ShowValidation(string message, bool withNoSign = false)
    {
        if (withNoSign) StatusColour.Say(_validationText, message, StatusKind.Blocking);
        else StatusColour.SayItFailed(_validationText, message);
        _validationText.Visibility = Visibility.Visible;
    }

    private JObject BuildConfiguration(string code, string name)
    {
        var sections = ParsedSectionNumbers(_sectionsBox.Text);
        JObject PerSection(Func<int, JToken> value)
        {
            var map = new JObject();
            foreach (int n in sections) map["section" + n] = value(n);
            return new JObject { ["sections"] = map };
        }
        var flatSchemes = new JObject();
        foreach (int n in sections) flatSchemes["section" + n] = _schemeId;

        string locale = _localeBox.SelectedIndex >= 0
            ? LocaleCatalog.Codes[_localeBox.SelectedIndex]
            : WizardDefaults.DefaultLocale;

        // The starting-content keys, the lists and the marks pool are decided
        // in Core (NewCourseAnswers), where a test can pin them — the goldens
        // in Plantoir.Tests/Goldens are what a teacher TAKING the ready-made
        // pages must still get (#250). The lists come back as they stand after
        // the last-moment adoption, which the editor then shows too.
        // A club takes no ready-made pages, no skeleton and no curriculum pages
        // (#274): all three answered "no" here, so the keys say so.
        var answers = NewCourseAnswers.Decide(ExampleContentRoot, SkeletonsRoot, NewCourseAnswers.ForAClub(
            new NewCourseAnswers.Choices(code, _prepopulate, _startsFromSkeleton, _includeCurriculum, CurrentLists()),
            IsClub));
        ApplyLists(answers.Lists);
        // Offered-and-kept is exactly what include_curriculum_pages says.
        bool coverageEnabled = CourseConfiguration.NewCourseCoverageEnabled(
            answers.Keys["include_curriculum_pages"]!.Value<bool>(), true, _includeCurriculumCoverage);

        var result = new JObject
        {
            ["course_code"] = code,
            ["course_name"] = name,
            ["custom_short_name"] = CourseConfiguration.NewCourseShortLabel(_shortBox.Text, HasAShortLabelBox(code)),
            ["locale"] = locale,
            ["emojis"] = PerSection(_ => CourseConfiguration.NewCourseSectionLabel(_emoji)),
            ["num_sections"] = sections.Count,
            ["section_numbers"] = new JArray(sections),
            ["shared_folders"] = answers.Keys["shared_folders"],
            ["shared_files"] = answers.Keys["shared_files"],
            ["per_section_folders"] = answers.Keys["per_section_folders"],
            ["per_section_files"] = answers.Keys["per_section_files"],
            ["hidden"] = answers.Keys["hidden"],
            ["expandable"] = answers.Keys["expandable"],
            ["expandOnFolderClick"] = _expandOnFolderClick,
            ["footer_html"] = _footerHtml,
            ["show_reading_time"] = _showReadingTime,
            ["show_grade_in_title"] = PerSection(_ => _showsGrade),
            ["prepopulate_example_content"] = answers.Keys["prepopulate_example_content"],
            ["use_skeleton"] = answers.Keys["use_skeleton"],
            ["include_curriculum_pages"] = answers.Keys["include_curriculum_pages"],
            // The coverage map is drawn from the curriculum pages, so it is on
            // only where they are offered and kept (#252, the mac's
            // curriculumCoverageEnabled): before this a course with no pages
            // to draw from was written with the map ON.
            ["include_curriculum_coverage"] = PerSection(_ => coverageEnabled),
            ["include_coverage_notes"] = PerSection(_ => CourseConfiguration.CoverageNotesEnabled(coverageEnabled, _includeCoverageNotes)),
            ["use_lcs_terminology"] = _useLcs,
            ["deploy_target"] = _deployTarget,
            ["deploy_folder_path"] = _deployFolderPath,
            ["fonts"] = new JObject
            {
                ["default"] = _fontChoice.ToJson(),
                ["sections"] = PerSection(_ => _fontChoice.ToJson())["sections"],
            },
            ["show_section_marker"] = PerSection(_ => _showsMarker),
            ["color_schemes"] = flatSchemes,

            // Recorded rather than guessed, both of them. `unit_word` is asked
            // of every course; `class_folder` is what the guess would pick
            // TODAY, written down so that reordering the folder list later
            // cannot silently move where class pages are written.
            ["unit_word"] = ClassPageTerm.Cleaned(_unitWordBox.Text),
            // A club records the folder from ITS row: "All Meetings" says no
            // "class", so the guess would never find it (#274).
            ["class_folder"] = IsClub ? _classFolderBox.Text.Trim() : ClassFolderRule.Name(null, _perSectionFolders),
        };

        // The three club keys, for a CLUB only: every other course's file
        // stays byte for byte what it was, which absence already describes.
        if (IsClub)
            foreach (var (key, value) in ClubFill.ClubKeys(_headingBox.Text, ChosenNoun))
                result[key] = value;

        // The marks pool, written for EVERY new course before setup runs (#317)
        // — absent only when a payload's manifest could not be read.
        if (answers.Keys["graded_folders"] is { } pool) result["graded_folders"] = pool;

        // The curriculum folders the teacher ticked (#345) — only when they
        // touched the list, and only those the course will have; both keys,
        // the legacy one naming the primary (CourseConfiguration.CurriculumFolders).
        if (_curriculumFoldersChosen is { } chosen && !StructureComesFromExampleContent)
        {
            var kept = chosen.Where(name => _sharedFolders.Contains(name, StringComparer.OrdinalIgnoreCase)).ToList();
            if (kept.Count > 0)
            {
                result["curriculum_folders"] = new JArray(kept);
                result["curriculum_folder"] = kept[0];
            }
        }

        // Pruned once more, defensively, at the point this actually gets
        // written — so the file on disk is correct even in a hypothetical
        // future case where the picker's own pruning (in the setter above)
        // did not run before Create was clicked. Uses CourseConfiguration's
        // own encoding so the omit-when-empty rule stays in exactly one
        // place. Mirrors NewCourseWizardView.buildConfigurationDictionary
        // on the mac.
        var withDeployTargets = CourseConfiguration.FromDictionary(result);
        withDeployTargets.AdditionalDeployTargets =
            CourseConfiguration.PruningAdditionalTargets(_additionalDeployTargets, _deployTarget);
        return withDeployTargets.Values;
    }
}
