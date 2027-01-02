using System.Text;
using System.Text.RegularExpressions;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #899 W4, the writer scan (the mac's <c>UndoWriterScanTests</c>;
/// <c>undo.rule.clearing</c>: "The writer scan lists every file that writes,
/// with which of these it is"). Every write of a teacher's work goes through
/// ONE door, <see cref="UndoDoor"/>, before the switch goes on. This reads ALL
/// the product source (<c>Plantoir</c>, <c>Plantoir.Core</c>,
/// <c>Plantoir.Mcp</c>, <c>PtyDriver</c>) and fails on any file holding a
/// writing call that is not on the list below with exactly that many calls: a
/// new writer, or a new call beside an allowed one, is red until somebody
/// decides whether it is a step. An entry nothing matches any more is red as
/// stale.
///
/// <para>Three kinds of reason, as on the mac: <c>door</c> (the list itself,
/// <c>Plantoir.Core/Undo</c>); <c>notAStep</c> (a write that is not a
/// teacher's change: the trail, leases, the toolchain mirror, models,
/// problem reports, the app's own state, a deploy, which rulings 17 and 18
/// keep off the list); <c>waitsFor</c> (a teacher's change not yet through
/// the door, and the Windows piece that wires it: W7 mirrors U3, the daily
/// page actions; W8 mirrors U4, settings, renames, New Course and reference
/// courses; W9 mirrors U5, backups, archives and the Recycle Bin; W11a
/// mirrors U7, today's undo itself). <b>The switch cannot go on while any
/// <c>waitsFor</c> remains</b>: <see cref="TheSwitchStaysOffWhileWritersWait"/>.</para>
///
/// <para>What counts as a writing call: <c>File.</c>'s writes, appends,
/// moves, copies, deletes, replaces, creates and attribute or time changes;
/// <c>Directory.</c>'s create, delete and move; a <c>FileInfo</c> or
/// <c>DirectoryInfo</c> <c>.Delete()</c> or <c>.MoveTo(</c>; an ACL set;
/// a <c>StreamWriter</c> made on a path; a zip extracted or made; the Win32
/// calls that write (<c>MoveFileEx</c>, <c>CreateHardLink</c>,
/// <c>SetFileInformationByHandle</c> and the like; never their
/// <c>extern</c> declaration); the Recycle Bin; a zip made or updated
/// (<c>ZipFile.Open</c> or <c>new ZipArchive</c> with
/// <c>ZipArchiveMode.Create</c> or <c>Update</c>); a launcher named in quotes
/// (<c>setup.ps1</c>, <c>preview.ps1</c>, <c>deploy.ps1</c>) or run by its
/// constant (<c>Workspace.MarkerLauncher</c>, <c>DeployCommand.ScriptName</c>
/// handed to a call whose name holds <c>Run</c> or <c>Start</c>), since a
/// launcher writes course files itself; a tool that writes named in quotes,
/// alone or at the start of a command line (<c>powershell</c>, <c>cmd</c>,
/// <c>robocopy</c>, <c>schtasks</c> and the others; W4's review, LOW 3); and, at most once a line, a stream opened to write
/// (<c>FileMode.Create</c>, <c>CreateNew</c>, <c>Append</c>,
/// <c>OpenOrCreate</c>, <c>Truncate</c>, <c>FileAccess.Write</c> or
/// <c>ReadWrite</c>, a handle with write or delete access). Comments are not
/// code and are not read; strings are, since a launcher's or a tool's name is
/// one. The count is per FILE, as the mac's is: the list says WHO writes, and
/// a new writer is what it catches. A file that writes only by calling
/// another file's writer (<c>AgentGuidance.WriteAtomically</c>) is not
/// itself listed; its writer is.</para>
/// </summary>
public sealed class UndoWriterScanTests
{
    private static readonly Regex WritingCall = new(
        @"\bFile\.(?:WriteAll\w*|AppendAll\w*|Move|Copy|Delete|Replace|Create\w*|AppendText|OpenWrite|Set\w+|Encrypt|Decrypt)\s*\("
        + @"|\bDirectory\.(?:CreateDirectory|Delete|Move|CreateSymbolicLink|CreateTempSubdirectory|Set\w+)\s*\("
        + @"|\bnew\s+StreamWriter\s*\("
        + @"|\bZipFile\.(?:ExtractToDirectory|CreateFromDirectory)\w*\s*\("
        + @"|\.ExtractToFile\s*\("
        + @"|\.MoveTo\s*\("
        + @"|\.Delete\s*\(\s*(?:true|false|recursive:\s*\w+)?\s*\)"
        + @"|\.SetAccessControl\s*\("
        + @"|(?<![\w.])(?:MoveFileExW?|MoveFileW?|CreateHardLinkW?|DeleteFileW?|SetFileInformationByHandle|SetFileAttributesW?|RemoveDirectoryW?|CreateDirectoryW?|ReplaceFileW?|CopyFileW?|CopyFile2|SetEndOfFile|SHFileOperationW?|CreateSymbolicLinkW?)\s*\("
        + @"|\bFileSystem\.(?:DeleteFile|DeleteDirectory|MoveFile|MoveDirectory|CopyFile|CopyDirectory)\s*\("
        + @"|\bZipFile\.Open\s*\([^;]*ZipArchiveMode\.(?:Create|Update)\b"
        + @"|\bnew\s+ZipArchive\s*\([^;]*ZipArchiveMode\.(?:Create|Update)\b"
        + @"|""(?:setup|preview|deploy)\.ps1"""
        + @"|\b\w*(?:Run|Start)\w*\s*\([^;]*\b(?:Workspace\.MarkerLauncher|DeployCommand\.ScriptName)\b"
        + @"|""(?:powershell|pwsh|cmd|robocopy|xcopy|tar|attrib|icacls|schtasks)(?:\.exe(?:""|\s)|""|\s+[-/])",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex OpenedToWrite = new(
        @"\bFileMode\.(?:Create|CreateNew|Append|OpenOrCreate|Truncate)\b|\bFileAccess\.(?:Write|ReadWrite)\b|\bGeneric(?:Write|All)\b|\bCreateFileW?\s*\([^;]*\bDelete\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex Extern = new(@"\bextern\b", RegexOptions.Compiled);

    private const string W7 = "waitsFor: W7";
    private const string W8 = "waitsFor: W8";

    /// <summary>Every file allowed to write, under <c>windows-app/</c>, with how many writing calls it holds and why.</summary>
    internal static readonly Dictionary<string, (int Calls, string Reason)> Allowed = new(StringComparer.Ordinal)
    {
        ["Plantoir.Core/Assist/AppUpdater.cs"] = (1, "notAStep: the downloaded installer, removed after an update"),
        ["Plantoir.Core/Assist/AppUpdates.cs"] = (5, "notAStep: the installer's log and its markers in the app's state folder"),
        ["Plantoir.Core/Assist/AssistModelStore.cs"] = (1, "notAStep: the assistant's model removed (class D, plan 7)"),
        ["Plantoir.Core/Assist/AssistWorkspace.cs"] = (6, W7 + " (and, in a Debug build only, a UI test's other program: SeamsThatStopPartWay saves a file of the test's into a page as Obsidian would, from outside Plantoir, so it is never a step (#1068, 224-D); the bring-in before a rollover's step, #949 S7b3a, and its put-back after a step then refused, #949 S7b3b: the unreadable record renamed back onto its place, the mac's planSiteRelease 449: the Netlify record a deploy reads moved into .netlify_sites and a legacy record removed from its home, outside the step so the step can name what it moves; Save, whose one caller is ApplyIndexChange, reached only from RederiveTheFrontPage, the door's sectionFrontPage maintainer (UndoSectionFrontPage): the recompute after a step that names one, which the door makes as its own op, and, for a front page that could not be written then (#1175), tried again by itself after that step, which names it already; it waits for no W7b2 piece. The rollover's website records are moveApart ops of its one rollOver step, planned by PlanSiteRelease, door (#949 S7b2a). Publish, hide, Add Classes, curriculum mentions, Bring Pages into Date, Re-date, Make Room for Classes, Duplicate Class and the menu's Duplicate as Next Class go through the door: W7a, W7b1, W7b2-1, W7b2-2, W7b2-3; its deploy loop is door, ONE deploySection step through UndoDeployRecord.RecordTheDeploysStep, #1071 D2a)"),
        ["Plantoir.Core/Assist/NetlifyRecords.cs"] = (6, "notAStep: the bring-in before a rollover's step (#949 S7b3a, the mac's LegacyNetlifyRecord.placeWhole): a record placed whole in .netlify_sites, a half-written copy or an emptied folder it made removed; the step then moves the record apart"),
        ["Plantoir.Core/Assist/ClaudeCodeLauncher.cs"] = (2, "notAStep: an outside assistant's launch files, outside every course"),
        ["Plantoir.Core/Assist/CopilotLauncher.cs"] = (2, "notAStep: an outside assistant's launch files, outside every course"),
        ["Plantoir.Core/Assist/LocalModel.cs"] = (7, "notAStep: the assistant's model download (class D, plan 7)"),
        ["Plantoir.Core/Assist/MachineWork.cs"] = (1, "notAStep: stale assistant-server records in the app's state folder"),
        ["Plantoir.Core/Assist/OutsideDoor.cs"] = (1, "notAStep: names cmd.exe to open an outside assistant's terminal; that assistant's changes are plantoir-mcp.exe's, counted there"),
        ["Plantoir.Core/Assist/ScheduledDeployCompletion.cs"] = (1, "notAStep: a deploy set for later's finished record, a world record (rulings 17 and 18)"),
        ["Plantoir.Core/Assist/ScheduledHealthFindings.cs"] = (1, "notAStep: a deploy set for later's health record, a world record"),
        ["Plantoir.Core/Assist/ScheduledPublishOutcome.cs"] = (17, "notAStep: a scheduled run's outcome record, a world record (the mac's ScheduledPublishOutcome)"),
        ["Plantoir.Core/Assist/ScheduledPublishWatcher.cs"] = (1, "notAStep: a scheduled run's outcome record's folder, a world record"),
        ["Plantoir.Core/Assist/ScheduledRun.cs"] = (2, "notAStep: a deploy set for later, run by Task Scheduler with no window: its own writes are the job's and the outcome's world records (rulings 17 and 18); the run's deploy goes through the door as one deploySection step (#1071 D6a2, ScheduledRunLegs through UndoDeployRecord.RecordTheDeploysStep)"),
        ["Plantoir.Core/Assist/ScheduledRunLegs.cs"] = (2, "notAStep: removes the run's own hand-over file and the build's report file beside the wrapper, never in the course (#1071 D6a2, D6b); the deploy itself is recorded through the door by UndoDeployRecord.RecordTheDeploysStep, and the stamp written directly only when the door made no step, as the app's deploy does"),
        ["Plantoir.Core/Assist/TaskScheduling.Step.cs"] = (1, "notAStep: names deploy.ps1 only to see it is there before a deploy for later is set; the set and the cancel are one step through the door (#949 S6)"),
        ["Plantoir.Core/Assist/TaskScheduling.cs"] = (25, "notAStep: a run's own mark that it has begun, beside its job, and a job taken from a task Windows would not remove (#1179); its writes are the door's own external place's (ruling 23, a deploy for later set or cancelled is one section step since #949 S6 (TaskScheduling.Step.cs: ScheduleDeployAsAStep, CancelScheduledDeployAsAStep, their one op external scheduledDeploy:<task name>, written by UndoScheduledDeployPlaces through RegisterExactly, WriteJobExactly, ForgetTheKeptJob and RemoveByName, Win-25), not a step of their own. Cancel is internal: notAStep for the tidy after a run (ScheduledRun, D6), and through CancelFor for Remove Course's turn-off (S2; the rollover's is an op of its own step since S7b2b); Schedule is internal and has no product caller; neither has a caller in the app or plantoir-mcp; and the wrapper adding what a run printed to the schedule's own log in Plantoir's Logs folder, never a teacher's work, #860"),
        ["Plantoir.Core/Assist/UndoHistory.cs"] = (3, "notAStep: the outside assistants' list, Round 27 number 5 (the mac's AssistChangeHistory; #949 E10; W7a's review 1, MEDIUM 3: a page's earlier bytes written back as they were)"),
        ["Plantoir.Core/Assist/FrontPageLeftBehind.cs"] = (2, "notAStep: Plantoir's own memory of a front page left refused, in .publish_state (#1175; file-formats.json, frontPageLeftBehind.writtenBy: \"it is no Undo step\"): the folder made for the record and the record removed; AgentGuidance.WriteAtomically writes it"),
        ["Plantoir.Core/Assist/LeaseFiles.cs"] = (4, "notAStep: a work lease or an import's lease taken away once it is given back, and a held lease's text put in place whole as it is taken and when the sections it names change (#1089, #868)"),
        ["Plantoir.Core/Assist/LeaseNotice.cs"] = (3, "notAStep: the notice that a lease was taken or given back, a file in the app's state folder (#1152)"),
        ["Plantoir.Core/Assist/WorkLease.cs"] = (1, "notAStep: the folder work leases are kept in; LeaseFiles.cs writes them"),
        ["Plantoir.Core/Models/AgentGuidance.cs"] = (4, W8 + " (the mac's AgentGuidance)"),
        ["Plantoir.Core/Models/AppDataRoot.cs"] = (1, "notAStep: the app's own state folder for --state-dir"),
        ["Plantoir.Core/Models/AppSettings.cs"] = (1, "notAStep: the app's own settings, outside every course (a preference is U4's only where it changes a course)"),
        ["Plantoir.Core/Models/BackupDeleter.cs"] = (3, "notAStep: HeldBackups' record of the backup an outside assistant session made, in the activity folder; Delete Backup itself goes through the door to the Recycle Bin (#899 W9d, the mac's U5b), and its delete for good after the no-Recycle-Bin question is CourseRestorer.DeleteBackup, not a step (round 6 Q2)"),
        ["Plantoir.Core/Models/BuildOutputLocation.cs"] = (8, "notAStep: the built websites' folder and its marker, the mark that a course came back from Archived (#1232), carried with a renamed course by the step that moves it (#805, #1156), and what it replaces renamed aside before it is deleted; and the sweep of a builds folder's leftover preview report files, outside every course (#899 Win-19)"),
        ["Plantoir.Core/Models/CourseArchiver.Group.cs"] = (1, "notAStep: deletes the archives made for a Remove Group that did not happen; the removal is one step (#827)"),
        ["Plantoir.Core/Models/CourseArchiver.cs"] = (13, "notAStep: Back Up Now (BackUpCourse, from the menu and from the assistant's back_up_course) makes no step and clears nothing (Russell, Round 10 of 2026-12-13; the mac's u7-8): it changes nothing in a course, and a backup no longer wanted is removed with Delete Backup; so are the prune's delete, the delete of a backup a newer one replaces (#1068), the _backups folder made and the zip writing a backup or an archive beside the course; since #949 S2 Remove Course… and Remove Section take their folder out through the door as ONE step held by the archive, the settings' section list inside it, so what is left here is the held place made, the left-out zip written and its deletes when the step is refused, not made or the zip fails: copies held for the step, not steps; since #949 E3g (Round 37 number 11) the archive renamed into the held place before the step (whose own move takes it back to Archived), the held place made for it, and its rename back when the step is not made"),
        ["Plantoir.Core/Models/CourseConfiguration.cs"] = (5, W8 + " (a course's course_config.json written whole by Write and RecordOnDisk, its one replace shared by both: Rename folder's settings write, W8b, and Add Section, archive, restore and rename, each with its own action. Course Settings' Save and Set School Year go through the door as editJSON steps since W8-12 and W8-11, SaveCourseSettings and WriteMemberAsOneStep, which hold no writing call)"),
        ["Plantoir.Core/Models/CourseRestorer.Group.cs"] = (1, "notAStep: deletes the held copy of a course whose materials got a new folder, when the group's one step is not made (#1257, the mac's letGoOfLeftOut)"),
        ["Plantoir.Core/Models/MaterialsComingBack.cs"] = (11, "notAStep: a course's materials put back by a restore that IS a step (#1257, the mac's MaterialsComingBack): inside the working folder the step holds their folder; outside it no step can name a place, and the contract says Undo leaves them there; the record written is in the unpacked copy, before its step; the rest takes away what a restore that did not go ahead put, or a copy left half made"),
        ["Plantoir.Core/Models/MaterialsAfterUndo.cs"] = (3, "notAStep: a course's materials put back after an Undo or a Redo brought the course back (#1257, the mac's MaterialsAfterUndo): the contract says it is not part of the step, so a Redo of the removal leaves the folder where it is; these calls unpack them into a staging folder, and MaterialsComingBack puts them in place, never over a folder that is there"),
        ["Plantoir.Core/Models/CourseRestorer.cs"] = (26, "notAStep: housekeeping around restores that are steps, the mac's CourseRestorer (Restore from Backup, Restore Section and delete, the mac's CourseRestorer; the menu's Restore Section N is one step since #949 S5c and the assistant window's since #949 S5d, their planned shared pages written in the swap's lock (WritePlannedKeys); a file's move is UndoSwap.Rename's since 873-3b1; Restore from Archive is one step since #949 S3: its staging folder and restore record are not a step, the unpack lands only in staging, and the take-in and the archive's move are the door's); since #1162 (Restore in Archived over what is there) three more, none of them a teacher's page or folder in its place: an archived section laid out as a course is inside the restore's own staging folder (staging is not a step), and, for a course kept for reference that comes back under a new number, the zip of its staged copy made in the held place for the step to hold it by, and deleted when the step is not made (a copy held for the step, as CourseArchiver's left-out zip is); since #1070 the same zip of a section whose pages took the course's form, and its delete when it cannot be written; since #1257 the folder made for the held copy of a course whose materials got a new folder"),
        ["Plantoir.Core/Models/PagesThatComeIn.cs"] = (1, "notAStep: a page of a section's unpacked copy put in the course's form (#1070, ruling 234.1), inside the restore's own staging folder, before the restore's one step begins"),
        ["Plantoir.Core/Models/DeployCommand.cs"] = (1, "notAStep: names deploy.ps1; runs nothing. A deploy is ONE deploySection step, made by UndoDeployRecord.RecordTheDeploysStep once its last leg ends (#1071 D2a), and a rebuild a leg makes for itself writes nothing in the course (#1097)"),
        ["Plantoir.Core/Models/SetUp/AssistantSetUpCentre.cs"] = (4, "notAStep: an outside assistant's sign-in file and its exit code in the app's own state folder, and the signed-in question's work folder in the system's temporary one (#903)"),
        ["Plantoir.Core/Models/SetUp/SetUpRecord.cs"] = (5, "notAStep: the app's own record of an outside assistant's set-up, and what that set-up made in the account's home folder, taken away by Remove or when it did not finish; never in a working folder (#903)"),
        ["Plantoir.Core/Models/SetUp/SetUpRunner.cs"] = (8, "notAStep: the maker's own set-up of an outside assistant, run from a work folder in the system's temporary one (and cmd.exe named for its environment); or GitHub's one program moved from there into .local\\bin of the account's home folder; it changes no working folder (#903)"),
        ["Plantoir.Core/Models/SetUp/SetUpWorld.cs"] = (1, "notAStep: an outside assistant's archive, downloaded into the set-up's work folder in the system's temporary one (#903)"),
        ["Plantoir.Core/Models/SectionVisits.cs"] = (1, "notAStep: section-visits.json in the app's own state folder, the deploys the teacher has seen (#1089)"),
        ["Plantoir.Core/Models/DeployTokenStates.cs"] = (1, "notAStep: names powershell.exe to run deploy.ps1 --token, which stops before anything is built or deployed; it adds or removes a token in Credential Manager and takes the token out of courses\\.internal\\tokens.json, Plantoir's own old file, never a teacher's page, settings or website (#921, #1129)"),
        ["Plantoir.Core/Models/FolderContainers.cs"] = (1, "notAStep: names powershell.exe to stop a folder's previews; writes no course file"),
        ["Plantoir.Core/Models/HeldFiles.cs"] = (3, "notAStep: opens a file for delete access with full sharing only to ask whether another program holds it (#953, #874), and sets the Hidden attribute of a caller's own temporary and clears it from the file that temporary became; writes no content"),
        ["Plantoir.Core/Models/LicenceAgreement.cs"] = (2, "notAStep: the record that this Windows account agreed to the Licence Agreement, in the app's state folder (#1018)"),
        ["Plantoir.Core/Models/ObsidianVaultList.cs"] = (5, "notAStep: Obsidian's own list of its vaults, outside every course (#1008)"),
        ["Plantoir.Core/Models/OldWebsites.cs"] = (1, "notAStep: once Cloudflare says an old website is deleted, removes Plantoir's own kept records of it (.cloudflare_sites/section<N>.previous-<stamp>.json); deleting a website is not a step and Undo never names it (#723, ruling 244.1); no page or setting of a teacher's changes"),
        ["Plantoir.Core/Models/LastViewedPages.cs"] = (1, "notAStep: the app's own record of the pages last viewed, in its state folder"),
        ["Plantoir.Core/Models/ObsidianFigureAddOns.cs"] = (4, "notAStep: PutBack (#949 S2) makes an add-on named in heldBy.addOns inside the unzip folder beside the place, before the listing is checked, never in a course; Remove, the one helper that takes out a leftover <id>.plantoir-partial or Plantoir's own unfinished copy (the marker, no manifest) before the pass's one addFigureAddOns step, as the mac's U4d-Q removes both outside its step; every add-on and the list are written by that step since #899 Win-21"),
        ["Plantoir.Core/Models/OutsideTerminal.cs"] = (1, "notAStep: names powershell.exe to open a terminal for the teacher; what is typed there is not the app's"),
        ["Plantoir.Core/Models/PictureNamesWindowsAllows.cs"] = (1, "notAStep: ChangeThePagesAndNote rewrites the links to a renamed picture or Media folder in the pages of the course unpacked in staging (RestoreSwap.UnpackBesideTheCourses and SharedMediaRestore.Fill), before any door swaps the course in, which is not a step (staging is not a step, U4 plan U4e); the swap that brings it in is the door's step (#912 night-4w)"),
        ["Plantoir.Core/Models/PlanAddressLook.cs"] = (1, "notAStep: once every address of a stopped year is seen closed, removes Plantoir's own record of that year's share (.cloudflare_sites/plans-<year>.json), as Stop Sharing does (ruling 18; #1087); no page or setting of a teacher's changes"),
        ["Plantoir.Core/Models/PlanShareMarker.cs"] = (3, "notAStep: WriteMarker makes .cloudflare_sites and has AgentGuidance.WriteAtomically write Plantoir's own record of a year's share there (plans-<year>.json): the places settled for a share (#833), and a notice taken out once every address is seen closed (#1087) (ruling 18, the mac's PlanSharing); and ReleasePlanMarkers renames that record aside, and removes the record of a share still to be put back (#1181), in a reference copy's staged folder, whose landing is one step (#824, ReferenceShelfStore.LandAsOneStep); no page or setting of a teacher's changes"),
        ["Plantoir.Core/Models/PlanningAssets.cs"] = (5, "notAStep: the Planning tab's assets mirror (#801), made the same as the app's own copy at every look, as the toolchain mirror is"),
        ["Plantoir.Core/Models/ProblemsAcknowledgements.cs"] = (1, "notAStep: folder-problem acknowledgements (plan 7: not steps)"),
        ["Plantoir.Core/Models/ReferenceCopier.cs"] = (4, "notAStep: what is done to the copy in its staged folder; the landing is one step (#827, ReferenceShelfStore.LandAsOneStep)"),
        ["Plantoir.Core/Models/ReferenceLock.cs"] = (3, W8 + " (a reference course's locks, lifted and put back inside the step that changes it, plan 2.6)"),
        ["Plantoir.Core/Models/ReferenceReplacer.cs"] = (2, "notAStep: puts back a course an older Plantoir on a Mac moved aside, before the courses are listed, and deletes the left-out zip of a replace that was not made; the replace itself is one replaceReferenceCourse step (#826)"),
        ["Plantoir.Core/Models/ReferenceShelfStore.cs"] = (1, "notAStep: makes courses/.internal, the folder of the shelf's lock; every change to the shelf's file is a step (#827)"),
        ["Plantoir.Core/Models/ReferenceStaging.cs"] = (6, W8),
        ["Plantoir.Core/Models/ReferenceZipSource.cs"] = (6, "notAStep: a backup or archive zip opened into a folder of its own in the system's temporary folder, for the import to read, with the file beside it that says it is in use, and removed when it ends (#823); the course's landing is one step"),
        ["Plantoir.Core/Models/ReferenceTreeCopier.cs"] = (3, W8),
        ["Plantoir.Core/Models/RestoreRecord.cs"] = (2, "notAStep: the engine of restores that are ONE step each since #949 S3 to S5d (the whole-course restore's record restore.json, #873-3: its temporary written, then opened to be flushed past the disk's cache, the record's and the archive's; the rename over restore.json is UndoSwap.Rename's; the mac's RestoreSwap.writeRecord and flush)"),
        ["Plantoir.Core/Models/RestoreSettle.cs"] = (4, "notAStep: the engine of restores that are ONE step each since #949 S3 to S5d (the settle of an unfinished restore at the next reading, #873-4b: the empty restoring and .internal folders removed once every staging folder is settled; 873-5: the settler's file written before the claim, and a claim's own files removed, in the staging folder only; every move of a teacher's file is RestoreSwap's; the mac's RestoreSettle)"),
        ["Plantoir.Core/Models/RestoreSwap.cs"] = (18, "notAStep: the engine of restores that are ONE step each since #949 S3 to S5d (the staged whole-course restore from Backups, #873; Restore from Archive no longer comes through it, #949 S3, only its unpack into staging: the staging folder made under the course's hold and its record removed with it (873-3), the backup unpacked beside the courses, the swap and its way back, what was written into the backup's items moved to the newcomers at its path inside the course (873-4d), newcomers and the set-aside copy kept in courses\\_backups\\<CODE>\\ when it does not finish, what the archive made first may not hold kept there in a folder of its own at its path inside the course (873-3b2), the staging folder removed, its old copy's deny entries that refuse a delete cleared first (873-2); the mac's RestoreSwap)"),
        ["Plantoir.Core/Models/SectionPublishState.cs"] = (1, "notAStep: the site markers, written by a deploy (rulings 17 and 18) and read by undo.rule.deployed"),
        ["Plantoir.Core/Models/SpecialFolderRenamer.cs"] = (3, W8 + " (Rename folder's interrupted-rename record, owned by RenameRecordClaim since W8b-17 and kept while the switch is off: written with all five keys (from, to, scope, moved, mayHaveMoved) since W8b-18a, and U7 drops the record. The folder itself, its pages' links and its settings go through the door as one step since W8b-15b, and Add folder as one step of createTree ops since W8-13, FolderScaffold.PlanPages, which holds no writing call)"),
        ["Plantoir.Core/Models/ToolchainMirror.cs"] = (19, "notAStep: the toolchain mirror, its index and the launchers it copies into a working folder"),
        ["Plantoir.Core/Models/ToolchainReadiness.cs"] = (6, "notAStep: the toolchain mirror's copy markers"),
        ["Plantoir.Core/Models/UnitWordRenamer.cs"] = (4, W8 + " (the unit-word rename's record, written before its one step and removed, put back or kept after it since Win-17, the mac's UnitWordRenameRecordClaim; U7 drops the record. Its pages and unit_word go through the door as one renameUnitWord step since Win-17)"),
        ["Plantoir.Core/Models/WebsiteCheck/WebsiteCheckProfiles.cs"] = (1, "notAStep: what is left of the browser profiles website checks made for themselves, in the app's own browser data folder; nothing a teacher made, and outside every working folder (#1233)"),
        ["Plantoir.Core/Models/WindowsDefaultBrowser.cs"] = (1, "notAStep: in a --state-dir run only (the UI tests), the record of what Open in Browser would have opened, browser-opened.txt in the app's state folder; a teacher's own run writes nothing (#820)"),
        ["Plantoir.Core/Models/Workspace.cs"] = (1, "notAStep: names preview.ps1 as the marker of a working folder; runs nothing"),
        ["Plantoir.Core/Scripting/ActivityTrail.cs"] = (3, "notAStep: the activity trail and its 30-day trim (#1083)"),
        ["Plantoir.Core/Scripting/EndedByItself.cs"] = (2, "notAStep: a crash record beside the trail, crash-<pid>.txt, outside every course (#1084)"),
        ["Plantoir.Core/Scripting/MultiDestinationDeployRunner.cs"] = (2, "notAStep: the publish stamp written directly only when the door refused the deploy's step having changed nothing (RecordWhatWentOut, #1071 D2a); the app's build before a deploy (#1071 D2c) and every leg, for a rebuild it makes for itself (#1097), pass --report-preflight-changes and write nothing in the course, the newest held report planned last into the deploy's ONE deploySection step, which UndoDeployRecord.RecordTheDeploysStep makes through the door once the last leg ends (#1071 D2a): each web leg's website op, the fragments it made, the stamp"),
        ["Plantoir.Core/Scripting/NewCourseCreator.cs"] = (5, W8 + " (New Course and New Reference Course: the staged course folder and setup.ps1)"),
        ["Plantoir.Core/Scripting/PlanShareRunner.cs"] = (1, "notAStep: names deploy.ps1 to share a course's unit plans, stop sharing them or put a share back (#824, #992); the launcher writes the year's record in .cloudflare_sites, a website record, never a page"),
        ["Plantoir.Core/Scripting/PreviewCommand.cs"] = (1, W8 + " (names preview.ps1; a preview the app starts passes --report-preflight-changes, so its build writes nothing in a course outside the step, which PreflightReport lands through the door (#899 Win-19, the mac's U4d-P2); a deploy's build is not counted, rulings 17 and 18)"),
        ["Plantoir.Core/Scripting/ProblemReportBuilder.cs"] = (9, "notAStep: a problem report and its zip, outside every course: written whole beside the place the teacher chose and then moved onto it, the unfinished one and an empty file left there removed when it cannot be saved (#1172); its crash records and the installer's log cleaned (#1084, #781)"),
        ["Plantoir.Core/Scripting/PreflightReport.cs"] = (1, "notAStep: a preview's report file removed from the builds folder, outside every course, once read or when its run ends (#899 Win-19, the mac's ScriptRunner.finishRun); what it reports lands through the door as the one preview step"),
        ["Plantoir.Core/Scripting/ScriptRunner.cs"] = (1, W8 + " (runs every launcher for the window through powershell.exe, seen since W4's review, LOW 3: a preview the app starts passes --report-preflight-changes, so its build writes nothing in a course outside the step (#899 Win-19, the mac's U4d-P2), and setup.ps1 makes a course; a deploy it runs is not counted, rulings 17 and 18)"),
        ["Plantoir.Core/Scripting/ProblemReportStore.cs"] = (3, "notAStep: problem reports' records, outside every course"),
        ["Plantoir.Core/SharedMedia/SharedMediaFiles.cs"] = (6, "notAStep: a small backup's copy of a Media file kept once in the hidden store under courses/_backups, never a teacher's page (the mac's SharedMediaStore writes outside Undo, #912 W4)"),
        ["Plantoir.Core/SharedMedia/SharedMediaLock.cs"] = (3, "notAStep: the hidden store's own lock file under courses/_backups (#912 W4)"),
        ["Plantoir.Core/SharedMedia/SharedMediaRestore.cs"] = (4, "notAStep: a small backup's Media folders and files put back into the unpacked course in staging, and the marker beside it, before any door swaps the course in (the mac's SharedMediaRestore writes outside Undo, #912 W6; the door that swaps it in is the step, W8)"),
        ["Plantoir.Core/SharedMedia/SharedMediaStore.Sweep.cs"] = (3, "notAStep: the sweep deletes, in the hidden store under courses/_backups, only the kept Media files, lists and a crash's leftovers the sweep rule decides nothing needs (a read-only attribute cleared first), never a teacher's page (the mac's SharedMediaStore.sweep deletes outside Undo, #912 W7a)"),
        ["Plantoir.Core/SharedMedia/SharedMediaStore.Undo.cs"] = (1, "notAStep: an Undo step's own list of kept Media files removed from the hidden store under courses/_backups when the step leaves the Undo list (written through SharedMediaStore.cs's WriteWhole), never a teacher's page (the mac's SharedMediaStore.releaseForUndo writes outside Undo, #912 W7b)"),
        ["Plantoir.Core/SharedMedia/SharedMediaStore.cs"] = (8, "notAStep: a small backup's zip, list copy, pending list and kept Media files in courses/_backups and its hidden store (the store folder marked Hidden when Plantoir makes it, #912 E), never a teacher's page (the mac's SharedMediaStore writes outside Undo, #912 W5)"),
        ["Plantoir.Core/Undo/FolderIdentityFile.cs"] = (6, "door: a working folder's courses/.internal/folder-id, made the first time a step is recorded there"),
        ["Plantoir.Core/Undo/UndoJournal.cs"] = (3, "door: the list itself, outside every working folder"),
        ["Plantoir.Core/Undo/OutsideUndoLists.cs"] = (5, "door: the list of ONE whole-course change outside Undo (#1070), its folder and lock made once and its files removed when the change ends, outside every working folder"),
        ["Plantoir.Core/Undo/UndoLists.cs"] = (3, "door: a working folder's list unused for 60 days removed whole at launch, outside every working folder (#949 W1)"),
        ["Plantoir.Core/Undo/UndoActionStep.cs"] = (1, "door: an outside assistant's list of its own, in the temporary folder, removed once its change is made (#949 W1, the mac's M7)"),
        ["Plantoir.Core/Undo/UndoJournalWriter.cs"] = (10, "door: the list's segments and content, and a taken-in folder's files streamed into the content store a megabyte at a time (#899 W-U4c-1: its folder made, the temporary written, moved onto its name, a torn copy's move tried once more; the mac's count went 19 to 27 for the same copy)"),
        ["Plantoir.Core/Undo/UndoLock.cs"] = (2, "door: the list's own lock file"),
        ["Plantoir.Core/Undo/UndoOnePage.cs"] = (5, "door: an Undo of a first deploy's one page, made in the builds folder outside every working folder and removed once its upload has ended (#1071 D4c1); five by the scan: the folder made, its files written, the folder removed, and the upload's \"powershell.exe\" and \"deploy.ps1\" names"),
        ["Plantoir.Core/Undo/UndoOpKinds.cs"] = (11, "door: a folder a tree op makes beside its place or removes once taken out, and the app's own settings file an external op sets, by a temporary file and one rename (W6 and its fix round)"),
        ["Plantoir.Core/Undo/UndoNewWebsiteAfterRollOver.cs"] = (1, "door: after Delete Website (#949 S7c1, Round 22 number 1) last year's website record is renamed back over the deleted website's record, part of a deletion Undo can't bring back (the mac's notAStep entry for UndoNewWebsiteAfterRollOver.swift; a file in Undo/ is door here)"),
        ["Plantoir.Core/Undo/UndoRecycleBinForThisProcess.cs"] = (2, "door: the Recycle Bin a --state-dir run sends files to, a folder of the run's own (#899 W9d; the mac's UndoFolderTrash)"),
        ["Plantoir.Core/Undo/UndoHeldByZip.cs"] = (10, "door: a folder held by a zip (#949 S1): unzipped beside its place at Undo or Redo with its owner file, removed afterwards and by recovery, and a zip in the held place deleted by the list's prune once its step leaves the list; a deploy's kept folder in the held place removed by the same prune (#1071 D2b), through UndoFolderDeploy.DeleteTheKeptFolder (D4a2 fix C); a removal's archive held at its move's from renamed back into Archived by the same prune when its step was never wholly made (#949 E3g); and since #1162 the same prune lets go of the archive a restore from Archived moved into the held place (ReleaseAnArchive): that very archive only, renamed back into Archived when its step was never wholly made, deleted for good when a step wholly made leaves the list; and since #1257 one that holds a course's materials that are nowhere else goes back to Archived in place of being deleted"),
        ["Plantoir.Core/Undo/UndoFolderDeploy.cs"] = (15, "door: a folder deploy's files exchanged between its destination and the held place at Undo or Redo, each by a copy beside its target then one rename, and the folders the deploy added removed when empty (#1071 D4a1, the mac's UndoFolderDeploy); a cut-off exchange's held copy renamed in by the settle before the move goes on (#1071 D4a2); a refused exchange's destination put back from the copy beside the held file, and a read-only attribute cleared before a rename onto a file, on Plantoir's own kept copy and on the destination's file before its put-back, which is given its attributes back when the put-back is refused (#1071 D4a2 fix A, fix C); the prune's delete of a deploy's kept folder, each read-only file in it cleared first (D4a2 fix C), the same delete made for the start-up sweep's leftover (UndoKeptPlaceSweep, #1071 eve batch 7) and for a kept folder no recorded op names (UndoDeployRecord.RemoveKeptPlaces, #1071 D2b), both once counted in their own files (the review of batch 7, LOW 1)"),
        ["Plantoir.Core/Undo/UndoRestoreSectionStep.cs"] = (12, "door: Restore Section N's one step, from the menu (#949 S5c) and from the assistant window (#949 S5d, the mac's M6): the zip of what the safety archive leaves out, and the assistant window's two held zips of the section's sides (the after side laid out in the restore's own staging folder and removed again), deleted when the step is not made or fails; and since #1162 the `move` op of a Restore in Archived over what is there, which the step records before it is made: the held place made, the archive renamed into it once the step is begun and before the first move of the course, and renamed back when the restore does not happen (the mac's UndoArchiveMove)"),
        ["Plantoir.Core/Undo/UndoRestoreBackupStep.cs"] = (4, "door: Restore from Backup's one step (#949 S4b): the zip of what the safety archive leaves out deleted when the restore does not go ahead; and since #1162 the `move` op of a Restore in Archived over what is there, which the step records before it is made: the held place made, the archive renamed into it once the step is begun and before the first move of the course, and renamed back when the restore does not happen (the mac's UndoArchiveMove)"),
        ["Plantoir.Core/Undo/UndoReplaceContents.cs"] = (2, "door: a course's contents replaced in place (#949 S4a): its zip in the held place deleted by the list's prune once its step leaves the list, and leftOut's zip unzipped over the restore's own staging before its first move"),
        ["Plantoir.Core/Undo/UndoLockedFile.cs"] = (1, "door: the Read-only attribute of one file Plantoir keeps for itself, cleared when it stopped an Undo or a Redo and set again when that is put back (ruling 220.5)"),
        ["Plantoir.Core/Undo/UndoSwap.cs"] = (28, "door: the Hidden attribute taken off a page kept under a visible name (Round 43 number 58); the staged swaps of a step, an undo, a redo and recovery, a tree's folders and a move included, and a trash op's path's missing parent folder made before its Undo (#899 W9a); the settle's claim renamed by a rename only one caller can win (RenameIfNoOneElseHasIt, 873-5f); the Hidden attribute set on a kept original and cleared before its put-back (W7a review 1, MEDIUM 1), and set on a kept original left and named as the hidden file (HideAKeptFileLeft, W7a part two review 1, LOW 2); and a folder a carried edit made inside a moved folder, removed where it is once every swap is in, with a lone regular .DS_Store in it (RemoveAFolderLeftOut, #899 W8-4)"),
        ["Plantoir.Mcp/LauncherRunner.cs"] = (3, W8 + " (the server starts preview.ps1 through powershell.exe, whose preflight rewrites course_config.json; a deploy it runs is not counted, rulings 17 and 18)"),
        ["Plantoir/App.xaml.cs"] = (3, "notAStep: the startup log in the app's state folder; and a UI test's own file, in a Debug build only (#1068, 224-B)"),
        ["Plantoir/Services/DialogGate.cs"] = (2, "notAStep: the UI tests' record of accelerators, in the app's state folder"),
        ["Plantoir/Services/ExternalLinks.cs"] = (1, "notAStep: the UI tests' record of links opened, in the app's state folder"),
        ["Plantoir/Services/MarketingShotCapturer.cs"] = (3, "notAStep: the plantoir.app captures' log and staged folder, a developer's command"),
        ["Plantoir/Services/PretendSetUps.cs"] = (5, "notAStep: a window test's stand-in for the makers' set-ups, in a folder of the test's own, in a Debug build only (#903)"),
        ["Plantoir/Services/PreviewStopper.cs"] = (2, "notAStep: stops a preview through preview.ps1, which writes no course file when it stops"),
        ["Plantoir/Views/DeleteAnOldWebsiteDialog.cs"] = (1, "notAStep: in a Debug build only, the UI tests' record of the websites a stand-in for Cloudflare was asked to delete (#723)"),
        ["Plantoir/Views/FolderActions.cs"] = (5, "notAStep: Obsidian's own settings: a vault's .obsidian defaults and saved layout when it is opened in Obsidian; no course page; and, in a Debug build only, the UI tests' record of File Explorer reveals and opens (#873 R3w), in a file the test names"),
        ["Plantoir/Views/SectionDetailView.xaml.cs"] = (2, W8 + " (starts preview.ps1, as PreviewCommand)"),
        ["Plantoir/Views/SidebarPane.Reference.cs"] = (2, "notAStep: the app's own record of reference notes shown, in its state folder"),
        ["Plantoir/Views/WebsiteCheckBrowser.cs"] = (1, "notAStep: WebView2 told to delete the browser profile a website check made for itself, in the app's own state folder; nothing of a course (#1233)"),
        ["PtyDriver/Program.cs"] = (3, "notAStep: the console host's own logs, outside every course"),
    };

    private static string WindowsApp
    {
        get
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            for (int i = 0; i < 10 && dir is not null; i++, dir = dir.Parent)
            {
                string candidate = Path.Combine(dir.FullName, "windows-app", "Plantoir.Core");
                if (Directory.Exists(candidate)) return Path.Combine(dir.FullName, "windows-app");
            }
            throw new DirectoryNotFoundException("Could not find windows-app/ above the test assembly.");
        }
    }

    private static readonly string[] ProductProjects = ["Plantoir", "Plantoir.Core", "Plantoir.Mcp", "PtyDriver"];

    /// <summary>Every product <c>.cs</c> file with how many writing calls it holds, by its path under <c>windows-app/</c> with forward slashes.</summary>
    internal static Dictionary<string, int> WritersInTheProduct(out int scanned)
    {
        var found = new Dictionary<string, int>(StringComparer.Ordinal);
        scanned = 0;
        string root = WindowsApp;
        char separator = Path.DirectorySeparatorChar;
        foreach (string project in ProductProjects)
        {
            foreach (string file in Directory.EnumerateFiles(Path.Combine(root, project), "*.cs", SearchOption.AllDirectories))
            {
                if (file.Contains($"{separator}bin{separator}") || file.Contains($"{separator}obj{separator}")) continue;
                scanned++;
                int calls = WritingCalls(File.ReadAllText(file), file);
                if (calls > 0) found[Path.GetRelativePath(root, file).Replace('\\', '/')] = calls;
            }
        }
        return found;
    }

    /// <summary>How many writing calls a file's source holds, its comments taken out.</summary>
    internal static int WritingCalls(string source, string file)
    {
        int calls = 0;
        foreach (string line in WithoutComments(source, file).Split('\n'))
        {
            if (Extern.IsMatch(line)) continue;
            calls += WritingCall.Matches(line).Count;
            if (OpenedToWrite.IsMatch(line)) calls++;
        }
        return calls;
    }

    /// <summary>
    /// A file's source with its comments taken out and its strings KEPT (a
    /// launcher's or a tool's name is a string), each comment's line breaks
    /// kept so a line stays a line. One left-to-right pass, as the trail's
    /// wiring scan reads: a <c>//</c> or a quote inside a string or a comment
    /// is not mistaken for anything else.
    /// </summary>
    internal static string WithoutComments(string source, string file)
    {
        var code = new StringBuilder(source.Length);
        int i = 0;
        int n = source.Length;
        while (i < n)
        {
            char c = source[i];
            char next = i + 1 < n ? source[i + 1] : '\0';
            if (c == '/' && next == '/')
            {
                while (i < n && source[i] != '\n') i++;
                continue;
            }
            if (c == '/' && next == '*')
            {
                int close = source.IndexOf("*/", i + 2, StringComparison.Ordinal);
                if (close < 0) throw new Xunit.Sdk.XunitException($"{file}: a /* at offset {i} never closes, so the writer scan cannot read what follows it.");
                foreach (char inside in source.AsSpan(i, close + 2 - i))
                {
                    if (inside == '\n') code.Append('\n');
                }
                i = close + 2;
                continue;
            }
            int start = i;
            bool verbatim = false;
            while (i < n && (source[i] == '$' || source[i] == '@'))
            {
                if (source[i] == '@') verbatim = true;
                i++;
            }
            if (i < n && source[i] == '"')
            {
                int quotes = 0;
                while (i + quotes < n && source[i + quotes] == '"') quotes++;
                if (quotes >= 3)
                {
                    int close = source.IndexOf(new string('"', quotes), i + quotes, StringComparison.Ordinal);
                    int end = close < 0 ? n : close + quotes;
                    code.Append(source, start, end - start);
                    i = end;
                    continue;
                }
                i++;
                while (i < n)
                {
                    if (verbatim)
                    {
                        if (source[i] == '"' && i + 1 < n && source[i + 1] == '"') { i += 2; continue; }
                        if (source[i] == '"') break;
                    }
                    else
                    {
                        if (source[i] == '\\') { i += 2; continue; }
                        if (source[i] == '"' || source[i] == '\n') break;
                    }
                    i++;
                }
                i = Math.Min(i + 1, n);
                code.Append(source, start, i - start);
                continue;
            }
            if (i > start)
            {
                code.Append(source, start, i - start);
                continue;
            }
            if (c == '\'')
            {
                Match literal = Regex.Match(source.Substring(i, Math.Min(8, n - i)), @"^'(?:\\.[^']*|[^'\\\n])'");
                if (literal.Success)
                {
                    code.Append(literal.Value);
                    i += literal.Length;
                    continue;
                }
            }
            code.Append(c);
            i++;
        }
        return code.ToString();
    }

    [Fact]
    public void EveryWriterIsTheDoorOrNamedWithAReason()
    {
        Dictionary<string, int> found = WritersInTheProduct(out int scanned);
        Assert.True(scanned > 300, $"The scan read {scanned} product files, so it checked almost nothing.");
        var wrong = new List<string>();
        foreach ((string path, int calls) in found)
        {
            if (!Allowed.TryGetValue(path, out var entry)) wrong.Add($"{path} writes files ({calls} calls) and is not on the list");
            else if (entry.Calls != calls) wrong.Add($"{path} has {calls} writing calls; the list allows {entry.Calls}");
        }
        foreach (string path in Allowed.Keys)
        {
            if (!found.ContainsKey(path)) wrong.Add($"{path} is on the list and writes nothing any more: remove the stale entry");
        }
        wrong.Sort(StringComparer.Ordinal);
        Assert.True(wrong.Count == 0,
            "A write of a teacher's work must go through UndoDoor once Undo is on. Route it through the door, or add the file here with its count and the reason it is not a step (or the piece of #899 that will wire it):\n" + string.Join("\n", wrong));
    }

    /// <summary>The shapes a writing call takes, each counted once, and the shapes that are not one.</summary>
    [Fact]
    public void TheScanCountsEveryShapeOfWriteOnceAndNothingElse()
    {
        (string Source, int Calls)[] samples =
        [
            ("File.WriteAllText(path, text);", 1),
            ("await File.WriteAllBytesAsync(path, bytes);", 1),
            ("File.Move(temporary, path, overwrite: true);", 1),
            ("File.SetLastWriteTimeUtc(path, when);", 1),
            ("Directory.Delete(folder, recursive: true);", 1),
            ("info.Delete();", 1),
            ("folder.Delete(true);", 1),
            ("new DirectoryInfo(p).MoveTo(q);", 1),
            ("using var w = new StreamWriter(path, append: false);", 1),
            ("using var s = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);", 1),
            ("ZipFile.ExtractToDirectory(zip, staging);", 1),
            ("entry.ExtractToFile(target);", 1),
            ("return MoveFileExW(from, onto, flags);", 1),
            ("bool linked = CreateHardLinkW(kept, page, IntPtr.Zero);", 1),
            ("security.SetAccessControl(acl);", 1),
            ("FileSystem.DeleteFile(path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);", 1),
            ("runner.Run(\"preview.ps1\", args, folder);", 1),
            ("FileName = \"powershell.exe\",", 1),
            // W4's review, LOW 3: a tool named at the start of a command line,
            // a launcher run by its constant, and a zip made or changed.
            ("string command = \"powershell.exe -NoLogo -NoProfile -File \" + script;", 1),
            ("await runner.Run(DeployCommand.ScriptName, arguments, folder);", 1),
            ("runner.Run(Workspace.MarkerLauncher, args, folder, null, token);", 1),
            ("using var zip = ZipFile.Open(path, ZipArchiveMode.Create);", 1),
            ("using var zip = ZipFile.Open(path, ZipArchiveMode.Update);", 1),
            ("using var archive = new ZipArchive(stream, ZipArchiveMode.Create);", 1),
            ("Directory.CreateDirectory(d); File.Copy(a, b);", 2),
            ("SafeFileHandle h = CreateFileW(path, GenericRead | GenericWrite, Share, IntPtr.Zero, OpenAlways, 0, IntPtr.Zero);", 1),
            // Not writes.
            ("private static extern bool MoveFileExW(string a, string b, uint flags);", 0),
            ("// File.Delete(path);", 0),
            ("/* File.Delete(path); */ int a = 1;", 0),
            ("var outcome = BackupDeleter.Delete(chosen, held);", 0),
            ("stream.CopyTo(memory);", 0),
            ("string text = File.ReadAllText(path);", 0),
            ("using var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);", 0),
            ("string name = path.Replace('/', '\\\\');", 0),
            ("Process.Start(new ProcessStartInfo(\"explorer.exe\", folder));", 0),
            ("using var zip = ZipFile.Open(path, ZipArchiveMode.Read);", 0),
            ("if (File.Exists(Path.Combine(folder, Workspace.MarkerLauncher))) return true;", 0),
            ("string label = \"cmdlet\";", 0),
            ("return (1, \"schtasks could not be started.\");", 0),
            ("string run = \"cmd /c start \" + target;", 1),
        ];
        var wrong = new List<string>();
        foreach ((string source, int calls) in samples)
        {
            int counted = WritingCalls(source, "sample.cs");
            if (counted != calls) wrong.Add($"{source}: counted {counted}, expected {calls}");
        }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    /// <summary>A call split across lines after a comment, and a string holding <c>//</c>, read as the code they are.</summary>
    [Fact]
    public void CommentsAreTakenOutAndStringsKept()
    {
        string source = "string url = \"https://example.com\"; File.Delete(path);\n// File.Move(a, b);\n/* two\nlines */ Directory.CreateDirectory(d);\n";
        string code = WithoutComments(source, "sample.cs");
        Assert.Contains("\"https://example.com\"", code);
        Assert.DoesNotContain("File.Move", code);
        Assert.Equal(source.Split('\n').Length, code.Split('\n').Length);
        Assert.Equal(2, WritingCalls(source, "sample.cs"));
    }

    [Fact]
    public void EveryReasonIsOneOfTheThreeKinds()
    {
        foreach ((string path, (int _, string reason)) in Allowed)
        {
            string kind = reason.Split(':')[0];
            Assert.True(kind is "door" or "notAStep" or "waitsFor", $"{path}: {reason}");
            if (kind == "door") Assert.StartsWith("Plantoir.Core/Undo/", path);
            if (path.StartsWith("Plantoir.Core/Undo/", StringComparison.Ordinal)) Assert.Equal("door", kind);
            if (kind == "waitsFor") Assert.Matches(@"^waitsFor: W(7|8|9|11a)\b", reason);
        }
    }

    /// <summary>
    /// A release check, not a gate (the mac's testNoWriterWaitsBeforeARelease,
    /// #949 W0): no writer may still wait for a later piece when a release is
    /// cut. Skipped in the suite while v2.0.0 is built; run by name with
    /// PLANTOIR_RELEASE_CHECK=1.
    /// </summary>
    [ReleaseCheckFact]
    public void NoWriterWaitsBeforeARelease()
    {
        var waiting = new List<string>();
        foreach (KeyValuePair<string, (int Calls, string Reason)> entry in Allowed)
        {
            if (entry.Value.Reason.StartsWith("waitsFor", StringComparison.Ordinal)) waiting.Add(entry.Key);
        }
        waiting.Sort(StringComparer.Ordinal);
        Assert.True(waiting.Count == 0, "These writers are not steps yet; no release may ship them: " + string.Join(", ", waiting));
    }
}

/// <summary>Runs only when <c>PLANTOIR_RELEASE_CHECK</c> is 1: a check made before a release is cut, never in the suite.</summary>
public sealed class ReleaseCheckFactAttribute : FactAttribute
{
    public ReleaseCheckFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("PLANTOIR_RELEASE_CHECK") != "1")
            Skip = "A release check: run by name with PLANTOIR_RELEASE_CHECK=1. Writers still wait for later pieces of v2.0.0 while it is built.";
    }
}
