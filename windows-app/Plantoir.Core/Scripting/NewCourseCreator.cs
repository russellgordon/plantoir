using System;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;

namespace Plantoir.Core.Scripting;

/// <summary>
/// "The wizard with every answer pre-filled": the app writes the teacher's
/// choices to course_config.json first, runs the REAL setup launcher, and
/// presses Return at each prompt — the wizard re-reads the file as its
/// saved defaults, so a plain Return accepts every one. The one exception,
/// the course-code prompt, is answered explicitly.
/// </summary>
public sealed class NewCourseCreator
{
    public ScriptRunner Runner { get; }
    public bool IsCreating { get; private set; }
    public string? PreparationProblem { get; private set; }
    public string? InstalledExampleCode { get; private set; }

    /// <summary>The code the course was made under, read by the wizard after the run.</summary>
    public string CourseCode => _courseCode;

    /// <summary>The code the course landed under, or null when no course landed (a failed, stopped or refused run): the course the wizard selects (#899 Win-6 review LOW).</summary>
    public string? LandedCourseCode { get; private set; }

    private string _courseCode = "";
    private long _respondedVersion = -1;
    private int _responsesSent;

    /// <summary>
    /// Where the bundled skeletons live, so the <c>course created</c> line can
    /// name the subject a skeleton course started from. Null leaves the
    /// subject out ("the general course skeleton").
    /// </summary>
    public string? SkeletonsRoot { get; init; }

    /// <summary>The Undo list the course's step is made on: this process's by default, a test's own in a test (#899 Win-6).</summary>
    internal UndoForThisProcess? Undo { get; init; }

    /// <summary>A test's door over <see cref="Undo"/>; the list's own by default.</summary>
    internal UndoDoor? UndoDoorOfATest { get; init; }

    /// <summary>
    /// Told once, where the run was started from, when a reference course's
    /// setup has ended and its folder is about to be locked and put in place:
    /// the dialog greys Cancel then, there being nothing left to stop.
    /// </summary>
    public Action? WhenSetupHasEnded { get; set; }

    public NewCourseCreator(ScriptRunner runner) => Runner = runner;

    /// <summary>
    /// Takes the finished course in at <c>courses/&lt;courseCode&gt;</c> as ONE
    /// step through the door (#899 Win-6; the mac's <c>NewCourseCreator.land</c>):
    /// one <c>createTree</c> by Win-1's take-in, made by the wizard, holding
    /// the whole course, with no section. Forward it is one rename that never
    /// replaces anything, so a course of that code made meanwhile refuses it.
    /// Throws, having taken nothing in, when the door refuses; the staged
    /// folder is then still the caller's.
    /// </summary>
    internal static void Land(string stagedFull, string courseCode, string coursesDirectory, string action,
        UndoForThisProcess? undo = null, UndoDoor? door = null)
    {
        string place = Path.Combine(coursesDirectory, courseCode);
        string workingFolder = Path.GetDirectoryName(Path.GetFullPath(coursesDirectory))!;
        var step = new UndoActionStep(new UndoStepMaker("wizard", action), workingFolder, courseCode, null,
            holds: "course", undo: undo, door: door);
        step.TakeInTree(stagedFull, place);
        step.Make();
    }

    /// <summary>
    /// What New Course says when its landing was refused or not made: a
    /// course of that code there now is the code's own sentence; another
    /// change still being made is <c>refusedForAnotherChange.newCourse</c> and
    /// <c>waitAMoment</c> (#899 Win-36, Round 18 number 2); anything else as it came.
    /// </summary>
    internal static string ProblemAfterLanding(Exception error, string courseCode, string coursesDirectory)
    {
        string place = Path.Combine(coursesDirectory, courseCode);
        if (Directory.Exists(place) || File.Exists(place)) return CourseCodeValidator.AlreadyExists(courseCode);
        if (error is UndoStepAnotherChangeException)
            return RefusedForAnotherChange.Said(RefusedForAnotherChange.NewCourse(courseCode));
        return error.Message;
    }

