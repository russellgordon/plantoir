using System.Runtime.InteropServices;

namespace Plantoir.Tests;

/// <summary>
/// #1138: no tool can take a picture of anything but one window named by its
/// handle, and no click lands on anything but that window. Here, what needs no
/// window: the tool builds with the compiler that is part of Windows, and
/// refuses what is not a window. What it does with a window is in
/// Plantoir.UiTests' <c>OneWindowToolUiTests</c>; what its source may hold is
/// in <c>scripts/test_app_recordings_skill.py</c>.
/// </summary>
public sealed class OneWindowToolTests : IDisposable
{
    private readonly string _folder = RunOwnedTempFolders.Create("plantoir-one-window-");

    public void Dispose() { try { Directory.Delete(_folder, recursive: true); } catch { } }

    [DllImport("user32.dll")]
    private static extern IntPtr GetDesktopWindow();

    [Fact]
    public void ItBuildsAsItsFirstLinesSayWithNoWarning() => Assert.True(File.Exists(OneWindowTool.Build(_folder)));

    [Fact]
    public void TheDesktopIsNeverPicturedRecordedOrClicked()
    {
        long desktop = GetDesktopWindow().ToInt64();
        Assert.NotEqual(0, desktop);
        EachRefuses(desktop, $"The handle {desktop} is the desktop or the taskbar, not an app's window.");
    }

    [Fact]
    public void AHandleThatIsNoWindowIsRefused() => EachRefuses(0, "There is no window with the handle 0.");

    private void EachRefuses(long handle, string sentence)
    {
        string tool = OneWindowTool.Build(_folder);
        foreach (string arguments in new[] { $"still out.png {handle}", $"record out.mp4 1 {handle}", $"click {handle} 5 5" })
        {
            var (code, said) = OneWindowTool.Run(tool, arguments, _folder);
            Assert.Equal((arguments, 1, sentence), (arguments, code, said));
        }
        Assert.False(File.Exists(Path.Combine(_folder, "out.png")), "a refused picture left a file");
        Assert.False(File.Exists(Path.Combine(_folder, "out.mp4")), "a refused video left a file");
    }
}
