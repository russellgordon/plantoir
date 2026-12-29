using System;
using System.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Plantoir.Core.Models;

namespace Plantoir.Views;

/// <summary>
/// The publishing choice — Cloudflare Pages, Netlify, GitHub Pages, or a folder on this PC —
/// used by BOTH Course Settings and the new-course wizard, so the two offer
/// exactly the same behaviour and wording (rows 101–102; mirrors the mac's
/// PublishingChoiceView). Validation is live: the problem line follows every
/// choice, and callers gate Save/Create on <see cref="Problem"/> so a publish
/// can never discover a bad setting after the fact.
///
/// A deploy folder is only ever set by the folder picker (#986;
/// <c>configurationRules.deployFolderRow</c>) and drawn by the working folder's
/// own trail. The disk is never asked on this thread:
/// <see cref="DeployFolders"/> keeps the last look's answer.
///
/// Nothing here asks for an account. Course Settings has one Account row
/// wherever Cloudflare Pages is chosen (<c>deployTokens.accountRow</c>, #1129),
/// with Open Settings… beside it; the new-course dialog has none and refuses
/// nothing over an account: Deploy is greyed until it is set up, and says why.
///
/// <para><b>Since #739 (the mac's #668)</b> the picker offers Cloudflare Pages
/// first (<see cref="PublishingDestinations.PickerOrder"/>), says
/// <see cref="PublishingDestinations.CloudflareCaption"/> wherever Cloudflare is
/// configured and <see cref="PublishingDestinations.NetlifyNote"/> wherever
/// Netlify is. GitHub Pages is third (#669), with
/// <see cref="PublishingDestinations.GitHubPagesCaption"/> wherever it is chosen.</para>
/// </summary>
public sealed class PublishingChoiceView
{
    public StackPanel Root { get; }

    /// <summary>Raised after every change the teacher makes here.</summary>
    public event Action? Changed;

    /// <summary>
    /// Raised after a look at the deploy folders answered something new (#986):
    /// not a change to the course either. The wizard listens, so Create follows.
    /// </summary>
    public event Action? FoldersLookedAt;

    private readonly Func<string> _getTarget;
    private readonly Func<string> _getPath;
    private readonly Func<string>? _getAccount;
    private readonly Func<IReadOnlyList<CourseConfiguration.AdditionalDeployTarget>> _getAdditional;
    private readonly Action<IReadOnlyList<CourseConfiguration.AdditionalDeployTarget>> _setAdditional;
    private readonly StackPanel _folderArea;
    private readonly StackPanel _cloudflareArea;
    private readonly StackPanel _additionalArea;
    private readonly AccountRow? _cloudflareAccount;
    private readonly AccountRow? _netlifyAccount;
    private readonly AccountRow? _githubAccount;
    private readonly StackPanel _netlifyArea;
    private readonly StackPanel _githubArea;
    private readonly FolderDetail _folder;
    private FolderDetail? _additionalFolder;
    private readonly ComboBox _targetBox;
    private readonly Action<string> _setTarget;
    private readonly Action<string> _setPath;
    private readonly DeployFolderChoice _choice;
    private readonly Func<PublishingChoiceView?> _onScreen;
    private readonly TextBlock _netlifyNote;
    private readonly Window _pickerOwner;
    private ToggleSwitch? _additionalFolderSwitch;
    private StackPanel? _additionalFolderArea;
    private bool _listening;

    /// <summary>
    /// The Account row under "Also deploy to" when Cloudflare is the ADDITIONAL
    /// destination: the primary's own Cloudflare block is collapsed then.
    /// </summary>
    /// <summary>One for each web service switched on or off under "Also deploy to".</summary>
    private readonly List<AccountRow?> _additionalAccounts = new();
    private TextBlock? _additionalNetlifyNote;

    /// <summary>
    /// What is wrong with the current choice, or null when nothing is —
    /// only a folder can be: an account or a token holds back no Save and no
    /// Create (#1129). Checks every ADDITIONAL destination too, so a bad folder
    /// is said here rather than the first time a deploy reaches it.
    /// </summary>
    public string? Problem
    {
        get
        {
            string? primaryProblem = _getTarget() == "local_folder" ? DeployFolders.Row(_getPath()).Line : null;
            if (primaryProblem is not null) return primaryProblem;
            foreach (var target in _getAdditional())
            {
                string? problem = target.Type == "local_folder" ? DeployFolders.Row(target.Path).Line : null;
                if (problem is not null) return problem;
            }
            return null;
        }
    }

