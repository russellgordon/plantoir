import XCTest
@testable import QuartzTeachers

/// Every write into a working folder will go through ONE door,
/// `JournaledWrite`, before Undo and Redo are switched on (#899, plan 3.3,
/// review 22). This scan reads ALL the product source (`Models`, `Views`,
/// `Scripting` and `App`) and fails on any file-writing call in a file that
/// is not on the list below, with as many calls as the list says: a new
/// writer, or a new call beside an allowed one, is red until somebody
/// decides whether it is a step. An entry nothing matches any more is red as
/// stale.
///
/// Three kinds of reason:
/// - `door`: the list itself (`Models/Undo`).
/// - `notAStep`: writes that are not a teacher's change (plan 7: the trail,
///   leases, the toolchain mirror, model downloads, problem reports, world
///   records and so on).
/// - `waitsFor`: a teacher's change not yet journaled, and the piece of
///   #899 that wires it. **No release ships while any `waitsFor`
///   remains**: `testNoWriterWaitsBeforeARelease`, run by the release
///   checklist, says so.
///
/// What counts as a writing call (widened after U1's reviews, and again
/// after its second, the director's ruling 7): Foundation's writes, moves,
/// removals, copies, attribute and resource-value changes, links and the
/// Trash (`trashItem`, `NSWorkspace`'s `recycle`); a `FileHandle` opened for
/// writing; the C calls that write (`rename`, `link`, `unlink`, `mkdir`,
/// `chmod`, `truncate` and the like, and `open` with a flag that writes); and
/// a tool that writes run as a process (`/usr/bin/ditto`, `/bin/mv`,
/// `/bin/cp`, `/bin/rm` and the others in `writingTools`, a shell among
/// them); and a launcher named in quotes (`setup.sh`, `preview.sh`,
/// `deploy.sh`), so whoever starts one is listed with what it waits for
/// (the director's ruling 9 on U1's third round, which also added `rmdir`,
/// `remove`, `mkstemp`, `utimes`, the extended-attribute calls and
/// NSWorkspace's `duplicate`). A call split
/// across lines counts too: a line that ends in `(` is read together with
/// the next. The count is per file, so a file can swap one write for
/// another and stay green: the list says WHO writes, and a new writer is
/// what it catches.
final class UndoWriterScanTests: XCTestCase {

    // MARK: - Stored properties

    /// The calls that write, move or remove a file, as the text a line holds.
    static let writingCalls: [String] = [
        "write(to:",
        "write(toFile:",
        // With its dot, so `removeItem(` is not counted twice (it holds
        // `moveItem(`; found in U1's third round: every removal had been
        // counted as two writes).
        ".moveItem(",
        "removeItem(",
        "copyItem(",
        "replaceItemAt(",
        "replaceItem(at:",
        "createDirectory(",
        "createFile(",
        "trashItem(",
        "setAttributes(",
        "createSymbolicLink(",
        "linkItem(",
        "FileHandle(forWritingTo",
        "FileHandle(forWritingAtPath",
        "FileHandle(forUpdating",
        ".truncate(atOffset:",
        "renamex_np(",
        "copyfile(",
        "removefile(",
        "Darwin.rename(",
        "Darwin.link(",
        "Darwin.unlink(",
        "setResourceValues(",
        "recycle(",
        // NSWorkspace's copy beside the original.
        ".duplicate(",
    ]

    /// Tools that write, counted once on a line that names one by its path
    /// (`"/usr/bin/ditto"`, or `/bin/rm ` inside a script the app writes).
    ///
    /// A SHELL counts as a tool that writes (`/bin/bash`, `/bin/sh`,
    /// `/bin/zsh`): whatever it runs can write a course (the director's
    /// ruling 9 on U1's third round, after `ScriptRunner` ran `setup.sh`
    /// through `/bin/bash` uncounted).
    static let writingTools: [String] = [
        "ditto", "mv", "cp", "rm", "rsync", "unzip", "zip", "chmod", "chflags", "ln", "mkdir", "touch", "tar",
        "bash", "sh", "zsh",
    ]

    /// The launchers, which write course files themselves (`setup.sh` makes
    /// a course, `preview.sh` rewrites a course's `course_config.json`,
    /// `deploy.sh` writes the published-pages record and the site markers),
    /// counted once on a line that names one in quotes: whoever starts one
    /// is on the list with what it waits for (ruling 9).
    static let launchers: [String] = ["setup.sh", "preview.sh", "deploy.sh"]

    /// Where those tools live.
    static let toolFolders: [String] = ["/bin/", "/usr/bin/", "/sbin/", "/usr/sbin/"]

    /// C calls that write, counted only as a call of their own: not after a
    /// dot (`CourseRenamer.rename(`), not inside a longer name, and not where
    /// a function or a case of that name is declared.
    static let bareWritingCalls: [String] = [
        "rename",
        "link",
        "unlink",
        "symlink",
        "mkdir",
        "chmod",
        "fchmod",
        "chflags",
        "fchflags",
        "truncate",
        "ftruncate",
        "fopen",
        "rmdir",
        "remove",
        "mkstemp",
        "mkdtemp",
        "utimes",
        "futimes",
        "lutimes",
        "setxattr",
        "fsetxattr",
        "removexattr",
        "fremovexattr",
    ]

    /// `open(` counts once on a line that also names one of these flags.
    static let openForWritingFlags: [String] = ["O_WRONLY", "O_RDWR", "O_CREAT"]

    /// The product source folders scanned: all of them.
    static let scannedFolders: [String] = ["Models", "Views", "Scripting", "App"]

