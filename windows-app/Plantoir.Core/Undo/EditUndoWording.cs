using Plantoir.Core.Models;

namespace Plantoir.Core.Undo;

/// <summary>What a dialog says: its title, then its message, kept apart (the review of the mac's u7-25, MEDIUM 1).</summary>
public sealed record EditUndoSaid(string Title, string Message)
{
    /// <summary>
    /// The title is the first sentence of one ruled sentence cut in two
    /// (<see cref="EditUndoWording.Parts"/>), so title and message read as one;
    /// false for a heading such as "Obsidian didn’t close", whose message is
    /// the whole sentence (E3d's review, MEDIUM 1).
    /// </summary>
    public bool TitleIsTheFirstSentence { get; init; }
}

/// <summary>
/// #949 E3 (the mac's <c>EditUndoWording</c>, u7-25): what Edit ▸ Undo and
/// Edit ▸ Redo say when they do not go ahead, and the trail line that records
/// it. The sentences are <c>shared-rules.json → undo.wording</c>, letter for
/// letter (Round 21 numbers 1 to 3); the action is named as the item names it,
/// without "Undo " or "Redo ", and the computer is "your PC". A reason with no
/// ruled words says nothing and writes its trail line only.
/// </summary>
internal static class EditUndoWording
{
    // ---- Stored properties ---------------------------------------------------------

    /// <summary><c>undo.wording.editUndoRefusedChangedSince</c>.</summary>
    internal const string UndoRefusedChangedSince = "Plantoir did not undo {action}, because “{page}” has been changed since then. Nothing was changed.";

    /// <summary><c>undo.wording.editRedoRefusedChangedSince</c>.</summary>
    internal const string RedoRefusedChangedSince = "Plantoir did not redo {action}, because “{page}” has been changed since then. Nothing was changed.";

    /// <summary><c>undo.wording.editUndoEarlierChangesGone</c>: the second paragraph of an Undo refused for a change since, when the list was cleared.</summary>
    internal const string EarlierChangesGone = "Earlier changes can no longer be undone. To get an earlier version back, restore the course from a backup.";

    /// <summary><c>undo.wording.editUndoStillWorking</c>.</summary>
    internal const string UndoStillWorking = "Plantoir did not undo {action}, because it is still working on {course}. Wait until it has finished, then choose Edit > Undo again.";

    /// <summary><c>undo.wording.editRedoStillWorking</c>.</summary>
    internal const string RedoStillWorking = "Plantoir did not redo {action}, because it is still working on {course}. Wait until it has finished, then choose Edit > Redo again.";

    /// <summary><c>undo.wording.editUndoListUnreadable</c>.</summary>
    internal const string UndoListUnreadable = "Plantoir could not undo {action}, because it could not read its record of your recent changes. Nothing was changed. Check that your {computer} has free disk space, then try again. If it happens again, quit and reopen Plantoir.";

    /// <summary><c>undo.wording.editRedoListUnreadable</c>.</summary>
    internal const string RedoListUnreadable = "Plantoir could not redo {action}, because it could not read its record of your recent changes. Nothing was changed. Check that your {computer} has free disk space, then try again. If it happens again, quit and reopen Plantoir.";

    // Round 33 number 1 of 2026-12-12-RULINGS-pm (2026-12-17): undo.wording's
    // keys since the mac's half (#899 Mac A), "your PC" as the contract's other sentences.

    /// <summary>A page in use, or one that cannot be written now (the mac's half: <c>editUndoCouldNotBeChanged</c>).</summary>
    internal const string UndoCouldNotBeChanged = "Plantoir could not undo {action}, because “{page}” could not be changed. Wait a moment, then choose Edit > Undo again.";

    /// <summary>The mac's half: <c>editRedoCouldNotBeChanged</c>.</summary>
    internal const string RedoCouldNotBeChanged = "Plantoir could not redo {action}, because “{page}” could not be changed. Wait a moment, then choose Edit > Redo again.";

    /// <summary>The disk is full (the mac's half: <c>editUndoDiskFull</c>).</summary>
    internal const string UndoDiskFull = "Plantoir could not undo {action}, because {disk} is full. Make some room, then choose Edit > Undo again.";

    /// <summary>The mac's half: <c>editRedoDiskFull</c>.</summary>
    internal const string RedoDiskFull = "Plantoir could not redo {action}, because {disk} is full. Make some room, then choose Edit > Redo again.";

