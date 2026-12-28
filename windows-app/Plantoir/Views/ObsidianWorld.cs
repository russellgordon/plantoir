using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Plantoir.Core.Models;
using Plantoir.Services;

namespace Plantoir.Views;

/// <summary>
/// The real <see cref="IObsidianWorld"/> (#581): Obsidian through
/// <see cref="FolderActions"/>, the add-ons carried beside Plantoir.exe, the
/// toolchain's course defaults, the app-wide answer in
/// <see cref="AppSettings"/>, and the two questions as ContentDialogs shown
/// through the caller's own <c>ShowDialogSafelyAsync</c> (so DialogGate
/// holds the menus while one is up). <c>Plantoir.Core</c>'s
/// <see cref="ObsidianOpenRoute"/> decides everything; this only does what it
/// is told.
/// </summary>
public sealed class ObsidianWorld : IObsidianWorld
{
    private readonly Func<ContentDialog, Task<ContentDialogResult?>>? _show;
    private readonly Func<ContentDialog, Task<ContentDialogResult?>>? _showWhenFree;
    private readonly Func<Task>? _slotIsFree;

    /// <param name="show">Shows a dialog over the caller's window; null where no question can be asked (the preview trigger asks none).</param>
    /// <param name="showWhenFree">The same, once no other dialog is up: for the alert that must reach the teacher (#1008).</param>
    /// <param name="slotIsFree">Completes once no other dialog is up in the window, on that dialog's own closing.</param>
    public ObsidianWorld(Func<ContentDialog, Task<ContentDialogResult?>>? show, Func<ContentDialog, Task<ContentDialogResult?>>? showWhenFree = null, Func<Task>? slotIsFree = null)
    {
        _show = show;
        _showWhenFree = showWhenFree ?? show;
        _slotIsFree = slotIsFree;
    }

    public bool IsInstalled() => FolderActions.ObsidianIsInstalled;

    public bool IsRunning() => FolderActions.ObsidianIsRunning;

    /// <summary>
    /// Null only when there is no registry file at all; a file that is there
    /// and cannot be read is the empty text, which reads as cannot tell
    /// (#815, the mac's <c>ObsidianOpening.readRegistry</c>).
    /// </summary>
    public string? RegistryText() =>
        FolderActions.ReadObsidianRegistry() ?? (File.Exists(FolderActions.ObsidianRegistryPath) ? "" : null);

    public string TargetFor(string folder, string vault) => FolderActions.ObsidianTarget(folder, vault);

    // The page, when one is named, goes in through FolderActions' own page
    // door (`page ?? ObsidianTarget(...)`, #329's How I Teach door) - never
    // the folder door, which looks for <page>/index.md and opens the vault (#681).
    public Task<ObsidianHandOver> OpenAsync(string folder, string vault, string? page = null) =>
        FolderActions.OpenInObsidian(folder, vault, BundledToolchain.SupportPath("obsidian_defaults/.obsidian"), page);

    public Task QuitAndWaitAsync() => FolderActions.QuitObsidianAndWait();

    public void AskToQuit() => FolderActions.AskObsidianToQuit();

    public Task UntilClosedAsync(CancellationToken stop) => ObsidianProcesses.WaitUntilClosedAsync(stop);

    public bool Register(string vault) =>
        FolderActions.RegisterWithDefaults(vault, BundledToolchain.SupportPath("obsidian_defaults/.obsidian"));

    // The three ruled lengths of time (#1008): what is shown after five
    // seconds, a paced retry, and the minute after Cancel. None stands in for
    // Obsidian closing, which is UntilClosedAsync's.
    public Task BeforeTheWaitingSheetAsync(CancellationToken stop) =>
        Task.Delay(TimeSpan.FromSeconds(ObsidianWaitingWording.SecondsBeforeTheSheet), stop);   // timed: the ruled delay before the sheet shows

    public Task AfterCancelAsync(double seconds, CancellationToken stop) => Task.Delay(TimeSpan.FromSeconds(seconds), stop);   // timed: how long after Cancel what was closed is still opened again

    public Task UntilNoDialogIsUpAsync(CancellationToken stop) =>
        _slotIsFree is null ? Task.CompletedTask : _slotIsFree().WaitAsync(stop);

