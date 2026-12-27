using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Plantoir.Core.Models;

/// <summary>
/// A small file another program has open for a moment (a virus scanner, a
/// sync client, an editor, a build's Python, a second Plantoir window,
/// <c>plantoir-mcp</c>): asked again for a short, fixed time, then the truth
/// (#953, #874). On the mac a rename over an open file succeeds; on Windows it
/// is refused while the file is held, so Windows imitates the mac's OUTCOME:
/// the write lands, or it is reported, never lost in silence.
/// </summary>
/// <remarks>
/// <para><b>One bound, not tuned.</b> <see cref="Pauses"/> is the shape
/// first accepted for the add-ons' renames (50, 100, 200, 400 ms, about 0.75 s; #1016's inventory, row 45, "KEEP
/// (bounded)"). When it is spent, the caller is told at once
/// (<see cref="FileInUseException"/>). It is the one bound for the whole app
/// (#1037): a rename that replaces asks again here (<see cref="Replace"/>),
/// one that must keep the system's own refusal through <see cref="WhileHeld"/>,
/// and a removal through <see cref="RemoveAskingAgain"/>. Left apart: the Undo
/// list's own writer, and a lease (<c>LeaseFiles</c>), whose caller must never
/// wait and which is tried again on a thread of its own.</para>
///
/// <para><b>Only a hold is asked again.</b> A sharing or lock violation is a
/// hold. An access-denied RENAME is a hold only when <see cref="IsHeld"/>
/// says so: the target (or the temporary) opened for delete access with full
/// sharing meets a sharing violation, because another program has it open
/// without delete sharing. Access denied there too means a permission (a deny
/// rule, a read-only file), which is said as the system says it and never
/// asked again. The pause is a parameter, so a test drives the bound without
/// sleeping and proves "not a hold" by counting zero pauses.</para>
/// </remarks>
public static class HeldFiles
{
    /// <summary>The pauses between tries: four, about 0.75 s in all.</summary>
    public static readonly IReadOnlyList<int> Pauses = [50, 100, 200, 400];

    /// <summary>The pause the app uses: the thread waits that many milliseconds.</summary>
    public static readonly Action<int> Sleep = milliseconds => Thread.Sleep(milliseconds);   // timed: the pace of tries at a file another program holds

    private static readonly AsyncLocal<Action<int>?> PauseInThisFlow = new();

    /// <summary>
    /// A test's own pause for every held-file call made in its flow (and only
    /// there: an <see cref="AsyncLocal{T}"/>, so a test running beside it is
    /// not touched), for the callers that do not take a pause themselves.
    /// Dispose puts the app's pause back.
    /// </summary>
    internal static IDisposable PausingWith(Action<int> pause)
    {
        var before = PauseInThisFlow.Value;
        PauseInThisFlow.Value = pause;
        return new Restore(() => PauseInThisFlow.Value = before);
    }

    private sealed class Restore(Action undo) : IDisposable
    {
        public void Dispose() => undo();
    }

    /// <summary>
    /// Waits before try <paramref name="attempt"/> is made again; false, at
    /// once, when the bound is spent. For a caller whose own loop reads the file.
    /// </summary>
    internal static bool WaitBeforeTryingAgain(int attempt)
    {
        if (attempt >= Pauses.Count) return false;
        PauseFor(null, Pauses[attempt]);
        return true;
    }

    /// <summary>Whether <paramref name="error"/> is a hold met as a file was opened, before any of it was read.</summary>
    internal static bool IsMetAtOpening(Exception error) =>
        IsSharingViolation(error) && (error.HResult & 0xFFFF) == SharingViolation;

    private static void PauseFor(Action<int>? pause, int milliseconds) =>
        (pause ?? PauseInThisFlow.Value ?? Sleep)(milliseconds);

    private const int SharingViolation = 32;
    private const int LockViolation = 33;

    /// <summary>The words a teacher reads for a held file; the Undo line's own phrase, "is in use by another program".</summary>
    public static string InUseSentence(string fileName) =>
        fileName + " is in use by another program, so it was not changed.";

    /// <summary>
    /// The words for a file that is there and could not be read for another
    /// reason (a deny rule, a cloud provider's refusal): the system's own
    /// words, after the bound, and that nothing was changed.
    /// </summary>
    public static string NotReadSentence(string fileName, string systemWords) =>
        fileName + " could not be read, so it was not changed. Windows said: " + systemWords;

    /// <summary>What a read found: the bytes, nothing there, or a file that is there and could not be read just now.</summary>
    public enum ReadOutcome { Read, NotThere, CouldNotReadNow }

    /// <summary>
    /// A read's answer; <see cref="Data"/> is set only for <see cref="ReadOutcome.Read"/>.
    /// For <see cref="ReadOutcome.CouldNotReadNow"/>, <see cref="SystemWords"/>
    /// is null when another program held the file, else the system's own
    /// sentence for the refusal.
    /// </summary>
    public readonly record struct FileBytes(ReadOutcome Outcome, byte[]? Data, string? SystemWords = null);