    /// <summary>Windows' words for <c>{disk}</c> (<c>undo.wording.diskFullDisk.windows</c>; the Mac says "this Mac's disk", Round 33 number 1).</summary>
    internal const string DiskFullDisk = "your PC's disk";

    // Round 38 number 1 of 2026-12-12-RULINGS-pm (2026-12-18), WINDOWS ONLY by
    // number 8: a file of the course that another program holds open.

    /// <summary><c>undo.wording.editUndoInUseByAProgram</c>: Windows names the one program holding the file.</summary>
    internal const string UndoInUseByAProgram = "Plantoir could not undo {action}, because {program} is using one of this course's files. Close {program}, then choose Edit > Undo again.";

    /// <summary><c>undo.wording.editRedoInUseByAProgram</c>.</summary>
    internal const string RedoInUseByAProgram = "Plantoir could not redo {action}, because {program} is using one of this course's files. Close {program}, then choose Edit > Redo again.";

    /// <summary><c>undo.wording.editUndoInUseByAnotherProgram</c>: no one program known.</summary>
    internal const string UndoInUseByAnotherProgram = "Plantoir could not undo {action}, because another program is using one of this course's files. Close any program that has this course open, then choose Edit > Undo again.";

    /// <summary><c>undo.wording.editRedoInUseByAnotherProgram</c>.</summary>
    internal const string RedoInUseByAnotherProgram = "Plantoir could not redo {action}, because another program is using one of this course's files. Close any program that has this course open, then choose Edit > Redo again.";

    // Round 39 numbers 1 and 2 (2026-12-18), Windows: a teacher's own page in
    // use names the page; no permission says read-only with File Explorer; a
    // cause Windows cannot tell says the plain fallback.

    // Round 40 number 2 of 2026-12-12-RULINGS-pm (2026-12-18), WINDOWS ONLY:
    // a file in a folder deploy's destination in use; the file is not named.
    // Kept here, not in contracts/: every Windows-only undo.wording key is
    // also listed in the mac's UndoSweepFindingsTests (saidOnlyOnWindows), so
    // its contract rows are a both-platform piece of their own (#1071 D4a1).

    /// <summary><c>editUndoDeployWebsiteFileInUseByAProgram</c>.</summary>
    internal const string UndoDeployWebsiteFileInUseByAProgram = "Plantoir could not undo {action}, because {program} is using one of the website's files. Close {program}, then choose Edit > Undo again.";

    /// <summary><c>editRedoDeployWebsiteFileInUseByAProgram</c>.</summary>
    internal const string RedoDeployWebsiteFileInUseByAProgram = "Plantoir could not redo {action}, because {program} is using one of the website's files. Close {program}, then choose Edit > Redo again.";

    /// <summary><c>editUndoDeployWebsiteFileInUseByAnotherProgram</c>.</summary>
    internal const string UndoDeployWebsiteFileInUseByAnotherProgram = "Plantoir could not undo {action}, because another program is using one of the website's files. Close any program that has the website's folder open, then choose Edit > Undo again.";

    /// <summary><c>editRedoDeployWebsiteFileInUseByAnotherProgram</c>.</summary>
    internal const string RedoDeployWebsiteFileInUseByAnotherProgram = "Plantoir could not redo {action}, because another program is using one of the website's files. Close any program that has the website's folder open, then choose Edit > Redo again.";

    /// <summary><c>undo.wording.editUndoPageInUseByAProgram</c>.</summary>
    internal const string UndoPageInUseByAProgram = "Plantoir could not undo {action}, because {program} is using “{page}”. Close {program}, then choose Edit > Undo again.";

    /// <summary><c>undo.wording.editRedoPageInUseByAProgram</c>.</summary>
    internal const string RedoPageInUseByAProgram = "Plantoir could not redo {action}, because {program} is using “{page}”. Close {program}, then choose Edit > Redo again.";

    /// <summary><c>undo.wording.editUndoPageInUseByAnotherProgram</c>.</summary>
    internal const string UndoPageInUseByAnotherProgram = "Plantoir could not undo {action}, because another program is using “{page}”. Close any program that has it open, then choose Edit > Undo again.";

    /// <summary><c>undo.wording.editRedoPageInUseByAnotherProgram</c>.</summary>
    internal const string RedoPageInUseByAnotherProgram = "Plantoir could not redo {action}, because another program is using “{page}”. Close any program that has it open, then choose Edit > Redo again.";

