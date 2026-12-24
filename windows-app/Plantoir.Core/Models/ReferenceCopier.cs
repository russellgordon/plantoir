using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Plantoir.Core.Assist;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;

namespace Plantoir.Core.Models;

/// <summary>
/// Keep a Copy for Reference… (#241, mac #206 branch A): a frozen copy of a
/// course, under <c>CODE-YYYY</c>, made in a hidden staging folder and renamed
/// into place last. The same making — marker, year, neutralisation, site
/// markers released, the lock, reading view — finishes every import too
/// (<see cref="MakeIntoAReferenceCourse"/>).
///
/// <para><b>One failure line, from ONE catch</b> (#287): <see cref="KeepACopy"/>
/// wraps a private <c>MakeTheCopy</c> and writes <c>course could not be kept
/// for reference</c> once, around the whole act, so a way to fail added later
/// is covered without anyone remembering. A copy that was made writes
/// <c>course kept for reference</c> instead, never both.</para>
/// </summary>
public static class ReferenceCopier
{
    /// <summary>What a made reference course came to.</summary>
    public sealed record Made(string FolderName, string ShownCode, int? SchoolYear, int SectionCount);

    /// <summary>A copy that was not made, with the sentence the teacher was shown.</summary>
    public sealed class NotMade : Exception
    {
        public NotMade(string sentence) : base(sentence) { }
    }

    /// <summary>What Keep a Copy leaves behind besides the archive list: yesterday's settings.</summary>
    public static readonly IReadOnlyList<string> AlsoLeftBehind = new[] { "course_config.backup.json" };

    /// <summary>Every name Keep a Copy never copies, at any depth.</summary>
    public static IReadOnlySet<string> LeftBehindNames =>
        CourseArchiver.ExcludedFromArchives.Concat(AlsoLeftBehind).ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// Makes a reference copy of <paramref name="course"/> called
    /// <paramref name="folderName"/>, filed under <paramref name="schoolYear"/>.
    /// Throws <see cref="NotMade"/> with the sentence for the teacher; whatever
    /// was half-made is unlocked and removed first. Run it OFF the UI thread.
    /// </summary>
    /// <param name="copyNumber">The number a copy kept beside another of its code is given, when the teacher chose Keep Both (#1002); null otherwise.</param>
    public static Made KeepACopy(Course course, string folderName, int? schoolYear, string coursesDirectory,
        IProgress<ReferenceTreeCopier.Progress>? progress = null, CancellationToken stop = default, int? copyNumber = null) =>
        KeepACopy(course, folderName, schoolYear, coursesDirectory, progress, stop, undo: null, copyNumber: copyNumber);

    /// <summary>The same on a given Undo list and door, and at a given <paramref name="moment"/> (local time, in the kept names of the site markers): a test's.</summary>
    internal static Made KeepACopy(Course course, string folderName, int? schoolYear, string coursesDirectory,
        IProgress<ReferenceTreeCopier.Progress>? progress, CancellationToken stop, UndoForThisProcess? undo, UndoDoor? door = null, int? copyNumber = null,
        DateTime? moment = null)
    {
        string shownFrom = ReferenceCourse.ShownCode(course);
        // The folder this copy claimed, "ICS3U-2025 2" when another window
        // was making "ICS3U-2025", so a failure line names the right one.
        string claimedName = folderName;
        try
        {
            return MakeTheCopy(course, folderName, schoolYear, coursesDirectory, progress, stop, ref claimedName, undo, door, copyNumber, moment);
        }
        catch (Exception problem)
        {
            throw GivenUp(problem, shownFrom, claimedName);
        }
    }

    /// <summary>The one failure line of both ways to keep a copy, and what they then throw.</summary>
    private static Exception GivenUp(Exception problem, string shownFrom, string folderName)
    {
        string sentence = problem is NotMade or ReferenceReplacer.NotReplaced ? problem.Message : ReferenceCourse.CopyCouldNotBeMade(problem.Message);
        ActivityTrail.Note(ActivityTrail.Event.CourseCouldNotBeKeptForReference, FailureTrailLine(shownFrom, folderName, (problem as ReferenceReplacer.NotReplaced)?.ForTheTrail ?? sentence));
        return problem is NotMade ? problem : new NotMade(sentence);
    }

