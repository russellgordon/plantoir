using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;

namespace Plantoir.Views;

/// <summary>
/// "When does this class meet?" — entered once per section.
///
/// Supports three routes:
/// 1. Type or paste (column of dates or comma-separated dates)
/// 2. A file (.csv, .ics)
/// 3. A Google Sheet (shared link)
///
/// Parses dates safely via SectionScheduleSource and saves to TimetableMemory.
/// </summary>
public sealed class SectionScheduleDialog : ContentDialog
{
    public IReadOnlyList<DateOnly>? SavedDates { get; private set; }
    public string? SavedSource { get; private set; }

    private readonly string _workspacePath;
    private readonly Course _course;
    private readonly int _sectionNumber;

    private readonly RadioButtons _routePicker = new();
    private readonly StackPanel _typedPanel = new() { Spacing = 6 };
    private readonly StackPanel _filePanel = new() { Spacing = 6 };
    private readonly StackPanel _sheetPanel = new() { Spacing = 6 };

    /// <summary>The sheet link's name: the mac's <c>AccessibilityNames.googleSheetAddress</c>.</summary>
    public const string GoogleSheetAddressName = "Google Sheet address";

    /// <summary>The source box's name, the mac's label for it.</summary>
    public const string WhereTheseCameFromName = "Where these came from";

    /// <summary>The most a read's answer is tall before it scrolls: twelve lines, more than the rows need.</summary>
    private const double MostOfAnAnswer = 230;

    /// <summary>
    /// Set once the focus has first come into the dialog (see the constructor):
    /// from then on every focus move is the teacher's, whoever makes it.
    /// </summary>
    private bool _theFirstFocusHasArrived;

    private readonly TextBox _typedBox = new()
    {
        AcceptsReturn = true,
        TextWrapping = TextWrapping.Wrap,
        MinHeight = 120,
        MaxHeight = 200,
        FontFamily = new FontFamily("Consolas, Courier New, monospace"),
        PlaceholderText = "2026-09-08\n2026-09-10\n2026-09-14…",
    };

    private string? _pickedFilePath;
    private readonly TextBlock _chosenFileLabel = new()
    {
        Text = "No file chosen",
        FontSize = 13,
        VerticalAlignment = VerticalAlignment.Center,
        TextTrimming = TextTrimming.CharacterEllipsis,
    };

    private readonly TextBox _sheetUrlBox = new()
    {
        PlaceholderText = "https://docs.google.com/spreadsheets/d/…/edit",
    };

    private readonly TextBox _sourceBox = new()
    {
        PlaceholderText = "e.g. timetable.xlsx, block H, or pasted by hand",
    };

    private readonly StackPanel _orderingPanel = new() { Spacing = 8, Visibility = Visibility.Collapsed };
    private readonly TextBlock _orderingPrompt = new() { FontSize = 13, TextWrapping = TextWrapping.Wrap };
    private readonly Button _dayFirstBtn = new() { Content = "Day First" };
    private readonly Button _monthFirstBtn = new() { Content = "Month First" };
    private OrderingQuestion? _pendingQuestion;

    private readonly TextBlock _statusBlock = new()
    {
        FontSize = 13,
        TextWrapping = TextWrapping.Wrap,
        MinHeight = 24,
    };

    /// <summary>
    /// What would be remembered, in rows (ruling 222.12), in the same place as
    /// <see cref="_statusBlock"/>: one of the two is seen at a time.
    /// </summary>
    private readonly StackPanel _planRows = new() { Visibility = Visibility.Collapsed };

    /// <summary>
    /// Whether a read is under way. Read the Dates and Remember These Dates are
    /// both greyed while it is, and no second read starts, so two reads never
    /// race for what is remembered (#1064's review; the mac's <c>isFetching</c>).
    /// </summary>
    private bool _isReading;

    /// <summary>
    /// Counts what the teacher has changed about WHERE the dates come from (the
    /// route, the typed text, the file, the sheet's address). A sheet's answer
    /// for an older count is not used: it is not what is asked for now.
    /// </summary>
    private int _askedFor;

#if DEBUG
    /// <summary>
    /// A UI test's (#1064): when set, a Google Sheet's read waits for this file
    /// and takes its lines as the sheet's, and Google is never asked. Set only
    /// by the app's <c>--class-dates-sheet-answers-from-for-tests</c>, in
    /// <c>App.xaml.cs</c>'s Debug block.
    /// </summary>
    public static string? SheetAnswersFromForTests { get; set; }
#endif

