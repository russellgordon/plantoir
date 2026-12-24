using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Plantoir.Core.Scripting;

namespace Plantoir.Core.Assist;

/// <summary>What the store is doing, in words a teacher can read. Mirrors the mac's `AssistModelStore.State`.</summary>
public enum AssistModelStoreState
{
    Missing,
    Downloading,
    Ready,
    Failed,
}

/// <summary>
/// Where the local model lives on this PC, and how it gets here.
///
/// The weights are NOT bundled with the app — a 1–2.5 GB model in every
/// install would have to be downloaded by every teacher on every update,
/// landing on PCs whose teacher never opens the assistant. It is fetched
/// once, into <c>%LOCALAPPDATA%\Plantoir\models</c>, and stays there across
/// app updates. Mirrors the mac's `AssistModelStore.swift`.
/// </summary>
public sealed class AssistModelStore
{
    public AssistModelTier Tier { get; }

    public AssistModelStoreState State { get { lock (_gate) return _state; } }

    /// <summary>How far a download has got — 0 outside <see cref="AssistModelStoreState.Downloading"/>.</summary>
    public double FractionComplete { get { lock (_gate) return _fractionComplete; } }
    public long ReceivedBytes { get { lock (_gate) return _receivedBytes; } }
    public long TotalBytes { get { lock (_gate) return _totalBytes; } }

    /// <summary>Set only in <see cref="AssistModelStoreState.Failed"/>.</summary>
    public string? FailureReason { get { lock (_gate) return _failureReason; } }

    /// <summary>Raised after every state change, so a view can redraw without polling.</summary>
    public event Action? Changed;

    private readonly LocalModel _model;

    /// <summary>
    /// Round everything below (#1096): a download ends on the thread pool and
    /// is stopped from the interface. Never held while a listener is told, a
    /// line is written on the trail, or a file is touched.
    /// </summary>
    private readonly object _gate = new();
    private AssistModelStoreState _state;
    private double _fractionComplete;
    private long _receivedBytes;
    private long _totalBytes;
    private string? _failureReason;

    /// <summary>The download under way, by its own way to be stopped; null when there is none. One that is not this any more changes nothing.</summary>
    private CancellationTokenSource? _cancellation;

    /// <summary>A test's download in place of the real one.</summary>
    internal Func<CancellationToken, Task<bool>>? DownloadsForTests { get; set; }

    /// <summary>A test's act in the instant between a download's end and its being kept.</summary>
    internal Action? BeforeTheEndIsKeptForTests { get; set; }

    /// <summary>The last download begun, over once all it says has been said (for a test).</summary>
    internal Task LatestDownload { get; private set; } = Task.CompletedTask;

    public AssistModelStore(AssistModelTier tier)
    {
        Tier = tier;
        _model = new LocalModel(tier);
        _state = _model.IsInstalled() ? AssistModelStoreState.Ready : AssistModelStoreState.Missing;
    }

    /// <summary>Is the model already here, and the right size?</summary>
    public bool IsReady => _model.IsInstalled();

    /// <summary>
    /// Fetch the weights, reporting progress. Does nothing when they are
    /// already here, or a download is already running — the second call is
    /// what a re-opened Settings window or a second assistant window
    /// produces, and it must find the SAME download in flight, not start a
    /// competing one onto the same file.
    /// </summary>
    public void Download()
    {
        if (IsReady)
        {
            lock (_gate) _state = AssistModelStoreState.Ready;
            Notify();
            return;
        }
        var source = new CancellationTokenSource();
        lock (_gate)
        {
            if (_state == AssistModelStoreState.Downloading) return;
            _cancellation = source;
            _state = AssistModelStoreState.Downloading;
            _fractionComplete = 0;
            _receivedBytes = 0;
            _totalBytes = Tier.DownloadBytes();
            _failureReason = null;
        }
        Notify();

        ActivityTrail.Note(ActivityTrail.Event.AssistantModelDownloadStarted,
            $"started downloading {Tier.DisplayName()} — {Tier.DownloadDescription()}");

        var progress = new Progress<LocalModel.Fetching>(state =>
        {
            lock (_gate)
            {
                if (_cancellation != source) return;
                _receivedBytes = state.Bytes;
                _totalBytes = state.Known ? state.Total : Tier.DownloadBytes();
                _fractionComplete = state.Known ? state.Percent / 100.0 : 0;
            }
            Notify();
        });

        LatestDownload = RunDownload(progress, source);
    }