    /// <summary>
    /// Keeps a copy in the place of the course <paramref name="answer"/> names,
    /// once the teacher chose Replace (#826, #1002): made first under that
    /// course's staging name, then put in its place by
    /// <see cref="ReferenceReplacer.Replace"/>, as one Undo step. The shelf
    /// rule is asked again: the course in the way must still be the one the
    /// question was about, or nothing is made. Throws <see cref="NotMade"/>.
    /// Run it OFF the UI thread.
    /// </summary>
    public static Made KeepACopyReplacing(Course course, ReferenceReplacer.Answer.Replace answer, int? schoolYear, string coursesDirectory,
        IReadOnlyCollection<ReferenceCourse.Shelved> shelved, ReferenceReplacer.World world,
        IProgress<ReferenceTreeCopier.Progress>? progress = null, CancellationToken stop = default)
    {
        string shownFrom = ReferenceCourse.ShownCode(course);
        string replacing = answer.FolderName;
        try
        {
            if (!ReferenceReplacer.IsStillInTheWay(answer, ReferenceCourse.CourseInTheWay(shownFrom, ReferenceShelf.Place.ForYear(schoolYear), shelved)?.FolderName, coursesDirectory))
                throw new NotMade(ReferenceReplaceWording.NotTheCourseInTheWay(shownFrom));
            var claim = ReferenceStaging.TryClaim(coursesDirectory, replacing, ReferenceReplaceWording.AlreadyBeingReplaced(replacing));
            if (claim.Outcome == ReferenceStaging.Outcome.Refused) throw new NotMade(claim.Reason ?? "");
            if (claim.Outcome != ReferenceStaging.Outcome.Claimed) throw new NotMade(ReferenceCourse.CopyCouldNotBeMade(claim.Reason ?? ""));
            string staging = Path.Combine(coursesDirectory, ReferenceStaging.StagingName(replacing));
            try
            {
                var (staged, addOns) = StageTheCopy(course, staging, schoolYear, copyNumber: null, progress, stop);
                ReferenceReplacer.Replace(new ReferenceReplacer.Asked(replacing, shownFrom, $"a copy of {shownFrom}", Folder: answer.Folder), staging, coursesDirectory, world,
                    () => stop.IsCancellationRequested);
                var made = staged with { FolderName = replacing };
                ActivityTrail.Note(ActivityTrail.Event.CourseKeptForReference, TrailLine(made, shownFrom, addOns));
                return made;
            }
            finally
            {
                ReferenceStaging.GiveBack(coursesDirectory, replacing);
            }
        }
        catch (UndoStepStoppedByATestException)
        {
            throw;   // a test stood in for a process that died here
        }
        catch (Exception problem)
        {
            throw GivenUp(problem, shownFrom, replacing);
        }
    }

    /// <summary><c>could not keep a copy of ICS3U for reference as ICS3U-2025 — &lt;sentence&gt;</c></summary>
    public static string FailureTrailLine(string copiedFrom, string folderName, string sentence) =>
        $"could not keep a copy of {copiedFrom} for reference as {folderName} — {sentence}";

    private static Made MakeTheCopy(Course course, string folderName, int? schoolYear, string coursesDirectory,
        IProgress<ReferenceTreeCopier.Progress>? progress, CancellationToken stop, ref string claimedName,
        UndoForThisProcess? undo, UndoDoor? door, int? copyNumber, DateTime? moment)
    {
        string destination = Path.Combine(coursesDirectory, folderName);
        if (Directory.Exists(destination) || File.Exists(destination))
            throw new NotMade(ReferenceCourse.FolderAlreadyThere(folderName));

        // A name another window or copy of Plantoir is making moves on to the
        // next free name, "ICS3U-2025 2" (#912 night-5w); the code stays.
        var (claim, nextFreeName) = ReferenceStaging.ClaimTheNextFreeName(coursesDirectory, folderName);
        if (claim.Outcome != ReferenceStaging.Outcome.Claimed)
            throw new NotMade(ReferenceCourse.CopyCouldNotBeMade(claim.Reason ?? ""));
        folderName = claimedName = nextFreeName;
        destination = Path.Combine(coursesDirectory, folderName);
        string staging = Path.Combine(coursesDirectory, ReferenceStaging.StagingName(folderName));
        try
        {
            var (staged, addOns) = StageTheCopy(course, staging, schoolYear, copyNumber, progress, stop, moment);
            try
            {
                // Filed by its school year, in the same step as the course (#827).
                ReferenceShelfStore.LandAsOneStep(staging, folderName, madeGroupId: null, coursesDirectory,
                    new UndoStepMaker("sheet", "keepACopyForReference"), undo, door);
                var made = staged with { FolderName = folderName };
                ActivityTrail.Note(ActivityTrail.Event.CourseKeptForReference, TrailLine(made, ReferenceCourse.ShownCode(course), addOns));
                return made;
            }
            catch
            {
                ReferenceStaging.Remove(staging);   // only the claimer removes, and this is the claimer
                throw;
            }
        }
        finally
        {
            ReferenceStaging.GiveBack(coursesDirectory, folderName);
        }
    }

