using System;
using System.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Plantoir.Core.Models;

namespace Plantoir.Views;

/// <summary>
/// The publishing choice — Netlify, Cloudflare Pages, or a folder on this PC —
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
/// The Cloudflare account ID is SHOWN here, read-only, with Open Settings…
/// beside it (#491, the mac's #457 item 4): it is the teacher's, not the
/// course's, and is edited only in File ▸ Settings ▸ Deploying
/// (<see cref="DeployingSettingsPane"/>). Typed here, it changed silently for
/// every other course. A change made in Settings shows here — and
/// re-validates — at once, through <see cref="AppSettings.CloudflareAccountIdChanged"/>.
/// It is asked for in the app at all, rather than left to the launcher's
/// console prompt, because the app publishes with nothing attached to answer a
/// prompt — and a token scoped to Pages cannot look its own account up
/// (checked against a real token).
///
/// <para><b>Since #739 (the mac's #668)</b> the picker offers Cloudflare Pages
/// first (<see cref="PublishingDestinations.PickerOrder"/>), says
/// <see cref="PublishingDestinations.CloudflareCaption"/> wherever Cloudflare is
/// configured and <see cref="PublishingDestinations.NetlifyNote"/> wherever
/// Netlify is, and, in the new-course dialog only (<c>accountIdMayWait</c>),
/// lets a MISSING Account ID wait: the orange sentence stays, with
/// <see cref="PublishingDestinations.AccountIdCanWait"/> after it, and
/// <see cref="Problem"/> does not hold Create back for it. The ID's sentence and
/// the 25 MB note are ONE block when both apply, the ID's first
/// (<see cref="PublishingDestinations.CloudflareNotice"/>).</para>
/// </summary>
public sealed class PublishingChoiceView
{
    public StackPanel Root { get; }

    /// <summary>Raised after every change the teacher makes here.</summary>
    public event Action? Changed;

    /// <summary>
    /// Raised after the Account ID shown here was refreshed because it changed
    /// in Settings — NOT a change to the course, so it is not <see cref="Changed"/>
    /// (Course Settings must not read it as an unsaved edit). The wizard listens,
    /// so Create follows the ID live.
    /// </summary>
    public event Action? AccountRefreshed;

    /// <summary>
    /// Raised after a look at the deploy folders answered something new (#986):
    /// not a change to the course either. The wizard listens, so Create follows.
    /// </summary>
    public event Action? FoldersLookedAt;

    private readonly Func<string> _getTarget;
    private readonly Func<string> _getPath;
    private readonly Func<string> _getAccount;
    private readonly Func<IReadOnlyList<CourseConfiguration.AdditionalDeployTarget>> _getAdditional;
    private readonly Action<IReadOnlyList<CourseConfiguration.AdditionalDeployTarget>> _setAdditional;
    private readonly StackPanel _folderArea;
    private readonly StackPanel _cloudflareArea;
    private readonly StackPanel _additionalArea;
    private readonly TextBlock _accountValue;
    private readonly FolderDetail _folder;
    private FolderDetail? _additionalFolder;
    private readonly ComboBox _targetBox;
    private readonly Action<string> _setTarget;
    private readonly Action<string> _setPath;
    private readonly DeployFolderChoice _choice;
    private readonly Func<PublishingChoiceView?> _onScreen;
    private readonly TextBlock _cloudflareNotice;
    private readonly TextBlock _cloudflareCaption;
    private readonly TextBlock _netlifyNote;
    private readonly bool _accountIdMayWait;
    private readonly Window _pickerOwner;
    private ToggleSwitch? _additionalFolderSwitch;
    private StackPanel? _additionalFolderArea;
    private bool _listeningForTheAccount;

    /// <summary>
    /// The Account ID shown inside the "Also deploy to" row when Cloudflare is
    /// the ADDITIONAL destination and the primary is something else — the
    /// primary's own Cloudflare block is collapsed then, so without this there
    /// would be nowhere on screen to see why <see cref="Problem"/> holds Save
    /// back, or to reach Settings to fix it (found by Russell 2026-08-22, when
    /// it was still a field: toggling on "Also deploy to Cloudflare" with
    /// Netlify as the primary). The same read-only display as the primary's —
    /// the mac's <c>CloudflareDetailFields</c>, reused in both places.
    /// </summary>
    private TextBlock? _additionalAccountValue;
    private TextBlock? _additionalCloudflareNotice;
    private TextBlock? _additionalNetlifyNote;

