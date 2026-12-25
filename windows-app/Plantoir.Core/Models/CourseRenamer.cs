using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Plantoir.Core.Assist;
using Plantoir.Core.Catalogs;
using Newtonsoft.Json.Linq;
using Plantoir.Core.Undo;

namespace Plantoir.Core.Models;

public static class CourseRenamer
{
    /// <summary>The action key of Rename Course's one step (<c>renameCourse</c>, #899 Win-26).</summary>
    internal const string RenameCourseActionKey = "renameCourse";

    /// <summary>The title when a course could not be renamed, the mac's words too (ruling 220.16; <c>problemMessages</c>, <c>couldNotRename</c>).</summary>
    public const string CouldNotRenameTitle = "Could not rename course";

    /// <summary>The same for a club (ruling 222.13; <c>couldNotRename</c>, <c>saysForAClub</c>).</summary>
    public const string CouldNotRenameClubTitle = "Could not rename club";

    /// <summary>
    /// The title when the course with <paramref name="code"/> could not be
    /// renamed. A club is known by its code (<c>courseCode.clubDetection</c>),
    /// never by the word it uses for its meetings.
    /// </summary>
    public static string CouldNotRenameTitleFor(string code, CourseNameCatalog catalog) =>
        ClubCodeRule.IsClub(code, catalog) ? CouldNotRenameClubTitle : CouldNotRenameTitle;

    /// <summary>The titles of the notice after a rename, the mac's words too (<c>problemMessages.afterRenamingACourse</c>).</summary>
    public const string ScheduledDeploysTurnedOffTitle = "Deploying on a schedule was turned off.";
    public const string ScheduledDeployMayStillRunTitle = "A scheduled deploy may still run.";

    public sealed record Outcome(
        string NewCode,
        IReadOnlyList<int> StoppedScheduledSections,
        IReadOnlyList<int> UnstoppedScheduledSections)
    {
        public bool IsQuiet => StoppedScheduledSections.Count == 0 && UnstoppedScheduledSections.Count == 0;
    }

    public sealed record Notice(string Title, string Message);

    public static Notice? NoticeAfterRenaming(Outcome outcome)
    {
        if (outcome.IsQuiet) return null;

        var sentences = new List<string>();
        if (outcome.StoppedScheduledSections.Count > 0)
        {
            string sections = Listed(outcome.StoppedScheduledSections);
            bool isOne = outcome.StoppedScheduledSections.Count == 1;
            sentences.Add(
                $"{sections} of {outcome.NewCode} {(isOne ? "was" : "were")} set to deploy on " +
                $"{(isOne ? "its" : "their")} own. Renaming turned that off — set " +
                $"{(isOne ? "it" : "them")} again from the section’s menu if you still want " +
                $"{(isOne ? "it" : "them")}.");
        }
        if (outcome.UnstoppedScheduledSections.Count > 0)
        {
            string sections = Listed(outcome.UnstoppedScheduledSections);
            bool isOne = outcome.UnstoppedScheduledSections.Count == 1;
            sentences.Add(
                $"{sections} {(isOne ? "was" : "were")} also set to deploy on " +
                $"{(isOne ? "its" : "their")} own, and Plantoir could not turn that off. " +
                $"{(isOne ? "It" : "They")} may still try to deploy under the old name.");
        }

        string title = outcome.UnstoppedScheduledSections.Count == 0
            ? ScheduledDeploysTurnedOffTitle
            : ScheduledDeployMayStillRunTitle;
        return new Notice(title, string.Join("\n\n", sentences));
    }

    /// <summary>The title of the rename's Obsidian question (the Mac's <c>obsidianHoldTitle</c>; contract <c>undo.wording.undoObsidianHoldTitle</c>).</summary>
    public static string ObsidianHoldTitle(string course) => $"{course} is open in Obsidian.";

    public static string ObsidianQuestion(int openVaultCount)
    {
        string ending = openVaultCount > 1 ? "open your vaults again" : "open it again";
        return "Renaming moves this course’s folder, and Obsidian would keep showing files that are no longer there.\n\n" +
               $"Plantoir can close Obsidian, rename the course, and {ending}.";
    }

    public static string Listed(IReadOnlyList<int> sectionNumbers)
    {
        if (sectionNumbers.Count == 0) return "Section ";
        if (sectionNumbers.Count == 1) return $"Section {sectionNumbers[0]}";

        var leading = sectionNumbers.Take(sectionNumbers.Count - 1);
        int last = sectionNumbers[^1];
        return $"Sections {string.Join(", ", leading)} and {last}";
    }

