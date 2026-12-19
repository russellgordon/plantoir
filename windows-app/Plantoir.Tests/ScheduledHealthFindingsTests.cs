using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Tests;

/// <summary>
/// What a scheduled deploy leaves behind about a course's folders, and what
/// the app does with it in the morning.
///
/// <para>The scheduled run publishes ANYWAY — a slightly inaccurate curriculum
/// map is a paper cut, a site update the teacher was counting on that silently
/// did not happen is not — so everything here is about the "afterwards", and
/// about the wrapper's own ordering, which has no runner behind it.</para>
/// </summary>
[Collection(SharedActivityState.Name)]
public class ScheduledHealthFindingsTests : IDisposable
{
    private readonly string _trailPath;
    private readonly string _dir;

    public ScheduledHealthFindingsTests()
    {
        _trailPath = Path.Combine(Path.GetTempPath(), $"plantoir-trail-{Guid.NewGuid():N}.txt");
        ActivityTrail.SetCustomLogPathForTesting(_trailPath);
        _dir = Path.Combine(Path.GetTempPath(), $"plantoir-sched-health-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        try { File.Delete(_trailPath); } catch { }
        try { Directory.Delete(_dir, recursive: true); } catch { }
    }

    private string Trail() => File.Exists(_trailPath) ? File.ReadAllText(_trailPath) : "";

    private static string MarkerLine(string name, string course = "ICS3U", int section = 1) =>
        $"{SiteHealthFinding.Marker} {{\"name\": \"{name}\", \"sentence\": \"A sentence.\", " +
        $"\"detail\": \"Some detail.\", \"fixable\": true, \"course\": \"{course}\", \"section\": {section}}}";

    private void WriteRecord(string course, int section, params string[] lines) =>
        File.WriteAllLines(Path.Combine(_dir, TaskScheduling.OldHealthRecordName(course, section)), lines);

    // ---- Reading it back -------------------------------------------------

    [Fact]
    public void ANightThatFoundNothingLeavesNothingToRead()
    {
        Assert.Empty(ScheduledHealthFindings.TakeFrom(_dir, "ICS3U", 1));
        Assert.Equal("", Trail());
    }

    [Fact]
    public void TheRecordIsReadWithTheSameParserALiveBuildUses()
    {
        WriteRecord("ICS3U", 1, MarkerLine("mediaFolderMissing"), MarkerLine("noGradedFolders"));

        var found = ScheduledHealthFindings.TakeFrom(_dir, "ICS3U", 1);

        Assert.Equal(new[] { "mediaFolderMissing", "noGradedFolders" },
                     found.Select(f => f.Name).ToArray());
    }

    [Fact]
    public void ItIsReportedOnceRatherThanEveryMorning()
    {
        WriteRecord("ICS3U", 1, MarkerLine("mediaFolderMissing"));

        Assert.Single(ScheduledHealthFindings.TakeFrom(_dir, "ICS3U", 1));
        Assert.Empty(ScheduledHealthFindings.TakeFrom(_dir, "ICS3U", 1));
    }

    [Fact]
    public void OneSectionsRecordIsNotAnothersSection()
    {
        WriteRecord("ICS3U", 2, MarkerLine("mediaFolderMissing", section: 2));

        Assert.Empty(ScheduledHealthFindings.TakeFrom(_dir, "ICS3U", 1));
        Assert.Single(ScheduledHealthFindings.TakeFrom(_dir, "ICS3U", 2));
    }

    [Fact]
    public void ARecordThatCannotBeReadIsConsumedRatherThanRetriedForever()
    {
        WriteRecord("ICS3U", 1, "this is not a finding at all");

        Assert.Empty(ScheduledHealthFindings.TakeFrom(_dir, "ICS3U", 1));
        Assert.False(File.Exists(Path.Combine(_dir, TaskScheduling.OldHealthRecordName("ICS3U", 1))));
    }

    [Fact]
    public void TheTrailDatesItToTheNightItHappenedNotToThisMorning()
    {
        // A trail that dated an overnight problem to whenever somebody opened
        // the app would file it under the wrong night — and this line is the
        // ONLY record of it, since the run happened with the app closed.
        string path = Path.Combine(_dir, TaskScheduling.OldHealthRecordName("ICS3U", 1));
        File.WriteAllLines(path, new[] { MarkerLine("mediaFolderMissing") });
        var lastNight = DateTime.Now.AddHours(-9);
        File.SetLastWriteTime(path, lastNight);

        ScheduledHealthFindings.TakeFrom(_dir, "ICS3U", 1);

        Assert.Contains(lastNight.ToString("yyyy-MM-dd HH:mm"), Trail());
        Assert.Contains("(mediaFolderMissing)", Trail());
        Assert.Contains("ICS3U/1", Trail());
    }

    [Fact]
    public void TheWriterAndTheReaderAgreeOnTheFilename()
    {
        // The generated wrapper and this reader both call HealthRecordName.
        // A mismatch would fail in the quietest way available: written
        // faithfully every night, read never.
        Assert.EndsWith(TaskScheduling.HealthRecordName("ICS3U", 3, _dir),
                        ScheduledHealthFindings.SentinelPath("ICS3U", 3, _dir));
    }

    // ---- The wrapper's own ordering --------------------------------------

    private string GenerateWrapper()
    {
        string folder = Path.Combine(_dir, "work");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "deploy.ps1"), "# stub");
        File.WriteAllText(Path.Combine(folder, "preview.ps1"), "# stub");
        string? path = TaskScheduling.WriteWrapperScript(
            $"Plantoir-test-{Guid.NewGuid():N}", folder, Path.Combine(folder, "deploy.ps1"),
            "ICS3U", 1, Path.Combine(folder, "courses", "ICS3U"),
            Array.Empty<string>(),
            new[] { new CourseConfiguration.DeployDestination("local_folder", _dir) },
            "",
            Path.Combine(Path.GetTempPath(), "plantoir-legs-" + Guid.NewGuid().ToString("N") + ".legs"), [], null);
        Assert.NotNull(path);
        string script = File.ReadAllText(path!);
        try { File.Delete(path!); } catch { }
        return script;
    }

    [Fact]
    public void TheHealthScanRunsBeforeTheBuildFailureGuard()
    {
        // THE test in this class. Since 2026-09-01 a section with no index.md
        // exits NON-ZERO from --build-only, and that is precisely the run whose
        // findings the teacher most needs in the morning. A scan placed after
        // the guard would say nothing about the one failure that explains
        // itself — and nothing would notice, because the wrapper has no runner
        // and is executed at 6 a.m. with nobody watching.
        string script = GenerateWrapper();

        // Anchored on the COMMAND, not on the marker string: the marker also
        // appears in the comment above the build, which sits before the guard
        // whatever the real ordering is. Written the naive way first, and a
        // mutation — moving the guard above the scan — passed, which is how
        // this was caught.
        int scan = script.IndexOf("-SimpleMatch 'PLANTOIR_HEALTH:'", StringComparison.Ordinal);
        int guard = script.IndexOf("if ($buildExit -ne 0)", StringComparison.Ordinal);

        Assert.True(scan >= 0, "the wrapper does not scan for findings at all");
        Assert.True(guard >= 0, "the wrapper does not guard on the build's exit code");
        Assert.True(scan < guard, "the scan must come BEFORE the build-failure guard");
    }

    [Fact]
    public void TheBuildsExitCodeIsSettledBeforeAnythingElseRuns()
    {
        // Everything between the build and the guard runs commands of its own,
        // and $LASTEXITCODE is whatever ran last. The guard that decides
        // whether anything is published must test THIS build's code.
        //
        // Anchored on the INVOCATION, not on "--build-only": that string also
        // appears in the comment above the build, so anchoring on it made the
        // ordering trivially true. Same defect as the one found in the test
        // below, and worth stating twice because it is this file's whole risk.
        string script = GenerateWrapper().Replace("\r\n", "\n");

        int build = script.IndexOf("Start-Process -FilePath 'powershell.exe'", StringComparison.Ordinal);
        int settle = script.IndexOf("$buildExit =", StringComparison.Ordinal);
        int scan = script.IndexOf("-SimpleMatch 'PLANTOIR_HEALTH:'", StringComparison.Ordinal);

        Assert.True(build >= 0, "the build is not run as a child process");
        Assert.True(settle > build, "the exit code is not settled after the build");
        Assert.True(settle < scan, "the exit code must be settled BEFORE the scan runs its own commands");
        // And EVERY guard must test the settled variable, never the live
        // $LASTEXITCODE, which the scan's own commands have overwritten by
        // then. There are two branches as of 2026-09-09 — a build that stopped
        // for a question exits 3 and is told apart from one that broke, because
        // the two need different sentences — and the risk is the same for both:
        // a branch reading $LASTEXITCODE here would decide whether to publish
        // from whatever Select-String last returned.
        Assert.Contains("if ($buildExit -eq 3) {", script);
        Assert.Contains("} elseif ($buildExit -ne 0) {", script);
        Assert.Contains("Write-Host 'Could not build this section, so nothing was deployed.'", script);

        // A wider check — "nothing between the build and the deploy legs reads
        // $LASTEXITCODE" — was written here and then removed. It cannot be
        // stated as a substring: the settling line itself reads $LASTEXITCODE,
        // which is the whole point of it, and the comment block above the build
        // NAMES the variable while explaining why. It failed for prose, which
        // is how a test earns being deleted rather than fixed. The two branch
        // headers above are the property that matters and they say it exactly.
    }

    [Fact]
    public void TheBuildRunsAsAChildProcessWithOsLevelRedirection()
    {
        // NOT through a PowerShell pipeline. preview.ps1 sets
        // $ErrorActionPreference = 'Stop', and in Windows PowerShell 5.1
        // merging a native command's stderr into the pipeline makes the first
        // stderr LINE a terminating error that propagates out of the callee and
        // kills the wrapper with it — no exit code, no scan, no deploy, nothing
        // said. ScheduledWrapperRunTests proves the behaviour by running it;
        // this pins the mechanism so a "tidy-up" cannot reintroduce the pipe.
        string script = GenerateWrapper();

        Assert.Contains("-RedirectStandardOutput $buildLog", script);
        Assert.Contains("-RedirectStandardError $buildErrLog", script);

        // Comments stripped first — the comment ABOVE the build names both
        // operators in order to explain why they are not used, and asserting
        // over the whole file failed on the explanation rather than on any code.
        string code = string.Join("\n", script.Replace("\r\n", "\n").Split('\n')
                                              .Where(line => !line.TrimStart().StartsWith("#")));
        Assert.DoesNotContain("*>&1", code);
        Assert.DoesNotContain("2>&1", code);
    }

    [Fact]
    public void ACleanRunClearsWhatAnEarlierRunLeft()
    {
        // A problem the teacher has since put right must stop being reported.
        // Pinned by POSITION, not by presence: the clear belongs in the branch
        // taken when NO markers were found, and a presence check passes just as
        // happily with it sitting in the other one.
        string script = GenerateWrapper().Replace("\r\n", "\n");

        int found = script.IndexOf("if ($markers.Count -gt 0) {", StringComparison.Ordinal);
        int otherwise = script.IndexOf("} else {", found, StringComparison.Ordinal);
        int clear = script.IndexOf("Remove-Item -LiteralPath $healthFile", StringComparison.Ordinal);

        Assert.True(found >= 0 && otherwise > found, "the wrapper does not branch on whether anything was found");
        Assert.True(clear > otherwise, "the clear must be in the NOTHING-FOUND branch");
    }

    [Fact]
    public void ACaptureThatCannotBeSetUpStillPublishes()
    {
        // Losing the findings is a pity; losing the publish is not acceptable.
        // The fallback must actually RUN the launcher, which a bare "} else {"
        // check does not establish.
        string script = GenerateWrapper().Replace("\r\n", "\n");

        int captured = script.IndexOf("if ($buildLog) {", StringComparison.Ordinal);
        int fallback = script.IndexOf("} else {", captured, StringComparison.Ordinal);
        // The whole invocation, flags included. Pinned as a literal on purpose
        // — it is the fallback nobody exercises — but it must be the literal
        // the writer actually emits: --non-interactive joined it on 2026-09-09
        // and this said "the fallback branch does not run the launcher
        // plainly", which is a true sentence about a test that was simply out
        // of date.
        int plainRun = script.IndexOf(
            "preview.ps1' 'ICS3U' '1' --build-only --non-interactive\n", StringComparison.Ordinal);

        Assert.True(captured >= 0, "there is no captured branch");
        Assert.True(plainRun > fallback, "the fallback branch does not run the launcher plainly");
    }

    [Fact]
    public void NoJsonIsInterpretedInPowerShell()
    {
        // The lines are copied verbatim and parsed in C#. A shell that parsed
        // them would be a second implementation to keep in step.
        string script = GenerateWrapper();

        Assert.Contains("-SimpleMatch 'PLANTOIR_HEALTH:'", script);
        Assert.DoesNotContain("ConvertFrom-Json", script);
    }

    /// <summary>
    /// #279: the wrapper's own scan line keeps the build's PLANTOIR_DATED:
    /// lines too, and what it keeps reaches the trail. The generated
    /// Select-String line is run for real in Windows PowerShell over a build
    /// log carrying a dated line, a health line and chatter; what it selects is
    /// written as the record, and <see cref="ScheduledHealthFindings.TakeFrom"/>
    /// reads it back. Without the pattern the dated line never reaches the
    /// record, and an overnight publish — the build likeliest to rewrite pages
    /// — leaves no trail line. #584 (mac #645): the build's PLANTOIR_REPAIRED:
    /// line rides the same scan, glued to the tail of other output as the
    /// launchers can leave it, and reaches the trail as
    /// <c>folder problem repaired</c>.
    /// </summary>
    [Fact]
    public void TheWrappersScanKeepsTheDatedLineAndItReachesTheTrail()
    {
        string script = GenerateWrapper();
        string scanLine = script.Split('\n').Single(line => line.TrimStart().StartsWith("$markers = @(Select-String", StringComparison.Ordinal)).Trim();

        string folder = Path.Combine(Path.GetTempPath(), "wrapper-dated-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string trail = Path.Combine(folder, "activity.txt");
        ActivityTrail.SetCustomLogPathForTesting(trail);
        try
        {
            string log = Path.Combine(folder, "build.log");
            string record = Path.Combine(folder, TaskScheduling.OldHealthRecordName("ICS4U", 1));
            File.WriteAllLines(log, new[]
            {
                "Building step 3 of 7",
                "Gave 1 of your pages the date of the first class that links to them",
                "PLANTOIR_DATED: {\"course\": \"ICS4U\", \"section\": 1, \"pages\": [\"section1/index\"]}",
                "Put quotes around the title of the front page of ICS4U Section 1, so the colon in it no longer stops the page's settings being read and the website has its front page.",
                "Building PLANTOIR_REPAIRED: {\"course\": \"ICS4U\", \"section\": 1, \"repair\": \"frontPageTitleQuoted\", \"page\": \"section1/index\"}",
                "done",
            });
            string command = $"$scanned = @('{log}'); {scanLine}; Set-Content -LiteralPath '{record}' -Value $markers -Encoding utf8";
            var start = new System.Diagnostics.ProcessStartInfo("powershell.exe", new[] { "-NoProfile", "-NonInteractive", "-Command", command })
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            };
            using (var process = System.Diagnostics.Process.Start(start)!)
            {
                process.WaitForExit(60_000);
            }

            Assert.True(File.Exists(record), "the wrapper's scan selected nothing");
            ScheduledHealthFindings.TakeFrom(folder, "ICS4U", 1);
            string written = File.ReadAllText(trail);
            Assert.Contains("the build gave 1 page the date of their class: section1/index", written);
            Assert.Contains("ICS4U/1 · the build put quotes around the title of the front page (section1/index) so it could be read", written);
        }
        finally
        {
            ActivityTrail.SetCustomLogPathForTesting(_trailPath);
            try { Directory.Delete(folder, recursive: true); } catch { }
        }
    }
}
