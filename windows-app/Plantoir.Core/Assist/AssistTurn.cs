namespace Plantoir.Core.Assist;

/// <summary>
/// One change's turn with a workspace (#1096): taken in plantoir-mcp before
/// the change, and given back exactly once, when its entry in
/// <see cref="UndoHistory"/> is closed or when the call ends, whichever is
/// first. A change that goes on to build a preview does not keep the next one
/// waiting for the build.
/// </summary>
/// <remarks>
/// An object of the call's own, carried by its flow
/// (<see cref="AssistWorkspace.TurnOfTheCall"/>), so what is learned deep
/// inside the change is there for its caller.
/// </remarks>
public sealed class AssistTurn(AssistWorkspace workspace, Action giveBack)
{
    private readonly UndoHistory.Entry? _topBefore = workspace.TopOfTheUndoList;
    private int _givenBack;

    /// <summary>Whether the change changed anything, taken as its entry closed; null while it still has its turn.</summary>
    public bool? ChangedAnything { get; private set; }

    /// <summary>The change has written all it writes: says whether it changed anything, while no other change can, then gives the turn back.</summary>
    internal void TheEntryIsClosed()
    {
        if (ChangedAnything is not null) return;
        ChangedAnything = workspace.TakeWhetherTheCallChangedAnything(_topBefore);
        GiveBack();
    }

    /// <summary>Gives the turn back, once however often it is asked.</summary>
    public void GiveBack()
    {
        if (Interlocked.Exchange(ref _givenBack, 1) == 0) giveBack();
    }
}
