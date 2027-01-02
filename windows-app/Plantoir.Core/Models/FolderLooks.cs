namespace Plantoir.Core.Models;

/// <summary>Looks whose question is answered yes or no; one that cannot be asked is a no.</summary>
public sealed class FolderLooks(Func<string, bool> question) : DiskLooks<bool>(question, whenItCannotBeAsked: false);

/// <summary>
/// One question asked of folders on the disk, with the last answer for each
/// kept for the whole app (#986; the mac's <c>DeployFolderLooks</c>).
/// </summary>
/// <remarks>
/// The disk is never asked on the caller's thread: a network drive that has
/// stopped answering can hold the question for half a minute. Meanwhile the
/// last answer stands. One look at a folder runs at a time, however often it
/// is asked about. Any thread may call any member.
/// </remarks>
public class DiskLooks<T>(Func<string, T> question, T whenItCannotBeAsked) where T : struct
{
    private readonly object _lock = new();
    private readonly Dictionary<string, T> _answers = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Task<T>> _underWay = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Folders asked about again while a look was running. That look may have
    /// started before the drive came back, so another follows it.
    /// </summary>
    private readonly HashSet<string> _askedAgain = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>An answer that differs from the last one has arrived. Raised on a thread of its own, never the window's.</summary>
    public event Action? Changed;

    /// <summary>The last answer for a folder, or null before the first.</summary>
    public T? Answer(string path)
    {
        lock (_lock) return _answers.TryGetValue(path, out T answer) ? answer : null;
    }

    /// <summary>Looks at a folder again and returns at once; the task ends with the answer.</summary>
    public Task<T> Look(string path)
    {
        lock (_lock)
        {
            if (_underWay.TryGetValue(path, out Task<T>? running))
            {
                _askedAgain.Add(path);
                return running;
            }
            Task<T> look = Task.Factory.StartNew(() => AskUntilNobodyAsksAgain(path), CancellationToken.None,
                                                    TaskCreationOptions.LongRunning, TaskScheduler.Default);
            _underWay[path] = look;
            return look;
        }
    }

    private T AskUntilNobodyAsksAgain(string path)
    {
        while (true)
        {
            T answer;
            try { answer = question(path); }
            catch { answer = whenItCannotBeAsked; }
            bool isNews;
            lock (_lock)
            {
                // The last test of _askedAgain and the end of the look are one
                // step, so no question can fall between them.
                if (_askedAgain.Remove(path)) continue;
                _underWay.Remove(path);
                isNews = !_answers.TryGetValue(path, out T last) || !EqualityComparer<T>.Default.Equals(last, answer);
                _answers[path] = answer;
            }
            if (isNews) Changed?.Invoke();
            return answer;
        }
    }
}
