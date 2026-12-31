using System.Text.RegularExpressions;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Tests;

/// <summary>#824: which step the one dialog of a share shows, and what its window and the course's row do with it.</summary>
public sealed class PlanShareDialogStepTests
{
    // MARK: - Stored properties

    private const string ListsQuestion = "Share these files with anyone who has the address? [y/N]: ";
    private static readonly PlanShareDialogFacts Running = new(IsUnderWay: true, CancelIsGrey: false, Question: null, AsksToStop: false, AsksWithoutPassword: false);
    private static readonly PlanShareDialogFacts Over = Running with { IsUnderWay = false };

    // MARK: - Functions

    private static string AppSource(params string[] parts) =>
        File.ReadAllText(Path.Combine(new[] { ContractLoader.RepositoryRoot, "windows-app", "Plantoir" }.Concat(parts).ToArray())).Replace("\r\n", "\n");

    [Fact]
    public void WhileItRunsTheDialogShowsWhatIsAsked()
    {
        Assert.Equal(PlanShareDialogStep.Working, Running.Step);
        Assert.Equal(PlanShareDialogStep.Files, (Running with { Question = ListsQuestion }).Step);
        Assert.Equal(PlanShareDialogStep.WithoutPassword, (Running with { Question = ListsQuestion, AsksWithoutPassword = true }).Step);
        Assert.Equal(PlanShareDialogStep.PlainQuestion, (Running with { Question = "Which one? " }).Step);
        Assert.Equal(PlanShareDialogStep.StopQuestion, (Running with { AsksToStop = true }).Step);
    }

    /// <summary>#1019: one step for both, at whichever of the two the launcher is; a token keeps its own.</summary>
    [Theory]
    [InlineData("Choose a username for these unit plans", PlanShareDialogStep.UsernameAndPassword)]
    [InlineData("Please choose a username of 1 to 32 letters, digits, dots, dashes or underscores", PlanShareDialogStep.UsernameAndPassword)]
    [InlineData("Choose a password for these unit plans (8 to 64 characters)", PlanShareDialogStep.UsernameAndPassword)]
    [InlineData("Please choose a password of 8 to 64 letters, digits, spaces or symbols", PlanShareDialogStep.UsernameAndPassword)]
    [InlineData("Paste Cloudflare token", PlanShareDialogStep.Credential)]
    public void TheUsernameAndThePasswordHaveOneStep(string question, PlanShareDialogStep step) =>
        Assert.Equal(step, (Running with { Question = question }).Step);

    /// <summary><c>lastNameStep</c>: before anything runs, and only then.</summary>
    [Fact]
    public void TheLastNameHasAStepBeforeAnythingRuns()
    {
        Assert.Equal(PlanShareDialogStep.LastName, (Over with { AsksForTheLastName = true }).Step);
        Assert.Equal(PlanShareDialogStep.Working, (Running with { AsksForTheLastName = true }).Step);
    }

    /// <summary>
    /// The step of both boxes: Continue waits for both, what is typed is kept
    /// when the step is made again and exactly as typed, the username's line is
    /// always there and has no condition, and the password is forgotten as it is sent.
    /// </summary>
    [Fact]
    public void BothBoxesAreInOneStepAndKeepWhatIsTyped()
    {
        string dialog = AppSource("Views", "PlanShareDialog.cs");
        string step = Method(dialog, "private void MakeUsernameAndPassword()");
        Assert.Contains("new TextBox { Text = _username,", step);
        Assert.Contains("new PasswordBox { Password = _password }", step);
        Assert.Contains(": PlanUsernameAndPassword.CanContinue(_username, _password));", step);
        Assert.Contains("_password = password.Password;", step);
        Assert.Contains("content.Children.Add(Labelled(PlanUsernameAndPassword.UsernameLabel, username, usernameNote));", step);
        Assert.DoesNotContain("usernameNote.Visibility", step);
        Assert.Contains("passwordNote.Visibility = found is null ? Visibility.Visible : Visibility.Collapsed;", step);
        Assert.Contains("_close = CancelTheQuestion;", step);
        int forgets = step.IndexOf("ForgetWhatWasTyped();", StringComparison.Ordinal);
        int sends = step.IndexOf("_share.AnswerTheUsernameAndPassword(typedName, typedPassword);", StringComparison.Ordinal);
        Assert.True(forgets > 0 && forgets < sends, $"{forgets}, {sends}");
        Assert.Contains("_password = \"\";", Method(dialog, "private void ForgetWhatWasTyped()"));
        Assert.Contains("typedName = PlanUsernameAndPassword.UsernameToSend(username.Text), typedPassword = password.Password;", step);
        Assert.Equal("planner", PlanUsernameAndPassword.UsernameToSend(" planner "));
        Assert.DoesNotContain("Trim()", step);
    }

