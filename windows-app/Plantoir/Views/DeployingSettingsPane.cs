using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Windows.System;

namespace Plantoir.Views;

/// <summary>
/// File ▸ Settings ▸ Deploying: the Cloudflare Account ID, the one deploying
/// answer that belongs to the teacher rather than to a course (#491; the mac's
/// <c>DeployingSettingsView.swift</c>), and the deploy tokens (#921, #669). The ONLY place in the app that changes
/// the ID — <c>CloudflareAccountInSettingsTests</c> reads the source to keep it
/// that way. A course's Deploying section and the new-course wizard show it
/// read-only with Open Settings…, and follow it live through
/// <see cref="AppSettings.CloudflareAccountIdChanged"/>.
/// </summary>
/// <remarks>
/// <para><b>Held in memory as it is typed, committed when the teacher leaves the field</b>
/// (#899 Win-33). Every keystroke changes the ID in memory only (a wizard
/// waiting on it enables Create the moment it is valid); the commit stores it
/// as ONE Undo step and writes the trail line from what that commit changed —
/// on Enter, when the field loses focus, when another section is chosen, when
/// the teacher switches to another window (Settings is modeless, so going back
/// to the main window moves no focus INSIDE this one and raises no LostFocus —
/// the window's Deactivated stands in for it), when the window closes, and at
/// quit (<see cref="SettingsWindow.NoteBeforeQuit"/>). A line per key would
/// bury everything else on the trail; no line at all would leave "every
/// Cloudflare deploy started failing on Tuesday" with no answer. The box
/// follows the store only when an Undo or a Redo changed the stored ID.</para>
///
/// <para><b>The instructions are inline</b>, in an expander under the field,
/// rather than in a dialog with a field of its own as the mac's sheet has
/// ("Use This ID"): the pane's own field already does that job, and inline
/// they sit beside what they explain.</para>
/// </remarks>
public sealed class DeployingSettingsPane
{
    /// <summary>What the Settings window shows for this section.</summary>
    public FrameworkElement Root { get; }

    private readonly AppSettings _settings;
    private readonly TextBox _field;
    private readonly RefusedEntry _entry;
    private readonly DeployTokenPanel _cloudflare, _netlify, _github;

    public DeployingSettingsPane(AppSettings settings)
    {
        _settings = settings;

        var panel = new StackPanel { Spacing = 8, MaxWidth = 560, HorizontalAlignment = HorizontalAlignment.Left };
        AddStoppingSection(panel, settings);
        panel.Children.Add(FormBuilders.SectionHeaderWithCaption("Cloudflare Pages", null));

        _field = new TextBox
        {
            Header = "Account ID",
            PlaceholderText = "32 letters and digits",
            Text = settings.CloudflareAccountId,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        AutomationProperties.SetAutomationId(_field, "cloudflareAccountField");
        AutomationProperties.SetName(_field, "Account ID");

        // What is wrong with what was typed. Nothing is said about an EMPTY ID
        // here: a teacher who never deploys to Cloudflare has no reason to
        // fill it in, and the course that needs one says so itself.
        _entry = new RefusedEntry(_field, "cloudflareAccountProblem");
        // As wide as the pane has room for, up to 420: a least width was cut
        // off in a narrow window, the mark at the box's end with it. The limit
        // is the column's, as a stretched box with one of its own is centred.
        _entry.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MaxWidth = 420 });
        panel.Children.Add(_entry);

        // Where to find it, inline (see the remarks). Opening it is recorded,
        // as it was in a course's settings: a teacher who had to go looking is
        // the teacher whose first deploy is about to need it.
        var help = new Expander
        {
            Header = "Where do I find this?",
            Content = CredentialRequestPanel.Build(CredentialRequests.CloudflareAccountIDHelp),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left,
        };
        AutomationProperties.SetAutomationId(help, "cloudflareAccountHelpButton");
        AutomationProperties.SetName(help, "Where do I find this?");
        help.Expanding += (_, _) => ActivityTrail.Note(ActivityTrail.Event.AskedForACredential,
            "opened the instructions for finding a Cloudflare Account ID");
        panel.Children.Add(help);

        // The tokens (#921, #1129): Cloudflare's under its Account ID, then Netlify's and GitHub's (#669).
        _cloudflare = NewTokenPanel(DeployTokenDestination.Cloudflare);
        _netlify = NewTokenPanel(DeployTokenDestination.Netlify);
        panel.Children.Add(new DeployTokenRows(_cloudflare).Root);
        panel.Children.Add(FormBuilders.SectionHeaderWithCaption(DeployTokenWording.SectionHeaderNetlify, null));
        panel.Children.Add(new DeployTokenRows(_netlify).Root);
        _github = NewTokenPanel(DeployTokenDestination.GitHub);
        panel.Children.Add(FormBuilders.SectionHeaderWithCaption(DeployTokenWording.SectionHeaderGitHubPages, null));
        panel.Children.Add(new DeployTokenRows(_github).Root);

        // Held in memory as typed, NOT echoed back: the pane does not listen to
        // CloudflareAccountIdChanged, so the trimmed value never replaces the
        // text under the teacher's cursor.
        _field.TextChanged += (_, _) =>
        {
            _settings.TypeCloudflareAccountId(_field.Text.Trim());
            RefreshProblem(editHasEnded: false);
        };
        // Only an Undo or a Redo of the stored ID puts it in the box: listened
        // to while the box is shown, and shown as stored when it comes back.
        _field.Loaded += (_, _) =>
        {
            _settings.AccountIdFollowedTheStore -= ShowTheStoredId;
            _settings.AccountIdFollowedTheStore += ShowTheStoredId;
            ShowTheStoredId();
        };
        _field.Unloaded += (_, _) => _settings.AccountIdFollowedTheStore -= ShowTheStoredId;
        _field.KeyDown += (_, args) =>
        {
            if (args.Key != VirtualKey.Enter) return;
            RefreshProblem(editHasEnded: true);
            _ = NoteTheChange();
        };
        _field.LostFocus += (_, _) =>
        {
            RefreshProblem(editHasEnded: true);
            _ = NoteTheChange();
        };

