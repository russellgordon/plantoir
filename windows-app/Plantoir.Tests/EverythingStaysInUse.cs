using Plantoir.Core.Assist;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// The door of <c>startOfYear.leftPartWayCases</c>, for a step made to fail
/// (#1068): <c>fileInUseAtSwap</c> held open by a real holder as it is swapped
/// in, <c>putBackFailsAt</c>'s put-back refused, and, with
/// <c>everythingStaysInUse</c>, that page held open too, so Plantoir's own
/// tries are refused until <see cref="LetGo"/>. A holder shares reading and
/// writing but not delete, so a page can be read and never replaced. A page
/// the step makes has nothing to hold until it is there: its name is refused as
/// one in use, and the one of <c>putBackFailsAt</c> is held once it is made,
/// so it cannot be taken away again. A file the step took away is not there to
/// hold when its put-back is refused: its name is refused from then on instead.
/// </summary>
internal sealed class EverythingStaysInUse : IDisposable
{
    // ---- Stored properties -----------------------------------------------------------

    /// <summary>Tries that do not make a test wait three seconds.</summary>
    internal static readonly SavePatience Brief = new(TimeSpan.FromMilliseconds(60), TimeSpan.FromMilliseconds(10));

    private readonly Dictionary<string, FileStream> _holders = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<int, string> _swapped = [];
    private readonly HashSet<string> _madeByTheStep = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _namesInUse = new(StringComparer.OrdinalIgnoreCase);
    private bool _isLetGo;

    internal UndoSeams Seams { get; }

    // ---- Initializer -----------------------------------------------------------------

    /// <param name="anotherProgramSaves">Called for each page as its new content goes in, as another program's save would come.</param>
    /// <param name="asThePutBackFails">Called when the put-back is refused.</param>
    internal EverythingStaysInUse(int? fileInUseAtSwap, int? putBackFailsAt, bool everythingStaysInUse = true,
                                  Action<int, string>? anotherProgramSaves = null, Action? asThePutBackFails = null) => Seams = new UndoSeams
    {
        BeforeEachSwap = (index, fullPath) =>
        {
            _swapped[index] = fullPath;
            if (_isLetGo) return;
            if (!File.Exists(fullPath)) _madeByTheStep.Add(fullPath);
            if (index != fileInUseAtSwap) return;
            if (File.Exists(fullPath)) Hold(fullPath); else _namesInUse.Add(Path.GetFileName(fullPath));
            if (everythingStaysInUse && putBackFailsAt is { } first && _swapped.TryGetValue(first, out string? made)
                && _madeByTheStep.Contains(made) && File.Exists(made)) Hold(made);
        },
        // 32: a sharing violation.
        RenameAnswers = (_, onto) => !_isLetGo && _namesInUse.Contains(Path.GetFileName(onto)) ? 32 : null,
        BetweenKeepingAndRenaming = anotherProgramSaves,
        PutBackFailsAt = index =>
        {
            if (_isLetGo || index != putBackFailsAt) return false;
            if (everythingStaysInUse && _swapped.TryGetValue(index, out string? page))
            {
                if (File.Exists(page)) Hold(page); else _namesInUse.Add(Path.GetFileName(page));
            }
            asThePutBackFails?.Invoke();
            return true;
        },
    };

    // ---- Functions -------------------------------------------------------------------

    private void Hold(string fullPath)
    {
        if (!_isLetGo && !_holders.ContainsKey(fullPath))
            _holders[fullPath] = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
    }

    /// <summary>Nothing is in use any more, and nothing will be.</summary>
    internal void LetGo()
    {
        _isLetGo = true;
        foreach (FileStream holder in _holders.Values) holder.Dispose();
        _holders.Clear();
    }

    public void Dispose() => LetGo();
}
