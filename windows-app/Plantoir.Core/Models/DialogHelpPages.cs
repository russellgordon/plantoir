using Plantoir.Core.Models.SetUp;

namespace Plantoir.Core.Models;

/// <summary>
/// One page of Help a Help button opens, and the lines of
/// <c>help/outline.json</c> → <c>opensFrom</c> that say so. The outline names
/// the mac's sheets and alerts; the PC's dialogs are the same ones.
/// </summary>
/// <param name="Id">The page's id in the outline.</param>
/// <param name="OpensFrom">The outline's lines under that page, whole.</param>
public sealed record DialogHelpPage(string Id, params string[] OpensFrom);

/// <summary>
/// Which page of Help each dialog's Help button opens (#886). The outline is
/// where a page is given to a dialog; <c>DialogHelpPagesTests</c> holds every
/// row here to it, and every sheet and alert it lists to a row here.
/// </summary>
public static class DialogHelpPages
{
    // MARK: - Stored properties

    public static readonly DialogHelpPage Cloudflare = new("cloudflare",
        "sheet: CredentialRequestSheet (cloudflareToken)", "sheet: CredentialRequestSheet (cloudflareAccountID)");
    public static readonly DialogHelpPage Netlify = new("netlify", "sheet: CredentialRequestSheet (netlifyToken)");
    public static readonly DialogHelpPage GitHubPages = new("github-pages", "sheet: CredentialRequestSheet (githubToken)");
    public static readonly DialogHelpPage SiteAddress = new("site-address",
        "sheet: CredentialRequestSheet (teacherSurname)", "sheet: CredentialRequestSheet (siteName)",
        "sheet: CredentialRequestSheet (siteNameConflict)", "sheet: CredentialRequestSheet (repositoryNameConflict)");
    public static readonly DialogHelpPage DeployTokens = new("deploy-tokens",
        "sheet: the Change Token sheet's Help button (DeployTokenWording.helpAnchor)",
        "sheet: FactsQuestionSheet (a new token and the class websites)", "sheet: FactsQuestionSheet (removing a token)");
    public static readonly DialogHelpPage SetUpAssistant = new(AssistantSetUp.HelpAnchor,
        "sheet: the set-up sheet (#855)", "sheet: FactsQuestionSheet (removing an outside assistant)");
    public static readonly DialogHelpPage LocalAssistant = new("local-assistant",
        "sheet: FactsQuestionSheet (removing a local assistant)");

    public static readonly DialogHelpPage AddClass = new("add-next-class",
        "sheet: SectionVerbSheet (.addClass: the ways, then the answer or the copy's plan)");
    public static readonly DialogHelpPage PublishPages = new("publish-pages",
        "sheet: SectionVerbSheet (.publishPages)", "sheet: SectionVerbSheet (.hidePages)");
    public static readonly DialogHelpPage PublishClassForADate = new("publish-class-for-date", "sheet: SectionVerbSheet (.publishClass)");
    public static readonly DialogHelpPage LinksChecklist = new("links-checklist",
        "sheet: LinksChecklistSheet (from the section window)", "sheet: LinksChecklistSheet (from the menu)");
    public static readonly DialogHelpPage Preview = new("preview", "sheet: SectionVerbSheet (.result after a refused Rebuild Preview)");
    public static readonly DialogHelpPage LaterClasses = new("later-classes", "sheet: SectionVerbSheet (.laterClassesAtDeploy)");
    public static readonly DialogHelpPage ScheduleDeploy = new("schedule-deploy", "sheet: ScheduleDeploySheet");
    public static readonly DialogHelpPage ClassDates = new("class-dates",
        "sheet: SectionScheduleSheet", "sheet: SectionVerbSheet (.classDates)");
    public static readonly DialogHelpPage ReDateClasses = new("redate", "sheet: SectionVerbSheet (.reDateClasses)");
    public static readonly DialogHelpPage MakeRoom = new("make-room", "sheet: SectionVerbSheet (.makeRoom)");
    public static readonly DialogHelpPage RollOver = new("roll-over", "sheet: SectionVerbSheet (.rollOver)",
        "alert: delete the new website too (NSAlert, EditUndoCommandsModel.newWebsiteQuestion)",
        "alert: the new website was not deleted (NSAlert, EditUndoCommandsModel.showTheNewWebsiteWasNotDeleted)");
    public static readonly DialogHelpPage StartOfYear = new("start-of-year", "sheet: StartOfYearSheet");