    public Task BetweenTriesAsync() => Task.Delay(TimeSpan.FromSeconds(ObsidianWaitingWording.SecondsBetweenTries));   // timed: the ruled pace between tries

    public Task ReopenAsync(IReadOnlyList<string> vaultPaths) => FolderActions.ReopenVaults(vaultPaths);

    public Task<(List<ObsidianFigureAddOn> Needed, List<ObsidianFigureAddOn> WouldAdd)> ScanAsync(string coursePath) =>
        Task.Run(() => ObsidianFigureAddOns.Scan(coursePath));

    public string? CarriedFolder => Path.Combine(AppContext.BaseDirectory, ObsidianFigureAddOns.CarriedFolderName);

    public string? DefaultsFolder => BundledToolchain.SupportPath("obsidian_defaults/.obsidian");

    public ObsidianFigureAddOnsAnswer Answer => App.Settings.ObsidianFigureAddOnsAnswer;

    public Task StoreAnswerAsync(ObsidianFigureAddOnsAnswer answer) => App.Settings.AnswerObsidianFigureAddOnsAsync(answer);
    public AppSettings.FigureAddOnsHold HoldAnswer(ObsidianFigureAddOnsAnswer answer) => App.Settings.HoldFigureAddOnsAnswer(answer);

    /// <summary>
    /// The offer, BEFORE Obsidian opens: Add Them (the default), Not Now, and a
    /// "Don't ask again" box that turns Not Now into no. Escape is Not Now.
    /// </summary>
    public async Task<ObsidianFigureAddOnsTrail.Answered> AskOfferAsync(ObsidianAddOnsRequest request)
    {
        var dontAsk = new CheckBox { Content = ObsidianFigureAddOnsWording.DontAskAgain, Margin = new Thickness(0, 12, 0, 0) };
        AutomationProperties.SetAutomationId(dontAsk, "obsidianAddOnsDontAskAgain");
        var message = new TextBlock
        {
            Text = ObsidianFigureAddOnsWording.OfferText(request.Course.Code, request.OpenState),
            TextWrapping = TextWrapping.Wrap,
        };
        AutomationProperties.SetAutomationId(message, "obsidianAddOnsOfferMessage");
        var dialog = new ContentDialog
        {
            Title = ObsidianFigureAddOnsWording.OfferTitle,
            Content = new StackPanel { Children = { message, dontAsk }, MaxWidth = 460 },
            // "Close Obsidian and Add Them" whenever this yes closes Obsidian (#1003).
            PrimaryButtonText = request.AddButtonTitle,
            CloseButtonText = ObsidianFigureAddOnsWording.OfferNotNow,
            DefaultButton = ContentDialogButton.Primary,
        };
        AutomationProperties.SetAutomationId(dialog, "obsidianAddOnsOffer");
        // As the mac's suppression toggle: the box means something only with
        // Not Now; Add Them is yes whether it is ticked or not.
        var result = _show is null ? null : await _show(dialog);
        if (result == ContentDialogResult.Primary) return ObsidianFigureAddOnsTrail.Answered.AddThem;
        return dontAsk.IsChecked == true ? ObsidianFigureAddOnsTrail.Answered.NotNowDontAskAgain : ObsidianFigureAddOnsTrail.Answered.NotNow;
    }

    /// <summary>The reopen question: Close and Reopen Obsidian (the default) or Not Now. Escape is Not Now.</summary>
    public async Task<bool> AskReopenAsync(ObsidianAddOnsRequest request)
    {
        var dialog = new ContentDialog
        {
            Title = ObsidianFigureAddOnsWording.ReopenTitle,
            Content = new TextBlock
            {
                Text = ObsidianFigureAddOnsWording.Filling(ObsidianFigureAddOnsWording.ReopenMessage, request.Course.Code),
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 460,
            },
            PrimaryButtonText = ObsidianFigureAddOnsWording.Reopen,
            CloseButtonText = ObsidianFigureAddOnsWording.Later,
            DefaultButton = ContentDialogButton.Primary,
        };
        AutomationProperties.SetAutomationId(dialog, "obsidianReopenForAddOns");
        return _show is not null && await _show(dialog) == ContentDialogResult.Primary;
    }

