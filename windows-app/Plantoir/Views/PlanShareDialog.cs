using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Windows.System;

namespace Plantoir.Views;

/// <summary>
/// The one dialog of a share, a Stop Sharing or a Change Password of a course's
/// unit plans (#824, #848, #992, #1087): WinUI shows one ContentDialog in a
/// window at a time, so every question the run asks is a step of this one, in
/// place, under the one title of what was pressed (<c>oneSheet</c>). Which step shows is <see cref="PlanShareDialogFacts.Step"/>, worked
/// out afresh whenever the run changes; what the teacher moved in the tables
/// lives here, outside any step's view.
/// </summary>
/// <remarks>
/// It gives way to the window's quit question (<see cref="GiveWay"/>) and comes
/// back, on the step it is on by then, when the teacher keeps working or while
/// a quit puts the share back (<see cref="ComeBack"/>); the share goes on meanwhile. Used from the
/// window's thread.
/// </remarks>
public sealed class PlanShareDialog
{
    // MARK: - Stored properties

    private static readonly List<PlanShareDialog> s_open = new();

    private readonly PlanShareRunner _share;
    private readonly bool _owesTheWarning;
    private readonly bool _includesAnswerKeys;
    private readonly bool _earlierYearShared;
    private readonly ContentDialog _dialog;
    private readonly StopQuestionAsking _stopAsking = new(StopQuestion.Share, App.Settings);

    /// <summary>The console, kept through every step: drawn under Show Details.</summary>
    private readonly TextBlock _console = new()
    {
        FontFamily = new FontFamily("Consolas"), FontSize = 12, IsTextSelectionEnabled = true, TextWrapping = TextWrapping.Wrap,
    };

    private PlanShareDialogStep? _shown;
    private bool _asksWithoutPassword;

    /// <summary>What is typed for the question now, and which question that is: kept until it is sent, however often its step is made again.</summary>
    private string? _typed;
    private string? _typedFor;

    /// <summary>What is in the boxes of the steps that ask for more than one thing, or before anything starts: kept however often a step is made again. The password goes once it is sent.</summary>
    private string _username = "";
    private string _password = "";

    /// <summary>The box the password is typed in now: one whose step has gone still tells of its last change, and is not heard.</summary>
    private PasswordBox? _passwordBox;
    private string _lastName = "";
    private PlanShareTables? _tables;

    /// <summary>The tables as drawn, kept while "Share without a password?" shows, so that Back finds what was chosen in them.</summary>
    private PlanShareTablesView? _tablesView;

    /// <summary>The tables of the run before a Try Again, whose moves the new ones begin with.</summary>
    private PlanShareTables? _earlierTables;
    private bool _isDone;

    /// <summary>Set while the quit question has the window; done when it has gone.</summary>
    private TaskCompletionSource? _givesWay;

    // What the step showing now keeps up to date, and what its buttons do.
    private StackPanel? _statusLines;
    private Button? _details;
    private ScrollViewer? _consoleScroll;
    private ScrollViewer? _consoleHolder;
    private Action? _primary;
    private Action? _close;
    private Action? _back;

    /// <summary>What is under the title now: the step's question, when it asks one, and its content.</summary>
    private Grid _step = new();
    private Action? _settleTheButtons;
    private Action? _followTheRun;

    // MARK: - Initializer

    /// <param name="owesTheWarning">Whether the button over the tables asks "Share without a password?" first (<c>warningCases</c>).</param>
    /// <param name="earlierYearShared">Whether an earlier school year is still shared, for the question after a Change Password.</param>
    public PlanShareDialog(PlanShareRunner share, XamlRoot root, bool owesTheWarning, bool includesAnswerKeys, bool earlierYearShared)
    {
        _share = share;
        _owesTheWarning = owesTheWarning;
        _includesAnswerKeys = includesAnswerKeys;
        _earlierYearShared = earlierYearShared;
        _dialog = new ContentDialog { XamlRoot = root };
        _dialog.Resources["ContentDialogMinWidth"] = NarrowWidth;
        _dialog.Resources["ContentDialogMaxWidth"] = WidestWidth;
        AutomationProperties.SetAutomationId(_dialog, "planShareDialog");
        DialogHelp.Give(_dialog, DialogHelpPages.SharePlan);
        AutomationProperties.SetAutomationId(_console, "planShareConsole");
        _dialog.PrimaryButtonClick += (_, args) => { args.Cancel = true; _primary?.Invoke(); };
        _dialog.SecondaryButtonClick += (_, args) => { args.Cancel = true; _back?.Invoke(); };
        _dialog.CloseButtonClick += (_, args) => { args.Cancel = true; PressClose(); };
        // However else it is asked to close, it stays until the run has nothing left to tell.
        _dialog.Closing += (_, args) =>
        {
            if (_isDone || _givesWay is not null) return;
            args.Cancel = true;
            _dialog.DispatcherQueue.TryEnqueue(PressClose);
        };
        // The template's own buttons exist only once it is shown. The step is
        // not made again: what was typed in it stays.
        _dialog.Opened += (_, _) => { _settleTheButtons?.Invoke(); _followTheRun?.Invoke(); };
        // A held Escape repeats, and a repeat must not answer the question the
        // first press opened (TaskProgressView.AskBeforeStoppingAsync).
        _dialog.PreviewKeyDown += (_, args) =>
        {
            if (args.Key == VirtualKey.Escape && args.KeyStatus.WasKeyDown) args.Handled = true;
        };
    }

