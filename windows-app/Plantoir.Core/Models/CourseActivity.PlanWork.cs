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
    private sealed record PlanWorkRecord(string FolderPath, string CourseCode, PlanWork Work, Func<bool> IsPastTakingBack);

    private static readonly List<PlanWorkRecord> _planWork = new();

    // MARK: - Functions

    /// <summary>
    /// Records a run of the unit plans' launcher for its whole life, as a
    /// publish of the course as well; dispose on every way out. Null, and
    /// nothing recorded, while another window's run of the same course is under
    /// way: the two would share one record on disk.
    /// </summary>
    public static IDisposable? BeginPlanWork(string folderPath, string courseCode, PlanWork work, Func<bool> isPastTakingBack)
    {
        var record = new PlanWorkRecord(folderPath, courseCode, work, isPastTakingBack);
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

    private static List<string> CoursesWith(List<PlanWorkRecord> records, PlanWork work) =>
        records.Where(record => record.Work == work).Select(record => record.CourseCode).ToList();

    private static List<string> SharesPastTakingBack(List<PlanWorkRecord> records) =>
        records.Where(record => record.Work == PlanWork.Sharing && record.IsPastTakingBack()).Select(record => record.CourseCode).ToList();
}