    /// <summary>
    /// "Close Obsidian to open {course}?" (#1003, the mac's #995; Russell's
    /// ruling Q13 on #975): the sentence and its three facts, then Close
    /// Obsidian and Open (the default: it is what the teacher pressed Open in
    /// Obsidian for, HIG Alerts) and Cancel. Escape, and closing the dialog
    /// any other way, is Cancel. With no window to ask in, nothing closes.
    /// </summary>
    public async Task<bool> AskClosingAsync(ObsidianClosingRequest request)
    {
        var message = new TextBlock
        {
            Text = ObsidianClosingWording.MessageText(request.Course.Code),
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 460,
        };
        AutomationProperties.SetAutomationId(message, "obsidianClosingMessage");
        var dialog = new ContentDialog
        {
            Title = ObsidianClosingWording.TitleText(request.Course.Code),
            Content = message,
            PrimaryButtonText = ObsidianClosingWording.CloseAndOpen,
            CloseButtonText = ObsidianClosingWording.Cancel,
            DefaultButton = ContentDialogButton.Primary,
        };
        AutomationProperties.SetAutomationId(dialog, "obsidianClosingQuestion");
        return _show is not null && await _show(dialog) == ContentDialogResult.Primary;
    }

    /// <summary>
    /// "Waiting for Obsidian to close" (#1008, drawing 33b): a turning ring,
    /// the sentence beside it, and Cancel. It goes by itself when Obsidian
    /// closes. Escape is Cancel.
    /// </summary>
    public async Task<ObsidianWaitingAnswer> ShowWaitingAsync(ObsidianClosingRequest request, CancellationToken goesByItself)
    {
        if (_show is null) return ObsidianWaitingAnswer.NotShown;
        var ring = new ProgressRing { IsActive = true, Width = 20, Height = 20, VerticalAlignment = VerticalAlignment.Center };
        // Decorative: the sentence beside it says what is being waited for.
        AutomationProperties.SetAccessibilityView(ring, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        var message = new TextBlock
        {
            Text = ObsidianClosingWording.Filling(ObsidianWaitingWording.WaitingMessage, request.Course.Code),
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 420,
            VerticalAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetAutomationId(message, "obsidianWaitingMessage");
        var dialog = new ContentDialog
        {
            Title = ObsidianWaitingWording.WaitingTitle,
            Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children = { ring, message } },
            CloseButtonText = ObsidianWaitingWording.Cancel,
        };
        AutomationProperties.SetAutomationId(dialog, "obsidianWaiting");
        DialogHelp.Give(dialog, DialogHelpPages.WriteInObsidian);
        // Obsidian may close while the dialog is still coming up, when hiding it does nothing.
        dialog.Opened += (_, _) => { if (goesByItself.IsCancellationRequested) dialog.Hide(); };
        using var goes = goesByItself.Register(() => { try { dialog.Hide(); } catch { /* its window has closed, and the dialog with it */ } });
        var result = await _show(dialog);
        if (goesByItself.IsCancellationRequested) return ObsidianWaitingAnswer.WentByItself;
        return result is null ? ObsidianWaitingAnswer.NotShown : ObsidianWaitingAnswer.Cancelled;
    }

    /// <summary>
    /// "Could not open {course} in Obsidian" (#1008, drawing 33a): the
    /// sentence, the likely cause, Try Again (the default) and Cancel. Escape
    /// is Cancel.
    /// </summary>
    public async Task<bool> ShowCouldNotOpenAsync(ObsidianClosingRequest request)
    {
        if (_showWhenFree is null) return false;
        var message = new TextBlock
        {
            Text = ObsidianWaitingWording.CouldNotOpenText(request.Course.Code),
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 460,
        };
        AutomationProperties.SetAutomationId(message, "obsidianCouldNotOpenMessage");
        var dialog = new ContentDialog
        {
            Title = ObsidianClosingWording.Filling(ObsidianWaitingWording.CouldNotOpenTitle, request.Course.Code),
            Content = message,
            PrimaryButtonText = ObsidianWaitingWording.TryAgain,
            CloseButtonText = ObsidianWaitingWording.Cancel,
            DefaultButton = ContentDialogButton.Primary,
        };
        AutomationProperties.SetAutomationId(dialog, "obsidianCouldNotOpen");
        return await _showWhenFree(dialog) == ContentDialogResult.Primary;
    }
}
