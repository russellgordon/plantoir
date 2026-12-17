using Plantoir.Core.Models;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #949 E1d: menuAnswerCases' "a Settings change: plain Undo, enabled (Q-T)",
/// judged by the Edit menu over a real list. The menu's door reads the app's
/// own settings file (<see cref="AppSettings.DefaultPath"/>), so the class
/// points it at a file of its own and runs with the classes that share the
/// process's state.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class EditUndoMenuSettingsStepTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-edit-undo-settings-");
    private readonly string? _pathBefore = AppSettings.PathOverride;

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        AppSettings.PathOverride = _pathBefore;
        AppSettings.Current = AppSettings.Load();
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    /// <summary>
    /// A Settings change made with no folder window open is on the list of
    /// steps with no working folder; with no window in front, Edit ▸ Undo is
    /// plain "Undo", enabled, and names that step. MUST FAIL with the
    /// Settings step judged as another change.
    /// </summary>
    [Fact]
    public async Task ASettingsChangeIsPlainUndoEnabled()
    {
        AppSettings.PathOverride = Path.Combine(_root, "settings.json");
        var settings = new AppSettings();
        settings.Save(AppSettings.PathOverride);
        AppSettings.Current = settings;
        var list = new UndoForThisProcess(Path.Combine(_root, "state"), null);
        settings.StepList = list;

        Assert.True(await settings.ChangeAssistantAsksBeforeChangingAsync(false));

        var menu = new EditUndoMenu(() => null, folder =>
        {
            Assert.Null(folder);
            return list;
        });
        await menu.Refresh();
        UndoMenuItem undo = menu.Shown(new UndoMenuFront(null, null)).Undo;

        Assert.Equal("Undo", undo.Title);
        Assert.True(undo.IsEnabled, "a Settings change is enabled");
        Assert.NotNull(undo.Seq);
    }
}