    /// <summary>
    /// A Rename Course that has made its step, with the claim it still holds
    /// on the course: given back (disposed) once the course shows under its
    /// new code (#899 Win-27).
    /// </summary>
    public sealed record UnderWay(Outcome Outcome, CourseActivity.CourseRenameClaim? Claim) : IDisposable
    {
        public void Dispose() => Claim?.Dispose();
    }

    /// <summary>
    /// A UI test's (#899 Win-27): when set, every Rename Course holds on its
    /// worker after its claim is taken and before its plan reads anything,
    /// until this release file exists. Set only by the app's own test
    /// argument, in <c>App.xaml.cs</c>'s Debug block; a Debug build only.
    /// </summary>
    public static string? HoldsItsPlanForTestsUntil { get; set; }

    /// <summary>The hold itself: waits on the release file's creation, never a sleep or a poll.</summary>
    private static void HoldThePlanForTests()
    {
        string? release = HoldsItsPlanForTestsUntil;
        if (release is null) return;
        using var released = new System.Threading.ManualResetEventSlim(false);
        using var watcher = new FileSystemWatcher(Path.GetDirectoryName(Path.GetFullPath(release))!, Path.GetFileName(release));
        watcher.Created += (_, _) => released.Set();
        watcher.Renamed += (_, _) => released.Set();
        // Watching first, then looking once: a file made in between is seen by one or the other.
        watcher.EnableRaisingEvents = true;
        if (!File.Exists(release)) released.Wait();
    }

    /// <summary>A test's look at the plan as it begins, given the courses folder: null in the app.</summary>
    internal static Action<string>? WhilePlanning;

    /// <summary>
    /// Rename Course off the UI thread (#899 Win-27, the mac's pm-5). The
    /// refusals decided before planning (a code that cannot be used, the same
    /// code, something already at the new name) are made here, on the
    /// caller's thread, and take no claim. Otherwise the course is claimed
    /// under BOTH codes before the first wait
    /// (<see cref="CourseActivity.BeginCourseRename"/>), and the step is
    /// planned and made on a worker by <see cref="Rename(Course, string, string, IEnumerable{string})"/>,
    /// unchanged. A failure gives the claim back before it reaches the
    /// caller; a success hands the claim to the caller inside
    /// <see cref="UnderWay"/>, which gives it back (disposes) once the course
    /// shows under its new code. The caller touches the course model only
    /// before this and after it; the worker sets only the course's settings
    /// record (<c>course.Configuration.FinishRecord</c>), whole references
    /// set once while the claim greys those settings, and the caller reloads.
    /// </summary>
    public static Task<UnderWay> RenameUnderWayAsync(Course course, string requestedCode, string coursesDirectory, IEnumerable<string> existingCodes) =>
        RenameUnderWayAsync(course, requestedCode, coursesDirectory, existingCodes, undo: null);

    /// <summary>
    /// A Rename Course refused because a whole-course restore holds either
    /// code says the restore's reason, never that the course "is being
    /// renamed right now" (#899 Win-37, Win-27's review LOW 2); null when no
    /// restore holds it. Rename Course is greyed meanwhile, so this is said
    /// only when the restore began after the sheet opened.
    /// </summary>
    private static string? RestoreHolds(string workingFolder, string oldCode, string newCode) =>
        CourseActivity.CourseIsBeingRestored(workingFolder, oldCode) || CourseActivity.CourseIsBeingRestored(workingFolder, newCode)
            ? SpecialNames.RestoreCourseUnderWayMenuReason
            : null;

    /// <summary>
    /// Rename Course's refusal while the course's Unit word is being renamed
    /// in any window, or null (#949 E7 review, MEDIUM 2): Round 15's
    /// <c>refusedForAnotherChange.renameCourse</c>, then the wait. Asked at
    /// the click, before the dialog, and again when the rename begins.
    /// </summary>
    public static string? UnitWordRenameRefusal(string workingFolder, string courseCode) =>
        CourseActivity.CourseIsRenamingItsUnitWord(workingFolder, courseCode)
            ? RefusedForAnotherChange.Said(RefusedForAnotherChange.RenameCourse(courseCode, listIsBusy: false))
            : null;

