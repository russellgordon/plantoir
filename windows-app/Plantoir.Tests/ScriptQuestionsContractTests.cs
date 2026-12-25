using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Plantoir.Tests;

/// <summary>
/// #1019: every question a launcher asks carries its name
/// (<c>contracts/app-rules.json</c> → <c>scriptQuestions</c>). Run by the app
/// (<c>PLANTOIR_RUN_BY_APP=1</c>), <c>deploy.ps1</c>, <c>preview.ps1</c> and
/// <c>setup.ps1</c> print one <c>PLANTOIR_QUESTION:</c> line before each
/// question, and stop with exit 3 at one the app has no answer for. Run by hand
/// they ask as they always did. The launchers' own functions and blocks are
/// lifted out and run through powershell.exe, with <c>Read-Host</c> a stand-in:
/// nothing is deployed, built or typed. The Mac's launchers and the shared
/// Python are held by <c>scripts/test_script_questions.py</c>.
/// </summary>
public sealed class ScriptQuestionsContractTests : IDisposable
{
    // MARK: - Stored properties

    private static readonly string[] Launchers = { "deploy.ps1", "preview.ps1", "setup.ps1" };

    /// <summary>What the stand-in for <c>Read-Host</c> prints: the question was put.</summary>
    private const string Asked = "ASKED: ";

    /// <summary>The functions that put a question, each taking its name first.</summary>
    private static readonly Regex NamesAQuestion =
        new(@"\b(?:Assert-CanAsk|Write-QuestionName|Read-PastedToken|Read-PlanAnswer) ([A-Za-z]+)\b");

    private static readonly Regex Line = new(@"^PLANTOIR_QUESTION: (\S+) (\{.*\})$", RegexOptions.Multiline);

    private readonly string _root = Directory.CreateTempSubdirectory("plantoir-1019").FullName;

    // MARK: - Computed properties

    private static JsonNode Rules => ContractLoader.LoadJson("app-rules.json")["scriptQuestions"]!;