    /// <param name="accountId">The teacher's Account ID, read for the Account
    /// row; null for no such row (the new-course dialog).</param>
    /// <param name="onScreen">The view showing this course or new course when
    /// the picker answers, which takes the folder chosen (#986): the course
    /// may have been read again meanwhile, by an Undo in another window. Null
    /// when it has gone; nothing is then written.</param>
    public PublishingChoiceView(Window pickerOwner,
                                Func<string> getTarget, Action<string> setTarget,
                                Func<string> getPath, Action<string> setPath,
                                Func<IReadOnlyList<CourseConfiguration.AdditionalDeployTarget>> getAdditional,
                                Action<IReadOnlyList<CourseConfiguration.AdditionalDeployTarget>> setAdditional,
                                Func<PublishingChoiceView?> onScreen,
                                Func<string>? accountId = null)
    {
        _pickerOwner = pickerOwner;
        _getTarget = getTarget;
        _getPath = getPath;
        _getAccount = accountId;
        _getAdditional = getAdditional;
        _setAdditional = setAdditional;
        _setTarget = setTarget;
        _setPath = setPath;
        _onScreen = onScreen;
        _choice = new DeployFolderChoice(() => Services.DeployFolderPicker.Ask(
            WinRT.Interop.WindowNative.GetWindowHandle(_pickerOwner)));

        Root = new StackPanel { Spacing = 6 };

        // In pickerOrder (#739, #669): Cloudflare Pages, Netlify, GitHub Pages, a folder. An
        // unknown or absent saved value shows as Netlify, which is what it
        // deploys to (whenTheKeyIsAbsent).
        var targetBox = _targetBox = new ComboBox { MinWidth = 300 };
        foreach (string type in PublishingDestinations.PickerOrder) targetBox.Items.Add(FriendlyName(type));
        targetBox.SelectedIndex = ShownIndex;
        AutomationProperties.SetAutomationId(targetBox, "deployTargetPicker");
        AutomationProperties.SetName(targetBox, "Deploy to");
        Root.Children.Add(FormBuilders.LabeledRow("Deploy to", targetBox));

        // ---- Netlify as the primary: its note sits under the picker (#739).
        // As an additional destination it sits under that switch instead.
        _netlifyArea = new StackPanel { Spacing = 4 };
        _netlifyAccount = AddAccountRow(_netlifyArea, DeployTokenDestination.Netlify, "netlifyAccount");
        _netlifyNote = NoteLine("netlifyNote");
        _netlifyArea.Children.Add(_netlifyNote);
        Root.Children.Add(_netlifyArea);

        // ---- Folder ----
        _folderArea = new StackPanel { Spacing = 4 };
        _folder = new FolderDetail(_folderArea, "deployFolderTrail", "deployFolderChooseButton", "deployFolderProblem",
                                   () => ChooseAFolder(DeployFolderSlot.Primary),
                                   "Each section deploys into its own subfolder here — section1, section2 — and only changed files are copied. Upload the folder to your web host however you prefer (e.g. over SFTP). Netlify isn’t involved.");
        Root.Children.Add(_folderArea);

        // ---- Cloudflare ----
        _cloudflareArea = new StackPanel { Spacing = 4 };
        // Why it is offered first (#739), said plainly and without figures.
        var recommended = FormBuilders.ExampleCaption(PublishingDestinations.CloudflareCaption);
        AutomationProperties.SetAutomationId(recommended, "cloudflareCaption");
        _cloudflareArea.Children.Add(recommended);
        _cloudflareAccount = AddAccountRow(_cloudflareArea, DeployTokenDestination.Cloudflare, "cloudflareAccount");
        // The 25 MB sentence never hides while Cloudflare is chosen: a standing
        // fact about the destination, met while choosing rather than when a
        // deploy fails halfway through an upload.
        _cloudflareArea.Children.Add(SizeNote("cloudflareSizeNote"));
        Root.Children.Add(_cloudflareArea);

        // ---- GitHub Pages (#669) ----
        _githubArea = new StackPanel { Spacing = 4 };
        _githubArea.Children.Add(GitHubPagesCaption("githubPagesCaption"));
        _githubAccount = AddAccountRow(_githubArea, DeployTokenDestination.GitHub, "githubAccount");
        Root.Children.Add(_githubArea);

        // ---- Also publish to, for redundancy — real redundancy needs a
        // second copy of the site ALREADY live, not a scramble to
        // reconfigure a new destination after the fact. See
        // documentation/07-deployment.md.
        _additionalArea = new StackPanel { Spacing = 6, Margin = new Thickness(0, 12, 0, 0) };
        Root.Children.Add(_additionalArea);

        targetBox.SelectionChanged += (_, _) =>
        {
            int index = targetBox.SelectedIndex;
            string chosen = index >= 0 && index < PublishingDestinations.PickerOrder.Count
                ? PublishingDestinations.PickerOrder[index]
                : PublishingDestinations.WhenTheKeyIsAbsent;
            if (index == ShownIndex) return;   // the menu put back, not a choice
            // A folder is chosen before the destination counts as changed: the
            // menu shows the folder entry while the picker is open, and Cancel
            // puts it back with nothing changed (#986).
            if (DeployFolderChoice.NeedsAFolder(chosen, getPath()))
            {
                ChooseAFolder(DeployFolderSlot.Primary);
                return;
            }
            setTarget(chosen);
            RefreshAreas();
            RebuildAdditionalArea();
            Changed?.Invoke();
        };
        RefreshAreas();
        RebuildAdditionalArea();

        // A change made in Settings shows here at once. Static event, so the
        // view lets go of it when it leaves the screen: a wizard or a course
        // closed must not be kept alive, or refreshed, by the app's settings.
        //
        // MEASURED, and the reason for the IsLoaded check: inside the wizard's
        // ContentDialog, Unloaded arrives about 70 ms AFTER Loaded with the
        // view still on screen (IsLoaded true, parent unchanged) and no second
        // Loaded follows — WinUI's late Unloaded when the dialog re-hosts its
        // content. Unsubscribing on it left the wizard deaf to Settings, and
        // Create never followed a change. An Unloaded that finds the view
        // still loaded is that stale one, and is ignored; the real one, when
        // the wizard was cancelled, measured IsLoaded false. The ignored one is
        // written to the diagnostic log, so that if it ever turned out to be a
        // real departure (and the view leaked its subscription) it would show.
        Root.Loaded += (_, _) => { ListenForOthers(true); LookAtTheFolders(); };
        Root.Unloaded += (_, _) =>
        {
            if (!Root.IsLoaded) ListenForOthers(false);
            else App.LogDiagnostic("the publishing choice: a late Unloaded while still loaded was ignored (still listening)");
        };
    }

