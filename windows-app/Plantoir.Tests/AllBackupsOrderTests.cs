using Plantoir.Core.Models;
using Column = Plantoir.Core.Models.AllBackupsOrder.Column;

namespace Plantoir.Tests;

/// <summary>#491 item 7: All Backups sorts by Course or Made, newest first until a header is pressed (no Size, 785b-7).</summary>
public class AllBackupsOrderTests
{
    private static BackupItem Row(string code, int day) =>
        new BackupItem(code, new DateTime(2026, 9, day, 12, 0, 0), $@"C:\b\{code}_backup_2026-09-{day:00}_120000.zip");

    private static readonly IReadOnlyList<BackupItem> Rows = new[]
    {
        Row("MFM2P", 1), Row("ICS3U", 3), Row("ICS3U", 2), Row("ENG1D", 4),
    };

    private static string[] Order(Column column, bool ascending) =>
        AllBackupsOrder.Sorted(Rows, column, ascending).Select(r => $"{r.CourseCode}/{r.BackedUpAt.Day}").ToArray();

    /// <summary>785b-7: All Backups has no Size column, so it cannot be sorted by size.</summary>
    [Fact]
    public void ThereIsNoSizeColumn() =>
        Assert.Equal(new[] { "Course", "Made" }, Enum.GetNames<Column>());

    [Fact]
    public void ItOpensNewestFirst()
    {
        Assert.Equal((Column.Made, false), AllBackupsOrder.Opening);
        Assert.Equal(new[] { "ENG1D/4", "ICS3U/3", "ICS3U/2", "MFM2P/1" }, Order(Column.Made, false));
    }

    [Fact]
    public void ByCourse_TiesNewestFirst()
    {
        Assert.Equal(new[] { "ENG1D/4", "ICS3U/3", "ICS3U/2", "MFM2P/1" }, Order(Column.Course, true));
        Assert.Equal(new[] { "MFM2P/1", "ICS3U/3", "ICS3U/2", "ENG1D/4" }, Order(Column.Course, false));
    }

    [Fact]
    public void ANewColumnSortsAscending_TheSameOneFlips()
    {
        Assert.Equal((Column.Course, true), AllBackupsOrder.AfterPressing(Column.Course, AllBackupsOrder.Opening));
        Assert.Equal((Column.Made, true), AllBackupsOrder.AfterPressing(Column.Made, AllBackupsOrder.Opening));
        Assert.Equal((Column.Course, false), AllBackupsOrder.AfterPressing(Column.Course, (Column.Course, true)));
    }

    [Fact]
    public void TheSortedHeaderCarriesItsArrow()
    {
        Assert.Equal("Made ▼", AllBackupsOrder.Header("Made", Column.Made, AllBackupsOrder.Opening));
        Assert.Equal("Course ▲", AllBackupsOrder.Header("Course", Column.Course, (Column.Course, true)));
        Assert.Equal("Course", AllBackupsOrder.Header("Course", Column.Course, AllBackupsOrder.Opening));
    }
}
