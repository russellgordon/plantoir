namespace Plantoir.Core.Models;

/// <summary>
/// The words of sharing unit plans, each named as the contract names it
/// (<c>shared-rules.json</c> → <c>unitPlanning.share.words</c>);
/// <c>PlanShareWindowContractTests</c> compares every one.
/// </summary>
public static class PlanSharingWording
{
    public const string SharedThroughCloudflare = "Unit plans are shared as a small website of their own on Cloudflare Pages, one for each school year.";
    public const string NetlifyTeacher = "Your class websites go to Netlify, but unit plans are shared through Cloudflare Pages, because Netlify's free plan cannot ask for a password. The first time, you will be asked for a Cloudflare token.";
    public const string Protect = "Protect with a Username and Password";
    public const string IncludeAnswerKeys = "Include Answer Keys";
    public const string Share = "Share Unit Plans";
    public const string ShareAgain = "Share Again";
    public const string ChangePassword = "Change Password…";
    public const string AddPassword = "Add a Password…";
    public const string RemovePassword = "Remove Password…";
    public const string StopSharing = "Stop Sharing";
    public const string CopyLink = "Copy Link";
    public const string WithPassword = "Shared with a username and password.";
    public const string OpenToAnyone = "Open to anyone with the address.";
    public const string LastShared = "Last shared {when}.";
    public const string AnswerKeysLeftOut = "{n} answer keys left out. Protect the plans with a password, or tick Include Answer Keys, to share them.";
    public const string AnswerKeysLeftOutOne = "1 answer key left out. Protect the plans with a password, or tick Include Answer Keys, to share it.";
    public const string CrawlerWarningTitle = "Share without a password?";
    public const string CrawlerWarningMessage = "Anyone with the address can open these plans.";
    public const string CrawlerRowLabel = "Search engines and AI crawlers";
    public const string CrawlerRowValue = "Asked not to read or keep them, but they can ignore that";
    public const string DocumentsRowLabel = "Documents";
    public const string DocumentsRowValue = "{shared} shared, {heldBack} held back";
    public const string AnswerKeysRowLabel = "Answer keys";
    public const string AnswerKeysRowValue = "Includes {n} answer keys";
    public const string AnswerKeysRowValueOne = "Includes 1 answer key";
    public const string PasswordRowLabel = "To require a password";
    public const string PasswordRowValue = "Choose Protect with a Username and Password";
    public const string ShareAnyway = "Share Without a Password";
    public const string FloodClosed = "If someone floods this address with requests, Cloudflare closes the plans until midnight UTC rather than opening them.";
    public const string FloodOpen = "Cloudflare did not accept the setting that keeps the plans closed if this address is flooded with requests. If that happened, anyone with the address could open the plans until midnight UTC. The address ends in random letters, so it is hard to guess.";
    public const string StopTitle = "Stop sharing the {year} unit plans?";
    public const string StopMessage = "Anyone you gave the address to can no longer open the plans.";
    public const string StopAddressLabel = "Address";
    public const string StopsWorkingLabel = "Stops working";
    public const string StopsWorkingValue = "Usually within a minute";
    public const string StopYourPlansLabel = "Your plans";
    public const string StopYourPlansValue = $"Stay on this {MachineWord.Name}";
    public const string StopFailed = "Plantoir could not stop sharing these plans, so the address still works. Try Stop Sharing again in a few minutes.";
    public const string NotSharedHere = "This page is not shared at this address.";
    public const string EarlierYear = "{year}: {address}";
    public const string ChangePasswordNote = "A new password applies to this school year's plans once they are shared again; an earlier year keeps the password it was shared with.";
    public const string CourseBusy = "Another program is working on this course right now, so the plans were not shared. Share them again once it has finished.";
    public const string CheckingThePlans = "Checking the plans…";
    public const string SendingThePlans = "Sending the unit plans…";
    public const string PuttingBack = "Putting the unit plans back as they were…";
    public const string PuttingBackMinute = "Someone may still see the new version for up to a minute.";
    public const string ClosingOlderCopy = "Closing the older copy…";
    public const string StopShareMessage = "The unit plans stay as they were before this share began.";
    public const string QuitDuringShareMessage = "If you quit now, the unit plans stay as they were before this share began.";
    public const string NotPutBackTitle = "Plantoir could not put the unit plans back as they were.";
    public const string NotPutBackOpen = "The new version may be open to anyone with the address.";
    public const string NotPutBackPassword = "Anyone who has the password may see the new version.";
    public const string NotPutBackAdvice = "Plantoir could not reach Cloudflare. Check that this computer is online, then choose Try Again.";
    public const string NotPutBackKeepsTrying = "Plantoir also tries again every few minutes while it is open.";
    public const string NotPutBackKeepsTryingInTheTab = "Plantoir tries again every few minutes while it is open. To try now, choose Try Again.";
    public const string PutBackAfterStopping = "The last share did not finish, so the unit plans are as they were before it.";
    /// <summary>
    /// The first paragraph of <see cref="AddressNotChecked"/>. The run prints
    /// the paragraphs a line each, so this is what it is known by.
    /// </summary>
    public const string AddressNotCheckedReason = "Plantoir could not check that the address works, so it put the unit plans back as they were.";
    /// <summary>A share put back because its address could not be checked: why, then what to do (ruling 274.4).</summary>
    public const string AddressNotChecked = AddressNotCheckedReason + "\n\n"
        + "Cloudflare may be slow right now. Try again.\n\n"
        + "If it happens again, choose Report a Problem… from the Help menu.";
    public const string LastShareUnfinished = "The last share of these plans did not finish, so they may be open to anyone with the address. Share Again to finish it, or Stop Sharing.";
    public const string StoppingTitle = "Stopping sharing…";
    public const string StoppingMessage = "Waiting for the address to close.";
    public const string StopUnconfirmedTitle = "These plans may still be open.";
    public const string StopUnconfirmedMessage = "Plantoir asked Cloudflare to stop sharing them, but the address still opens. Cloudflare may be slow right now.";
    public const string StopNotCheckedMessage = "Plantoir asked Cloudflare to stop sharing them, but could not check that the address has closed.";
    public const string StopUnconfirmedAdvice = "Plantoir checks again every few minutes while it is open. To check now, choose Try Again.";
    public const string StillOpenTitle = "These plans still open without the password.";
    public const string StillOpenMessage = "Cloudflare has the new password but may be slow to use it.";
    public const string StillOpenAdvice = "Plantoir checks again every few minutes while it is open. To close them now, choose Stop Sharing.";
    public const string KeepsChecking = "Plantoir checks again every few minutes while it is open.";
    public const string CourseRowMark = "The {year} unit plans may still be open. See the Planning tab.";
    public const string StoppingSheetTitle = "Stopping Sharing the {year} Unit Plans";
    public const string SharingSheetTitle = "Sharing the {year} Unit Plans";
    public const string ChangingPasswordSheetTitle = "Changing the Password for the {year} Unit Plans";
    public const string Back = "Back";
    public const string NotShared = "The unit plans were not shared.";
    public const string NotSharedAgain = "The unit plans were not shared again. What you shared before is still there.";
    public const string PasswordNotChanged = "The password was not changed.";
    public const string StillShared = "The unit plans are still shared.";
    public const string CouldNotReachCloudflare = "Plantoir could not reach Cloudflare. Check that this computer is online, then try again.";
    public const string TryAgain = "Try Again";
    public const string TryAgainAdvice = "Try again.";
    public const string ReportIfItHappensAgain = "If it happens again, choose Report a Problem… from the Help menu.";

