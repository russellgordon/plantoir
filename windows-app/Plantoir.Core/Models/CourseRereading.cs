namespace Plantoir.Core.Models;

/// <summary>
/// #949 E1b (the mac's <c>keepingUnsavedEdits(of:in:)</c>, u7-10c item 1):
/// a re-read of the courses after Edit ▸ Undo or Redo keeps the window's copy
/// of a course whose Course Settings hold edits not yet saved.
/// </summary>
public static class CourseRereading
{
    // ---- Functions -------------------------------------------------------------------

    /// <summary>
    /// The courses whose unsaved Course Settings edits a reading after a
    /// restore keeps (#1257): every one but the course in
    /// <paramref name="restoredFolder"/>, which is shown as it is on the disk
    /// now, whatever was typed in it before.
    /// </summary>
    public static List<Course> AllBut(string restoredFolder, IReadOnlyList<Course> courses)
    {
        var others = new List<Course>();
        foreach (Course course in courses)
            if (!string.Equals(course.Code, restoredFolder, StringComparison.OrdinalIgnoreCase)) others.Add(course);
        return others;
    }

    /// <summary>The courses read again, each one with unsaved Course Settings edits in <paramref name="before"/> kept as the same object, re-based on the file as now read.</summary>
    public static List<Course> KeepingUnsavedEdits(List<Course> reread, IReadOnlyList<Course> before)
    {
        var kept = new List<Course>();
        foreach (Course course in reread)
        {
            Course? unsaved = before.FirstOrDefault(earlier =>
                string.Equals(earlier.Code, course.Code, StringComparison.Ordinal) && earlier.Configuration.HasUnsavedChanges
                // Never another working folder's course of the same code (#986 c).
                && string.Equals(Path.GetFullPath(earlier.ConfigFilePath), Path.GetFullPath(course.ConfigFilePath), StringComparison.OrdinalIgnoreCase));
            // The mac's rebaseOnTheFile (M4's review, MEDIUM 1): the kept
            // copy takes the file's every key but the ones typed here, the
            // section list among them (#949 E4).
            unsaved?.Configuration.RebaseOn(course.Configuration);
            kept.Add(unsaved ?? course);
        }
        return kept;
    }
}
