using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using Plantoir.Core.Undo;

namespace Plantoir.Core.SharedMedia;

/// <summary>
/// The store's lock on Windows (#912 W4): the mac's <c>SharedMediaLock</c>, on
/// <c>.shared-media\.lock</c>. <c>LockFileEx</c> on byte 0, as
/// <see cref="UndoLock"/> takes undo's lock (<c>file-formats.json</c> →
/// <c>sharedMediaStore.layout[".lock"]</c>):
/// <list type="bullet">
/// <item><see cref="Shared(string, bool)"/>: neither <c>LOCKFILE_EXCLUSIVE_LOCK</c> nor
/// <c>LOCKFILE_FAIL_IMMEDIATELY</c>, so a backup, a restore or an Undo list being
/// written is queued by the system behind a sweep and woken by the grant itself,
/// never by a timer; any number of them hold it at once.</item>
/// <item><see cref="ExclusiveIfFree"/>: both flags, so a sweep is answered at once and
/// has the lock only when nobody holds it.</item>
/// <item><see cref="RecordTurn(string)"/> (#912 W7b): byte 1, exclusive and waiting, a
/// backup's turn at this computer's sweep record; it never meets byte 0.</item>
/// </list>
/// The handle is opened by <c>CreateFileW</c> with <c>FILE_FLAG_OVERLAPPED</c> and
/// never wrapped in a <see cref="FileStream"/> (<see cref="UndoLock"/>'s reasons); the
/// OVERLAPPED lives in unmanaged memory until the handle is closed. A byte-range
/// lock belongs to the handle, so a hold may be let go on another thread, and the
/// system lets it go when the holder's process dies. Where the lock file cannot be
/// opened at all, <see cref="Shared(string, bool)"/> goes ahead without a lock and
/// <see cref="ExclusiveIfFree"/> answers null, as the mac does: a sweep there cannot
/// take its lock either, and so never runs. The lock guards one computer's
/// processes from each other; between two computers it is never relied on.
/// </summary>
public sealed class SharedMediaLock : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private const uint GenericRead = 0x80000000;
    private const uint GenericWrite = 0x40000000;
    private const uint ShareAll = 0x1 | 0x2 | 0x4;
    private const uint OpenAlways = 4;
    private const uint FileAttributeNormal = 0x80;
    private const uint FileFlagOverlapped = 0x40000000;
    private const uint LockfileExclusiveLock = 0x2;
    private const uint LockfileFailImmediately = 0x1;
    private const int ErrorIoPending = 997;

    /// <summary>The OVERLAPPED's size and where its event handle sits (x64: 32 and 24).</summary>
    private static readonly int OverlappedSize = (2 * IntPtr.Size) + 8 + IntPtr.Size;
    private static readonly int EventOffset = (2 * IntPtr.Size) + 8;

    private SafeFileHandle? _handle;
    private IntPtr _overlapped;
    private ManualResetEvent? _event;

    // ---- Computed properties -------------------------------------------------------

    /// <summary>True while this hold has the lock; false for a hold that went ahead without one, and after <see cref="Dispose"/>.</summary>
    public bool IsHeld => Volatile.Read(ref _handle) is not null;

    // ---- Initializer ---------------------------------------------------------------

    private SharedMediaLock(SafeFileHandle? handle, IntPtr overlapped, ManualResetEvent? signal)
    {
        _handle = handle;
        _overlapped = overlapped;
        _event = signal;
    }

    // ---- Functions -----------------------------------------------------------------

    /// <summary>
    /// Waits for any sweep to let go, then holds the lock shared. Makes the lock's
    /// folder first unless <paramref name="creatingFolder"/> is false. Where the lock
    /// cannot be opened or asked for, goes ahead without it.
    /// </summary>
    public static SharedMediaLock Shared(string lockPath, bool creatingFolder = true) =>
        Shared(lockPath, whenQueued: null, creatingFolder);

    /// <summary><paramref name="whenQueued"/> is called once the request is queued behind a holder: a test's signal.</summary>
    internal static SharedMediaLock Shared(string lockPath, Action? whenQueued, bool creatingFolder = true)
    {
        if (creatingFolder)
        {
            try
            {
                string folder = Path.GetDirectoryName(Path.GetFullPath(lockPath))!;
                if (Path.GetFileName(folder) == SharedMediaNames.StoreFolder)
                {
                    SharedMediaStore.MakeTheStoreFolder(folder);
                }
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(lockPath))!);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
        SharedMediaLock? held = Take(lockPath, LockfileWaitingShared, whenQueued);
        return held ?? new SharedMediaLock(null, IntPtr.Zero, null);
    }

    /// <summary>The lock held exclusively, or null at once when anybody holds it or it cannot be taken.</summary>
    public static SharedMediaLock? ExclusiveIfFree(string lockPath) =>
        Take(lockPath, LockfileExclusiveLock | LockfileFailImmediately, whenQueued: null);

    /// <summary>
    /// This computer's turn at its own sweep record, from a backup being written (#912
    /// W7b): the mac's <c>exclusiveWaiting(onFolder:)</c>, which a folder cannot carry on
    /// Windows (W4 measured <c>LockFileEx</c> on a folder refused with error 87). So it is
    /// byte 1 of the same lock file, exclusive and WAITING: queued by the system behind
    /// another turn and woken by the grant, never by a timer. Byte 0 is the store's lock
    /// and is never touched, so a turn neither waits for nor holds up a backup's shared
    /// hold or a sweep's exclusive one. Never makes a folder; where the lock file cannot be
    /// opened it goes ahead without a turn, as <see cref="Shared(string, bool)"/> does.
    /// Between two computers it is not relied on.
    /// </summary>
    public static SharedMediaLock RecordTurn(string lockPath) => RecordTurn(lockPath, whenQueued: null);

    /// <summary><paramref name="whenQueued"/> is called once the request is queued behind another turn: a test's signal.</summary>
    internal static SharedMediaLock RecordTurn(string lockPath, Action? whenQueued)
    {
        SharedMediaLock? held = Take(lockPath, LockfileExclusiveLock, whenQueued, RecordByte);
        return held ?? new SharedMediaLock(null, IntPtr.Zero, null);
    }

    /// <summary>Lets the lock go and closes the handle; safe to call twice, from any thread.</summary>
    public void Dispose()
    {
        SafeFileHandle? handle = Interlocked.Exchange(ref _handle, null);
        if (handle is null)
        {
            return;
        }
        try
        {
            _event!.Reset();
            if (!UnlockFileEx(handle, 0, 1, 0, _overlapped) && Marshal.GetLastWin32Error() == ErrorIoPending)
            {
                GetOverlappedResult(handle, _overlapped, out _, true);
            }
        }
        finally
        {
            handle.Dispose();   // closing the handle lets any lock on it go too
            Marshal.FreeHGlobal(_overlapped);
            _overlapped = IntPtr.Zero;
            _event!.Dispose();
            _event = null;
        }
    }

    /// <summary>The flags of a shared hold that waits: neither exclusive nor failing at once.</summary>
    private const uint LockfileWaitingShared = 0;

    /// <summary>The byte <see cref="RecordTurn(string)"/> locks: never byte 0, the store's own.</summary>
    private const uint RecordByte = 1;

    /// <summary>Where the OVERLAPPED's Offset sits: the byte a lock starts at.</summary>
    private static readonly int OffsetOffset = 2 * IntPtr.Size;

    /// <summary>
    /// Opens the lock file and asks for one byte, <paramref name="firstByte"/> (0, the
    /// store's lock, unless it is a record turn), with <paramref name="flags"/>; null when
    /// the file cannot be opened, the request cannot be made, or a request that fails
    /// at once is refused. A request without <c>LOCKFILE_FAIL_IMMEDIATELY</c> waits on
    /// the grant's own event, without a limit.
    /// </summary>
    private static SharedMediaLock? Take(string lockPath, uint flags, Action? whenQueued, uint firstByte = 0)
    {
        SafeFileHandle handle = CreateFileW(UndoLock.LongPath(lockPath), GenericRead | GenericWrite, ShareAll,
                                            IntPtr.Zero, OpenAlways, FileAttributeNormal | FileFlagOverlapped,
                                            IntPtr.Zero);
        if (handle.IsInvalid)
        {
            handle.Dispose();
            return null;
        }
        IntPtr overlapped = Marshal.AllocHGlobal(OverlappedSize);
        var signal = new ManualResetEvent(false);
        bool granted = false;
        try
        {
            Marshal.Copy(new byte[OverlappedSize], 0, overlapped, OverlappedSize);
            Marshal.WriteIntPtr(overlapped, EventOffset, signal.SafeWaitHandle.DangerousGetHandle());
            Marshal.WriteInt32(overlapped, OffsetOffset, unchecked((int)firstByte));
            granted = LockFileEx(handle, flags, 0, 1, 0, overlapped);
            if (!granted && Marshal.GetLastWin32Error() == ErrorIoPending)
            {
                whenQueued?.Invoke();
                granted = GetOverlappedResult(handle, overlapped, out _, true);
            }
            if (granted)
            {
                return new SharedMediaLock(handle, overlapped, signal);
            }
            return null;
        }
        catch (Win32Exception)
        {
            return null;
        }
        finally
        {
            if (!granted)
            {
                handle.Dispose();
                Marshal.FreeHGlobal(overlapped);
                signal.Dispose();
            }
        }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security,
                                                     uint creation, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool LockFileEx(SafeFileHandle file, uint flags, uint reserved, uint lengthLow, uint lengthHigh, IntPtr overlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool UnlockFileEx(SafeFileHandle file, uint reserved, uint lengthLow, uint lengthHigh, IntPtr overlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetOverlappedResult(SafeFileHandle file, IntPtr overlapped, out uint transferred, bool wait);
}