    public async Task CreateCourse(JObject configuration, string workspacePath)
    {
        PreparationProblem = null;
        LandedCourseCode = null;
        if (configuration["course_code"]?.ToString() is not { Length: > 0 } storedCode)
        {
            PreparationProblem = "The course needs a code.";
            return;
        }
        _courseCode = storedCode.ToUpperInvariant();

        // The launcher must exist BEFORE anything is written: writing
        // course_config.json first and then failing to launch left a
        // half-made course that both blocked a retry ("already exists") and
        // stopped the folder counting as empty, so the picker no longer
        // offered to set it up. Found by adversarial testing, 2026-08-19.
        if (!File.Exists(Path.Combine(workspacePath, "setup.ps1")))
        {
            PreparationProblem = "This working folder isn't ready yet. Choose it from the File menu first, then create the course.";
            return;
        }
        // And for the same reason, before anything is written (#473): while
        // the app is still copying its tools into the folder, or could not
        // finish, setup.ps1 would build from a half-copied folder.
        if (ToolchainReadiness.Refusal(workspacePath) is { } notReady)
        {
            PreparationProblem = notReady;
            return;
        }

        // An existing folder at the plain name is refused BEFORE anything is
        // claimed, with the wizard's own sentence: that is last year's course,
        // not another window making this one.
        string coursesDirectory = Workspace.CoursesDirectory(workspacePath);
        string plainFolder = Path.Combine(coursesDirectory, _courseCode);
        if (Directory.Exists(plainFolder) || File.Exists(plainFolder))
        {
            PreparationProblem = CourseCodeValidator.AlreadyExists(_courseCode);
            return;
        }

        // Claimed before anything is written (#899 night-5, the mac's
        // prepareTheStagedCourse): when another window or another copy of
        // Plantoir is making ICS3U, this one is made as "ICS3U 2", the
        // Finder's way. Folder AND code both become that name (Russell,
        // Round 3), and nothing is shown for it.
        var (claim, claimedName) = ReferenceStaging.ClaimTheNextFreeName(coursesDirectory, _courseCode);
        if (claim.Outcome != ReferenceStaging.Outcome.Claimed)
        {
            PreparationProblem = claim.Reason;
            return;
        }
        try
        {
            await MakeTheClaimedCourse(configuration, workspacePath, coursesDirectory, claimedName);
        }
        finally
        {
            // The staged folder is taken away whenever the course did not land
            // (a landed course's staged name is already gone), and the claim
            // is given back last, on every path: landed, failed or refused.
            ReferenceStaging.Remove(Path.Combine(coursesDirectory, ReferenceStaging.StagingName(claimedName)));
            ReferenceStaging.GiveBack(coursesDirectory, claimedName);
        }
    }

    /// <summary>The folder a reference course landed in, or null when none did: the course the wizard selects (#823).</summary>
    public string? MadeReferenceFolderName { get; private set; }

    /// <summary>
    /// Makes a course straight onto the Reference Courses shelf (#823, the
    /// mac's <c>createReferenceCourse</c>), even when a live course has its
    /// code: <see cref="ReferenceCreation.Prepare"/>, the real setup inside
    /// the hidden folder, <see cref="ReferenceCreation.Finish"/>. No
    /// <c>course created</c> line: that one names the code alone, which beside
    /// a live course of the same code would read as that course.
    /// <paramref name="answer"/> is what the teacher answered when the name was
    /// taken (#1002), or null when nothing was asked.
    /// </summary>
    public async Task CreateReferenceCourse(JObject configuration, int? schoolYear, string workspacePath,
        IReadOnlyCollection<string> existingFolderNames, IReadOnlyCollection<ReferenceCourse.Shelved> shelved, string? madeGroupId = null,
        ReferenceReplacer.Answer? answer = null, ReferenceReplacer.World? replaceWorld = null)
    {
        PreparationProblem = null;
        MadeReferenceFolderName = null;
        if (ToolchainReadiness.Refusal(workspacePath) is { } notReady)
        {
            PreparationProblem = notReady;
            return;
        }
        ReferenceCreation.Prepared prepared;
        try
        {
            prepared = ReferenceCreation.Prepare(configuration, schoolYear, Workspace.CoursesDirectory(workspacePath),
                existingFolderNames, shelved, madeGroupId, answer);
        }
        catch (ReferenceCreation.NotMade notMade)
        {
            PreparationProblem = notMade.Message;
            return;
        }
        _courseCode = prepared.ShownCode;
        _respondedVersion = -1;
        _responsesSent = 0;
        IsCreating = true;
        bool finishing = false;
        try
        {
            Runner.Milestones = TaskMilestones.CourseCreation;
            Runner.Run("setup.ps1", new[] { "--", "--reference-staging-folder", prepared.StagingName }, workspacePath);
            await PumpAnswers();
            await Runner.WaitUntilFinished();
            bool succeeded = Runner.LastRunSucceeded;
            bool stopped = Runner.WasStoppedByUser || Runner.WasCancelled;
            string transcript = Runner.Transcript.DisplayText;
            WhenSetupHasEnded?.Invoke();
            finishing = true;   // Finish takes the hidden folder away itself, however it ends
            var made = await Task.Run(() => ReferenceCreation.Finish(prepared, succeeded, stopped, transcript, Undo, UndoDoorOfATest,
                stopWasAsked: () => Runner.WasStoppedByUser || Runner.WasCancelled, replaceWorld: replaceWorld));
            MadeReferenceFolderName = made.FolderName;
        }
        catch (ReferenceCreation.NotMade notMade)
        {
            PreparationProblem = notMade.Message;
        }
        finally
        {
            if (!finishing) ReferenceCreation.TakeAway(prepared);
            IsCreating = false;
        }
    }