    private const double NarrowWidth = 560;
    private const double WidestWidth = 1120;

    /// <summary>The three buttons are equal thirds of the dialog, and "Share Without a Password" would be cut short in a third of the narrow one.</summary>
    private const double ThreeButtonsWidth = 656;

    // MARK: - Functions

    /// <summary>The window's quit question is about to show: take this window's share dialog down, leaving its run be.</summary>
    public static void GiveWay(XamlRoot? root)
    {
        foreach (PlanShareDialog open in s_open.ToList())
        {
            if (!ReferenceEquals(open._dialog.XamlRoot, root) || open._givesWay is not null) continue;
            open._givesWay = new TaskCompletionSource();
            open._dialog.Hide();
        }
    }

    /// <summary>The quit question has gone: the share's dialog shows again, unless its run has nothing left to tell.</summary>
    public static void ComeBack(XamlRoot? root)
    {
        foreach (PlanShareDialog open in s_open.ToList())
        {
            if (!ReferenceEquals(open._dialog.XamlRoot, root) || open._givesWay is not { } givingWay) continue;
            open._givesWay = null;
            givingWay.SetResult();
        }
    }

    /// <summary>Shows the run until it has ended and the teacher has pressed Done, or nothing of it is left to tell.</summary>
    public async Task ShowUntilDone()
    {
        s_open.Add(this);
        _share.PropertyChanged += RunChanged;
        _share.Runner.PropertyChanged += RunChanged;
        PlanShareLaterTries.Shared.Changed += LaterTryChanged;
        PlanShareWatcher.Shared.Changed += LaterTryChanged;
        try
        {
            Draw(afresh: true);
            while (!_isDone)
            {
                // Another dialog up: this one shows as that one closes (#1022).
                bool wasShown = (await Plantoir.Services.DialogGate.InTurnAsync(
                    () => _dialog.XamlRoot, () => !_isDone && _givesWay is null, async () => await _dialog.ShowAsync())).WasShown;
                if (_givesWay is { } givingWay) await givingWay.Task;
                else if (!wasShown && Plantoir.Services.DialogGate.HasClosed(_dialog.XamlRoot)) break;   // its window has gone
                if (!_isDone && Step == PlanShareDialogStep.Closed) _isDone = true;
            }
        }
        finally
        {
            PlanShareWatcher.Shared.Changed -= LaterTryChanged;
            PlanShareLaterTries.Shared.Changed -= LaterTryChanged;
            _share.Runner.PropertyChanged -= RunChanged;
            _share.PropertyChanged -= RunChanged;
            s_open.Remove(this);
        }
    }

    // ---- Following the run -------------------------------------------------

    private PlanShareDialogStep Step => PlanShareDialogFacts.Of(_share, _stopAsking.IsAsking, _asksWithoutPassword).Step;

    /// <summary>
    /// The run tells of itself from whichever thread it is on. Nothing that goes
    /// wrong in drawing reaches the run: it would never settle, so the share
    /// would not be put back and the course would stay held.
    /// </summary>
    private void OnTheWindow(Action draw)
    {
        void DrawWithoutStoppingTheRun()
        {
            try { draw(); }
            catch (Exception problem) { App.LogDiagnostic($"the share's dialog could not be drawn: {problem}"); }
        }
        if (_dialog.DispatcherQueue.HasThreadAccess) DrawWithoutStoppingTheRun();
        else _dialog.DispatcherQueue.TryEnqueue(DrawWithoutStoppingTheRun);
    }

