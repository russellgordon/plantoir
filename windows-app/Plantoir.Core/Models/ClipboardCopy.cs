namespace Plantoir.Core.Models;

/// <summary>
/// The one way Copy List's text goes onto the clipboard (#912 n7w2): the app's writer is the
/// WinRT clipboard; a test passes one that refuses. Windows refuses a copy (a
/// <c>COMException</c>, CLIPBRD_E_CANT_OPEN) while another program holds the clipboard open.
/// </summary>
public interface IClipboardWriter
{
    // MARK: - Functions

    /// <summary>Puts <paramref name="text"/> on the clipboard as plain text, or throws.</summary>
    void Write(string text);
}

/// <summary>
/// Copy List's copy (#912 n7w2). A refused copy is tried again a few times, a short gap
/// apart (Russell, 2026-12-12 pm round 7 Q7: "retry for a moment"); a copy that is still
/// refused shows nothing (Russell, 2026-12-13 round 11 M4: "SHOW NOTHING") and is never
/// thrown, so Plantoir never closes over a held clipboard.
/// </summary>
public static class ClipboardCopy
{
    // MARK: - Stored properties

    /// <summary>How many tries in all ("retry for a moment", round 7 Q7).</summary>
    public const int Tries = 5;

    /// <summary>The gap between two tries: five tries take about half a second (round 7 Q7).</summary>
    public static readonly TimeSpan GapBetweenTries = TimeSpan.FromMilliseconds(100);

    // MARK: - Functions

    /// <summary>True when <paramref name="text"/> is on the clipboard. Never throws.</summary>
    public static async Task<bool> CopyAsync(IClipboardWriter writer, string text)
    {
        int tryNumber = 1;
        while (true)
        {
            try
            {
                writer.Write(text);
                return true;
            }
            catch (Exception)
            {
                // Any refusal by the clipboard (the one Windows is known to give is another
                // program holding it open): tried again, and after the last try nothing is said.
                if (tryNumber >= Tries)
                {
                    return false;
                }
            }
            tryNumber += 1;
            // The ruled, intentional pace between tries (round 7 Q7), not a wait for a race.
            await Task.Delay(GapBetweenTries);   // timed: the ruled pace of tries at a clipboard another program holds
        }
    }
}