    private IReadOnlyList<DateOnly>? _parsedDates;

    /// <summary>What was read, which knows where it came from when the teacher does not say.</summary>
    private ScheduleReading? _reading;

    /// <summary>The file's name as Plantoir put it in the source box; the teacher's own words there are never changed.</summary>
    private string _filesName = "";
    private ColumnOrdering? _chosenOrdering;

    /// <summary>What was remembered for the section when the dates were read: what they would replace.</summary>
    private TimetableMemory? _replacing;

    private readonly IntPtr _hwnd;

    public SectionScheduleDialog(string workspacePath, Course course, int sectionNumber, IntPtr hwnd = default, string reason = "")
    {
        _workspacePath = workspacePath;
        _course = course;
        _sectionNumber = sectionNumber;
        _hwnd = hwnd;

        Title = $"When does {course.Code} Section {sectionNumber} meet?";
        // The mac's words (#491 item 9). Read, THEN remember (item 2): Remember
        // These Dates is live only once dates have been read, so it never sits
        // greyed while looking like the default.
        PrimaryButtonText = "Remember These Dates";
        SecondaryButtonText = "Read the Dates";
        CloseButtonText = "Cancel";
        DialogHelp.Give(this, DialogHelpPages.ClassDates);

        PrimaryButtonClick += OnPrimaryButtonClick;
        SecondaryButtonClick += OnSecondaryButtonClick;

        BuildContent(reason);
        RefreshButtons();

        // The keyboard starts in the dates box, the mac's (#997, ClassDatesBoxKeyTests;
        // #1024 here): the sheet opens on Type or paste, and the box is what
        // the teacher came to fill. Tab then leaves the box for "Where these
        // came from" (a TextBox types no tab), as the mac's ruling Q-C asks.
        //
        // The dialog places its own first focus, on the route picker, and
        // only that one placement is sent to the box: the first focus move
        // that comes INTO the dialog from outside it. Every later move stays
        // where it was going, whoever makes it. Measured in VM B on
        // 2026-11-20 (notes, "Class Dates' keys"): a UI Automation SetFocus,
        // and Narrator moving its cursor with focus following it, arrive as
        // FocusState.Programmatic, the same as the dialog's own placement,
        // so the state cannot tell them apart and is not read. The
        // placement came before Opened in some opens and after it in
        // others, and when the dialog was opened from the keyboard it was
        // raised only on FocusManager.GettingFocus, never on the dialog's
        // own GettingFocus; so the app-wide event is the one listened to,
        // from now until the dialog closes, and nothing is focused on
        // Opened. GettingFocus with TrySetNewFocusedElement is WinUI's
        // documented place to change where focus lands, so nothing waits.
        //
        // The app-wide event is static, so the dialog listens only for the
        // length of one ShowWithTheFirstFocusInTheBoxAsync, and a finally
        // leaves it on every way out, a ShowAsync that throws included
        // (review 2's L5). Loaded is too late to join: measured in VM B on
        // 2026-11-20, the placement came before Loaded in both a keyboard
        // and a UI Automation open.
    }

    /// <summary>
    /// Show the dialog with its first placement sent to the dates box. The
    /// dialog listens to <c>FocusManager.GettingFocus</c> only inside this
    /// call and stops in a finally, so a ShowAsync that throws (another
    /// dialog already open on the same XamlRoot) leaves nothing joined to the
    /// static event.
    /// </summary>
    public async Task<ContentDialogResult> ShowWithTheFirstFocusInTheBoxAsync()
    {
        StartListeningForTheFirstFocus();
        try
        {
            return await ShowAsync();
        }
        finally
        {
            StopListeningForTheFirstFocus();
        }
    }

    /// <summary>Whether this dialog is listening to the app-wide <c>FocusManager.GettingFocus</c> (it is only while shown).</summary>
    private bool _isListeningForTheFirstFocus;

