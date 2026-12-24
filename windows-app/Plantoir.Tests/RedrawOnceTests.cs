using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>#1152: a burst of changes is one redraw, and a change during a redraw is another.</summary>
public sealed class RedrawOnceTests
{
    private readonly Queue<Action> _window = new();
    private int _drawn;

    [Fact]
    public void SeveralAskedForAtOnceAreOneAndALaterOneIsAnother()
    {
        var redraw = new RedrawOnce(work => { _window.Enqueue(work); return true; }, () => _drawn++);
        for (int change = 0; change < 5; change++) redraw.Ask();
        Assert.Single(_window);
        _window.Dequeue()();
        Assert.Equal(1, _drawn);

        redraw.Ask();
        Assert.Single(_window);
    }

    [Fact]
    public void AChangeDuringTheRedrawIsDrawnToo()
    {
        RedrawOnce? redraw = null;
        redraw = new RedrawOnce(work => { _window.Enqueue(work); return true; }, () => { if (_drawn++ == 0) redraw!.Ask(); });
        redraw.Ask();
        _window.Dequeue()();
        Assert.Single(_window);
    }

    [Fact]
    public void OneTheWindowRefusedDoesNotKeepTheNextFromBeingQueued()
    {
        bool takes = false;
        var redraw = new RedrawOnce(work => { if (takes) _window.Enqueue(work); return takes; }, () => _drawn++);
        redraw.Ask();
        takes = true;
        redraw.Ask();
        Assert.Single(_window);
    }
}