    private void ListenForOthers(bool listen)
    {
        if (listen == _listening) return;
        _listening = listen;
        if (listen)
        {
            AppSettings.CloudflareAccountIdChanged += OnAccountChanged;
            DeployTokenStates.Shared.Changed += OnAccountChanged;
            RefreshAccountValues();
            DeployFolders.Looks.Changed += OnFoldersLookedAt;
            Services.DriveChanges.Changed += LookAtTheFolders;
            _pickerOwner.Activated += OnWindowActivated;
        }
        else
        {
            AppSettings.CloudflareAccountIdChanged -= OnAccountChanged;
            DeployTokenStates.Shared.Changed -= OnAccountChanged;
            DeployFolders.Looks.Changed -= OnFoldersLookedAt;
            Services.DriveChanges.Changed -= LookAtTheFolders;
            _pickerOwner.Activated -= OnWindowActivated;
        }
    }

    // ---- The deploy folders (#986) --------------------------------------------------

    /// <summary>Opens the picker for one of the two folders; the view on screen when it answers takes the folder.</summary>
    private void ChooseAFolder(DeployFolderSlot slot) =>
        _ = _choice.Choose(slot, (chosenSlot, path) => _onScreen()?.Take(chosenSlot, path), PutTheControlsBack);

    /// <summary>
    /// Writes the folder the picker answered with. The destination and its
    /// folder are set before <see cref="Changed"/> is raised, once, so they are
    /// one change and one Undo step.
    /// </summary>
    private void Take(DeployFolderSlot slot, string path)
    {
        if (slot == DeployFolderSlot.Primary)
        {
            _setPath(path);
            if (_getTarget() != "local_folder") _setTarget("local_folder");
        }
        else _setAdditional(DeployFolderChoice.WithFolder(_getAdditional(), path));
        DeployFolders.LookAt(path);
        PutTheControlsBack();
        // Which additional destinations there are follows the primary.
        if (slot == DeployFolderSlot.Primary) RebuildAdditionalArea();
        Changed?.Invoke();
    }