    private async Task RunDownload(IProgress<LocalModel.Fetching> progress, CancellationTokenSource source)
    {
        // LocalModel.Install catches everything internally, cancellation
        // included, and answers false rather than throwing — so there is
        // nothing here to catch. Whether this is still the download under
        // way is the only way to tell "the teacher stopped it" (Cancel()
        // already handled the state) apart from "it genuinely failed"
        // (report why); asked and answered in one step, so a stop cannot
        // come in between.
        bool installed = DownloadsForTests is { } download
            ? await download(source.Token).ConfigureAwait(false)
            : await _model.Install(progress, source.Token).ConfigureAwait(false);
        BeforeTheEndIsKeptForTests?.Invoke();
        const string didNotFinish = "The download didn’t finish. Check the network and try again.";
        lock (_gate)
        {
            if (_cancellation != source) return;
            _cancellation = null;
            _state = installed ? AssistModelStoreState.Ready : AssistModelStoreState.Failed;
            if (!installed) _failureReason = didNotFinish;
        }

        if (installed)
        {
            ActivityTrail.Note(ActivityTrail.Event.AssistantModelDownloaded,
                $"finished downloading {Tier.DisplayName()} — {Tier.DownloadDescription()}");
        }
        else
        {
            ActivityTrail.Note(ActivityTrail.Event.AssistantModelDownloadFailed,
                $"could not download {Tier.DisplayName()} — {didNotFinish}");
        }
        Notify();
    }

    /// <summary>Stop a download in flight — the teacher closed the window, or pressed Stop.</summary>
    public void Cancel()
    {
        CancellationTokenSource? stopped;
        lock (_gate)
        {
            if (_state != AssistModelStoreState.Downloading) return;
            stopped = _cancellation;
            _cancellation = null;
            _state = AssistModelStoreState.Missing;
        }
        // After the lock: what it wakes may run at once, on this thread.
        stopped?.Cancel();
        ActivityTrail.Note(ActivityTrail.Event.AssistantModelDownloadStopped,
            $"stopped downloading {Tier.DisplayName()}");
        Notify();
    }

    /// <summary>
    /// Why this model cannot be removed right now, in a teacher's words, or
    /// null when it can be. Naming the section rather than saying "not
    /// available" is the same rule <c>AssistActivity</c> follows elsewhere:
    /// somebody told they cannot do a thing needs to know what to close.
    ///
    /// The guard is deliberately about ANY open assistant, not about whether
    /// that window happens to be using this particular rung — mirrors the
    /// mac's `AssistModelLibrary.reasonItCannotBeRemoved`. The window loaded
    /// whatever was chosen when it opened, and the choice can have changed
    /// since; working out which file is genuinely mapped into a running
    /// `llama-server.exe` means tracking state this app does not keep, and
    /// getting it wrong deletes the weights out from under a running engine.
    /// </summary>
    public string? ReasonItCannotBeRemoved()
    {
        if (!IsReady) return null;
        if (AssistActivity.Active is not { } active) return null;
        return $"Close the assistant for {active.CourseCode} Section {active.SectionNumber} " +
               "before removing this.";
    }

    /// <summary>Whether the Remove button should do anything right now.</summary>
    public bool MayRemove()
    {
        if (!IsReady) return false;
        return ReasonItCannotBeRemoved() is null;
    }

    /// <summary>
    /// Delete the weights to get the space back. Does nothing when it is not
    /// allowed, so a stale view cannot remove what the panel says it cannot —
    /// see <see cref="MayRemove"/>.
    /// </summary>
    public void Remove()
    {
        if (!MayRemove()) return;
        Cancel();
        try
        {
            string path = LocalModel.GetModelPath(Tier);
            if (File.Exists(path)) File.Delete(path);
            lock (_gate) _state = AssistModelStoreState.Missing;
            ActivityTrail.Note(ActivityTrail.Event.AssistantModelRemoved,
                $"removed {Tier.DisplayName()} — {Tier.DownloadDescription()} freed");
        }
        catch (Exception error)
        {
            lock (_gate)
            {
                _failureReason = $"Could not remove it: {error.Message}";
                _state = AssistModelStoreState.Failed;
            }
        }
        Notify();
    }

    /// <summary>What this tier takes on disk right now, or null when it is not here.</summary>
    public static long? BytesOnDisk(AssistModelTier tier)
    {
        string path = LocalModel.GetModelPath(tier);
        if (!File.Exists(path)) return null;
        return new FileInfo(path).Length;
    }

    private void Notify() => Changed?.Invoke();
}

/// <summary>
/// One store per rung, for the whole app.
///
/// The bug this exists to stop is a double download: a teacher who presses
/// Download in Settings and then opens the assistant (or vice versa) while
/// it is running must find the SAME download in progress, not a second one
/// racing it onto the same file — the failure mode this project has already
/// paid for once on the mac side. Mirrors `AssistModelStores.swift`.
/// </summary>
public static class AssistModelStores
{
    private static readonly System.Collections.Generic.Dictionary<AssistModelTier, AssistModelStore> Stores = new();
    private static readonly object Gate = new();

    /// <summary>The one store for this rung, made on first use.</summary>
    public static AssistModelStore Store(AssistModelTier tier)
    {
        lock (Gate)
        {
            if (Stores.TryGetValue(tier, out var existing)) return existing;
            var made = new AssistModelStore(tier);
            Stores[tier] = made;
            return made;
        }
    }

    /// <summary>Forget everything, for tests — process-wide state that outlives a test answers the next test's questions.</summary>
    public static void Reset()
    {
        lock (Gate)
        {
            foreach (var store in Stores.Values) store.Cancel();
            Stores.Clear();
        }
    }
}