    /// <summary><c>undo.wording.editUndoFileReadOnlyOnWindows</c>.</summary>
    internal const string UndoFileReadOnly = "Plantoir could not undo {action}, because one of this course's files is read-only. Change its permissions in File Explorer, then choose Edit > Undo again.";

    /// <summary><c>undo.wording.editRedoFileReadOnlyOnWindows</c>.</summary>
    internal const string RedoFileReadOnly = "Plantoir could not redo {action}, because one of this course's files is read-only. Change its permissions in File Explorer, then choose Edit > Redo again.";

    /// <summary><c>undo.wording.editUndoFileReadOnlyWithStepsOnWindows</c>: the file itself has the Read-only attribute (ruling 216).</summary>
    internal const string UndoFileReadOnlyWithSteps = "Plantoir could not undo {action}, because one of this course's files is read-only. To change that, right-click it in File Explorer, choose Properties, and clear the Read-only checkbox. Then choose Edit > Undo again.";

    /// <summary><c>undo.wording.editRedoFileReadOnlyWithStepsOnWindows</c>.</summary>
    internal const string RedoFileReadOnlyWithSteps = "Plantoir could not redo {action}, because one of this course's files is read-only. To change that, right-click it in File Explorer, choose Properties, and clear the Read-only checkbox. Then choose Edit > Redo again.";

    /// <summary><c>undo.wording.editUndoCouldNotTellWhy</c>: the plain fallback, on both platforms since Round 39 number 1.</summary>
    internal const string UndoCouldNotTellWhy = "Plantoir could not undo {action}. Choose Edit > Undo again.";

    /// <summary><c>undo.wording.editRedoCouldNotTellWhy</c>.</summary>
    internal const string RedoCouldNotTellWhy = "Plantoir could not redo {action}. Choose Edit > Redo again.";

    // Round 39 number 7 of 2026-12-12-RULINGS-pm (2026-12-18), both platforms:
    // a step whose kept files are gone (contentMissing), whatever file it names.

    /// <summary><c>undo.wording.editUndoKeptFilesDeleted</c>: the files Plantoir keeps for Undo are gone.</summary>
    internal const string UndoKeptFilesDeleted = "Plantoir could not undo {action}, because the files it keeps for Undo have been deleted from this working folder. To get an earlier version back, restore the course from a backup.";

    /// <summary><c>undo.wording.editRedoKeptFilesDeleted</c>.</summary>
    internal const string RedoKeptFilesDeleted = "Plantoir could not redo {action}, because the files it keeps for Undo have been deleted from this working folder. To get an earlier version back, restore the course from a backup.";

    /// <summary><c>undo.wording.inUseSettingsChangeAction.words</c>: a Settings change's plain item, in place of an action's name.</summary>
    internal const string SettingsChangeAction = "this change";

    /// <summary>The trail's reason when the step the item named is no longer the newest.</summary>
    internal const string ReasonNotTheNamedStep = "the step it named was no longer the newest";

    /// <summary>The trail's reason when Obsidian did not close.</summary>
    internal const string ReasonObsidianStillOpen = "Obsidian was still open";

    // ---- Functions -------------------------------------------------------------------

    /// <summary>
    /// A ruled sentence as a dialog's title and message: the template is cut at
    /// its first ". " BEFORE anything is put in, so a page named "Unit 1.
    /// Introduction" is never cut (the mac's u7-25 review, MEDIUM 1).
    /// </summary>
    internal static EditUndoSaid Parts(string template, string action, string? page = null, string? course = null, string? program = null)
    {
        int end = template.IndexOf(". ", StringComparison.Ordinal);
        string title = template.Substring(0, end + 1);
        string message = template.Substring(end + 2);
        return new EditUndoSaid(Fill(title, action, page, course, program), Fill(message, action, page, course, program)) { TitleIsTheFirstSentence = true };
    }

    /// <summary>The placeholders put in: the action, the page, the course, the program, and this app's word for the computer.</summary>
    private static string Fill(string text, string action, string? page, string? course, string? program)
    {
        string filled = text.Replace("{action}", action, StringComparison.Ordinal);
        if (page is not null) filled = filled.Replace("{page}", page, StringComparison.Ordinal);
        if (course is not null) filled = filled.Replace("{course}", course, StringComparison.Ordinal);
        if (program is not null) filled = filled.Replace("{program}", program, StringComparison.Ordinal);
        filled = filled.Replace("{disk}", DiskFullDisk, StringComparison.Ordinal);
        return filled.Replace("{computer}", MachineWord.Name, StringComparison.Ordinal);
    }