    private void RunChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args) => OnTheWindow(() =>
    {
        if (_share.CancelIsGrey || !_share.IsUnderWay) _stopAsking.TaskEnded();
        if (!_share.IsUnderWay) ForgetWhatWasTyped();
        Draw();
    });

    private void LaterTryChanged() => OnTheWindow(() =>
    {
        _share.LookAgain();
        Draw();
    });

    /// <summary>Draws the step the run is on: made anew when it has changed, else only what moves within it.</summary>
    private void Draw(bool afresh = false)
    {
        if (_isDone) return;
        PlanShareDialogStep step = Step;
        if (step == PlanShareDialogStep.Closed)
        {
            _isDone = true;
            _dialog.Hide();
            return;
        }
        if (afresh || step != _shown)
        {
            _shown = step;
            Make(step);
        }
        _followTheRun?.Invoke();
        if (_details is not null && _consoleScroll is { Visibility: Visibility.Visible }) DrawTheConsole();
    }

    private void Make(PlanShareDialogStep step)
    {
        _statusLines = null;
        _details = null;
        _consoleScroll = null;
        _followTheRun = null;
        _primary = null;
        _close = null;
        _back = null;
        switch (step)
        {
            case PlanShareDialogStep.LastName: MakeLastName(); break;
            case PlanShareDialogStep.Working: MakeWorking(); break;
            case PlanShareDialogStep.StopQuestion: MakeStopQuestion(); break;
            case PlanShareDialogStep.UsernameAndPassword: MakeUsernameAndPassword(); break;
            case PlanShareDialogStep.Credential: MakeCredential(); break;
            case PlanShareDialogStep.PlainQuestion: MakePlainQuestion(); break;
            case PlanShareDialogStep.Files: MakeFiles(); break;
            case PlanShareDialogStep.WithoutPassword: MakeWithoutPassword(); break;
            case PlanShareDialogStep.NewPassword: MakeNewPassword(); break;
            case PlanShareDialogStep.NotPutBack:
                MakeNotice(PlanSharing.NotPutBackNotice(_share.WhatIsNotPutBackAskedForProtection, inTheSheet: true,
                    cause: _share.WhyItIsNotPutBack), "planShareNotPutBack", PutBackAgain);
                break;
            case PlanShareDialogStep.StillOpen when _share.StillOpen is { } notice:
                MakeNotice(notice, "planShareStillOpen", notice.TryAgain is { } again ? () => StartAgain(again) : null);
                break;
            default: MakeEnded(); break;
        }
    }

    /// <summary>
    /// The one title, the step's question under it (null for a step that asks
    /// nothing), its content, and the buttons. An action or a back null for no
    /// such button.
    /// </summary>
    private void Put(string? question, FrameworkElement content, string? action, string close, PrimaryKind kind, bool startsOnAButton = true, string? back = null)
    {
        _step.Children.Clear();   // an element is in one place at a time, and the tables come back
        // The question takes its own height and the content the rest of the dialog:
        // a part of it that scrolls gives way, never the words.
        _step = new Grid { RowSpacing = 12 };
        if (question is not null)
        {
            TextBlock asked = Paragraph(question, "planShareStepQuestion", isStrong: true);
            AutomationProperties.SetHeadingLevel(asked, AutomationHeadingLevel.Level2);
            SayAloud(asked, question, "planShareStepQuestion");
            _step.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _step.Children.Add(asked);
        }
        Grid.SetRow(content, _step.RowDefinitions.Count);
        _step.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        _step.Children.Add(content);
        _dialog.Title = PlanSharing.SheetTitle(_share.Choice, _share.Work?.Year ?? 0);
        _dialog.Content = _step;
        _dialog.PrimaryButtonText = action ?? "";
        _dialog.SecondaryButtonText = back ?? "";
        _dialog.CloseButtonText = close;
        DialogButtons.EnablePrimary(_dialog, enabled: true, kind);
        // The focus goes to the default button, or, when there is none, to the
        // one Escape presses: a focused button takes Enter, so it is never on
        // a button that goes ahead without being the default (AskWithNoDefault).
        _settleTheButtons = () =>
        {
            DialogButtons.EnableClose(_dialog, enabled: true);
            if (!startsOnAButton) return;
            DialogButtons.FocusTheAnswer(_dialog, goesAhead: action is not null && kind == PrimaryKind.TakesEnterWhenEnabled);
        };
        _settleTheButtons();
    }

    private void PressClose()
    {
        if (_shown == PlanShareDialogStep.Working && _share.CancelIsGrey) return;   // Escape, while Cancel is grey
        _close?.Invoke();
    }

    private void Finish()
    {
        _isDone = true;
        _dialog.Hide();
    }

    private void StartAgain(PlanShareChoice choice)
    {
        _earlierTables = _tables ?? _earlierTables;
        _tables = null;
        _tablesView = null;
        _asksWithoutPassword = false;
        ForgetWhatWasTyped();
        _share.PressAgain(_share.Work!, choice, _includesAnswerKeys);
        ShowWhatStarted();
    }

    private void PutBackAgain()
    {
        _share.PutBack(_share.Work!);
        ShowWhatStarted();
    }

    /// <summary>A course something else has just taken is said by the bar, once this has closed. Neither started nor ended: Plantoir is quitting.</summary>
    private void ShowWhatStarted()
    {
        bool hasNothingToShow = !_share.IsUnderWay && !_share.AsksForTheLastName && _share.Ending is null;
        if (_share.CourseWasBusy || hasNothingToShow) Finish();
        else Draw(afresh: true);
    }

    // ---- The steps -----------------------------------------------------------

    /// <summary><c>lastNameStep</c>: nothing has started, so Cancel only closes the dialog.</summary>
    private void MakeLastName()
    {
        var box = new TextBox { Text = _lastName, IsSpellCheckEnabled = false };
        AutomationProperties.SetName(box, PlanLastNameStep.LastNameLabel);
        AutomationProperties.SetAutomationId(box, "planShareLastNameField");
        box.Loaded += (_, _) => box.Focus(FocusState.Programmatic);
        var content = new StackPanel { Spacing = 12, Width = NarrowWidth - 48 };
        content.Children.Add(FormBuilders.DialogExplanation(PlanLastNameStep.Explanation));
        content.Children.Add(Labelled(PlanLastNameStep.LastNameLabel, box, FormBuilders.ExampleCaption(PlanLastNameStep.LastNameNote)));

        void Check()
        {
            _lastName = box.Text;
            DialogButtons.EnablePrimary(_dialog, WebsiteAddress.LastNameCanBeUsed(_lastName));
        }
        box.TextChanged += (_, _) => Check();
        _primary = () =>
        {
            _share.StartWithTheLastName(_lastName.Trim());
            ShowWhatStarted();
        };
        _close = () =>
        {
            _share.ForgetThePress();
            Finish();
        };
        Put(PlanLastNameStep.Heading, content, PlanLastNameStep.ContinueButton, PlanLastNameStep.CancelButton,
            PrimaryKind.TakesEnterWhenEnabled, startsOnAButton: false);
        Check();
    }

    private void MakeWorking()
    {
        var content = new StackPanel { Spacing = 12, MinWidth = NarrowWidth - 48 };
        _statusLines = new StackPanel { Spacing = 4 };
        AutomationProperties.SetLiveSetting(_statusLines, AutomationLiveSetting.Polite);
        content.Children.Add(_statusLines);
        content.Children.Add(new ProgressBar { IsIndeterminate = true });
        _close = PressCancel;
        Put(question: null, WithTheDetails(content, isOpen: false), action: null, StopQuestionWording.CancelButton, PrimaryKind.NotTheDefaultYet);
        _followTheRun = () =>
        {
            DialogButtons.EnableClose(_dialog, enabled: !_share.CancelIsGrey);
            IReadOnlyList<string> lines = _share.StatusLines;
            if (_statusLines!.Children.OfType<TextBlock>().Select(line => line.Text).SequenceEqual(lines)) return;
            _statusLines.Children.Clear();
            for (int index = 0; index < lines.Count; index++) _statusLines.Children.Add(Paragraph(lines[index], $"planShareStatusLine{index}"));
        };
    }

    /// <summary>A share asks first; a Stop Sharing or a Change Password is put back at once (ruling 209.13).</summary>
    private void PressCancel()
    {
        if (_share.QuestionBeforeStopping is null || _stopAsking.PressCancel(taskCanStillBeStopped: _share.IsUnderWay && !_share.CancelIsGrey)) _share.Cancel();
        Draw();
    }

    /// <summary>"Stop this share?" in place: Stop Share is the default, as for a deploy (#988, #1009).</summary>
    private void MakeStopQuestion()
    {
        var dontAskAgain = new CheckBox { Content = StopQuestionWording.DontAskAgain };
        AutomationProperties.SetAutomationId(dontAskAgain, "stopQuestionDontAskAgain");
        var content = new StackPanel { Width = NarrowWidth - 48 };
        content.Children.Add(FormBuilders.DialogExplanation(StopQuestionWording.Message(StopQuestion.Share)));
        content.Children.Add(dontAskAgain);
        _primary = () =>
        {
            _stopAsking.DontAskAgain = dontAskAgain.IsChecked == true;
            _ = _stopAsking.ChooseStop();
            _share.Cancel();
            Draw();
        };
        _close = () => { _stopAsking.ChooseCancel(); Draw(); };
        Put(StopQuestionWording.Title(StopQuestion.Share), content, StopQuestionWording.StopButton(StopQuestion.Share),
            StopQuestionWording.CancelButton, PrimaryKind.TakesEnterWhenEnabled);
    }

    /// <summary>
    /// <c>usernameAndPassword</c>: both boxes, while the launcher waits at its
    /// question for the username. The line under Username is always there; a
    /// password that cannot be used has its reason in place of the line under
    /// it, in the one mark of a refused entry. If the launcher asks for the
    /// password again, the username it has taken is shown and cannot be changed.
    /// </summary>
    private void MakeUsernameAndPassword()
    {
        ActivityTrail.Note(ActivityTrail.Event.AskedForACredential,
            $"asked for the {PlanUsernameAndPassword.UsernameLabel} and {PlanUsernameAndPassword.PasswordLabel}");
        bool isThePasswordAlone = _share.AsksForThePasswordAlone;
        var username = new TextBox { Text = _username, IsSpellCheckEnabled = false, IsEnabled = !isThePasswordAlone };
        AutomationProperties.SetName(username, PlanUsernameAndPassword.UsernameLabel);
        AutomationProperties.SetAutomationId(username, "planShareUsernameField");
        TextBlock usernameNote = FormBuilders.ExampleCaption(PlanUsernameAndPassword.UsernameNote);
        AutomationProperties.SetAutomationId(usernameNote, "planShareUsernameNote");

        var password = new PasswordBox { Password = _password };
        AutomationProperties.SetName(password, PlanUsernameAndPassword.PasswordLabel);
        AutomationProperties.SetAutomationId(password, "planSharePasswordField");
        var passwordEntry = new RefusedEntry(password, "planSharePasswordProblem");
        TextBlock passwordNote = FormBuilders.ExampleCaption(PlanUsernameAndPassword.PasswordNote);
        AutomationProperties.SetAutomationId(passwordNote, "planSharePasswordNote");

        Control first = isThePasswordAlone ? password : username;
        first.Loaded += (_, _) => first.Focus(FocusState.Programmatic);
        var content = new StackPanel { Spacing = 12, Width = NarrowWidth - 48 };
        content.Children.Add(FormBuilders.DialogExplanation(PlanUsernameAndPassword.Explanation));
        content.Children.Add(Labelled(PlanUsernameAndPassword.UsernameLabel, username, usernameNote));
        content.Children.Add(Labelled(PlanUsernameAndPassword.PasswordLabel, passwordEntry, passwordNote));

        void Check()
        {
            PlanPasswordCheck.Problem? found = PlanPasswordCheck.ProblemIn(_password);
            passwordEntry.Show(found is { } wrong ? string.Join("\n", PlanPasswordCheck.Words(wrong)) : null);
            passwordNote.Visibility = found is null ? Visibility.Visible : Visibility.Collapsed;
            DialogButtons.EnablePrimary(_dialog, isThePasswordAlone
                ? PlanPasswordCheck.CanBeUsed(_password)
                : PlanUsernameAndPassword.CanContinue(_username, _password));
        }
        username.TextChanged += (_, _) =>
        {
            if (!ReferenceEquals(_passwordBox, password)) return;   // a step that has gone
            _username = username.Text;
            Check();
        };
        password.PasswordChanged += (_, _) =>
        {
            if (!ReferenceEquals(_passwordBox, password)) return;
            _password = password.Password;
            Check();
        };
        _passwordBox = password;
        _primary = () =>
        {
            string typedName = PlanUsernameAndPassword.UsernameToSend(username.Text), typedPassword = password.Password;
            _username = typedName;
            ForgetWhatWasTyped();
            _share.AnswerTheUsernameAndPassword(typedName, typedPassword);
        };
        _close = CancelTheQuestion;
        Put(PlanUsernameAndPassword.Heading, content, PlanUsernameAndPassword.ContinueButton, PlanUsernameAndPassword.CancelButton,
            PrimaryKind.TakesEnterWhenEnabled, startsOnAButton: false);
        Check();
    }

    /// <summary>A box with its label over it and its line under it.</summary>
    private static StackPanel Labelled(string label, FrameworkElement box, TextBlock note)
    {
        var column = new StackPanel { Spacing = 4 };
        column.Children.Add(new TextBlock { Text = label });
        column.Children.Add(box);
        column.Children.Add(note);
        return column;
    }

    /// <summary>A token, in the shape every credential is asked for in.</summary>
    private void MakeCredential()
    {
        CredentialRequest request = CredentialRequests.MatchPrompt(_share.Runner.PendingQuestion)!;
        ActivityTrail.Note(ActivityTrail.Event.AskedForACredential, $"asked for the {request.FieldLabel}");
        StackPanel content = CredentialRequestPanel.Build(request);
        content.HorizontalAlignment = HorizontalAlignment.Left;   // under its question's first letter
        string placeholder = request.FieldPlaceholder.Length > 0 ? request.FieldPlaceholder : request.FieldLabel;
        Func<string> typed;
        Control field;

        void Check()
        {
            string text = typed();
            KeepWhatIsTyped(text);
            DialogButtons.EnablePrimary(_dialog, text.Trim().Length > 0);
        }

        if (request.IsSecret)
        {
            var box = new PasswordBox { PlaceholderText = placeholder, Password = TypedOr("") };
            typed = () => box.Password;
            field = box;
            box.PasswordChanged += (_, _) => Check();
        }
        else
        {
            var box = new TextBox { PlaceholderText = placeholder, Text = TypedOr(_share.Runner.SuggestedAnswer) };
            typed = () => box.Text;
            field = box;
            box.TextChanged += (_, _) => Check();
        }
        AutomationProperties.SetName(field, request.FieldLabel);
        AutomationProperties.SetAutomationId(field, "credentialField");
        field.Loaded += (_, _) => field.Focus(FocusState.Programmatic);
        var column = new StackPanel { Spacing = 4 };
        column.Children.Add(new TextBlock { Text = request.FieldLabel });
        column.Children.Add(field);
        content.Children.Add(column);

        _primary = () => SendWhatWasTyped(typed());
        _close = CancelTheQuestion;
        Put(request.Title, content, "Continue", StopQuestionWording.CancelButton, PrimaryKind.TakesEnterWhenEnabled, startsOnAButton: false);
        Check();
    }

    private void MakePlainQuestion()
    {
        var answer = new TextBox { Text = TypedOr(_share.Runner.SuggestedAnswer), PlaceholderText = "Your answer" };
        AutomationProperties.SetName(answer, "Your answer");
        answer.Loaded += (_, _) => { answer.Focus(FocusState.Programmatic); answer.SelectAll(); };
        var content = new StackPanel { Spacing = 12, Width = NarrowWidth - 48 };
        content.Children.Add(Paragraph(_share.Runner.PendingQuestion, "planShareQuestion"));
        content.Children.Add(answer);
        answer.TextChanged += (_, _) => KeepWhatIsTyped(answer.Text);
        _primary = () => SendWhatWasTyped(answer.Text);
        _close = CancelTheQuestion;
        Put("Input required", content, "Send", StopQuestionWording.CancelButton, PrimaryKind.TakesEnterWhenEnabled, startsOnAButton: false);
    }

    private string TypedOr(string suggested) =>
        _typed is { } typed && _typedFor == _share.Runner.PendingQuestion ? typed : suggested;

    private void KeepWhatIsTyped(string text)
    {
        _typed = text;
        _typedFor = _share.Runner.PendingQuestion;
    }

    private void ForgetWhatWasTyped()
    {
        _typed = null;
        _typedFor = null;
        _passwordBox = null;
        _password = "";
    }

    private void SendWhatWasTyped(string text)
    {
        ForgetWhatWasTyped();   // the same question asked again starts empty
        _share.Runner.SendLine(text);
    }

    /// <summary>
    /// Cancel on a question is Cancel of the run, not asked about again:
    /// nothing has been sent while the launcher still asks. A Stop Sharing or a
    /// Change Password not handed over then runs nothing more.
    /// </summary>
    private void CancelTheQuestion()
    {
        ForgetWhatWasTyped();
        _share.Cancel();
        Draw();
    }

    /// <summary>The two tables, the only place the share's question is answered. No button is the default.</summary>
    private void MakeFiles()
    {
        if (_share.Lists is not { IsComplete: true } lists)
        {
            // The question without its lists: nothing can be agreed to.
            _share.Runner.SendLine("n");
            return;
        }
        if (_tables is null || !ReferenceEquals(_tables.Lists, lists))
        {
            _tables = new PlanShareTables(lists, _earlierTables);
            _tablesView = null;
        }
        _tablesView ??= new PlanShareTablesView(_tables);
        // As wide as the dialog can be, less an edge of the window at each side.
        // A most, never a width: the dialog may give it less.
        _tablesView.MaxWidth = _dialog.XamlRoot.Size.Width - 96;
        _primary = () =>
        {
            if (_owesTheWarning)
            {
                _asksWithoutPassword = true;
                Draw();
            }
            else
            {
                AnswerTheTables();
            }
        };
        _close = ShareNothing;
        Put(PlanSharingWording.ListsSheetTitle, _tablesView, PlanSharing.FilesButton(_owesTheWarning), StopQuestionWording.CancelButton, PrimaryKind.NotTheDefaultYet);
    }

    /// <summary>Cancel, and Escape, over the tables and over "Share without a password?": the whole share ends, and nothing has been sent.</summary>
    private void ShareNothing()
    {
        _asksWithoutPassword = false;
        _share.Runner.SendLine("n");
    }

    /// <summary>The settled places go into the year's marker before the yes; when they cannot be written the answer is no, and the share says that it failed.</summary>
    private void AnswerTheTables()
    {
        _asksWithoutPassword = false;
        bool areKept = _tables is { } tables && PlanSharing.WriteChoices(_share.Work!.CourseFolder, tables);
        if (areKept) _share.Runner.SendLine("y");
        else _share.DeclineBecauseTheChoicesWereNotKept();
    }

    private void MakeWithoutPassword()
    {
        PlanShareTables tables = _tables!;
        FactsQuestion question = PlanSharing.WarningQuestion(tables.SharedCount, tables.HeldBackCount, tables.AnswerKeysInShared);
        _primary = AnswerTheTables;
        _back = () => { _asksWithoutPassword = false; Draw(); };
        _close = ShareNothing;
        PutTheQuestion(question, "planShareWarning", PrimaryKind.NotTheDefaultYet, ThreeButtonsWidth, PlanSharingWording.Back);
    }

    private void MakeNewPassword()
    {
        _primary = () => StartAgain(PlanShareChoice.ShareAgain);
        _close = Finish;
        PutTheQuestion(PlanSharing.NewPasswordQuestion(_earlierYearShared), "planShareNewPassword", PrimaryKind.TakesEnterWhenEnabled, NarrowWidth, back: null);
    }

    private void PutTheQuestion(FactsQuestion question, string identifier, PrimaryKind kind, double width, string? back)
    {
        StackPanel body = FactsQuestionDialog.Body(question, identifier, reportsAProblem: false);
        body.Width = Math.Min(width, _dialog.XamlRoot.Size.Width - 48) - 48;
        Put(question.Title, body, question.Action, question.Cancel, kind, back: back);
    }

    /// <summary>
    /// A run that ended with something still to do: the notice's bold sentence
    /// and its paragraphs, with no sign (ruling 221.3; the planning bar's
    /// banner keeps its own), Show Details, Try Again and Done.
    /// </summary>
    private void MakeNotice(PlanShareNotice notice, string identifier, Action? tryAgain)
    {
        var content = new StackPanel { Spacing = 12, MinWidth = NarrowWidth - 48 };
        TextBlock said = Paragraph(notice.Title, identifier, isStrong: true);
        content.Children.Add(said);
        for (int index = 0; index < notice.Lines.Count; index++) content.Children.Add(Paragraph(notice.Lines[index], $"{identifier}Line{index}"));
        SayAloud(said, string.Join(" ", notice.Lines.Prepend(notice.Title)), identifier);
        if (_share.Runner.LaunchProblem is { } problem) content.Children.Add(Paragraph(problem, "planShareLaunchProblem"));
        _primary = tryAgain;
        _close = Finish;
        Put(question: null, WithTheDetails(content, isOpen: false), tryAgain is null ? null : PlanSharingWording.TryAgain, "Done", PrimaryKind.TakesEnterWhenEnabled);
        // Grey while a later try has the course, as the bar's is: it could not start.
        _followTheRun = () => DialogButtons.EnablePrimary(_dialog, tryAgain is not null && !_share.ALaterTryHasTheCourse);
    }

    /// <summary>
    /// How it ended. A run that failed says what did not happen, then why, or,
    /// when Plantoir does not know, what to do, with Try Again, which starts
    /// the same thing again here (<c>oneSheet.failed</c>).
    /// </summary>
    private void MakeEnded()
    {
        bool isWell = _share.Ending is PlanShareEnding.Finished or PlanShareEnding.FinishedInstead;
        string? why = isWell ? null : _share.WhyItFailed;
        // A share that did reach the website: only the why is true of it.
        string? outcome = isWell ? "Done" : _share.WhatDidNotHappen ?? (why is null ? "Something went wrong" : null);
        var line = new Grid { ColumnSpacing = 8 };
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        if (isWell) line.Children.Add(new FontIcon { Glyph = Glyphs.CheckMark, FontSize = 14, Foreground = Themed("SystemFillColorSuccessBrush") });
        else line.Children.Add(RefusedEntry.Mark(14));   // ruling 222.8
        TextBlock said = Paragraph(outcome ?? why!, "planShareOutcome", isStrong: outcome is not null);
        Grid.SetColumn(said, 1);
        line.Children.Add(said);
        var content = new StackPanel { Spacing = 12, Width = NarrowWidth - 48 };
        content.Children.Add(line);
        if (outcome is not null && why is not null) content.Children.Add(Paragraph(why, "planShareExplanation"));
        IReadOnlyList<string> toDo = isWell || why is not null ? Array.Empty<string>() : PlanSharingWording.NoKnownCause;
        for (int index = 0; index < toDo.Count; index++) content.Children.Add(Paragraph(toDo[index], $"planShareWhatToDo{index}"));
        SayAloud(said, string.Join(" ", new[] { outcome, why }.OfType<string>().Concat(toDo)), "planShareOutcome");
        Grid whole = WithTheDetails(content, isOpen: !isWell && _share.TheDetailsSayMore);
        _close = Finish;
        if (isWell)
        {
            Put(question: null, whole, action: null, "Done", PrimaryKind.NotTheDefaultYet);
            return;
        }
        _primary = () => StartAgain(_share.Choice);
        Put(question: null, whole, PlanSharingWording.TryAgain, "Done", PrimaryKind.TakesEnterWhenEnabled);
        _followTheRun = () => DialogButtons.EnablePrimary(_dialog, !_share.ALaterTryHasTheCourse);
    }

    // ---- Pieces --------------------------------------------------------------

    /// <summary>The words, then the button of the details, then the details, which take what height is left, 200 at most, and scroll.</summary>
    private Grid WithTheDetails(StackPanel content, bool isOpen)
    {
        if (_consoleHolder is { } holder) holder.Content = null;   // an element is in one place at a time
        var scroll = new ScrollViewer
        {
            Content = _console, Padding = new Thickness(12), VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Background = Themed("LayerFillColorDefaultBrush"),
        };
        var room = new RoomOffered(scroll, takesTheWidth: false) { MaxHeight = 200, Margin = new Thickness(0, 12, 0, 0) };
        var words = new Button { Padding = new Thickness(0), Background = null, BorderThickness = new Thickness(0), Margin = new Thickness(0, 12, 0, 0) };
        AutomationProperties.SetAutomationId(words, "planShareDetails");
        void Show(bool open)
        {
            scroll.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            room.Visibility = scroll.Visibility;
            words.Content = TaskDetailsWording.For(open);
            if (open) DrawTheConsole();
        }
        words.Click += (_, _) => Show(scroll.Visibility != Visibility.Visible);
        var whole = new Grid { Width = content.Width, MinWidth = content.MinWidth };
        foreach (FrameworkElement part in new FrameworkElement[] { content, words, room })
        {
            Grid.SetRow(part, whole.RowDefinitions.Count);
            whole.RowDefinitions.Add(new RowDefinition { Height = part == room ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
            whole.Children.Add(part);
        }
        _details = words;
        _consoleScroll = scroll;
        _consoleHolder = scroll;
        Show(isOpen);
        return whole;
    }

    /// <summary>The newest line stays in view, unless the teacher has scrolled up to read.</summary>
    private void DrawTheConsole()
    {
        string text = _share.Runner.Transcript.DisplayText;
        if (_console.Text == text || _consoleScroll is not { } scroll) return;
        bool follows = scroll.ScrollableHeight - scroll.VerticalOffset <= 24;
        _console.Text = text;
        if (!follows) return;
        scroll.UpdateLayout();
        scroll.ChangeView(null, scroll.ScrollableHeight, null, disableAnimation: true);
    }

    /// <summary>The dialog is already up when its step changes, so nothing else tells Narrator that its words are new.</summary>
    private static void SayAloud(TextBlock said, string aloud, string identifier) =>
        said.Loaded += (_, _) => FrameworkElementAutomationPeer.CreatePeerForElement(said)?.RaiseNotificationEvent(
            AutomationNotificationKind.Other, AutomationNotificationProcessing.All, aloud, identifier);

    private static TextBlock Paragraph(string text, string identifier, bool isStrong = false)
    {
        var line = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap };
        if (isStrong) line.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        AutomationProperties.SetAutomationId(line, identifier);
        return line;
    }

    private static Brush Themed(string key) => (Brush)Application.Current.Resources[key];
}

/// <summary>A notice on the planning bar, with its sign. The dialog says the same words with none (<c>PlanShareDialog.MakeNotice</c>, ruling 221.3).</summary>
public static class PlanShareNoticeView
{
    // MARK: - Functions

    /// <summary>An InfoBar that stays until what it says is no longer true (Microsoft, InfoBar: "closed ... when the status is resolved").</summary>
    public static InfoBar Make(PlanShareNotice notice, string identifier, Button? tryAgain = null)
    {
        var bar = new InfoBar
        {
            IsOpen = true,
            IsClosable = false,
            Severity = notice.IsCaution ? InfoBarSeverity.Warning : InfoBarSeverity.Informational,
            Title = notice.Title,
            // One paragraph to a line: a notice is never one block of words.
            Message = string.Join("\n\n", notice.Lines),
        };
        StatusColour.WearItsSign(bar);
        if (tryAgain is not null) bar.ActionButton = tryAgain;
        AutomationProperties.SetAutomationId(bar, identifier);
        return bar;
    }
}
