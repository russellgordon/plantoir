using Plantoir.Core.Models;

namespace Plantoir.Core.Assist;

/// <summary>
/// Classes ▸ Roll Over…'s sentences (#954, the mac's #897 piece
/// B): the dialog's title and class dates, the website question's two
/// answers and the lines said in place of it, the last step's table and rows
/// (#957), the finished lines and what is said when it cannot finish. The mac's <c>AssistWording.menuRollOver…</c> and
/// <c>rollover…FromTheMenu</c>, word for word; each key of
/// <c>contracts/assist-wording.json</c> has a member of its own name here
/// (<c>ContractTests.AssistWording_MatchesContract</c>).
/// </summary>
public static partial class AssistWording
{
    // ---- The dialog -------------------------------------------------------------

    public static string MenuRollOverTitle(string course, string section) =>
        $"Roll Over {course} Section {section}";

    /// <summary>The first step's row for the dates the rollover will use.</summary>
    public const string MenuClassDatesLabel = "Class dates";

    public const string MenuClassDatesLabelForAMeeting = "Meeting dates";

    /// <summary>The first and the last, each as "2026-09-08 (Tuesday)".</summary>
    public static string MenuClassDatesValue(string first, string last) => $"{first} to {last}";

    /// <summary>
    /// The last date on file is before today. It names Class Dates… where the
    /// menu bar has it, Meetings ▸ Meeting Dates… in a club (#1027), from the layout.
    /// </summary>
    public static string MenuRollOverDatesAreOld => RollOverWords.DatesAreOld(ClassNoun.Class);

    public static string MenuRollOverDatesAreOldForAMeeting => RollOverWords.DatesAreOld(ClassNoun.Meeting);

    /// <summary>The question's two answers, under <see cref="RolloverWebsiteQuestion"/>, in this order.</summary>
    public const string MenuRollOverNewWebsite = "A new address";

    /// <summary>The grey line under <see cref="MenuRollOverNewWebsite"/> (#957).</summary>
    public const string MenuRollOverNewWebsiteLine = "The old website stays as it is, for the students who used it.";

    public const string MenuRollOverKeepWebsite = "The same address";

    /// <summary>The grey line under <see cref="MenuRollOverKeepWebsite"/> (#957).</summary>
    public const string MenuRollOverKeepWebsiteLine = "The new class's pages replace the old ones there.";

    /// <summary>The same line in a club (ruling 201).</summary>
    public const string MenuRollOverKeepWebsiteLineForAMeeting = "The new club's pages replace the old ones there.";

    /// <summary>No question: no record ties the section to a website at the moment.</summary>
    public const string MenuRollOverNotDeployedYet =
        "This section is not on a website at the moment, so there is no website to keep. A new website is made the next time it is deployed.";

    /// <summary>The label of the box under <see cref="MenuRollOverNewWebsite"/>, when a new address would be used twice (#915).</summary>
    public const string MenuRollOverWordLabel = "A short word to tell the new website from the old one";

    /// <summary>The grey example in the empty box: never an answer.</summary>
    public const string MenuRollOverWordExample = "For example, fall";

    /// <summary>Under the box: the address the word makes.</summary>
    public static string MenuRollOverStudentsWillOpen(string address) => $"Students will open {address}";

    /// <summary>Under the box, in place of the address: an earlier website of the section has the word.</summary>
    public const string MenuRollOverWordUsed = "This section already has a website with that word. Choose another.";

    /// <summary>No question: the section deploys only to a folder.</summary>
    public const string MenuRollOverDeploysToAFolder =
        "This section deploys to a folder, so there is no website address to keep or replace.";

    public const string MenuRollOverButton = "Roll Over";

    // ---- The last step (#957) ----------------------------------------------------

    /// <summary>The re-date table's columns after <see cref="MenuPlanPageColumn"/>; Re-date Classes… has the same table.</summary>
    public const string MenuDateNowColumn = "Date now";

