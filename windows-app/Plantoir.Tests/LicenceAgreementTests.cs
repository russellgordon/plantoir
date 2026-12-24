using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Tests;

/// <summary>
/// #1018 (Russell, 2026-12-23, rulings 116 and 127): a Windows teacher who has
/// not agreed to the Licence Agreement is asked once, before Plantoir opens
/// anything. The words, the record and the cases are
/// <c>contracts/toolchain.json</c> → <c>windowsNodeVcRuntime.agreeing</c>. The
/// step itself is <c>LicenceAgreementUiTests</c>; where the app asks is read
/// from source here, since this project cannot reference the WinUI app.
/// </summary>
public sealed class LicenceAgreementTests : IDisposable
{
    private readonly string _state = Directory.CreateTempSubdirectory("plantoir-1018").FullName;

    public void Dispose()
    {
        try { Directory.Delete(_state, recursive: true); } catch { }
    }

    private static JsonNode Agreeing => ContractLoader.LoadJson("toolchain.json")["windowsNodeVcRuntime"]!["agreeing"]!;

    private static string Source(params string[] parts) =>
        File.ReadAllText(Path.Combine(new[] { ContractLoader.RepositoryRoot, "windows-app" }.Concat(parts).ToArray())).Replace("\r\n", "\n");

    private string Record => Path.Combine(_state, LicenceAgreement.RecordName);

    // ---- The rule ----------------------------------------------------------

    [Fact]
    public void WhoIsAskedIsTheContracts()
    {
        var cases = Agreeing["cases"]!.AsArray();
        Assert.Equal(11, cases.Count);
        foreach (JsonNode? row in cases)
        {
            string name = row!["name"]!.ToString();
            var opening = row["opening"]!.ToString() switch
            {
                "window" => LicenceAgreement.Opening.Window,
                "scheduledDeploy" => LicenceAgreement.Opening.ScheduledDeploy,
                "assistantServer" => LicenceAgreement.Opening.AssistantServer,
                "marketingScene" => LicenceAgreement.Opening.MarketingScene,
                var other => throw new Xunit.Sdk.XunitException($"{name}: Windows does not know the opening \"{other}\""),
            };
            File.Delete(Record);
            if (row["record"] is { } record) File.WriteAllText(Record, record.ToString());
            bool asked = LicenceAgreement.MustAsk(opening, LicenceAgreement.HasAgreed(_state));
            Assert.True(asked == row["asked"]!.GetValue<bool>(), $"{name}: {(asked ? "asked" : "not asked")}");
        }
    }

    [Fact]
    public void AgreeingIsRememberedAndNotAskedAgain()
    {
        string folder = Path.Combine(_state, "not made yet");
        Assert.False(LicenceAgreement.HasAgreed(folder));
        Assert.True(LicenceAgreement.RecordAgreement(folder));
        Assert.True(LicenceAgreement.HasAgreed(folder));
        Assert.Equal(LicenceAgreement.TermsVersion, File.ReadAllText(Path.Combine(folder, LicenceAgreement.RecordName)));
    }

    /// <summary>A record that cannot be written stops nothing: false, never a throw, and the teacher is asked next time.</summary>
    [Fact]
    public void ARecordThatCannotBeWrittenSaysSo()
    {
        Directory.CreateDirectory(Record);   // a folder where the file would go
        Assert.False(LicenceAgreement.RecordAgreement(_state));
        Assert.False(LicenceAgreement.HasAgreed(_state));
    }

    [Fact]
    public void ContinueCanBePressedOnlyWhileTheAgreementIsAccepted()
    {
        Assert.False(LicenceAgreement.CanContinue(null));
        Assert.False(LicenceAgreement.CanContinue(false));
        Assert.True(LicenceAgreement.CanContinue(true));
    }