    [Fact]
    public void CancelOnTheLastNameStartsNothing()
    {
        string step = Method(AppSource("Views", "PlanShareDialog.cs"), "private void MakeLastName()");
        Assert.Contains("DialogButtons.EnablePrimary(_dialog, WebsiteAddress.LastNameCanBeUsed(_lastName));", step);
        Assert.Contains("_share.ForgetThePress();", step);
        Assert.DoesNotContain("_share.Cancel();", step);
    }

    [Fact]
    public void AStopQuestionGoesOnceItIsTooLate() =>
        Assert.Equal(PlanShareDialogStep.Working, (Running with { AsksToStop = true, CancelIsGrey = true }).Step);

    [Fact]
    public void WhenItIsOverTheDialogSaysOnlyWhatIsStillSo()
    {
        Assert.Equal(PlanShareDialogStep.Ended, (Over with { Ending = PlanShareEnding.Failed }).Step);
        Assert.Equal(PlanShareDialogStep.NotPutBack, (Over with { Ending = PlanShareEnding.NotPutBack }).Step);
        Assert.Equal(PlanShareDialogStep.StillOpen, (Over with { Ending = PlanShareEnding.Failed, IsStillOpen = true }).Step);
        Assert.Equal(PlanShareDialogStep.NewPassword, (Over with { Ending = PlanShareEnding.Finished, OwesTheNewPasswordQuestion = true }).Step);
        Assert.Equal(PlanShareDialogStep.Closed, (Over with { Ending = PlanShareEnding.NotPutBack, HasNothingToTell = true }).Step);
    }

    /// <summary>
    /// Cancel asks only about a share (ruling 209.13), by the work the dialog
    /// shows now; and what it says of one not put back follows the cause (209.24I).
    /// </summary>
    [Fact]
    public void CancelAsksOnlyAboutAShare()
    {
        string dialog = AppSource("Views", "PlanShareDialog.cs");
        Assert.Contains("if (_share.QuestionBeforeStopping is null || _stopAsking.PressCancel(", dialog);
        Assert.Contains("cause: _share.WhyItIsNotPutBack)", dialog);
    }

    /// <summary>The quit question takes a share's dialog down before it shows, and gives it back when the teacher keeps working.</summary>
    [Fact]
    public void TheShareGivesWayToTheQuitQuestion()
    {
        string window = AppSource("MainWindow.xaml.cs");
        string handler = window[window.IndexOf("private async void AskBeforeQuittingThroughWork(", StringComparison.Ordinal)..];
        int givesWay = handler.IndexOf("Views.PlanShareDialog.GiveWay(Content.XamlRoot);", StringComparison.Ordinal);
        int asked = handler.IndexOf("return await DialogButtons.ShowAsync(dialog) == ContentDialogResult.Primary;", StringComparison.Ordinal);
        int comesBack = handler.IndexOf("if (!quit) Views.PlanShareDialog.ComeBack(Content.XamlRoot);", StringComparison.Ordinal);
        Assert.True(givesWay >= 0 && givesWay < asked && asked < comesBack, $"{givesWay}, {asked}, {comesBack}");
    }

    /// <summary>Quit Anyway: the share's dialog is up while the share is put back, saying so.</summary>
    [Fact]
    public void TheShareIsShownWhileAQuitPutsItBack()
    {
        string window = AppSource("MainWindow.xaml.cs");
        string handler = window[window.IndexOf("private async void AskBeforeQuittingThroughWork(", StringComparison.Ordinal)..];
        int waits = handler.IndexOf("_waitingForShares = true;", StringComparison.Ordinal);
        int putsBack = handler.IndexOf("await Plantoir.Core.Scripting.PlanShareRunner.PutBackEveryShareForAQuit();", StringComparison.Ordinal);
        Assert.True(waits >= 0 && waits < putsBack, $"{waits}, {putsBack}");
        Assert.Contains("Views.PlanShareDialog.ComeBack(Content.XamlRoot);", handler[waits..putsBack]);
    }

