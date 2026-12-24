using System.ComponentModel;
using System.Diagnostics;
using Plantoir.Core.Models;

namespace Plantoir.Core.Assist;

/// <summary>
/// Says when what ANOTHER program holds in a working folder can have changed
/// (#1152; the mac's <c>LeaseWatcher</c>): an outside assistant's deploy, or
/// one set for later, begins or ends, and what it greys greys and comes back
/// with the window still in front.
/// </summary>
/// <remarks>
/// <para>It holds no answer of its own. <see cref="Changed"/> means "ask
/// again", and whoever draws reads the leases as before
/// (<see cref="CourseActivity.IsBeingDeployed"/>), so the two cannot
/// disagree. It is raised at every look, never only for a difference: a page
/// may have drawn a lease between two looks that both missed it, and its
/// button would stay grey.</para>
///
/// <para>Two events, no clock. A lease file made, written or taken away in
/// <c>courses\.internal\activity</c>; and the end of a process that holds one,
/// since a program that was ended leaves its file behind and nothing in the
/// folder changes. The watch is on <c>courses</c> with what is inside it, for
/// files named <c>*.lease</c> only: the folders below may not exist yet, and
/// are never made here.</para>
///
/// <para>A folder that cannot be watched, and a process this account may not
/// open, leave what there was before: a window coming to the front looks again
/// (<see cref="LookAgain"/>).</para>
/// </remarks>
public static class LeaseWatcher
{
    // ---- Stored properties -----------------------------------------------------------

    /// <summary>
    /// What another program holds can have changed, in one of the folders
    /// watched. Raised on a pool thread: a subscriber goes to its own.
    /// Static: a subscriber lets go on close.
    /// </summary>
    public static event Action? Changed;

    private static readonly object Gate = new();

    /// <summary>One watch for each working folder shown, however many windows show it. Under <see cref="Gate"/>.</summary>
    private static readonly List<FolderWatch> Watches = new();

    // ---- Functions -------------------------------------------------------------------

    /// <summary>Watches a working folder until the answer is disposed. The first look is made at once, off the caller's thread, and says so.</summary>
    public static IDisposable Watch(string workingFolder)
    {
        FolderWatch? watch = null;
        lock (Gate)
        {
            foreach (FolderWatch one in Watches)
            {
                if (WorkingFolder.IsTheSame(one.WorkingFolderPath, workingFolder)) watch = one;
            }
            if (watch is null)
            {
                watch = new FolderWatch(workingFolder);
                Watches.Add(watch);
            }
            watch.Windows += 1;
        }
        watch.LookSoon();
        return new Hold(watch);
    }

    /// <summary>A window came to the front: every folder is looked at again, and one that could not be watched is tried again.</summary>
    public static void LookAgain()
    {
        List<FolderWatch> watches;
        lock (Gate) watches = new List<FolderWatch>(Watches);
        foreach (FolderWatch watch in watches) watch.LookSoon();
    }

    private static void Raise()
    {
        foreach (Delegate subscriber in Changed?.GetInvocationList() ?? Array.Empty<Delegate>())
        {
            // One subscriber's fault must not stop the watch, nor keep the others from hearing.
            try { ((Action)subscriber)(); } catch { }
        }
    }

    // ---- Types -----------------------------------------------------------------------

    /// <summary>One window's interest in one folder: the last to go stops the watch.</summary>
    private sealed class Hold(FolderWatch watch) : IDisposable
    {
        private bool _done;

        public void Dispose()
        {
            lock (Gate)
            {
                if (_done) return;
                _done = true;
                watch.Windows -= 1;
                if (watch.Windows > 0) return;
                Watches.Remove(watch);
            }
            watch.Stop();
        }
    }

    private sealed class FolderWatch(string workingFolder)
    {
        // ---- Stored properties -------------------------------------------------------

        public string WorkingFolderPath { get; } = workingFolder;