    [Theory]
    [InlineData(null, false, false)]    // as it opens
    [InlineData(false, false, false)]   // "I do not accept the agreement"
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]     // Quit Plantoir has the focus: Enter quits
    public void EnterPressesContinueOnlyOnceItIsAccepted(bool? accepts, bool aButtonHasTheFocus, bool presses) =>
        Assert.Equal(presses, LicenceAgreement.EnterPressesContinue(accepts, aButtonHasTheFocus));

    /// <summary>Effective pixels, the scale applied once (#542): the same at every scale, until the screen itself is smaller.</summary>
    [Theory]
    [InlineData(1920, 1040, 1.0, 420, 360)]
    [InlineData(1920, 1008, 1.5, 420, 360)]
    [InlineData(1920, 984, 2.0, 420, 360)]    // 720 px of 984; scaled twice it was 1440
    [InlineData(1366, 672, 2.25, 420, 298)]   // never taller than the screen
    [InlineData(800, 600, 2.0, 400, 300)]
    public void TheSmallestSizeAlwaysFitsTheScreen(int workWidth, int workHeight, double scale, int width, int height) =>
        Assert.Equal((width, height), LicenceAgreement.MinimumSize(workWidth, workHeight, scale));

    // ---- The words ---------------------------------------------------------

    [Fact]
    public void TheWordsAreTheContracts()
    {
        JsonNode words = Agreeing["wording"]!;
        Assert.Equal(words["title"]!.ToString(), LicenceAgreement.Title);
        Assert.Equal(words["introduction"]!.ToString(), LicenceAgreement.Introduction);
        Assert.Equal(words["termsHeading"]!.ToString(), LicenceAgreement.TermsHeading);
        Assert.Equal(words["terms"]!.ToString(), LicenceAgreement.Terms);
        Assert.Equal(words["accept"]!.ToString(), LicenceAgreement.Accept);
        Assert.Equal(words["doNotAccept"]!.ToString(), LicenceAgreement.DoNotAccept);
        Assert.Equal(words["continue"]!.ToString(), LicenceAgreement.ContinueButton);
        Assert.Equal(words["quit"]!.ToString(), LicenceAgreement.QuitButton);
        Assert.Equal(Agreeing["record"]!.ToString(), LicenceAgreement.RecordName);
        Assert.Equal(Agreeing["termsVersion"]!.ToString(), LicenceAgreement.TermsVersion);
    }

    /// <summary>The step asks for agreement to the words the installer's page shows, not to a second version of them.</summary>
    [Fact]
    public void TheTermsAreTheInstallerPagesOwn()
    {
        string page = Source("installer-licence.txt");
        Assert.Contains($"\n\n{LicenceAgreement.TermsHeading}\n\n{LicenceAgreement.Terms}", page);
        string installer = Source("installer.iss");
        Assert.Contains("LicenseLabel3=" + LicenceAgreement.Introduction.Replace("before using Plantoir.", "before continuing with the installation."), installer);
        Assert.Contains("LicenseAccepted=" + LicenceAgreement.Accept.Replace("I accept", "I &accept"), installer);
        Assert.Contains("LicenseNotAccepted=" + LicenceAgreement.DoNotAccept.Replace("I do", "I &do"), installer);
        Assert.Contains("WizardLicense=" + LicenceAgreement.Title, installer);
    }

    [Fact]
    public void TheTrailSaysHowItWasAnswered()
    {
        JsonNode entry = ContractLoader.LoadJson("shared-rules.json")["activityTrail"]!["mustRecord"]!.AsArray()
            .Single(row => row!["event"]!.ToString() == ActivityTrail.KeyFor(ActivityTrail.Event.LicenceAgreementAnswered))!;
        Assert.Equal($"{LicenceAgreement.AgreedLine} | {LicenceAgreement.ClosedWithoutAgreeingLine}", entry["line"]!.ToString());
    }

    // ---- Where the app asks ------------------------------------------------

    /// <summary>Before Undo's recovery, before any window and before the update check, and after the marketing scene has gone its own way.</summary>
    [Fact]
    public void TheAppAsksBeforeItOpensAnything()
    {
        string app = Source("Plantoir", "App.xaml.cs");
        int scene = app.IndexOf("_ = MarketingShotCapturer.StageAsync(scene);", StringComparison.Ordinal);
        int asks = app.IndexOf("if (LicenceAgreement.MustAsk(LicenceAgreement.Opening.Window, LicenceAgreement.HasAgreed(AppDataRoot.Current)))", StringComparison.Ordinal);
        Assert.True(scene > 0 && asks > scene, "a marketing scene meets the Licence Agreement, or the app never asks");
        Assert.Matches(new Regex(@"Views\.LicenceAgreementWindow\.Ask\(agreed: OpenPlantoir, closedWithoutAgreeing: QuitTime\);\s*return;\s*\}\s*OpenPlantoir\(\);"), app);
        int opens = app.IndexOf("private static void OpenPlantoir()", StringComparison.Ordinal);
        Assert.True(opens > asks);
        foreach (string later in new[]
                 {
                     "Plantoir.Core.Undo.UndoAtLaunch.Recover(LogDiagnostic)",
                     "OpenWindow(folders[0], null);",
                     "OpenWindow(entry.Path, entry);",
                     "Updater?.Start();",
                 })
        {
            Assert.Equal(1, Regex.Matches(app, Regex.Escape(later)).Count);
            Assert.True(app.IndexOf(later, StringComparison.Ordinal) > opens, $"{later} does not wait for the teacher's answer");
        }
    }

    /// <summary>A click on a deploy's notification while the step is up waits for the windows, and is not lost.</summary>
    [Fact]
    public void ANotificationClickedBeforeTheAnswerWaitsForTheWindows()
    {
        string app = Source("Plantoir", "App.xaml.cs");
        int registers = app.IndexOf("Services.ScheduledPublishNotifier.Register(", StringComparison.Ordinal);
        int asks = app.IndexOf("if (LicenceAgreement.MustAsk(", StringComparison.Ordinal);
        Assert.True(registers > 0 && registers < asks);
        Assert.Contains("if (_windowsAreOpen) Services.ScheduledPublishNotifier.Route(argument);\n        else _clickWaitingForWindows = argument;", app);
        int open = app.IndexOf("_windowsAreOpen = true;", StringComparison.Ordinal);
        Assert.True(open > app.IndexOf("OpenWindow(entry.Path, entry);", StringComparison.Ordinal));
    }

    /// <summary>A deploy set for later runs and leaves before the app that asks is even made; plantoir-mcp has no such step.</summary>
    [Fact]
    public void AScheduledDeployNeverWaitsForTheAnswer()
    {
        string main = Source("Plantoir", "Program.cs");
        int run = main.IndexOf("ScheduledRunAnnouncement.RunAndAnnounce(", StringComparison.Ordinal);
        int app = main.IndexOf("Application.Start(", StringComparison.Ordinal);
        Assert.True(run > 0 && run < app, "a deploy set for later no longer runs before the app starts");
        Assert.DoesNotContain("LicenceAgreement", main);
        foreach (string file in Directory.EnumerateFiles(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir.Mcp"), "*.cs", SearchOption.TopDirectoryOnly))
            Assert.DoesNotContain("LicenceAgreement", File.ReadAllText(file));
    }

    /// <summary>The window: neither choice made, Continue by the rule, closed is quit, and the record only from Continue.</summary>
    [Fact]
    public void TheStepRecordsOnlyWhenContinueIsPressed()
    {
        string window = Source("Plantoir", "Views", "LicenceAgreementWindow.cs");
        Assert.Contains("IsChecked = false,", window);
        Assert.DoesNotContain("IsChecked = true", window);
        Assert.Contains("bool can = LicenceAgreement.CanContinue(Accepts);\n        _continue.IsEnabled = can;", window);
        Assert.Contains("_continue.Click += (_, _) => Agree();", window);
        Assert.Contains("quit.Click += (_, _) => Close();", window);
        // Continue, and Enter by its rule; nothing else agrees.
        Assert.Equal(2, Regex.Matches(window, @"\bAgree\(\);").Count);
        Assert.Contains("root.PreviewKeyDown +=", window);
        Assert.Matches(new Regex(@"if \(!LicenceAgreement\.EnterPressesContinue\(Accepts, aButtonHasTheFocus: args\.OriginalSource is Button\)\) return;\s*args\.Handled = true;\s*Agree\(\);"), window);
        Assert.Contains("(presenter.PreferredMinimumWidth, presenter.PreferredMinimumHeight) =\n                LicenceAgreement.MinimumSize(workArea.Width, workArea.Height, scale);", window);
        Assert.Equal(1, Regex.Matches(window, @"LicenceAgreement\.RecordAgreement\(").Count);
        // Plantoir's windows are open before this one closes: the app ends with its last window.
        Assert.Contains("_agreed();\n        Close();", window);
        // Windows ending the session writes "Plantoir closed" here too, or the next launch reads a crash.
        Assert.Contains("SessionEnding.Watch(", window);
    }
}
