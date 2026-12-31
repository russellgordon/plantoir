namespace Plantoir.Core.Models;

/// <summary>
/// The runs of the unit plans' launcher (#824), beside the publish record each
/// also is: what it was started to do, which its lease cannot say (#863, the
/// mac's <c>CourseActivity.PlanWorkRecord</c>).
/// </summary>
public static partial class CourseActivity
{
    // MARK: - Stored properties

    /// <param name="IsPastTakingBack">Whether a quit no longer puts it back; asked outside every gate, from any thread.</param>
    /// <param name="IsALaterTry">Whether Plantoir started it by itself (<see cref="Scripting.PlanShareLaterTries"/>): a quit says nothing of it (ruling 209.11).</param>
    private sealed record PlanWorkRecord(string FolderPath, string CourseCode, PlanWork Work, Func<bool> IsPastTakingBack, bool IsALaterTry);

    private static readonly List<PlanWorkRecord> _planWork = new();

    // MARK: - Functions

    /// <summary>
    /// Records a run of the unit plans' launcher for its whole life, as a
    /// publish of the course as well; dispose on every way out. Null, and
    /// nothing recorded, while another window's run of the same course is under
    /// way: the two would share one record on disk.
    /// </summary>
    public static IDisposable? BeginPlanWork(string folderPath, string courseCode, PlanWork work, Func<bool> isPastTakingBack, bool isALaterTry = false)
    {
        var record = new PlanWorkRecord(folderPath, courseCode, work, isPastTakingBack, isALaterTry);
        lock (_gate)
        {
            if (_planWork.Any(other => other.CourseCode == courseCode && WorkingFolder.IsTheSame(other.FolderPath, folderPath))) return null;
            _planWork.Add(record);
        }
        IDisposable publish = BeginPublish(folderPath, courseCode, PlanSharing.LeaseSection);
        return new Token(() =>
        {
            lock (_gate) _planWork.Remove(record);
            publish.Dispose();
        });
    }

    /// <summary>Whether a run of the unit plans' launcher is under way for this course: <see cref="BeginPlanWork"/> would give null.</summary>
    public static bool HasPlanWork(string folderPath, string courseCode)
    {
        lock (_gate)
        {
            return _planWork.Any(other => other.CourseCode == courseCode && WorkingFolder.IsTheSame(other.FolderPath, folderPath));
        }
    }

    /// <summary>What somebody started: a later try is in <see cref="LaterTries"/> alone.</summary>
    private static List<string> CoursesWith(List<PlanWorkRecord> records, PlanWork work) =>
        records.Where(record => record.Work == work && !record.IsALaterTry).Select(record => record.CourseCode).ToList();

    private static List<string> LaterTries(List<PlanWorkRecord> records) =>
        records.Where(record => record.IsALaterTry).Select(record => record.CourseCode).ToList();

    private static List<string> SharesPastTakingBack(List<PlanWorkRecord> records) =>
        records.Where(record => record.Work == PlanWork.Sharing && !record.IsALaterTry && record.IsPastTakingBack()).Select(record => record.CourseCode).ToList();
}
