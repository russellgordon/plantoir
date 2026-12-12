namespace Plantoir.Core.Models;

/// <summary>
/// What the dialog shows after a restore from Backups that could not find some
/// of the backup's pictures (#912 night 3w, the Windows twin of the mac's
/// <c>PicturesMissingReport</c>, #785 pm-3; <c>joins</c> in
/// <c>backups.restoreWholeCourse.wording</c>): the title, the two paragraphs,
/// the kept-files paragraph when files were kept, one row per missing picture
/// (its folder inside Media and its name, in the restore's order), and the text
/// Copy List puts on the clipboard. No sentence here names a picture.
/// </summary>
public sealed class PicturesMissingReport
{
    // MARK: - Stored properties

    /// <summary>One row per missing picture, as the path inside the Media folder ("unit 2/graph.png").</summary>
    public IReadOnlyList<string> Pictures { get; }

    /// <summary>The kept-files paragraph (<see cref="RestoreWholeCourseWording.WhatWasKept"/>), or null when nothing was kept.</summary>
    public string? KeptFiles { get; }

    // MARK: - Computed properties

    public string Title => RestoreWholeCourseWording.PicturesMissingTitle;

    public string Message => RestoreWholeCourseWording.PicturesMissing;

    public string ColumnHeading => RestoreWholeCourseWording.PicturesMissingColumn;

    /// <summary>
    /// What Copy List puts on the clipboard: every row, one per line, joined
    /// by the platform's line ending (Windows: CR-LF, the clipboard's own
    /// convention for text, which classic edit boxes need; the mac joins by "\n").
    /// </summary>
    public string ListToCopy
    {
        get
        {
            string lines = "";
            foreach (string picture in Pictures)
            {
                if (lines.Length > 0)
                    lines += Environment.NewLine;
                lines += picture;
            }
            return lines;
        }
    }

    // MARK: - Initializer

    /// <param name="picturesInTheCourse">As <see cref="RestoreSwap.Restored.PicturesNotPutBack"/> holds them, inside the course (<c>Media/…</c>).</param>
    public PicturesMissingReport(IReadOnlyList<string> picturesInTheCourse, string? keptFiles)
    {
        var pictures = new List<string>();
        foreach (string pictureInTheCourse in picturesInTheCourse)
            pictures.Add(RestoreWholeCourseWording.PathInsideMedia(pictureInTheCourse));
        Pictures = pictures;
        KeptFiles = keptFiles;
    }

    // MARK: - Functions

    /// <summary>The report a restore shows, or null when every picture was found (then the restored alert, as before).</summary>
    public static PicturesMissingReport? After(RestoreSwap.Restored restored, string course)
    {
        if (restored.PicturesNotPutBack.Count == 0)
            return null;
        return new PicturesMissingReport(restored.PicturesNotPutBack, RestoreWholeCourseWording.WhatWasKept(restored, course));
    }
}