    internal static async Task<UnderWay> RenameUnderWayAsync(Course course, string requestedCode, string coursesDirectory,
        IEnumerable<string> existingCodes, UndoForThisProcess? undo)
    {
        // Read once, on the caller's thread: the worker never reads the live list.
        var codes = new List<string>(existingCodes);
        string newCode = RefuseBeforePlanning(course, requestedCode, coursesDirectory, codes);
        if (string.IsNullOrEmpty(newCode) || newCode == course.Code)
        {
            return new UnderWay(new Outcome(course.Code, Array.Empty<int>(), Array.Empty<int>()), null);
        }

        string workingFolder = WorkingFolderOf(coursesDirectory);
        // A Rename Unit Word of the course, in any window (#949 E7 review,
        // MEDIUM 2; the mac's rename, u7-19c, Round 19 number 1): greyed first,
        // refused here when the click beat the grey, since the course rename
        // moves the folder its swaps name.
        if (UnitWordRenameRefusal(workingFolder, course.Code) is { } unitWord)
            throw new InvalidOperationException(unitWord);
        CourseActivity.CourseRenameClaim claim = CourseActivity.BeginCourseRename(workingFolder, course.Code, newCode)
            ?? throw new InvalidOperationException(CourseActivity.FolderRenameRefusal(workingFolder, course.Code)
                                                   ?? CourseActivity.FolderRenameRefusal(workingFolder, newCode)
                                                   ?? RestoreHolds(workingFolder, course.Code, newCode)
                                                   ?? SpecialNames.RenameCourseUnderWay.Replace("{course}", course.Code));
        try
        {
            Outcome outcome = await Task.Run(() =>
            {
                HoldThePlanForTests();
                return Rename(course, requestedCode, coursesDirectory, codes, undo);
            });
            return new UnderWay(outcome, claim);
        }
        catch
        {
            claim.Dispose();
            throw;
        }
    }

    /// <summary>
    /// The refusals decided before anything is planned, in today's order and
    /// words: the code's own problem, then something already at the new name.
    /// Returns the normalised new code (empty or the same code: nothing to do).
    /// </summary>
    private static string RefuseBeforePlanning(Course course, string requestedCode, string coursesDirectory, IEnumerable<string> existingCodes)
    {
        string newCode = CourseCodeValidator.Normalize(requestedCode);
        if (CourseCodeValidator.Problem(requestedCode, existingCodes, course.Code) is { } problem)
        {
            throw new InvalidOperationException(problem);
        }

        if (string.IsNullOrEmpty(newCode) || newCode == course.Code) return newCode;

        string destinationDir = Path.Combine(coursesDirectory, newCode);
        if (Directory.Exists(destinationDir) || File.Exists(destinationDir))
        {
            throw new InvalidOperationException($"There is already something called {newCode} in this working folder.");
        }
        return newCode;
    }