    /// <summary>
    /// The menu, the folder's switch and the rows as the settings have them; no
    /// change to the course. Nothing is made again, so the keyboard stays where
    /// it was.
    /// </summary>
    private void PutTheControlsBack()
    {
        _targetBox.SelectedIndex = ShownIndex;
        if (_additionalFolderSwitch is not null && _additionalFolderArea is not null)
        {
            bool isOn = CourseConfiguration.HasAdditionalDeployTarget(_getAdditional(), "local_folder");
            _additionalFolderSwitch.IsOn = isOn;
            _additionalFolderArea.Visibility = isOn ? Visibility.Visible : Visibility.Collapsed;
        }
        RefreshAreas();
    }

    /// <summary>The menu entry of the destination as the settings have it.</summary>
    private int ShownIndex
    {
        get
        {
            int index = IndexOf(_getTarget());
            return index >= 0 ? index : IndexOf(PublishingDestinations.WhenTheKeyIsAbsent);
        }
    }

    /// <summary>
    /// Has the folders chosen here looked at again, off this thread: as the
    /// view shows, as its window comes to the front, and as a drive comes or
    /// goes. Never on a timer.
    /// </summary>
    private void LookAtTheFolders()
    {
        if (_getTarget() == "local_folder") DeployFolders.LookAt(_getPath());
        foreach (var target in _getAdditional())
            if (target.Type == "local_folder") DeployFolders.LookAt(target.Path);
    }

    private void OnWindowActivated(object sender, WindowActivatedEventArgs args)
    {
        if (args.WindowActivationState == WindowActivationState.Deactivated) return;
        LookAtTheFolders();
        // A parent that came back is no news of the folder itself.
        _folder.LookAgain();
        _additionalFolder?.LookAgain();
    }

    /// <summary>An answer that is news, on a thread of its own.</summary>
    private void OnFoldersLookedAt() => Root.DispatcherQueue?.TryEnqueue(() =>
    {
        ShowTheFolders();
        FoldersLookedAt?.Invoke();
    });

    private void ShowTheFolders()
    {
        _folder.Show(DeployFolders.Row(_getPath()));
        _additionalFolder?.Show(DeployFolders.Row(CourseConfiguration.AdditionalDeployTargetPath(_getAdditional(), "local_folder")));
    }

    /// <summary>
    /// A deploy folder's trail with Choose… beside it, and what is said under
    /// it: the same for the primary folder and the additional one, and never a
    /// text box.
    /// </summary>
    private sealed class FolderDetail
    {
        private readonly FolderTrail _trail;
        private readonly TextBlock _line;
        private readonly TextBlock? _caption;