    // MARK: - Functions

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private static string Source(string launcher) =>
        File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, launcher)).Replace("\r\n", "\n");

    /// <summary>The launcher's lines of code: a line that is only a comment is left out.</summary>
    private static List<string> CodeLines(string launcher)
    {
        var kept = new List<string>();
        foreach (string line in Source(launcher).Split('\n'))
        {
            if (!line.TrimStart().StartsWith('#')) kept.Add(line);
        }
        return kept;
    }

    /// <summary>One block, from the line that starts with <paramref name="opening"/> to the first line that is only its closing brace.</summary>
    private static string Lifted(string launcher, string opening)
    {
        var found = Regex.Matches(Source(launcher), @"^([ ]*)" + Regex.Escape(opening) + @".*?^\1\}\n",
                                  RegexOptions.Multiline | RegexOptions.Singleline);
        Assert.True(found.Count == 1, $"{launcher} holds '{opening}' {found.Count} times");
        return found[0].Value;
    }

    private static List<JsonNode> RowsOf(string launcher)
    {
        var rows = new List<JsonNode>();
        foreach (JsonNode? row in Rules["questions"]!.AsArray())
        {
            foreach (JsonNode? script in row!["scripts"]!.AsArray())
            {
                if (script!.ToString() == launcher) rows.Add(row);
            }
        }
        return rows;
    }

    private static List<string> NobodyAnswers(string launcher)
    {
        var ids = new List<string>();
        foreach (JsonNode row in RowsOf(launcher))
        {
            if (row["answeredBy"]!.ToString() == "nobody") ids.Add(row["id"]!.ToString());
        }
        ids.Sort(StringComparer.Ordinal);
        return ids;
    }

    /// <summary>
    /// Runs <paramref name="body"/> after the launcher's own naming and guard.
    /// <paramref name="typed"/> are PowerShell expressions, one for each answer;
    /// a question with none left to give it throws.
    /// </summary>
    private (int Exit, string Output) Run(string launcher, string body, bool byTheApp, string typed = "", bool nonInteractive = false)
    {
        string text =
            "$ErrorActionPreference = 'Stop'\n[Console]::OutputEncoding = [Text.UTF8Encoding]::new()\n" +
            "$NON_INTERACTIVE = $" + (nonInteractive ? "true" : "false") + "\n" +
            "$script:typed = New-Object Collections.Queue (,[object[]]@(" + typed + "))\n" +
            "function Read-Host([switch]$AsSecureString, [string]$Prompt) {\n" +
            "  Write-Host ('" + Asked + "' + $Prompt)\n" +
            "  if ($script:typed.Count -eq 0) { throw 'no answer was given' }\n" +
            "  $answer = [string]$script:typed.Dequeue()\n" +
            "  if (-not $AsSecureString) { return $answer }\n" +
            "  $secure = New-Object Security.SecureString\n" +
            "  foreach ($c in $answer.ToCharArray()) { $secure.AppendChar($c) }\n" +
            "  return $secure\n}\n" +
            Lifted(launcher, "function Write-QuestionName(") +
            (launcher == "setup.ps1" ? "" : Lifted(launcher, "function Assert-CanAsk(")) +
            body + "\nWrite-Host 'WENT ON'\nexit 0\n";
        string script = Path.Combine(_root, "run.ps1");
        File.WriteAllText(script, text, new UTF8Encoding(true));
        var info = new ProcessStartInfo("powershell.exe", $"-NoProfile -ExecutionPolicy Bypass -File \"{script}\"")
        {
            WorkingDirectory = _root,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
        };
        string variable = Rules["variable"]!.ToString();
        info.EnvironmentVariables.Remove(variable);
        if (byTheApp) info.EnvironmentVariables[variable] = Rules["value"]!.ToString();
        using var process = Process.Start(info)!;
        process.StandardInput.Close();
        Task<string> errors = process.StandardError.ReadToEndAsync();
        string output = process.StandardOutput.ReadToEnd().Replace("\r", "");
        process.WaitForExit();
        Assert.True(errors.Result.Trim().Length == 0, "powershell.exe wrote errors: " + errors.Result + output);
        return (process.ExitCode, output);
    }

    /// <summary>Every question named, as "id {facts}", each held to its row's facts.</summary>
    private static List<(string Id, JsonObject Facts)> NamedIn(string launcher, string output)
    {
        var named = new List<(string, JsonObject)>();
        foreach (Match match in Line.Matches(output))
        {
            string id = match.Groups[1].Value;
            JsonObject facts = JsonNode.Parse(match.Groups[2].Value)!.AsObject();
            JsonNode? row = RowsOf(launcher).Find(candidate => candidate["id"]!.ToString() == id);
            Assert.True(row is not null, $"{launcher} names {id}, which has no row");
            var expected = new List<string>();
            foreach (JsonNode? fact in row!["facts"]!.AsArray()) expected.Add(fact!.ToString());
            var given = new List<string>();
            foreach (var fact in facts) given.Add(fact.Key);
            Assert.Equal(expected, given);
            named.Add((id, facts));
        }
        return named;
    }

    // MARK: - The contract and the launchers name the same questions

    [Fact]
    public void EachLauncherNamesExactlyTheQuestionsTheContractGivesIt()
    {
        foreach (string launcher in Launchers)
        {
            var named = new SortedSet<string>(StringComparer.Ordinal);
            foreach (string line in CodeLines(launcher))
            {
                if (line.TrimStart().StartsWith("function ", StringComparison.Ordinal)) continue;
                foreach (Match match in NamesAQuestion.Matches(line)) named.Add(match.Groups[1].Value);
            }
            var expected = new SortedSet<string>(StringComparer.Ordinal);
            foreach (JsonNode row in RowsOf(launcher)) expected.Add(row["id"]!.ToString());
            Assert.NotEmpty(expected);
            Assert.True(expected.SetEquals(named),
                $"{launcher} names {string.Join(", ", named)}; the contract gives it {string.Join(", ", expected)}");
        }
    }

    /// <summary>The two launchers with a guard are held by <see cref="PublishAndLauncherContractTests"/>; setup.ps1 has none.</summary>
    [Fact]
    public void SetupsOneQuestionIsNamedAndStopsJustAboveIt()
    {
        List<string> lines = CodeLines("setup.ps1");
        int question = lines.FindIndex(line => line.Contains("Read-Host", StringComparison.Ordinal));
        Assert.Equal(question, lines.FindLastIndex(line => line.Contains("Read-Host", StringComparison.Ordinal)));
        Assert.Equal("Write-QuestionName noBackup", lines[question - 2].Trim());
        Assert.Equal("if ($env:PLANTOIR_RUN_BY_APP -ceq '1') { exit 3 }", lines[question - 1].Trim());
    }

    [Fact]
    public void TheNamingIsOneFunctionInAllThreeLaunchers()
    {
        string first = Lifted("deploy.ps1", "function Write-QuestionName(");
        Assert.Equal(first, Lifted("preview.ps1", "function Write-QuestionName("));
        Assert.Equal(first, Lifted("setup.ps1", "function Write-QuestionName("));
        Assert.Contains("$env:" + Rules["variable"]!, first);
        Assert.Contains("PLANTOIR_QUESTION: ", first);
        Assert.StartsWith("PLANTOIR_QUESTION: ", Rules["line"]!.ToString());
    }

    // MARK: - Which stop, and which are still asked

    [Theory]
    [InlineData("deploy.ps1")]
    [InlineData("preview.ps1")]
    public void ALauncherStopsAtExactlyTheQuestionsNobodyAnswers(string launcher)
    {
        var stops = new List<string>();
        Match list = Regex.Match(Lifted(launcher, "function Assert-CanAsk("), @"@\(([^)]*)\) -ccontains \$id");
        Assert.True(list.Success, launcher + " has no list of the questions it stops at");
        foreach (Match id in Regex.Matches(list.Groups[1].Value, "'([^']+)'")) stops.Add(id.Groups[1].Value);
        stops.Sort(StringComparer.Ordinal);
        Assert.Equal(NobodyAnswers(launcher), stops);
    }

    [Theory]
    [InlineData("deploy.ps1")]
    [InlineData("preview.ps1")]
    public void EachQuestionIsNamedThenStopsOrGoesOnAsItsRowSays(string launcher)
    {
        int stopped = Rules["exitCode"]!.GetValue<int>();
        foreach (JsonNode row in RowsOf(launcher))
        {
            string id = row["id"]!.ToString();
            string call = "Assert-CanAsk " + id + " 'The question' 'What to do'";
            bool nobody = row["answeredBy"]!.ToString() == "nobody";

            var byTheApp = Run(launcher, call, byTheApp: true);
            Assert.Equal((id, nobody ? stopped : 0), (id, byTheApp.Exit));
            Assert.Contains("PLANTOIR_QUESTION: " + id + " {}\n", byTheApp.Output);
            Assert.Equal(!nobody, byTheApp.Output.Contains("WENT ON", StringComparison.Ordinal));
            Assert.DoesNotContain("nobody is here to answer", byTheApp.Output);

            var byHand = Run(launcher, call, byTheApp: false);
            Assert.Equal((0, "WENT ON\n"), byHand);
        }
    }

    [Fact]
    public void UnderNonInteractiveItIsNamedAndRefused()
    {
        var (exit, output) = Run("deploy.ps1", "Assert-CanAsk netlifyToken 'Paste Netlify token' 'What to do'",
                                 byTheApp: true, nonInteractive: true);

        Assert.Equal(Rules["exitCode"]!.GetValue<int>(), exit);
        Assert.Equal("netlifyToken", Assert.Single(NamedIn("deploy.ps1", output)).Id);
        Assert.Contains("nobody is here to answer", output);
        Assert.Contains("   Paste Netlify token\n", output);
    }

    // MARK: - The questions as the launchers put them

    [Theory]
    [InlineData("deploy.ps1", "$COURSE_CODE")]
    [InlineData("preview.ps1", "$COURSE")]
    public void TheCourseCodeQuestionStopsAndTakesNoDefault(string launcher, string variable)
    {
        string body = TheZeroGuard(launcher, variable);

        var (exit, output) = Run(launcher, body, byTheApp: true, typed: "'y'");
        Assert.Equal(Rules["exitCode"]!.GetValue<int>(), exit);
        var (id, facts) = Assert.Single(NamedIn(launcher, output));
        Assert.Equal(("courseCodeZero", "ICS30", "ICS3O"), (id, facts["course"]!.ToString(), facts["suggested"]!.ToString()));
        Assert.DoesNotContain(Asked, output);
        Assert.DoesNotContain("Using corrected course code", output);
        Assert.DoesNotContain("Continuing with", output);

        var byHand = Run(launcher, body, byTheApp: false, typed: "'y'");
        Assert.Equal(0, byHand.Exit);
        Assert.Contains("COURSE ICS3O", byHand.Output);
        Assert.DoesNotContain("PLANTOIR_QUESTION", byHand.Output);
    }

    /// <summary>The launcher's own guard for a code ending in a zero, given ICS30, then the code it went on with.</summary>
    private string TheZeroGuard(string launcher, string variable) =>
        "$ScriptDir = " + "'" + _root.Replace("'", "''") + "'\n" + variable + " = 'ICS30'\n" +
        Lifted(launcher, "if (" + variable + " -match '^[A-Z]{3}[0-9]0$' -and ") + "Write-Host ('COURSE ' + " + variable + ")";

    /// <summary>S3: the folder <c>courses\ICS30</c> is there, so the code is not a slip, though ICS3O is there too.</summary>
    [Theory]
    [InlineData("deploy.ps1", "$COURSE_CODE")]
    [InlineData("preview.ps1", "$COURSE")]
    public void ACourseWhoseOwnCodeEndsInAZeroIsNotAskedAbout(string launcher, string variable)
    {
        Directory.CreateDirectory(Path.Combine(_root, "courses", "ICS30"));
        Directory.CreateDirectory(Path.Combine(_root, "courses", "ICS3O"));
        File.WriteAllText(Path.Combine(_root, "courses", "ICS3O", "course_config.json"), "{}");
        string body = TheZeroGuard(launcher, variable);

        foreach (bool byTheApp in new[] { true, false })
        {
            foreach (bool nonInteractive in new[] { true, false })
            {
                Assert.Equal((0, "COURSE ICS30\nWENT ON\n"), Run(launcher, body, byTheApp, nonInteractive: nonInteractive));
            }
        }
    }

    /// <summary>Nothing in Plantoir answers it, so the refusal names the question and sends nobody there.</summary>
    [Theory]
    [InlineData("deploy.ps1", "$COURSE_CODE", " Nothing was deployed.")]
    [InlineData("preview.ps1", "$COURSE", " Nothing was built.")]
    public void TheZeroQuestionsRefusalSendsNobodyToPlantoir(string launcher, string variable, string nothingWasDone)
    {
        var (exit, output) = Run(launcher, TheZeroGuard(launcher, variable), byTheApp: false, nonInteractive: true);

        Assert.Equal(Rules["exitCode"]!.GetValue<int>(), exit);
        Assert.Contains("   Fix course code to 'ICS3O'? [Y/n]\n" + nothingWasDone + "\n", output);
        Assert.DoesNotContain("I see setup data", output);
    }

    /// <summary>
    /// The whole of <c>preview.ps1 ICS30 1 --stop</c>, run from another folder:
    /// it stops ICS30's own section and leaves ICS3O's alone. Each stand-in is
    /// a process with a build's arguments that waits for its input to close.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void StopForThatCourseStopsItsOwnSection(bool byTheApp)
    {
        string folder = Path.Combine(_root, "folder");
        string runtime = Path.Combine(_root, "runtime");
        string elsewhere = Path.Combine(_root, "elsewhere");
        Directory.CreateDirectory(Path.Combine(folder, "courses", "ICS30"));
        Directory.CreateDirectory(runtime);
        Directory.CreateDirectory(elsewhere);
        File.WriteAllText(Path.Combine(runtime, "manifest.json"), "{}");
        File.Copy(Path.Combine(ContractLoader.RepositoryRoot, "preview.ps1"), Path.Combine(folder, "preview.ps1"));

        using Process its = ABuildOf("ICS30");
        using Process another = ABuildOf("ICS3O");
        try
        {
            var info = new ProcessStartInfo("powershell.exe",
                $"-NoProfile -ExecutionPolicy Bypass -File \"{Path.Combine(folder, "preview.ps1")}\" ICS30 1 --stop")
            {
                WorkingDirectory = elsewhere,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
            };
            string variable = Rules["variable"]!.ToString();
            info.EnvironmentVariables.Remove(variable);
            if (byTheApp) info.EnvironmentVariables[variable] = Rules["value"]!.ToString();
            info.EnvironmentVariables["PLANTOIR_RUNTIME"] = runtime;
            using Process stop = Process.Start(info)!;
            stop.StandardInput.Close();
            Task<string> errors = stop.StandardError.ReadToEndAsync();
            string output = stop.StandardOutput.ReadToEnd();
            stop.WaitForExit();

            Assert.True(stop.ExitCode == 0, output + errors.Result);
            Assert.DoesNotContain("PLANTOIR_QUESTION", output);
            Assert.DoesNotContain("ends with zero", output);
            Assert.Contains("Stopping preview processes for ICS30 section 1", output);
            Assert.True(its.WaitForExit(TimeSpan.FromSeconds(30)), "ICS30's own build was left running: " + output);
            Assert.False(another.HasExited, "ICS3O's build was stopped: " + output);
        }
        finally
        {
            foreach (Process build in new[] { its, another })
            {
                if (!build.HasExited) build.Kill(entireProcessTree: true);
                build.WaitForExit();
            }
        }
    }

    private static Process ABuildOf(string course) =>
        Process.Start(new ProcessStartInfo("powershell.exe",
            $"-NoProfile -Command \"[void][Console]::In.ReadLine() # build_site.py --course {course} --section 1 #\"")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
        })!;

    [Fact]
    public void ASectionTheSettingsDoNotListStopsThePreview()
    {
        string body = "$COURSE = 'ICS3U'\n$SECTION = 7\n$list = @('1', '2')\n" +
            Lifted("preview.ps1", "if ($list -notcontains ($SECTION.ToString())) {");

        var (exit, output) = Run("preview.ps1", body, byTheApp: true, typed: "'y'");
        Assert.Equal(Rules["exitCode"]!.GetValue<int>(), exit);
        var (id, facts) = Assert.Single(NamedIn("preview.ps1", output));
        Assert.Equal(("sectionNotListed", "ICS3U", "7"), (id, facts["course"]!.ToString(), facts["section"]!.ToString()));
        Assert.DoesNotContain(Asked, output);

        var byHand = Run("preview.ps1", body, byTheApp: false, typed: "'y'");
        Assert.Equal(0, byHand.Exit);
        Assert.Contains(Asked + "Continue anyway? [y/N]", byHand.Output);
        Assert.DoesNotContain("PLANTOIR_QUESTION", byHand.Output);
    }

    [Fact]
    public void TheNoBackupQuestionStops()
    {
        string body = "$PassthruArgs = @('--no-backup')\n" +
            Lifted("setup.ps1", "if ($PassthruArgs.Count -gt 0 -and ($PassthruArgs -contains '--no-backup')) {");

        var (exit, output) = Run("setup.ps1", body, byTheApp: true, typed: "'yes'");
        Assert.Equal(Rules["exitCode"]!.GetValue<int>(), exit);
        Assert.Equal("noBackup", Assert.Single(NamedIn("setup.ps1", output)).Id);
        Assert.DoesNotContain(Asked, output);

        var byHand = Run("setup.ps1", body, byTheApp: false, typed: "'yes'");
        Assert.Equal(0, byHand.Exit);
        Assert.Contains("Proceeding without backup", byHand.Output);
        Assert.DoesNotContain("PLANTOIR_QUESTION", byHand.Output);
    }

    [Theory]
    [InlineData("netlifyToken", "Paste Netlify token", false)]
    [InlineData("cloudflareToken", "Paste Cloudflare token", false)]
    [InlineData("settingsToken", "Paste the token", true)]
    public void ATokenQuestionIsNamedAndOnlySettingsStops(string id, string question, bool stops)
    {
        // The call as deploy.ps1 makes it, then the function it calls.
        Assert.Contains(CodeLines("deploy.ps1"), line => line.Contains("Read-PastedToken " + id + " \"" + question + "\"", StringComparison.Ordinal));
        string body = Lifted("deploy.ps1", "function Read-PastedToken(") +
            "$token = Read-PastedToken " + id + " '" + question + "' 'What to do'\nWrite-Host ('LENGTH ' + $token.Length)";

        var (exit, output) = Run("deploy.ps1", body, byTheApp: true, typed: "'made-up'");
        Assert.Equal(stops ? Rules["exitCode"]!.GetValue<int>() : 0, exit);
        Assert.Equal(id, Assert.Single(NamedIn("deploy.ps1", output)).Id);
        Assert.Equal(!stops, output.Contains(Asked + question, StringComparison.Ordinal));
        Assert.Equal(!stops, output.Contains("LENGTH 7", StringComparison.Ordinal));
        Assert.DoesNotContain("made-up", output);
    }

    [Fact]
    public void TheAccountQuestionIsNamedAndStillAsked()
    {
        string body = Lifted("deploy.ps1", "function Read-CloudflareAccountId {") + "Write-Host ('ACCOUNT ' + (Read-CloudflareAccountId))";
        var (exit, output) = Run("deploy.ps1", body, byTheApp: true, typed: "('a' * 32)");

        Assert.Equal(0, exit);
        Assert.Equal("cloudflareAccountID", Assert.Single(NamedIn("deploy.ps1", output)).Id);
        Assert.Contains("ACCOUNT " + new string('a', 32), output);
    }

    [Fact]
    public void ThePlansUsernameAndPasswordAreNamedAtEveryTry()
    {
        string body = "$COURSE_CODE = 'AP CALC'\n" + Lifted("deploy.ps1", "function Read-PlanAnswer(") +
            Lifted("deploy.ps1", "function Read-PlanCredential {") +
            "if ((Read-PlanCredential) -ceq 'colleagues: a long one ') { Write-Host 'TAKEN' }";
        const string typed = "'two words', 'colleagues', 'short', ' a long one '";

        var (exit, output) = Run("deploy.ps1", body, byTheApp: true, typed: typed);
        Assert.Equal(0, exit);
        Assert.Contains("TAKEN", output);
        var named = new List<string>();
        foreach (var (id, facts) in NamedIn("deploy.ps1", output))
        {
            Assert.Equal("AP CALC", facts["course"]!.ToString());
            named.Add(id);
        }
        Assert.Equal(new[] { "unitPlanUsername", "unitPlanUsername", "unitPlanPassword", "unitPlanPassword" }, named);
        // Each line is directly before its question.
        Assert.Equal(4, Regex.Matches(output, @"^PLANTOIR_QUESTION: [^\n]*\n" + Asked, RegexOptions.Multiline).Count);

        var byHand = Run("deploy.ps1", body, byTheApp: false, typed: typed);
        Assert.Contains("TAKEN", byHand.Output);
        Assert.DoesNotContain("PLANTOIR_QUESTION", byHand.Output);

        // Set to happen on its own: named once, and refused before anything is explained.
        var refused = Run("deploy.ps1", body, byTheApp: true, nonInteractive: true);
        Assert.Equal(Rules["exitCode"]!.GetValue<int>(), refused.Exit);
        Assert.Equal("unitPlanUsername", Assert.Single(NamedIn("deploy.ps1", refused.Output)).Id);
        Assert.DoesNotContain("Colleagues will be asked", refused.Output);
    }

    [Fact]
    public void AFactWithQuotesInItIsStillJson()
    {
        const string awkward = "A\"B\\C é";
        var (_, output) = Run("deploy.ps1",
            "Write-QuestionName courseCodeZero @('course', '" + awkward + "', 'suggested', \"x`ny\")", byTheApp: true);

        var (_, facts) = Assert.Single(NamedIn("deploy.ps1", output));
        Assert.Equal((awkward, "xy"), (facts["course"]!.ToString(), facts["suggested"]!.ToString()));
    }
}