    /// Every file allowed to write, with how many writing calls it holds and
    /// why. Paths are under `QuartzTeachers/`.
    static let allowed: [String: (calls: Int, reason: String)] = [
        "App/ProblemReportCommands.swift": (4, "notAStep: a problem report, built and saved outside every course"),
        "Views/Section/CircuitFilePanels.swift": (3, "notAStep: a file the teacher names and places in the system's save panel, from the circuit simulator (#487), and the temporary copy it came in removed; theirs, as the problem report is"),
        "App/QuartzTeachersApp.swift": (2, "notAStep: the app's own state folder for `--state-dir`, and a debug build's test seam writing what Show in Finder was asked to show into a file the test names, only with --state-dir (#899 U3c, Russell's second ruling of 2026-11-20, night)"),
        "Models/ArchivedCourseSections.swift": (1, "notAStep: `unzip -p` reads an archived course's course_config.json to its output and writes nothing (#1002)"),
        "Models/AgentGuidance.swift": (2, "notAStep: guidance for an outside assistant, written outside every course, as ClaudeCodeLauncher's and AssistantSetUpCentre's entries say (Russell, 2026-12-12 morning, Q-G: not an Undo step; #899 U4d-11)"),
        "Models/Assist/AppRulesContract.swift": (1, "notAStep: writes the contract files for `--write-contracts`, a developer's command"),
        "Models/Assist/AssistChangeHistory.swift": (3, "notAStep: an outside assistant's own undo (Round 27 number 5), the file it writes back given the permissions it had (#961); the built-in assistant's use goes in u7-16"),
        "Models/Assist/AssistContract.swift": (2, "notAStep: writes the contract files for `--write-contracts`, a developer's command"),
        "Models/Assist/AssistModelStore.swift": (7, "notAStep: the assistant's model download and removal (class D, plan 7)"),
        "Models/Assist/AssistServerHost.swift": (5, "notAStep: the assistant's own launch files"),
        "Models/Assist/AssistSiteWork.swift": (1, "notAStep: starts preview.sh with --report-preflight-changes and a new report file in the working folder's builds folder, so its preflight writes nothing in a course; everything the file reports lands as one step through PreviewSettingsStep (#899 U4d-5, U4d-P2)"),
        "Models/Assist/ClaudeCodeLauncher.swift": (4, "notAStep: an outside assistant's launch files, outside any course"),
        "Models/Assist/CodexLauncher.swift": (2, "notAStep: an outside assistant's launch files, outside any course"),
        "Models/Assist/CopilotLauncher.swift": (3, "notAStep: an outside assistant's launch files, outside any course"),
        "Models/BuildOutputLocation.swift": (30, "notAStep: the mark that a course came back from Archived (#1232), the built websites' folder and its move out of the working folder, and a renamed course's link to it pointed back when recovery puts the course's folder back (#1158), and the sweep's removal of a preview report file no run names (#899 U4d-Q), in the builds folder outside every working folder"),
        "Models/BuilderWarmUp.swift": (8, "notAStep: the builder cache of #836 (class D), and the shell and launchers it warms the builder with"),
        "Models/CourseArchiver.swift": (15, "notAStep: Back Up Now (`backUpCourse`, from the menu and from the assistant's back_up_course) makes no step and clears nothing (Russell, Round 10 of 2026-12-13; #899 u7-8): it changes nothing in a course, and a backup no longer wanted is removed with Delete Backup; so are the prune's delete, the delete of a backup a newer one replaces (#1068), the `_backups` folder made and `/usr/bin/zip` writing a backup or an archive beside the course; since #899 u7-3 Remove Course… and Remove Section take their folder out through the door as ONE step held by the archive just made (`removeTree` with `heldBy`, `JournaledStep.takeOutTree`), with the settings' section list, the shelf's record and the deploys set for later they cancel in the same step, and the archive itself is what holds the folder, not a step; door (Round 14 of 2026-12-12, \"Back exactly\"): `holdLeftOut` makes the held place and zips what the archive leaves out into it with `/usr/bin/zip` before the step, and that zip is deleted again (by `holdLeftOut` on a failed zip, `takeOut` on a refused plan, `letGoOfLeftOut` on a step not made) only when no step names it; once a step names it, only the list's prune deletes it (one mode since M0); and since Mac B (Round 37 number 11) a removal's archive renamed into the held place before its step (the held place made for it), whose own move puts it back in Archived, and renamed back when the step is not made (`holdTheArchiveForItsMove`, `putTheArchiveBack`); and since #1002 a zip that failed part way is deleted, being no copy of the course (`archive`); and a zip removed again when the course's materials could not be copied into it (#1257): no archive, and nothing changed"),
        "Models/CourseConfiguration.swift": (1, "notAStep: `write(to:)` is called only on a staged folder before its landing step (Keep a Copy for Reference since U4c-10, the wizard's and Import for Reference's settings since U4c-9 and U4c-11), which is not a step; Add Section is a step since U4d-2 (#899 U4d-11); Course Settings' Save and Set School Year plan into a step since U4a (`planWrite(to:into:)`, `writeAsOneStep`), Rename folder since U4b, the unit-word rename since U4d-3 and Rename Course since U4d-6 (`planRecordOnDisk`); the plain `recordOnDisk`, with no caller since U4d-3, went in u7-26"),
        "Models/CourseRestorer.swift": (26, "notAStep: housekeeping around restores that are steps, u7-26 (since #909 its whole-course restores from a backup go through WholeCourseRestore and RestoreSwap, ONE step in place over the course since u7-5b and for an arrival since u7-5c; Restore Section N from Restore from Backup… is ONE step since u7-6b-2 (`UndoRestoreSectionStep`: the section's swap and the shared pages it plans, written in the list's lock exactly as the step records them, `writePlannedKeys`); the assistant window's Restore Section N is ONE step too since M6 (Round 27 number 1: `UndoRestoreSectionStep` between two held zips, its shared pages written in the list's lock as planned); what is left is a settle of a section's done record writing the section's keys again, and the section's website marker kept when its built site is thrown away; keeping the files a restore set aside; and removing a restore's staging folder. Restore from Archived, of a course or a section, is ONE step through the door since u7-4: the folder a createTree held by its archive, the archive moved to the held place, the shelf or the section list in the step; what is left of it here is its unpack into a staging folder in courses/.internal/restoring with a record at unpacking (swept by RestoreSettle when its process was killed), removed after the step, the held place made before it, and the archive kept in the held place, released only by the list (one mode since M0)); and since u7-6b-1 the door's own one-section swap, `swapASectionForUndo`, which makes the same three staging folders as the menu's swap and is reached only from an Undo or Redo of a section's `replaceContents` (`UndoReplaceContents.performASection`), the step's own writes, with no keys after its commit; since #1162 (Restore in Archived over what is there) four more, none of them a teacher's page or folder in its place: an archived section laid out as a course is in the restore's own staging folder (the folder made, the unzipped section moved into it: staging is not a step), the new number of a course kept for reference written into the settings of its UNPACKED copy in staging before the step takes that copy in, and `unzip -p`, which reads whether an archive is a course kept for reference and writes nothing; the swap itself is ONE step (`UndoRestoreSectionStep`, `UndoRestoreBackupStep`)"),
        "Models/DeployCommand.swift": (3, "notAStep: releaseSite's two plain moves run only inside makeIntoAReferenceCourse, on the staged copy Keep a Copy for Reference, the wizard and Import for Reference make before their landing step (U4c-10, U4c-9, U4c-11), which is not a step; the rollover PLANS its markers into its one step, planSiteRelease, U3b; the deploy.sh it names (scriptName), whose run MultiDestinationDeployRunner records as ONE step when its legs finish (#1071 D3a: each web leg a website op from its PLANTOIR_DEPLOY_REPLACED: line, a folder leg a folderDeploy op kept by --keep-replaced-in in the held place, the fragments it made, the stamp through the door; the site record a first deploy writes and a Cloudflare project remade are notAStep, Round 9 Q1, the address is kept)"),
        "Models/DeployTokens/DeployTokenPanel.swift": (1, "notAStep: runs deploy.sh --token through /bin/bash in its mode with no course and no section (#696): the teacher's deploy tokens, which are credentials and not on the list (ruling 8), in the launcher's token store outside every course"),
        "Models/FolderChanges.swift": (1, "notAStep: makes the folder it watches, when it is missing: the getting-ready folder or the one the jobs set for later are kept in (#836), outside every course"),
        "Models/FolderContainers.swift": (2, "notAStep: the website builder's containers, through a shell, outside every course"),
        "Models/FrontPageLeftBehind.swift": (3, "notAStep: Plantoir's own memory of a front page a change was refused, for the next preview or deploy (#1175, rulings 227.5, 230.1 and 230.2; file-formats.json -> frontPageLeftBehind: no Undo step); it makes .publish_state when the course has none, writes the record and removes it"),
        "Models/LegacyNetlifyRecord.swift": (14, "notAStep: moveTheLegacyMarkerIn brings the legacy Netlify record out of the built output (outside the working folder, where no step can name a place) into .netlify_sites before the rollover's step, as deploy.py's own migration does (load_netlify_marker), moving a current record no deploy can read out of its way first, or brings it in as a leftover no deploy reads, which the step then sets aside; LegacyMarkerBroughtIn.putBack moves it back for a step then refused, and removes the .netlify_sites folder it made when it is empty again (rmdir, counted: Russell's rulings of 2026-11-20; the review of U3b's fixes, round three). Never a step, by ruling"),
        "Models/MaterialsFolder.swift": (2, "notAStep: the record of a materials folder (#1257) written into a course unpacked from a backup, in the restore's staging folder, before the restore's one step takes the course in; and into the course in its place after an Undo or Redo whose materials had to get a new folder (`MaterialsAfterUndo`), while the course is still held: a step of its own would put another change on top of the move the teacher just made, and taking it back would point the course at the lost place again, so the alert says it and Redo is then refused as for any change; Choose… in Course Settings changes the same record through the door, as Save Course Settings"),
        "Models/MaterialsInAZip.swift": (17, "notAStep: a course's materials in its zip (#1257): the copy made beside the zip and removed with its staging folder, and the tools that zip it, test it, list it and unpack it; and the materials put back when their folder is gone, at a place where nothing is: in a restore they are an op of `UndoRestoreBackupStep`'s one step when the place is inside the working folder (outside it no step can name a place), and taken away again only when the restore did not go ahead and they are as they were put; after an Undo of Remove Course (`MaterialsAfterUndo`) they are no op, since the removal never took the folder"),
        "Models/ObsidianFigureAddOns.swift": (2, "notAStep: removes the two leftovers of an older Plantoir's own before the step, as staged leftovers, as ReferenceStaging's sweep is: a partial add-on folder (`<id>.plantoir-partial`) and an unfinished copy at the add-on's real place (the marker and no readable manifest, `decide`'s own check; #899 U4d-Q, ruled Q-F); since #899 U4d-9 every pass that adds an add-on then lands through the door as ONE step (addFigureAddOns)"),
        "Models/OldWebsites.swift": (1, "notAStep: the kept record of an old website, removed once Cloudflare says the website is deleted, which Undo can't bring back (#723, ruling 244.1; shared-rules.json, fullCloudflareAccount.whenDeleted); an Undo of that Roll Over leaves the website records as they are"),
        "Models/OneSectionRestore.swift": (1, "notAStep: `unzip -p` reads a backup's course_config.json to its output and writes nothing; the restore itself is CourseRestorer's (U5)"),
        "Models/PagesThatComeIn.swift": (1, "notAStep: a section's pages put in the course's form of Curriculum connection (#1070, ruling 234.1) in a restore's own staging folder (courses/.internal/restoring), before the restore's one step reads them; no page in its place in a course is written here, and a copied page's text is only answered, for Copy a Page's step to write"),
        "Models/PlanAddressLook.swift": (1, "notAStep: once every address of a shared or stopped year is seen closed, takes the notice out of Plantoir's own record of the share (plans-<year>.json, written through PlanSharing.writeMarker), or removes the record of a stopped year, as sharing and Stop Sharing do (ruling 18; #1087); no page or setting of a teacher's changes"),
        "Models/PlanSharing.swift": (8, "notAStep: sharing unit plans and stopping (ruling 18); its releasePlanMarkers runs inside a reference copy, which is U4's"),
        "Models/PlantoirDefaults.swift": (3, "notAStep: only in a `--state-dir` run, never a teacher's, and outside every course: the preferences store's own note file (and its folder) under the state folder, and the state folder's own preferences file in /private/tmp removed and its settings put back at once, so the run reads back what it changes (`makeReadyToOpen`, #1121); no setting changes, so there is nothing to undo"),
        "Models/PreviewSettingsStep.swift": (1, "notAStep: removes the run's report file once it is read, in the working folder's builds folder, outside every working folder; what the file reports lands as one step through the door (#899 U4d-5, U4d-P2)"),
        "Models/PreviewReachability.swift": (1, "notAStep: a shell that asks whether a preview answers; it writes no file"),
        "Models/RealHome.swift": (1, "notAStep: names the login shell; runs nothing"),
        "Models/ReferenceCopier.swift": (3, "notAStep: makeIntoAReferenceCourse writes the copy's settings and removes the name waiting for the live section's next website (#915), and copyContents removes the copied leases, inside the hidden staged folder Keep a Copy claimed (or the one the wizard or an import claimed), which is not a step (staging is not a step, U4 plan U4e); since #899 U4c-10 Keep a Copy lands the finished copy and its shelf arrival through the door as ONE step (ReferenceShelfStore.landAsOneStep), and Keep a Copy in place of a reference course lands through ReferenceReplacer, as ONE step (since #899 u7-7b)"),
        "Models/ReferenceCreation.swift": (1, "notAStep: prepare writes the reference course's settings into the hidden staged folder it claimed, which is not a step (staging is not a step, U4 plan U4e); since #899 U4c-9 finish lands the finished course and its shelf arrival through the door as ONE step (ReferenceShelfStore.landAsOneStep), and finishByReplacing lands through ReferenceReplacer, as ONE step (since #899 u7-7b)"),
        "Models/ReferenceImporter.swift": (3, "notAStep: importOneCourse removes the copied leases, and finishPlacedImport makes an empty Media and writes the settings, inside the hidden staged folder the import claimed, which is not a step (staging is not a step, U4 plan U4e); since #899 U4c-11 land lands each finished course and its shelf arrival through the door as ONE step (ReferenceShelfStore.landAsOneStep), and an import in place of a reference course lands through ReferenceReplacer, as ONE step (since #899 u7-7b)"),
        "Models/ReferenceLock.swift": (1, "notAStep: the lock flag only, never a file's contents: set on a staged reference copy before its landing step (makeIntoAReferenceCourse), cleared on a staging folder (ReferenceStaging, ReferenceImporter) and inside the door (UndoCheck), and put back on a kept reference course as an assertion that it is what it says (ReferenceCourseUpkeep, the folder's reading, a selected course), which changes nothing a teacher made; the unlock around a restore is CourseRestorer's (U5); a removal's locked course is taken out whole inside the door since u7-3 (#899 U4d-11)"),
        "Models/ReferenceReadingView.swift": (2, "notAStep: Obsidian's reading view set in the staged reference copy before its landing step, its only caller makeIntoAReferenceCourse (U4c-9, U4c-10, U4c-11; #899 U4d-11)"),
        "Models/ReferenceReplacer.swift": (3, "notAStep: the World's removal of the hidden staged folder a door handed over (staging is not a step, U4 plan U4e), sweepLeftovers, which settles only a .plantoir-replacing-<OLD> folder an older version left, never a place the list names, and finishDeletingFoldersTakenOut, which finishes the delete of a folder a swap took out and renamed to its -gone name, wholly a leftover once renamed (the review of u7-7b, L2); since #899 u7-7b replace makes Replace Reference Course ONE step through the door, a replacement pair (JournaledStep.replaceTree), and a stop part way is settled by recovery"),
        "Models/ReferenceShelfStore.swift": (3, "notAStep: every change a teacher makes to the shelf is a step (u7-26): an arrival from Backups is planned into its step by `UndoRestoreBackupStep` since u7-5c, the plain `recordArrival` gone since M0; a course restored from Archived plans its arrival into its step since u7-4, `planArrival(of:coursesDirectoryURL:into:)`; a removed course's forgetting is planned into Remove Course…'s step since u7-3, `forgetRemoved(_:coursesDirectoryURL:into:)`; the wizard's reference course plans its arrival into its landing step since U4c-9, Keep a Copy since U4c-10 and Import for Reference since U4c-11, `landAsOneStep`); New Group, Rename Group, Move to Group and Remove Group plan into ONE step with no course since U4c-3 (`change(inCoursesDirectory:madeBy:)`), and Start the Groups Again's move aside is one too (`startAgain`); what is left is the .internal folder Plantoir makes for the shelf, change's plain write with no maker, which no app caller reaches (every door passes its maker; only tests stand in for a change outside a step with it), and startAgain's plain move of a file it cannot read to name in a step (set aside: no permission to read Plantoir's own shelf file)"),
        "Models/ReferenceStaging.swift": (6, "notAStep: the claim of a hidden staged folder (made empty, its lease written and removed), its removal, and the sweep of a dead claim's leftovers: staging is not a step (U4 plan U4e, #899 U4c-11); the finished course lands through the door in its door's own step"),
        "Models/ReferenceTreeCopier.swift": (5, "notAStep: fills only a staging folder a reference course is made in before its landing step (Keep a Copy for Reference, ReferenceCopier.copyContents; Import for Reference, ReferenceImporter), U4c-10 and U4c-11 (#899 U4d-11)"),
        "Models/ReferenceZipSource.swift": (6, "notAStep: a zip opened into a folder of the temporary folder (outside every working folder), its permissions made readable and the folder removed: unpacking is not a step (U4 plan U4e, #899 U4c-11); each course in it lands through Import for Reference's own step"),
        "Models/RestoreSettle.swift": (13, "notAStep: the settle of a whole-course restore that did not finish (#909: its claim, its way back and what it keeps), at a folder's reading and, since u7-5a, by the list's recovery per course before it judges a step holding a `replaceContents` or, since u7-5c, an arrival from Backups; every whole-course restore it settles is ONE step whose record names it (`journalStep`, u7-5b and u7-5c), but a restore over a folder with no settings, set aside in u7-5b"),
        "Models/RestoreSwap.swift": (23, "notAStep: the engine of whole-course restores that are ONE step each (#909's staged restore, its record, swap, way back and tidying, and what it keeps rather than removes): an Undo or Redo of a `replaceContents` since u7-5a, a Restore from Backup in place over the course since u7-5b and one that arrives with no course folder there since u7-5c (`UndoRestoreBackupStep`, its begin written before the record goes `swapping`, which names it); a restore over a folder that is there with no settings (left by a restore stopped part way) is no step and keeps the whole old copy in Backups, set aside in u7-5b"),
        "Models/ScheduledDeploy.swift": (32, "notAStep: setting and cancelling a deploy for later are steps through the door (UndoScheduledDeploys, #899 u7-9, ruling 23) and write nothing here; what is left are launchd jobs and the scripts the fired deploy runs (its wrapper, its notes, standing down, which takes away the deploy's note or a released version's own job file), and a cancel that is not a teacher's (a job whose moment has gone by, tidied), outside every course; the deploy when it runs is #1071's"),
        "Models/ScheduledDeployJob.swift": (12, "notAStep: the one launchd job behind every deploy set for later (#1062), all in the teacher's Library and outside every working folder: the job's own file, whose dates are worked out again from the waiting deploys each time one is set, cancelled, undone or redone (the door's step, UndoScheduledDeploys, records the deploy itself); the marks for a deploy started and a job macOS refused; the folders of its lock and logs, and a log opened to add to; and the name of a shell, put in the job's file only when this program cannot tell its own path, and not run here"),
        "Models/ScheduledPublishOutcome.swift": (9, "notAStep: a scheduled run's outcome record, a world record"),
        "Models/ScheduledPublishWatcher.swift": (1, "notAStep: a scheduled run's outcome record, a world record"),
        "Models/ScheduledRunFolderRefresh.swift": (4, "notAStep: a deploy set for later refreshing its folder's launchers (rulings 17 and 18), outside every course"),
        "Models/SectionProblems.swift": (2, "notAStep: folder-problem acknowledgements (plan 7: not steps)"),
        "Models/SectionPublishState.swift": (2, "notAStep: the site markers, written by a deploy (rulings 17 and 18) and read by undo.rule.deployed"),
        "Models/SetUp/AssistantSetUp.swift": (3, "notAStep: setting up an outside assistant, outside every course (held question M8, as AssistantSetUpCentre)"),
        "Models/SetUp/AssistantSetUpCentre.swift": (5, "notAStep: setting up an outside assistant, outside every course (it changes no course: not on the list; ruling 16's reason, asked again under ruling 17)"),
        "Models/SetUp/SetUpRecord.swift": (8, "notAStep: the record of the assistants Plantoir set up, outside every course (as AssistantSetUpCentre)"),
        "Models/SetUp/SetUpRunner.swift": (3, "notAStep: a set-up's own work folder, outside every course (as AssistantSetUpCentre)"),
        "Models/SharedMedia/SharedMediaFiles.swift": (3, "notAStep: the shared Media store of #785, written by a small backup and tidied by Plantoir itself, which is never an Undo step (ruling 1 of 2026-12-11); a step that needs a backup's pictures holds them with a storeHeld op, its hold written inside the step's begin (#899 U5d); the third is 785b-5b0's fchflags, which unlocks the store's own fresh copy"),
        "Models/SharedMedia/SharedMediaStore.swift": (29, "notAStep: the shared Media store of #785 and its sweep, outside every course's pages, under _backups; Plantoir's own tidying of pictures is never an Undo step (ruling 1 of 2026-12-11); Undo's seam keepForUndo and releaseForUndo is the storeHeld op's hold, written inside a step's begin (JournaledWrite.beginOps) and released by the prune with the step's content (UndoPruning.releaseUnneededHolds, #899 U5d)"),
        "Models/RollOverCustomDomain.swift": (1, "notAStep: after Delete Website (#957), the old website's custom domain put back in the course's settings with its record, part of a deletion Undo can't bring back; the Roll Over's step, on the Redo side, finds it as it left it"),
        "Models/SpecialFolderRenamer.swift": (4, "notAStep: the interrupted-rename record an older version left, outside every course (courses/.internal/renames): cleared once the rename it names is whole or the record is stale; this version writes none (#899 u7-19, M0), and `recordRenameStarting` writes one only as an older version left it, for the tests"),
        "Models/SuccessCriteriaHeadingsList.swift": (2, "notAStep: writes no file: the two calls counted are its own remove(_:from:), which takes headings out of the list in memory; SettingsAutosave writes the change as one Undo step (#595)"),
        "Models/ToolchainCopyMarker.swift": (3, "notAStep: the toolchain mirror"),
        "Models/ToolchainFingerprints.swift": (7, "notAStep: the toolchain mirror's index"),
        "Models/Undo/JournaledStep.swift": (2, "door: an action's step (U3), written through JournaledWrite, and the front page's rule (UndoKeptFiles); a step that cannot be named is refused before anything changes (one mode since M0); and notAStep: the list of its own an outside assistant's change is made through, in the temporary folder, taken away once made (#899 M7)"),
        "Models/Undo/OutsideUndoLists.swift": (3, "door: the list of one change made outside Undo (#1070, piece K), outside every working folder: its folder and .lock made once, and the whole of it removed once that change has ended"),
        "Models/Undo/UndoCheck.swift": (14, "door: the staged swaps of an undo, a redo and recovery, and U2's rename that never replaces, a folder renamed aside and one made beside its place, a folder taken out deleted only after its rename to -gone, and a folder left out of a moved folder's judgement removed after the move when it holds nothing but the Finder's .DS_Store, a regular file (U4b2-10); since U4d-0a every folder made above a place and every rename onto a place is UndoPlacePath's, on the place's String; and the empty folders a refused swap made inside a new folder, removed before that folder is compared and taken back (#1049)"),
        "Models/Undo/UndoLockedFile.swift": (1, "door: the lock flag of one file Plantoir keeps for itself, cleared when it stopped an Undo or a Redo and set again when that is put back (ruling 220.5)"),
        "Models/Undo/UndoFolderDeploy.swift": (25, "door: a folder destination's files exchanged with the step's held place, and the folders its deploy added removed when empty (#1071 D4b), only inside the staged swap of an undo, a redo or its reversal, under the list's lock; review of D4b MEDIUM 1 and LOWs 1 and 2: each file copied beside its new place and renamed in, a cut-off exchange's spare copies removed or finished, a lone .DS_Store removed before an empty folder, and on Redo the folders of files the deploy removed; #1111: a refused exchange puts the destination's own file back from its spare copy (copied beside it, renamed in, the spare copy then removed), inside the same exchange, and the real mover's removal"),
        "Models/Undo/UndoScheduledDeployRun.swift": (2, "notAStep: the held folders a deploy set for later named for its folder legs that no recorded op names, removed from the held place, and the build's report file in the builds folder outside every course (#1071 D6b), as the app deploy's runner does"),
        "Models/Undo/UndoNewWebsiteAfterRollOver.swift": (1, "notAStep: after Delete Website (#899 u7-28, Round 22 number 1) last year's website record is renamed back over the deleted website's record, part of a deletion Undo can't bring back; the Roll Over's step, on the Redo side, finds it as it left it"),
        "Models/Undo/UndoWebsiteHost.swift": (5, "notAStep: the one page an Undo of a section's first deploy uploads (#1071 D4d), made in the builds folder outside every working folder and removed once uploaded; nothing in a course changes"),
        "Models/Undo/UndoJournal.swift": (32, "door: the list itself, outside every working folder, and the blob a taken-in folder's file is copied into, in the list's own content store (#899 U4c-1); five more for U4c-5b, all on that blob: the clone (copyfile), lifting its locked flag (fchflags), its mode (fchmod), its extended attributes (fremovexattr), and removing a clone that could not be finished (removeItem); one more for U4d-0a, the exclusive create of writeDurably(_:toPath:), a file made with a name's exact bytes"),
        "Models/Undo/UndoKeptPlaceSweep.swift": (1, "door: the list's prune (Round 39 number 5, #1071): at the first prune of each working folder in a process, after its recovery in the same hold, a deploy- folder directly in the held place that no step the list knows names in a keptIn and whose process is known not to be running (by its id alone) is removed for good, silently: the leftover of a deploy stopped by Quit Anyway; never a file, a link, anything in a subfolder or outside the held place"),
        "Models/Undo/UndoLaunchRecovery.swift": (1, "door: a working folder's Undo list removed whole at launch, outside every working folder, once it keeps no step and was last written more than sixty days ago (#899 M1, UndoListsLongUnused)"),
        "Models/Undo/UndoLock.swift": (1, "door: the list's own lock file"),
        "Models/Undo/UndoOpKinds.swift": (2, "door: a folder a redo of createTree (or an undo of removeTree) makes under its staged name, from the list's content, its folders and files by mkdir and an exclusive create on Strings since U4d-0a"),
        "Models/Undo/UndoPlacePath.swift": (4, "door: the one place Undo makes a new folder (mkdir) or renames onto a place (renamex_np, rename), on a String path that keeps a name's bytes (#899 U4d-0a); since #1124 the one rename that never replaces, for the list and the shared Media store too, with its plain rename after a look on a drive that has none (exFAT)"),
        "Models/Undo/UndoScheduledDeploys.swift": (12, "door: a deploy set for later as an external op (U3b), its waiting note and script, and a released version's own job file of the same name taken away when the note replaces it (#1062), outside every working folder"),
        "Models/Undo/UndoRecovery.swift": (2, "door: pruning the list's own content and segments"),
        "Models/Undo/UndoReplaceContents.swift": (1, "door: the staging folder an Undo or Redo of a section's `replaceContents` unzips its side into (#899 u7-6b-1), in courses/.internal/restoring beside the courses, the staging a menu restore of a section uses"),
        "Models/Undo/UndoRestoreSectionStep.swift": (6, "door: Restore Section N's step (#899 u7-6b-2) deletes the zip of what the safety archive leaves out inside the section, in the held place, while no step names it (the step not made, or closed `failed`), as `UndoRestoreBackupStep` does for a whole course; the assistant window's (#899 M6) builds its after side in the restore's own staging folder (courses/.internal/restoring, removed with it: staging is not a step) and deletes its two held zips the same way while no step names them, as it does the menu's one zip of what comes back when a page took the course's form (#1070)"),
        "Models/Undo/UndoRestoreBackupStep.swift": (4, "door: Restore from Backup's step (#899 u7-5b) deletes the zip of what the safety archive leaves out, in the held place, while no step names it (the step not made, or closed `failed`), as `CourseArchiver.letGoOfLeftOut` does for a removal; and an arrival's shelf record (u7-5c): written by the step right after its begin, in the shelf's lock, filed as every arrival with no group is, and put back before the step is closed `failed` when the restore did not go ahead; and the zip, in the held place, of a course that lands with a new materials folder recorded (#1257), deleted while no step names it in the same way"),
        "Models/Undo/UndoArchiveMove.swift": (3, "door: the `move` op of a Restore in Archived over what is there (#1162), which `UndoRestoreSectionStep` and `UndoRestoreBackupStep` record in their one step before it is made: the held place made, the archive renamed into it once the step has begun and before anything in the course moves, and renamed back when the restore did not happen; an Undo and a Redo take the op back and make it again as any other move"),
        "Models/Undo/UndoHeldByZip.swift": (14, "door: since u7-11 (C-L1 of the review of u7-8 to u7-10) a small file beside each unzip folder names the process unzipping into it, written before the unzip and removed with the folder, and recovery removes an unzip folder only when no live process owns it; a folder held by a zip (#899 u7-2) is unzipped by ditto beside its place under the step's staged name and taken in by the swap's one rename; the unzip folder is removed after the swap and by recovery, and a zip in the held place is deleted only by the list's prune once its step leaves the list; since u7-3 (Round 14) what the zip leaves out is unzipped over it from its held zip and Plantoir's figure add-ons are made in the same unzip folder from the app's carried copy (`putBackAddOns`), before the check against the listing, never at the place; since #1071 D3a the folder a deploy's folder leg kept what it replaced in, in the held place, is removed by the same prune when its step leaves the list; and since Mac B (Round 37 number 11) the list's prune of a step never wholly made renames a removal's archive from the held place back into Archived, that very zip only (`putBack`); and since #1162 the same prune lets go of the archive a restore from Archived moved into the held place (`releaseAnArchive`): that very archive only, renamed back into Archived when its step was never wholly made, deleted for good when a step wholly made leaves the list"),
        "Models/Undo/UndoTrashOp.swift": (3, "door: the one trash call (#899 U5a, `UndoSystemTrash`), made inside the list's lock and recorded as one `trash` op once it says where the file went; and `UndoFolderTrash`'s folder and move (#899 U5b), the Trash of a redirected process (the unit suite, a UI test's `--state-dir`), never the real one"),
        "Models/Undo/UndoRealTrashProof.swift": (1, "notAStep: a debug build's proof, only with --prove-the-real-trash, writing its report into a file the proof names (#899 U5b step 0)"),
        "Models/Undo/UndoUITestSeam.swift":(1, "notAStep: a debug build's test seam, only with --state-dir, which edits a page in place as another program racing a swap would (#899 U3c, the real-window test of Russell's ruling of 2026-11-20, night)"),
        "Models/RealWriteRecorder.swift": (4, "notAStep: a debug build's record of what a redirected copy writes itself, only with --state-dir and its own flag, in a file the test names; and the empty start and end markers in the state folder (#985)"),
        "Models/UnitWordRenamer.swift": (3, "notAStep: the unit-word rename record an older version left, outside every course (courses/.internal/renames): cleared once a rename of the word is whole or the record is stale; this version writes none (#899 u7-19, M0), and `recordRenameStarting` writes one only as an older version left it, for the tests"),
        "Models/WebsiteCheck/WebsiteCheckRecord.swift": (1, "notAStep: what the last website check found (#1233), .website-check.json beside the build's .problems.json in the builds folder, never a page or a setting of the teacher's"),
        "Models/WebsiteCheck/WebsiteCheckRun.swift": (1, "notAStep: a finished website check hands its record to WebsiteCheckRecord (#1233), as that entry says"),
        "Models/WebsiteCheck/WebsiteChecks.swift": (1, "notAStep: notes a section's last deploy the first time Plantoir looks at it, through WebsiteCheckRecord (#1233), as that entry says"),
        "Models/WholeCourseRestore.swift": (1, "notAStep: `unzip -Zt` reads a zip's directory and writes nothing; the restore it starts is RestoreSwap's, ONE step in place over the course since u7-5b and for an arrival from Backups since u7-5c"),
        "Models/WorkLeaseFiles.swift": (3, "notAStep: work leases"),
        "Models/WorkLeaseRegistry.swift": (3, "notAStep: work leases"),
        "Models/WorkspaceModel.swift": (26, "notAStep: Delete Backup and Delete Archive go through the door (UndoTrashOp.swift, JournaledWrite.perform(trashingEach:)) since U5b and U5c; the removeItem left in deleteBackupForGood and in deleteArchivesForGood (one archive, or a group's, #1002) is not a step by round 6 Q2 (a drive with no Trash: the teacher is asked, and told why Undo cannot bring it back, and the item is deleted for good, no step). Restore, remove and archive are U5's, written by CourseRestorer and CourseArchiver under their own entries. Add Section is a step since U4d-2 and New Course since U4c-7, with no write left here (#899 U4d-11). The rest is not a step: the toolchain mirror into .toolchain (syncFile, copyModificationDate, removeStrayFile) and the launchers copied into the working folder's root (refreshLaunchersReporting, setUpFolderOnDisk), outside every course; the launcher names in quotes elsewhere (refreshLaunchersIfNeeded, shouldMirrorToolchain, noteProgress, reloadCourses) only name them; renameFromTheField's rename( is Rename Course, a step since U4d-6, and tryTheRenameAgain's rename( is that same Rename Course, tried again (#1031)"),
        "Scripting/MultiDestinationDeployRunner.swift": (2, "notAStep: the deploy itself is ONE step through the door when its legs finish (#1071 D3a), and the deploy's build reports its preflight and the changes land in the deploy's step (#1071 D3b: preview.sh with --for-deploy and --report-preflight-changes, the report read and checked as a preview's is, PreviewSettingsStep, and held until the legs finish; an outside assistant's deploy is no step and its build writes as before, Round 27); what is left is the removal of a folder a leg kept what it replaced in that no recorded step names, in the held place, the review of D3a's LOW 2"),
        "Scripting/NewCourseCreator.swift": (4, "notAStep: New Course, Install Example Course and a reference course made in the wizard write only into the hidden staged folder they claimed, its course_config.json and the setup.sh run into it, which is not a step (staging is not a step, U4 plan U4e); the finished course lands through the door as one createTree since #899 U4c-7 (land), and a reference course with its shelf arrival as one step since U4c-9 (ReferenceCreation.finish, ReferenceShelfStore.landAsOneStep)"),
        "Scripting/PlanShareRunner.swift": (2, "notAStep: sharing unit plans through deploy.sh, and putting a stopped, cancelled or never proved share back through it (#992): the website and Plantoir's own record of the share (ruling 18)"),
        "Scripting/PreviewStopper.swift": (4, "notAStep: stops a preview through preview.sh, which writes no course file when it stops"),
        "Scripting/ProblemReport.swift": (7, "notAStep: problem reports and their records, outside every course"),
        "Scripting/ProblemReportBuilder.swift": (8, "notAStep: a problem report's working folder, outside every course"),
        "Scripting/ScriptRunner.swift": (3, "notAStep: runs the launchers through /bin/bash: setup.sh into New Course's staged folder, as NewCourseCreator's entry says; preview.sh started by the app passes --report-preflight-changes with a report file, so its preflight writes nothing in a course, the folders, class dates and an old front page's title quotes the file reports landing as one step through PreviewSettingsStep (#899 U4d-5, U4d-5b2, U4d-P2); a run's report file the line never came to read is removed when the run ends, in the builds folder, outside every working folder (U4d-P2); the links checklist it writes is U4d-5b3's; a deploy's build is MultiDestinationDeployRunner's; deploy.sh is not counted, rulings 17 and 18"),
        "Views/Helpers/FolderActions.swift": (5, "notAStep: Obsidian's own files, never the teacher's change: its window layout (workspace.json), its vault registry outside every course (obsidian.json, read and written back), and the `.obsidian` defaults seeded before Obsidian first opens a course (Russell 2026-12-11: Obsidian saving its own window layout leaves Undo New Course available) (#899 u7-3)"),
        "Views/Section/SectionDetailView.swift": (1, "notAStep: starts preview.sh with --report-preflight-changes and a new report file, as AssistSiteWork (#899 U4d-5, U4d-P2)"),
        "Views/SidebarView.swift": (4, "notAStep: four lines of a view builder named `removeItem(` (the Remove Course and Remove Section menu items), which counts as a writing call by its name and writes nothing; the removals are ScheduledDeployCleanup's, one step each since #899 u7-3"),
    ]