        RefreshProblem(editHasEnded: true);
        Root = new ScrollViewer
        {
            Content = panel,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Padding = SettingsWindow.PanePadding,
        };
        // Each is asked about each time the pane comes on screen.
        Root.Loaded += (_, _) =>
        {
            _ = _cloudflare.CheckAsync();
            _ = _netlify.CheckAsync();
            _ = _github.CheckAsync();
        };
    }

    private DeployTokenPanel NewTokenPanel(DeployTokenDestination destination) => new(
        destination, _settings, DeployTokenStates.Shared,
        // The first open window's folder that has a launcher to ask.
        () => App.OpenWindows.Select(window => window.Workspace.WorkspacePath)
            .FirstOrDefault(folder => folder is not null && DeployTokenLauncher.CanBeAskedIn(folder)),
        DeployTokenLauncher.RunAsync);

    /// <summary>
    /// The Stopping section, first in the pane (#1009, the mac's
    /// <c>StopQuestionSettingsSection</c>, #988 ruling 4): one checkbox per
    /// stop question, each its own setting, both on by default, and the way
    /// back from either question's Don't ask again. Shown as stored BEFORE
    /// listening, so opening the pane writes nothing; each change writes one
    /// "stop question setting changed" line. Checkboxes, as the Obsidian
    /// section's own setting is. Every word is <c>stopQuestions</c>' (the
    /// footer is <c>windowsWording.footer</c>: no Command-Period here).
    /// </summary>
    private static void AddStoppingSection(StackPanel panel, AppSettings settings)
    {
        panel.Children.Add(FormBuilders.SectionHeaderWithCaption(StopQuestionWording.SectionHeader, null));
        foreach (var (question, automationId) in new[]
                 {
                     (StopQuestion.Deploy, "asksBeforeStoppingADeploySetting"),
                     (StopQuestion.Share, "asksBeforeStoppingAShareSetting"),
                 })
        {
            string label = StopQuestionWording.SettingLabel(question);
            var box = new CheckBox
            {
                Content = new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap },
                IsChecked = settings.AsksBeforeStopping(question),
            };
            AutomationProperties.SetAutomationId(box, automationId);
            AutomationProperties.SetName(box, label);
            // Each change is one Undo step (#899 Win-32), made off this thread
            // in the order begun (#949 E1d). A step refused changes nothing:
            // the box goes back to what is stored once no later change is in
            // hand, and that put-back is never a choice (#949 E1d2).
            var putBack = new SettingsControlPutBack<bool>(
                settings, () => box.IsChecked == true, () => settings.AsksBeforeStopping(question), stored => box.IsChecked = stored);
            Task<bool> SetAsked(bool asked) => StopQuestionWording.SetAskedAsync(question, asked, settings, StopQuestionChangedFrom.Settings);
            box.Checked += async (_, _) => await putBack.ChooseAsync(true, SetAsked);
            box.Unchecked += async (_, _) => await putBack.ChooseAsync(false, SetAsked);
            // A question's Don't ask again, ticked while this pane is open,
            // shows here at once (#1009's review). Setting the box to what is
            // stored already changes nothing, so it writes no second trail
            // line. Listened to only while the box is on screen.
            void ShowStored(StopQuestion changed)
            {
                if (changed != question) return;
                box.DispatcherQueue.TryEnqueue(putBack.ShowWhatIsStored);
            }
            box.Loaded += (_, _) =>
            {
                settings.StopQuestionSettingChanged -= ShowStored;
                settings.StopQuestionSettingChanged += ShowStored;
                putBack.ShowWhatIsStored();
            };
            box.Unloaded += (_, _) => settings.StopQuestionSettingChanged -= ShowStored;
            panel.Children.Add(box);
        }
        var footer = FormBuilders.ExampleCaption(StopQuestionWording.Footer);
        AutomationProperties.SetAutomationId(footer, "stoppingSettingFooter");
        panel.Children.Add(footer);
    }

    private void RefreshProblem(bool editHasEnded) => _entry.Show(DeployingSettings.Problem(_field.Text, editHasEnded));

    /// <summary>
    /// Commits the ID typed since the last commit as one Undo step and writes
    /// the trail line from what the commit changed. Safe to call any number of
    /// times: nothing changed, nothing written.
    /// </summary>
    public async Task NoteTheChange()
    {
        // Made off this thread, in the order begun (#949 E1d); leaving
        // Settings and quitting wait for it as for any change in hand.
        if (await _settings.CommitCloudflareAccountIdAsync() is not { } change) return;
        if (DeployingSettings.TrailLine(change.Before, change.After) is { } line)
            ActivityTrail.Note(ActivityTrail.Event.CloudflareAccountIdChangedInSettings, line);
        // Whether the token can use the account is asked again for the new one.
        if (Root.IsLoaded) await _cloudflare.CheckAsync();
    }

    /// <summary>An Undo or a Redo changed the stored ID: the box shows it.</summary>
    private void ShowTheStoredId()
    {
        if (_field.Text.Trim() == _settings.CloudflareAccountId) return;
        _field.Text = _settings.CloudflareAccountId;
    }
}