    /// <summary>A dialog that cannot be drawn never stops the run it shows.</summary>
    [Fact]
    public void ADrawingThatGoesWrongStaysInTheDialog()
    {
        string dialog = AppSource("Views", "PlanShareDialog.cs");
        int from = dialog.IndexOf("private void OnTheWindow(Action draw)", StringComparison.Ordinal);
        string onTheWindow = dialog[from..dialog.IndexOf("private void RunChanged(", from, StringComparison.Ordinal)];
        Assert.Contains("try { draw(); }", onTheWindow);
        Assert.Single(Regex.Matches(onTheWindow, @"\bdraw\(\)"));
    }

    /// <summary>The question about the files is answered in the tables alone: nothing else in the dialog says yes.</summary>
    [Fact]
    public void OnlyTheTablesSayYes()
    {
        string dialog = AppSource("Views", "PlanShareDialog.cs");
        Assert.Single(Regex.Matches(dialog, "\"y\""));
        string answers = Method(dialog, "private void AnswerTheTables()");
        Assert.Contains("bool areKept = _tables is { } tables && PlanSharing.WriteChoices(_share.Work!.CourseFolder, tables);", answers);
        Assert.Contains("if (areKept) _share.Runner.SendLine(\"y\");", answers);
        Assert.Contains("else _share.DeclineBecauseTheChoicesWereNotKept();", answers);
        Assert.DoesNotContain("this Mac", dialog);
    }

    /// <summary>From a method's signature to its end.</summary>
    private static string Method(string source, string signature)
    {
        int start = source.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(start >= 0, "no " + signature);
        return source[start..source.IndexOf("\n    }", start, StringComparison.Ordinal)];
    }

    /// <summary><c>oneSheet.cancel</c> and <c>oneSheet.back</c>: on "Share without a password?" Cancel ends the share, and Back is a button.</summary>
    [Fact]
    public void CancelOnThePasswordQuestionEndsTheWholeShare()
    {
        string dialog = AppSource("Views", "PlanShareDialog.cs");
        string question = Method(dialog, "private void MakeWithoutPassword()");
        Assert.Contains("_close = ShareNothing;", question);
        Assert.Contains("_back = () => { _asksWithoutPassword = false; Draw(); };", question);
        Assert.Contains("PlanSharingWording.Back);", question);
        Assert.Contains("_share.Runner.SendLine(\"n\");", Method(dialog, "private void ShareNothing()"));
        Assert.Contains("_dialog.SecondaryButtonClick += (_, args) => { args.Cancel = true; _back?.Invoke(); };", dialog);
        Assert.Single(Regex.Matches(dialog, @"PlanSharingWording\.Back\b"));
    }

    /// <summary><c>oneSheet.back</c>: the tables come back as they were left, what was chosen in them included.</summary>
    [Fact]
    public void BackFindsTheTablesAsTheyWereLeft()
    {
        string files = Method(AppSource("Views", "PlanShareDialog.cs"), "private void MakeFiles()");
        Assert.Contains("_tablesView ??= new PlanShareTablesView(", files);
        Assert.Contains("PlanSharing.FilesButton(_owesTheWarning)", files);
        Assert.Contains("new PlanShareTables(lists, _earlierTables)", files);
    }

    /// <summary>
    /// #992: the words of a step never lose to what scrolls in it. The layout
    /// gives the tables, and the open details, the room the words leave: no
    /// height is reckoned from the window's.
    /// </summary>
    [Fact]
    public void WhatScrollsGetsTheRoomTheWordsLeave()
    {
        string dialog = AppSource("Views", "PlanShareDialog.cs");
        Assert.DoesNotContain("Size.Height", dialog);
        Assert.Contains("_step.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });", Method(dialog, "private void Put("));
        Assert.Contains("new RoomOffered(scroll, takesTheWidth: false) { MaxHeight = 200,", Method(dialog, "private Grid WithTheDetails("));
        string files = Method(dialog, "private void MakeFiles()");
        Assert.DoesNotContain("_tablesView.Width =", files);
        Assert.DoesNotContain("_tablesView.Height =", files);

        string tables = AppSource("Views", "PlanShareTablesView.cs");
        Assert.Contains("Height = part == sideBySide ? new GridLength(1, GridUnitType.Star) : GridLength.Auto", tables);
        Assert.Contains("Content = new RoomOffered(content);", tables);
        Assert.DoesNotMatch(new Regex(@"\bHeight = (height|\d)"), tables);
        // A long unit name puts the next filter on a line of its own, and no column is narrower than its heading.
        Assert.Contains("return new WrapRow(new UIElement[] { search, unit, keysOnly }, ", tables);
        Assert.Contains("MinWidth = _headingWidths[index]", tables);
    }