    /// <summary>A page as the sentence names it: its file name, without ".md".</summary>
    internal static string PageName(string path)
    {
        string forward = path.Replace('\\', '/');
        int slash = forward.LastIndexOf('/');
        string fileName = slash >= 0 ? forward.Substring(slash + 1) : forward;
        if (fileName.EndsWith(".md", StringComparison.OrdinalIgnoreCase)) return fileName.Substring(0, fileName.Length - 3);
        return fileName;
    }

    /// <summary>A website leg refused (#1071 D3a1, the mac's <c>websiteWords</c>): the contract's alert, or nothing (a Redo found changed since, Round 12 R1).</summary>
    private static EditUndoSaid? WebsiteWords(UndoRefusal refusal, bool backward, string target)
    {
        UndoDeployAlert? alert = refusal.Kind switch
        {
            UndoRefusalKind.ChangedSince => refusal.WebsiteBeforeUnknown ? UndoDeployAlert.BeforeUnknown : UndoDeployAlert.ChangedSince,
            UndoRefusalKind.CannotTellNow or UndoRefusalKind.CouldNotWrite => UndoDeployAlert.HostDidNotAnswer,
            _ => null,
        };
        if (alert is not { } which || UndoDeployStep.AlertWords(which, !backward, target) is not { } words) return null;
        return new EditUndoSaid(words.Title, words.Message);
    }

    /// <summary>
    /// A folder deploy's move refused at a file (#1071 D4a1): shown in use,
    /// Round 40 number 2 (the file not named), or, when it is a copy Plantoir
    /// keeps inside the working folder, the course's own sentences (Round 42
    /// number 16); a full disk, its sentence; any
    /// other failure, Round 33 number 1's first sentence naming the deploy's
    /// folder (the mac's form).
    /// </summary>
    private static EditUndoSaid? DeployFolderWords(UndoOutcome outcome, UndoRefusal refusal, string deployFolder, bool backward, string action, FileHolders? holders)
    {
        if (refusal.Kind == UndoRefusalKind.FileIsInUse && ShownInUse(outcome, holders))
        {
            string? program = holders is { Kind: FileHoldersKind.OneName } named ? named.Name : null;
            if (UndoHeldByZip.IsAFileOfTheHeldPlace(refusal.Path!)) return OneOfTheCoursesFilesInUse(backward, action, program);
            if (!string.IsNullOrWhiteSpace(program))
                return Parts(backward ? UndoDeployWebsiteFileInUseByAProgram : RedoDeployWebsiteFileInUseByAProgram, action, program: program);
            return Parts(backward ? UndoDeployWebsiteFileInUseByAnotherProgram : RedoDeployWebsiteFileInUseByAnotherProgram, action);
        }
        if (refusal.Kind == UndoRefusalKind.CouldNotWrite && refusal.DiskIsFull)
            return Parts(backward ? UndoDiskFull : RedoDiskFull, action);
        string folderName = System.IO.Path.GetFileName(deployFolder.TrimEnd('\\', '/'));
        return Parts(backward ? UndoCouldNotBeChanged : RedoCouldNotBeChanged, action, page: folderName);
    }

