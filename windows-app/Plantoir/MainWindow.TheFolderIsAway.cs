using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Plantoir.Core.Models;
using Plantoir.Services;
using Plantoir.Views;

namespace Plantoir;

/// <summary>
/// A command that needs the working folder asks for it first (#1068, ruling
/// 225.5; <c>shared-rules.json</c> → <c>aCommandWhileTheFolderIsAway</c>): this
/// window's <see cref="WorkingFolderDoor"/>. The menu bar asks in
/// <see cref="Invoke"/>, a row's menu in the sidebar's <c>Selecting</c>, and
/// each button in its own click.
/// </summary>
public sealed partial class MainWindow
{
    private WorkingFolderDoor? _folderDoor;

    /// <summary>The commands chosen while the disk is being asked: each runs once, in turn, when it has answered.</summary>
    private CommandsWaitingForTheFolder? _commandsWaiting;

    /// <summary>Whether the folder is there now, having said so when it is not. Asked again by a command whose reading found nothing, before it says so.</summary>
    internal Task<WhereTheFolderIs> AskForTheFolderAsync() =>
        (_folderDoor ??= new WorkingFolderDoor(() => IsClosed ? null : Workspace.WorkspacePath, LookAtTheFolderAsync,
                                               SayTheFolderIsAway, LetTheGreyingSeeTheDrive)).AskAsync();

#if DEBUG
    /// <summary>The UI test's: every asking of the disk is answered only once this file exists (#770). Set as the app starts.</summary>
    public static string? TheDisksAnswerHoldsForTestsUntil { get; set; }

    private static async Task<FolderThatIsAway?> LookAtTheFolderAsync(string folder)
    {
        await Task.Run(() => LinksChecklistDialog.HoldForTestsUntil(TheDisksAnswerHoldsForTestsUntil));
        return await FolderThatIsAway.LookAsync(folder);
    }
#else
    private static Task<FolderThatIsAway?> LookAtTheFolderAsync(string folder) => FolderThatIsAway.LookAsync(folder);
#endif

    /// <summary>True when the command may begin.</summary>
    internal async Task<bool> TheFolderIsThereAsync() => await AskForTheFolderAsync() != WhereTheFolderIs.Away;

    /// <summary>The same, for a view that does not hold its window.</summary>
    internal static Task<bool> TheFolderIsThereAsync(XamlRoot? root) =>
        root is not null && App.OpenWindows.FirstOrDefault(one => ReferenceEquals(one.Content?.XamlRoot, root)) is { } window
            ? window.TheFolderIsThereAsync() : Task.FromResult(true);

    /// <summary>
    /// Runs <paramref name="command"/> when the folder is there; otherwise nothing of it is done.
    /// <paramref name="chosen"/> says which command it is and what it acts on, so that one chosen
    /// twice while the disk is asked runs once; without it, only the very same action is the same.
    /// </summary>
    internal void WhenTheFolderIsThere(Action command, object? chosen = null) =>
        WhenTheFolderIsThere(chosen ?? command, _ => command());

    /// <summary>The same for a command run on what it was <paramref name="chosen"/> for, whatever is selected by then.</summary>
    internal void WhenTheFolderIsThere<T>(T chosen, Action<T> command) where T : notnull =>
        _ = (_commandsWaiting ??= new CommandsWaitingForTheFolder(
                async () => await TheFolderIsThereAsync() && !IsClosed,
                () => IsClosed || DialogGate.IsOpen(Content?.XamlRoot),
                problem => App.LogDiagnostic($"A command that needs the working folder failed: {problem}")))
            .ChooseAsync(chosen, command);

    /// <summary>The message, at its turn for the window's one place; true for Try Again, once it has left the window.</summary>
    private async Task<bool> SayTheFolderIsAway(FolderThatIsAway away)
    {
        XamlRoot? Root() => IsClosed ? null : Content?.XamlRoot;
        ContentDialogResult? answer = await DialogGate.ShowInTurnAsync(() =>
        {
            away.NoteThatItWasSaid();
            return FolderAwayDialog.Make(away);
        }, Root, () => !IsClosed);
        if (answer is not ContentDialogResult.Primary) return false;
        // ShowAsync ends as the dialog BEGINS to close, and most commands do nothing under one.
        await DialogGate.WhenFreeAsync(Root);
        return !IsClosed;
    }

    /// <summary>The folder is there, and the last look at its drive may say that it is not: every command would still be greyed.</summary>
    private static async Task LetTheGreyingSeeTheDrive(string folder)
    {
        if (WorkingFolderDrive.IsAway(folder)) await WorkingFolderDrive.Looks.Look(folder);
    }
}