    private void StartListeningForTheFirstFocus()
    {
        if (_isListeningForTheFirstFocus) return;
        FocusManager.GettingFocus += SendTheFirstFocusToTheBox;
        _isListeningForTheFirstFocus = true;
    }

    private void StopListeningForTheFirstFocus()
    {
        FocusManager.GettingFocus -= SendTheFirstFocusToTheBox;
        _isListeningForTheFirstFocus = false;
    }

    /// <summary>
    /// The dialog's first placement of the focus goes to the dates box while
    /// the route is Type or paste; nothing after it is touched (see the
    /// constructor). A move between two places outside the dialog, such as
    /// the menu closing, is not the first focus and is left alone. Only the
    /// dialog's OWN placement is moved (review 2's L4): it lands on the route
    /// picker, where the dialog puts its first focus, and is made neither by
    /// the pointer nor by a key that moves focus in a direction. If the
    /// dialog opened without placing focus, the person's own first click or
    /// key is the first move in, and it stays where they sent it. The rule is
    /// <see cref="DialogFirstFocus"/>, tested in Plantoir.Tests.
    /// </summary>
    private void SendTheFirstFocusToTheBox(object? sender, GettingFocusEventArgs args)
    {
        bool landsInTheDialog = IsInThisDialog(args.NewFocusedElement);
        bool comesFromInside = IsInThisDialog(args.OldFocusedElement);
        bool isThePlacement = DialogFirstFocus.IsTheDialogsOwnFirstPlacement(
            theFirstFocusHasArrived: _theFirstFocusHasArrived,
            landsInTheDialog: landsInTheDialog,
            comesFromInsideTheDialog: comesFromInside,
            landsWhereTheDialogPlacesItsFirstFocus: IsInside(_routePicker, args.NewFocusedElement),
            madeByThePersonsPointer: args.FocusState == FocusState.Pointer,
            madeByAKeyThatMovesFocus: args.Direction != FocusNavigationDirection.None);
        if (DialogFirstFocus.IsTheFirstMoveIntoTheDialog(_theFirstFocusHasArrived, landsInTheDialog, comesFromInside))
            _theFirstFocusHasArrived = true;
        if (isThePlacement && _routePicker.SelectedIndex == 0 && !ReferenceEquals(args.NewFocusedElement, _typedBox))
            args.TrySetNewFocusedElement(_typedBox);
    }

    /// <summary>Whether an element is this dialog or inside it, by its visual parents.</summary>
    private bool IsInThisDialog(DependencyObject? element) => IsInside(this, element);

    /// <summary>Whether an element is <paramref name="container"/> or inside it, by its visual parents.</summary>
    private static bool IsInside(DependencyObject container, DependencyObject? element)
    {
        for (var step = element; step is not null; step = VisualTreeHelper.GetParent(step))
            if (ReferenceEquals(step, container)) return true;
        return false;
    }

    /// <summary>
    /// Which button can be pressed and which takes Enter (#491 item 2). Before
    /// a read, Remember These Dates is greyed and Read the Dates is the
    /// default — EXCEPT while dates are being typed: the box needs Enter for
    /// a new line, so no button takes it there (the mac's
    /// <c>isTheDefault: route != .typed</c>; measured here, Enter in a
    /// multi-line box inserts a line and presses nothing, but the rule is kept
    /// so it does not depend on that). Once dates are read, Remember These
    /// Dates is the default. While a read is under way both are greyed (#1064).
    /// Remember These Dates is greyed too when it would do nothing.
    /// </summary>
    private void RefreshButtons()
    {
        bool read = _parsedDates is { Count: > 0 } && !_isReading;
        IsSecondaryButtonEnabled = !_isReading;
        if (!read || NothingWouldChange) DefaultButton = _isReading || _routePicker.SelectedIndex == 0 ? ContentDialogButton.None : ContentDialogButton.Secondary;
        DialogButtons.EnablePrimary(this, read && !NothingWouldChange);
    }