    private async Task MakeTheClaimedCourse(JObject configuration, string workspacePath,
        string coursesDirectory, string claimedName)
    {
        string typedCode = _courseCode;
        // The course code is the claimed name too, written before setup reads it.
        if (claimedName != _courseCode)
        {
            configuration = (JObject)configuration.DeepClone();
            configuration["course_code"] = claimedName;
            _courseCode = claimedName;
        }

        // Built in the claimed staged folder (#899 Win-6): nothing is written
        // under courses/<CODE> until the finished course is taken in whole.
        string staged = Path.Combine(coursesDirectory, ReferenceStaging.StagingName(claimedName));
        try
        {
            Directory.CreateDirectory(staged);
            CourseConfiguration.FromDictionary(configuration)
                .Write(Path.Combine(staged, "course_config.json"));
        }
        catch (Exception error)
        {
            PreparationProblem = $"Could not write the course configuration: {error.Message}";
            return;
        }

        // Read from the configuration just written, never from the interface;
        // written only once the course has landed. Setup finds the ready-made
        // pages and the curriculum pages by the exact code, so a course that
        // landed as "ICS3U 2" got neither and its line never says it did (the
        // mac's f0c883264, Win-5 review LOW 1); the skeleton is found by the
        // code's first three letters, so that part stays.
        bool landsUnderTheTypedCode = _courseCode == typedCode;
        var written = CourseConfiguration.FromDictionary(configuration);
        string line = written.Naming.IsNumbered
            // A club (#274) says so, with its page word and class folder — the
            // two things "my club's pages are not being seen" needs.
            ? ClubLine(_courseCode, written.Naming, written.ClassFolder)
            : StartingContentLine(
            _courseCode,
            takesExampleContent: landsUnderTheTypedCode
                                 && configuration["prepopulate_example_content"]?.Type == JTokenType.Boolean
                                 && configuration["prepopulate_example_content"]!.Value<bool>(),
            usesSkeleton: configuration["use_skeleton"]?.Type == JTokenType.Boolean
                          && configuration["use_skeleton"]!.Value<bool>(),
            skeletonSubject: SkeletonsRoot is null ? null : SkeletonSubject(SkeletonsRoot, _courseCode),
            withCurriculumPages: landsUnderTheTypedCode
                                 && configuration["include_curriculum_pages"]?.Type == JTokenType.Boolean
                                 && configuration["include_curriculum_pages"]!.Value<bool>());

        _respondedVersion = -1;
        _responsesSent = 0;
        IsCreating = true;
        Runner.Milestones = TaskMilestones.CourseCreation;
        Runner.Run("setup.ps1", new[] { "--", "--staging-folder", ReferenceStaging.StagingName(claimedName) }, workspacePath);
        await PumpAnswers();
        await Runner.WaitUntilFinished();
        bool stopped = Runner.WasStoppedByUser || Runner.WasCancelled;
        if (Runner.LastRunSucceeded && !stopped)
        {
            try
            {
                Land(staged, _courseCode, coursesDirectory, "newCourse", Undo, UndoDoorOfATest);
                LandedCourseCode = _courseCode;
                ActivityTrail.Note(ActivityTrail.Event.CourseCreated, line);
            }
            catch (Exception error)
            {
                // Refused or not made: the staged folder is still ours, and the
                // caller's finally takes it away.
                PreparationProblem = ProblemAfterLanding(error, _courseCode, coursesDirectory);
            }
        }
        IsCreating = false;
    }