    /// <summary>The refusal a caller throws for a read that could not be made: the sentence of the kind it was.</summary>
    public static FileRefusedException Refusal(string path, FileBytes read)
    {
        string name = Path.GetFileName(path);
        return read.SystemWords is null
            ? new FileInUseException(name)
            : new FileRefusedException(name, NotReadSentence(name, read.SystemWords));
    }

    /// <summary>True for a sharing or lock violation, the system's words for "another program has it open".</summary>
    public static bool IsSharingViolation(Exception error) =>
        error is IOException && (error.HResult & unchecked((int)0xFFFF0000)) == unchecked((int)0x80070000)
        && (error.HResult & 0xFFFF) is SharingViolation or LockViolation;

    /// <summary>The system's own sentence for a refusal, without the path .NET puts in its message.</summary>
    public static string SystemWords(Exception error)
    {
        int code = error.HResult;
        if ((code & unchecked((int)0xFFFF0000)) == unchecked((int)0x80070000))
        {
            string said = new System.ComponentModel.Win32Exception(code & 0xFFFF).Message;
            if (!string.IsNullOrWhiteSpace(said) && !said.Contains(":\\", StringComparison.Ordinal)) return said;
        }
        return "The file could not be opened.";
    }

    /// <summary>
    /// Reads a whole file, asking again while it cannot be read. A file that
    /// is not there is <see cref="ReadOutcome.NotThere"/>. A sharing violation
    /// and an ACCESS DENIED on a file that is there are both asked again for
    /// the bound: a build's <c>os.replace</c> leaves the old file
    /// delete-pending for a moment, and an open then gets access denied (#874,
    /// measured: 2 to 8 per run). The probe cannot tell that from a deny rule,
    /// so neither is ever read as "absent" or "unchanged": after the bound it
    /// is <see cref="ReadOutcome.CouldNotReadNow"/>, with the system's words
    /// when the probe sees no other program. Any other refusal of a file that
    /// is there is <see cref="ReadOutcome.CouldNotReadNow"/> at once.
    /// </summary>
    public static FileBytes ReadBytes(string path, Action<int>? pause = null)
    {
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                if (!File.Exists(path)) return new FileBytes(ReadOutcome.NotThere, null);
                return new FileBytes(ReadOutcome.Read, File.ReadAllBytes(path));
            }
            catch (FileNotFoundException) { return new FileBytes(ReadOutcome.NotThere, null); }
            catch (DirectoryNotFoundException) { return new FileBytes(ReadOutcome.NotThere, null); }
            catch (Exception error) when (IsSharingViolation(error) || error is UnauthorizedAccessException)
            {
                if (attempt >= Pauses.Count)
                {
                    bool held = IsSharingViolation(error) || IsHeld(path);
                    return new FileBytes(ReadOutcome.CouldNotReadNow, null, held ? null : SystemWords(error));
                }
                PauseFor(pause, Pauses[attempt]);
            }
            catch (IOException error)
            {
                return new FileBytes(ReadOutcome.CouldNotReadNow, null, SystemWords(error));
            }
        }
    }

    /// <summary>
    /// Runs <paramref name="replace"/> (the one rename of a temporary onto
    /// <paramref name="target"/>), asking again while either file is held.
    /// Still held after the bound: <see cref="FileInUseException"/>, naming
    /// the target. A refusal that is not a hold is thrown at once, unchanged.
    /// The caller removes its temporary on every failure.
    /// </summary>
    public static void Replace(string temporary, string target, Action replace, Action<int>? pause = null)
    {
        for (int attempt = 0; ; attempt++)
        {
            try { replace(); return; }
            catch (Exception error) when (IsSharingViolation(error)
                                          || (error is UnauthorizedAccessException or IOException && (IsHeld(target) || IsHeld(temporary))))
            {
                if (attempt >= Pauses.Count) throw new FileInUseException(Path.GetFileName(target), error);
                PauseFor(pause, Pauses[attempt]);
            }
        }
    }

    /// <summary>
    /// Runs <paramref name="act"/> (a rename, a copy put in place), asking
    /// again while another program holds one of <paramref name="files"/>.
    /// Any other refusal, and a hold that outlasts the bound, is thrown as the
    /// system gave it, so what the caller says of a refusal stays as it was.
    /// </summary>
    public static void WhileHeld(Action act, params string[] files)
    {
        for (int attempt = 0; ; attempt++)
        {
            try { act(); return; }
            catch (Exception error) when (IsAHoldOn(error, files))
            {
                if (!WaitBeforeTryingAgain(attempt)) throw;
            }
        }
    }

    private static bool IsAHoldOn(Exception error, string[] files)
    {
        if (IsSharingViolation(error)) return true;
        if (error is not UnauthorizedAccessException) return false;
        foreach (string file in files)
        {
            if (IsHeld(file)) return true;
        }
        return false;
    }

    /// <summary>
    /// Runs <paramref name="remove"/> (a file or a folder taken away), asking
    /// again for the bound at ANY refusal of the disk's: what is inside a
    /// folder may be the held thing, or still going away from an earlier
    /// removal, and neither can be told by a look at the folder. What still
    /// fails is thrown as the system gave it.
    /// </summary>
    public static void RemoveAskingAgain(Action remove)
    {
        for (int attempt = 0; ; attempt++)
        {
            try { remove(); return; }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                if (!WaitBeforeTryingAgain(attempt)) throw;
            }
        }
    }

    /// <summary>A file's bytes as <see cref="File.ReadAllText(string)"/> gives its text: UTF-8, or what its byte-order mark says.</summary>
    public static string TextOf(byte[] data)
    {
        using var reader = new StreamReader(new MemoryStream(data), detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }

    /// <summary>
    /// A hidden temporary of its own beside <paramref name="path"/>: a leading
    /// dot, a unique part and <c>.tmp</c>, the shape of the build's
    /// <c>_a_private_temporary_beside</c>, so discovery and a section's
    /// fingerprint leave it alone and two writers never share one.
    /// </summary>
    public static string TemporaryBeside(string path) =>
        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!,
                     "." + Path.GetFileName(path) + ".plantoir-" + Guid.NewGuid().ToString("N")[..8] + ".tmp");

    /// <summary>
    /// Gives a temporary Windows' Hidden attribute, so Explorer and a sync
    /// client do not show it while it exists (a leading dot hides nothing on
    /// Windows). Call it after the temporary is written.
    /// </summary>
    public static void Hide(string temporary) =>
        File.SetAttributes(temporary, File.GetAttributes(temporary) | FileAttributes.Hidden);

    /// <summary>
    /// Takes the Hidden attribute off the file a temporary has just become (a
    /// rename keeps the attributes). Best effort: a file another program has
    /// already replaced again carries that program's attributes, not ours.
    /// </summary>
    public static void Unhide(string path)
    {
        try { File.SetAttributes(path, File.GetAttributes(path) & ~FileAttributes.Hidden); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    /// <summary>
    /// Whether another program holds <paramref name="path"/> open without
    /// letting it be replaced: opened for delete access with full sharing, a
    /// sharing violation means held. Access denied, success, or no file means
    /// not held. Off Windows nothing is held this way (a rename over an open
    /// file succeeds there).
    /// </summary>
    public static bool IsHeld(string path)
    {
        if (!OperatingSystem.IsWindows()) return false;
        using SafeFileHandle probe = CreateFileW(path, Delete, ShareAll, IntPtr.Zero, OpenExisting, BackupSemantics, IntPtr.Zero);
        if (!probe.IsInvalid) return false;
        int code = Marshal.GetLastWin32Error();
        return code is SharingViolation or LockViolation;
    }

    /// <summary>
    /// Whether another window or program has the folder
    /// <paramref name="path"/> itself open, as File Explorer has one it shows
    /// and a terminal the one it stands in: opened for listing with NO
    /// sharing, a sharing violation means open. Not <see cref="IsHeld"/>,
    /// which finds only a holder that refuses a delete, and File Explorer's
    /// does not. Access denied, success, or no folder means not open.
    /// </summary>
    internal static bool AFolderIsOpen(string path)
    {
        if (!OperatingSystem.IsWindows()) return false;
        using SafeFileHandle probe = CreateFileW(Plantoir.Core.Undo.UndoLock.LongPath(path), ListDirectory, ShareNone, IntPtr.Zero, OpenExisting, BackupSemantics, IntPtr.Zero);
        if (!probe.IsInvalid) return false;
        return Marshal.GetLastWin32Error() == SharingViolation;
    }

    private const uint ListDirectory = 0x00000001;
    private const uint ShareNone = 0;
    private const uint Delete = 0x00010000;
    private const uint ShareAll = 0x00000007;
    private const uint OpenExisting = 3;
    private const uint BackupSemantics = 0x02000000;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security,
                                                     uint disposition, uint flags, IntPtr template);

}

