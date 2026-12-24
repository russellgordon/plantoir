using System.Runtime.CompilerServices;
using Plantoir.Core.SharedMedia;

namespace Plantoir.Tests;

/// <summary>
/// Every saved copy prunes, and every pruning starts a sweep of the shared Media store on a
/// thread-pool thread that nothing awaits (#912 W14). In the suite, a sweep started by a test
/// that does not watch for it ran on after that test, holding its scratch folder's files while
/// the next test removed the folder. So in this assembly only, a door starts a sweep only for a
/// test that watches (<see cref="SharedMediaSweeping.Watching"/>), and that test awaits it.
/// Runs before any test, as <see cref="TestTrailRedirect"/> does.
/// </summary>
internal static class TestSweepsOnlyWhenWatched
{
    [ModuleInitializer]
    internal static void OnlyWhenWatched()
    {
        SharedMediaSweeping.OnlyWhenWatched = true;
        // As the sweeps: a copy saved by a test starts no space pass unless the test watches (#1063).
        Plantoir.Core.Models.BackupSpaceKeeper.OnlyWhenWatched = true;
    }
}
