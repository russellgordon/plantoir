namespace Plantoir.Core.Models;

/// <summary>
/// Course Settings' own words (#387, mac #369; <c>shared-rules.json</c> →
/// <c>courseSettingsWording</c>). Pinned by <c>CourseSettingsWordingTests</c>.
/// </summary>
/// <remarks>
/// "Language / region (Quartz locale)" named the site builder in a label a
/// teacher reads (CLAUDE.md rule 1) on both platforms; the wizard said
/// "Language / region". Both now say <see cref="LocaleLabel"/>, so the
/// setting has one name wherever it is chosen. REJECTED, as on the mac:
/// keeping "locale" in brackets (a word only a developer uses).
/// </remarks>
public static class CourseSettingsWording
{
    public const string LocaleLabel = "Language and region";
    public const string LocaleCaption = "Used for dates and the words on your website’s own pages.";
    public const string ColourSchemeNoneChosen = "Standard colours (none chosen)";

    /// <summary>
    /// Under a deploy folder's trail when the folder can no longer be used,
    /// and the help of a Deploy greyed for it (#986).
    /// </summary>
    public const string DeployFolderGone = "Select a new folder to make it possible to deploy your site.";

    // ---- How late a scheduled deploy may still run (#1172) -------------------
    // shared-rules.json -> scheduledDeployCancellation.wording, pinned by
    // ScheduledDeployLatenessSettingTests.

    public const string MayRunLateTitle = "How late a scheduled deploy may still run";
    /// <summary><c>settingCaptionOnWindows</c> (ruling 223.16): the Mac's caption is its own, because a Mac runs a missed deploy when it wakes.</summary>
    public const string MayRunLateCaption =
        "A scheduled deploy runs at the time you chose. If this " + MachineWord.Name + " was off or asleep then, " +
        "the deploy runs the next time the " + MachineWord.Name + " is on and you are signed in, unless more time than this has passed. " +
        "After that, Plantoir cancels the scheduled deploy.";

    /// <summary>What one of <see cref="CourseConfiguration.OfferedMayRunLateDays"/> is called: "1 week" for 7.</summary>
    public static string MayRunLateChoice(int days) => Plantoir.Core.Assist.ScheduledDeploy.WindowInWords(days);

    // ---- Section settings and their previews (#986) --------------------------

    public const string SectionSettingsHeader = "Section Settings";
    public const string SettingsForLabel = "Settings for";

    /// <summary>Two lines of the page a preview shows, each with the part of it drawn as a link.</summary>
    public const string SectionPreviewWelcome = "Welcome! This is where to find today’s class and everything we have done so far.";
    public const string SectionPreviewWelcomeLink = "today’s class";

    /// <summary>The same in a club (#1031).</summary>
    public const string SectionPreviewWelcomeForAMeeting = "Welcome! This is where to find today’s meeting and everything we have done so far.";
    public const string SectionPreviewWelcomeLinkForAMeeting = "today’s meeting";
    public static string SectionPreviewStart(string unitWord) => $"Start with {unitWord} 2, Day 1.";
    public static string SectionPreviewStartLink(string unitWord) => $"{unitWord} 2, Day 1";
    public const string SectionPreviewSearch = "Search";
    public static readonly IReadOnlyList<string> SectionPreviewSidebar = Array.AsReadOnly(new[] { "All Classes", "Concepts", "Tasks" });
    public static readonly IReadOnlyList<string> SectionPreviewSidebarForAMeeting = Array.AsReadOnly(new[] { "All Meetings", "Concepts", "Tasks" });

    /// <summary>The name of one section, in "Settings for" and under its preview.</summary>
    public static string SectionName(int section) => $"Section {section}";

    // ---- Curriculum connections (#1070) ----

    /// <summary>A course's two forms of a Curriculum connection (#1070; <c>curriculumRules.connectionForms.courseSettings</c>).</summary>
    public const string ConnectionsLabel = "Curriculum connections";
    public const string ConnectionsListed = "Listed in full";
    public const string ConnectionsFolded = "Folded into a box";
    public const string ConnectionsInformation = "Each page's curriculum connection lists the expectations it addresses. Plantoir builds the course's curriculum map from these, so the section stays on every page. This setting changes only how it looks.";

    /// <summary>The button that gives a course this form.</summary>
    public static string ConnectionsButton(CurriculumConnectionForm form) =>
        form == CurriculumConnectionForm.Folded ? ConnectionsFolded : ConnectionsListed;

    // ---- My progress (#595), and a custom domain that cannot be one (#1154) ----

    public const string MyProgressHeader = "My progress";
    public const string MyProgressInclude = "Include the My progress page";
    public const string MyProgressHeadingsLabel = "Success criteria headings";
    public const string MyProgressHeadingRepeatedTemplate = "“{heading}” is already in the list. Type a different heading.";

