using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>Which folds of the sidebar are the teacher's, and which are WinUI's own and undone (#1164).</summary>
public sealed class SidebarFoldTests
{
    private static readonly DateTime Now = new(2026, 12, 26, 9, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime AMomentLater = Now.AddMilliseconds(200);

    [Fact]
    public void AClickOrTheLeftArrowJustBeforeMakesItTheTeachers()
    {
        var clicked = new SidebarFold();
        clicked.NoteAClick(Now);
        Assert.True(clicked.IsTheTeachers(AMomentLater));
        Assert.False(clicked.IsTheTeachers(Now.AddSeconds(2)));

        var byKey = new SidebarFold();
        byKey.NoteAKey(isLeftArrow: true, Now);
        Assert.True(byKey.IsTheTeachers(AMomentLater));
    }

    [Fact]
    public void AnyOtherKeyJustBeforeDoesNot()
    {
        var fold = new SidebarFold();
        Assert.False(fold.IsTheTeachers(Now));
        fold.NoteAKey(isLeftArrow: false, Now);
        Assert.False(fold.IsTheTeachers(AMomentLater));
    }
}
