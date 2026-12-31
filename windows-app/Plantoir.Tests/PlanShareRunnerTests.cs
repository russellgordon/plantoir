using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Tests;

/// <summary>
/// #824, #992, #1153: what the app does around a share, a Stop Sharing and a
/// Change Password. A stand-in <c>deploy.ps1</c> runs through the real
/// runner and powershell.exe; it writes down how it was called and what it
/// found, so each test reads what ran, in which order, and what was still alive.
/// Cloudflare and the network are never reached.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class PlanShareRunnerTests : IDisposable
{
    // MARK: - Stored properties

    private const string Code = "SNC2D";
    private const string Shares = "SNC2D --plans --protect --year 2026";
    private const string PutsBack = "SNC2D --plans --put-back --year 2026 --non-interactive";
    private const string PutsBackACancel = "SNC2D --plans --put-back --cancelled --year 2026 --non-interactive";
    private const string PutsBackForAQuit = "SNC2D --plans --put-back --cancelled --do-not-wait --year 2026 --non-interactive";
    private const string StaysAtWork = "Start-Sleep -Seconds 600\n";

    private static readonly TimeSpan Longest = TimeSpan.FromSeconds(90);

    // A space in every path, as a teacher's folders may hold.
    private readonly string _folder = Path.Combine(Directory.CreateTempSubdirectory("plantoir-824-run").FullName, "My courses");
    private readonly string _course;
    private readonly string _leases;
    private readonly string _before;
    private readonly string _trail;
    private readonly PlanShareWork _work;
    private readonly OneThreadContext _window = new();
    private readonly List<PlanShareRunner> _made = new();

    // MARK: - Initializer

    public PlanShareRunnerTests()
    {
        CourseActivity.Reset();
        _course = Path.Combine(Workspace.CoursesDirectory(_folder), Code);
        _leases = Path.Combine(Workspace.CoursesDirectory(_folder), ".internal", "activity");
        _before = PlanShareBefore.PathFor(_course, 2026);
        _trail = Path.Combine(_folder, "activity.txt");
        _work = new PlanShareWork(_folder, Code, _course, 2026);
        Directory.CreateDirectory(Path.GetDirectoryName(_before)!);
        ActivityTrail.SetCustomLogPathForTesting(_trail);
    }

    public void Dispose()
    {
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        foreach (PlanShareRunner runner in _made)
        {
            // A test that failed part way leaves its run going. The window stays
            // until that run has settled, or the course stays taken for the next test.
            var clock = Stopwatch.StartNew();
            while (!runner.Settled.IsCompleted && clock.Elapsed < Longest)
            {
                if (runner.Runner.IsRunning) runner.Runner.Terminate();
                Task.WaitAny(new[] { runner.Settled }, 50);
            }
        }
        _window.Dispose();
        CourseActivity.Reset();
        try
        {
            Directory.Delete(Path.GetDirectoryName(_folder)!, recursive: true);
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
        }
    }

    // MARK: - Functions

    /// <summary>
    /// The stand-in launcher. Each call adds a line to calls.txt: its
    /// arguments, the kinds of lease held on the course, and whether a program
    /// the share started is alive.
    /// </summary>
    private void WriteTheLauncher(string share, string putBack = "Remove-Item -LiteralPath $before -ErrorAction SilentlyContinue\nexit 0\n")
    {
        string launcher =
            "$at = Split-Path -Parent $MyInvocation.MyCommand.Path\n" +
            "$before = Join-Path $at 'courses\\" + Code + "\\.cloudflare_sites\\plans-2026.before'\n" +
            "function Say-Step($step) { Write-Host \"PLANTOIR_PLAN_STEP: " + Code + " $step\" }\n" +
            "function Set-Phase($phase) { Set-Content -LiteralPath $before -Value ('{\"phase\": \"' + $phase + '\"}') }\n" +
            // Open to a reader while it is written. Add-Content is not: it fails
            // when a test is reading, and a test's read fails while it writes.
            "function Write-Shared($name, $mode, $text) {\n" +
            "  $bytes = [Text.Encoding]::ASCII.GetBytes(\"$text`r`n\")\n" +
            "  $file = [IO.File]::Open((Join-Path $at $name), $mode, 'Write', 'ReadWrite')\n" +
            "  try { $file.Write($bytes, 0, $bytes.Length) } finally { $file.Dispose() }\n}\n" +
            // Hidden and with a console of its own, so Control-C never reaches it: an upload that outlives its launcher.
            "function Start-Upload {\n" +
            "  $info = New-Object Diagnostics.ProcessStartInfo 'cmd.exe', '/c ping -n 600 127.0.0.1 > nul'\n" +
            "  $info.UseShellExecute = $false; $info.CreateNoWindow = $true\n" +
            "  $upload = [Diagnostics.Process]::Start($info)\n" +
            "  Write-Shared 'upload.txt' 'Create' $upload.Id\n}\n" +
            "$leases = @(Get-ChildItem -LiteralPath (Join-Path $at 'courses\\.internal\\activity') -Filter '" + Code + ".*.lease' -ErrorAction SilentlyContinue |\n" +
            "  ForEach-Object { $_.Name.Split('.')[1] } | Sort-Object) -join '+'\n" +
            "$upload = 'none'\n" +
            "if (Test-Path -LiteralPath (Join-Path $at 'upload.txt')) {\n" +
            "  $id = [int](Get-Content -LiteralPath (Join-Path $at 'upload.txt'))\n" +
            "  if (Get-Process -Id $id -ErrorAction SilentlyContinue) { $upload = 'alive' } else { $upload = 'gone' }\n}\n" +
            "Write-Shared 'calls.txt' 'Append' (($args -join ' ') + '|' + $leases + '|' + $upload)\n" +
            "if ($args -contains '--put-back') {\n" + putBack + "} else {\n" + share + "}\n";
        File.WriteAllText(Path.Combine(_folder, "deploy.ps1"), launcher.Replace("\n", "\r\n"), new UTF8Encoding(true));
    }

    /// <summary>The calls written down so far; safe while the stand-in is writing one, which counts once its line is whole.</summary>
    private string[] Calls()
    {
        string calls = Path.Combine(_folder, "calls.txt");
        if (!File.Exists(calls)) return Array.Empty<string>();
        string[] lines = ReadShared(calls).Split("\r\n");
        return lines[..^1];
    }

    private static string ReadShared(string path)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(file);
        return reader.ReadToEnd();
    }

    private static string Held(string arguments, string upload = "none") => $"{arguments}|build+publish|{upload}";

    private void WriteTheRecord(string phase) => File.WriteAllText(_before, "{\"phase\": \"" + phase + "\"}");

    /// <summary>Runs a test's steps on the one thread a window has.</summary>
    private async Task OnTheWindow(Func<PlanShareRunner, Task> steps)
    {
        await _window.Start(async () =>
        {
            PlanShareRunner runner = Make();
            await steps(runner);
            return true;
        }).WaitAsync(TimeSpan.FromMinutes(4));
    }

    private PlanShareRunner Make()
    {
        var runner = new PlanShareRunner(_window);
        _made.Add(runner);
        return runner;
    }

    private static async Task Until(Func<bool> isSo, string what)
    {
        var clock = Stopwatch.StartNew();
        while (!isSo())
        {
            Assert.True(clock.Elapsed < Longest, "never came: " + what);
            await Task.Delay(50);
        }
    }

    private static Task Reaches(PlanShareRunner runner, PlanShareStep step) =>
        Until(() => runner.Steps.Contains(step), step.ToString());

    private void TheCourseIsFree(PlanShareRunner runner)
    {
        Assert.False(runner.IsUnderWay);
        Assert.False(runner.Runner.IsUnderWay);
        Assert.False(CourseActivity.IsPublishing(_folder, Code));
        QuitConfirmation.UnderWay underWay = CourseActivity.UnderWay();
        Assert.Empty(underWay.Shares.Concat(underWay.Stops).Concat(underWay.PasswordChanges));
        if (Directory.Exists(_leases)) Assert.Empty(Directory.GetFiles(_leases, "*.lease"));
    }

    // MARK: - The username and the password together (#1019)

    /// <summary>Spaces at both ends, which are part of it.</summary>
    private const string Password = " two spaces ";

    private const string EndsShared = "Write-Host 'PLANTOIR_PLAN_SHARED: SNC2D 2026 https://plans.example'\nexit 0\n";

    /// <summary>A function of the real <c>deploy.ps1</c>, whole.</summary>
    private static string OfTheRealLauncher(string opening)
    {
        string launcher = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "deploy.ps1")).Replace("\r\n", "\n");
        Match found = Regex.Match(launcher, "^" + Regex.Escape(opening) + @".*?^\}\n", RegexOptions.Multiline | RegexOptions.Singleline);
        Assert.True(found.Success, "deploy.ps1 has no " + opening);
        return found.Value;
    }

    /// <summary>How the real launcher asks: its own four functions, in the real console, with nothing standing in for <c>Read-Host</c>.</summary>
    private static string TheRealQuestions() =>
        "$NON_INTERACTIVE = $false\n$COURSE_CODE = '" + Code + "'\n" +
        OfTheRealLauncher("function Write-QuestionName(") + OfTheRealLauncher("function Assert-CanAsk(") +
        OfTheRealLauncher("function Read-PlanAnswer(") + OfTheRealLauncher("function Read-PlanCredential {");

    private string Taken() => ReadShared(Path.Combine(_folder, "taken.txt"));

    /// <summary>Every question put to the teacher from now on.</summary>
    private static List<string> Asked(PlanShareRunner runner)
    {
        var asked = new List<string>();
        runner.Runner.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(ScriptRunner.IsAwaitingInput) && runner.Runner.IsAwaitingInput) asked.Add(runner.Runner.NamedQuestion?.Id ?? "");
        };
        return asked;
    }

    /// <summary>
    /// The one thing only a real console can show: a password held is typed at
    /// a prompt that reads without echo and has no line end, arrives whole, is
    /// drawn nowhere, and nothing is asked again in the silence after it. The
    /// launcher stays silent for six seconds.
    /// </summary>
    [Fact]
    public async Task TheUsernameAndThePasswordAreAskedForOnce()
    {
        WriteTheLauncher(TheRealQuestions() + "$both = Read-PlanCredential\nWrite-Shared 'taken.txt' 'Create' $both\nStart-Sleep -Seconds 6\n" + EndsShared);
        await OnTheWindow(async runner =>
        {
            List<string> asked = Asked(runner);
            Assert.True(runner.Start(_work, PlanShareChoice.ShareProtected, includeAnswerKeys: false));
            await Until(() => runner.Runner.IsAwaitingInput, "the question for the username");
            Assert.False(runner.AsksForThePasswordAlone);
            Assert.Equal(PlanShareDialogStep.UsernameAndPassword, PlanShareDialogFacts.Of(runner, false, false).Step);
            runner.AnswerTheUsernameAndPassword("planner", Password);
            await Until(() => runner.Settled.IsCompleted || asked.Count > 1, "the end of the share");
            Assert.Single(asked);
            Assert.Equal(PlanShareEnding.Finished, runner.Ending);
            Assert.Null(runner.Runner.Answers);
            Assert.DoesNotContain("two spaces", runner.Runner.Transcript.DisplayText);
        });
        Assert.Equal("planner:" + Password + "\r\n", Taken());
        Assert.DoesNotContain("two spaces", File.Exists(_trail) ? ReadShared(_trail) : "");
    }

    /// <summary><c>scriptQuestions.alreadyHeld</c>: typed once; asked again, the teacher is asked, and only the password is sent.</summary>
    [Fact]
    public async Task APasswordAskedForAgainIsTheTeachersToType()
    {
        WriteTheLauncher(TheRealQuestions() + "$both = Read-PlanCredential\n" +
            "$again = Read-PlanAnswer unitPlanPassword 'Please choose a password of 8 to 64 letters, digits, spaces or symbols'\n" +
            "Write-Shared 'taken.txt' 'Create' ($both + '|' + $again)\n" + EndsShared);
        await OnTheWindow(async runner =>
        {
            runner.Start(_work, PlanShareChoice.ShareProtected, false);
            await Until(() => runner.Runner.IsAwaitingInput, "the question for the username");
            runner.AnswerTheUsernameAndPassword("planner", Password);
            await Until(() => runner.AsksForThePasswordAlone, "the password asked for again");
            Assert.Equal(PlanShareDialogStep.UsernameAndPassword, PlanShareDialogFacts.Of(runner, false, false).Step);
            runner.AnswerTheUsernameAndPassword("planner", "another one");
            await runner.Settled.WaitAsync(Longest);
        });
        Assert.Equal("planner:" + Password + "|another one\r\n", Taken());
    }

    [Fact]
    public async Task CancelLeavesNoPasswordHeld()
    {
        WriteTheLauncher(TheRealQuestions() + "$username = Read-PlanAnswer unitPlanUsername 'Choose a username for these unit plans'\n" + StaysAtWork);
        await OnTheWindow(async runner =>
        {
            runner.Start(_work, PlanShareChoice.ShareProtected, false);
            await Until(() => runner.Runner.IsAwaitingInput, "the question for the username");
            runner.AnswerTheUsernameAndPassword("planner", Password);
            Assert.True(runner.Runner.Answers!.Holds(ScriptQuestion.UnitPlanPassword));
            runner.Cancel();
            Assert.Null(runner.Runner.Answers);
            await runner.Settled;
            Assert.Equal(PlanShareEnding.NothingChanged, runner.Ending);
        });
    }

    // MARK: - The last name, before anything starts (#1019, ruling 318.2)

    private void SaveALastName(string name)
    {
        string profile = Path.Combine(Workspace.CoursesDirectory(_folder), ".internal", "profile.json");
        Directory.CreateDirectory(Path.GetDirectoryName(profile)!);
        File.WriteAllText(profile, "{\"teacher_last_name\": \"" + name + "\"}");
    }

    [Fact]
    public async Task TheLastNameIsAskedForBeforeAnythingStartsAndTypedWhenTheScriptAsks()
    {
        WriteTheLauncher("Write-Host 'PLANTOIR_QUESTION: teacherSurname {}'\n" +
            "$name = Read-Host 'First time setup... what is your last name? (letters only)'\nWrite-Shared 'taken.txt' 'Create' $name\n" + EndsShared);
        await OnTheWindow(async runner =>
        {
            List<string> asked = Asked(runner);
            Assert.True(runner.Press(_work, PlanShareChoice.ShareOpen, includeAnswerKeys: false));
            Assert.True(runner.AsksForTheLastName);
            Assert.Equal(PlanShareDialogStep.LastName, PlanShareDialogFacts.Of(runner, false, false).Step);
            TheCourseIsFree(runner);
            Assert.Empty(Calls());

            Assert.True(runner.StartWithTheLastName("Quillfeather"));
            Assert.False(runner.AsksForTheLastName);
            await Until(() => runner.Settled.IsCompleted || asked.Count > 0, "the end of the share");
            Assert.Empty(asked);
            Assert.Equal(PlanShareEnding.Finished, runner.Ending);
        });
        Assert.Equal("Quillfeather\r\n", Taken());
        Assert.False(File.Exists(Path.Combine(Workspace.CoursesDirectory(_folder), ".internal", "profile.json")), "the app saved the name itself");
        Assert.DoesNotContain("Quillfeather", File.Exists(_trail) ? ReadShared(_trail) : "");
    }

    [Fact]
    public async Task TryAgainTypesTheLastNameGivenBeforeAndDoesNotAsk()
    {
        WriteTheLauncher("Write-Host 'PLANTOIR_QUESTION: teacherSurname {}'\n" +
            "$name = Read-Host 'First time setup... what is your last name? (letters only)'\nWrite-Shared 'taken.txt' 'Append' $name\nexit 1\n");
        await OnTheWindow(async runner =>
        {
            List<string> asked = Asked(runner);
            Assert.True(runner.Press(_work, PlanShareChoice.ShareOpen, includeAnswerKeys: false));
            Assert.True(runner.StartWithTheLastName("Quillfeather"));
            await Until(() => runner.Settled.IsCompleted || asked.Count > 0, "the end of the first share");
            Assert.Equal(PlanShareEnding.Failed, runner.Ending);

            Assert.True(runner.PressAgain(_work, PlanShareChoice.ShareOpen, includeAnswerKeys: false));
            Assert.False(runner.AsksForTheLastName, "the last name is asked for a second time");
            await Until(() => runner.Settled.IsCompleted || asked.Count > 0, "the end of the second share");
            Assert.Empty(asked);
        });
        Assert.Equal("Quillfeather\r\nQuillfeather\r\n", Taken());
    }

    [Fact]
    public async Task CancelOnTheLastNameLeavesNothingStarted()
    {
        WriteTheLauncher("exit 0\n");
        await OnTheWindow(runner =>
        {
            runner.Press(_work, PlanShareChoice.ShareOpen, false);
            runner.ForgetThePress();
            Assert.False(runner.AsksForTheLastName);
            Assert.False(runner.StartWithTheLastName("Quillfeather"));
            TheCourseIsFree(runner);
            return Task.CompletedTask;
        });
        Assert.Empty(Calls());
    }

    [Theory]
    [InlineData(PlanShareChoice.ShareOpen, true)]
    [InlineData(PlanShareChoice.ShareProtected, true)]
    [InlineData(PlanShareChoice.Stop, false)]
    [InlineData(PlanShareChoice.ChangePassword, false)]
    public void TheLastNameIsOwedByAShareAlone(PlanShareChoice choice, bool isOwed) =>
        Assert.Equal(isOwed, PlanLastNameStep.IsOwed(_work, choice));

    [Theory]
    [InlineData("quillfeather", false)]
    [InlineData("", true)]
    [InlineData("42", true)]
    public void ASavedLastNameIsNotAskedForAgain(string saved, bool isOwed)
    {
        SaveALastName(saved);
        Assert.Equal(isOwed, PlanLastNameStep.IsOwed(_work, PlanShareChoice.ShareOpen));
    }

    [Theory]
    [InlineData("{\"name\": \"snc2d-plans-2026-27-abc\"}", false)]
    [InlineData("{\"documents\": {}}", true)]
    public void AYearThatHasItsProjectNeedsNoLastName(string marker, bool isOwed)
    {
        File.WriteAllText(PlanSharing.MarkerPath(_course, 2026), marker);
        Assert.Equal(isOwed, PlanLastNameStep.IsOwed(_work, PlanShareChoice.ShareAgain));
    }

    // MARK: - Cancel

    [Fact]
    public async Task ACancelledSharesWholeTreeIsGoneBeforeItIsPutBack()
    {
        WriteTheLauncher("Set-Phase 'sending'\nStart-Upload\nSay-Step 'sending'\n" + StaysAtWork);
        await OnTheWindow(async runner =>
        {
            Assert.True(runner.Start(_work, PlanShareChoice.ShareProtected, includeAnswerKeys: false));
            Assert.Equal(new[] { Code }, CourseActivity.UnderWay().Shares);
            Assert.Empty(CourseActivity.UnderWay().Deploys);
            await Reaches(runner, PlanShareStep.Sending);
            Assert.False(runner.CancelIsGrey);
            runner.Cancel();
            Assert.Equal(PlanShareStopping.EndingTheRun, runner.Stopping);
            Assert.True(runner.CancelIsGrey);
            await runner.Settled;
            Assert.Equal(PlanShareEnding.PutBack, runner.Ending);
            Assert.True(runner.HasNothingToTell, "the teacher cancelled it");
            Assert.Equal(PlanShareStopping.No, runner.Stopping);
            TheCourseIsFree(runner);
        });
        Assert.Equal(new[] { Held(Shares), Held(PutsBackACancel, "gone") }, Calls());
        Assert.False(File.Exists(_before));
    }

    /// <summary>#962: PowerShell answers 0 when Control-C ends it, so 0 alone is not a share that finished.</summary>
    [Fact]
    public async Task ACancelledShareIsPutBackWhateverItsExitCodeSays()
    {
        WriteTheLauncher("[Console]::TreatControlCAsInput = $true\nSet-Phase 'sending'\nSay-Step 'sending'\n" +
                         "while (-not (Test-Path -LiteralPath (Join-Path $at 'go'))) { Start-Sleep -Milliseconds 20 }\nexit 0\n");
        await OnTheWindow(async runner =>
        {
            runner.Start(_work, PlanShareChoice.ShareProtected, false);
            await Reaches(runner, PlanShareStep.Sending);
            runner.Cancel();
            File.WriteAllText(Path.Combine(_folder, "go"), "");
            await runner.Settled;
            Assert.Equal(PlanShareEnding.PutBack, runner.Ending);
        });
        Assert.Equal(new[] { Held(Shares), Held(PutsBackACancel) }, Calls());
    }

    [Fact]
    public async Task AShareThatFinishedBeforeItsCancelReachedItStaysShared()
    {
        WriteTheLauncher("[Console]::TreatControlCAsInput = $true\nSet-Phase 'sending'\nSay-Step 'sending'\n" +
                         "while (-not (Test-Path -LiteralPath (Join-Path $at 'go'))) { Start-Sleep -Milliseconds 20 }\n" +
                         "Remove-Item -LiteralPath $before\nWrite-Host 'PLANTOIR_PLAN_SHARED: SNC2D 2026 https://plans.example'\nexit 0\n");
        await OnTheWindow(async runner =>
        {
            runner.Start(_work, PlanShareChoice.ShareProtected, false);
            await Reaches(runner, PlanShareStep.Sending);
            runner.Cancel();
            File.WriteAllText(Path.Combine(_folder, "go"), "");
            await runner.Settled;
            Assert.Equal(PlanShareEnding.Finished, runner.Ending);
            TheCourseIsFree(runner);
        });
        Assert.Equal(new[] { Held(Shares) }, Calls());
    }

    [Theory]
    [InlineData(PlanShareChoice.Stop)]
    [InlineData(PlanShareChoice.ChangePassword)]
    public async Task AStopOrAPasswordChangeCancelledBeforeItWasHandedOverRunsNothingMore(PlanShareChoice choice)
    {
        WriteTheLauncher("Set-Content -LiteralPath (Join-Path $at 'asking') -Value ''\n" + StaysAtWork);
        await OnTheWindow(async runner =>
        {
            runner.Start(_work, choice, false);
            await Until(() => File.Exists(Path.Combine(_folder, "asking")), "the launcher's question");
            QuitConfirmation.UnderWay underWay = CourseActivity.UnderWay();
            Assert.Equal(new[] { Code }, choice == PlanShareChoice.Stop ? underWay.Stops : underWay.PasswordChanges);
            Assert.Empty(underWay.Shares);
            runner.Cancel();
            await runner.Settled;
            Assert.Equal(PlanShareEnding.NothingChanged, runner.Ending);
            TheCourseIsFree(runner);
        });
        Assert.Single(Calls());
    }

    [Theory]
    [InlineData(PlanShareChoice.Stop)]
    [InlineData(PlanShareChoice.ChangePassword)]
    public async Task AStopOrAPasswordChangeCancelledOnceHandedOverIsPutBack(PlanShareChoice choice)
    {
        WriteTheLauncher("Set-Phase 'asking'\nSay-Step 'handedOver'\n" + StaysAtWork);
        await OnTheWindow(async runner =>
        {
            runner.Start(_work, choice, false);
            await Reaches(runner, PlanShareStep.HandedOver);
            runner.Cancel();
            await runner.Settled;
            Assert.Equal(PlanShareEnding.PutBack, runner.Ending);
        });
        Assert.Equal(2, Calls().Length);
        Assert.Equal(Held(PutsBackACancel), Calls()[1]);
    }

    /// <summary>
    /// <c>oneSheet.cancel</c>, at the first question of a first share: nothing
    /// was changed, so nothing is put back, which would need the very token
    /// that was asked for, and nothing is left to tell.
    /// </summary>
    [Fact]
    public async Task AShareCancelledAtTheQuestionForATokenIsOverWithoutAWord()
    {
        WriteTheLauncher("Write-Host 'PLANTOIR_QUESTION: cloudflareToken {}'\n$typed = Read-Host -AsSecureString 'Paste Cloudflare token'\n" + StaysAtWork, "exit 3\n");
        await OnTheWindow(async runner =>
        {
            Assert.True(runner.Start(_work, PlanShareChoice.ShareProtected, includeAnswerKeys: false));
            await Until(() => runner.Runner.IsAwaitingInput, "the question for a token");
            Assert.Equal(PlanShareDialogStep.Credential, PlanShareDialogFacts.Of(runner, asksToStop: false, asksWithoutPassword: false).Step);
            runner.Cancel();
            await runner.Settled;
            Assert.Equal(PlanShareEnding.NothingChanged, runner.Ending);
            Assert.Equal(PlanShareDialogStep.Closed, PlanShareDialogFacts.Of(runner, asksToStop: false, asksWithoutPassword: false).Step);
            TheCourseIsFree(runner);
        });
        Assert.Equal(new[] { Held(Shares) }, Calls());
    }

    [Fact]
    public async Task AShareCancelledAtItsFirstQuestionStillPutsAnEarlierOneBack()
    {
        WriteTheRecord("sending");
        WriteTheLauncher("Write-Host 'PLANTOIR_QUESTION: cloudflareToken {}'\n$typed = Read-Host -AsSecureString 'Paste Cloudflare token'\n" + StaysAtWork);
        await OnTheWindow(async runner =>
        {
            Assert.True(runner.Start(_work, PlanShareChoice.ShareProtected, includeAnswerKeys: false));
            await Until(() => runner.Runner.IsAwaitingInput, "the question for a token");
            runner.Cancel();
            await runner.Settled;
            Assert.Equal(PlanShareEnding.PutBack, runner.Ending);
        });
        Assert.Equal(new[] { Held(Shares), Held(PutsBackACancel) }, Calls());
    }

    [Fact]
    public async Task PastItsPointOfNoReturnAShareIsNotCancelled()
    {
        WriteTheLauncher("Set-Phase 'closing'\nSay-Step 'sending'\n" +
                         "while (-not (Test-Path -LiteralPath (Join-Path $at 'go'))) { Start-Sleep -Milliseconds 20 }\n" +
                         "Remove-Item -LiteralPath $before\nexit 0\n");
        await OnTheWindow(async runner =>
        {
            runner.Start(_work, PlanShareChoice.ShareProtected, false);
            await Reaches(runner, PlanShareStep.Sending);
            Assert.True(runner.CancelIsGrey);
            runner.Cancel();
            Assert.Equal(PlanShareStopping.No, runner.Stopping);
            Assert.Equal(new[] { Code }, CourseActivity.UnderWay().SharesPastTakingBack);
            Assert.False(PlanShareRunner.AQuitPutsSomethingBack(QuitConfirmation.Reason.TheTeacherAskedToQuit));
            await PlanShareRunner.PutBackEveryShareForAQuit();
            Assert.True(runner.Runner.IsRunning);
            File.WriteAllText(Path.Combine(_folder, "go"), "");
            await runner.Settled;
            Assert.Equal(PlanShareEnding.Finished, runner.Ending);
        });
        Assert.Equal(new[] { Held(Shares) }, Calls());
    }

    // MARK: - Ended by something else, or by itself

    [Fact]
    public async Task AShareWhoseLauncherIsKilledIsPutBackAsSoonAsItsTreeHasGone()
    {
        WriteTheLauncher("Set-Phase 'sending'\nStart-Upload\nSay-Step 'sending'\n" + StaysAtWork);
        await OnTheWindow(async runner =>
        {
            runner.Start(_work, PlanShareChoice.ShareProtected, false);
            await Reaches(runner, PlanShareStep.Sending);
            using (Process launcher = Process.GetProcessById(runner.Runner.ProcessForTests!.ProcessId)) launcher.Kill();
            await runner.Settled;
            Assert.Equal(PlanShareEnding.PutBack, runner.Ending);
            TheCourseIsFree(runner);
        });
        Assert.Equal(new[] { Held(Shares), Held(PutsBack, "gone") }, Calls());
    }

    /// <summary>
    /// A run nobody cancelled is never over without a word: the dialog stays, a
    /// share says that it did not finish, and what the run had said is kept.
    /// </summary>
    [Theory]
    [InlineData(PlanShareChoice.ShareProtected, "sending", "sending", PlanSharingWording.PutBackAfterStopping)]
    [InlineData(PlanShareChoice.ShareProtected, "asking", "sending", PlanSharingWording.PutBackAfterStopping)]
    [InlineData(PlanShareChoice.ChangePassword, "asking", "handedOver", null)]
    [InlineData(PlanShareChoice.Stop, "asking", "handedOver", null)]
    public async Task ARunEndedWithoutACancelAndPutBackIsTold(PlanShareChoice choice, string phase, string step, string? why)
    {
        // PowerShell ends with 1 here, as it does after a Python traceback.
        WriteTheLauncher($"Set-Phase '{phase}'\nSay-Step '{step}'\nWrite-Host 'the first run said this'\nexit 1\n");
        await OnTheWindow(async runner =>
        {
            Assert.True(runner.Start(_work, choice, includeAnswerKeys: false));
            await runner.Settled;
            Assert.Equal(PlanShareEnding.PutBack, runner.Ending);
            Assert.False(runner.HasNothingToTell, "nobody cancelled it");
            Assert.Equal(PlanShareDialogStep.Ended, PlanShareDialogFacts.Of(runner, asksToStop: false, asksWithoutPassword: false).Step);
            Assert.Equal(why, runner.WhyItFailed);
            Assert.Contains("the first run said this", runner.Runner.Transcript.DisplayText);
        });
        Assert.Equal(2, Calls().Length);
        Assert.Equal(Held(PutsBack), Calls()[1]);
    }

    /// <summary>Try Again was asked for, so its dialog closes by itself once everything is as it was.</summary>
    [Fact]
    public async Task APuttingBackTheTeacherAskedForLeavesNothingToTell()
    {
        WriteTheRecord("sending");
        WriteTheLauncher("exit 9\n");
        await OnTheWindow(async runner =>
        {
            Assert.True(runner.PutBack(_work));
            await runner.Settled;
            Assert.Equal(PlanShareEnding.PutBack, runner.Ending);
            Assert.True(runner.HasNothingToTell);
        });
    }

    /// <summary>A program of the share that Windows could not end may still be sending: a later try puts it back.</summary>
    [Fact]
    public async Task NothingIsPutBackBesideAProgramThatWouldNotEnd()
    {
        WriteTheLauncher("Set-Phase 'sending'\nSay-Step 'sending'\n" + StaysAtWork);
        await OnTheWindow(async runner =>
        {
            Assert.True(runner.Start(_work, PlanShareChoice.ShareProtected, includeAnswerKeys: false));
            runner.Runner.ProcessForTests!.EndsItsTreeForTests = () => false;
            await Reaches(runner, PlanShareStep.Sending);
            runner.Cancel();
            await runner.Settled;
            Assert.Equal(PlanShareEnding.NotPutBack, runner.Ending);
            Assert.Equal(PlanShareNotPutBackCause.StillInUse, runner.WhyItIsNotPutBack);
            TheCourseIsFree(runner);
        });
        Assert.Single(Calls());
        Assert.True(File.Exists(_before));
    }

    /// <summary>
    /// Try Again meets the same program: its own programs end as they should,
    /// and it says why it could not put anything back. Cloudflare is not blamed
    /// (ruling 209.24I) until a later run really cannot reach it.
    /// </summary>
    [Fact]
    public async Task TryAgainStillSaysThatSomethingIsInTheWay()
    {
        string line = PlanShareProgress.PutBackPrefix + " " + Code + " 2026 notPutBack mayOpen:anyone";
        WriteTheRecord("sending");
        WriteTheLauncher("exit 9\n", $"Write-Host '{line} cause:stillInUse'\nexit 1\n");
        await OnTheWindow(async runner =>
        {
            Assert.True(runner.PutBack(_work));
            await runner.Settled;
            Assert.Equal(PlanShareEnding.NotPutBack, runner.Ending);
            Assert.Equal(PlanShareNotPutBackCause.StillInUse, runner.WhyItIsNotPutBack);
            WriteTheLauncher("exit 9\n", $"Write-Host '{line}'\nexit 1\n");
            Assert.True(runner.PutBack(_work));
            await runner.Settled;
            Assert.Equal(PlanShareNotPutBackCause.Cloudflare, runner.WhyItIsNotPutBack);
        });
    }

    /// <summary>Windows refusing to list a tree's programs is not a tree that has gone.</summary>
    [Fact]
    public void ATreeWindowsWillNotListIsNotSaidToBeGone()
    {
        using var noJob = new ManualResetEvent(false);
        using var tree = new LauncherTree(
            new Microsoft.Win32.SafeHandles.SafeFileHandle(noJob.SafeWaitHandle.DangerousGetHandle(), ownsHandle: false));
        Assert.False(tree.EndAndWait());
    }

    [Fact]
    public async Task AShareThatPutItselfBackIsNotPutBackAgain()
    {
        WriteTheLauncher("Set-Phase 'sending'\nSay-Step 'sending'\nSay-Step 'puttingBack'\nexit 1\n");
        await OnTheWindow(async runner =>
        {
            runner.Start(_work, PlanShareChoice.ShareProtected, false);
            await runner.Settled;
            Assert.Equal(PlanShareEnding.NotPutBack, runner.Ending);
            Assert.Equal(PlanShareStopping.NotPutBack, runner.Stopping);
            TheCourseIsFree(runner);
        });
        Assert.Single(Calls());
    }

    [Fact]
    public async Task AnEarlierSharesRecordIsNotTakenForAFailedRunsOwn()
    {
        WriteTheRecord("asking");
        WriteTheLauncher("exit 1\n");
        await OnTheWindow(async runner =>
        {
            runner.Start(_work, PlanShareChoice.ShareProtected, false);
            await runner.Settled;
            Assert.Equal(PlanShareEnding.Failed, runner.Ending);
        });
        Assert.Single(Calls());
    }

    // MARK: - The course is given back

    [Fact]
    public async Task ARunThatFinishesGivesTheCourseBackAndRunsNothingMore()
    {
        WriteTheLauncher("Write-Host 'PLANTOIR_PLAN_SHARED: SNC2D 2026 https://plans.example'\nexit 0\n");
        await OnTheWindow(async runner =>
        {
            Assert.True(runner.Start(_work, PlanShareChoice.ShareProtected, false));
            await runner.Settled;
            Assert.Equal(PlanShareEnding.Finished, runner.Ending);
            TheCourseIsFree(runner);
        });
        Assert.Equal(new[] { Held(Shares) }, Calls());
    }

    // MARK: - What is left to tell

    /// <summary><c>oneSheet.failed</c>, on the plainest failure: no network, met at the check of the saved token.</summary>
    [Theory]
    [InlineData(PlanShareChoice.ShareOpen, false, PlanSharingWording.NotShared)]
    [InlineData(PlanShareChoice.ShareAgain, true, PlanSharingWording.NotSharedAgain)]
    [InlineData(PlanShareChoice.ChangePassword, true, PlanSharingWording.PasswordNotChanged)]
    [InlineData(PlanShareChoice.Stop, true, PlanSharingWording.StillShared)]
    public async Task AShareWithNoNetworkSaysWhatDidNotHappenAndWhy(PlanShareChoice choice, bool alreadyShared, string words)
    {
        if (alreadyShared)
            File.WriteAllText(PlanSharing.MarkerPath(_course, 2026), "{\"address\": \"https://x.pages.dev/\", \"state\": \"shared\"}");
        WriteTheLauncher("Write-Host 'Plantoir could not reach Cloudflare to check the saved token, so this section was not deployed there.'\n" +
            "Write-Host '   The token is still saved. Check that this computer is online, then try again in a few minutes.'\nexit 1\n");
        await OnTheWindow(async runner =>
        {
            Assert.True(runner.Start(_work, choice, includeAnswerKeys: false));
            Assert.Equal(PlanSharing.WorkOf(choice) == PlanWork.Sharing ? new[] { PlanSharingWording.CheckingThePlans } : Array.Empty<string>(), runner.StatusLines);
            await runner.Settled;
            Assert.Equal(PlanShareEnding.Failed, runner.Ending);
            Assert.Equal(words, runner.WhatDidNotHappen);
            Assert.Equal(PlanSharingWording.CouldNotReachCloudflare, runner.WhyItFailed);
        });
    }

    /// <summary>
    /// <c>oneSheet.failed.noKnownCause</c> (ruling 269.5): with no known cause
    /// the details stay closed, whatever was pressed.
    /// </summary>
    [Theory]
    [InlineData(PlanShareChoice.ShareOpen)]
    [InlineData(PlanShareChoice.ShareAgain)]
    [InlineData(PlanShareChoice.ChangePassword)]
    [InlineData(PlanShareChoice.Stop)]
    public async Task AFailureWithNoKnownCauseKeepsTheDetailsClosed(PlanShareChoice choice)
    {
        if (choice != PlanShareChoice.ShareOpen)
            File.WriteAllText(PlanSharing.MarkerPath(_course, 2026), "{\"address\": \"https://x.pages.dev/\", \"state\": \"shared\"}");
        WriteTheLauncher("Write-Host 'Unexpected answer (code 8000013)'\nexit 1\n");
        await OnTheWindow(async runner =>
        {
            Assert.True(runner.Start(_work, choice, includeAnswerKeys: false));
            await runner.Settled;
            Assert.Equal(PlanShareEnding.Failed, runner.Ending);
            Assert.NotNull(runner.WhatDidNotHappen);
            Assert.Null(runner.WhyItFailed);
            Assert.False(runner.TheDetailsSayMore);
        });
    }

    /// <summary>Cloudflare refused a Stop Sharing: <c>share_plan.py</c> says <c>words.stopFailed</c>, which is the why (the mac's order too).</summary>
    [Fact]
    public async Task AStopThatCloudflareRefusedSaysWhy()
    {
        File.WriteAllText(PlanSharing.MarkerPath(_course, 2026), "{\"address\": \"https://x.pages.dev/\", \"state\": \"shared\"}");
        string says = ContractLoader.LoadJson("shared-rules.json")["unitPlanning"]!["share"]!["words"]!["stopFailed"]!.ToString();
        WriteTheLauncher("Write-Host '" + says + "'\nWrite-Host 'PLANTOIR_PLAN_STOPPED: " + Code + " 2026 https://x.pages.dev/ failed'\nexit 1\n");
        await OnTheWindow(async runner =>
        {
            Assert.True(runner.Start(_work, PlanShareChoice.Stop, includeAnswerKeys: false));
            await runner.Settled;
            Assert.Equal(PlanShareEnding.Failed, runner.Ending);
            Assert.Equal(PlanSharingWording.StillShared, runner.WhatDidNotHappen);
            Assert.Equal(says, runner.WhyItFailed);
            Assert.False(runner.TheDetailsSayMore);
        });
    }

    /// <summary><c>oneSheet.failed</c>: a share that did reach the website is not said not to have been shared, nor that Cloudflare was out of reach.</summary>
    [Fact]
    public async Task AShareWhosePasswordCouldNotBeConfirmedIsNotSaidNotToBeShared()
    {
        WriteTheLauncher("Say-Step 'sending'\nWrite-Host '<urlopen error timed out>'\nSay-Step 'tooLateToCancel'\nWrite-Host '" + PlanSharingWording.NotProtectedYet + "'\n" +
            "Write-Host 'PLANTOIR_PLAN_REFUSED: " + Code + " notProtectedYet'\nexit 1\n");
        await OnTheWindow(async runner =>
        {
            Assert.True(runner.Start(_work, PlanShareChoice.ShareProtected, includeAnswerKeys: false));
            await runner.Settled;
            Assert.Equal(PlanShareEnding.Failed, runner.Ending);
            Assert.Null(runner.WhatDidNotHappen);
            Assert.Equal(PlanSharingWording.NotProtectedYet, runner.WhyItFailed);
        });
    }

    /// <summary>
    /// <c>words.addressNotChecked</c> (ruling 274.4): a share never proved, and
    /// put back by itself, says why and what to do in three paragraphs, under
    /// what did not happen. It did reach Cloudflare, so an earlier request that
    /// failed is not why; and it is not "the last share", which the teacher has
    /// just watched. <c>share_plan.py</c> prints a paragraph a line.
    /// </summary>
    [Theory]
    [InlineData(PlanShareChoice.ShareOpen, false, "notAnsweringYet", PlanSharingWording.NotShared)]
    [InlineData(PlanShareChoice.ShareAgain, true, "notAnsweringYet", PlanSharingWording.NotSharedAgain)]
    [InlineData(PlanShareChoice.ShareProtected, false, "notProtectedYet", PlanSharingWording.NotShared)]
    public async Task AShareNeverProvedSaysWhyAndWhatToDo(PlanShareChoice choice, bool alreadyShared, string reason, string words)
    {
        string says = ContractLoader.LoadJson("shared-rules.json")["unitPlanning"]!["share"]!["words"]!["addressNotChecked"]!.ToString();
        string[] paragraphs = says.Split("\n\n");
        Assert.Equal(3, paragraphs.Length);
        if (alreadyShared)
            File.WriteAllText(PlanSharing.MarkerPath(_course, 2026), "{\"address\": \"https://x.pages.dev/\", \"state\": \"shared\"}");
        WriteTheLauncher("Set-Phase 'sending'\nSay-Step 'sending'\nWrite-Host '<urlopen error timed out>'\nSay-Step 'puttingBack'\n" +
            "Remove-Item -LiteralPath $before\nWrite-Host '❌ " + paragraphs[0] + "'\n" +
            "Write-Host '   " + paragraphs[1] + "'\nWrite-Host '   " + paragraphs[2] + "'\n" +
            "Write-Host 'PLANTOIR_PLAN_REFUSED: " + Code + " " + reason + "'\nexit 1\n");
        await OnTheWindow(async runner =>
        {
            Assert.True(runner.Start(_work, choice, includeAnswerKeys: false));
            await runner.Settled;
            Assert.Equal(PlanShareEnding.Failed, runner.Ending);
            Assert.Equal(words, runner.WhatDidNotHappen);
            Assert.Equal(says, runner.WhyItFailed);
            Assert.False(runner.TheDetailsSayMore, "the details stay closed: the sentences say it");
        });
        Assert.Single(Calls());
    }

    /// <summary>The same, where only the output is at hand; and a share that ended some other way keeps its own sentence (<c>putBackAfterStopping</c>, the Planning tab's too).</summary>
    [Fact]
    public void TheOutputOfAShareNeverProvedIsExplainedWhole()
    {
        string says = ContractLoader.LoadJson("shared-rules.json")["unitPlanning"]!["share"]!["words"]!["addressNotChecked"]!.ToString();
        string printed = "Sending…\n❌ " + says.Replace("\n\n", "\n   ") + "\nPLANTOIR_PLAN_REFUSED: " + Code + " notAnsweringYet\n";
        Assert.Equal(says, FailureExplainer.Explanation(printed));
        string bar = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "PlanShareBarView.cs"));
        Assert.Contains("AddLine(PlanSharingWording.PutBackAfterStopping,", bar);
        Assert.DoesNotContain("AddressNotChecked", bar);
    }

    /// <summary><c>oneSheet.failed</c>: "then why, when Plantoir knows". What to fix is listed in the details, so those are open.</summary>
    [Theory]
    [InlineData("tooLarge", "", false)]
    [InlineData("noPassword", "", false)]
    [InlineData("listNotShareable", "", false)]
    [InlineData("stillSharing", null, false)]   // the launcher's own sentence, with no machine line
    [InlineData("checkFound", " 3", true)]
    public async Task ARefusedShareSaysWhy(string key, string? counted, bool opensTheDetails)
    {
        string says = ContractLoader.LoadJson("shared-rules.json")["unitPlanning"]!["share"]!["refusals"]![key]!.ToString().Replace("{n}", "3");
        WriteTheLauncher("Write-Host '" + says + "'\n"
            + (counted is null ? "" : "Write-Host 'PLANTOIR_PLAN_REFUSED: " + Code + " " + key + counted + "'\n") + "exit 1\n");
        await OnTheWindow(async runner =>
        {
            Assert.True(runner.Start(_work, PlanShareChoice.ShareProtected, includeAnswerKeys: false));
            await runner.Settled;
            Assert.Equal(PlanShareEnding.Failed, runner.Ending);
            Assert.Equal(PlanSharingWording.NotShared, runner.WhatDidNotHappen);
            Assert.Equal(says, runner.WhyItFailed);
            Assert.Equal(opensTheDetails, runner.TheDetailsSayMore);
        });
    }

    /// <summary>A year whose share or Stop Sharing was left unfinished is not said to be shared still.</summary>
    [Theory]
    [InlineData("sending")]
    [InlineData("stopping")]
    public async Task AnUnfinishedYearIsNotSaidToBeSharedAlready(string state)
    {
        File.WriteAllText(PlanSharing.MarkerPath(_course, 2026), "{\"address\": \"https://x.pages.dev/\", \"state\": \"" + state + "\"}");
        WriteTheLauncher("exit 1\n");
        await OnTheWindow(async runner =>
        {
            Assert.True(runner.Start(_work, PlanShareChoice.ShareAgain, includeAnswerKeys: false));
            await runner.Settled;
            Assert.Equal(PlanSharingWording.NotShared, runner.WhatDidNotHappen);
        });
    }

    /// <summary>The teacher pressed Share, and the files chosen could not be written down: that is a share that failed.</summary>
    [Fact]
    public async Task AShareWhoseChoicesWereNotKeptSaysThatItFailed()
    {
        WriteTheLauncher("Write-Host 'PLANTOIR_QUESTION: unitPlanLists {\"protected\": false}'\n$answer = Read-Host '" + PlanShareLists.Question + " [y/N]'\n" +
            "if ($answer -eq 'n') { Write-Host 'PLANTOIR_PLAN_REFUSED: " + Code + " notConfirmed' }\nexit 0\n");
        await OnTheWindow(async runner =>
        {
            Assert.True(runner.Start(_work, PlanShareChoice.ShareProtected, includeAnswerKeys: false));
            await Until(() => runner.Runner.IsAwaitingInput, "the question about the files");
            runner.DeclineBecauseTheChoicesWereNotKept();
            await runner.Settled;
            Assert.Equal(PlanShareEnding.Failed, runner.Ending);
            Assert.False(runner.HasNothingToTell);
            Assert.Equal(PlanSharingWording.NotShared, runner.WhatDidNotHappen);
        });
        Assert.Single(Calls());
    }

    [Fact]
    public async Task AStopThatWasNotConfirmedSaysSoUntilALookSeesItClosed()
    {
        string marker = PlanSharing.MarkerPath(_course, 2026);
        WriteTheLauncher(
            "Set-Content -LiteralPath (Join-Path $at 'courses\\" + Code + "\\.cloudflare_sites\\plans-2026.json') -Value '{\"address\": \"https://x.pages.dev/\", \"state\": \"stopping\"}'\n" +
            "Write-Host 'PLANTOIR_PLAN_STOPPED: " + Code + " 2026 none unconfirmed'\nexit 1\n");
        await OnTheWindow(async runner =>
        {
            Assert.True(runner.Start(_work, PlanShareChoice.Stop, includeAnswerKeys: false));
            await runner.Settled;
            Assert.Equal(PlanSharingWording.StopUnconfirmedTitle, runner.StillOpen?.Title);
            runner.LookAgain();
            Assert.False(runner.HasNothingToTell, "the marker still says it may be open");
            File.Delete(marker);
            runner.LookAgain();
            Assert.True(runner.HasNothingToTell);
        });
        Assert.Contains("(not confirmed, so the address may still work)", File.ReadAllText(_trail));
    }

    [Fact]
    public async Task AShareDeclinedAtTheTablesLeavesNothingToTell()
    {
        WriteTheLauncher("Write-Host 'PLANTOIR_PLAN_REFUSED: " + Code + " notConfirmed'\nexit 0\n");
        await OnTheWindow(async runner =>
        {
            Assert.True(runner.Start(_work, PlanShareChoice.ShareProtected, includeAnswerKeys: false));
            await runner.Settled;
            Assert.True(runner.HasNothingToTell);
        });
    }

    [Theory]
    [InlineData("waiting", true)]
    [InlineData("notShared", false)]
    public async Task ANewPasswordOffersToShareAgainOnlyWhileThePlansAreShared(string how, bool offers)
    {
        WriteTheLauncher("Write-Host 'PLANTOIR_PLAN_PASSWORD_SAVED: " + Code + " 2026 " + how + "'\nexit 0\n");
        await OnTheWindow(async runner =>
        {
            Assert.True(runner.Start(_work, PlanShareChoice.ChangePassword, includeAnswerKeys: false));
            await runner.Settled;
            Assert.Equal(offers, runner.OwesTheNewPasswordQuestion);
        });
    }

    /// <summary><c>changePasswordCases</c>, <c>dialog</c>: what each event's own run prints, through the real runner. The bar's line is PlanShareWindowContractTests'.</summary>
    [Fact]
    public async Task TheNewPasswordQuestionComesWhenTheContractSays()
    {
        JsonArray cases = ContractLoader.LoadJson("shared-rules.json")["unitPlanning"]!["share"]!["changePasswordCases"]!["cases"]!.AsArray();
        Assert.True(cases.Count >= 6, $"only {cases.Count} cases");
        await OnTheWindow(async _ =>
        {
            foreach (JsonNode? row in cases)
            {
                string name = row!["name"]!.ToString();
                string happened = row["event"]!.ToString();
                string saved = row["markerHasAddress"]!.GetValue<bool>() ? "waiting" : "notShared";
                string? prints = happened switch
                {
                    "passwordSaved" => "Write-Host 'PLANTOIR_PLAN_PASSWORD_SAVED: " + Code + " 2026 " + saved + "'\nexit 0\n",
                    "shareProved" => "Write-Host 'PLANTOIR_PLAN_SHARED: " + Code + " 2026 https://x.pages.dev/ protected:yes failClosed:yes answerKeys:in units:3 oldCopies:0'\nexit 0\n",
                    "shareFailed" => "exit 1\n",
                    "shareDeclined" => "Write-Host 'PLANTOIR_PLAN_REFUSED: " + Code + " notConfirmed'\nexit 0\n",
                    "relaunch" => null,   // nothing runs: a new window's runner owes nothing
                    _ => throw new InvalidOperationException("an event this test does not know: " + happened),
                };
                PlanShareRunner runner = Make();
                if (prints is not null)
                {
                    WriteTheLauncher(prints);
                    PlanShareChoice choice = happened == "passwordSaved" ? PlanShareChoice.ChangePassword : PlanShareChoice.ShareAgain;
                    Assert.True(runner.Start(_work, choice, includeAnswerKeys: false), name);
                    await runner.Settled;
                }
                Assert.True(row["dialog"]!.GetValue<bool>() == runner.OwesTheNewPasswordQuestion, name);
            }
        });
    }

    [Fact]
    public async Task ALauncherThatCannotStartGivesTheCourseBack()
    {
        await OnTheWindow(async runner =>
        {
            Assert.False(runner.Start(_work, PlanShareChoice.ShareProtected, false));
            Assert.NotNull(runner.Runner.LaunchProblem);
            Assert.Equal(PlanShareEnding.CouldNotStart, runner.Ending);
            await runner.Settled;
            TheCourseIsFree(runner);
        });
    }

    [Fact]
    public async Task ACourseInUseIsLeftAlone()
    {
        WriteTheLauncher(StaysAtWork);
        await OnTheWindow(async runner =>
        {
            // Another program's deploy of it: nobody's child, since a program this
            // one started holds what this one is doing (workLeases.ownDescendants).
            Directory.CreateDirectory(_leases);
            using (Process other = StrangerProcess.Start())
            {
                string lease = Path.Combine(_leases, $"{Code}.publish.{other.Id}.lease");
                try
                {
                    File.WriteAllText(lease, $"{other.Id}\n{other.ProcessName}\n2026-01-01T00:00:00.0000000Z\n");
                    Assert.False(runner.Start(_work, PlanShareChoice.ShareProtected, false));
                    Assert.True(runner.CourseWasBusy);
                    Assert.False(runner.IsUnderWay);
                    // Said before the last name is asked for, not after it.
                    Assert.False(runner.Press(_work, PlanShareChoice.ShareOpen, false));
                    Assert.True(runner.CourseWasBusy);
                    Assert.False(runner.AsksForTheLastName);
                    Assert.False(CourseActivity.IsPublishing(_folder, Code));
                }
                finally
                {
                    other.Kill();
                    File.Delete(lease);
                }
            }
            // Another window's share of it.
            Assert.True(runner.Start(_work, PlanShareChoice.ShareProtected, false));
            Assert.False(runner.CourseWasBusy);
            PlanShareRunner second = Make();
            Assert.False(second.Start(_work, PlanShareChoice.Stop, false));
            Assert.True(second.CourseWasBusy);
            Assert.False(second.Press(_work, PlanShareChoice.ShareOpen, false));
            Assert.True(second.CourseWasBusy);
            Assert.False(second.AsksForTheLastName);
            Assert.True(CourseActivity.IsPublishing(_folder, Code));
            runner.Cancel();
            await runner.Settled;
        });
    }

    // MARK: - Quitting

    [Fact]
    public async Task QuitAnywayPutsAShareBackWithoutWaitingForItsAddress()
    {
        WriteTheLauncher("Set-Phase 'sending'\nStart-Upload\nSay-Step 'sending'\n" + StaysAtWork);
        await OnTheWindow(async runner =>
        {
            runner.Start(_work, PlanShareChoice.ShareProtected, false);
            await Reaches(runner, PlanShareStep.Sending);
            Assert.False(PlanShareRunner.AQuitPutsSomethingBack(QuitConfirmation.Reason.TheSystemIsEnding));
            Assert.True(PlanShareRunner.AQuitPutsSomethingBack(QuitConfirmation.Reason.TheTeacherAskedToQuit));
            await PlanShareRunner.PutBackEveryShareForAQuit();
            Assert.Equal(PlanShareEnding.PutBack, runner.Ending);
            Assert.False(PlanShareRunner.AQuitPutsSomethingBack(QuitConfirmation.Reason.TheTeacherAskedToQuit));
            TheCourseIsFree(runner);
        });
        Assert.Equal(new[] { Held(Shares), Held(PutsBackForAQuit, "gone") }, Calls());
    }

    [Fact]
    public async Task AQuitWhileAShareIsPutBackBeginsThatAgainWithoutTheWait()
    {
        WriteTheLauncher("Set-Phase 'sending'\nSay-Step 'sending'\n" + StaysAtWork,
                         "if ($args -contains '--do-not-wait') { Remove-Item -LiteralPath $before; exit 0 }\n" + StaysAtWork);
        await OnTheWindow(async runner =>
        {
            runner.Start(_work, PlanShareChoice.ShareProtected, false);
            await Reaches(runner, PlanShareStep.Sending);
            runner.Cancel();
            await Until(() => Calls().Length == 2, "the putting back");
            await PlanShareRunner.PutBackEveryShareForAQuit();
            Assert.Equal(PlanShareEnding.PutBack, runner.Ending);
        });
        Assert.Equal(new[] { Held(Shares), Held(PutsBackACancel), Held(PutsBackForAQuit) }, Calls());
    }

    /// <summary>
    /// Ruling 209.11: a putting back Plantoir began by itself is neither asked
    /// about nor waited for, and its record stays for the next opening. One the
    /// teacher asked for with Try Again is still theirs.
    /// </summary>
    [Fact]
    public async Task AQuitLeavesALaterTryToTheNextOpening()
    {
        WriteTheLauncher("exit 9\n", "while (-not (Test-Path -LiteralPath (Join-Path $at 'go'))) { Start-Sleep -Milliseconds 20 }\nexit 1\n");
        WriteTheRecord("sending");
        await OnTheWindow(async runner =>
        {
            Task round = new PlanShareLaterTries().Round(_folder, new[] { TheCourse() }, "", isTheOpening: true, CancellationToken.None);
            await Until(() => Calls().Length == 1, "the later try");
            QuitConfirmation.UnderWay underWay = CourseActivity.UnderWay();
            Assert.Equal(new[] { Code }, underWay.LaterTries);
            Assert.False(QuitConfirmation.ShouldAsk(underWay, QuitConfirmation.Reason.TheTeacherAskedToQuit));
            Assert.False(PlanShareRunner.AQuitPutsSomethingBack(QuitConfirmation.Reason.TheTeacherAskedToQuit));
            await PlanShareRunner.PutBackEveryShareForAQuit();
            Assert.Single(Calls());
            Assert.False(round.IsCompleted);
            File.WriteAllText(Path.Combine(_folder, "go"), "");
            await round;
            Assert.True(File.Exists(_before));

            File.Delete(Path.Combine(_folder, "go"));
            Assert.True(runner.PutBack(_work));
            Assert.Equal(new[] { Code }, CourseActivity.UnderWay().Shares);
            Assert.True(PlanShareRunner.AQuitPutsSomethingBack(QuitConfirmation.Reason.TheTeacherAskedToQuit));
            File.WriteAllText(Path.Combine(_folder, "go"), "");
            await runner.Settled;
            Assert.Equal(PlanShareNotPutBackCause.Cloudflare, runner.WhyItIsNotPutBack);
        });
    }

    /// <summary>However Plantoir itself goes, nothing of a share works on: Windows closes its handles, the tree's among them.</summary>
    [Fact]
    public async Task ATreeGoesWithTheHoldOnIt()
    {
        WriteTheLauncher("Start-Upload\nSay-Step 'sending'\n" + StaysAtWork);
        string commandLine = $"powershell.exe -NoProfile -ExecutionPolicy Bypass -File \"{Path.Combine(_folder, "deploy.ps1")}\" SNC2D";
        ConPtyProcess launcher = ConPtyProcess.Start(commandLine, _folder, 400, 30, null, keepTheWritingEndForTests: false, holdsItsTree: true);
        // Read, as the app does: a console closes only once what it said has been taken.
        Task reading = Task.Run(() =>
        {
            var said = new byte[8192];
            while (launcher.ReadOutput(said) > 0)
            {
            }
        });
        string upload = Path.Combine(_folder, "upload.txt");
        await Until(() => File.Exists(upload) && ReadShared(upload).EndsWith('\n'), "the upload");
        using Process child = Process.GetProcessById(int.Parse(ReadShared(upload).Trim()));
        Assert.False(child.HasExited);
        launcher.Dispose();
        await child.WaitForExitAsync().WaitAsync(Longest);
        await reading.WaitAsync(Longest);
    }

    /// <summary>The closing handler puts shares back first, and closes the window only then.</summary>
    [Fact]
    public void TheLastWindowsCloseWaitsForTheSharesToBePutBack()
    {
        string window = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "MainWindow.xaml.cs"));
        string handler = window[window.IndexOf("private async void AskBeforeQuittingThroughWork(", StringComparison.Ordinal)..];
        int guard = handler.IndexOf("if (_waitingForShares) { args.Cancel = true; pass.NotAQuit(); return; }", StringComparison.Ordinal);
        int question = handler.IndexOf("QuitConfirmation.ShouldAsk(", StringComparison.Ordinal);
        int goAhead = handler.IndexOf("pass.GoAhead();", StringComparison.Ordinal);
        int decides = handler.IndexOf("PlanShareRunner.AQuitPutsSomethingBack(", StringComparison.Ordinal);
        int goesThrough = handler.IndexOf("!putsSharesBack)", StringComparison.Ordinal);
        int waits = handler.IndexOf("await Plantoir.Core.Scripting.PlanShareRunner.PutBackEveryShareForAQuit();", StringComparison.Ordinal);
        int othersWait = handler.IndexOf("_waitingForCopies = true;", StringComparison.Ordinal);
        Assert.True(guard >= 0 && guard < question);
        Assert.True(goAhead > question && decides > goAhead && goesThrough > decides && waits > goesThrough && othersWait > waits);
    }

    /// <summary>
    /// Quit Anyway goes on to the waits in the pass that asked. Until then it
    /// closed the window and relied on the handler running again for them, and
    /// <c>Close()</c> raises no <c>AppWindow.Closing</c>: Plantoir went at once.
    /// <c>PlanShareUiTests.QuitAnywayPutsAShareBackBeforePlantoirGoes</c> is the
    /// same in the real window.
    /// </summary>
    [Fact]
    public void QuitAnywayGoesOnToTheWaitsWithoutClosingTheWindowFirst()
    {
        string window = UndoWriterScanTests.WithoutComments(File.ReadAllText(
            Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "MainWindow.xaml.cs")), "Plantoir/MainWindow.xaml.cs");
        string handler = window[window.IndexOf("private async void AskBeforeQuittingThroughWork(", StringComparison.Ordinal)..];
        int confirmed = handler.IndexOf("_quitConfirmed = true;", StringComparison.Ordinal);
        int goAhead = handler.IndexOf("pass.GoAhead();", StringComparison.Ordinal);
        Assert.True(confirmed >= 0 && goAhead > confirmed);
        const string noLongerAQuit = "if (!App.ClosingThisQuits(this)) { pass.NotAQuit(); Close(); return; }";
        string between = handler[confirmed..goAhead].Replace(noLongerAQuit, "");
        Assert.Contains("closesTheWindowItself = true;", between);
        Assert.DoesNotContain("Close()", between);
        Assert.DoesNotContain("return", between);
        // The question cancelled the system's close, so with nothing to wait for the pass closes the window.
        Assert.Matches(@"pass\.TheCloseGoesThrough\(\);\s*if \(closesTheWindowItself\) Close\(\);\s*return;", handler);
    }

    // MARK: - Later tries

    private Course TheCourse() => new(Code, _course, CourseConfiguration.FromBytes(Encoding.UTF8.GetBytes("{}")));

    [Fact]
    public async Task ALaterTryPutsBackWhatIsDueAndLeavesTheRest()
    {
        WriteTheLauncher("exit 9\n");
        await OnTheWindow(async _ =>
        {
            var tries = new PlanShareLaterTries();
            WriteTheRecord("asking");
            await tries.Round(_folder, new[] { TheCourse() }, "", isTheOpening: true, CancellationToken.None);
            Assert.Empty(Calls());

            WriteTheRecord("sending");
            using (CourseActivity.BeginPublish(_folder, Code, 1))
                await tries.Round(_folder, new[] { TheCourse() }, "", true, CancellationToken.None);
            Assert.Empty(Calls());

            var seen = new List<string?>();
            tries.Changed += () => seen.Add(tries.CourseFolder);
            await tries.Round(_folder, new[] { TheCourse() }, "", false, CancellationToken.None);
            Assert.Equal(new[] { _course, null }, seen);
            Assert.False(CourseActivity.IsPublishing(_folder, Code));
        });
        Assert.Equal(new[] { Held(PutsBack) }, Calls());
        Assert.False(File.Exists(_before));
    }

    /// <summary>A copy made before #1181 still holds the record: no round runs anything for it (the mac's testARoundRunsNothingForAReferenceCourse).</summary>
    [Fact]
    public async Task ARoundRunsNothingForAReferenceCourse()
    {
        WriteTheLauncher("exit 9\n");
        WriteTheRecord("sending");
        var reference = new Course(Code, _course, CourseConfiguration.FromBytes(Encoding.UTF8.GetBytes("{\"kept_for_reference\": true}")));
        await OnTheWindow(async _ =>
        {
            var tries = new PlanShareLaterTries();
            int changes = 0;
            tries.Changed += () => changes++;
            await tries.Round(_folder, new[] { reference }, "", isTheOpening: true, CancellationToken.None);
            await tries.Round(_folder, new[] { reference }, "", isTheOpening: false, CancellationToken.None);
            Assert.Equal(0, changes);
        });
        Assert.Empty(Calls());
        Assert.True(File.Exists(_before));
    }

    /// <summary>Offline there is one every three minutes: the first is on the trail, those after it only once one succeeds.</summary>
    [Fact]
    public async Task ATryAfterAFailedOneIsOnTheTrailOnlyIfItSucceeds()
    {
        WriteTheLauncher("exit 9\n", "if (Test-Path -LiteralPath (Join-Path $at 'online')) { Remove-Item -LiteralPath $before; exit 0 }\nexit 1\n");
        WriteTheRecord("sending");
        await OnTheWindow(async _ =>
        {
            var tries = new PlanShareLaterTries();
            var courses = new[] { TheCourse() };
            await tries.Round(_folder, courses, "", true, CancellationToken.None);
            string afterTheFirst = File.ReadAllText(_trail);
            Assert.Contains("deploy.ps1", afterTheFirst);
            await tries.Round(_folder, courses, "", false, CancellationToken.None);
            Assert.Equal(afterTheFirst, File.ReadAllText(_trail));
            File.WriteAllText(Path.Combine(_folder, "online"), "");
            await tries.Round(_folder, courses, "", false, CancellationToken.None);
            Assert.True(File.ReadAllText(_trail).Length > afterTheFirst.Length);
        });
        Assert.Equal(3, Calls().Length);
    }

    /// <summary>One round, course or look that goes wrong ends nothing after it.</summary>
    [Fact]
    public async Task WhatGoesWrongInOneTryEndsNoLaterOne()
    {
        WriteTheLauncher("exit 9\n", "exit 1\n");
        WriteTheRecord("sending");
        await OnTheWindow(async _ =>
        {
            using var closing = new CancellationTokenSource();
            var callsAtEachRest = new List<int>();
            var problems = new List<Exception>();
            await new PlanShareLaterTries().Watch(
                _folder, () => new[] { null!, TheCourse() }, () => "", closing.Token,
                rest: closed =>
                {
                    callsAtEachRest.Add(Calls().Length);
                    if (callsAtEachRest.Count == 2) closing.Cancel();
                    return Task.CompletedTask;
                },
                look: courses => throw new InvalidOperationException("the look"),
                wentWrong: problems.Add);
            Assert.Equal(new[] { 1, 2 }, callsAtEachRest);
            // The course that is none, and the look, in each of the two rounds.
            Assert.Equal(4, problems.Count);
        });
    }

    [Fact]
    public async Task TheWatchLooksAtTheOpeningAndAfterEachRestUntilTheFolderCloses()
    {
        var everyMinutes = ContractLoader.LoadJson("shared-rules.json")["unitPlanning"]!["share"]!["stopPutsBack"]!["laterTries"]!["everyMinutes"]!;
        Assert.Equal(everyMinutes.GetValue<int>(), PlanShareLaterTries.EveryMinutes);
        WriteTheLauncher("exit 9\n", "exit 1\n");
        WriteTheRecord("sending");
        await OnTheWindow(async _ =>
        {
            using var closing = new CancellationTokenSource();
            var callsAtEachRest = new List<int>();
            await new PlanShareLaterTries().Watch(_folder, () => new[] { TheCourse() }, () => "", closing.Token, rest: closed =>
            {
                callsAtEachRest.Add(Calls().Length);
                if (callsAtEachRest.Count == 2) closing.Cancel();
                return Task.CompletedTask;
            });
            Assert.Equal(new[] { 1, 2 }, callsAtEachRest);
        });
    }
}
