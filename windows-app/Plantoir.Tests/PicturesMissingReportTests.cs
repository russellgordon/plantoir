using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// #912 night 3w (the mac's <c>WholeCourseRestoreDoorTests</c> for #785 pm-3): what the
/// missing-pictures dialog shows after a restore that could not find some pictures —
/// one row per picture inside Media, in the restore's order; the kept-files paragraph
/// when files were kept; Copy List's text, every row one per line; and no sentence
/// that names a picture. A restore that found every picture shows no such dialog.
/// </summary>
public sealed class PicturesMissingReportTests
{
    // MARK: - Stored properties

    private const string Code = "ICS3U";
    private const string KeptWhole = "ICS3U before a restore 2026-12-12";

    // MARK: - Functions

    [Fact]
    public void TwoMissingPicturesAreTwoRowsInTheRestoresOrder()
    {
        var restored = new RestoreSwap.Restored(3, false, null, null) { PicturesNotPutBack = ["Media/unit 2/graph.png", "Media/cover.png"] };

        PicturesMissingReport? report = PicturesMissingReport.After(restored, Code);

        Assert.NotNull(report);
        Assert.Equal(new List<string> { "unit 2/graph.png", "cover.png" }, new List<string>(report!.Pictures));
        Assert.Null(report.KeptFiles);
        Assert.Equal(RestoreWholeCourseWording.PicturesMissingTitle, report.Title);
        Assert.Equal(RestoreWholeCourseWording.PicturesMissing, report.Message);
        Assert.Equal(RestoreWholeCourseWording.PicturesMissingColumn, report.ColumnHeading);
    }

    [Fact]
    public void KeptFilesAreTheirOwnParagraphAndNameNoPicture()
    {
        var restored = new RestoreSwap.Restored(3, false, KeptWhole, null) { PicturesNotPutBack = ["Media/unit 2/graph.png", "Media/cover.png"] };

        PicturesMissingReport report = PicturesMissingReport.After(restored, Code)!;

        Assert.Equal(RestoreWholeCourseWording.KeptWhatWasInTheFolder(Code, KeptWhole), report.KeptFiles);
        foreach (string said in new[] { report.KeptFiles!, report.Title, report.Message, RestoreWholeCourseWording.WhatWasKept(restored, Code)! })
        {
            Assert.DoesNotContain("graph", said, StringComparison.Ordinal);
            Assert.DoesNotContain("cover", said, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void TheCopiedListIsEveryRowOnePerLine()
    {
        var report = new PicturesMissingReport(["Media/unit 2/graph.png", "Media/cover.png", "Media/a/b/c.png"], null);

        Assert.Equal("unit 2/graph.png\r\ncover.png\r\na/b/c.png", report.ListToCopy);
    }

    /// <summary>OK is the dialog's default (Enter) and Copy List is not (the review's LOW 3): read from the dialog's source.</summary>
    [Fact]
    public void OkIsTheDialogsDefaultButton()
    {
        string source = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot,
            "windows-app", "Plantoir", "Views", "PicturesMissingDialog.cs"));
        int start = source.IndexOf("var dialog = new ContentDialog", StringComparison.Ordinal);
        Assert.True(start >= 0, "the dialog is no longer made where this test looks");
        int end = source.IndexOf("};", start, StringComparison.Ordinal);
        string initializer = source[start..end];
        Assert.Contains("CloseButtonText = \"OK\"", initializer);
        Assert.Contains("DefaultButton = ContentDialogButton.Close", initializer);
        Assert.DoesNotContain("ContentDialogButton.Secondary", initializer);
    }

    /// <summary>A guard, green on the base: a restore that found every picture shows no dialog, so the restored alert is as before.</summary>
    [Fact]
    public void ARestoreThatFoundEveryPictureShowsNoDialog()
    {
        var restored = new RestoreSwap.Restored(3, false, KeptWhole, null) { PicturesNotPutBack = [] };

        Assert.Null(PicturesMissingReport.After(restored, Code));
        Assert.Equal(RestoreWholeCourseWording.KeptWhatWasInTheFolder(Code, KeptWhole), RestoreWholeCourseWording.WhatWasKept(restored, Code));
    }
}