    public const string MenuNewDateColumn = "New date";

    public const string MenuWhyColumn = "Why";

    /// <summary>In Date now, for a page that has none.</summary>
    public const string MenuNoDateNow = "no date";

    /// <summary>The line above the table: how many rows it has.</summary>
    public static string MenuPagesWouldMove(int count) => count == 1 ? MenuPagesWouldMoveOnePage : $"{count} pages would move.";

    public const string MenuPagesWouldMoveOnePage = "1 page would move.";

    public const string MenuWhyItBecomesADraft = "is hidden from students because it has no class date";

    public const string MenuWhyItBecomesADraftForAMeeting = "is hidden from students because it has no meeting date";

    public const string MenuWhyKeyLinksPointsAtIt = "Key Links points at it";

    public const string MenuWhyTheFirstDay = "the first day of class";

    public const string MenuWhyTheFirstDayForAMeeting = "the first meeting day";

    public static string MenuWhyWithItsClass(string page) => $"with “{page}”";

    public const string MenuRollOverWebsiteLabel = "Website";

    public const string MenuRollOverNewAddressValue = "A new address. The old website stays as it is";

    public const string MenuRollOverSameAddressValue = "The same address. The new class's pages replace the old ones there";

    public const string MenuRollOverSameAddressValueForAMeeting = "The same address. The new club's pages replace the old ones there";

    public const string MenuRollOverNoWebsiteYetValue = "A new one, made the next time this section is deployed";

    public const string MenuRollOverFolderValue = "None. This section deploys to a folder";

    public static string MenuRollOverDomainRemovedValue(string address) => $"Removed. Links to the new website use its {address} address";

    public static string MenuRollOverDomainKeptValue(string domain, string service) =>
        $"{domain}. After you deploy, point it at the new website in {service}";

    public static string MenuRollOverDomainChangedValue(string domain, string service) => $"{domain}, which you set up in {service}";

    public const string MenuRollOverScheduledDeployLabel = "Scheduled deploy";

    public const string MenuRollOverTurnedOff = "Turned off";

    public const string MenuRollOverPublishedPagesLabel = "Published pages";

    public const string MenuRollOverRecordSetAside = "The old record is set aside";

    // ---- When it cannot finish (#958) ----------------------------------------------

    /// <summary>In bold: only ever shown when it is true.</summary>
    public static string RollOverStoppedTitle(string course, string section) =>
        $"{course} Section {section} was not rolled over. Nothing was changed.";

    public const string RollOverStoppedAtTheOldWebsite = "Plantoir could not update its record of the old website.";

    public const string RollOverStoppedAtPublishedPages = "Plantoir could not update the old website's record of published pages.";

    public const string RollOverStoppedAtTheAnswers = "Plantoir could not update your earlier answers about publishing.";

    public static string RollOverStoppedAtAPage(string page) => $"Plantoir could not change the page “{page}”.";

    public const string RollOverStoppedAtClassesKept = "Plantoir could not update its list of classes kept published.";

    public const string RollOverStoppedAtClassesKeptForAMeeting = "Plantoir could not update its list of meetings kept published.";

    /// <summary>A page with the Read-only attribute, and how to put it right (ruling 216): the whole of what the sheet says under its title.</summary>
    public static string RollOverPageReadOnlyOnWindows(string page) =>
        $"“{page}” is read-only. To change that, right-click it in File Explorer, choose Properties, and clear the Read-only checkbox. Then choose Try Again.";

    /// <summary>The likely cause, after the record's sentence.</summary>
    public const string RollOverMayBeUsingIt = "Another program, such as one that syncs your files, may be using it.";

    public const string RollOverMayBeUsingThem = "Another program, such as one that syncs your files, may be using them.";

    public const string RollOverWaitAndTryAgain = "Wait a moment, then choose Try Again.";

    public const string RollOverTryAgainButton = "Try Again";

    public const string RollOverDoneButton = "Done";

    // ---- The finished lines -------------------------------------------------------