        public FolderDetail(Panel into, string trailId, string chooseId, string lineId, Action choose, string? caption)
        {
            var row = new Grid { ColumnSpacing = 8 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _trail = new FolderTrail { Identifier = trailId, SpokenName = "Folder", VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(_trail);
            var button = new Button { Content = "Choose…" };
            AutomationProperties.SetAutomationId(button, chooseId);
            button.Click += (_, _) => choose();
            Grid.SetColumn(button, 1);
            row.Children.Add(button);
            into.Children.Add(FormBuilders.LabeledRow("Folder", row));
            // Plain text, neither coloured nor with a symbol (deployFolderRow.howToRead).
            _line = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
            AutomationProperties.SetAutomationId(_line, lineId);
            into.Children.Add(_line);
            if (caption is null) return;
            _caption = FormBuilders.ExampleCaption(caption);
            into.Children.Add(_caption);
        }

        public void LookAgain() => _trail.LookAgain();

        public void Show(DeployFolderRow row)
        {
            bool drawn = row.Shown != DeployFolderRow.Trail.None;
            _trail.Visibility = drawn ? Visibility.Visible : Visibility.Collapsed;
            if (drawn) _trail.Show(row.Path, lastIsQuestioned: row.Shown == DeployFolderRow.Trail.Questioned);
            _line.Text = row.Line ?? "";
            _line.Visibility = row.Line is null ? Visibility.Collapsed : Visibility.Visible;
            if (_caption is not null) _caption.Visibility = row.Line is null ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    /// <summary>The Account ID or a token changed in Settings, on whichever thread learned it.</summary>
    private void OnAccountChanged() => Root.DispatcherQueue?.TryEnqueue(RefreshAccountValues);

    /// <summary>One Account row's changing parts: its value, and the words behind the i.</summary>
    private sealed record AccountRow(DeployTokenDestination Destination, TextBlock Value, TextBlock Explanation);

    /// <summary>
    /// The quiet Account row under one web service (ruling 154): the label, an
    /// i in a circle that explains it in a small pop-up, the value in grey, and
    /// Open Settings… at the far end. Null, and nothing added, where there is
    /// no such row.
    /// </summary>
    private AccountRow? AddAccountRow(Panel into, DeployTokenDestination destination, string id)
    {
        if (_getAccount is null) return null;
        var label = new TextBlock { Text = DeployAccountWording.RowLabel, VerticalAlignment = VerticalAlignment.Center };
        var value = FormBuilders.ExampleCaption("");
        value.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetAutomationId(value, id + "Value");
        // A fixed width: a flyout whose text has only a maximum is measured as one line.
        var explanation = new TextBlock { TextWrapping = TextWrapping.Wrap, Width = FormBuilders.BlockedReasonFlyoutWidth };
        var explain = new Button
        {
            Content = new FontIcon { Glyph = Glyphs.Info, FontSize = 14 },
            Padding = new Thickness(6),
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center,
            Flyout = new Flyout { Content = explanation },
        };
        AutomationProperties.SetAutomationId(explain, id + "Explain");
        AutomationProperties.SetName(explain, DeployAccountWording.RowExplanationButton);
        ToolTipService.SetToolTip(explain, DeployAccountWording.RowExplanationButton);
        var openSettings = new Button { Content = DeployTokenWording.OpenSettingsButton };
        AutomationProperties.SetAutomationId(openSettings, id + "OpenSettings");
        openSettings.Click += (_, _) => SettingsWindow.Show(SettingsSection.Deploying);

        var line = new Grid { ColumnSpacing = 8, Margin = new Thickness(0, 6, 0, 0) };
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        FrameworkElement[] parts = { label, explain, value, openSettings };
        for (int column = 0; column < parts.Length; column++)
        {
            Grid.SetColumn(parts[column], column);
            line.Children.Add(parts[column]);
        }
        into.Children.Add(line);
        var row = new AccountRow(destination, value, explanation);
        ShowAccount(row);
        return row;
    }

    /// <summary>The value is empty while the token's state is not known: nothing is claimed.</summary>
    private void ShowAccount(AccountRow? row)
    {
        if (row is null || _getAccount is null) return;
        row.Value.Text = DeployAccountWording.RowValue(row.Destination, _getAccount(), DeployTokenStates.Shared.Tokens) ?? "";
        row.Value.Visibility = row.Value.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        var types = new List<string> { _getTarget() };
        types.AddRange(_getAdditional().Select(target => target.Type));
        row.Explanation.Text = DeployAccountWording.RowExplanationFor(row.Destination, types);
    }

    private void RefreshAccountValues()
    {
        ShowAccount(_cloudflareAccount);
        ShowAccount(_netlifyAccount);
        ShowAccount(_githubAccount);
        foreach (var row in _additionalAccounts) ShowAccount(row);
    }

    private static int IndexOf(string type)
    {
        for (int i = 0; i < PublishingDestinations.PickerOrder.Count; i++)
            if (PublishingDestinations.PickerOrder[i] == type) return i;
        return -1;
    }

    private static string FriendlyName(string type) => type switch
    {
        "local_folder" => "A folder on this PC",
        "cloudflare_pages" => "Cloudflare Pages",
        "github_pages" => "GitHub Pages",
        _ => "Netlify",
    };

    /// <summary>
    /// Rebuilt (not just re-shown) whenever the primary changes, because
    /// the SET of available additional types changes with it — "one of
    /// each type, and never the primary twice" (row 304).
    /// </summary>
    private void RebuildAdditionalArea()
    {
        _additionalArea.Children.Clear();
        _additionalAccounts.Clear();
        _additionalNetlifyNote = null;
        _additionalFolder = null;
        _additionalFolderSwitch = null;
        _additionalFolderArea = null;
        var availableTypes = CourseConfiguration.AvailableAdditionalDeployTargetTypes(_getTarget());
        if (availableTypes.Count == 0) return;

        _additionalArea.Children.Add(new TextBlock
        {
            Text = "Also deploy to, for redundancy",
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
        });
        // The one place that says what these switches DO. The mac's caption
        // (PublishingChoiceView.swift), word for word; Windows had the label
        // alone until #441 (v1.4.4).
        _additionalArea.Children.Add(FormBuilders.ExampleCaption("Deploying sends your website to every destination switched on here, one after another. If one host is down or having trouble, the others still go out. Most teachers leave this off — it is here for anyone who wants a second copy live."));

        foreach (string type in availableTypes)
        {
            var toggle = new ToggleSwitch
            {
                OnContent = "", OffContent = "",
                IsOn = CourseConfiguration.HasAdditionalDeployTarget(_getAdditional(), type),
            };
            AutomationProperties.SetAutomationId(toggle, $"additionalDeployTarget-{type}");
            AutomationProperties.SetName(toggle, "Also deploy to " + FriendlyName(type));
            var row = FormBuilders.LabeledRow(FriendlyName(type), toggle);
            _additionalArea.Children.Add(row);

            StackPanel? detailArea = null;

            if (type == "local_folder")
            {
                detailArea = new StackPanel { Spacing = 4, Margin = new Thickness(0, 0, 0, 4) };
                _additionalFolder = new FolderDetail(detailArea, $"additionalDeployFolderTrail-{type}",
                                                     $"additionalDeployFolderChooseButton-{type}",
                                                     $"additionalDeployFolderProblem-{type}",
                                                     () => ChooseAFolder(DeployFolderSlot.Additional), caption: null);
                _additionalFolderSwitch = toggle;
                _additionalFolderArea = detailArea;
                _additionalArea.Children.Add(detailArea);
            }
            else if (type == "cloudflare_pages")
            {
                detailArea = new StackPanel { Spacing = 4, Margin = new Thickness(0, 0, 0, 4) };
                var recommended = FormBuilders.ExampleCaption(PublishingDestinations.CloudflareCaption);
                AutomationProperties.SetAutomationId(recommended, "additionalCloudflareCaption");
                detailArea.Children.Add(recommended);
                _additionalAccounts.Add(AddAccountRow(detailArea, DeployTokenDestination.Cloudflare, "additionalCloudflareAccount"));
                detailArea.Children.Add(SizeNote("additionalCloudflareSizeNote"));
                _additionalArea.Children.Add(detailArea);
            }
            else if (type == "netlify")
            {
                // An additional Netlify destination is deployed every time the
                // primary is, so it spends the allowance as a primary one does.
                detailArea = new StackPanel { Spacing = 4, Margin = new Thickness(0, 0, 0, 4) };
                _additionalAccounts.Add(AddAccountRow(detailArea, DeployTokenDestination.Netlify, "additionalNetlifyAccount"));
                _additionalNetlifyNote = NoteLine("additionalNetlifyNote");
                detailArea.Children.Add(_additionalNetlifyNote);
                _additionalArea.Children.Add(detailArea);
            }
            else if (type == "github_pages")
            {
                detailArea = new StackPanel { Spacing = 4, Margin = new Thickness(0, 0, 0, 4) };
                detailArea.Children.Add(GitHubPagesCaption("additionalGithubPagesCaption"));
                _additionalAccounts.Add(AddAccountRow(detailArea, DeployTokenDestination.GitHub, "additionalGithubAccount"));
                _additionalArea.Children.Add(detailArea);
            }

            string capturedType = type;
            StackPanel? capturedDetailArea = detailArea;
            toggle.Toggled += (_, _) =>
            {
                // The switch put back, not a choice.
                if (toggle.IsOn == CourseConfiguration.HasAdditionalDeployTarget(_getAdditional(), capturedType)) return;
                // A folder is chosen before the switch counts as on (#986).
                if (toggle.IsOn && capturedType == "local_folder")
                {
                    ChooseAFolder(DeployFolderSlot.Additional);
                    return;
                }
                _setAdditional(CourseConfiguration.SettingAdditionalDeployTarget(_getAdditional(), toggle.IsOn, capturedType));
                if (capturedDetailArea is not null)
                    capturedDetailArea.Visibility = toggle.IsOn ? Visibility.Visible : Visibility.Collapsed;
                RefreshNotes();
                Changed?.Invoke();
            };
            if (detailArea is not null)
                detailArea.Visibility = toggle.IsOn ? Visibility.Visible : Visibility.Collapsed;
        }
        ShowTheFolders();
        RefreshNotes();
    }

    /// <summary>GitHub Pages' grey line under the choice (#669, ruling 303.2).</summary>
    private static TextBlock GitHubPagesCaption(string automationId)
    {
        var line = FormBuilders.ExampleCaption(PublishingDestinations.GitHubPagesCaption);
        AutomationProperties.SetAutomationId(line, automationId);
        return line;
    }

    private static TextBlock SizeNote(string automationId)
    {
        var note = FormBuilders.WarningCaption(PublishingDestinations.CloudflareSizeNote);
        AutomationProperties.SetAutomationId(note, automationId);
        return note;
    }

    /// <summary>Netlify's note in the secondary colour, collapsed until <see cref="RefreshNotes"/> shows it.</summary>
    private static TextBlock NoteLine(string automationId)
    {
        var line = FormBuilders.ExampleCaption(PublishingDestinations.NetlifyNote);
        line.Visibility = Visibility.Collapsed;
        AutomationProperties.SetAutomationId(line, automationId);
        return line;
    }

    /// <summary>
    /// Netlify's note wherever Netlify is configured (<c>netlifyNoteCases</c>):
    /// under the picker when it is the primary (an absent key counts), under
    /// its switch when it is an additional destination.
    /// </summary>
    private void RefreshNotes()
    {
        string primary = _getTarget();
        var additional = _getAdditional().Select(target => target.Type).ToList();
        bool shows = PublishingDestinations.ShowsNetlifyNote(primary, additional);
        bool netlifyIsPrimary = PublishingDestinations.ShowsNetlifyNote(primary, Array.Empty<string>());
        _netlifyNote.Visibility = shows && netlifyIsPrimary ? Visibility.Visible : Visibility.Collapsed;
        if (_additionalNetlifyNote is not null)
            _additionalNetlifyNote.Visibility = shows && !netlifyIsPrimary ? Visibility.Visible : Visibility.Collapsed;
        // The words behind the i name Netlify and Cloudflare once the course uses both.
        RefreshAccountValues();
    }

    private void RefreshAreas()
    {
        string target = _getTarget();
        bool folderMode = target == "local_folder";
        bool cloudflareMode = target == "cloudflare_pages";
        bool githubMode = target == "github_pages";
        _netlifyArea.Visibility = !folderMode && !cloudflareMode && !githubMode ? Visibility.Visible : Visibility.Collapsed;
        _folderArea.Visibility = folderMode ? Visibility.Visible : Visibility.Collapsed;
        _cloudflareArea.Visibility = cloudflareMode ? Visibility.Visible : Visibility.Collapsed;
        _githubArea.Visibility = githubMode ? Visibility.Visible : Visibility.Collapsed;

        ShowTheFolders();
        RefreshNotes();
    }
}