    // MARK: - Tests

    func testEveryWriterIsTheDoorOrNamedWithAReason() throws {
        let productFolder: URL = ActivityTrailWiringTests.productSourceFolderURL()
        var found: [String: Int] = [:]
        var scanned: Int = 0
        for folderName in UndoWriterScanTests.scannedFolders {
            let folder: URL = productFolder.appendingPathComponent(folderName, isDirectory: true)
            for fileURL in ActivityTrailWiringTests.swiftFiles(under: folder) {
                scanned += 1
                let relativePath: String = RealHomeTripwireTests.path(of: fileURL, under: productFolder)
                let count: Int = try UndoWriterScanTests.writingCallCount(in: fileURL)
                if count > 0 {
                    found[relativePath] = count
                }
            }
        }
        XCTAssertGreaterThan(scanned, 100, "The scan read no product source, so it checked nothing.")

        var unexpected: [String] = []
        for (path, count) in found {
            guard let entry = UndoWriterScanTests.allowed[path] else {
                unexpected.append("\(path) writes files (\(count) calls) and is not on the list")
                continue
            }
            if entry.calls != count {
                unexpected.append("\(path) has \(count) writing calls; the list allows \(entry.calls)")
            }
        }
        for (path, _) in UndoWriterScanTests.allowed where found[path] == nil {
            unexpected.append("\(path) is on the list and writes nothing any more: remove the stale entry")
        }
        unexpected.sort()
        XCTAssertEqual(
            unexpected, [],
            "A write into a working folder must go through JournaledWrite once Undo is on. Route it through the door, or add the file here with its count and the reason it is not a step (or the piece of #899 that will wire it)."
        )
    }