    /// <summary>
    /// What is said for an outcome that did not move, or null where none is
    /// ruled: not available and nothing to undo (ruling 10), a refusal with no
    /// ruled words (<see cref="CouldNotGoAhead"/>), a plain item (a Settings change), a busy course not known, a
    /// step no longer the one named.
    /// </summary>
    /// <remarks>
    /// <paramref name="holders"/> is what Windows says holds the file
    /// (<see cref="FileToAskAbout"/>, <see cref="IProgramUsingAFile"/>; null:
    /// not asked). An in-use sentence is said only when the file was shown to
    /// be in use (<see cref="ShownInUse"/>); one name: the program by name,
    /// else "another program" (Round 38 number 1). Every other refusal says
    /// what it said before. <paramref name="workingFolder"/> is where a file
    /// refused is looked at (it reads the disk: never on the UI thread); null looks at none.
    /// </remarks>
    internal static EditUndoSaid? WhatToSay(UndoOutcome outcome, bool backward, UndoMenuJudged judged, FileHolders? holders = null, string? workingFolder = null)
    {
        if (outcome.NotTheNamedStep) return null;
        // Round 39 number 7: a step whose kept files are gone says so before any
        // file is looked at, whatever it names (none, a website leg, a file of
        // Plantoir's own, a Settings change), as the mac's batch 2.
        if (outcome.Kind == UndoOutcomeKind.Refused && outcome.Refusal is { Kind: UndoRefusalKind.ContentMissing })
            return Parts(backward ? UndoKeptFilesDeleted : RedoKeptFilesDeleted, judged.Name ?? SettingsChangeAction);
        if (outcome.Kind == UndoOutcomeKind.Refused && outcome.Refusal is { Path: { } website } refused && UndoDeployStep.IsWebsiteTarget(website))
            return WebsiteWords(refused, backward, website);
        if (outcome.Kind == UndoOutcomeKind.Refused && outcome.Refusal is { DeployFolder: { } deployFolder } folderRefusal)
            return DeployFolderWords(outcome, folderRefusal, deployFolder, backward, judged.Name ?? SettingsChangeAction, holders);
        if (ShownInUse(outcome, holders))
        {
            string? program = holders is { Kind: FileHoldersKind.OneName } named ? named.Name : null;
            return InUse(backward, judged.Name ?? SettingsChangeAction, program, outcome.Refusal!.Path!);
        }
        if (NotShownInUseOrWrite(outcome, workingFolder) is { } said) return said(backward, judged.Name ?? SettingsChangeAction);
        if (judged.Name is not { } action) return null;
        switch (outcome.Kind)
        {
            case UndoOutcomeKind.Refused:
                if (outcome.Refusal is not { } refusal) return null;
                if (refusal.Kind != UndoRefusalKind.ChangedSince) return CouldNotGoAhead(refusal, backward, action);
                string page = PageName(refusal.Path ?? "");
                EditUndoSaid parts = Parts(backward ? UndoRefusedChangedSince : RedoRefusedChangedSince, action, page: page);
                // The second paragraph only for an Undo that cleared the list: a Redo keeps its list (ruling 20).
                if (backward && outcome.ClearedTheList) return parts with { Message = parts.Message + "\n\n" + EarlierChangesGone };
                return parts;
            case UndoOutcomeKind.AnotherChangeIsUnderWay:
                if (judged.Course is not { } course) return null;
                return Parts(backward ? UndoStillWorking : RedoStillWorking, action, course: course);
            case UndoOutcomeKind.ListUnavailable:
                return Parts(backward ? UndoListUnreadable : RedoListUnreadable, action);
            default:
                return null;
        }
    }

    /// <summary>
    /// Round 33 number 1: a page in use or one that cannot be written "could
    /// not be changed", a full disk says so; a page that cannot be read now
    /// takes the first sentence only where a page is named, and a step this
    /// version cannot read says nothing (no page). A step whose kept content is
    /// gone never comes here (Round 39 number 7, <see cref="WhatToSay"/>).
    /// </summary>
    private static EditUndoSaid? CouldNotGoAhead(UndoRefusal refusal, bool backward, string action)
    {
        if (refusal.Kind == UndoRefusalKind.NotReadable) return null;
        if (refusal.Kind == UndoRefusalKind.CouldNotWrite && refusal.DiskIsFull)
            return Parts(backward ? UndoDiskFull : RedoDiskFull, action);
        if (string.IsNullOrEmpty(refusal.Path)) return null;
        // E3d's review, MEDIUM 2: only a teacher's page or folder is named; a
        // file Plantoir keeps for itself (course_config.json, .obsidian, a
        // hidden folder) is never shown, so nothing is said and the trail line
        // names it. Its own name is a question for Russell (PARKED).
        if (!IsATeachersPageOrFolder(refusal.Path)) return null;
        return Parts(backward ? UndoCouldNotBeChanged : RedoCouldNotBeChanged, action, page: PageName(refusal.Path));
    }

    /// <summary>
    /// Round 38 number 1: the file to ask Windows about, when the refusal is a
    /// file of the course in use that is not one of the teacher's own pages or
    /// folders (those keep Round 33's "“{page}” could not be changed"); null
    /// otherwise, and for an in-use refusal that names no file.
    /// </summary>
    internal static string? FileToAskAbout(UndoOutcome outcome)
    {
        if (outcome.NotTheNamedStep || outcome.Kind != UndoOutcomeKind.Refused) return null;
        if (outcome.Refusal is not { Kind: UndoRefusalKind.FileIsInUse, Path: { Length: > 0 } path }) return null;
        // Round 39 number 2: a teacher's own page is asked about too.
        return path;
    }