    /// <summary>The copy made in its claimed staging folder, marked and locked there; the folder is removed when it cannot be.</summary>
    private static (Made Staged, ObsidianAddOns.Found AddOns) StageTheCopy(Course course, string staging, int? schoolYear, int? copyNumber,
        IProgress<ReferenceTreeCopier.Progress>? progress, CancellationToken stop, DateTime? moment = null)
    {
        var addOns = ObsidianAddOns.FoundIn(course.DirectoryPath);
        try
        {
            var survey = ReferenceTreeCopier.Walk(course.DirectoryPath, LeftBehindNames, ObsidianAddOns.LeftBehindFromTheCourse);
            if (survey.UnreadableFolders.Count > 0)
                throw new NotMade(ReferenceImport.CouldNotReadFolder(survey.UnreadableFolders[0]));
            ReferenceTreeCopier.Copy(survey, course.DirectoryPath, staging, progress, stop);
            FinishTheCopy(staging);
            return (MakeIntoAReferenceCourse(staging, schoolYear, copyNumber, moment), addOns);
        }
        catch
        {
            ReferenceStaging.Remove(staging);   // only the claimer removes, and this is the claimer
            throw;
        }
    }

    /// <summary>
    /// What happens to a fresh copy before anything else: clear any lock or
    /// read-only bit that came with it (a stream copy carries neither today —
    /// this is the guard for the day a copy routine does), and remove the
    /// leases, which name processes on whichever machine wrote them.
    /// </summary>
    public static void FinishTheCopy(string staging)
    {
        ReferenceLock.Clear(staging);
        string leases = Path.Combine(staging, ".internal", "activity");
        try { if (Directory.Exists(leases)) Directory.Delete(leases, recursive: true); } catch { }
    }

    /// <summary>
    /// Turns the copy at <paramref name="folder"/> into a reference course, in
    /// the order that keeps every step possible: release the site markers,
    /// write the settings (marker, year, neutralisation) in one save, LOCK
    /// LAST, then reading view (into <c>.obsidian</c>, which is never locked).
    /// <paramref name="copyNumber"/> is <see cref="ReferenceCourse.CopyNumberForAnArrival"/>'s
    /// answer for a second copy ("ICS3U 2", #1002); none clears any it came with.
    /// <paramref name="moment"/> is <see cref="ReleaseSiteMarkers"/>'s.
    /// </summary>
    public static Made MakeIntoAReferenceCourse(string folder, int? schoolYear, int? copyNumber = null, DateTime? moment = null)
    {
        string configPath = Path.Combine(folder, "course_config.json");
        var configuration = CourseConfiguration.Load(configPath);
        ReleaseSiteMarkers(folder, moment);
        configuration.MarkKeptForReference(schoolYear, copyNumber);
        configuration.Write(configPath);

        var copy = new Course(Path.GetFileName(folder), folder, configuration);
        var locked = ReferenceLock.Lock(folder);
        string shown = ReferenceCourse.ShownCode(copy);
        if (locked.DidNotTake > 0 || !locked.EverythingThatShouldBeLockedIs)
            ActivityTrail.Note(ActivityTrail.Event.ReferenceCoursePagesLockedAgain,
                $"made {shown} for reference and {locked.LockedOnDisk} of {locked.ShouldBeLocked} of its files are locked");
        MakeReadingViewTheDefault(folder);
        return new Made(Path.GetFileName(folder), shown, schoolYear, copy.SectionNumbers.Count);
    }

    private static readonly Regex SectionMarker = new(@"^section\d+\.json$", RegexOptions.CultureInvariant);