        /// <summary>How many windows show the folder. Under <see cref="Gate"/>.</summary>
        public int Windows;

        /// <summary>Holds everything below.</summary>
        private readonly object _own = new();

        private FileSystemWatcher? _files;

        /// <summary>The programs holding a lease here, by process id, each followed to its end.</summary>
        private readonly Dictionary<int, Process> _holders = new();

        private bool _stopped;

        // ---- Functions ---------------------------------------------------------------

        /// <summary>Looks on a pool thread: neither a window nor the watcher's own thread waits for a disk.</summary>
        public void LookSoon() => _ = Task.Run(Look);

        public void Stop()
        {
            lock (_own)
            {
                _stopped = true;
                _files?.Dispose();
                _files = null;
                foreach (Process holder in _holders.Values) holder.Dispose();
                _holders.Clear();
            }
        }

        private void Look()
        {
            lock (_own)
            {
                if (_stopped) return;
                // Watched before it is read, so a lease taken in between is seen by one or the other.
                WatchTheFiles();
                FollowTheHolders();
            }
            Raise();
        }

        private void WatchTheFiles()
        {
            if (_files is not null) return;
            FileSystemWatcher? files = null;
            try
            {
                files = new FileSystemWatcher(Workspace.CoursesDirectory(WorkingFolderPath), "*.lease")
                {
                    IncludeSubdirectories = true,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size,
                };
                files.Created += (_, _) => LookSoon();
                files.Changed += (_, _) => LookSoon();
                files.Deleted += (_, _) => LookSoon();
                files.Renamed += (_, _) => LookSoon();
                files.Error += TheWatchFailed;
                files.EnableRaisingEvents = true;
                _files = files;
            }
            catch (Exception error) when (error is IOException or ArgumentException or UnauthorizedAccessException or Win32Exception)
            {
                files?.Dispose();
            }
        }

        /// <summary>
        /// Too much changed at once to be told of each file: the watch goes on,
        /// and the leases are looked at. Any other failure ended the watch (the
        /// folder went away): it is begun again when a window next comes to the
        /// front, never at once, or a drive that cannot be watched would be
        /// tried for ever.
        /// </summary>
        private void TheWatchFailed(object sender, ErrorEventArgs args)
        {
            if (args.GetException() is InternalBufferOverflowException)
            {
                LookSoon();
                return;
            }
            _ = Task.Run(() =>
            {
                lock (_own)
                {
                    if (!ReferenceEquals(sender, _files)) return;
                    _files?.Dispose();
                    _files = null;
                }
                Raise();
            });
        }

        /// <summary>Follows each live holder to its end, and lets go of those that hold nothing now.</summary>
        private void FollowTheHolders()
        {
            var holding = new HashSet<int>();
            foreach (WorkLease.Other lease in WorkLease.LiveLeasesOfOthers(WorkingFolderPath)) holding.Add(lease.Pid);
            foreach (int followed in new List<int>(_holders.Keys))
            {
                // An ended one goes too: its number may be another program's by now.
                if (holding.Contains(followed) && !HasEnded(_holders[followed])) continue;
                _holders[followed].Dispose();
                _holders.Remove(followed);
            }
            foreach (int holder in holding)
            {
                if (!_holders.ContainsKey(holder)) Follow(holder);
            }
        }

        private void Follow(int processId)
        {
            Process? holder = null;
            try
            {
                holder = Process.GetProcessById(processId);
                holder.Exited += (_, _) => LookSoon();
                // Said at once for one that has ended already.
                holder.EnableRaisingEvents = true;
                _holders[processId] = holder;
            }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException or Win32Exception)
            {
                // It ended meanwhile, which whoever asks next reads for itself,
                // or it is another account's and cannot be followed.
                holder?.Dispose();
            }
        }

        private static bool HasEnded(Process process)
        {
            try { return process.HasExited; }
            catch (Exception error) when (error is InvalidOperationException or Win32Exception) { return true; }
        }
    }
}
