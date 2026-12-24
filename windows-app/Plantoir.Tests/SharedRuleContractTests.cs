using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Tests;

/// <summary>
/// The last of the case lists the 2026-09-06 contract audit found this suite was not
/// running — renaming a course, the problem report's question about the
/// assistant, the working folder's path bar, what a page is CALLED, where a
/// built site is kept, what a payload may contain, and which folders make up
/// the recipe.
///
/// <para>They have little in common except that each is a rule with inputs and
/// an expected output, which is the test `contracts/README.md` gives for
/// whether a rule is the product's or the platform's. None was unreachable;
/// each was simply a test nobody had written.</para>
/// </summary>
[Collection(ProcessEnvironment.Name)]
public sealed class SharedRuleContractTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(),
        "plantoir-shared-rules-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_folder, recursive: true); } catch { }
    }

    private static string RepoRoot
    {
        get
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            for (int i = 0; i < 8 && dir is not null; i++, dir = dir.Parent)
            {
                if (File.Exists(Path.Combine(dir.FullName, "Dockerfile")))
                    return dir.FullName;
            }
            throw new DirectoryNotFoundException("Could not find repository root containing Dockerfile.");
        }
    }

    // ---- Renaming a course ------------------------------------------------

    /// <summary>
    /// What renaming a course does, and — the half that matters — what it
    /// deliberately does NOT do.
    ///
    /// <para>Four of the six effects are observable from a real rename here.
    /// The fifth and sixth are about the scheduled publish, which lives in
    /// Windows Task Scheduler: creating one in a test would put a real job on
    /// the machine, so what is asserted is that a rename REPORTS a cancelled
    /// schedule in words a teacher would recognise. Silently losing a
    /// scheduled publish is the failure the alert exists to spend itself
    /// on.</para>
    /// </summary>
    [Fact]
    public void RenamingACourseHasEveryEffectTheContractNamesAndNoOthers()
    {
        var doc = ContractLoader.LoadJson("course-management.json");
        var expected = new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (var entry in doc["courseCode"]!["renameEffects"]!.AsArray())
            expected[entry!["effect"]!.ToString()] = entry["expect"]!.GetValue<bool>();
        Assert.NotEmpty(expected);

        var unanswered = new HashSet<string>(expected.Keys, StringComparer.Ordinal);
        bool Expect(string effect)
        {
            Assert.True(unanswered.Remove(effect),
                $"No effect in the contract is called \"{effect}\" any more.");
            return expected[effect];
        }

        string courses = Path.Combine(_folder, "courses");
        string before = Path.Combine(courses, "ZZT4Q");
        Directory.CreateDirectory(Path.Combine(before, "section1"));
        Directory.CreateDirectory(Path.Combine(before, ".netlify_sites"));
        Directory.CreateDirectory(Path.Combine(courses, "_backups", "ZZT4Q"));
        File.WriteAllText(Path.Combine(courses, "_backups", "ZZT4Q", "backup.zip"), "zip");
        File.WriteAllText(Path.Combine(before, ".netlify_sites", "section1.json"), """{"site":"ics3u-s1"}""");
        File.WriteAllText(Path.Combine(before, "course_config.json"),
            """
            {
              "course_code": "ZZT4Q",
              "course_name": "Introduction to Computer Science",
              "deploy_target": "netlify",
              "num_sections": 1,
              "section_numbers": [1]
            }
            """);
        File.WriteAllText(Path.Combine(_folder, "preview.ps1"), "# marker");
        File.WriteAllText(Path.Combine(_folder, "deploy.ps1"), "# marker");

        var workspace = new AssistWorkspace(_folder, new FakeLauncher());
        var course = workspace.Course("ZZT4Q");
        Assert.NotNull(course);

        var outcome = CourseRenamer.Rename(course!, "ZZT4R", courses, new[] { "ZZT4Q" });
        Assert.Equal("ZZT4R", outcome.NewCode);

        string after = Path.Combine(courses, "ZZT4R");

        // The code IS the folder name, so renaming is a move.
        Assert.Equal(Expect("courseFolderMoves"), Directory.Exists(after) && !Directory.Exists(before));

        // The app reads the code from the FOLDER while the site builder reads
        // it from course_config.json. A pair that disagree produce a sidebar
        // saying one thing and a published page saying another, with no error.
        string written = File.ReadAllText(Path.Combine(after, "course_config.json"));
        Assert.Equal(Expect("courseCodeInSettingsRewritten"), written.Contains("\"ZZT4R\"", StringComparison.Ordinal));

        // The teacher's own wording is left alone.
        Assert.Equal(
            Expect("courseNameRewritten"),
            !written.Contains("Introduction to Computer Science", StringComparison.Ordinal));

        // Backups stay where they were made, under the name they were made
        // with: that is what they are — the course as it stood when it was
        // called that.
        Assert.Equal(
            Expect("backupsAndArchivesMove"),
            Directory.Exists(Path.Combine(courses, "_backups", "ZZT4R")));

        // Not moved is not the same as not there: a renamer that DELETED the
        // backups would satisfy the line above.
        Assert.True(File.Exists(Path.Combine(courses, "_backups", "ZZT4Q", "backup.zip")),
            "The backup was made when the course was called ZZT4Q and belongs under that name. " +
            "Renaming must leave it exactly where it is — restoring one still works, because the " +
            "restorer names the restored folder after the ITEM rather than after whatever the zip " +
            "holds inside.");

        // Where a section publishes to is recorded INSIDE the course folder, so
        // it travels and the students' address does not change.
        Assert.Equal(
            Expect("publishingIdentityTravelsWithTheFolder"),
            File.Exists(Path.Combine(after, ".netlify_sites", "section1.json")));

        // The one thing renaming has to break, and has to SAY it broke: a
        // scheduled publish is an alarm held outside the working folder,
        // addressed by the old code, which after a rename would fire at a
        // course that is no longer there.
        var notice = CourseRenamer.NoticeAfterRenaming(
            new CourseRenamer.Outcome("ZZT4R", new[] { 1 }, Array.Empty<int>()));
        Assert.NotNull(notice);
        Assert.Contains("Section 1", notice!.Message, StringComparison.Ordinal);
        Assert.Contains("Renaming turned that off", notice.Message, StringComparison.Ordinal);
        Assert.True(Expect("scheduledPublishingCancelled"));

        // And a rename with nothing scheduled says nothing at all — an alert
        // that fires every time is one nobody reads.
        Assert.Null(CourseRenamer.NoticeAfterRenaming(
            new CourseRenamer.Outcome("ZZT4R", Array.Empty<int>(), Array.Empty<int>())));

        Assert.True(unanswered.Count == 0,
            "contracts/course-management.json names effects of renaming a course that no test " +
            "here answers: " + string.Join("; ", unanswered.OrderBy(e => e, StringComparer.Ordinal)));
    }

    // ---- The problem report's question about the assistant -----------------

    /// <summary>
    /// Whether the teacher is ASKED about their own sentences, and what the
    /// report says about them either way.
    ///
    /// <para>A teacher who has never typed to the local assistant must not be
    /// shown a question implying they might have: the box governs their
    /// sentences, and with none recorded, ticking it would change nothing. An
    /// unanswerable choice reads as the app knowing something about them they
    /// do not recognise.</para>
    /// </summary>
    [Fact]
    public void TheReportAsksAboutTypedSentencesOnlyWhenThereAreSome()
    {
        var doc = ContractLoader.LoadJson("shared-rules.json");
        foreach (var entry in doc["problemReportDialog"]!["askAboutPromptsWhen"]!.AsArray())
        {
            bool hasPrompts = entry!["trailHasPromptLines"]!.GetValue<bool>();
            bool shouldAsk = entry["expect"]!.ToString() == "ask";

            // With nothing recorded the answer is the same whichever way the
            // box is ticked, which is what makes the question unanswerable and
            // is why it must not be asked.
            var ticked = ProblemReportBuilder.PromptState(hasPrompts, including: true);
            var unticked = ProblemReportBuilder.PromptState(hasPrompts, including: false);

            Assert.Equal(shouldAsk, ticked != unticked);
            if (!shouldAsk)
                Assert.Equal(ProblemReportBuilder.AssistantPrompts.None, ticked);
        }

        // The dialog itself lives in the interface project, which this suite
        // cannot reference, so the wiring is read from its source — the same
        // shape the wizard's answers are checked with. What is checked is that
        // the box's presence is decided by whether anything was recorded, not
        // shown unconditionally.
        string dialog = File.ReadAllText(Path.Combine(
            RepoRoot, "windows-app", "Plantoir", "MainWindow.xaml.cs"));
        Assert.Contains("if (store.HasAssistantPrompts)", dialog, StringComparison.Ordinal);
    }

    /// <summary>
    /// What the report's own note says about the assistant, in each of the
    /// three states. Promising that something was left out, to somebody who
    /// never used it, invites them to wonder what else the app thinks they did.
    /// </summary>
    [Fact]
    public void TheReportsNoteSaysTheRightThingInEachPromptState()
    {
        var doc = ContractLoader.LoadJson("shared-rules.json");
        var unanswered = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in doc["problemReportDialog"]!["promptStates"]!.AsArray())
            unanswered.Add(entry!["state"]!.ToString());
        Assert.Equal(3, unanswered.Count);

        var now = new DateTime(2026, 9, 6, 10, 0, 0, DateTimeKind.Local);
        const string Mentions = "local AI assistant";

        string none = ProblemReportBuilder.About(3, ProblemReportBuilder.AssistantPrompts.None, now);
        Assert.DoesNotContain(Mentions, none, StringComparison.Ordinal);
        Assert.True(unanswered.Remove("none"));

        string excluded = ProblemReportBuilder.About(3, ProblemReportBuilder.AssistantPrompts.Excluded, now);
        Assert.Contains(Mentions, excluded, StringComparison.Ordinal);
        Assert.True(SaidUnder(excluded, "NOT IN THIS REPORT", Mentions),
            "A teacher who left the box unticked is promised their sentences were left out. " +
            "That promise is the point of the note, and it has to appear under the heading " +
            "that makes it a promise.");
        Assert.True(unanswered.Remove("excluded"));

        string included = ProblemReportBuilder.About(3, ProblemReportBuilder.AssistantPrompts.Included, now);
        Assert.True(SaidUnder(included, "IN THIS REPORT", Mentions),
            "A teacher who ticked the box should see their sentences listed as included, and " +
            "the note should record that it was their choice.");
        Assert.Contains("because you asked for it", included, StringComparison.Ordinal);
        Assert.True(unanswered.Remove("included"));

        Assert.True(unanswered.Count == 0,
            "contracts/shared-rules.json names prompt states the report does not answer: " +
            string.Join("; ", unanswered));
    }

    /// <summary>Whether <paramref name="phrase"/> appears under that heading, before the next one.</summary>
    private static bool SaidUnder(string note, string heading, string phrase)
    {
        int start = note.IndexOf(heading, StringComparison.Ordinal);
        if (start < 0) return false;
        start += heading.Length;

        int end = note.Length;
        foreach (string other in new[] { "IN THIS REPORT", "NOT IN THIS REPORT", "Where something was taken out" })
        {
            int at = note.IndexOf(other, start, StringComparison.Ordinal);
            if (at >= 0 && at < end) end = at;
        }
        return note[start..end].Contains(phrase, StringComparison.Ordinal);
    }

    // ---- The working folder's path bar -------------------------------------

    /// <summary>
    /// Every ancestor from the drive down to and including the folder itself.
    /// The root is included: a teacher scanning for where their folder lives
    /// reads the whole line.
    ///
    /// <para>The contract's own cases are mac paths, so this side had a
    /// hand-typed copy. `windowsCases` was proposed 2026-09-06 so the list is
    /// data on both platforms — the rule is shared even though the spelling of
    /// a root is not.</para>
    /// </summary>
    [Fact]
    public void ThePathBarShowsEveryAncestorTheContractNames()
    {
        var doc = ContractLoader.LoadJson("shared-rules.json");
        var cases = doc["workingFolderPathBar"]!["ancestorPaths"]!["windowsCases"]!.AsArray();
        Assert.NotEmpty(cases);

        foreach (var entry in cases)
        {
            string path = entry!["path"]!.ToString();
            var expected = new List<string>();
            foreach (var crumb in entry["expect"]!.AsArray()) expected.Add(crumb!.ToString());

            Assert.Equal(expected, FolderCrumb.AncestorPaths(path).ToList());
        }
    }

    // ---- What a page is called ---------------------------------------------

    /// <summary>
    /// The three-step rule for a page's displayed name, each step exercised on
    /// its own so that a change to one is not hidden by another answering the
    /// same case.
    ///
    /// <para>Copied from Quartz's own <c>fileTrie.ts</c> rather than invented,
    /// so that what the assistant says and what the site's sidebar shows cannot
    /// drift. A teacher told that "index" still links to a page has been told
    /// nothing — every folder in a course has an <c>index.md</c>.</para>
    /// </summary>
    [Fact]
    public void APagesNameFollowsEachStepOfTheRuleInOrder()
    {
        var doc = ContractLoader.LoadJson("shared-rules.json");
        var rule = doc["pageNaming"]!["theRule"]!.AsArray();
        Assert.Equal(3, rule.Count);

        // Step one: the frontmatter title, unless it is literally "index".
        Assert.Equal("the frontmatter title, unless it is literally 'index'", rule[0]!.ToString());
        Assert.Equal("Day One",
            PagePaths.DisplayTitle("Unit 1/Lesson.md", "---\ntitle: Day One\n---\nBody"));

        // Step two: for a file called index.md, the name of its FOLDER — and
        // that is also what happens when the title IS "index", which is the
        // case step one exists to hand on rather than answer.
        Assert.Equal("for a file called index.md, the name of its FOLDER", rule[1]!.ToString());
        Assert.Equal("Unit 1", PagePaths.DisplayTitle("Unit 1/index.md", "Body without frontmatter"));
        Assert.Equal("Unit 1", PagePaths.DisplayTitle("Unit 1/index.md", "---\ntitle: index\n---\nBody"));

        // Step three: otherwise the file name without .md.
        Assert.Equal("otherwise the file name without .md", rule[2]!.ToString());
        Assert.Equal("Lesson", PagePaths.DisplayTitle("Unit 1/Lesson.md", "Body without frontmatter"));

        // And the name the rule exists to make impossible.
        Assert.Equal(doc["pageNaming"]!["neverShown"]!.ToString(), "index");
        foreach (string file in new[] { "Unit 1/index.md", "Curriculum/index.md" })
            Assert.NotEqual("index", PagePaths.DisplayTitle(file, "---\ntitle: index\n---\nBody"));
    }

    // ---- Where a built site is kept ----------------------------------------

    /// <summary>
    /// The builds root, which the contract records for this platform and which
    /// — its own note says — was asserted by nobody on either side.
    /// </summary>
    [Fact]
    public void TheBuiltSitesAreKeptWhereTheContractSays()
    {
        var doc = ContractLoader.LoadJson("shared-rules.json");
        string shape = doc["buildOutputLocation"]!["windowsLocation"]!["buildsRoot"]!.ToString();

        // %LOCALAPPDATA%\Plantoir\builds\{folder id}
        Assert.Equal(@"%LOCALAPPDATA%\Plantoir\builds\{folder id}", shape);

        string previous = Environment.GetEnvironmentVariable("PLANTOIR_BUILD_ROOT") ?? "";
        try
        {
            Environment.SetEnvironmentVariable("PLANTOIR_BUILD_ROOT", null);

            string working = Path.Combine(_folder, "Courses");
            Directory.CreateDirectory(working);
            string root = BuildOutputLocation.BuildsRootFor(working);

            // Under the suite AppDataRoot is redirected (#285), so the builds
            // hang off ITS root; that root is %LOCALAPPDATA%\Plantoir in a real run
            // (AppDataRoot.Current's own default, pinned by AppDataRedirectTests).
            string expectedPrefix = Plantoir.Core.Models.AppDataRoot.Combine("builds");
            Assert.StartsWith(expectedPrefix, root, StringComparison.OrdinalIgnoreCase);

            // …\builds\{folder id} — one segment, and the same one for the same
            // folder, since a course's .merged_output has to resolve to it.
            string identifier = root[(expectedPrefix.Length + 1)..];
            Assert.DoesNotContain(Path.DirectorySeparatorChar.ToString(), identifier);
            Assert.NotEmpty(identifier);
            Assert.Equal(root, BuildOutputLocation.BuildsRootFor(working));

            // The environment variable is honoured, which is what the launchers
            // set and what the contract's `how` describes.
            Environment.SetEnvironmentVariable("PLANTOIR_BUILD_ROOT", @"D:\elsewhere");
            Assert.Equal(@"D:\elsewhere", BuildOutputLocation.BuildsRootFor(working));
        }
        finally
        {
            Environment.SetEnvironmentVariable("PLANTOIR_BUILD_ROOT",
                previous.Length == 0 ? null : previous);
        }
    }

    // ---- What a ready-made course may contain ------------------------------

    /// <summary>
    /// The payload rules, and in particular the one the contract calls "the
    /// direction that fails silently": anything sitting in a payload's trees
    /// that the manifest does not name is never installed. The work is in the
    /// repository, looks finished, and reaches no teacher.
    /// </summary>
    [Fact]
    public void EveryPayloadRuleIsAnsweredAndNothingUnnamedShipsInAPayload()
    {
        var doc = ContractLoader.LoadJson("example-content.json");
        var unanswered = new HashSet<string>(StringComparer.Ordinal);
        foreach (var rule in doc["rules"]!.AsArray()) unanswered.Add(rule!["rule"]!.ToString());
        Assert.NotEmpty(unanswered);

        void Answer(string rule) =>
            Assert.True(unanswered.Remove(rule), $"No payload rule reads \"{rule}\" any more.");

        var exceptions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rule in doc["rules"]!.AsArray())
            if (rule!["exceptions"] is JsonArray allowed)
                foreach (var name in allowed) exceptions.Add(name!.ToString());
        Assert.Contains("index.md", exceptions);

        string payloads = Path.Combine(RepoRoot, "support", "example_content");
        var offenders = new List<string>();
        var withoutAManifest = new List<string>();
        int checkedPayloads = 0;

        // Mirrors setup_course.py's `top_level_allowed`, which is the function
        // that actually decides. Matching the manifest as TEXT — the first
        // version of this test — is not the same rule and passes on a
        // coincidental hit: "Curriculum" appears in `hidden` and
        // `curriculum_folder` as well as in `shared_folders`, so dropping it
        // from the list the installer reads would have gone unnoticed, which is
        // precisely the silent direction this rule exists to catch.
        static bool Installs(JsonNode manifest, string tree, string name, bool isFolder,
                             HashSet<string> exceptions)
        {
            if (exceptions.Contains(name)) return true;

            string folderKey = tree == "shared" ? "shared_folders" : "per_section_folders";
            string fileKey = tree == "shared" ? "shared_files" : "per_section_files";

            var allowed = manifest[isFolder ? folderKey : fileKey] as JsonArray;
            if (allowed is null) return false;

            foreach (var listed in allowed)
                if (string.Equals(listed!.ToString(), name, StringComparison.Ordinal)) return true;
            return false;
        }

        foreach (string payload in Directory.EnumerateDirectories(payloads))
        {
            string code = Path.GetFileName(payload);
            if (code.StartsWith('.')) continue;

            string manifestPath = Path.Combine(payload, "manifest.json");
            if (!File.Exists(manifestPath))
            {
                // Not skipped quietly: the wizard discovers a payload BY its
                // manifest, so a folder here without one is a course that looks
                // ready and reaches nobody.
                withoutAManifest.Add(code);
                continue;
            }
            checkedPayloads++;

            var manifest = JsonNode.Parse(File.ReadAllText(manifestPath))!;
            foreach (string tree in new[] { "shared", "per_section" })
            {
                string treePath = Path.Combine(payload, tree);
                if (!Directory.Exists(treePath)) continue;

                foreach (string entry in Directory.EnumerateFileSystemEntries(treePath))
                {
                    string name = Path.GetFileName(entry);
                    bool isFolder = Directory.Exists(entry);
                    if (!Installs(manifest, tree, name, isFolder, exceptions))
                        offenders.Add($"{code}/{tree}/{name}");
                }
            }
        }

        Assert.True(withoutAManifest.Count == 0,
            "These sit in support/example_content and carry no manifest.json, so the wizard finds " +
            "no payload for them: " + string.Join(", ", withoutAManifest));

        int payloadFolders = Directory.EnumerateDirectories(payloads)
            .Count(d => !Path.GetFileName(d).StartsWith('.'));
        Assert.Equal(payloadFolders, checkedPayloads);
        Assert.True(checkedPayloads >= 30,
            $"Only {checkedPayloads} payloads were checked; the repository ships far more, so the " +
            "walk is looking in the wrong place and this test is proving nothing.");

        Assert.True(offenders.Count == 0,
            "These sit in a payload's trees and the manifest's own allow-list for that tree does " +
            "not name them, so setup_course.py filters them out and no teacher ever sees them: " +
            string.Join(", ", offenders) + ". Naming a folder under `hidden` or `graded_folders` " +
            "is not enough — the installer reads shared_folders/shared_files for shared/ and " +
            "per_section_folders/per_section_files for per_section/, and matches the name exactly, " +
            "extension included.");
        Answer("Anything IN the payload trees must be named in the manifest");

        // The curriculum folder installs only when the teacher asked for it —
        // which is the wizard answer key `include_curriculum_pages`, and the
        // reason the wizard writes `hasContent && teacherSaidYes` rather than a
        // stale true. Answered by the format contract's own wizard test; named
        // here so the rule is not silently unowned.
        var wizardKeys = ContractLoader.LoadJson("file-formats.json")
            ["courseConfigKeys"]!["wizardAnswerKeys"]!["keys"]!.AsArray()
            .Select(k => k!["key"]!.ToString()).ToList();
        Assert.Contains("include_curriculum_pages", wizardKeys);
        Answer("The curriculum folder installs only when the teacher asked for curriculum");

        // The remaining three are about how the INSTALLER is written rather
        // than about what a payload contains, so nothing in this suite can
        // execute them — and, checked 2026-09-06, nothing anywhere does.
        // `setup_course.py` has no test file; `lint_payload.py` and
        // `lint_skeletons.py` are run BY HAND through the example-content
        // skill, and verify.sh runs neither. Named rather than dropped, so a
        // fourth joining them is a decision somebody takes rather than a line
        // nobody notices — and so that "held elsewhere" is not mistaken for
        // "held".
        foreach (string elsewhere in new[]
        {
            "The manifest is the WHOLE structure",
            "The manifest's lists are an ALLOW-LIST over the payload trees, not a packing list",
            "ADA1O is the reference payload",
        })
        {
            Assert.True(unanswered.Remove(elsewhere),
                $"\"{elsewhere}\" is recorded here as a payload rule this suite cannot execute, " +
                "and the contract no longer states it in those words.");
        }

        Assert.True(unanswered.Count == 0,
            "contracts/example-content.json states payload rules that no test here answers and " +
            "that are not on the list of rules answered elsewhere: " +
            string.Join("; ", unanswered.OrderBy(r => r, StringComparer.Ordinal)));
    }

    /// <summary>
    /// A payload page carries a SENTINEL where its date goes, never a literal
    /// date.
    ///
    /// <para>The failure is not merely wrong, it is invisible: the course
    /// installs, the pages open, and every class claims a date from whenever
    /// the payload happened to be authored. A teacher creating a course in
    /// March gets a September they never taught, and nothing anywhere says
    /// so.</para>
    ///
    /// <para>The mac pins its bundled payload against this; nothing on this
    /// side did, and both apps install from the same folders.</para>
    /// </summary>
    [Fact]
    public void NoPayloadPageCarriesALiteralDateWhereASentinelBelongs()
    {
        var doc = ContractLoader.LoadJson("example-content.json");
        var tokens = new List<string>();
        foreach (var entry in doc["sentinels"]!["tokens"]!.AsArray())
            tokens.Add(entry!["token"]!.ToString());
        Assert.NotEmpty(tokens);

        // "__CREATED_CLASS_K__" is a shape, not a literal: K is the class's
        // index. Compare on the stem so a payload's real "__CREATED_CLASS_7__"
        // is recognised.
        var stems = tokens.Select(t => t.TrimEnd('_').TrimEnd("K".ToCharArray()).TrimEnd('_')).ToList();

        string payloads = Path.Combine(RepoRoot, "support", "example_content");
        var literal = new System.Text.RegularExpressions.Regex(
            @"^created:\s*[""']?\d{4}-\d{2}-\d{2}", System.Text.RegularExpressions.RegexOptions.Multiline);

        var offenders = new List<string>();
        int pagesChecked = 0;

        foreach (string page in Directory.EnumerateFiles(payloads, "*.md", SearchOption.AllDirectories))
        {
            string text = File.ReadAllText(page);
            if (!text.Contains("created:", StringComparison.Ordinal)) continue;
            pagesChecked++;

            if (literal.IsMatch(text))
                offenders.Add(Path.GetRelativePath(payloads, page));
        }

        Assert.True(pagesChecked > 100,
            $"Only {pagesChecked} payload pages carry a created: key; the walk is looking in the " +
            "wrong place and this test is proving nothing.");

        Assert.True(offenders.Count == 0,
            "These payload pages carry a literal date where a sentinel belongs, so a course made " +
            "from them arrives full of dates from whenever the payload was written: " +
            string.Join(", ", offenders.Take(10)) +
            (offenders.Count > 10 ? $" …and {offenders.Count - 10} more" : "") +
            ". The tokens are " + string.Join(" and ", stems) + "…");
    }

    // ---- Which folders make up the recipe -----------------------------------

    /// <summary>
    /// The recipe's folders, as data, because there were four hand-maintained
    /// copies of this list and they drifted the moment a fifth folder was
    /// added.
    ///
    /// <para><c>scripts/test_recipe_folders.py</c> pins the other carriers, and
    /// it runs from <c>verify.sh</c> — which does not run on Windows at all. So
    /// this app's own copy was pinned by nothing here.</para>
    /// </summary>
    [Fact]
    public void TheRecipeFoldersAreTheOnesTheContractLists()
    {
        var doc = ContractLoader.LoadJson("toolchain.json");
        var expected = new List<string>();
        foreach (var folder in doc["recipeFolders"]!["folders"]!.AsArray())
            expected.Add(folder!.ToString());
        Assert.NotEmpty(expected);

        Assert.Equal(expected, ToolchainMirror.RecipeFolders.ToList());

        // The app's own project file ships them, and a folder bundled by
        // nobody arrives in a working folder as an empty one.
        string project = File.ReadAllText(Path.Combine(
            RepoRoot, "windows-app", "Plantoir", "Plantoir.csproj"));
        foreach (string folder in expected)
        {
            Assert.True(project.Contains($"..\\..\\{folder}\\", StringComparison.OrdinalIgnoreCase)
                     || project.Contains($"../../{folder}/", StringComparison.Ordinal),
                $"Plantoir.csproj does not bundle \"{folder}\", so it reaches no teacher's " +
                "working folder however faithfully it is mirrored.");
        }
    }

    // ---- What a scheduled deploy tells the teacher first ---------------------

    /// <summary>
    /// Not a refusal — a teacher may be deploying deliberately without them —
    /// but the plan NAMES the class pages students cannot see yet.
    ///
    /// <para>A deploy that runs perfectly at half six and puts up a site
    /// missing tomorrow's class is the failure worth catching while somebody is
    /// awake. The rule was in the contract and read by nobody on this side;
    /// `documentation/12-windows-app.md` records separately that the interface does not
    /// yet CALL this — which this suite cannot see, since it cannot reference
    /// the interface project.</para>
    /// </summary>
    [Fact]
    public void AScheduledDeploySaysNothingAboutUnpublishedClassesOnlyTheOnesNamed()
    {
        // #400 (mac #396), Russell 2026-09-30: the section-wide list of
        // unpublished classes is REMOVED from scheduling. Only a class a caller
        // NAMES is checked, each as published or not.
        var doc = ContractLoader.LoadJson("shared-rules.json");
        var alsoSaid = doc["scheduledDeployRefusals"]!["alsoSaid"]!;
        Assert.Equal(
            "nothing about the section's unpublished classes - only classes a caller NAMES (plan_scheduled_deploy's classes argument) are checked, each as published or not",
            alsoSaid["rule"]!.ToString());

        var named = new ScheduledDeploy
        {
            CourseCode = "ICS3U",
            SectionNumber = 1,
            When = new DateTime(2026, 9, 8, 6, 30, 0),
            Destination = "Netlify",
            ClassesNamed = [("Unit 2, Day 3", false), ("Unit 2, Day 4", true)],
        };
        string described = named.Describe();
        Assert.Contains("  Unit 2, Day 3 — NOT published, so the deploy would ship without it.", described, StringComparison.Ordinal);
        Assert.Contains("  Unit 2, Day 4 — published, so the deploy would carry it.", described, StringComparison.Ordinal);
        Assert.DoesNotContain("Publish first", described, StringComparison.Ordinal);
        Assert.DoesNotContain("Deploying now", described, StringComparison.Ordinal);

        var none = new ScheduledDeploy
        {
            CourseCode = "ICS3U",
            SectionNumber = 1,
            When = new DateTime(2026, 9, 8, 6, 30, 0),
            Destination = "Netlify",
        };
        Assert.DoesNotContain("published", none.Describe(), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// <c>scheduledDeployRefusals.planOpening.cases</c> (#400) and
    /// <c>planOpening.listCoursesLine.cases</c> (#404), through every surface
    /// the note names: <c>Describe()</c>'s first line WHOLE, the sidebar
    /// dialog's first sentence CONTAINS "to " + sheet, the card CONTAINS
    /// "to " + card + " at ", the MCP result "deploys to " + sheet + " at ",
    /// and list_courses' line WHOLE (through the real tool) — and the plan
    /// names, in order, the destinations the run deploys to.
    /// </summary>
    [Fact]
    public void EveryPlanOpeningNamesEveryDestinationInTheSavedOrder()
    {
        var opening = ContractLoader.LoadJson("shared-rules.json")["scheduledDeployRefusals"]!["planOpening"]!;
        string message = opening["message"]!.ToString();
        var cases = opening["cases"]!.AsArray().Select(c => (Case: c!, AllSurfaces: true))
            .Concat(opening["listCoursesLine"]!["cases"]!.AsArray().Select(c => (Case: c!, AllSurfaces: false)))
            .ToList();
        Assert.True(cases.Count >= 4);

        foreach (var (c, allSurfaces) in cases)
        {
            string dir = Directory.CreateTempSubdirectory("plan-opening").FullName;
            try
            {
                string folder = Path.Combine(dir, "the folder");
                Directory.CreateDirectory(folder);
                File.WriteAllText(Path.Combine(dir, "preview.ps1"), "# marker");
                var saving = System.Text.Json.Nodes.JsonNode.Parse(
                    c["saved"]!.ToJsonString().Replace("{folder}", folder.Replace("\\", "\\\\")))!.AsObject();
                saving["course_code"] = "ICS3U";
                saving["course_name"] = "Computer Science";
                saving["section_numbers"] = new System.Text.Json.Nodes.JsonArray(1);
                string courseDir = Path.Combine(dir, "courses", "ICS3U");
                Directory.CreateDirectory(courseDir);
                File.WriteAllText(Path.Combine(courseDir, "course_config.json"), saving.ToJsonString());
                foreach (string marker in new[] { ".netlify_sites", ".cloudflare_sites" })
                {
                    Directory.CreateDirectory(Path.Combine(courseDir, marker));
                    File.WriteAllText(Path.Combine(courseDir, marker, "section1.json"), "{}");
                }
                var config = CourseConfiguration.FromBytes(File.ReadAllBytes(Path.Combine(courseDir, "course_config.json")));
                string card = c["card"]!.ToString();

                // list_courses, the whole line, through the real tool.
                string listed = new Plantoir.Mcp.PlantoirTools(new AssistWorkspace(dir, new FakeLauncher()))
                    .ListCourses().Split('\n').Select(l => l.TrimEnd('\r'))
                    .Single(l => l.StartsWith("  deploys to: ", StringComparison.Ordinal));
                Assert.Equal("  deploys to: " + card, listed);
                if (!allSurfaces) continue;

                string sheet = c["sheet"]!.ToString().Replace("{folder}", folder);
                var course = new Course("ICS3U", courseDir, config);
                var when = new DateTime(2026, 10, 1, 6, 30, 0);
                Assert.Null(ScheduledDeploy.Problem(course, 1, when, when.AddDays(-1), "0123456789abcdef0123456789abcdef"));

                var plan = new ScheduledDeploy
                {
                    CourseCode = "ICS3U", SectionNumber = 1, When = when,
                    Destination = ScheduledDeploy.EveryDestination(config),
                };
                Assert.Equal(message.Replace("{course}", "ICS3U").Replace("{section}", "1")
                                    .Replace("{destinations}", sheet).Replace("{moment}", $"{when:dddd d MMMM, h:mm tt}"),
                             plan.Describe().Split('\n')[0]);
                Assert.Equal(new FactsQuestionRow("Goes to", sheet), ScheduledDeploy.DialogRows(config)[0]);
                Assert.Contains("to " + card + " at ", $"Deploy ICS3U Section 1 to {DeployCommand.EveryDestinationByType(config)} at 6:30 AM");
                // What the plan names is what the run is written to deploy to.
                Assert.Equal(config.AllDeployDestinations.Select(DeployCommand.DestinationDescription).ToList(),
                             ScheduledRun.Decide(course, 1, "0123456789abcdef0123456789abcdef", [])
                                 .DeploysTo!.Select(DeployCommand.DestinationDescription).ToList());
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
        }
    }

    // ---- What a window lets go of when it changes working folder ----------

    /// <summary>
    /// <c>workingFolderSelection</c>, run as data through the one funnel both
    /// ways of adopting a folder go through (<see cref="WindowFolderState.PointAt"/>).
    ///
    /// <para>This file reads <c>shared-rules.json</c> by NAMED KEY, so a key
    /// nobody asks for is silently ignored and the suite stays green while the
    /// bug is still there. It will not go red on its own — which is exactly
    /// how this rule arrived from the mac (issue #162) with the defect present
    /// and every gate passing.</para>
    ///
    /// <para>Each case gets its OWN folders. One of them DELETES a course, and
    /// a shared fixture would hand the damaged folder to whatever ran next,
    /// making the list silently order-dependent.</para>
    ///
    /// <para>The selection is built STRUCTURALLY, from the case's kind, folder
    /// and section number, and compared the same way. The mac's
    /// <c>course|CODE</c> storage string is pinned in no contract and must not
    /// become pinned here by accident — Windows' own stored form is
    /// <see cref="WindowMemoryCodec"/>'s and is nobody else's business.</para>
    /// </summary>
    [Fact]
    public void AWindowLetsGoOfTheOldFoldersSelectionAsTheContractSays()
    {
        var rule = ContractLoader.LoadJson("shared-rules.json")["workingFolderSelection"]!;
        var cases = rule["cases"]!.AsArray();
        Assert.True(cases.Count >= 4,
            $"The contract lost working-folder cases: {cases.Count} present, 4 expected at least.");

        // Played all the way through and reported TOGETHER: a loop that stops
        // at the first failure says "case 3 is wrong" where what a mutation
        // has to prove is WHICH cases it turns red.
        var failures = new List<string>();
        int index = 0;

        foreach (var testCase in cases)
        {
            int caseNumber = ++index;
            string name = testCase!["name"]!.ToString();
            string why = testCase["why"]!.ToString();
            string caseRoot = Path.Combine(_folder, $"case{caseNumber}");

            var window = new FolderWindow();
            window.PointAt(FolderFor(caseRoot, testCase["startIn"]!.ToString()));

            var chosen = SelectionFromCase(testCase["select"]!);
            window.State.Selection = chosen;

            var then = testCase["then"]!;
            if (then["pointAt"] is { } destination)
            {
                window.PointAt(FolderFor(caseRoot, destination.ToString()));
            }
            else if (then["removeTheSelectedCourseAndReload"]?.GetValue<bool>() == true)
            {
                // A teacher deleting a course in File Explorer with its window
                // open. The folder has NOT changed, so nothing is let go of —
                // and the "Course Not Found" that follows is the right answer.
                Directory.Delete(window.CourseDirectoryFor(chosen)!, recursive: true);
                window.Reload();
            }
            else
            {
                failures.Add($"case {caseNumber} ({name}) names no action this suite can play.");
                continue;
            }

            string expect = testCase["expect"]!.ToString();
            var actual = window.State.Selection;
            bool asExpected = expect switch
            {
                "cleared" => actual is null,
                "unchanged" => actual is not null && actual.Equals(chosen),
                _ => false,
            };
            if (!asExpected)
                failures.Add($"case {caseNumber} ({name}): expected '{expect}', the window held " +
                             $"'{actual?.ToString() ?? "nothing"}'. {why}");

            if (testCase["expectNamesALoadedCourse"]?.GetValue<bool>() is { } shouldName)
            {
                bool names = window.SelectionNamesALoadedCourse;
                if (names != shouldName)
                    failures.Add($"case {caseNumber} ({name}): the selection should " +
                                 $"{(shouldName ? "" : "NOT ")}name a course that loaded, and it " +
                                 $"{(names ? "does" : "does not")}. {why}");
            }
        }

        Assert.True(failures.Count == 0, string.Join("\n", failures));

        // The rejected alternatives carry their reasons: the first is the one
        // this rule exists to avoid being "simplified" back into.
        var rejected = rule["rejected"]!.AsArray();
        Assert.True(rejected.Count >= 2, "The contract lost a rejected alternative.");
        foreach (var entry in rejected)
        {
            Assert.False(string.IsNullOrWhiteSpace(entry!["instead"]?.ToString()));
            Assert.False(string.IsNullOrWhiteSpace(entry["why"]?.ToString()));
        }
    }

    /// <summary>
    /// The case list above proves the RULE. This proves the product still
    /// asks it — and only through one door.
    ///
    /// <para>Read as source because <c>WorkspaceViewModel</c> is in the WinUI
    /// project, which this suite cannot reference. Without it the contract
    /// cases could pass forever while a second adoption route quietly kept
    /// the old folder's selection, which is the precise shape of the defect.</para>
    /// </summary>
    [Fact]
    public void BothWaysOfAdoptingAFolderGoThroughTheOneFunnel()
    {
        string source = File.ReadAllText(Path.Combine(
            RepoRoot, "windows-app", "Plantoir", "ViewModels", "WorkspaceViewModel.cs"));
        string code = Regex.Replace(source, @"//[^\n]*", "");

        // THIS is the assertion that holds the rule: one door into the funnel,
        // so no second adoption route can gain or skip the clear. The
        // PointAtFolder count below pins a SPELLING and is only a readability
        // guard — somebody could rename the parameter and redden it without
        // changing a thing a teacher sees.
        Assert.Equal(1, Regex.Matches(code, @"_state\.PointAt\(").Count);
        Assert.Equal(2, Regex.Matches(code, @"PointAtFolder\(path\)").Count);

        // The clear itself lives in Core, in one function, and nowhere else:
        // the contract rejects clearing from a property observer on the folder
        // precisely because it hides a rule a reader has to find.
        Assert.DoesNotContain("_state.Selection = null", code, StringComparison.Ordinal);

        // And the OTHER rejected alternative, which the case list cannot catch
        // on its own: contract case 4 is replayed against this suite's own
        // FolderWindow.Reload, so a `Selection = null` written through the
        // PROPERTY inside WorkspaceViewModel.Reload() would leave case 4 green
        // and still erase the legitimately right "Course Not Found". Reload
        // must not touch the selection at all.
        //
        // The honest limit: this reads Reload's OWN body. A write inside
        // something Reload calls — NotifyLoaded today — is invisible to it,
        // and so is a write in another class reached through the model.
        string reload = BodyOf(code, @"public void Reload\(\)");
        Assert.DoesNotContain("Selection", reload, StringComparison.Ordinal);

        // Load-bearing twice: it re-renders the pane with the selection gone,
        // and it is what drives App.RememberOpenWindows(), without which the
        // remembered frame still names the old folder's course and the defect
        // returns on the next launch.
        // Read in the funnel's OWN body, and after its Reload: a removal moves
        // the selection too and says so itself (NoteRemoved, #1002), which is
        // no adoption of a folder.
        string funnel = BodyOf(code, @"private string\? PointAtFolder\(string path\)");
        int reloads = funnel.IndexOf("Reload();", StringComparison.Ordinal);
        int tells = funnel.IndexOf("Notify(nameof(Selection))", StringComparison.Ordinal);
        Assert.True(reloads >= 0 && tells > reloads, "PointAtFolder no longer tells the window of the selection after its Reload.");
    }

    /// <summary>The body of the <c>WorkspaceViewModel</c> method with this signature, by brace counting.</summary>
    private static string BodyOf(string commentStrippedSource, string signature)
    {
        var header = Regex.Match(commentStrippedSource, signature + @"\s*\r?\n\s*\{");
        Assert.True(header.Success, $"WorkspaceViewModel has no method shaped as this scan expects: {signature}");
        int open = commentStrippedSource.IndexOf('{', header.Index);
        int depth = 0;
        for (int i = open; i < commentStrippedSource.Length; i++)
        {
            if (commentStrippedSource[i] == '{') depth++;
            else if (commentStrippedSource[i] == '}' && --depth == 0)
                return commentStrippedSource[(open + 1)..i];
        }
        throw new InvalidOperationException($"The body never closed: {signature}");
    }

    /// <summary>
    /// The two things a folder change decides, composed the way
    /// <c>WorkspaceViewModel</c> composes them: point at the folder through
    /// the funnel, then load what is there.
    /// </summary>
    private sealed class FolderWindow
    {
        public readonly WindowFolderState State = new();
        public List<Course> Courses = new();

        public void PointAt(string folder)
        {
            State.PointAt(folder);
            Reload();
        }

        public void Reload() =>
            Courses = State.FolderPath is null ? new() : Workspace.DiscoverCourses(State.FolderPath);

        public string? CourseDirectoryFor(SidebarSelection? selection) => selection switch
        {
            SidebarSelection.CourseItem(var code) => Courses.FirstOrDefault(c => c.Code == code)?.DirectoryPath,
            SidebarSelection.SectionItem(var code, _) => Courses.FirstOrDefault(c => c.Code == code)?.DirectoryPath,
            _ => null,
        };

        public bool SelectionNamesALoadedCourse => CourseDirectoryFor(State.Selection) is not null;
    }

    /// <summary>
    /// The code each labelled folder's course wears. <c>folderBSameCode</c>
    /// deliberately wears folderA's: a course with the same code is a
    /// DIFFERENT course, and that is the case a selection validated against
    /// the loaded courses would get wrong by silently landing on it.
    /// </summary>
    private const string CodeInFolderA = "ICS3U";

    private static SidebarSelection SelectionFromCase(JsonNode select)
    {
        string kind = select["kind"]!.ToString();
        // Built from kind/courseIn/section, never from a stored string: the
        // spelling of a stored selection is one platform's business.
        string code = select["courseIn"]!.ToString() switch
        {
            "folderA" or "folderBSameCode" => CodeInFolderA,
            var other => throw new InvalidOperationException($"No course lives in '{other}'."),
        };
        return kind switch
        {
            "course" => new SidebarSelection.CourseItem(code),
            "section" => new SidebarSelection.SectionItem(code, select["section"]!.GetValue<int>()),
            _ => throw new InvalidOperationException($"Unknown selection kind '{kind}'."),
        };
    }

    /// <summary>A real working folder for one of the contract's labels.</summary>
    private static string FolderFor(string caseRoot, string label)
    {
        string folder = Path.Combine(caseRoot, label);
        string courses = Path.Combine(folder, "courses");
        Directory.CreateDirectory(courses);
        switch (label)
        {
            case "folderA":
                WriteCourse(courses, CodeInFolderA, new[] { 1, 2 });
                break;
            case "folderBSameCode":
                WriteCourse(courses, CodeInFolderA, new[] { 1 });
                break;
            case "folderBEmpty":
                break;                       // a working folder with no courses in it
            default:
                throw new InvalidOperationException($"The contract names a folder label this suite cannot make: '{label}'.");
        }
        return folder;
    }

    private static void WriteCourse(string coursesDirectory, string code, int[] sections)
    {
        string courseDirectory = Path.Combine(coursesDirectory, code);
        Directory.CreateDirectory(courseDirectory);
        File.WriteAllText(Path.Combine(courseDirectory, "course_config.json"),
            $$"""{"course_code":"{{code}}","section_numbers":[{{string.Join(',', sections)}}]}""");
        foreach (int section in sections)
            Directory.CreateDirectory(Path.Combine(courseDirectory, $"section{section}"));
    }
}