    /// What the second core review found passed the scan. MUST FAIL on the
    /// scan before the director's ruling 7 (56b2b23a9), which read one line
    /// at a time and knew neither tools run as a process,
    /// `setResourceValues` nor `recycle`: it counts 1 of these 7.
    func testTheScanCountsSplitCallsToolsAndTheTrash() {
        let samples: [(source: String, calls: Int)] = [
            (source: "try data.write(\n    to: url, options: .atomic)", calls: 1),
            (source: "let handle = try FileHandle(\n    forWritingTo: url)", calls: 1),
            (source: "process.executableURL = URL(fileURLWithPath: \"/usr/bin/ditto\")", calls: 1),
            (source: "lines.append(\"/bin/rm -f \\(quoted)\")", calls: 1),
            (source: "try url.setResourceValues(values)", calls: 1),
            (source: "NSWorkspace.shared.recycle([url]) { _, _ in }", calls: 1),
            (source: "try FileManager.default.removeItem(at: url)", calls: 1),
            (source: "// try data.write(\n// to: url)", calls: 0),
            (source: "let listing = run(\"/usr/bin/zipinfo\", [path])", calls: 0),
        ]
        for sample in samples {
            var count: Int = 0
            for code in UndoWriterScanTests.codeLines(of: sample.source) {
                count += UndoWriterScanTests.writingCallCount(inCode: code)
            }
            XCTAssertEqual(count, sample.calls, sample.source)
        }
    }