    /// <summary><c>oneSheet.rule</c>: a line of output makes the step again, and loses neither what was typed nor the step itself.</summary>
    [Fact]
    public void ALineOfOutputLosesNothing()
    {
        string dialog = AppSource("Views", "PlanShareDialog.cs");
        Assert.DoesNotContain("_asksWithoutPassword", Method(dialog, "private void RunChanged("));
        string credential = Method(dialog, "private void MakeCredential()");
        Assert.Contains("Password = TypedOr(\"\")", credential);
        Assert.Contains("Text = TypedOr(_share.Runner.SuggestedAnswer)", credential);
        Assert.Contains("KeepWhatIsTyped(text);", credential);
        Assert.Contains("ForgetWhatWasTyped();", Method(dialog, "private void SendWhatWasTyped(string text)"));
    }

    /// <summary><c>oneSheet.title</c>: one place gives the dialog its title, by what was pressed; no step has one of its own.</summary>
    [Fact]
    public void EveryStepHasTheOneTitle()
    {
        string dialog = AppSource("Views", "PlanShareDialog.cs");
        Assert.Single(Regex.Matches(dialog, @"_dialog\.Title\s*="));
        Assert.Contains("_dialog.Title = PlanSharing.SheetTitle(_share.Choice, ", dialog);
    }

    /// <summary><c>oneSheet.failed</c>: Try Again starts the same thing again, and is the default.</summary>
    [Fact]
    public void AFailedShareOffersTryAgain()
    {
        string ended = Method(AppSource("Views", "PlanShareDialog.cs"), "private void MakeEnded()");
        Assert.Contains("_share.WhatDidNotHappen", ended);
        Assert.Contains("_primary = () => StartAgain(_share.Choice);", ended);
        Assert.Contains("PlanSharingWording.TryAgain, \"Done\", PrimaryKind.TakesEnterWhenEnabled);", ended);
    }

    /// <summary><c>oneSheet.failed</c>: the teacher's choices are kept, the last name among them.</summary>
    [Fact]
    public void TryAgainUsesTheLastNameGivenBefore() =>
        Assert.Contains("_share.PressAgain(_share.Work!, choice, _includesAnswerKeys);",
            Method(AppSource("Views", "PlanShareDialog.cs"), "private void StartAgain(PlanShareChoice choice)"));

    /// <summary><c>oneSheet.failed.noKnownCause</c>: what to do is drawn, a line each, only when there is no why, and read out with the rest.</summary>
    [Fact]
    public void AFailureWithNoKnownCauseSaysWhatToDo()
    {
        string ended = Method(AppSource("Views", "PlanShareDialog.cs"), "private void MakeEnded()");
        Assert.Contains("toDo = isWell || why is not null ? Array.Empty<string>() : PlanSharingWording.NoKnownCause;", ended);
        Assert.Contains("content.Children.Add(Paragraph(toDo[index], $\"planShareWhatToDo{index}\"));", ended);
        Assert.Contains("SayAloud(said, string.Join(\" \", new[] { outcome, why }.OfType<string>().Concat(toDo)), \"planShareOutcome\");", ended);
        Assert.Contains("isOpen: !isWell && _share.TheDetailsSayMore", ended);
    }

    [Fact]
    public void ACoursesRowWearsTheWarningOfPlansStillOpen()
    {
        string pane = AppSource("Views", "SidebarPane.xaml.cs");
        Assert.Contains("WarningVisibility => PlansStillOpen is not null ? Visibility.Visible", pane);
        Assert.Equal(2, Regex.Matches(pane, @"row\.PlansStillOpen = ").Count);
        Assert.Contains("PlanShareWatcher.Shared.Changed += RowWorkChanged;", AppSource("MainWindow.xaml.cs"));
        Assert.Contains("PlanShareWatcher.Shared.Changed -= RowWorkChanged;", AppSource("MainWindow.xaml.cs"));
    }
}