    private void BuildContent(string reason)
    {
        // Each box has a name of its own, the mac's words (#993 D41, #1012,
        // #1020): a placeholder is a hint that goes as the teacher types.
        AutomationProperties.SetName(_typedBox, ClassDatesDialogWords.DatesBoxName(_course.Configuration.ClassNoun));
        AutomationProperties.SetAutomationId(_typedBox, "sectionScheduleTypedField");
        AutomationProperties.SetName(_sheetUrlBox, GoogleSheetAddressName);
        AutomationProperties.SetAutomationId(_sheetUrlBox, "sectionScheduleGoogleSheetField");
        AutomationProperties.SetName(_sourceBox, WhereTheseCameFromName);
        AutomationProperties.SetAutomationId(_sourceBox, "sectionScheduleSourceField");

        // The form scrolls; what a read says stays whole under it. A
        // ContentDialog cuts off what does not fit, and the plan's last line is
        // the one that says which dates would be replaced. The trailing margin
        // keeps the scroll bar off the boxes.
        var form = new StackPanel { Spacing = 14, Margin = new Thickness(0, 0, 16, 0) };

        // No sentence explains the dialog (ruling 225.4, #886): only the line
        // that says which command asked for the dates, when one did.
        if (!string.IsNullOrWhiteSpace(reason))
        {
            var reasonBlock = new TextBlock
            {
                Text = reason,
                FontSize = 12,
                Opacity = 0.7,
                TextWrapping = TextWrapping.Wrap,
            };
            AutomationProperties.SetAutomationId(reasonBlock, "sectionScheduleReason");
            form.Children.Add(reasonBlock);
        }

        // Route Picker
        _routePicker.ItemsSource = new[] { "Type or paste", "A file", "A Google Sheet" };
        _routePicker.SelectedIndex = 0;
        _routePicker.SelectionChanged += (_, _) => OnRouteChanged();
        _routePicker.MaxColumns = 3;
        form.Children.Add(_routePicker);

        // 1. Type / Paste Panel
        _typedPanel.Children.Add(new TextBlock
        {
            Text = "One date per line. A heading row and blank lines are fine.",
            FontSize = 12,
            Opacity = 0.7,
        });
        _typedPanel.Children.Add(_typedBox);
        _typedBox.TextChanged += (_, _) => ResetParsed();
        form.Children.Add(_typedPanel);

        // 2. File Panel
        _filePanel.Children.Add(new TextBlock
        {
            Text = SectionScheduleSource.FileCaption,
            FontSize = 12,
            Opacity = 0.7,
        });
        var chooseFileRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        var chooseBtn = new Button { Content = "Choose a File…" };
        chooseBtn.Click += OnChooseFileClicked;
        chooseFileRow.Children.Add(chooseBtn);
        chooseFileRow.Children.Add(_chosenFileLabel);
        _filePanel.Children.Add(chooseFileRow);
        _filePanel.Visibility = Visibility.Collapsed;
        form.Children.Add(_filePanel);

        // 3. Google Sheet Panel
        _sheetPanel.Children.Add(new TextBlock
        {
            Text = "Paste the sheet’s address, straight out of your browser’s address bar.",
            FontSize = 12,
            Opacity = 0.7,
        });
        _sheetPanel.Children.Add(_sheetUrlBox);
        _sheetUrlBox.TextChanged += (_, _) => ResetParsed();
        _sheetPanel.Children.Add(new TextBlock
        {
            Text = "Reading a Google Sheet sends the link to Google over the internet. It is the only thing Plantoir’s assistant does that leaves this PC — the other two ways above stay here.",
            FontSize = 12,
            Opacity = 0.7,
            TextWrapping = TextWrapping.Wrap,
        });
        _sheetPanel.Children.Add(new TextBlock
        {
            Text = "The sheet has to be shared: in the sheet, Share ▸ General access ▸ “Anyone with the link”.",
            FontSize = 12,
            Opacity = 0.6,
            TextWrapping = TextWrapping.Wrap,
        });
        _sheetPanel.Visibility = Visibility.Collapsed;
        form.Children.Add(_sheetPanel);

        // Source Field
        var sourceLabel = new TextBlock
        {
            Text = "Where these came from (for your notes):",
            FontSize = 12,
            Opacity = 0.8,
        };
        form.Children.Add(sourceLabel);
        form.Children.Add(_sourceBox);
        // The plan names the source, so it follows the box while it is shown.
        _sourceBox.TextChanged += (_, _) => ShowThePlan();

        var main = new StackPanel { Spacing = 14, MinWidth = 460, MaxWidth = 560 };
        var formScroller = new ScrollViewer { Content = form };
        AutomationProperties.SetAutomationId(formScroller, "sectionScheduleForm");
        main.Children.Add(formScroller);

        // Ordering Question
        _orderingPanel.Children.Add(_orderingPrompt);
        var orderingButtons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        _dayFirstBtn.Click += (_, _) => AnswerOrdering(ColumnOrdering.DayThenMonth);
        _monthFirstBtn.Click += (_, _) => AnswerOrdering(ColumnOrdering.MonthThenDay);
        orderingButtons.Children.Add(_dayFirstBtn);
        orderingButtons.Children.Add(_monthFirstBtn);
        _orderingPanel.Children.Add(orderingButtons);
        main.Children.Add(_orderingPanel);

        // Status / Feedback
        // The rows to check, or a sentence. A list of refused lines can be long,
        // so past MostOfAnAnswer it scrolls too.
        AutomationProperties.SetAutomationId(_statusBlock, "sectionSchedulePlan");
        var answer = new StackPanel();
        answer.Children.Add(StatusColour.WithItsMarkWhenItFailed(_statusBlock));
        answer.Children.Add(_planRows);
        var statusScroller = new ScrollViewer { Content = answer, MaxHeight = MostOfAnAnswer };
        AutomationProperties.SetAutomationId(statusScroller, "sectionSchedulePlanScroller");
        main.Children.Add(statusScroller);

        Content = main;
        DialogScroller.KeepTheRestOnScreen(this, main, formScroller);
    }