    /// What the third core review found passed the scan, and a removal
    /// counted twice. MUST FAIL on the scan at a6796be95, which knew no
    /// shell or launcher run as a process and none of these C calls, and
    /// counted `removeItem(` twice because it holds `moveItem(`: it counts
    /// 2 where these samples hold 9 (the director's ruling 9 on U1's third
    /// round).
    func testTheScanCountsShellsLaunchersAndTheCCalls() {
        let samples: [(source: String, calls: Int)] = [
            (source: "newProcess.executableURL = URL(fileURLWithPath: \"/bin/bash\")", calls: 1),
            (source: "runner.run(scriptNamed: \"setup.sh\", arguments: [], workingDirectory: url)", calls: 1),
            (source: "_ = utimes(url.path, nil)", calls: 1),
            (source: "rmdir(path)", calls: 1),
            (source: "let descriptor = mkstemp(&template)", calls: 1),
            (source: "try remove(url)", calls: 1),
            (source: "setxattr(path, name, value, size, 0, 0)", calls: 1),
            (source: "NSWorkspace.shared.duplicate([url]) { _, _ in }", calls: 1),
            (source: "try FileManager.default.removeItem(at: url)", calls: 1),
            (source: "items.remove(at: 0)", calls: 0),
            (source: "let tool = \"/usr/bin/shasum\"", calls: 0),
        ]
        var total: Int = 0
        for sample in samples {
            var count: Int = 0
            for code in UndoWriterScanTests.codeLines(of: sample.source) {
                count += UndoWriterScanTests.writingCallCount(inCode: code)
            }
            XCTAssertEqual(count, sample.calls, sample.source)
            total += count
        }
        XCTAssertEqual(total, 9)
    }