    /// <summary>
    /// What is wrong with the current choice, or null when nothing is —
    /// always null in Netlify mode, which needs no settings here. Checks
    /// every ADDITIONAL destination too, for the same reason the primary's
    /// own check exists: a bad folder or missing Cloudflare Account ID
    /// is said here, rather than failing silently the first time a
    /// deploy actually reaches it. Mirrors the mac's PublishingChoiceView.
    /// In the new-course dialog a MISSING Account ID is not a problem here
    /// (#739; <see cref="PublishingDestinations.WizardCreateRefusal"/>): it is
    /// shown as a warning and refused at the first deploy instead. An ID that
    /// cannot be one still is.
    /// </summary>
    public string? Problem
    {
        get
        {
            string? primaryProblem = _getTarget() switch
            {
                "local_folder" => DeployFolders.Row(_getPath()).Line,
                "cloudflare_pages" => AccountRefusal(),
                _ => null,
            };
            if (primaryProblem is not null) return primaryProblem;
            foreach (var target in _getAdditional())
            {
                string? problem = target.Type switch
                {
                    "local_folder" => DeployFolders.Row(target.Path).Line,
                    "cloudflare_pages" => AccountRefusal(),
                    _ => null,
                };
                if (problem is not null) return problem;
            }
            return null;
        }
    }

    /// <summary>What the Account ID holds back: anything wrong with it in Course Settings, only a malformed one in the new-course dialog.</summary>
    private string? AccountRefusal() => _accountIdMayWait
        ? PublishingDestinations.WizardCreateRefusal(_getAccount())
        : CourseConfiguration.CloudflareAccountProblem(_getAccount());

    /// <param name="accountIdMayWait">True in the new-course dialog only: a
    /// MISSING Account ID is a warning there, not a refusal (#739). Course
    /// Settings leaves it false: there a missing ID is said as a problem,
    /// because the course cannot deploy without it.</param>
    /// <param name="onScreen">The view showing this course or new course when
    /// the picker answers, which takes the folder chosen (#986): the course
    /// may have been read again meanwhile, by an Undo in another window. Null
    /// when it has gone; nothing is then written.</param>
    public PublishingChoiceView(Window pickerOwner,
                                Func<string> getTarget, Action<string> setTarget,
                                Func<string> getPath, Action<string> setPath,
                                Func<string> getAccount,
                                Func<IReadOnlyList<CourseConfiguration.AdditionalDeployTarget>> getAdditional,
                                Action<IReadOnlyList<CourseConfiguration.AdditionalDeployTarget>> setAdditional,
                                Func<PublishingChoiceView?> onScreen,
                                bool accountIdMayWait = false)
    {
        _pickerOwner = pickerOwner;
        _accountIdMayWait = accountIdMayWait;
        _getTarget = getTarget;
        _getPath = getPath;
        _getAccount = getAccount;
        _getAdditional = getAdditional;
        _setAdditional = setAdditional;
        _setTarget = setTarget;
        _setPath = setPath;
        _onScreen = onScreen;
        _choice = new DeployFolderChoice(() => Services.DeployFolderPicker.Ask(
            WinRT.Interop.WindowNative.GetWindowHandle(_pickerOwner)));

        Root = new StackPanel { Spacing = 6 };

        // In pickerOrder (#739): Cloudflare Pages, Netlify, a folder. An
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
        _netlifyNote = NoteLine("netlifyNote");
        Root.Children.Add(_netlifyNote);

        // ---- Folder ----
        _folderArea = new StackPanel { Spacing = 4 };
        _folder = new FolderDetail(_folderArea, "deployFolderTrail", "deployFolderChooseButton", "deployFolderProblem",
                                   () => ChooseAFolder(DeployFolderSlot.Primary),
                                   "Each section deploys into its own subfolder here — section1, section2 — and only changed files are copied. Upload the folder to your web host however you prefer (e.g. over SFTP). Netlify isn’t involved.");
        Root.Children.Add(_folderArea);

        // ---- Cloudflare ----
        // The ID is SHOWN here and edited in File ▸ Settings ▸ Deploying (#491).
        _cloudflareArea = new StackPanel { Spacing = 4 };
        // Why it is offered first (#739), said plainly and without figures.
        var recommended = FormBuilders.ExampleCaption(PublishingDestinations.CloudflareCaption);
        AutomationProperties.SetAutomationId(recommended, "cloudflareCaption");
        _cloudflareArea.Children.Add(recommended);
        _accountValue = AccountDisplay(_cloudflareArea, "cloudflareAccountValue", "cloudflareAccountOpenSettings");

        // Where to FIND the ID went to Settings with the field it explains.
        _cloudflareCaption = FormBuilders.ExampleCaption(
            "Each section gets its own free site at yourproject.pages.dev. The first deploy asks for an API token with the Cloudflare Pages permission.");
        _cloudflareArea.Children.Add(_cloudflareCaption);

        // The ID's problem and the 25 MB fact, ONE block (#739). The 25 MB
        // sentence never hides while Cloudflare is chosen: a standing fact
        // about the destination, met while choosing rather than when a deploy
        // fails halfway through an upload. The area's own visibility hides it
        // with everything else when another destination is chosen.
        _cloudflareNotice = NoticeBlock();
        _cloudflareArea.Children.Add(_cloudflareNotice);
        Root.Children.Add(_cloudflareArea);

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
        // Create never followed a valid ID. An Unloaded that finds the view
        // still loaded is that stale one, and is ignored; the real one, when
        // the wizard was cancelled, measured IsLoaded false. The ignored one is
        // written to the diagnostic log, so that if it ever turned out to be a
        // real departure (and the view leaked its subscription) it would show.
        Root.Loaded += (_, _) => { ListenForTheAccount(true); LookAtTheFolders(); };
        Root.Unloaded += (_, _) =>
        {
            if (!Root.IsLoaded) ListenForTheAccount(false);
            else App.LogDiagnostic("Account ID display: a late Unloaded while still loaded was ignored (still listening)");
        };
    }

