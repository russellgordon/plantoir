using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Plantoir.Core.Models;
using Plantoir.Services;
using Plantoir.Views;

namespace Plantoir;

/// <summary>
/// The window's half of the guidance for assistants (#496; the mac's #454,
/// <c>AgentGuidanceSheet.swift</c> and the notice above its path bar): the
/// dismissable notice when the guidance could not be written, and the
/// question asked before Plantoir's section is added to a teacher's own
/// AGENTS.md or CLAUDE.md. The pass itself runs in
/// <see cref="ToolchainReadiness"/>, after the folder's copy, on its own task.
/// </summary>
/// <remarks>
/// <para><b>One dialog at a time.</b> WinUI allows one open ContentDialog per
/// window and throws on a second. So the question waits its turn
/// (<see cref="DialogGate.InTurnAsync{T}"/>), and the closing of the dialog
/// before it shows it (#1022, #1126). The quit
/// question (<c>AskBeforeQuittingThroughWork</c>) takes this one DOWN first
/// rather than colliding with it (plan review M8), and a question taken down
/// that way — or by the window closing — is put back unanswered: closing a
/// window is not a Not Now.</para>
/// <para><b>Each file is asked about in exactly one window</b>
/// (<see cref="ToolchainReadiness.TakeNextPending"/>), AGENTS.md first.
/// Enter adds (the primary button is the default, as the mac's Return);
/// Escape is Not Now.</para>
/// </remarks>
public sealed partial class MainWindow
{
    private ContentDialog? _guidanceDialog;
    private bool _guidanceDialogTakenDown;
    /// <summary>Set from just before the guidance question is taken down for the quit question until that question has closed (H-1).</summary>
    private bool _quitQuestionUp;
    /// <summary>The question is up, or waits its turn: it is asked for once.</summary>
    private bool _askingAboutAFile;
    /// <summary>What this window's dialogs are shown on, kept so that a closing window can empty its line of them.</summary>
    private XamlRoot? _dialogRoot;

    private void AttachGuidance()
    {
        void GuidanceChanged(string folder)
        {
            if (IsClosed) return;
            DispatcherQueue.TryEnqueue(() => { if (!IsClosed) RefreshGuidance(); });
        }
        ToolchainReadiness.GuidanceChanged += GuidanceChanged;
        Activated += (_, args) =>
        {
            if (args.WindowActivationState != WindowActivationState.Deactivated && !IsClosed) RefreshGuidance();
        };
        Closed += (_, _) =>
        {
            ToolchainReadiness.GuidanceChanged -= GuidanceChanged;
        };
        // A file already waiting when the window opened: asked about as soon
        // as the window can show a dialog.
        if (Content is FrameworkElement root)
            root.Loaded += (_, _) =>
            {
                _dialogRoot = root.XamlRoot;
                if (!IsClosed) _ = AskAboutTheNextFileAsync();
            };
        GuidanceNotice.CloseButtonClick += (_, _) =>
        {
            if (Workspace.WorkspacePath is { Length: > 0 } folder) ToolchainReadiness.DismissGuidanceNotice(folder);
        };
    }

    /// <summary>The notice for the folder on screen, and the next question if one waits.</summary>
    private void RefreshGuidance()
    {
        string? notice = ToolchainReadiness.GuidanceNoticeFor(Workspace.WorkspacePath);
        GuidanceNotice.Message = notice ?? "";
        GuidanceNotice.IsOpen = notice is not null;
        _ = AskAboutTheNextFileAsync();
    }

    /// <summary>
    /// Whether a file still waits for its question and this window may ask it.
    /// Not while the quit question is up or about to be (the batch 5B review's
    /// H-1): the question taken down for it must not come back before it.
    /// </summary>
    private bool AFileWaitsForItsQuestion() =>
        !IsClosed && !_waitingForCopies && !_quitQuestionUp
        && Workspace.WorkspacePath is { Length: > 0 } folder && ToolchainReadiness.HasPending(folder);