    /// <summary>The name chosen for the live section's next website (#915, <see cref="RollOverAddressWord.WaitingPath"/>).</summary>
    private static readonly Regex NameForANewWebsite = new(@"^section\d+\.address\.json$", RegexOptions.CultureInvariant);

    /// <summary>
    /// Renames every section's first-deploy marker aside, under the frozen
    /// previous-marker name (<c>file-formats.json → firstDeployMarkers</c>), so
    /// a deploy that somehow ran would make a NEW site rather than overwrite
    /// last year's live one. Renamed, not deleted: it holds the site id and
    /// the admin address a teacher may still want. Every section's marker,
    /// listed or not. A name waiting for a section's next website is the live
    /// section's own, so the copy's is removed. The markers of the course's
    /// shared unit plans go the same way, every school year, under the same
    /// moment (#824).
    /// </summary>
    /// <param name="moment">The moment in the kept names, in local time; now when it is not given.</param>
    public static void ReleaseSiteMarkers(string folder, DateTime? moment = null)
    {
        string stamp = DateText.Invariant(moment ?? DateTime.Now, "yyyy-MM-dd_HHmmss");
        foreach (string markers in new[] { ".netlify_sites", ".cloudflare_sites" })
        {
            string directory = Path.Combine(folder, markers);
            if (!Directory.Exists(directory)) continue;
            foreach (string marker in Directory.GetFiles(directory).Where(f => SectionMarker.IsMatch(Path.GetFileName(f))))
            {
                int section = int.Parse(Path.GetFileName(marker)["section".Length..^".json".Length]);
                string released = Path.Combine(directory, AssistWorkspace.ReleasedMarkerName(section, stamp));
                HeldFiles.WhileHeld(() => File.Move(marker, released), marker);
            }
            foreach (string waiting in Directory.GetFiles(directory).Where(f => NameForANewWebsite.IsMatch(Path.GetFileName(f))))
                File.Delete(waiting);
        }
        PlanSharing.ReleasePlanMarkers(folder, stamp);
    }

    public const string ReadingViewKey = "defaultViewMode";
    public const string ReadingView = "preview";

    /// <summary>
    /// Makes Obsidian's reading view the vault's default
    /// (<c>defaultViewMode: "preview"</c> in <c>.obsidian/app.json</c>, every
    /// other key kept), so pages open rendered rather than ready to edit.
    /// Best effort: a settings file that cannot be read is left alone, one
    /// Obsidian holds for a moment is asked for again (#1037), and a
    /// <c>.obsidian</c> that is a link is never written through.
    /// </summary>
    public static bool MakeReadingViewTheDefault(string courseFolder)
    {
        try
        {
            string obsidian = Path.Combine(courseFolder, ObsidianAddOns.SettingsFolderName);
            if (Directory.Exists(obsidian) && new DirectoryInfo(obsidian).Attributes.HasFlag(FileAttributes.ReparsePoint)) return false;
            string settings = Path.Combine(obsidian, "app.json");
            JObject values = new();
            HeldFiles.FileBytes read = HeldFiles.ReadBytes(settings);
            if (read.Outcome == HeldFiles.ReadOutcome.CouldNotReadNow) return false;
            if (read.Outcome == HeldFiles.ReadOutcome.Read)
            {
                if (JToken.Parse(HeldFiles.TextOf(read.Data!)) is not JObject existing) return false;
                values = existing;
            }
            if ((string?)values[ReadingViewKey] == ReadingView) return true;
            values[ReadingViewKey] = ReadingView;
            Directory.CreateDirectory(obsidian);
            AgentGuidance.WriteAtomically(settings, values.ToString(Formatting.Indented));
            return true;
        }
        catch { return false; }
    }

    /// <summary><c>kept a copy of ICS3U for reference as ICS3U-2025 — shown as ICS3U, 2025–26, 2 sections</c>.</summary>
    public static string TrailLine(Made made, string copiedFrom, ObsidianAddOns.Found addOns) =>
        $"kept a copy of {copiedFrom} for reference as {made.FolderName} — shown as {made.ShownCode}, " +
        $"{SchoolYear.Name(made.SchoolYear)}, {(made.SectionCount == 1 ? "1 section" : $"{made.SectionCount} sections")}" +
        ObsidianAddOns.TrailClause(addOns);
}
