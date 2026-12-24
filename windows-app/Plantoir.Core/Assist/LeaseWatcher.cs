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
/// <para><see cref="Changed"/> means "ask again". Most of what is drawn then
/// reads the leases for itself (<see cref="CourseActivity.IsBeingDeployed"/>);
/// Deploy asks <see cref="HoldOn"/>, which answers from the last look, so no
/// window's thread waits for a disk (#828). Changed is raised at every look,
/// never only for a difference: a page may have drawn a lease between two looks
/// that both missed it, and its button would stay grey.</para>
///
/// <para>Two events, no clock. The notice every program gives once it has
/// written or taken away a lease (<see cref="LeaseNotice"/>), heard once for
/// all the folders shown, each of which is then looked at; and the end of a
/// process that holds a lease, since a program that was ended leaves its file
/// behind and gives no notice.</para>
///
/// <para>NOTHING IN THE TEACHER'S FOLDER IS HELD OPEN between two looks. A
/// watch on <c>courses</c> would be the plain way, and Windows would then
/// refuse to rename or move the working folder, or any folder above it, for as
/// long as a window showed it.</para>
///
/// <para>A notice that cannot be listened for, one given under another account,
/// and a process this account may not open, leave what there was before: a
/// window coming to the front looks again (<see cref="LookAgain"/>).</para>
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

    /// <summary>Never held while a working folder is read: a window opening or closing takes it.</summary>
    private static readonly object Gate = new();

    /// <summary>One watch for each working folder shown, however many windows show it. Under <see cref="Gate"/>.</summary>
    private static readonly List<FolderWatch> Watches = new();

    /// <summary>The watch for the notice, in Plantoir's own folder; there while any folder is shown. Under <see cref="Gate"/>.</summary>
    private static FileSystemWatcher? _notices;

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

    /// <summary>A window came to the front: every folder is looked at again, and the notice listened for again if that had failed.</summary>
    public static void LookAgain()
    {
        List<FolderWatch> watches;
        lock (Gate) watches = new List<FolderWatch>(Watches);
        foreach (FolderWatch watch in watches) watch.LookSoon();
    }

    /// <summary>
    /// What another program holds of a course that would turn a press of Deploy
    /// away, by the last look at the folder (#828; the mac's
    /// <c>LeaseWatcher.holding</c>). Nothing for a folder no window shows, and
    /// before its first look has ended: the press asks the leases again itself.
    /// </summary>
    /// <param name="section">The section whose Deploy it is; null asks about the whole course.</param>
    public static DeployHold HoldOn(string workingFolder, string courseCode, int? section = null)
    {
        List<FolderWatch> watches;
        lock (Gate) watches = new List<FolderWatch>(Watches);
        FolderWatch? watch = watches.Find(one => WorkingFolder.IsTheSame(one.WorkingFolderPath, workingFolder));
        return watch is null
            ? DeployHold.Nothing
            : DeployHolds.Of(courseCode, watch.HeldByOthers, processId => WindowServers.Find(processId) is not null, section);
    }

    /// <summary>Begins listening for the notice, unless it is listened for already or no folder is shown any more.</summary>
    private static void ListenForTheNotice()
    {
        lock (Gate)
        {
            if (Watches.Count == 0) return;
            FileSystemWatcher? notices = null;
            try
            {
                // Each time: a file somebody removed is there again for the next notice.
                LeaseNotice.MakeItsFile();
                if (_notices is not null) return;
                notices = new FileSystemWatcher(LeaseNotice.Folder, LeaseNotice.FileName) { NotifyFilter = NotifyFilters.LastWrite };
                notices.Changed += (_, _) => LookAgain();
                notices.Error += ListeningFailed;
                notices.EnableRaisingEvents = true;
                _notices = notices;
            }
            catch (Exception error) when (error is IOException or ArgumentException or UnauthorizedAccessException or Win32Exception)
            {
                notices?.Dispose();
            }
        }
    }

    /// <summary>
    /// Too many notices at once to be told of each: the listening goes on, and
    /// the leases are looked at. Any other failure ended it (the folder went
    /// away): it is begun again when a window next comes to the front, never at
    /// once, or a folder that cannot be watched would be tried for ever.
    /// </summary>
    private static void ListeningFailed(object sender, ErrorEventArgs args)
    {
        if (args.GetException() is InternalBufferOverflowException)
        {
            LookAgain();
            return;
        }
        lock (Gate)
        {
            if (!ReferenceEquals(sender, _notices)) return;
            _notices?.Dispose();
            _notices = null;
        }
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
                if (Watches.Count == 0)
                {
                    _notices?.Dispose();
                    _notices = null;
                }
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

        /// <summary>Holds everything below. Never held while the folder is read: <see cref="Stop"/> takes it on a window's thread, and a drive may be slow to answer.</summary>
        private readonly object _own = new();

        /// <summary>The programs holding a lease here, by process id, each followed to its end.</summary>
        private readonly Dictionary<int, Process> _holders = new();

        /// <summary>The live leases of other programs by the last look that could read them; replaced whole, never changed.</summary>
        private volatile IReadOnlyList<WorkLease.Other> _heldByOthers = Array.Empty<WorkLease.Other>();

        private bool _looking;

        /// <summary>Asked for since the look under way began: one more look answers all of them.</summary>
        private bool _lookOnceMore;

        private bool _stopped;

        // ---- Computed properties -----------------------------------------------------

        public IReadOnlyList<WorkLease.Other> HeldByOthers => _heldByOthers;

        // ---- Functions ---------------------------------------------------------------

        /// <summary>Looks on a pool thread, one look at a time: neither a window nor whoever gave the notice waits for a disk.</summary>
        public void LookSoon()
        {
            lock (_own)
            {
                if (_stopped) return;
                if (_looking)
                {
                    _lookOnceMore = true;
                    return;
                }
                _looking = true;
            }
            _ = Task.Run(LookUntilNothingIsNew);
        }

        public void Stop()
        {
            lock (_own)
            {
                _stopped = true;
                foreach (Process holder in _holders.Values) holder.Dispose();
                _holders.Clear();
            }
        }

        private void LookUntilNothingIsNew()
        {
            while (true)
            {
                // A fault nobody foresaw costs one look, never every later one of this folder.
                try { Look(); } catch { }
                lock (_own)
                {
                    if (_stopped || !_lookOnceMore)
                    {
                        _looking = false;
                        return;
                    }
                    _lookOnceMore = false;
                }
            }
        }

        private void Look()
        {
            LeaseFiles.OfATest.Value?.ALookBegins?.Invoke();
            // Listened for before the leases are read, so one taken in between is seen by one or the other.
            ListenForTheNotice();
            IReadOnlyList<WorkLease.Other>? held = WhatOthersHold();
            lock (_own)
            {
                if (_stopped) return;
                if (held is not null)
                {
                    _heldByOthers = held;
                    var holding = new HashSet<int>();
                    foreach (WorkLease.Other lease in held) holding.Add(lease.Pid);
                    FollowTheHolders(holding);
                }
            }
            Raise();
        }

        /// <summary>The live leases other programs have here; null when the folder could not be read to the end.</summary>
        private IReadOnlyList<WorkLease.Other>? WhatOthersHold()
        {
            try { return WorkLease.LiveLeasesOfOthers(WorkingFolderPath); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
        }

        /// <summary>Follows each live holder to its end, and lets go of those that hold nothing now. Under <see cref="_own"/>.</summary>
        private void FollowTheHolders(HashSet<int> holding)
        {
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
                // On another thread: .NET raises this holding the Process's own lock, and
                // LookSoon takes _own, which Stop and FollowTheHolders hold as they
                // dispose of a Process. Taken in both orders, the two would wait for
                // each other for ever, and a window coming to the front with them.
                holder.Exited += (_, _) => Task.Run(LookSoon);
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