    /// <summary>
    /// The review of Round 38 Windows, MEDIUM 1: a file asked about is said to
    /// be in use only when Windows said sharing or lock violation, or the
    /// Restart Manager found a holder other than Plantoir; never when only
    /// Plantoir held it (LOW 2: what was said before, and the trail says so).
    /// Access denied with no holder, a path gone, a device not ready: not in
    /// use (Round 39 number 1's read-only sentence or plain fallback, or for a
    /// teacher's page Round 33's).
    /// </summary>
    internal static bool ShownInUse(UndoOutcome outcome, FileHolders? holders)
    {
        if (FileToAskAbout(outcome) is null) return false;
        if (holders is { OnlyPlantoir: true }) return false;
        if (holders is { AnotherHolderFound: true }) return true;
        return outcome.Refusal!.SharingViolation;
    }

    /// <summary>The trail's words added when only Plantoir held the file when asked (LOW 2).</summary>
    internal const string OnlyPlantoirHeldIt = " (only Plantoir held it when asked)";

    /// <summary>
    /// The in-use sentence: the program by name when Windows named one, else
    /// "another program"; a teacher's own page or folder by its name (Round 39
    /// number 2), any other file as "one of this course's files" (Round 38).
    /// </summary>
    private static EditUndoSaid InUse(bool backward, string action, string? program, string path)
    {
        bool named = !string.IsNullOrWhiteSpace(program);
        if (IsATeachersPageOrFolder(path))
        {
            string page = PageName(path);
            if (named) return Parts(backward ? UndoPageInUseByAProgram : RedoPageInUseByAProgram, action, page: page, program: program);
            return Parts(backward ? UndoPageInUseByAnotherProgram : RedoPageInUseByAnotherProgram, action, page: page);
        }
        return OneOfTheCoursesFilesInUse(backward, action, program);
    }

    /// <summary>"one of this course's files" in use (Round 38 number 1): by the program's name, or by "another program".</summary>
    private static EditUndoSaid OneOfTheCoursesFilesInUse(bool backward, string action, string? program)
    {
        if (!string.IsNullOrWhiteSpace(program)) return Parts(backward ? UndoInUseByAProgram : RedoInUseByAProgram, action, program: program);
        return Parts(backward ? UndoInUseByAnotherProgram : RedoInUseByAnotherProgram, action);
    }

    /// <summary>
    /// Round 39 number 1, a file that is not one of the teacher's own and was
    /// not shown in use: access denied (no permission), or a write refused for
    /// permission, says the read-only sentence with File Explorer; any other
    /// cause Windows cannot tell says the plain fallback. A full disk keeps its
    /// own sentence; a teacher's own page keeps Round 33's; null otherwise. The
    /// steps are given only when the file itself has the Read-only attribute (ruling 216).
    /// </summary>
    private static Func<bool, string, EditUndoSaid>? NotShownInUseOrWrite(UndoOutcome outcome, string? workingFolder)
    {
        if (outcome.Kind != UndoOutcomeKind.Refused) return null;
        if (outcome.Refusal is not { Path: { Length: > 0 } path } refusal || IsATeachersPageOrFolder(path)) return null;
        Func<bool, string, EditUndoSaid> readOnly = (backward, action) => Parts(backward ? UndoFileReadOnly : RedoFileReadOnly, action);
        Func<bool, string, EditUndoSaid> fallback = (backward, action) => Parts(backward ? UndoCouldNotTellWhy : RedoCouldNotTellWhy, action);
        if (workingFolder is not null && UndoSwap.IsRefusedForBeingReadOnly(refusal, UndoDoor.FullPath(workingFolder, path)))
            return (backward, action) => Parts(backward ? UndoFileReadOnlyWithSteps : RedoFileReadOnlyWithSteps, action);
        if (refusal.Kind == UndoRefusalKind.FileIsInUse) return refusal.AccessDenied && !refusal.SharingViolation ? readOnly : fallback;
        if (refusal.Kind == UndoRefusalKind.CouldNotWrite && !refusal.DiskIsFull) return refusal.EveryKeptNameTaken ? fallback : readOnly;
        return null;
    }