    private static string WorkingFolderOf(string coursesDirectory) =>
        Path.GetDirectoryName(coursesDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)) ?? coursesDirectory;

    public static Outcome Rename(
        Course course,
        string requestedCode,
        string coursesDirectory,
        IEnumerable<string> existingCodes) =>
        Rename(course, requestedCode, coursesDirectory, existingCodes, undo: null);

    /// <param name="undo">The list the step goes to: this process's by default, a test's own in a test.</param>
    /// <param name="door">A test's door over <paramref name="undo"/>; the list's own by default.</param>
    internal static Outcome Rename(
        Course course,
        string requestedCode,
        string coursesDirectory,
        IEnumerable<string> existingCodes,
        UndoForThisProcess? undo,
        UndoDoor? door = null)
    {
        string newCode = RefuseBeforePlanning(course, requestedCode, coursesDirectory, existingCodes);
        if (string.IsNullOrEmpty(newCode) || newCode == course.Code)
        {
            return new Outcome(course.Code, Array.Empty<int>(), Array.Empty<int>());
        }

        string destinationDir = Path.Combine(coursesDirectory, newCode);

        WhilePlanning?.Invoke(coursesDirectory);

        // Asked of the SCHEDULER, and of this working folder's deploys only
        // (#239, #309): a section removed earlier can have left one behind that
        // the settings no longer list, and another folder's ICS3U is not ours.
        string workingFolder = WorkingFolderOf(coursesDirectory);
        var scheduled = TaskScheduling.InFolder(workingFolder)
            .Where(task => TaskScheduling.SameCode(task.CourseCode, course.Code))
            .ToList();

        string previousCode = course.Code;

        // ONE step (#899 Win-26; the mac's U4d-6 and U4d-6y): the folder's
        // move, then `course_code` named at the new place, then each
        // scheduled publish turned off, made whole or not at all. The course
        // is named by its NEW code, the one the sidebar shows once it lands.
        var step = new UndoActionStep(new UndoStepMaker("menu", RenameCourseActionKey), workingFolder, newCode,
                                      section: null, holds: "course", undo: undo, door: door);

        // The folder's move, judged by its listing read now. A folder whose
        // listing cannot be read refuses the rename before anything changes.
        try
        {
            step.MoveFolder(course.DirectoryPath, destinationDir);
        }
        catch (UndoStepRefusedException refused)
        {
            throw new InvalidOperationException($"The course's folder could not be renamed: {refused.Message}", refused);
        }

        // `course_code` from the bytes read now, named at its NEW place (the
        // move carries it there), every other member and the spacing kept.
        Func<JObject, JObject> changeTheCode = values =>
        {
            var changed = (JObject)values.DeepClone();
            changed["course_code"] = newCode;
            return changed;
        };
        string newConfigPath = Path.Combine(destinationDir, Path.GetFileName(course.ConfigFilePath));
        CourseConfiguration.PlannedRecord plannedCode;
        try
        {
            HeldFiles.FileBytes settings = CourseConfiguration.ReadBytes(course.ConfigFilePath);
            if (settings.Outcome == HeldFiles.ReadOutcome.NotThere) throw new FileNotFoundException(null, course.ConfigFilePath);
            if (settings.Outcome != HeldFiles.ReadOutcome.Read) throw HeldFiles.Refusal(course.ConfigFilePath, settings);
            byte[] read = settings.Data!;
            plannedCode = course.Configuration.PlanRecordOnDisk(changeTheCode, newConfigPath, read, step);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Newtonsoft.Json.JsonException)
        {
            throw new InvalidOperationException($"The course's settings could not be saved: {ex.Message}", ex);
        }

        // Each scheduled publish one external op from its value now to
        // nothing. One whose value cannot be read is not planned, and is
        // named as not turned off, which is true.
        var places = new UndoScheduledDeployPlaces();
        var planned = new List<(string Target, TaskScheduling.ScheduledTask Task)>();
        var unstopped = new List<int>();
        foreach (var task in scheduled)
        {
            // By the name it REALLY has: one set before #309 has the
            // folder-less one, and a rebuilt name would miss it.
            string target = UndoScheduledDeployPlaces.Family + task.Name;
            UndoExternalReading reading = places.Read(target);
            if (reading.NotSet) continue;
            if (reading.CannotTell || reading.Value is null)
            {
                if (!unstopped.Contains(task.Section)) unstopped.Add(task.Section);
                continue;
            }
            step.SetExternal(target, reading.Value, null);
            planned.Add((target, task));
        }

        // Made: a schedule the scheduler will not let go is dropped from the
        // step and the rest made without it, at most once per schedule
        // planned (the mac's make(lettingGoOfUpTo:)).
        var notTurnedOff = new List<string>();
        int tries = 0;
        while (true)
        {
            tries++;
            try
            {
                step.Make();
                break;
            }
            catch (UndoStepRefusedException refused)
                when (refused.Refusal.Kind == UndoRefusalKind.CouldNotWrite && refused.Refusal.Path is { } target
                      && step.PlansExternal(target) && tries <= planned.Count)
            {
                step.ForgetExternal(target);
                notTurnedOff.Add(target);
            }
            catch (UndoStepAnotherChangeException another)
            {
                // Another change still being made: Rename Course's own two
                // paragraphs, never the door's clause (#899 Win-36).
                throw new InvalidOperationException(RefusedForAnotherChange.Said(
                    RefusedForAnotherChange.RenameCourse(previousCode, another.ListIsBusy)), another);
            }
            catch (UndoStepStoppedByATestException)
            {
                // A test's stop is a process that died there: no sentence is made of it.
                throw;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                throw new InvalidOperationException($"The course's folder could not be renamed: {ex.Message}", ex);
            }
        }
        course.Configuration.FinishRecord(plannedCode, changeTheCode, newConfigPath);

        // The builds folder (its built sites and kept copies of geogebra.org
        // sketches, #805) has followed the course already: the step itself
        // carries it, as its Undo, its Redo and recovery do (#1156,
        // BuildOutputLocation.FollowRenamedCourse).

        var stopped = new List<int>();
        foreach ((string target, var task) in planned)
        {
            if (notTurnedOff.Contains(target))
            {
                if (!unstopped.Contains(task.Section)) unstopped.Add(task.Section);
                continue;
            }
            if (!stopped.Contains(task.Section)) stopped.Add(task.Section);
            Plantoir.Core.Scripting.ActivityTrail.Note(Plantoir.Core.Scripting.ActivityTrail.Event.ScheduledDeployTurnedOff,
                $"turned off: the course was renamed to {newCode}", previousCode, task.Section);
        }
        stopped.Sort();
        unstopped.Sort();

        return new Outcome(newCode, stopped, unstopped);
    }
}