    /// <summary>Under the list while a row is marked; <paramref name="heading"/> is the OTHER row, as it is spelled.</summary>
    public static string MyProgressHeadingRepeated(string heading) => MyProgressHeadingRepeatedTemplate.Replace("{heading}", heading);

    /// <summary>Under a section's custom domain box while what is in it cannot be an address.</summary>
    public const string CustomDomainNotPossible = "A custom domain looks like ics3u.yourschool.ca, with no spaces.";

    // ---- Printing (#496; mac #454, #499) ------------------------------------
    // courseSettingsWording.printing*, pinned key by key by
    // PrintablePagesTests.EveryPrintingWordIsTheContracts, which fails on a
    // fourteenth key nobody added here.

    /// <summary>The alert for a change that could not be written after a second try (#986), {course} the code a teacher sees.</summary>
    public const string CouldNotBeSavedTitleTemplate = "The settings for {course} couldn’t be saved.";
    public const string CouldNotBeSavedMessage =
        "Make sure your working folder is available and has free space, then try again.";

    public static string CouldNotBeSavedTitle(string course) => CouldNotBeSavedTitleTemplate.Replace("{course}", course);

    public const string PrintingHeader = "Printing";
    public const string PrintingSchoolName = "School name";
    public const string PrintingBlanks = "Blanks to fill in";
    public const string PrintingBlankName = "Name";
    public const string PrintingBlankDate = "Date";
    public const string PrintingBlankClassNumber = "Class #";
    /// <summary>The same in a club, whose paper prints it too (#1031, ruling 221.15).</summary>
    public const string PrintingBlankClassNumberForAMeeting = "Meeting #";
    public const string PrintingSchoolNameGoes = "School name prints";
    public const string PrintingCourseCodeGoes = "Course code prints";
    public const string PrintingTopLeft = "Top left";
    public const string PrintingBottomLeft = "Bottom left";
    public const string PrintingNotPrinted = "Not printed";
    public const string PrintingCaption =
        "Used on pages whose settings say printable: true, when a student or you press Print.";
    /// <summary>Stands for a page's own title in the sketch of the bottom-left
    /// corner, which prints the title before the course code (#499;
    /// <c>printablePages.footer</c>).</summary>
    public const string PrintingSampleTitle = "Page title";

    // ---- The folder for materials (#1257; courseSettingsWording.materialsFolder*) ----

    public const string MaterialsFolderLabel = "Materials";
    public const string MaterialsFolderCaption =
        "Where an assistant puts the materials you ask it to make for this course, such as handouts and vocabulary sets.";
    public const string MaterialsFolderGone = "Select a new folder for this course’s materials.";
    public const string MaterialsFolderDriveAwayTemplate =
        "The drive that holds this folder is not connected. Connect it, or choose another folder, before you remove or back up {CODE}.";
    public const string MaterialsFolderHasTheCoursesTemplate =
        "This folder has your courses in it. Choose another folder and move the materials into it, before you remove or back up {CODE}.";
    /// <summary>The chooser's two refusals; it stays open.</summary>
    public const string MaterialsFolderInsideACourse =
        "Choose a folder outside your courses. A file kept inside a course can reach the class website.";
    public const string MaterialsFolderHoldsTheCourses = "Choose a folder that does not have your courses in it.";

    public static string MaterialsFolderDriveAway(string course) => MaterialsFolderDriveAwayTemplate.Replace("{CODE}", course);

    public static string MaterialsFolderHasTheCourses(string course) => MaterialsFolderHasTheCoursesTemplate.Replace("{CODE}", course);

    /// <summary>How a handout labels its question pages, for the corner
    /// sketch: <c>printablePages.words.pageLabel</c>, the words the page
    /// itself prints.</summary>
    public const string PrintedPageLabel = "Page {n} of {total}";

    /// <summary>The words for one print place (<see cref="CourseConfiguration.PrintPlaces"/>).</summary>
    public static string PrintingPlace(string place) => place switch
    {
        "header_left" => PrintingTopLeft,
        "footer_left" => PrintingBottomLeft,
        _ => PrintingNotPrinted,
    };

    /// <summary>
    /// The words for one blank (<see cref="CourseConfiguration.PrintBlankOrder"/>)
    /// in the course's own noun, as the build prints them on its pages
    /// (<c>scripts/print_settings.py</c>).
    /// </summary>
    public static string PrintingBlank(string blank, ClassNoun noun) => blank switch
    {
        "name" => PrintingBlankName,
        "date" => PrintingBlankDate,
        _ => ClassPageSchemes.Say(noun, PrintingBlankClassNumber, PrintingBlankClassNumberForAMeeting),
    };
}