/// <summary>
/// A file still held by another program after <see cref="HeldFiles.Pauses"/>:
/// nothing was changed. Its <see cref="Exception.Message"/> is the plain
/// sentence a teacher reads (<see cref="HeldFiles.InUseSentence"/>), so a
/// status line that shows the message after "Could not save: " says it truly;
/// its HResult is the system's sharing violation, so
/// <see cref="AgentGuidance.SystemReason"/> gives the system's own sentence
/// for it, never "Access is denied.".
/// </summary>
public sealed class FileInUseException : FileRefusedException
{
    public FileInUseException(string fileName, Exception? inner = null)
        : base(fileName, HeldFiles.InUseSentence(fileName), inner)
    {
        HResult = unchecked((int)0x80070020);
    }
}

/// <summary>
/// A file that is there and could not be read or replaced just now: nothing
/// was changed. Its <see cref="Exception.Message"/> is the plain sentence a
/// teacher reads. <see cref="FileInUseException"/> is the kind where another
/// program held it.
/// </summary>
public class FileRefusedException : IOException
{
    /// <summary>The file's name, without its folder.</summary>
    public string FileName { get; }

    public FileRefusedException(string fileName, string sentence, Exception? inner = null)
        : base(sentence, inner)
    {
        FileName = fileName;
        HResult = unchecked((int)0x80070005);
    }
}