    public async Task InstallExampleCourse(string workspacePath)
    {
        PreparationProblem = null;
        InstalledExampleCode = null;
        // Before anything runs (#473), as CreateCourse does.
        if (ToolchainReadiness.Refusal(workspacePath) is { } notReady)
        {
            PreparationProblem = notReady;
            return;
        }
        // The example is copied into an EMPTY staged folder claimed for it
        // (#899 Win-12, the mac's claimForTheExample), under a name no course
        // code can have (an underscore, which the code rule refuses), so it
        // never meets the claim of a course being made with the wizard. The
        // code is not known until the run says it. Another window installing
        // the example meanwhile is no refusal: the next free name is taken,
        // as New Course's claim does.
        string coursesDirectory = Workspace.CoursesDirectory(workspacePath);
        var (claim, claimedName) = ReferenceStaging.ClaimTheNextFreeName(coursesDirectory, ExampleClaimName());
        if (claim.Outcome != ReferenceStaging.Outcome.Claimed)
        {
            PreparationProblem = claim.Reason;
            return;
        }
        try
        {
            await InstallTheClaimedExample(workspacePath, coursesDirectory, claimedName);
        }
        finally
        {
            // As CreateCourse: the staged folder is taken away whenever the
            // course did not land, and the claim is given back last.
            ReferenceStaging.Remove(Path.Combine(coursesDirectory, ReferenceStaging.StagingName(claimedName)));
            ReferenceStaging.GiveBack(coursesDirectory, claimedName);
        }
    }

    /// <summary>How the example course's claim begins (the mac's <c>exampleClaimPrefix</c>).</summary>
    internal const string ExampleClaimPrefix = "example_";

    /// <summary>The example course's claim: <c>example_</c> and eight lowercase hex digits, never a course code.</summary>
    internal static string ExampleClaimName() =>
        ExampleClaimPrefix + Guid.NewGuid().ToString("N").Substring(0, 8).ToLowerInvariant();

    private async Task InstallTheClaimedExample(string workspacePath, string coursesDirectory, string claimedName)
    {
        string stagingName = ReferenceStaging.StagingName(claimedName);
        IsCreating = true;
        Runner.Milestones = TaskMilestones.ExampleCourse;
        Runner.Run("setup.ps1", new[] { "--", "--install-example", "--staging-folder", stagingName }, workspacePath);
        await Runner.WaitUntilFinished();
        bool stopped = Runner.WasStoppedByUser || Runner.WasCancelled;
        // The code is read from the run's own output, never guessed: the
        // example installs under another code when EXC2O is taken.
        string? namedCode = OutputParsers.ExampleCourseCode(Runner.Transcript.DisplayText);
        if (Runner.LastRunSucceeded && !stopped && namedCode is { Length: > 0 } installed)
        {
            try
            {
                Land(Path.Combine(coursesDirectory, stagingName), installed, coursesDirectory,
                    "installExampleCourse", Undo, UndoDoorOfATest);
                InstalledExampleCode = installed;
                // Written only once the course has landed.
                ActivityTrail.Note(ActivityTrail.Event.CourseCreated, StartingContentLine(
                    installed, takesExampleContent: true, usesSkeleton: false, skeletonSubject: null));
            }
            catch (Exception error)
            {
                // Refused or not made: the staged folder is still ours, and the
                // caller's finally takes it away.
                string place = Path.Combine(coursesDirectory, installed);
                PreparationProblem = Directory.Exists(place) || File.Exists(place)
                    ? CourseCodeValidator.AlreadyExists(installed)
                    : error.Message;
            }
        }
        IsCreating = false;
    }

    /// <summary>
    /// The <c>course created</c> line: the code and which of the three starting
    /// points the course began from — never the name the teacher typed. The
    /// mac's <c>NewCourseCreator.startingContentLine</c>, word for word (trail
    /// text, not a contract sentence).
    /// </summary>
    public static string StartingContentLine(string courseCode, bool takesExampleContent, bool usesSkeleton,
        string? skeletonSubject, bool withCurriculumPages = false)
    {
        if (takesExampleContent) return $"created {courseCode} from the ready-made pages written for it";
        if (usesSkeleton)
        {
            string line = string.IsNullOrEmpty(skeletonSubject)
                ? $"created {courseCode} from the general course skeleton"
                : $"created {courseCode} from the {skeletonSubject.ToLowerInvariant()} skeleton";
            if (withCurriculumPages) line += $" with the {courseCode} curriculum pages";
            return line;
        }
        return $"created {courseCode} with empty folders";
    }

    /// <summary>The <c>course created</c> line for a club (mac <c>NewCourseCreator</c>, #267).</summary>
    public static string ClubLine(string courseCode, ClassPageNaming naming, string classFolder) =>
        $"created {courseCode} as a club, with pages named “{naming.Title(1, 1)}” in “{classFolder}”";

