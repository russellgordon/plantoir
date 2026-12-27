namespace Plantoir.Core.Assist;

/// <summary>
/// How a lease file is read, written and taken away, for both kinds: a
/// course's work lease (<see cref="WorkLease"/>) and an import's
/// (<c>ReferenceStaging</c>). A lease left behind names a live process, so
/// every other program would see the course as in use until that Plantoir
/// closed (the same kind of fault as #1120). Each writing and each removal is
/// told to every open Plantoir (<see cref="LeaseNotice"/>, #1152).
/// </summary>
internal static class LeaseFiles
{
    // ---- Stored properties -----------------------------------------------------------

    /// <summary>What a test may watch, for its own flow of calls only.</summary>
    internal sealed class Seams
    {
        /// <summary>Called with the lease open for reading.</summary>
        internal Action<string>? LeaseIsOpen { get; init; }

        /// <summary>Called with the lease met shut, before it is read again.</summary>
        internal Action<string>? LeaseWasShut { get; init; }

        /// <summary>Called with a new lease in place, before the moment it is claimed from is read (<see cref="WorkLease.Take"/>).</summary>
        internal Action<string>? LeaseIsInPlace { get; init; }

        /// <summary>Called as <see cref="LeaseWatcher"/> begins a look, on the look's own thread.</summary>
        internal Action? ALookBegins { get; init; }

        /// <summary>Called when the tries at taking a refused lease away have ended, however they ended.</summary>
        internal Action? TriesEnded { get; init; }
    }

    internal static readonly AsyncLocal<Seams?> OfATest = new();

    /// <summary>How many more times a refused removal is tried, and the pause before each (a marker's own numbers, <c>ToolchainReadiness.DeleteMarker</c>).</summary>
    private const int MoreTries = 5;
    private static readonly TimeSpan PauseBeforeEach = TimeSpan.FromMilliseconds(200);

    /// <summary>
    /// How many more times a lease met shut is read, at once and with no pause.
    /// Every lease is moved into place whole, so what a look meets shut is one
    /// being moved, which takes about as long as a read does. There is a bound
    /// because another program may keep the file shut (a virus scanner) and the
    /// look may be on the window's thread; it is fifty, far more reads than a
    /// move lasts and still too few for a teacher to notice.
    /// </summary>
    internal const int MoreReads = 50;

    /// <summary>
    /// The leases given back whose file could not be removed yet, by path. A
    /// lease taken again leaves this list as it is written, both under
    /// <see cref="Gate"/>, so a late try never removes one that is held.
    /// </summary>
    private static readonly HashSet<string> StillToRemove = new(StringComparer.OrdinalIgnoreCase);

    private static readonly object Gate = new();

    // ---- Functions -------------------------------------------------------------------

    /// <summary>
    /// A lease's text. The file is shared for DELETE, so a look never stops
    /// its holder giving it back; not for writing, so a look never meets half of
    /// one written in place. One that is shut is read again, up to
    /// <see cref="MoreReads"/> times; still shut, the refusal is the caller's.
    /// </summary>
    internal static string Read(string path)
    {
        for (int reads = 0; ; reads++)
        {
            try { return ReadOnce(path); }
            catch (IOException error) when (reads < MoreReads && IsShut(error))
            {
                OfATest.Value?.LeaseWasShut?.Invoke(path);
                // Not a pause: whoever has the lease shut may need this processor to finish.
                Thread.Yield();
            }
        }
    }

    /// <summary>Whether another program has the file open and shares none of it (ERROR_SHARING_VIOLATION, ERROR_LOCK_VIOLATION).</summary>
    private static bool IsShut(IOException error) => (error.HResult & 0xFFFF) is 32 or 33;

    private static string ReadOnce(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        OfATest.Value?.LeaseIsOpen?.Invoke(path);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary>Writes a lease by <paramref name="write"/>, and calls off any removal of an earlier one at the same path.</summary>
    internal static void Write(string path, Action write)
    {
        lock (Gate)
        {
            StillToRemove.Remove(path);
            write();
        }
        LeaseNotice.Say();
    }

    /// <summary>
    /// Takes a lease away. Where another program has the file open and refuses
    /// it (a virus scanner), it is tried again a few times on a thread of its
    /// own, so the caller, which may be the window's thread holding a lock,
    /// never waits. What still fails stands until this process ends, when the
    /// lease counts for nothing.
    /// </summary>
    internal static void Remove(string path)
    {
        bool gone;
        lock (Gate)
        {
            gone = IsGoneNow(path);
            // Being tried already: those tries see to it.
            if (!gone && !StillToRemove.Add(path)) return;
        }
        if (gone) LeaseNotice.Say();
        else _ = Task.Run(() => TryAgain(path));
    }

    /// <summary>
    /// Puts a held lease's new text in place of its old, in one step. False
    /// when another program has the file open and refuses it; the old text
    /// then stands.
    /// </summary>
    internal static bool Replace(string path, string body)
    {
        if (!PutInPlace(path, body)) return false;
        LeaseNotice.Say();
        return true;
    }

    /// <summary>
    /// Writes a lease's text beside its place and moves it there, so a look
    /// meets all of it or none, never an empty or half-written file. False when
    /// it is refused. Says nothing to the other programs: the caller does.
    /// </summary>
    internal static bool PutInPlace(string path, string body)
    {
        string beside = path + ".writing";
        lock (Gate)
        {
            try
            {
                File.WriteAllText(beside, body);
                File.Move(beside, path, overwrite: true);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                try { File.Delete(beside); }
                catch (Exception left) when (left is IOException or UnauthorizedAccessException) { }
                return false;
            }
        }
        return true;
    }

    /// <summary>Tries a refused writing again off the caller's thread, as often and as far apart as a refused removal.</summary>
    /// <param name="attempt">One try: true when there is no more to do.</param>
    internal static void TryLater(Func<bool> attempt) => _ = Task.Run(async () =>
    {
        for (int tries = 1; tries <= MoreTries; tries++)
        {
            await Task.Delay(PauseBeforeEach).ConfigureAwait(false);   // timed: the pace of tries at a file another program holds
            if (attempt()) return;
        }
    });

    private static async Task TryAgain(string path)
    {
        try
        {
            for (int attempt = 1; attempt <= MoreTries; attempt++)
            {
                await Task.Delay(PauseBeforeEach).ConfigureAwait(false);   // timed: the pace of tries at a file another program holds
                bool gone;
                lock (Gate)
                {
                    if (!StillToRemove.Contains(path)) return;
                    gone = IsGoneNow(path);
                    if (gone || attempt == MoreTries) StillToRemove.Remove(path);
                }
                if (!gone) continue;
                LeaseNotice.Say();
                return;
            }
        }
        finally { OfATest.Value?.TriesEnded?.Invoke(); }
    }

    /// <summary>One try at the removal: true when nothing is there any more.</summary>
    private static bool IsGoneNow(string path)
    {
        try
        {
            File.Delete(path);
            return true;
        }
        catch (DirectoryNotFoundException) { return true; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; }
    }
}