    /// <summary><see cref="RolloverCouldNotStartANewWebsite"/> without the first person.</summary>
    public static string RolloverCouldNotStartANewWebsiteFromTheMenu(string stillPinned) =>
        "Plantoir could not start a new website for this section, so deploying it will still replace the old website. " +
        "Try again in a moment.";

    /// <summary><see cref="RolloverCouldNotTell"/> without the first person (Russell, 2026-12-12, round 2).</summary>
    public const string RolloverCouldNotTellFromTheMenu =
        "Plantoir could not read the file that records which website this section deploys to, so it could not tell " +
        "whether the section is still tied to the old website. Nothing about its website was changed.\n\n" +
        "Wait for the working folder to finish syncing, then roll the section over again and choose A new address.";

    /// <summary>
    /// The whole reply when the old website's record of published pages cannot
    /// be changed, so the rollover stopped (#958; Russell's words of
    /// 2026-12-23), from the menu and from the assistant.
    /// </summary>
    public const string RolloverCouldNotUpdateThePublishedPagesRecord =
        "Nothing was changed, because Plantoir could not update the old record of published pages. " +
        "Try again in a moment.";

    /// <summary>The finished line for a section that deploys only to a folder; the assistant says it too (#960).</summary>
    public const string RolloverDeploysToAFolderFromTheMenu =
        "This section deploys to a folder, so where it deploys is unchanged. Nothing goes out until you deploy.";

    /// <summary>The last sentence of the menu's new-website line: true on Cloudflare too, which asks for no name.</summary>
    public const string RolloverANewWebsiteIsMadeAtTheNextDeploy =
        "A new website is made the next time this section is deployed.";

    /// <summary>
    /// The finished line for a new website from the menu, in place of
    /// <see cref="RolloverStartedANewWebsite"/>, whose last sentence says
    /// Plantoir will ask what to call it (untrue on Cloudflare).
    /// </summary>
    public static string RolloverStartedANewWebsiteFromTheMenu(string keptAs) =>
        RollOverWords.StartedANewWebsite(keptAs, deploysToAFolder: false);

    /// <summary>The same, for a course that now deploys only to a folder, whose marker an old web host left.</summary>
    public static string RolloverStartedANewWebsiteFromTheMenuDeployingToAFolder(string keptAs) =>
        RollOverWords.StartedANewWebsite(keptAs, deploysToAFolder: true);

    // ---- The custom domain's step (#957) -----------------------------------------

    /// <summary>The second step's title: one domain, by name.</summary>
    public static string RollOverDomainTitle(string domain) => $"What should happen to {domain}?";

    /// <summary>What the domain does and does not do; only the service that holds it is named.</summary>
    public static string RollOverDomainExplanation(string service) =>
        $"Plantoir uses this domain only in the links it makes. Your settings in {service} decide which website it opens. " +
        $"After you roll over, it still opens the old website until you change that in {service}.";

    public const string RollOverDomainRemove = "Remove it";

    public static string RollOverDomainRemoveLine(string address) => $"Links to the new website use its {address} address.";

    public const string RollOverDomainKeep = "Keep it";

    public static string RollOverDomainKeepLine(string service) =>
        $"Links to the new website use this domain. After you deploy, point it at the new website in {service}.";

    public const string RollOverDomainChange = "Change it";

    public static string RollOverDomainChangeLine(string service) =>
        $"Links to the new website use another domain, which you set up in {service}.";

    /// <summary>The label of the box under Change it.</summary>
    public const string RollOverDomainLabel = "Custom domain";

    /// <summary>The last step's label when the section has two: each names its service (ruling 209.8).</summary>
    public static string RollOverDomainLabelOnAService(string service) => $"Custom domain on {service}";

    /// <summary>The red line under a box holding what cannot be a domain.</summary>
    public const string RollOverDomainNotPossible = "A custom domain looks like ics3u.yourschool.ca, with no spaces.";