    public static readonly DialogHelpPage NewCourse = new("new-course", "sheet: NewCourseWizardView (a new course or club)");
    public static readonly DialogHelpPage AddSection = new("add-section", "sheet: AddSectionSheet");
    public static readonly DialogHelpPage RenameCourse = new("rename-remove",
        "dialog: the Windows app's Rename dialog (the Mac renames in the sidebar's row)");
    public static readonly DialogHelpPage Backups = new("backups",
        "sheet: AllBackupsView", "sheet: FactsQuestionSheet (restoring a backup)", "sheet: PicturesMissingSheet");
    public static readonly DialogHelpPage Undo = new("undo", "sheet: VersionsKeptSheet",
        "alert: close Obsidian before Undo or Redo (NSAlert, EditUndoCommandsModel.askToCloseObsidian)",
        "alert: Undo or Redo could not go ahead (NSAlert, EditUndoCommandsModel.sayOnce)");
    public static readonly DialogHelpPage DeployFailed = new("deploy-failed", "sheet: CourseFolderNotOpenedSheet");
    public static readonly DialogHelpPage WriteInObsidian = new("write-in-obsidian", "sheet: ObsidianWaitingSheet");
    public static readonly DialogHelpPage CourseFolders = new("course-folders", "sheet: StringListEditorView renameSheet");
    public static readonly DialogHelpPage SpecialFolders = new("special-folders", "sheet: SpecialFoldersHelpView");
    public static readonly DialogHelpPage UnitWord = new("unit-word", "sheet: UnitWordRenameSheet");

    public static readonly DialogHelpPage KeepForReference = new("keep-for-reference", "sheet: KeepACopyForReferenceSheet");
    public static readonly DialogHelpPage SchoolYear = new("school-year", "sheet: SetSchoolYearSheet");
    public static readonly DialogHelpPage ImportForReference = new("import-for-reference",
        "sheet: ImportCoursesForReferenceSheet", "sheet: NewCourseWizardView (started for reference, #572a)");
    public static readonly DialogHelpPage CopyAPage = new("copy-a-page", "sheet: CopyPageSheet");
    public static readonly DialogHelpPage ReferenceGroups = new("reference-groups",
        "sheet: ReferenceGroupNameSheet (make)", "sheet: ReferenceGroupNameSheet (rename)");
    public static readonly DialogHelpPage ReplaceReferenceCourse = new("replace-reference-course",
        "sheet: FactsQuestionSheet (the name is taken)");

    public static readonly DialogHelpPage Updates = new("updates",
        "alert: the update held notice (NSAlert, AppUpdates.showHeldNotice)",
        "alert: needs an administrator (NSAlert, AppUpdates.showNeedsAdministrator)");
    public static readonly DialogHelpPage Quitting = new("quitting", "alert: the quit question (NSAlert, AppDelegate)");
    public static readonly DialogHelpPage Report = new("report",
        "alert: what to include (NSAlert, ProblemReportCommands.askWhatToInclude)",
        "alert: nothing to report yet (NSAlert)", "alert: the report could not be saved (NSAlert)",
        "alert: the report is saved (NSAlert, ProblemReportCommands.showSaved)");
    public static readonly DialogHelpPage ReviseWith = new("revise-with", "sheet: AgentGuidanceSheet");
    public static readonly DialogHelpPage SharePlan = new("share-plan",
        "sheet: PlanShareSheet", "sheet: FactsQuestionSheet (stopping a share)");

    // MARK: - Functions

    /// <summary>
    /// The page for a question a deploy asks, by the request's name; null for
    /// one the outline gives no page (a unit plan's username and password).
    /// </summary>
    public static DialogHelpPage? ForCredential(string requestName) => requestName switch
    {
        "cloudflareToken" or "cloudflareAccountID" => Cloudflare,
        "netlifyToken" => Netlify,
        "githubToken" => GitHubPages,
        "teacherSurname" or "siteName" or "siteNameConflict" or "repositoryNameConflict" => SiteAddress,
        _ => null,
    };

    /// <summary>
    /// The page for a command of the Classes menu, the same at every step of
    /// its dialog; null for one with no such dialog.
    /// </summary>
    public static DialogHelpPage? ForCommand(SubjectMenuRules.Item item) => item switch
    {
        SubjectMenuRules.Item.AddClass => AddClass,
        SubjectMenuRules.Item.PublishPages or SubjectMenuRules.Item.HidePages => PublishPages,
        SubjectMenuRules.Item.PublishClassForADate => PublishClassForADate,
        SubjectMenuRules.Item.RebuildPreview => Preview,
        SubjectMenuRules.Item.ReDateClasses => ReDateClasses,
        SubjectMenuRules.Item.MakeRoomForClasses => MakeRoom,
        SubjectMenuRules.Item.RollOverToANewYear => RollOver,
        _ => null,
    };
}
