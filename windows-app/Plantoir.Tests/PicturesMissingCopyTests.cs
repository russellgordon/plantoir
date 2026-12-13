using System.Runtime.InteropServices;
using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// #912 n7w2 (Russell, 2026-12-13 round 11 M4): the missing-pictures dialog is ONE dialog,
/// Copy List copies and leaves it open, OK closes it; when another program holds the
/// clipboard, Copy List tries again for a moment (round 7 Q7) and then SHOWS NOTHING. No
/// exception ever escapes, so Plantoir never closes over a held clipboard.
/// </summary>
public sealed class PicturesMissingCopyTests
{
    // MARK: - Stored properties

    /// <summary>CLIPBRD_E_CANT_OPEN: what Windows throws while another program holds the clipboard.</summary>
    private const int ClipboardCannotOpen = unchecked((int)0x800401D0);

    // MARK: - Computed properties

    private static string DialogSource =>
        File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "PicturesMissingDialog.cs"));

    // MARK: - Functions: the copy

    [Fact]
    public async Task ARefusalTwiceThenACopyIsCopied()
    {
        RefusingClipboard clipboard = new(refusals: 2);

        bool copied = await ClipboardCopy.CopyAsync(clipboard, "unit 2/graph.png");

        Assert.True(copied);
        Assert.Equal(3, clipboard.Tries);
        Assert.Equal("unit 2/graph.png", clipboard.Copied);
    }

    [Fact]
    public async Task AClipboardHeldThroughEveryTryIsReportedNeverThrown()
    {
        RefusingClipboard clipboard = new(refusals: int.MaxValue);

        bool copied = await ClipboardCopy.CopyAsync(clipboard, "unit 2/graph.png");

        Assert.False(copied);
        Assert.Equal(ClipboardCopy.Tries, clipboard.Tries);
        Assert.True(ClipboardCopy.Tries > 1, "a refused copy is tried again");
        Assert.Null(clipboard.Copied);
    }

    [Fact]
    public async Task ACopyThatWorksIsTriedOnce()
    {
        RefusingClipboard clipboard = new(refusals: 0);

        bool copied = await ClipboardCopy.CopyAsync(clipboard, "diagram.png");

        Assert.True(copied);
        Assert.Equal(1, clipboard.Tries);
    }

    // MARK: - Functions: the dialog's shape, read from source (the WinUI app cannot be loaded here)

    /// <summary>
    /// One dialog: Copy List (the secondary button) copies through <see cref="ClipboardCopy"/>
    /// and never closes it; OK is the close button and the default, so Enter and Escape close
    /// it. No second surface of any kind says anything about the copy (round 11 M4).
    /// </summary>
    [Fact]
    public void TheDialogIsOneDialogThatCopiesThroughTheCopyThatNeverThrows()
    {
        string source = DialogSource;
        Assert.Contains("SecondaryButtonText = RestoreWholeCourseWording.CopyListButton", source);
        Assert.Contains("CloseButtonText = AssistWording.MenuDoneButton", source);
        Assert.Contains("DefaultButton = ContentDialogButton.Close", source);
        Assert.Contains("args.Cancel = true;", source);
        Assert.Contains("ClipboardCopy.CopyAsync(", source);
        Assert.Equal(1, Count(source, "new ContentDialog"));
        Assert.Equal(1, Count(source, "Clipboard.SetContent("));
        foreach (string another in new[] { "TeachingTip", "InfoBar", "Flyout", "ShowAsync", "PrimaryButtonText" })
        {
            Assert.DoesNotContain(another, source);
        }
    }

    // MARK: - Functions: helpers

    private static int Count(string text, string part)
    {
        int count = 0;
        int at = text.IndexOf(part, StringComparison.Ordinal);
        while (at >= 0)
        {
            count += 1;
            at = text.IndexOf(part, at + part.Length, StringComparison.Ordinal);
        }
        return count;
    }

    /// <summary>A clipboard that refuses the first <c>refusals</c> tries as Windows does when it is held.</summary>
    private sealed class RefusingClipboard(int refusals) : IClipboardWriter
    {
        public int Tries { get; private set; }
        public string? Copied { get; private set; }

        public void Write(string text)
        {
            Tries += 1;
            if (Tries <= refusals)
            {
                throw new COMException("OpenClipboard Failed", ClipboardCannotOpen);
            }
            Copied = text;
        }
    }
}