    /// <summary>What a failed run says when Plantoir does not know why, each on a line of its own (<c>oneSheet.failed.noKnownCause</c>, ruling 269.5).</summary>
    public static readonly IReadOnlyList<string> NoKnownCause = new[] { TryAgainAdvice, ReportIfItHappensAgain };
    public const string NewPasswordSavedTitle = "Share the plans again with the new password?";
    public const string NewPasswordSavedMessage = "The new password is not in use yet.";
    public const string AskedForNowLabel = "Asked for now";
    public const string AskedForNowValue = "The old password";
    public const string WhatChangesItLabel = "What changes it";
    public const string WhatChangesItValue = "Sharing these plans again";
    public const string EarlierYearsLabel = "Earlier years";
    public const string EarlierYearsValue = "Keep the password they were shared with";
    public const string Later = "Not Now";
    public const string NewPasswordNotInUse = "The new password is not in use yet: people who open the address are still asked for the old one until these plans are shared again.";

    /// <summary><c>refusals.oldCopyStillThere</c>, on the bar while the marker's oldCopies is above 0.</summary>
    public const string OldCopyStillThere = "These plans are shared as you asked, but an earlier copy could not be removed and may still open at its own address. Share Again to try once more.";

    /// <summary><c>refusals.notProtectedYet</c>: the one failure of a share that did reach the website.</summary>
    public const string NotProtectedYet = "These plans were sent, but Plantoir could not confirm that the address asks for the password, so they are not shown as protected and may be open to anyone with the address. Share Again in a minute.";