    private void OnRouteChanged()
    {
        int index = _routePicker.SelectedIndex;
        _typedPanel.Visibility = index == 0 ? Visibility.Visible : Visibility.Collapsed;
        _filePanel.Visibility = index == 1 ? Visibility.Visible : Visibility.Collapsed;
        _sheetPanel.Visibility = index == 2 ? Visibility.Visible : Visibility.Collapsed;

        NameTheFile(index == 1 ? Path.GetFileName(_pickedFilePath) : null);
        ResetParsed();
    }

    /// <summary>
    /// A chosen file's name stands in the source box, to add to ("block H").
    /// It goes when the dates come another way. Words the teacher typed stay.
    /// </summary>
    private void NameTheFile(string? name)
    {
        if (!string.IsNullOrWhiteSpace(_sourceBox.Text) && _sourceBox.Text != _filesName) return;
        _filesName = name ?? "";
        _sourceBox.Text = _filesName;
    }

    private void ResetParsed()
    {
        _askedFor++;
        _parsedDates = null;
        _pendingQuestion = null;
        _chosenOrdering = null;
        _orderingPanel.Visibility = Visibility.Collapsed;
        SayNothing();
        RefreshButtons();
    }

    private async void OnChooseFileClicked(object sender, RoutedEventArgs e)
    {
        var picker = new Windows.Storage.Pickers.FileOpenPicker();
        if (_hwnd != IntPtr.Zero)
        {
            WinRT.Interop.InitializeWithWindow.Initialize(picker, _hwnd);
        }
        foreach (string ending in SectionScheduleSource.FileEndings) picker.FileTypeFilter.Add(ending);

        var file = await picker.PickSingleFileAsync();
        if (file is not null)
        {
            _pickedFilePath = file.Path;
            _chosenFileLabel.Text = file.Name;
            NameTheFile(file.Name);
            ResetParsed();
        }
    }

    private async void OnSecondaryButtonClick(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        args.Cancel = true; // keep dialog open; no deferral is held across the reading (#1064)
        await ReadDatesAsync();
    }