    /// The `rmdir` that removes a folder a bring-in made once it is empty
    /// (`DeployCommand.removeIfEmpty`, inside a closure that returns it) is
    /// counted, as every bare C call that writes is (`bareWritingCalls`;
    /// the review of U3b's fixes, LOW 8, checked).
    func testTheScanCountsTheRmdirThatRemovesAnEmptyFolder() {
        let source: String = "        _ = folder.withUnsafeFileSystemRepresentation { path in\n            return rmdir(path)\n        }"
        var count: Int = 0
        for code in UndoWriterScanTests.codeLines(of: source) {
            count += UndoWriterScanTests.writingCallCount(inCode: code)
        }
        XCTAssertEqual(count, 1)
    }

    func testEveryReasonIsOneOfTheThreeKinds() {
        for (path, entry) in UndoWriterScanTests.allowed {
            let kind: String = String(entry.reason.prefix(while: { character in character != ":" }))
            XCTAssertTrue(["door", "notAStep", "waitsFor"].contains(kind), "\(path): \(entry.reason)")
            if kind == "door" {
                XCTAssertTrue(path.hasPrefix("Models/Undo/"), "\(path) calls itself the door")
            }
        }
    }

    /// U4 is finished (#899 U4d-11): no entry may still say it waits for U4
    /// or one of its parts (U4b2, U4c, U4d). Each writer U4 finished is named
    /// as the step it is part of, as `notAStep` with its reason, or as "For
    /// #1071" (a deploy's writes).
    func testNoWriterStillWaitsForU4() {
        var stillWaiting: [String] = []
        for (path, entry) in UndoWriterScanTests.allowed {
            if entry.reason.contains("waitsFor: U4") {
                stillWaiting.append(path)
            }
        }
        stillWaiting.sort()
        XCTAssertEqual(stillWaiting, [], "These entries still say they wait for U4, which is finished.")
    }