    /// <summary>The family label a skeleton course is named by, or null for the general family.</summary>
    public static string? SkeletonSubject(string skeletonsRoot, string code)
    {
        var family = Catalogs.SkeletonCatalog.GetFamily(skeletonsRoot, code);
        if (family is null || family.Name == Catalogs.SkeletonCatalog.GeneralFamilyName) return null;
        return family.Label;
    }

    /// <summary>
    /// Each time NEW output has arrived and gone quiet (#1022: woken by the
    /// output, never by a look every so often): if its last non-empty line is
    /// prompt-shaped, answer — the course code where asked, a bare Return
    /// everywhere else. The new-output guard is the whole anti-double-answer
    /// mechanism; 300 responses is the runaway valve.
    /// </summary>
    /// <summary>
    /// Wait for output to go quiet before answering, so we only ever act on a
    /// COMPLETE prompt. Without this, a multi-line render whose intermediate
    /// lines happen to end in ':' — the colour-scheme picker prints
    /// "Light Mode:" and "Dark Mode:" before its "Use ← / →" footer — would be
    /// answered mid-render, firing an extra Return into the raw key reader and
    /// desyncing the whole sequence into a deadlock.
    /// </summary>
    private const int SettleMilliseconds = 600;

    internal async Task PumpAnswers()
    {
        while (Runner.IsRunning)
        {
            // Watched from before the reading, so output that lands between the two is not missed.
            using var news = new OutputOrEnd(Runner);
            if (_responsesSent > 300) { Runner.Terminate(); break; }
            if (!Runner.IsRunning) break;
            long version = Runner.Transcript.Version;
            if (version == _respondedVersion) { await news.Comes; continue; }
            // Output is still streaming — let the current prompt finish
            // printing. The quiet itself is what is waited for here.
            double quiet = Math.Max(0, (DateTime.UtcNow - Runner.LastOutputAt).TotalMilliseconds);
            if (quiet < SettleMilliseconds)
            {
                await Task.WhenAny(news.Comes, Task.Delay(TimeSpan.FromMilliseconds(SettleMilliseconds - quiet)));   // timed: the measured quiet that makes a line a prompt; new output ends it
                continue;
            }
            // This version is now settled; mark it handled either way so a
            // non-prompt (a status line between prompts) doesn't busy-loop.
            _respondedVersion = version;
            string lastLine = CurrentPromptLine();
            if (!LooksLikePrompt(lastLine)) continue;
            _responsesSent++;
            Runner.SendLine(lastLine.Contains("Enter the course code") ? _courseCode : "");
        }
    }

    /// <summary>How many prompts of this run were answered.</summary>
    internal int ResponsesSent => _responsesSent;

    /// <summary>The run's next output, or its end, from the moment this is made.</summary>
    private sealed class OutputOrEnd : IDisposable
    {
        private readonly ScriptRunner _runner;
        private readonly TaskCompletionSource _comes = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public OutputOrEnd(ScriptRunner runner)
        {
            _runner = runner;
            runner.PropertyChanged += Changed;
        }

        public Task Comes => _comes.Task;

        public void Dispose() => _runner.PropertyChanged -= Changed;

        private void Changed(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
        {
            if (args.PropertyName is nameof(ScriptRunner.Transcript) or nameof(ScriptRunner.IsRunning)) _comes.TrySetResult();
        }
    }

    private string CurrentPromptLine()
    {
        string current = Runner.Transcript.CurrentLine.Trim();
        if (current.Length > 0) return current;
        for (int i = Runner.Transcript.Lines.Count - 1; i >= 0; i--)
        {
            string line = Runner.Transcript.Lines[i].Trim();
            if (line.Length > 0) return line;
        }
        return "";
    }

    /// <summary>
    /// Looser than the question heuristic on purpose — matched to the prompt
    /// shapes setup_course.py really prints, including the arrow-key colour
    /// picker (where Return accepts the current scheme).
    ///
    /// The picker footer is matched by CONTAINS, not StartsWith. Since #661
    /// ScriptRunner restores the line break ConPTY draws as a jump to the
    /// footer's row, so the footer is a line of its own and StartsWith would
    /// match too. Contains is kept as belt-and-braces for the pre-#661 glued
    /// shape ("… textHighlight Use ← / → … Enter to select …"), which would
    /// otherwise leave the run waiting for input that never comes.
    /// </summary>
    internal static bool LooksLikePrompt(string line) =>
        line.EndsWith(':') || line.EndsWith(": ", StringComparison.Ordinal)
        || line == ">"
        || line.Contains("Enter to select", StringComparison.Ordinal)
        || line.EndsWith('?');
}