    /// <summary>
    /// A path a teacher would know by its name: a page (".md") or a folder
    /// (no extension), with no part hidden by a leading dot.
    /// </summary>
    internal static bool IsATeachersPageOrFolder(string path)
    {
        string[] parts = path.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return false;
        foreach (string part in parts)
        {
            if (part.StartsWith('.')) return false;
        }
        string last = parts[parts.Length - 1];
        if (last.EndsWith(".md", StringComparison.OrdinalIgnoreCase)) return true;
        return !last.Contains('.');
    }

    /// <summary>The trail's reason for an outcome that did not move, or null when nothing is written (not available, nothing to undo).</summary>
    internal static string? Reason(UndoOutcome outcome)
    {
        if (outcome.NotTheNamedStep) return ReasonNotTheNamedStep;
        switch (outcome.Kind)
        {
            case UndoOutcomeKind.Refused:
                UndoRefusal? refusal = outcome.Refusal;
                string path = refusal?.Path ?? "";
                switch (refusal?.Kind)
                {
                    case UndoRefusalKind.ChangedSince:
                        if (refusal.Others > 0) return path + " changed since and " + refusal.Others + " more";
                        return path + " changed since";
                    case UndoRefusalKind.FileIsInUse when refusal.DeployFolder is not null && !UndoHeldByZip.IsAFileOfTheHeldPlace(path):
                        return path + " in a folder deploy's folder is in use by another program";
                    case UndoRefusalKind.CouldNotWrite when refusal.DeployFolder is not null && !UndoHeldByZip.IsAFileOfTheHeldPlace(path):
                        return "could not write " + path + " in a folder deploy's folder";
                    case UndoRefusalKind.FileIsInUse:
                        return path + " is in use by another program";
                    case UndoRefusalKind.CannotTellNow:
                        return path + " could not be read just now";
                    case UndoRefusalKind.CouldNotWrite:
                        if (refusal.DiskIsFull) return "nothing could be written to " + path + ", because the disk is full";
                        return "nothing could be written to " + path;
                    case UndoRefusalKind.ContentMissing:
                        return "what " + path + " held before is no longer kept";
                    default:
                        return "the step could not be read by this version";
                }
            case UndoOutcomeKind.AnotherChangeIsUnderWay:
                return "another change was under way";
            case UndoOutcomeKind.ListUnavailable:
                return "the undo list could not be read";
            default:
                return null;
        }
    }

    /// <summary>
    /// The "undo or redo refused" line, after the place: "Undo Publish Pages
    /// from the Edit menu was refused: A.md changed since. The list is kept."
    /// </summary>
    internal static string RefusedLine(string title, string reason, bool clearedTheList)
    {
        string start = title + " from the Edit menu was refused: " + reason;
        if (clearedTheList) return start + "; the list was cleared.";
        return start + ". The list is kept.";
    }

    /// <summary>The item's title as the trail names it: "Undo " or "Redo " and the step's name, or plain, never the course in brackets.</summary>
    internal static string TitleOf(UndoMenuJudged judged)
    {
        string word = UndoMenuTitles.Word(judged.Backward);
        if (judged.Name is null) return word;
        return word + " " + judged.Name;
    }

    /// <summary>
    /// The "undid or redid a change" line, after the place (the mac's
    /// <c>noteTheMove</c>): "Undo Add Section from the Edit menu", then
    /// "; 1 file left as it was" or "; {n} files left as they were" when the
    /// move left files where they were (#1083). A Settings change is named
    /// plain "Undo": Windows' judged answer carries no setting key yet.
    /// </summary>
    internal static string MovedLine(UndoMenuJudged judged, int leftApart)
    {
        string line = TitleOf(judged) + " from the Edit menu";
        if (leftApart == 1) return line + "; 1 file left as it was";
        if (leftApart > 1) return line + "; " + leftApart + " files left as they were";
        return line;
    }

    /// <summary>The one trail line for a choice that did not move the step it named.</summary>
    internal static UndoTrailLine RefusedTrailLine(UndoMenuJudged judged, string reason, bool clearedTheList) =>
        new(Scripting.ActivityTrail.Event.UndoOrRedoRefused, judged.Course, judged.Section,
            RefusedLine(TitleOf(judged), reason, clearedTheList));
}