    private async void OnPrimaryButtonClick(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        // A safety net: the button is greyed until dates are read, but if
        // it is pressed with none (or they were cleared underneath), read now,
        // as Read the Dates does: the dates found are shown, to be saved by the
        // next press. No deferral is held across the reading (#1064).
        if (_parsedDates is null || _parsedDates.Count == 0)
        {
            args.Cancel = true;
            await ReadDatesAsync();
            return;
        }

        string source = WhereTheyCameFrom;
        var today = DateOnly.FromDateTime(DateTime.Now);

        // What TimetableMemory.Read would not believe, Write refuses; say
        // which date rather than "could not save" (#144).
        if (TimetableMemory.EveryUnbelievable(_parsedDates, today) is { Count: > 0 } impossible)
        {
            SayWhatIsWrong(ClassDatesDialogWords.CannotBeADate(impossible, _course, _sectionNumber));
            args.Cancel = true;
            return;
        }

        var written = TimetableMemory.WriteDown(_workspacePath, _course.Code, _sectionNumber, _parsedDates, source, today);
        if (written.Remembered)
        {
            SavedDates = _parsedDates;
            SavedSource = source;
            // The dates went in and what their file held is kept beside
            // it as a hidden file (#899 W7b1, review 1, MEDIUM 1): said
            // here, the mac's savedWithWhatItHeldKept words, and the
            // sheet stays open so it is read; Save again closes it, the
            // same dates changing nothing.
            if (written.WhatWasKept is { } kept)
            {
                Say(TimetableMemory.RememberedWithWhatItHeldKept(_course, _sectionNumber, kept), StatusKind.Warning);
                args.Cancel = true;
            }
        }
        else
        {
            SayWhatIsWrong(written.RefusedForAnotherChange
                                ?? AssistWording.ClassDatesCouldNotBeSaved(_course.Code, _sectionNumber.ToString(), _course.Configuration.ClassNoun));
            args.Cancel = true;
        }
    }

    /// <summary>One read at a time: a press while one is under way does nothing, and the buttons are right again when it ends.</summary>
    private async Task ReadDatesAsync()
    {
        if (_isReading) return;
        _isReading = true;
        try
        {
            await ReadWhatIsAskedForAsync();
        }
        finally
        {
            _isReading = false;
            RefreshButtons();
        }
    }

    private async Task<bool> ReadWhatIsAskedForAsync()
    {
        int askedFor = _askedFor;
        _parsedDates = null;   // a read that fails leaves nothing to remember
        SayNothing();
        _orderingPanel.Visibility = Visibility.Collapsed;
        _pendingQuestion = null;

        try
        {
            int route = _routePicker.SelectedIndex;
            ScheduleOutcome outcome;

            if (route == 0)
            {
                string text = _typedBox.Text.Trim();
                if (string.IsNullOrEmpty(text))
                {
                    SayWhatIsNeededFirst("Please type or paste some dates first.");
                    return false;
                }
                outcome = SectionScheduleSource.ReadTypedText(text, _chosenOrdering, _course.Configuration.ClassNoun);
            }
            else if (route == 1)
            {
                if (string.IsNullOrEmpty(_pickedFilePath) || !File.Exists(_pickedFilePath))
                {
                    SayWhatIsNeededFirst("Please choose a file first.");
                    return false;
                }
                outcome = SectionScheduleSource.ReadFromFile(_pickedFilePath, _chosenOrdering, _course.Configuration.ClassNoun);
            }
            else
            {
                string url = _sheetUrlBox.Text.Trim();
                if (string.IsNullOrEmpty(url))
                {
                    SayWhatIsNeededFirst("Please enter a Google Sheet address.");
                    return false;
                }

                var csvUri = SectionScheduleSource.CsvUrlForGoogleSheetLink(url);
                // The one wait in a read, so the one time the buttons are seen
                // greyed; typed text and a file are read before anything else
                // can be pressed.
                RefreshButtons();
                string csv = await SheetsLines(csvUri);
                if (askedFor != _askedFor) return false;
                outcome = SectionScheduleSource.ReadGoogleSheet(csv, _chosenOrdering, _course.Configuration.ClassNoun);
            }

            if (outcome is ScheduleOutcome.Question q)
            {
                _pendingQuestion = q.OrderingQuestion;
                _orderingPrompt.Text = q.OrderingQuestion.Prompt;
                _dayFirstBtn.Content = $"Day First ({q.OrderingQuestion.DayFirstShort})";
                _monthFirstBtn.Content = $"Month First ({q.OrderingQuestion.MonthFirstShort})";
                _orderingPanel.Visibility = Visibility.Visible;
                return false;
            }

            if (outcome is ScheduleOutcome.Dates d)
            {
                _reading = d.Reading;
                _parsedDates = d.Reading.Dates;
                if (_parsedDates.Count == 0)
                {
                    SayWhatIsWrong("No dates were found in that input.");
                    return false;
                }

                _replacing = TimetableMemory.Read(_workspacePath, _course.Code, _sectionNumber);
                ShowThePlan();
                return true;
            }

            return false;
        }
        catch (Exception) when (askedFor != _askedFor)
        {
            return false;   // about a sheet no longer asked for: nothing to say
        }
        catch (AssistRefusal refusal)
        {
            SayWhatIsWrong(refusal.Message);
            return false;
        }
        catch (Exception ex)
        {
            SayWhatIsWrong($"Could not read dates: {ex.Message}");
            return false;
        }
    }