    /// One mode (M0, Round 25 number 2): nothing in the Undo code names a
    /// record-only mode, a switch or a mode at all. MUST FAIL with the
    /// shadow case put back.
    func testNoRecordOnlyModeIsLeftInTheUndoCode() throws {
        let undoFolder: URL = ActivityTrailWiringTests.productSourceFolderURL().appendingPathComponent("Models/Undo", isDirectory: true)
        let names: [String] = try FileManager.default.contentsOfDirectory(atPath: undoFolder.path)
        let forbidden: [String] = ["case shadow", "UndoMode", "undoJournalIsLive", "modeOverride", "inShadow", "UndoShadow"]
        var found: [String] = []
        for name in names.sorted() where name.hasSuffix(".swift") {
            let text: String = try String(contentsOf: undoFolder.appendingPathComponent(name), encoding: .utf8)
            for word in forbidden where text.contains(word) {
                found.append(name + ": " + word)
            }
        }
        XCTAssertEqual(found, [], "The record-only mode is back.")
    }

    /// Before a release, no writer waits for a later piece of #899: a
    /// teacher's change that is not yet a step would let a later Undo pass
    /// over it (one mode since M0, Round 25 number 2). Skipped in the suite
    /// while v2.0.0 is built; the release checklist runs it by name
    /// (RELEASING.md, step 1b).
    func testNoWriterWaitsBeforeARelease() throws {
        if ProcessInfo.processInfo.environment["PLANTOIR_RELEASE_CHECK"] != "1" {
            throw XCTSkip("A release check: run by name with TEST_RUNNER_PLANTOIR_RELEASE_CHECK=1 (RELEASING.md, step 1b). Writers still wait for later pieces of v2.0.0 while it is built.")
        }
        var waiting: [String] = []
        for (path, entry) in UndoWriterScanTests.allowed where entry.reason.hasPrefix("waitsFor") {
            waiting.append(path)
        }
        waiting.sort()
        XCTAssertEqual(waiting, [], "These writers are not steps yet; no release may ship them.")
    }