    private async System.Threading.Tasks.Task AskAboutTheNextFileAsync()
    {
        if (_askingAboutAFile || !AFileWaitsForItsQuestion()) return;
        _askingAboutAFile = true;
        bool answered = false;
        try
        {
            answered = (await DialogGate.InTurnAsync(() => IsClosed ? null : Content?.XamlRoot, AFileWaitsForItsQuestion, AskAboutAFileAsync)).Answer;
        }
        catch (Exception error)
        {
            // Not for another dialog, which it would have waited for: asked
            // again when the window is next activated.
            App.LogDiagnostic($"guidance question not shown: {error.Message}");
        }
        finally { _askingAboutAFile = false; }
        if (answered && !IsClosed) RefreshGuidance();
    }

    /// <summary>Asks about the next file, its turn having come. True when it was answered.</summary>
    private async System.Threading.Tasks.Task<bool> AskAboutAFileAsync()
    {
        if (Workspace.WorkspacePath is not { Length: > 0 } folder || ToolchainReadiness.TakeNextPending(folder) is not { } pending) return false;

        var body = new StackPanel { Spacing = 8, MaxWidth = 460 };
        body.Children.Add(FormBuilders_DialogExplanation(AgentGuidanceWording.AskFound(pending.FileName)));
        body.Children.Add(new TextBlock { Text = AgentGuidanceWording.AskWhat, TextWrapping = TextWrapping.Wrap });
        body.Children.Add(new TextBlock { Text = AgentGuidanceWording.AskYoursStays, TextWrapping = TextWrapping.Wrap });
        var section = new TextBox
        {
            Text = pending.Section,
            IsReadOnly = true,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            FontFamily = new FontFamily("Consolas"),
            FontSize = 12,
            MaxHeight = 220,
        };
        ScrollViewer.SetVerticalScrollBarVisibility(section, ScrollBarVisibility.Auto);
        AutomationProperties.SetAutomationId(section, "guidanceSectionText");
        var expander = new Expander
        {
            Header = AgentGuidanceWording.ShowWhatIsAdded,
            Content = section,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
        };
        AutomationProperties.SetAutomationId(expander, "guidanceShowWhatIsAdded");
        body.Children.Add(expander);

        var dialog = new ContentDialog
        {
            Title = AgentGuidanceWording.AskTitle(pending.FileName),
            Content = body,
            PrimaryButtonText = AgentGuidanceWording.Add,
            CloseButtonText = AgentGuidanceWording.NotNow,
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = Content.XamlRoot,
        };
        AutomationProperties.SetAutomationId(dialog, "guidanceAskDialog");
        DialogHelp.Give(dialog, DialogHelpPages.ReviseWith);
        _guidanceDialog = dialog;
        _guidanceDialogTakenDown = false;
        ContentDialogResult answer;
        try { answer = await dialog.ShowAsync(); }
        catch
        {
            // Another dialog won the race: this one keeps its turn, and takes the file again.
            _guidanceDialog = null;
            ToolchainReadiness.PutBack(folder, pending);
            throw;
        }
        _guidanceDialog = null;
        if (IsClosed || _guidanceDialogTakenDown)
        {
            // PutBack raises GuidanceChanged, which asks nothing while the
            // quit question is up; Keep Working asks again.
            ToolchainReadiness.PutBack(folder, pending);
            return false;
        }
        bool add = answer == ContentDialogResult.Primary;
        await System.Threading.Tasks.Task.Run(() => ToolchainReadiness.Answer(folder, pending, add));
        return true;
    }

    private static TextBlock FormBuilders_DialogExplanation(string text) => Views.FormBuilders.DialogExplanation(text);

    /// <summary>
    /// Takes the guidance question down, unanswered, so another dialog can be
    /// shown — the quit question (plan review M8). It goes back in the queue.
    /// </summary>
    private void TakeTheGuidanceQuestionDown()
    {
        if (_guidanceDialog is not { } dialog) return;
        _guidanceDialogTakenDown = true;
        try { dialog.Hide(); } catch { }
    }
}