    public const string RollOverDomainBack = "Back";

    /// <summary>A rollover whose custom domain nobody was asked about: nothing changed, and where to say it.</summary>
    public static string RollOverDomainNeedsTheMenu => RollOverWords.DomainNeedsTheMenu(ClassNoun.Class);

    public static string RollOverDomainNeedsTheMenuForAMeeting => RollOverWords.DomainNeedsTheMenu(ClassNoun.Meeting);
}

/// <summary>
/// Roll Over…'s sentences in a course's noun (#954): what the
/// dialog and the menu's runner call. The keyed forms on
/// <see cref="AssistWording"/> are these with the contract's examples.
/// </summary>
public static class RollOverWords
{
    /// <summary>The label of the first step's dates in the course's noun (#957).</summary>
    public static string ClassDatesLabel(ClassNoun noun) =>
        noun == ClassNoun.Meeting ? AssistWording.MenuClassDatesLabelForAMeeting : AssistWording.MenuClassDatesLabel;

    /// <summary>
    /// The website question in the course's noun: a club's is about the new
    /// club, never a class or a year (ruling 201). Only what the teacher reads
    /// says it this way; the model's copy is the ordinary one (#1027).
    /// </summary>
    public static string WebsiteQuestion(ClassNoun noun) =>
        noun == ClassNoun.Meeting ? AssistWording.RolloverWebsiteQuestionForAMeeting : AssistWording.RolloverWebsiteQuestion;

    /// <summary>The grey line under "The same address" in the course's noun (ruling 201).</summary>
    public static string KeepWebsiteLine(ClassNoun noun) =>
        noun == ClassNoun.Meeting ? AssistWording.MenuRollOverKeepWebsiteLineForAMeeting : AssistWording.MenuRollOverKeepWebsiteLine;

    /// <summary>The last step's Website row, for the same address, in the course's noun.</summary>
    public static string SameAddressValue(ClassNoun noun) =>
        noun == ClassNoun.Meeting ? AssistWording.MenuRollOverSameAddressValueForAMeeting : AssistWording.MenuRollOverSameAddressValue;

    /// <summary>The record of classes kept published, in the course's noun.</summary>
    public static string StoppedAtClassesKept(ClassNoun noun) =>
        noun == ClassNoun.Meeting ? AssistWording.RollOverStoppedAtClassesKeptForAMeeting : AssistWording.RollOverStoppedAtClassesKept;

    /// <summary>The dates-are-old line in the course's noun.</summary>
    public static string DatesAreOld(ClassNoun noun)
    {
        var item = SubjectMenuRules.Item.ClassDates;
        string path = SubjectMenuLayout.Path(item, SubjectMenuLayout.TitleSayingTheNoun(item, noun)!, noun);
        string singular = noun == ClassNoun.Meeting ? "meeting" : "class";
        return "The last of these dates has passed, so they may be the old ones. To give the new " +
               $"{singular} dates, cancel and choose {path} first.";
    }

    /// <summary>The refusal of a rollover whose custom domain has no answer, naming the menu by the course's noun (#957).</summary>
    public static string DomainNeedsTheMenu(ClassNoun noun)
    {
        var item = SubjectMenuRules.Item.RollOverToANewYear;
        string path = SubjectMenuLayout.Path(item, SubjectMenuLayout.TitleHere(item, noun)!, noun);
        return "Nothing was changed. This section has its own custom domain, and only you can say what happens to it. " +
               $"Choose {path} to roll the section over.";
    }

    /// <summary>The menu's new-website line, ending as the course deploys.</summary>
    public static string StartedANewWebsite(string keptAs, bool deploysToAFolder) =>
        AssistWording.RolloverIsOnANewWebsite + " Plantoir keeps the old website's details, so you can go back to it. " +
        (deploysToAFolder ? AssistWording.MenuRollOverDeploysToAFolder : AssistWording.RolloverANewWebsiteIsMadeAtTheNextDeploy);
}