    /// <summary>The refusals a failed share says as its why (<c>refusals</c>, <c>refusalsOfOne</c>).</summary>
    public const string CheckFound = "These plans were not shared, because {n} things in them need fixing first.";
    public const string CheckFoundOne = "These plans were not shared, because 1 thing in them needs fixing first.";
    public const string TooLarge = "These plans were not shared, because a file in them is larger than the 25 MB Cloudflare Pages takes.";
    public const string NoPassword = "These plans were not shared, because no username and password were given for them.";
    public const string ListNotShareable = "These plans were not shared, because the list of files to share named a file Plantoir cannot share.";
    public const string StillSharing = "These unit plans are already being shared, so they cannot be shared again until that has finished.";

    /// <summary><c>openShareLists</c>: the question, the by-name sentence and the two names of the button over the two tables.</summary>
    public const string ListsSheetTitle = "Share these files?";
    public const string ListsByName = "Both lists are by file name only. Plantoir has not read the files, so an answer written inside a page or a PDF is shared with it.";
    public const string ListsShareButton = "Share";
    public const string ListsContinueButton = "Continue";
}

/// <summary>The words of the two tables of files (<c>unitPlanning.share.wordsForTheTables</c>), named the same way.</summary>
public static class PlanShareTableWording
{
    public const string SharedTable = "Shared ({count})";
    public const string NotSharedTable = "Not shared ({count})";
    public const string CountAll = "{n}";
    public const string CountFiltered = "{shown} of {total}";
    public const string ColumnName = "Name";
    public const string ColumnUnit = "Unit";
    public const string ColumnFolder = "Folder";
    public const string ColumnKind = "Kind";
    public const string ColumnNote = "Note";
    public const string NoUnit = "Not in a unit";
    public const string MoveToNotShared = "Move to Not Shared";
    public const string MoveToShared = "Move to Shared";
    public const string MoveToNotSharedHelp = "Move the selected documents to Not shared";
    public const string MoveToSharedHelp = "Move the selected documents to Shared";

    /// <summary>Windows' own keys (<c>oneSheet.moving</c> leaves them to it; ruling 257.5), as a menu item and a tooltip show them.</summary>
    public const string MoveToNotSharedKey = "Ctrl+Shift+Right";
    public const string MoveToSharedKey = "Ctrl+Shift+Left";
    public const string MoveToNotSharedTip = MoveToNotSharedHelp + " (" + MoveToNotSharedKey + ")";
    public const string MoveToSharedTip = MoveToSharedHelp + " (" + MoveToSharedKey + ")";
    public const string MovedToNotShared = "{n} moved to Not shared.";
    public const string MovedToShared = "{n} moved to Shared.";
    public const string SearchPrompt = "Search Documents";
    public const string UnitPopup = "Unit";
    public const string AllUnits = "All Units";
    public const string KeysOnly = "Answer Keys Only";
    public const string NoteAnswerKey = "Answer key";
    public const string NoteMayBe = "May be an answer key";
    public const string NoteOpenKey = "Answer key, open to anyone with the address";
    public const string NoteCannotShare = "Plantoir shares PDFs, text files, pages and pictures, not files of this kind. Save it as a PDF to share it.";
    public const string OwnFilesLine = "The plan's own pages, pictures, stylesheets and fonts ({n} files) always go and are not listed here.";
    public const string ShareCounts = "{shared} documents will be shared and {heldBack} held back.";
    public const string ShareCountsOne = "1 document will be shared and {heldBack} held back.";
    public const string EmptyTable = "(none)";
}
