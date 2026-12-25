namespace Plantoir.Core.Assist;

/// <summary>
/// How the table of a hide left part way was left at Deploy
/// (<c>shared-rules.json</c> → <c>classesDatedLater.leftPartWay</c>, ruling
/// 228.2). As it is by default, Put Everything Back or Not Now: nothing is deployed.
/// </summary>
/// <param name="IsFinished">Finish worked: every unticked class is hidden.</param>
/// <param name="PutBackElsewhere">Finish found every page put back by another window: what to say, with Try Again.</param>
public readonly record struct TheRestAtDeploy(bool IsFinished, SaveThatStopped? PutBackElsewhere = null);

/// <summary>
/// A deploy that waits for the classes unticked at it (#1068, rulings 227.2
/// and 228.2): it goes on or it is cancelled, once, whichever comes first. The
/// teacher's answer and the window closing under the question may come
/// together, on two threads.
/// </summary>
/// <param name="whenCancelled">Called once, for a deploy that was cancelled: the activity record's line.</param>
public sealed class DeployThatWaits(Action whenCancelled)
{
    // ---- Stored properties -----------------------------------------------------------

    private readonly object _guard = new();
    private bool _isAnswered;
    private Action? _takeBack;

    // ---- Functions -------------------------------------------------------------------

    /// <summary>From now on a cancel takes back the hide: every class is hidden, and the front page could not follow.</summary>
    public void TakesBackTheHide(Action takeBack)
    {
        lock (_guard) _takeBack = takeBack;
    }

    /// <summary>From now on a cancel leaves the pages as they are: a class was published again meanwhile, by somebody else.</summary>
    public void LeavesTheHide()
    {
        lock (_guard) _takeBack = null;
    }

    /// <summary>Every unticked class is hidden and the front page has followed. False when the deploy was cancelled first.</summary>
    public bool GoesOn()
    {
        lock (_guard)
        {
            if (_isAnswered) return false;
            _isAnswered = true;
            _takeBack = null;   // it stays hidden
            return true;
        }
    }

    /// <summary>
    /// Nothing is deployed. Nothing at all once the deploy goes on. The hide is
    /// taken back inside the lock, so a window that closes meanwhile, and
    /// Plantoir with it, waits until the pages are as they were.
    /// </summary>
    public void Cancel()
    {
        lock (_guard)
        {
            Action? takeBack = _takeBack;
            _takeBack = null;
            bool isFirst = !_isAnswered;
            _isAnswered = true;
            try { takeBack?.Invoke(); }
            finally { if (isFirst) whenCancelled(); }
        }
    }
}

/// <summary>
/// The deploys that wait for an answer in one window: a second section's
/// question can come while the first section's hide is still at work. Used on
/// the window's own thread.
/// </summary>
public sealed class DeploysThatWait
{
    // ---- Stored properties -----------------------------------------------------------

    private readonly List<DeployThatWaits> _waiting = [];

    // ---- Functions -------------------------------------------------------------------

    public void Add(DeployThatWaits deploy) => _waiting.Add(deploy);

    /// <summary>That one is answered; any other waits on.</summary>
    public void Remove(DeployThatWaits deploy) => _waiting.Remove(deploy);

    /// <summary>The window closes: each is cancelled, whatever became of the one before it.</summary>
    /// <param name="failed">Told of one that could not be.</param>
    public void CancelAll(Action<Exception> failed)
    {
        foreach (DeployThatWaits deploy in _waiting.ToList())
        {
            try { deploy.Cancel(); }
            catch (Exception error) { failed(error); }
        }
    }
}