    // MARK: - Functions

    static func writingCallCount(in fileURL: URL) throws -> Int {
        let contents: String = try String(contentsOf: fileURL, encoding: .utf8)
        var count: Int = 0
        for code in UndoWriterScanTests.codeLines(of: contents) {
            count += UndoWriterScanTests.writingCallCount(inCode: code)
        }
        return count
    }

    /// The code part of every line, a line that ends in `(` read together
    /// with the next, so `.write(` on one line and `to:` on the next is the
    /// one call it is (the core review's second I3).
    static func codeLines(of contents: String) -> [String] {
        var result: [String] = []
        var pending: String? = nil
        for rawLine in contents.components(separatedBy: "\n") {
            var code: String = RealHomeTripwireTests.codePart(of: rawLine)
            if let opened = pending {
                code = opened + code.trimmingCharacters(in: .whitespaces)
                pending = nil
            }
            let trimmedEnd: String = UndoWriterScanTests.trimmingTrailingSpace(code)
            if trimmedEnd.hasSuffix("(") {
                pending = trimmedEnd
                continue
            }
            result.append(code)
        }
        if let opened = pending {
            result.append(opened)
        }
        return result
    }

    static func trimmingTrailingSpace(_ text: String) -> String {
        var characters: [Character] = Array(text)
        while let last = characters.last, last == " " || last == "\t" {
            characters.removeLast()
        }
        return String(characters)
    }

    /// How many writing calls one line of source holds.
    static func writingCallCount(inLine rawLine: String) -> Int {
        return writingCallCount(inCode: RealHomeTripwireTests.codePart(of: rawLine))
    }

    /// Whether a line names a tool that writes by its path.
    static func runsAWritingTool(_ code: String) -> Bool {
        for tool in writingTools {
            for folder in toolFolders {
                if code.contains(folder + tool + "\"") || code.contains(folder + tool + " ") {
                    return true
                }
            }
        }
        return false
    }

    /// How many writing calls one line's code holds.
    static func writingCallCount(inCode code: String) -> Int {
        if code.isEmpty {
            return 0
        }
        var count: Int = 0
        for call in writingCalls where code.contains(call) {
            count += 1
        }
        for name in bareWritingCalls where UndoWriterScanTests.containsBareCall(name, in: code) {
            count += 1
        }
        if UndoWriterScanTests.containsBareCall("open", in: code) {
            for flag in openForWritingFlags where code.contains(flag) {
                count += 1
                break
            }
        }
        if UndoWriterScanTests.runsAWritingTool(code) {
            count += 1
        }
        for launcher in launchers where code.contains("\"" + launcher + "\"") {
            count += 1
        }
        return count
    }

    /// True when `name(` appears as a call of its own: the character before
    /// it is not a letter, digit, `_` or `.`, and it does not follow `func `
    /// or `case `.
    static func containsBareCall(_ name: String, in code: String) -> Bool {
        let target: String = name + "("
        var searchStart: String.Index = code.startIndex
        while let found = code.range(of: target, range: searchStart..<code.endIndex) {
            let before: String = String(code[code.startIndex..<found.lowerBound])
            var isACall: Bool = true
            if let previous = before.last {
                if previous.isLetter || previous.isNumber || previous == "_" || previous == "." {
                    isACall = false
                }
            }
            if before.hasSuffix("func ") || before.hasSuffix("case ") {
                isACall = false
            }
            if isACall {
                return true
            }
            searchStart = code.index(after: found.lowerBound)
        }
        return false
    }
}