    private void ListenForTheAccount(bool listen)
    {
        if (listen == _listeningForTheAccount) return;
        _listeningForTheAccount = listen;
        if (listen)
        {
            AppSettings.CloudflareAccountIdChanged += OnAccountChangedInSettings;
            DeployFolders.Looks.Changed += OnFoldersLookedAt;
            Services.DriveChanges.Changed += LookAtTheFolders;
            _pickerOwner.Activated += OnWindowActivated;
        }
        else
        {
            AppSettings.CloudflareAccountIdChanged -= OnAccountChangedInSettings;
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

    /// <summary>Raised on the thread that changed it — the Settings window's — so marshalled to this view's own.</summary>
    private void OnAccountChangedInSettings() => Root.DispatcherQueue?.TryEnqueue(() =>
    {
        RefreshAccountValues();
        RefreshAreas();
        AccountRefreshed?.Invoke();
    });

    /// <summary>
    /// The read-only Account ID — "Kept in File ▸ Settings ▸ Deploying…"
    /// first, then the value (or "Not set yet") with Open Settings… beside it —
    /// added to <paramref name="into"/>. One builder for the primary's block
    /// and the additional destination's, as the mac's <c>CloudflareDetailFields</c>.
    /// </summary>
    private TextBlock AccountDisplay(Panel into, string valueId, string openSettingsId)
    {
        // Said FIRST, where the row is read from: the value below is shown,
        // not edited, and this is where it is edited.
        into.Children.Add(FormBuilders.ExampleCaption(DeployingSettings.KeptIn));
        var value = new TextBlock
        {
            IsTextSelectionEnabled = true,
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
        };
        AutomationProperties.SetAutomationId(value, valueId);
        var openSettings = new Button { Content = "Open Settings…" };
        AutomationProperties.SetAutomationId(openSettings, openSettingsId);
        openSettings.Click += (_, _) => SettingsWindow.Show(SettingsSection.Deploying);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        row.Children.Add(value);
        row.Children.Add(openSettings);
        into.Children.Add(FormBuilders.LabeledRow("Cloudflare Account ID", row));
        ShowAccount(value);
        return value;
    }

    private void ShowAccount(TextBlock value)
    {
        string id = _getAccount();
        value.Text = DeployingSettings.Shown(id);
        value.Foreground = (Brush)Application.Current.Resources[
            id.Trim().Length == 0 ? "TextFillColorSecondaryBrush" : "TextFillColorPrimaryBrush"];
    }

    private void RefreshAccountValues()
    {
        ShowAccount(_accountValue);
        if (_additionalAccountValue is not null) ShowAccount(_additionalAccountValue);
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
        _additionalAccountValue = null;
        _additionalCloudflareNotice = null;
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
                // Cloudflare's account ID is per-teacher, in app settings —
                // NOT stored per destination — so this shows the same value
                // the primary's block shows. That block is only ON SCREEN
                // when the primary IS Cloudflare; when it isn't, Problem still
                // requires an ID before Save can enable, so the ID, why it
                // holds Save back, and the way to Settings belong here too.
                detailArea = new StackPanel { Spacing = 4, Margin = new Thickness(0, 0, 0, 4) };
                var recommended = FormBuilders.ExampleCaption(PublishingDestinations.CloudflareCaption);
                AutomationProperties.SetAutomationId(recommended, "additionalCloudflareCaption");
                detailArea.Children.Add(recommended);
                _additionalAccountValue = AccountDisplay(detailArea, "additionalCloudflareAccountValue",
                                                         "additionalCloudflareAccountOpenSettings");
                // The same one block as the primary's (#739).
                _additionalCloudflareNotice = NoticeBlock();
                detailArea.Children.Add(_additionalCloudflareNotice);
                RefreshAdditionalCloudflareProblem();
                _additionalArea.Children.Add(detailArea);
            }
            else if (type == "netlify")
            {
                // An additional Netlify destination is deployed every time the
                // primary is, so it spends the allowance as a primary one does.
                detailArea = new StackPanel { Spacing = 4, Margin = new Thickness(0, 0, 0, 4) };
                _additionalNetlifyNote = NoteLine("additionalNetlifyNote");
                detailArea.Children.Add(_additionalNetlifyNote);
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

    private void RefreshAdditionalCloudflareProblem()
    {
        if (_additionalCloudflareNotice is null) return;
        ShowNotice(_additionalCloudflareNotice, "additionalCloudflareAccountProblem", "additionalCloudflareSizeNote");
    }

    /// <summary>
    /// Fills a Cloudflare notice from <see cref="PublishingDestinations.CloudflareNotice"/>:
    /// one TextBlock, so Narrator reads it as one block in that order, named by
    /// what it leads with, as the mac's identifier is.
    /// </summary>
    private void ShowNotice(TextBlock notice, string problemId, string sizeNoteId)
    {
        var parts = PublishingDestinations.CloudflareNotice(_getAccount(), _accountIdMayWait);
        var caution = (Brush)Application.Current.Resources["SystemFillColorCautionBrush"];
        var secondary = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"];
        notice.Inlines.Clear();
        foreach (var part in parts)
            notice.Inlines.Add(new Run { Text = part.Text, Foreground = part.Caution ? caution : secondary });
        AutomationProperties.SetAutomationId(notice, parts.Count > 1 ? problemId : sizeNoteId);
        AutomationProperties.SetName(notice, string.Concat(parts.Select(part => part.Text)).TrimEnd());
    }

    private static TextBlock NoticeBlock() => new()
    {
        FontSize = 12,
        TextWrapping = TextWrapping.Wrap,
    };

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
    }

    private void RefreshAreas()
    {
        string target = _getTarget();
        bool folderMode = target == "local_folder";
        bool cloudflareMode = target == "cloudflare_pages";
        _folderArea.Visibility = folderMode ? Visibility.Visible : Visibility.Collapsed;
        _cloudflareArea.Visibility = cloudflareMode ? Visibility.Visible : Visibility.Collapsed;

        ShowTheFolders();
        // The notice says what is wrong with the ID even where that does not
        // hold Create back (the new-course dialog, #739), so it is read from
        // the ID rather than from Problem.
        bool accountProblem = CourseConfiguration.CloudflareAccountProblem(_getAccount()) is not null;
        _cloudflareCaption.Visibility = accountProblem ? Visibility.Collapsed : Visibility.Visible;
        ShowNotice(_cloudflareNotice, "cloudflareAccountProblem", "cloudflareSizeNote");
        RefreshAdditionalCloudflareProblem();
        RefreshNotes();
    }
}