    /// <summary>Where the dates came from, as it is remembered and as the plan says it.</summary>
    private string WhereTheyCameFrom => _reading?.CameFrom(_sourceBox.Text) ?? _sourceBox.Text.Trim();

    /// <summary>The dates read are the ones remembered, from the same place.</summary>
    private bool NothingWouldChange =>
        _parsedDates is { Count: > 0 } dates && ClassDatesDialogWords.Rows(dates, WhereTheyCameFrom, _replacing).Count == 0;

    /// <summary>What Remember These Dates would do with the dates read: rows to check, or that nothing would change.</summary>
    private void ShowThePlan()
    {
        if (_parsedDates is not { Count: > 0 } dates) return;
        RefreshButtons();
        var rows = ClassDatesDialogWords.Rows(dates, WhereTheyCameFrom, _replacing);
        if (rows.Count == 0)
        {
            Say(ClassDatesDialogWords.AlreadyRecorded(dates.Count, _course, _sectionNumber), null);
            return;
        }
        SayNothing();
        _planRows.Children.Add(FactsQuestionDialog.TheFacts(rows, "sectionSchedulePlan"));
        _planRows.Visibility = Visibility.Visible;
        _statusBlock.Visibility = Visibility.Collapsed;
    }

    /// <summary>A sentence where the rows would be: why the dates cannot be read or remembered, after the red circle (ruling 282.2).</summary>
    private void SayWhatIsWrong(string words)
    {
        Say(words, StatusKind.Blocking);
        StatusColour.WearThatItFailed(_statusBlock);
    }

    /// <summary>What to give before any dates can be read. Nothing was tried, so nothing failed: no circle.</summary>
    private void SayWhatIsNeededFirst(string words) => Say(words, StatusKind.Blocking);

    /// <summary>Neither the rows nor a sentence.</summary>
    private void SayNothing() => Say("", null);

    /// <summary>A sentence, with any rows taken away: the two are never seen together.</summary>
    private void Say(string words, StatusKind? kind)
    {
        _planRows.Children.Clear();
        _planRows.Visibility = Visibility.Collapsed;
        StatusColour.Say(_statusBlock, words, kind);
        _statusBlock.Visibility = Visibility.Visible;
    }

    /// <summary>What the shared sheet holds, as Google gives it.</summary>
    private static async Task<string> SheetsLines(Uri csvUri)
    {
#if DEBUG
        if (SheetAnswersFromForTests is { } answer)
        {
            await Task.Run(() => LinksChecklistDialog.HoldForTestsUntil(answer));
            return await File.ReadAllTextAsync(answer);
        }
#endif
        // Read whatever the status: a sheet that is not shared may come back
        // as a refusal with Google's sign-in page in it, which is what says so.
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
            using HttpResponseMessage response = await http.GetAsync(csvUri);
            return SectionScheduleSource.DecodedText(await response.Content.ReadAsByteArrayAsync());
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or IOException)
        {
            throw new AssistRefusal(SectionScheduleSource.CouldNotFetch(error));
        }
    }

    private async void AnswerOrdering(ColumnOrdering ordering)
    {
        _chosenOrdering = ordering;
        _orderingPanel.Visibility = Visibility.Collapsed;
        await ReadDatesAsync();
    }
}
