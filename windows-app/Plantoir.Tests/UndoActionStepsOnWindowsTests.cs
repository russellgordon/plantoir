using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;
using Plantoir.Mcp;

namespace Plantoir.Tests;

/// <summary>
/// The mac's recorded section (<c>UndoActionStepsTests.section(surface:)</c>)
/// laid down on Windows, and each converted Windows action run on it the way
/// the mac's test ran its own (#899 W7b1). The pages the recorded step names
/// are laid from that step's <c>before</c> in <c>undo-action-steps.json</c>;
/// the rest of the section (the pages it does not touch, the front page, the
/// curriculum page) is the mac fixture's, which the before of every recorded
/// step that names one of them checks (<see cref="UndoActionStepsOnWindowsTests.TheFixtureIsTheMacsWhereverARecordedStepNamesAFile"/>).
/// </summary>
internal static class WindowsActionsOnTheMacFixture
{
    // ---- Stored properties ---------------------------------------------------------

    internal const string Course = "ICS3U";

    private static readonly Lazy<JsonDocument> StepsDocument =
        new(() => JsonDocument.Parse(File.ReadAllText(ContractLoader.GetContractPath("undo-action-steps.json"))));

    /// <summary>The recorded steps whose Windows action makes its step through the door, by name.</summary>
    internal static readonly IReadOnlyList<string> Converted =
    [
        "publishPages", "hidePages", "publishPagesAWholeUnit", "publishClassForADate",
        "addNextClass", "addNextClassInANewUnit", "addClasses", "addCurriculumMentions", "rememberTimetable",
        "reDateClasses", "writeHowITeach", "startHowITeachPage", "getReadyForTheStartOfTheYear",
        "showTodaysClassOnTheFrontPage", "notTodayOnTheFrontPage", "keepClassesDatedLater", "answerTheLinksChecklist", "dismissHiddenPagesLine",
        "makeRoomForClasses", "duplicateClass", "duplicateAsTheNextClass", "setSchoolYear", "saveCourseSettings",
        "addFolder", "renameFolder", "renameFolderPerSection",
        "newCourse", "installExampleCourse", "copyAPage", "addSection", "renameUnitWord",
        "preview", "previewDatedAndQuoted", "addFigureAddOns", "repairSiteHealth", "renameCourse",
        "renameCourseWithASchedule",
        "scheduleDeploy", "scheduleDeployReplacing", "cancelScheduledDeploy",
        "rollOverKeepingTheWebsite", "rollOverOntoANewWebsite",
        "newReferenceGroup", "renameReferenceGroup", "moveToReferenceGroup", "removeReferenceGroup", "startReferenceGroupsAgain",
        "newCourseForReference", "keepACopyForReference", "importForReference", "importForReferenceSecondCourse",
    ];

    /// <summary>The example course's code in the recorded step, and the claim its staged folder is laid under (#899 Win-12).</summary>
    internal const string ExampleCourse = "EXC2O";
    internal const string ExampleClaim = "example_0123abcd";

    /// <summary>
    /// A converted step whose Windows step holds one file more than the
    /// mac's, measured: by step name, that file's path, its op, and why. It
    /// comes after the recorded files and before the recomputes, in the SAME
    /// step (#899 W7b1 review 2, M1, the director's ruling: one teacher
    /// action is one step, as on the mac). Its traces make the recorded
    /// step's draft, since their hashes are of the mac's files alone.
    /// </summary>
    internal static readonly IReadOnlyDictionary<string, (string Path, string Op, string Why)> WindowsOwnFileInTheStep =
        new Dictionary<string, (string, string, string)>(StringComparer.Ordinal)
        {
            ["reDateClasses"] = ("courses/ICS3U/.internal/timetable/section1.json", UndoOp.WriteFile,
                "Windows' re-date has always written down the timetable it re-dated onto (source \"block <block>\"), so a block read from a school calendar is remembered for the next re-date; the mac's SectionReDatePlanner.apply writes none. It is a file of the re-date's own step, so one Undo puts the pages and the timetable back together"),
            ["rollOverKeepingTheWebsite"] = ("courses/ICS3U/.internal/timetable/section1.json", UndoOp.WriteFile,
                "the rollover is Windows' re-date under its own key (#949 S7b1), so it writes down the timetable as the re-date does, in the same step"),
            ["rollOverOntoANewWebsite"] = ("courses/ICS3U/.internal/timetable/section1.json", UndoOp.WriteFile,
                "the rollover is Windows' re-date under its own key (#949 S7b1), so it writes down the timetable as the re-date does, in the same step as its website records (#949 S7b2a)"),
            ["addSection"] = ("courses/ICS3U/.internal/pages-as-they-came.json", UndoOp.WriteFile,
                "the pages the new section gets from Plantoir's own templates are added to the course's record of pages as they came (#1194). The mac adds them too once its half is in: when its recording names this file, this row goes"),
        };

    /// <summary>The one file more: the dates a re-date used, under Windows' own source, or the digests of the pages a new section was given.</summary>
    internal static void TheOwnFileHoldsWhatTheActionWroteDown(string where, string path, byte[] bytes)
    {
        if (path.EndsWith("pages-as-they-came.json", StringComparison.Ordinal))
            Assert.True(Plantoir.Core.Models.PagesAsTheyCame.DigestsIn(bytes).Count > 0, $"{where}: {path} holds no digest");
        else
            Assert.StartsWith("block ", (string?)JsonNode.Parse(bytes)!["source"]);
    }

    /// <summary>
    /// A converted step whose file is JSON Windows writes in its own way,
    /// measured: by step name, the members that must be the mac's and why the
    /// rest differ. Its traces make the recorded step's draft.
    /// </summary>
    internal static readonly IReadOnlyDictionary<string, (string[] SameMembers, string Why)> WindowsOwnJson =
        new Dictionary<string, (string[], string)>(StringComparer.Ordinal)
        {
            ["rememberTimetable"] = (["section", "dates"],
                "Windows writes the timetable as it always has (System.Text.Json, indented two spaces, \"key\": value, its members section, dates, source, recorded in that order, no newline at the end), where the mac's JSONSerialization writes sorted keys with \" : \" and a closing newline; recorded is the day it is written (the mac's test fixed it at 2026-09-08), and a source not given is Windows' \"the teacher\" where the mac's is \"not recorded\". Both readers look members up by name"),
            ["notTodayOnTheFrontPage"] = (["day", "class"],
                "Windows writes Not Today's record as it always has (Newtonsoft's indented form, \"key\": value, its members version, day, class in that order, the line ends of the computer and a closing newline), where the mac's JSONSerialization writes sorted keys with \" : \" and no closing newline; and its version is the string \"1\", as Windows has always written it, where the mac's is the number 1 (file-formats.json's \"1\" names the value, not its type: laterClassesKept's version is given the same way and both apps write it as the number). Both readers look up day and class by name, and neither reads version"),
            ["keepClassesDatedLater"] = (["version", "answeredAt"],
                "Windows writes the kept classes as it always has (System.Text.Json, indented two spaces, \"key\": value, its members version, answeredAt, kept in that order, each row place then date, a slash written plainly), where the mac's JSONSerialization writes sorted keys with \" : \" and escapes the slash; and each row's place is the page's place without .md, as file-formats.json -> laterClassesKept names it. Its date is the same, 2026-09-14. Both readers look members up by name"),
            ["answerTheLinksChecklist"] = (["version", "answeredAt", "offered", "leftUnticked"],
                "Windows writes the links checklist's answer as it always has (System.Text.Json, indented two spaces, \"key\": value, its members version, answeredAt, offered, leftUnticked in that order, a slash written plainly, an empty list as [] and no newline at the end, and the offered and leftUnticked lists in the sheet's row order), where the mac's JSONSerialization writes sorted keys with \" : \", escapes the slash, opens an empty list over a blank line, and writes both lists sorted (LinksChecklistAnswered.write). On this fixture each list has at most one place, so every member holds the same value; both readers look members up by name and read the lists as sets"),
            ["dismissHiddenPagesLine"] = (["version", "answeredAt", "offered", "leftUnticked"],
                "Windows writes the links checklist's answer as it always has (System.Text.Json, indented two spaces, \"key\": value, its members version, answeredAt, offered, leftUnticked in that order, a slash written plainly, an empty list as [] and no newline at the end, and the offered and leftUnticked lists in the sheet's row order), where the mac's JSONSerialization writes sorted keys with \" : \", escapes the slash, opens an empty list over a blank line, and writes both lists sorted (LinksChecklistAnswered.write). On this fixture each list has at most one place, so every member holds the same value; both readers look members up by name and read the lists as sets"),
        };

    private static readonly (string[] Files, string Why) AReferenceCoursesOwnJson =
        (["course_config.json", ".obsidian/app.json"],
         "Windows writes a course's settings and Obsidian's as it always has (Newtonsoft's indented form, \"key\": value; app.json with the line ends of the computer), where the mac's JSONSerialization writes \" : \". Every member and value is the same, and both readers look members up by name");

    /// <summary>
    /// A converted step whose folder made holds JSON that Windows' action
    /// writes in its own way, by reading: by step name, those files by their
    /// place inside the folder, and why. Each must hold exactly the mac's
    /// members and values; every other file of the folder, and the folder's
    /// own list of names, is the mac's to the byte (#899, #823).
    /// </summary>
    internal static readonly IReadOnlyDictionary<string, (string[] Files, string Why)> WindowsOwnJsonInTheFolderMade =
        new Dictionary<string, (string[], string)>(StringComparer.Ordinal)
        {
            ["newCourseForReference"] = AReferenceCoursesOwnJson,
            ["keepACopyForReference"] = AReferenceCoursesOwnJson,
            ["importForReference"] = AReferenceCoursesOwnJson,
            ["importForReferenceSecondCourse"] = AReferenceCoursesOwnJson,
        };

    // ---- Functions -----------------------------------------------------------------

    /// <summary>
    /// The folder a step made is the recorded one: its folders, and every
    /// file's bytes by its path inside it (#899 W8-13), but for the files
    /// <see cref="WindowsOwnJsonInTheFolderMade"/> names, whose whole JSON is
    /// compared instead. Returns the folder as read.
    /// </summary>
    internal static UndoTreeReading.Tree TheFolderMadeIsTheRecordedOne(string where, string stepName, string fullPath, JsonElement tree)
    {
        string path = tree.GetProperty("path").GetString()!;
        var reading = UndoTreeReading.Read(fullPath, UndoListingRule.EveryItem, keepingContents: true);
        Assert.True(reading is UndoTreeReading.Tree, $"{where}: {path} is not a folder made: {reading}");
        var made = (UndoTreeReading.Tree)reading;
        string[] ownJson = WindowsOwnJsonInTheFolderMade.TryGetValue(stepName, out var own) ? own.Files : [];
        var folders = tree.GetProperty("folders").EnumerateArray().Select(folder => folder.GetString()!).ToList();
        Assert.True(folders.Order(StringComparer.Ordinal).SequenceEqual(made.Listing.Folders.Order(StringComparer.Ordinal)),
                    $"{where}: {path}'s folders {string.Join(" | ", made.Listing.Folders)}");
        var files = tree.GetProperty("files").EnumerateObject().ToList();
        Assert.True(files.Count == made.Contents.Count, $"{where}: {path} holds {string.Join(" | ", made.Contents.Keys)}");
        foreach (JsonProperty file in files)
        {
            Assert.True(made.Contents.TryGetValue(file.Name, out byte[]? bytes), $"{where}: {path}/{file.Name} was not made");
            string mac = file.Value.GetString()!;
            bool sameBytes = new UTF8Encoding(false).GetBytes(mac).AsSpan().SequenceEqual(bytes);
            if (ownJson.Contains(file.Name))
            {
                Assert.False(sameBytes, $"{where}: {path}/{file.Name} is now the mac's bytes: the difference in spelling closed");
                Assert.True(JsonNode.DeepEquals(JsonNode.Parse(mac), JsonNode.Parse(bytes!)),
                            $"{where}: {path}/{file.Name} does not hold the recorded members:\n{Encoding.UTF8.GetString(bytes!)}");
                continue;
            }
            Assert.True(sameBytes, $"{where}: {path}/{file.Name} is not the recorded file:\n{Encoding.UTF8.GetString(bytes!)}");
        }
        return made;
    }

    /// <summary>The begin lines in a list folder whose step was applied (a refused step's begin is closed "failed").</summary>
    internal static List<JsonObject> AppliedBegins(string journalFolder)
    {
        var begins = new Dictionary<long, JsonObject>();
        var applied = new List<JsonObject>();
        if (!Directory.Exists(journalFolder)) return applied;
        foreach (string segment in Directory.EnumerateFiles(journalFolder, "journal-*.jsonl").Order(StringComparer.Ordinal))
        {
            foreach (string line in File.ReadAllLines(segment))
            {
                if (JsonNode.Parse(line) is not JsonObject read || read["seq"] is null) continue;
                long seq = (long)read["seq"]!;
                string? kind = (string?)read["event"];
                if (kind == "begin") begins[seq] = read;
                else if (kind == "applied" && begins.TryGetValue(seq, out JsonObject? begun)) applied.Add(begun);
            }
        }
        return applied;
    }

    internal static JsonElement Recorded(string stepName) =>
        StepsDocument.Value.RootElement.GetProperty("steps").EnumerateArray()
            .Single(candidate => candidate.GetProperty("name").GetString() == stepName);

    internal static IEnumerable<JsonElement> EveryRecordedStep() =>
        StepsDocument.Value.RootElement.GetProperty("steps").EnumerateArray();

    internal static byte[]? Bytes(JsonElement text) =>
        text.ValueKind == JsonValueKind.Null ? null : new UTF8Encoding(false).GetBytes(text.GetString()!);

    /// <summary>The mac fixture's files that no recorded step's own files lay: each path relative to the working folder, and its text.</summary>
    internal static IReadOnlyList<(string Path, string Text)> MacSection() =>
    [
        ("courses/ICS3U/section1/All Classes/Unit 1, Day 1.md", MacPage("Unit 1, Day 1", "true", "2026-09-08", "One.")),
        ("courses/ICS3U/section1/All Classes/Unit 1, Day 2.md", MacPage("Unit 1, Day 2", "false", "2026-09-10", "Two.")),
        ("courses/ICS3U/section1/All Classes/Unit 1, Day 3.md", MacPage("Unit 1, Day 3", "false", "2026-09-14", "Three.")),
        ("courses/ICS3U/section1/All Classes/Unit 2, Day 1.md", MacPage("Unit 2, Day 1", "false", "2026-09-16", "See [[Unit 1, Day 2]].")),
        ("courses/ICS3U/Curriculum/A1.1.md",
         "---\ntranscludeTitleSize: h4\ntags:\n  - A1\n---\nuse a variety of problem-solving strategies to solve programming problems ^text\n"),
        ("courses/ICS3U/Concepts/Loops.md",
         "---\ntitle: Loops\npublishForSection1: true\ncreatedSection1: 2026-09-08T07:00:00.000-0400\n---\n\nA loop repeats work.\n"),
        ("courses/ICS3U/section1/index.md",
         "---\ntitle: Section 1\npublish: true\ncreated: 2026-09-08T07:00:00.000-0400\n---\n# Most Recent Class\n\n![[Unit 1, Day 1]]\n"),
    ];

    /// <summary>A page as the mac's <c>AssistFixture.write(page:publish:date:body:in:)</c> writes it.</summary>
    private static string MacPage(string title, string publish, string date, string body) =>
        $"---\ntitle: {title}\npublish: {publish}\ncreated: {date}T07:00:00.000-0400\n---\n\n{body}";

    /// <summary>
    /// Lays the mac's section in <paramref name="workingFolder"/>: Windows'
    /// course settings and marker (the mac's are its own), the section's
    /// remembered dates as <c>rememberTimetable</c>'s before holds them, the
    /// fixture's pages, then every file of <paramref name="recorded"/> from
    /// its before (absent where it is null).
    /// </summary>
    internal static void Lay(string workingFolder, JsonElement recorded)
    {
        if (recorded.GetProperty("name").GetString() == "reDateClasses")
        {
            LayTheSectionNeedingReDating(workingFolder, recorded);
            return;
        }
        // A rollover keeping the website (#949 S7b1): the re-date's section,
        // and each file the step moves laid at its from, holding its content.
        if (recorded.GetProperty("name").GetString() is "rollOverKeepingTheWebsite" or "rollOverOntoANewWebsite")
        {
            LayTheSectionNeedingReDating(workingFolder, recorded);
            foreach (JsonElement move in recorded.GetProperty("moves").EnumerateArray())
                WriteAt(workingFolder, move.GetProperty("from").GetString()!,
                        new UTF8Encoding(false).GetBytes(move.GetProperty("content").GetString()!));
            return;
        }
        if (recorded.GetProperty("name").GetString() == "showTodaysClassOnTheFrontPage")
        {
            LayTheMorning(workingFolder, recorded);
            return;
        }
        if (recorded.GetProperty("name").GetString() == "newCourse")
        {
            LayTheStagedCourse(workingFolder, recorded, ReferenceStaging.StagingName(Course));
            return;
        }
        if (ReferenceGroupSteps.Contains(recorded.GetProperty("name").GetString()!))
        {
            LayTheShelf(workingFolder, recorded);
            return;
        }
        if (WindowsOwnJsonInTheFolderMade.ContainsKey(recorded.GetProperty("name").GetString()!))
        {
            LayTheReferenceArrival(workingFolder, recorded);
            return;
        }
        if (recorded.GetProperty("name").GetString() == "installExampleCourse")
        {
            LayTheStagedCourse(workingFolder, recorded, ReferenceStaging.StagingName(ExampleClaim));
            return;
        }
        // A deploy for later is set or cancelled on a section that can be
        // deployed (#949 S6c): its schedules are laid apart, by LayTheSchedules.
        if (recorded.GetProperty("name").GetString() is "scheduleDeploy" or "scheduleDeployReplacing" or "cancelScheduledDeploy")
        {
            LayTheDeployableSection(workingFolder);
            return;
        }
        if (recorded.GetProperty("name").GetString() == "addFolder")
        {
            LayTheSettingsCourse(workingFolder, recorded);
            return;
        }
        if (recorded.GetProperty("name").GetString() == "copyAPage")
        {
            LayTheCopyCourses(workingFolder);
            return;
        }
        if (recorded.GetProperty("name").GetString() == "addSection")
        {
            LayTheAddSectionCourse(workingFolder, recorded);
            return;
        }
        if (recorded.GetProperty("name").GetString() == "addFigureAddOns")
        {
            LayTheFigureAddOnsCourse(workingFolder);
            return;
        }
        if (recorded.GetProperty("name").GetString() == "renameUnitWord")
        {
            LayTheUnitWordCourse(workingFolder, recorded);
            return;
        }
        if (recorded.GetProperty("name").GetString() is "renameFolder" or "renameFolderPerSection")
        {
            LayTheRenameCourse(workingFolder);
            return;
        }
        if (recorded.GetProperty("name").GetString() is "renameCourse" or "renameCourseWithASchedule")
        {
            LayTheMovedCourse(workingFolder, recorded);
            return;
        }
        string course = Path.Combine(workingFolder, "courses", Course);
        Directory.CreateDirectory(course);
        File.WriteAllText(Path.Combine(course, "course_config.json"),
            "{\"course_code\":\"ICS3U\",\"course_name\":\"Introduction to Computer Science\",\"num_sections\":1,\"section_numbers\":[1],\"per_section_folders\":[\"All Classes\"],\"per_section_files\":[],\"shared_folders\":[\"Curriculum\",\"Concepts\"]}");
        File.WriteAllText(Path.Combine(workingFolder, Workspace.MarkerLauncher), "");
        JsonElement timetable = Recorded("rememberTimetable").GetProperty("files")[0];
        WriteAt(workingFolder, timetable.GetProperty("path").GetString()!, Bytes(timetable.GetProperty("before")));
        foreach ((string path, string text) in MacSection()) WriteAt(workingFolder, path, new UTF8Encoding(false).GetBytes(text));
        foreach (JsonElement file in recorded.GetProperty("files").EnumerateArray())
            WriteAt(workingFolder, file.GetProperty("path").GetString()!, Bytes(file.GetProperty("before")));
    }

    /// <summary>The shelf's five group changes (#827), each a step with no course.</summary>
    internal static readonly IReadOnlySet<string> ReferenceGroupSteps = new HashSet<string>(StringComparer.Ordinal)
    {
        "newReferenceGroup", "renameReferenceGroup", "moveToReferenceGroup", "removeReferenceGroup", "startReferenceGroupsAgain",
    };

    /// <summary>The shelf's file as the step found it, and the one reference course the mac's recording moves.</summary>
    private static void LayTheShelf(string workingFolder, JsonElement recorded)
    {
        Directory.CreateDirectory(Path.Combine(workingFolder, "courses", "ICS3U-2025"));
        File.WriteAllText(Path.Combine(workingFolder, Workspace.MarkerLauncher), "");
        foreach (JsonElement file in recorded.GetProperty("files").EnumerateArray())
            WriteAt(workingFolder, file.GetProperty("path").GetString()!, Bytes(file.GetProperty("before")));
        if (!recorded.TryGetProperty("moves", out JsonElement moves)) return;
        foreach (JsonElement move in moves.EnumerateArray())
            WriteAt(workingFolder, move.GetProperty("from").GetString()!, Bytes(move.GetProperty("content")));
    }

    /// <summary>
    /// What a course arriving on the Reference Courses shelf is recorded
    /// from: the shelf's file as the step found it, then for Keep a Copy this
    /// year's course (the mac's <c>recordTheKeepACopyActions</c>), and for an
    /// import last year's folder, outside the working folder, with its two
    /// courses (<c>recordTheImportForReferenceActions</c>). The wizard's
    /// course is all made by <see cref="Run"/>.
    /// </summary>
    private static void LayTheReferenceArrival(string workingFolder, JsonElement recorded)
    {
        string name = recorded.GetProperty("name").GetString()!;
        Directory.CreateDirectory(Path.Combine(workingFolder, "courses", ".internal"));
        File.WriteAllText(Path.Combine(workingFolder, Workspace.MarkerLauncher), "");
        foreach (JsonElement file in recorded.GetProperty("files").EnumerateArray())
            WriteAt(workingFolder, file.GetProperty("path").GetString()!, Bytes(file.GetProperty("before")));
        if (name == "keepACopyForReference")
        {
            LayAFile(workingFolder, "courses/ICS3U/section1/index.md", "# Section 1\n");
            LayAFile(workingFolder, "courses/ICS3U/Concepts/Loops.md", "A loop repeats work.\n");
            LayAFile(workingFolder, "courses/ICS3U/.netlify_sites/section1.json", "{\"site_id\": \"real-site\"}\n");
            LayAFile(workingFolder, "courses/ICS3U/course_config.json",
                "{\"course_code\":\"ICS3U\",\"course_name\":\"Introduction to Computer Science\",\"deploy_target\":\"netlify\",\"num_sections\":1,\"section_numbers\":[1]}");
        }
        if (name is not ("importForReference" or "importForReferenceSecondCourse")) return;
        // The second course lands after the first, on the shelf the first left.
        if (name == "importForReferenceSecondCourse")
        {
            JsonElement shelf = Recorded("importForReference").GetProperty("files")[0];
            WriteAt(workingFolder, shelf.GetProperty("path").GetString()!, Bytes(shelf.GetProperty("after")));
        }
        string lastYear = LastYearsFolder(workingFolder);
        foreach (string code in new[] { "ICS3U", "ICS4U" })
        {
            LayAFile(lastYear, $"courses/{code}/section1/index.md", $"# {code}, section 1\n");
            LayAFile(lastYear, $"courses/{code}/Concepts/Loops.md", "A loop repeats work.\n");
            LayAFile(lastYear, $"courses/{code}/course_config.json",
                $"{{\"course_code\":\"{code}\",\"course_name\":\"Last year's {code}\",\"num_sections\":1,\"section_numbers\":[1]}}");
        }
    }

    private static void LayAFile(string folder, string relative, string text) =>
        WriteAt(folder, relative, new UTF8Encoding(false).GetBytes(text));

    /// <summary>Last year's folder, beside the working folder.</summary>
    private static string LastYearsFolder(string workingFolder) =>
        Path.Combine(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(workingFolder))!, "last-year");

    /// <summary>
    /// ONE Import for Reference of the courses named from last year's folder,
    /// 2025, in the order the sheet lists them, on the workspace's list and
    /// door. Returns what became of each.
    /// </summary>
    internal static string ImportFromLastYear(AssistWorkspace workspace, params string[] codes)
    {
        (ReferenceImport.Source? found, string? refusal) =
            ReferenceImport.Resolve(LastYearsFolder(workspace.FolderPath), workspace.FolderPath, new DateOnly(2026, 9, 8));
        if (found is null) throw new InvalidOperationException($"last year's folder was refused: {refusal}");
        var requests = new List<ReferenceImport.Request>();
        foreach (ReferenceImport.FoundCourse course in found.Courses)
        {
            if (codes.Contains(course.CourseCode)) requests.Add(new ReferenceImport.Request(course, 2025));
        }
        var said = new List<string>();
        foreach (ReferenceImport.Outcome outcome in ReferenceImport.ImportCourses(requests, Path.Combine(workspace.FolderPath, "courses"), [], [],
                     Path.GetFileName(found.RootPath), null, default, workspace.UndoList, workspace.UndoDoorOfATest))
            said.Add(outcome.Made?.FolderName ?? $"{outcome.Course} not imported: {outcome.NotImportedBecause}");
        return string.Join(", ", said);
    }

    /// <summary>
    /// The mac's <c>recordTheFigureAddOnsActions</c> (#899 Win-21): MPM2D with
    /// <c>.obsidian</c>, its <c>plugins</c> folder, an <c>app.json</c> and a
    /// list naming one add-on of the teacher's.
    /// </summary>
    private static void LayTheFigureAddOnsCourse(string workingFolder)
    {
        string settings = Path.Combine(workingFolder, "courses", "MPM2D", ".obsidian");
        Directory.CreateDirectory(Path.Combine(settings, "plugins"));
        File.WriteAllText(Path.Combine(settings, "app.json"), "{}");
        File.WriteAllBytes(Path.Combine(settings, ObsidianFigureAddOns.ListName), new UTF8Encoding(false).GetBytes("[\n  \"dataview\"\n]"));
        File.WriteAllText(Path.Combine(workingFolder, Workspace.MarkerLauncher), "");
    }

    /// <summary>
    /// The mac's <c>CourseSettingsGestureScript.makeCourse</c>, the course its
    /// <c>addFolder</c> was recorded on (#899 W8-13): its folders, the
    /// curriculum folder among them and EMPTY, so the page to duplicate has no
    /// curriculum connection, and its settings.
    /// </summary>
    /// <summary>
    /// The mac's <c>recordTheCopyAPageActions</c> (#899 Win-15): last year's
    /// <c>ICS4U-2025</c>, whose <c>Recursion</c> shows <c>Loops</c> and embeds
    /// <c>one.png</c>, and this year's two-section <c>ICS4U</c> with an empty
    /// <c>Concepts</c> and an empty Media folder.
    /// </summary>
    private static void LayTheCopyCourses(string workingFolder)
    {
        Directory.CreateDirectory(Path.Combine(workingFolder, "courses"));
        File.WriteAllText(Path.Combine(workingFolder, Workspace.MarkerLauncher), "");
        string source = Path.Combine(workingFolder, "courses", "ICS4U-2025");
        string destination = Path.Combine(workingFolder, "courses", "ICS4U");
        Directory.CreateDirectory(Path.Combine(source, "Concepts"));
        Directory.CreateDirectory(Path.Combine(source, "Media"));
        Directory.CreateDirectory(Path.Combine(destination, "Concepts"));
        Directory.CreateDirectory(Path.Combine(destination, "Media"));
        File.WriteAllText(Path.Combine(source, "course_config.json"),
            "{\"course_code\":\"ICS4U-2025\",\"section_numbers\":[1],\"shared_folders\":[\"Concepts\"],\"per_section_folders\":[\"All Classes\"]}");
        File.WriteAllText(Path.Combine(destination, "course_config.json"),
            "{\"course_code\":\"ICS4U\",\"section_numbers\":[1,2],\"shared_folders\":[\"Concepts\"],\"per_section_folders\":[\"All Classes\"]}");
        WriteAt(workingFolder, "courses/ICS4U-2025/Concepts/Recursion.md", new UTF8Encoding(false).GetBytes("# Recursion\n![[Loops]]\n![[one.png]]\n"));
        WriteAt(workingFolder, "courses/ICS4U-2025/Concepts/Loops.md", new UTF8Encoding(false).GetBytes("Loops repeat work.\n"));
        WriteAt(workingFolder, "courses/ICS4U-2025/Media/one.png", new UTF8Encoding(false).GetBytes("PICTURE"));
    }

    /// <summary>
    /// The mac's <c>recordTheAddSectionActions</c> (#899 Win-16): section 1
    /// (its landing page and one class page), one course-level page carrying
    /// section 1's keys, and the settings as the recorded step's before.
    /// </summary>
    /// <summary>
    /// The report file the mac's build writes for a recorded preview step
    /// (#899 Win-18): the settings' recorded members with the readSha of
    /// their before, and every other recorded file as a page whose splice
    /// replaces its whole before with its after.
    /// </summary>
    private static byte[] PreviewReportFromTheRecording(JsonElement recorded)
    {
        const string coursePrefix = "courses/" + Course + "/";
        var members = new JsonObject();
        if (recorded.TryGetProperty("members", out JsonElement recordedMembers))
            foreach (JsonElement member in recordedMembers.EnumerateArray())
                members[member.GetProperty("keyPath")[0].GetString()!] = new JsonObject { ["after"] = JsonNode.Parse(member.GetProperty("after").GetRawText()) };
        var report = new JsonObject();
        var pages = new JsonArray();
        foreach (JsonElement file in recorded.GetProperty("files").EnumerateArray())
        {
            string path = file.GetProperty("path").GetString()!;
            byte[] before = Bytes(file.GetProperty("before"))!;
            string sha = Plantoir.Core.Models.PreviewReportStep.Sha256Hex(before);
            if (path == coursePrefix + "course_config.json")
            {
                report["config"] = new JsonObject { ["readSha"] = sha, ["members"] = members };
                continue;
            }
            pages.Add(new JsonObject
            {
                ["path"] = path.Substring(coursePrefix.Length), ["readSha"] = sha,
                ["from"] = 0, ["remove"] = before.Length, ["insert"] = file.GetProperty("after").GetString(),
            });
        }
        report["pages"] = pages;
        report["console"] = new JsonArray();
        return new UTF8Encoding(false).GetBytes(report.ToJsonString());
    }

    private static void LayTheAddSectionCourse(string workingFolder, JsonElement recorded)
    {
        Directory.CreateDirectory(Path.Combine(workingFolder, "courses", Course));
        File.WriteAllText(Path.Combine(workingFolder, Workspace.MarkerLauncher), "");
        WriteAt(workingFolder, "courses/ICS3U/section1/index.md", new UTF8Encoding(false).GetBytes(
            "---\ntitle: Grade 11 Introduction to Computer Science, Section 1\ncreated: 2026-08-10T14:30:00.000-0400\npublish: true\n---\n# Most Recent Class\n"));
        WriteAt(workingFolder, "courses/ICS3U/section1/All Classes/Unit 1, Day 1.md", new UTF8Encoding(false).GetBytes(
            "---\ntitle: Unit 1, Day 1\npublish: true\n---\n## Agenda\n"));
        foreach (JsonElement file in recorded.GetProperty("files").EnumerateArray())
            WriteAt(workingFolder, file.GetProperty("path").GetString()!, Bytes(file.GetProperty("before")));
    }

    /// <summary>
    /// The mac's <c>recordTheUnitWordRenameActions</c> (#899 Win-17): each
    /// moved class page at its move's <c>from</c> as the move holds it, and
    /// every other recorded file's before; a file at a move's <c>to</c> is
    /// carried by the move, never laid at the new name.
    /// </summary>
    private static void LayTheUnitWordCourse(string workingFolder, JsonElement recorded)
    {
        Directory.CreateDirectory(Path.Combine(workingFolder, "courses", Course));
        File.WriteAllText(Path.Combine(workingFolder, Workspace.MarkerLauncher), "");
        var carried = new List<string>();
        foreach (JsonElement move in recorded.GetProperty("moves").EnumerateArray())
        {
            carried.Add(move.GetProperty("to").GetString()!);
            WriteAt(workingFolder, move.GetProperty("from").GetString()!, Bytes(move.GetProperty("content")));
        }
        foreach (JsonElement file in recorded.GetProperty("files").EnumerateArray())
        {
            string path = file.GetProperty("path").GetString()!;
            if (!carried.Contains(path)) WriteAt(workingFolder, path, Bytes(file.GetProperty("before")));
        }
    }

    /// <summary>
    /// The course New Course's setup built in its staged folder (#899 Win-6):
    /// the working folder's marker and <c>courses</c>, nothing at
    /// <c>courses/ICS3U</c>, and the recorded tree's folders and files under
    /// the claim's staged name.
    /// </summary>
    private static void LayTheStagedCourse(string workingFolder, JsonElement recorded, string stagingName)
    {
        string courses = Path.Combine(workingFolder, "courses");
        Directory.CreateDirectory(courses);
        File.WriteAllText(Path.Combine(workingFolder, Workspace.MarkerLauncher), "");
        string staged = Path.Combine(courses, stagingName);
        JsonElement tree = recorded.GetProperty("trees")[0];
        Directory.CreateDirectory(staged);
        foreach (JsonElement folder in tree.GetProperty("folders").EnumerateArray())
            Directory.CreateDirectory(Path.Combine(staged, folder.GetString()!));
        foreach (JsonProperty file in tree.GetProperty("files").EnumerateObject())
        {
            string full = Path.Combine(staged, file.Name.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllBytes(full, new UTF8Encoding(false).GetBytes(file.Value.GetString()!));
        }
    }

    private static void LaySettingsCourseFolders(string course)
    {
        foreach (string folder in new[] { "section1/All Classes", "section1/Tasks", "Concepts", "Curriculum", "Tasks", "Tests", "Portfolios/Tasks" })
            Directory.CreateDirectory(Path.Combine(course, folder.Replace('/', Path.DirectorySeparatorChar)));
    }

    private static void LayTheSettingsCourse(string workingFolder, JsonElement recorded)
    {
        LaySettingsCourseFolders(Path.Combine(workingFolder, "courses", Course));
        foreach (JsonElement file in recorded.GetProperty("files").EnumerateArray())
            WriteAt(workingFolder, file.GetProperty("path").GetString()!, Bytes(file.GetProperty("before")));
        File.WriteAllText(Path.Combine(workingFolder, Workspace.MarkerLauncher), "");
    }

    /// <summary>
    /// The mac's <c>UndoActionStepsTests.renameCourse</c>, the course both
    /// Rename folder steps were recorded on (#899 W8b-15b), laid from the two
    /// recorded steps themselves: each folder a step moves at its <c>from</c>,
    /// as its listing holds it; every other file of either step from its
    /// before (a page a move carries is named at its new place, so it is laid
    /// by its folder's listing instead); and the settings as recorded before.
    /// </summary>
    private static void LayTheRenameCourse(string workingFolder)
    {
        Directory.CreateDirectory(Path.Combine(workingFolder, "courses", Course));
        File.WriteAllText(Path.Combine(workingFolder, Workspace.MarkerLauncher), "");
        foreach (string name in new[] { "renameFolder", "renameFolderPerSection" })
        {
            JsonElement step = Recorded(name);
            var movedTo = new List<string>();
            foreach (JsonElement moved in step.GetProperty("folderMoves").EnumerateArray())
            {
                string from = moved.GetProperty("from").GetString()!;
                movedTo.Add(moved.GetProperty("to").GetString()!);
                Directory.CreateDirectory(UndoDoor.FullPath(workingFolder, from));
                foreach (JsonElement folder in moved.GetProperty("folders").EnumerateArray())
                    Directory.CreateDirectory(UndoDoor.FullPath(workingFolder, from + "/" + folder.GetString()));
                foreach (JsonProperty file in moved.GetProperty("files").EnumerateObject())
                    WriteAt(workingFolder, from + "/" + file.Name, new UTF8Encoding(false).GetBytes(file.Value.GetString()!));
            }
            foreach (JsonElement file in step.GetProperty("files").EnumerateArray())
            {
                string path = file.GetProperty("path").GetString()!;
                bool carried = false;
                foreach (string to in movedTo)
                {
                    if (UndoOp.PartInside(to, path) is not null) carried = true;
                }
                if (!carried) WriteAt(workingFolder, path, Bytes(file.GetProperty("before")));
            }
        }
    }

    /// <summary>
    /// The course Rename Course moves (#899 Win-26), laid from the recorded
    /// step's own folder move: each folder and file its listing holds, at
    /// its <c>from</c>, so the listing Windows reads is the one recorded.
    /// </summary>
    private static void LayTheMovedCourse(string workingFolder, JsonElement recorded)
    {
        Directory.CreateDirectory(Path.Combine(workingFolder, "courses"));
        File.WriteAllText(Path.Combine(workingFolder, Workspace.MarkerLauncher), "");
        foreach (JsonElement moved in recorded.GetProperty("folderMoves").EnumerateArray())
        {
            string from = moved.GetProperty("from").GetString()!;
            Directory.CreateDirectory(UndoDoor.FullPath(workingFolder, from));
            foreach (JsonElement folder in moved.GetProperty("folders").EnumerateArray())
                Directory.CreateDirectory(UndoDoor.FullPath(workingFolder, from + "/" + folder.GetString()));
            foreach (JsonProperty file in moved.GetProperty("files").EnumerateObject())
                WriteAt(workingFolder, from + "/" + file.Name, new UTF8Encoding(false).GetBytes(file.Value.GetString()!));
        }
    }

    /// <summary>
    /// Why the replay does not compare the value of a recorded external whose
    /// before is the mac's <c>{plist, script}</c> (#899 Win-29): Windows' place
    /// holds <c>{xml, job}</c>, and both carry the token
    /// <c>TaskScheduling.Schedule</c> draws fresh for each setting (a GUID the
    /// plist does not hold), the definition the machine's user too, so no value
    /// rebuilt from the plist can equal Windows' byte for byte.
    /// </summary>
    internal const string MacScheduleValueSkipped =
        "the mac's {plist, script} value is not compared: Windows' {xml, job} carries the fresh token TaskScheduling.Schedule draws for each setting, which the plist does not hold";

    /// <summary>A schedule a recorded mac plist names: its course, section and moment.</summary>
    internal sealed record MacSchedule(string Course, int Section, DateTimeOffset When, IReadOnlyList<string> To);

    /// <summary>
    /// The schedule a recorded external names when it is a scheduled publish
    /// in the mac's <c>{plist, script}</c> form, read from the plist's own
    /// arguments (<c>--scheduled-section</c> folder, course, section) and
    /// <c>PLANTOIR_SCHEDULED_FOR</c>; null for any other external.
    /// </summary>
    internal static MacSchedule? MacScheduleOf(JsonElement external) =>
        MacScheduleIn(external, "before") ?? MacScheduleIn(external, "after");

    /// <summary>
    /// The schedule one side (<c>before</c> or <c>after</c>) of a recorded
    /// external holds in the mac's <c>{plist, script}</c> form, or null (#949
    /// S6c: a set's after, a cancel's before, a replace's both).
    /// </summary>
    internal static MacSchedule? MacScheduleIn(JsonElement external, string side)
    {
        string target = external.GetProperty("target").GetString()!;
        if (!target.StartsWith(UndoScheduledDeployPlaces.Family, StringComparison.Ordinal)) return null;
        if (!external.TryGetProperty(side, out JsonElement before) || before.ValueKind != JsonValueKind.Object) return null;
        var keys = new List<string>();
        foreach (JsonProperty member in before.EnumerateObject()) keys.Add(member.Name);
        keys.Sort(StringComparer.Ordinal);
        if (!keys.SequenceEqual(new[] { "plist", "script" })) return null;

        byte[] plist = Convert.FromBase64String(before.GetProperty("plist").GetString()!);
        var settings = new System.Xml.XmlReaderSettings { DtdProcessing = System.Xml.DtdProcessing.Ignore };
        using var reader = System.Xml.XmlReader.Create(new MemoryStream(plist), settings);
        var document = System.Xml.Linq.XDocument.Load(reader);
        var strings = new List<string>();
        foreach (System.Xml.Linq.XElement element in document.Descendants("string")) strings.Add(element.Value);
        int sectionArgument = strings.IndexOf("--scheduled-section");
        string? moment = null;
        string promisedTo = "[]";
        foreach (System.Xml.Linq.XElement key in document.Descendants("key"))
        {
            if (key.Value == "PLANTOIR_SCHEDULED_FOR" && key.ElementsAfterSelf().FirstOrDefault() is { } value) moment = value.Value;
            if (key.Value == "PLANTOIR_SCHEDULED_TO" && key.ElementsAfterSelf().FirstOrDefault() is { } to) promisedTo = to.Value;
        }
        var promised = new List<string>();
        foreach (JsonElement destination in JsonDocument.Parse(promisedTo).RootElement.EnumerateArray()) promised.Add(destination.GetString()!);
        if (sectionArgument < 0 || sectionArgument + 3 >= strings.Count || moment is null)
            throw new InvalidOperationException($"{target}: the recorded plist names no section or no moment");
        // The mac's order is `--scheduled-section <folder> <CODE> <N>`: a
        // folder that is not one says the order changed (review LOW 1).
        if (!strings[sectionArgument + 1].StartsWith('/'))
            throw new InvalidOperationException($"{target}: the recorded plist's --scheduled-section is not followed by a folder: {strings[sectionArgument + 1]}");
        return new MacSchedule(strings[sectionArgument + 2], int.Parse(strings[sectionArgument + 3], System.Globalization.CultureInfo.InvariantCulture),
            DateTimeOffset.Parse(moment, System.Globalization.CultureInfo.InvariantCulture), promised);
    }

    /// <summary>
    /// Lays, on the stand-in scheduler, each schedule the recorded step's
    /// externals name in the mac's form, as Windows holds it: a task by the
    /// working folder's own name, its job, and a definition from Windows' own
    /// builder whose program is there (Task Scheduler's reader trusts only that).
    /// Returns, by its target, each value as laid, read whole through Windows'
    /// own place (token and user included): what Windows must record as the
    /// op's before, and what Undo must put back (review M1).
    /// </summary>
    internal static Dictionary<string, string> LayTheSchedules(FakeScheduler scheduler, string workingFolder, JsonElement recorded)
    {
        var laid = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!recorded.TryGetProperty("externals", out JsonElement externals)) return laid;
        // The program a task names must be there, or its definition is cannot
        // tell (Win-25 fix round 2); a task the step itself sets names it too.
        string program = Path.Combine(scheduler.Directory, "Plantoir.exe");
        File.WriteAllBytes(program, []);
        TaskScheduling.RunnerExecutableForTests = program;
        foreach (JsonElement external in externals.EnumerateArray())
        {
            // Only what stands before the step is laid: a set's after is the step's own.
            if (MacScheduleIn(external, "before") is not { } schedule) continue;
            string name = scheduler.AddNew(workingFolder, schedule.Course, schedule.Section, schedule.When);
            // In Task Scheduler's own form when the stand-in gives it back so (#949 S6c).
            string definition = TaskScheduling.TaskXml(program, name, schedule.When.LocalDateTime);
            scheduler.Definitions[name] = scheduler.Normalises is { } normalise ? normalise(name, definition) : definition;
            string target = UndoScheduledDeployPlaces.Family + name;
            UndoExternalReading reading = new UndoScheduledDeployPlaces().Read(target);
            if (reading.Value?.Spelled() is not { } spelled)
                throw new InvalidOperationException($"{target}: the schedule laid cannot be read back");
            laid[target] = spelled;
        }
        return laid;
    }

    /// <summary>
    /// After an Undo of the step, each schedule laid is held again on the
    /// stand-in byte for byte as laid; after a Redo, none is (review M1).
    /// </summary>
    internal static void TheSchedulesAre(string where, IReadOnlyDictionary<string, string> laid, bool heldAsLaid,
                                         IReadOnlyDictionary<string, string>? made = null)
    {
        // After an Undo, what was laid stands and a schedule the step set is
        // gone; after the action or a Redo, what the step set stands (#949 S6c:
        // byte for byte as Task Scheduler gave it back) and the rest is gone.
        IReadOnlyDictionary<string, string> standing = heldAsLaid ? laid : made ?? new Dictionary<string, string>();
        var targets = new List<string>(laid.Keys);
        if (made is not null)
        {
            foreach (string target in made.Keys)
            {
                if (!targets.Contains(target)) targets.Add(target);
            }
        }
        foreach (string target in targets)
        {
            UndoExternalReading reading = new UndoScheduledDeployPlaces().Read(target);
            if (!standing.TryGetValue(target, out string? spelled))
            {
                Assert.True(reading.NotSet, $"{where}: {target} is still set ({(reading.CannotTell ? "cannot tell" : "holding a value")})");
                continue;
            }
            byte[]? have = reading.Value?.Spelled() is { } now ? Encoding.UTF8.GetBytes(now) : null;
            SameBytes(where, target, heldAsLaid ? "schedule after the Undo" : "schedule the step set", Encoding.UTF8.GetBytes(spelled), have);
        }
    }

    /// <summary>
    /// The ONE match of a recorded external op with the Windows step's
    /// (#899 Win-29), used by the step replay and the trace replay. One whose
    /// recorded before is the mac's <c>{plist, script}</c> must be Windows'
    /// task for the same course and section in this working folder, its after
    /// compared byte for byte, its before byte for byte with the value
    /// <see cref="LayTheSchedules"/> laid (<paramref name="laid"/>); only the
    /// comparison with the mac's own bytes is skipped, by name: the returned
    /// sentence says which and why. Any other external is compared whole, its
    /// target and both sides byte for byte, and null is returned.
    /// </summary>
    internal static string? MatchTheExternal(string stepName, JsonElement recorded, JsonObject windows, string workingFolder,
                                             IReadOnlyDictionary<string, string> laid, Dictionary<string, string>? made = null)
    {
        string recordedTarget = recorded.GetProperty("target").GetString()!;
        string windowsTarget = (string)windows["target"]!;
        MacSchedule? schedule = MacScheduleOf(recorded);
        MacSchedule? standing = MacScheduleIn(recorded, "before");
        MacSchedule? setTo = MacScheduleIn(recorded, "after");
        string wantTarget = schedule is null
            ? recordedTarget
            : UndoScheduledDeployPlaces.Family + TaskScheduling.NameFor(schedule.Course, schedule.Section, workingFolder);
        SameBytes(stepName, recordedTarget, "target", Encoding.UTF8.GetBytes(wantTarget), Encoding.UTF8.GetBytes(windowsTarget));
        foreach (string side in new[] { "before", "after" })
        {
            if (standing is not null && side == "before")
            {
                Assert.True(windows[side] is JsonObject, $"{stepName}: {recordedTarget}: Windows' op holds no before");
                if (!laid.TryGetValue(wantTarget, out string? asLaid))
                    throw new InvalidOperationException($"{stepName}: {recordedTarget}: no schedule was laid for {wantTarget}");
                // Both spelled by the same serializer, as the op is written.
                SameBytes(stepName, recordedTarget, side, Encoding.UTF8.GetBytes(JsonNode.Parse(asLaid)!.ToJsonString()),
                          Encoding.UTF8.GetBytes(windows[side]!.ToJsonString()));
                continue;
            }
            // A schedule the step sets (#949 S6c): Windows' own value for its
            // own job (file-formats.json -> undoJournal.opKinds.external), so
            // its after is what Task Scheduler and the job file hold just
            // after the action, read through Windows' own place, byte for
            // byte; and its job is the recorded one's course, section, moment
            // and destinations.
            if (setTo is not null && side == "after")
            {
                Assert.True(windows[side] is JsonObject, $"{stepName}: {recordedTarget}: Windows' op holds no after");
                UndoExternalReading now = new UndoScheduledDeployPlaces().Read(wantTarget);
                if (now.Value?.Spelled() is not { } readBack)
                    throw new InvalidOperationException($"{stepName}: {recordedTarget}: {wantTarget} cannot be read back after the action");
                SameBytes(stepName, recordedTarget, "after, as Task Scheduler gives it back", Encoding.UTF8.GetBytes(JsonNode.Parse(readBack)!.ToJsonString()),
                          Encoding.UTF8.GetBytes(windows[side]!.ToJsonString()));
                TheJobIs(stepName, recordedTarget, windows[side]!.AsObject(), wantTarget, workingFolder, setTo);
                if (made is not null) made[wantTarget] = readBack;
                continue;
            }
            // Both sides spelled by the same serializer, so only the values
            // themselves can differ; never trimmed or normalised.
            byte[]? want = recorded.TryGetProperty(side, out JsonElement value) ? Encoding.UTF8.GetBytes(JsonNode.Parse(value.GetRawText())!.ToJsonString()) : null;
            byte[]? have = windows[side] is { } held ? Encoding.UTF8.GetBytes(held.ToJsonString()) : null;
            SameBytes(stepName, recordedTarget, side, want, have);
        }
        return schedule is null ? null : $"{recordedTarget}: {MacScheduleValueSkipped}";
    }

    /// <summary>
    /// The job a set's Windows value holds is the recorded schedule's (#949
    /// S6c): its task name, working folder, course, section, moment and the
    /// destinations it promises, and the definition carries the job's token.
    /// </summary>
    private static void TheJobIs(string stepName, string recordedTarget, JsonObject value, string wantTarget, string workingFolder, MacSchedule schedule)
    {
        string where = $"{stepName}: {recordedTarget}'s after";
        Assert.True(value["job"] is not null, $"{where} holds no job");
        JsonObject job = JsonNode.Parse(Convert.FromBase64String((string)value["job"]!))!.AsObject();
        Assert.Equal(wantTarget[UndoScheduledDeployPlaces.Family.Length..], (string?)job["taskName"]);
        Assert.Equal(workingFolder, (string?)job["workingFolder"]);
        Assert.Equal(schedule.Course, (string?)job["course"]);
        Assert.Equal(schedule.Section, (int?)job["section"]);
        Assert.Equal(schedule.When, DateTimeOffset.Parse((string)job["scheduledFor"]!, System.Globalization.CultureInfo.InvariantCulture));
        var promised = new List<string>();
        foreach (JsonNode? destination in job["promised"]!.AsArray()) promised.Add((string)destination!);
        Assert.True(schedule.To.SequenceEqual(promised), $"{where} promises {string.Join(", ", promised)}");
        byte[] definition = Convert.FromBase64String((string)value["xml"]!);
        using var definitionReader = new StreamReader(new MemoryStream(definition), Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        string text = definitionReader.ReadToEnd();
        Assert.Contains(TaskScheduling.TokenArgument + " " + (string)job["token"]!, text);
    }

    /// <summary>The destination a recorded plist's <c>PLANTOIR_SCHEDULED_TO</c> names, as the sheet promises it.</summary>
    private static CourseConfiguration.DeployDestination DestinationNamed(string described) => described switch
    {
        "Netlify" => new CourseConfiguration.DeployDestination("netlify", ""),
        "Cloudflare Pages" => new CourseConfiguration.DeployDestination("cloudflare_pages", ""),
        _ => new CourseConfiguration.DeployDestination("local_folder", described),
    };

    /// <summary>
    /// The sheet's Schedule Deploy and the sidebar's Cancel Scheduled Deploy
    /// (#949 S6c), on the workspace's list and door, with what the mac's
    /// recording gave its own: ICS3U section 1, the recorded moment and
    /// destinations.
    /// </summary>
    private static string RunTheDeployForLater(string stepName, AssistWorkspace workspace)
    {
        JsonElement recorded = Recorded(stepName);
        string action = recorded.GetProperty("action").GetString()!;
        JsonElement external = recorded.GetProperty("externals")[0];
        if (stepName == "cancelScheduledDeploy")
        {
            MacSchedule cancelled = MacScheduleIn(external, "before")!;
            return TaskScheduling.CancelScheduledDeployAsAStep(workspace.FolderPath, cancelled.Course, cancelled.Section,
                workspace.NewUndoStep(action, cancelled.Course, cancelled.Section, madeBy: "menu")) ?? "cancelled";
        }
        MacSchedule schedule = MacScheduleIn(external, "after")!;
        var promised = new List<CourseConfiguration.DeployDestination>();
        foreach (string described in schedule.To) promised.Add(DestinationNamed(described));
        return TaskScheduling.ScheduleDeployAsAStep(workspace.FolderPath, schedule.Course, schedule.Section, schedule.When.LocalDateTime, promised,
            workspace.NewUndoStep(action, schedule.Course, schedule.Section, madeBy: "sheet")) ?? "set";
    }

    /// <summary>A section that can be deployed: its course, its settings, the launcher's marker and the deploy script.</summary>
    private static void LayTheDeployableSection(string workingFolder)
    {
        string course = Path.Combine(workingFolder, "courses", Course);
        Directory.CreateDirectory(Path.Combine(course, "section1"));
        File.WriteAllText(Path.Combine(course, "course_config.json"),
            "{\"course_code\":\"ICS3U\",\"course_name\":\"Introduction to Computer Science\",\"num_sections\":1,\"section_numbers\":[1],\"deploy_target\":\"netlify\",\"per_section_folders\":[\"All Classes\"],\"per_section_files\":[]}");
        File.WriteAllText(Path.Combine(course, "section1", "index.md"), "# Section 1\n");
        File.WriteAllText(Path.Combine(workingFolder, Workspace.MarkerLauncher), "");
        File.WriteAllText(Path.Combine(workingFolder, "deploy.ps1"), "# stub");
    }

    /// <summary>Two values byte for byte; a difference names the op's target and each side's first differing byte.</summary>
    internal static void SameBytes(string stepName, string target, string side, byte[]? want, byte[]? have)
    {
        if (want is null && have is null) return;
        if (want is null || have is null)
            throw new InvalidOperationException($"{stepName}: {target}'s {side} is {(want is null ? "present in Windows' op only" : "absent from Windows' op")}");
        int length = Math.Min(want.Length, have.Length);
        int at = 0;
        while (at < length && want[at] == have[at]) at++;
        if (at == length && want.Length == have.Length) return;
        string Byte(byte[] bytes) => at < bytes.Length ? "0x" + bytes[at].ToString("X2") : "(end)";
        throw new InvalidOperationException(
            $"{stepName}: {target}'s {side} differs at byte {at}: recorded {Byte(want)}, Windows {Byte(have)}");
    }

    /// <summary>
    /// The mac's <c>AssistFixture.makeSectionNeedingReDating</c>: the course
    /// with no class but the recorded step's own (from its before), and the
    /// section's remembered dates 2026-09-08 and 2026-09-10 from
    /// "timetable.xlsx, block H": <c>rememberTimetable</c>'s recorded before
    /// with its dates the fixture's two, in the mac's own form.
    /// </summary>
    private static void LayTheSectionNeedingReDating(string workingFolder, JsonElement recorded)
    {
        string course = Path.Combine(workingFolder, "courses", Course);
        Directory.CreateDirectory(Path.Combine(course, "section1", "All Classes"));
        Directory.CreateDirectory(Path.Combine(course, "Concepts"));
        File.WriteAllText(Path.Combine(course, "course_config.json"),
            "{\"course_code\":\"ICS3U\",\"course_name\":\"Introduction to Computer Science\",\"num_sections\":1,\"section_numbers\":[1],\"per_section_folders\":[\"All Classes\"],\"per_section_files\":[]}");
        File.WriteAllText(Path.Combine(workingFolder, Workspace.MarkerLauncher), "");
        JsonElement timetable = Recorded("rememberTimetable").GetProperty("files")[0];
        string remembered = timetable.GetProperty("before").GetString()!;
        Assert.Contains("\"source\" : \"timetable.xlsx, block H\"", remembered);
        string twoDates = System.Text.RegularExpressions.Regex.Replace(remembered, "\"dates\" : \\[[^\\]]*\\]",
            "\"dates\" : [\n    \"2026-09-08\",\n    \"2026-09-10\"\n  ]");
        Assert.NotEqual(remembered, twoDates);
        WriteAt(workingFolder, timetable.GetProperty("path").GetString()!, new UTF8Encoding(false).GetBytes(twoDates));
        foreach (JsonElement file in recorded.GetProperty("files").EnumerateArray())
            WriteAt(workingFolder, file.GetProperty("path").GetString()!, Bytes(file.GetProperty("before")));
    }

    /// <summary>
    /// The mac's <c>UndoActionStepsTests.morning</c> (the contract's ordinary
    /// morning, <c>todaysClassOnTheFrontPage</c>): four classes, today's
    /// (2026-09-30) published, and the front page as the recorded step's
    /// before, showing yesterday's.
    /// </summary>
    private static void LayTheMorning(string workingFolder, JsonElement recorded)
    {
        string course = Path.Combine(workingFolder, "courses", Course);
        Directory.CreateDirectory(Path.Combine(course, "section1", "All Classes"));
        File.WriteAllText(Path.Combine(course, "course_config.json"),
            "{\"course_code\":\"ICS3U\",\"course_name\":\"Introduction to Computer Science\",\"num_sections\":1,\"section_numbers\":[1],\"per_section_folders\":[\"All Classes\"],\"per_section_files\":[]}");
        File.WriteAllText(Path.Combine(workingFolder, Workspace.MarkerLauncher), "");
        (string Title, string Created, string Publish)[] classes =
        [
            ("Unit 2, Day 3", "2026-09-28T07:00:00.000-0400", "true"),
            ("Unit 2, Day 4", "2026-09-29T07:00:00.000-0400", "true"),
            ("Unit 2, Day 5", "2026-09-30T07:00:00.000-0400", "true"),
            ("Unit 2, Day 6", "2026-10-01T07:00:00.000-0400", "false"),
        ];
        foreach (var (title, created, publish) in classes)
            WriteAt(workingFolder, $"courses/ICS3U/section1/All Classes/{title}.md",
                    new UTF8Encoding(false).GetBytes($"---\ntitle: {title}\npublish: {publish}\ncreated: {created}\n---\n"));
        foreach (JsonElement file in recorded.GetProperty("files").EnumerateArray())
            WriteAt(workingFolder, file.GetProperty("path").GetString()!, Bytes(file.GetProperty("before")));
    }

    private static void WriteAt(string workingFolder, string relative, byte[]? bytes)
    {
        string full = UndoDoor.FullPath(workingFolder, relative);
        if (bytes is null)
        {
            if (File.Exists(full)) File.Delete(full);
            return;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllBytes(full, bytes);
    }

    /// <summary>The surface a recorded <c>madeBy</c> names.</summary>
    internal static AssistSurface SurfaceFor(string madeBy) => madeBy switch
    {
        "menu" => AssistSurface.Menu,
        // A sheet's step is made by the sheet, never by the workspace's
        // surface; the workspace only lends it its list and door.
        "sheet" => AssistSurface.Menu,
        // The New Course wizard's step is made by the wizard; as a sheet's,
        // the workspace only lends it its list and door (#899 Win-6).
        "wizard" => AssistSurface.Menu,
        "builtInAssistant" => AssistSurface.LocalWindow,
        "outsideAssistant" => AssistSurface.Outside,
        _ => throw new InvalidOperationException($"No Windows surface makes a step as “{madeBy}”."),
    };

    /// <summary>
    /// Runs the REAL Windows action of a converted step with the arguments
    /// the mac's <c>UndoActionStepsTests.recordEveryAction</c> gave its own,
    /// through the tool every Windows surface reaches it by. Returns what it
    /// answered.
    /// </summary>
    internal static string Run(string stepName, AssistWorkspace workspace)
    {
        // Course Settings' How I Teach row is a sheet's action, not a tool: it
        // is pressed as the window presses it, on the workspace's list and door.
        // New Course lands the course the wizard's setup built in its staged
        // folder (#899 Win-6), the mac's NewCourseCreator.land, on the
        // workspace's list and door.
        if (stepName == "newCourse")
        {
            string courses = Path.Combine(workspace.FolderPath, "courses");
            Plantoir.Core.Scripting.NewCourseCreator.Land(Path.Combine(courses, Plantoir.Core.Models.ReferenceStaging.StagingName(Course)),
                Course, courses, "newCourse", workspace.UndoList, workspace.UndoDoorOfATest);
            return "landed";
        }
        // The shelf's group changes, given what the mac's recording was given,
        // on the workspace's list and door (#827).
        if (ReferenceGroupSteps.Contains(stepName))
        {
            string courses = Path.Combine(workspace.FolderPath, "courses");
            const string group = "g-0000c0de";
            var course = new ReferenceShelf.Entry("ICS3U-2025", "ICS3U", 2025);
            return stepName switch
            {
                "newReferenceGroup" => ReferenceShelfStore.MakeGroup("Department shares", courses, null, workspace.UndoList, workspace.UndoDoorOfATest, "g-00000ae1").Refusal,
                "renameReferenceGroup" => ReferenceShelfStore.RenameGroup(new ReferenceShelf.Place.Made(group), "Shared with me", courses, workspace.UndoList, workspace.UndoDoorOfATest),
                "moveToReferenceGroup" => ReferenceShelfStore.Move(course, new ReferenceShelf.Place.Made(group), [course], courses, workspace.UndoList, workspace.UndoDoorOfATest),
                "removeReferenceGroup" => CourseArchiver.RemoveReferenceGroup(group, [], courses, workspace.UndoList, workspace.UndoDoorOfATest).Refusal,
                _ => ReferenceShelfStore.StartAgain(courses, new DateTime(2026, 9, 8, 7, 0, 0), workspace.UndoList, workspace.UndoDoorOfATest).Refusal,
            } ?? "done";
        }
        // A reference course made in the wizard: its own preparation and
        // finish, with the files setup would write put into the staged folder
        // between them, as the mac's recordTheReferenceCourseActions does (#823).
        if (stepName == "newCourseForReference")
        {
            ReferenceCreation.Prepared prepared = ReferenceCreation.Prepare(new Newtonsoft.Json.Linq.JObject
            {
                ["course_code"] = Course,
                ["course_name"] = "Introduction to Computer Science",
                ["section_numbers"] = new Newtonsoft.Json.Linq.JArray(1),
                ["num_sections"] = 1,
            }, 2026, Path.Combine(workspace.FolderPath, "courses"), [], [], "g-0000c0de");
            LayAFile(prepared.Staging, "section1/index.md", "# Section 1\n");
            LayAFile(prepared.Staging, "Concepts/Loops.md", "A loop repeats work.\n");
            LayAFile(prepared.Staging, "Concepts/Variables.md", "---\ntitle: Variables\n---\nA ready-made page.\n");
            return ReferenceCreation.Finish(prepared, setupSucceeded: true, wasStopped: false,
                transcript: $"{ReferenceCreation.PagesInstalledMarker}: 1 page", undo: workspace.UndoList, door: workspace.UndoDoorOfATest).FolderName;
        }
        // Keep a Copy for Reference is the sheet's Keep, at the mac's moment.
        if (stepName == "keepACopyForReference")
        {
            string courses = Path.Combine(workspace.FolderPath, "courses");
            string folder = Path.Combine(courses, Course);
            var live = new Course(Course, folder, CourseConfiguration.Load(Path.Combine(folder, "course_config.json")));
            return ReferenceCopier.KeepACopy(live, "ICS3U-2025", 2025, courses, null, default, workspace.UndoList, workspace.UndoDoorOfATest,
                moment: new DateTime(2025, 9, 1, 8, 0, 0)).FolderName;
        }
        // Each of the two courses the mac's one import landed is replayed by
        // itself here, since a trace holds one step; the two of them in ONE
        // import are OneImportOfTwoCoursesIsTheTwoRecordedStepsInOrder.
        if (stepName == "importForReference") return ImportFromLastYear(workspace, "ICS3U");
        if (stepName == "importForReferenceSecondCourse") return ImportFromLastYear(workspace, "ICS4U");
        // Install Example Course lands the example its setup copied into the
        // example claim's staged folder under the code the run named (#899
        // Win-12), the mac's installExampleCourse.
        if (stepName == "installExampleCourse")
        {
            string courses = Path.Combine(workspace.FolderPath, "courses");
            Plantoir.Core.Scripting.NewCourseCreator.Land(Path.Combine(courses, Plantoir.Core.Models.ReferenceStaging.StagingName(ExampleClaim)),
                ExampleCourse, courses, "installExampleCourse", workspace.UndoList, workspace.UndoDoorOfATest);
            return "landed";
        }
        // Copy a Page is the sheet's Copy, given the page, the folder and the
        // linked pages the mac's recordTheCopyAPageActions was given, on the
        // workspace's list and door (#899 Win-15).
        if (stepName == "copyAPage")
        {
            string courses = Path.Combine(workspace.FolderPath, "courses");
            var source = new Course("ICS4U-2025", Path.Combine(courses, "ICS4U-2025"),
                CourseConfiguration.Load(Path.Combine(courses, "ICS4U-2025", "course_config.json")));
            var destination = new Course("ICS4U", Path.Combine(courses, "ICS4U"),
                CourseConfiguration.Load(Path.Combine(courses, "ICS4U", "course_config.json")));
            var request = new CoursePageCopy.Request(source, destination, "Concepts/Recursion.md", "Concepts", true);
            var outcome = CoursePageCopy.Copy(CoursePageCopy.MakePlan(request), request, new CoursePageCopy.Session(_ => "B.zip"),
                null, workspace.UndoList, workspace.UndoDoorOfATest);
            return $"pages {outcome.PagesCreated.Count}, pictures {outcome.MediaCreated.Count}";
        }
        // Add Section is the sheet's Add, section 2 at the mac's recorded
        // moment, on the workspace's list and door (#899 Win-16).
        if (stepName == "addSection")
        {
            string folder = Path.Combine(workspace.FolderPath, "courses", Course);
            var course = new Course(Course, folder, CourseConfiguration.Load(Path.Combine(folder, "course_config.json")));
            SectionAdder.AddSection(2, course, "2026-09-08T07:00:00.000-0400", workspace.UndoList, workspace.UndoDoorOfATest);
            return "added";
        }
        // Adding the figure add-ons is the pass every trigger runs, with
        // stand-ins for the carried add-ons pinned to their own bytes, as the
        // mac's recordTheFigureAddOnsActions gave its own (#899 Win-21).
        if (stepName == "addFigureAddOns")
        {
            var (addOns, carried) = ObsidianFigureAddOnsTests.FakeAddOns(Path.Combine(workspace.FolderPath, "figure-add-ons"), mismatched: false);
            var results = ObsidianFigureAddOns.Install(addOns, Path.Combine(workspace.FolderPath, "courses", "MPM2D"), carried, null,
                workspace.UndoList, workspace.UndoDoorOfATest);
            var said = new List<string>();
            foreach (var result in results) said.Add(result.AddOn.Id + " " + result.Outcome.ContractName);
            return string.Join(", ", said);
        }
        // One press of the Site Health sheet's repair, the Media folder and
        // section 1's front page both missing, as the mac's
        // recordTheSiteHealthActions pressed it (#899 Win-22).
        if (stepName == "repairSiteHealth")
        {
            string folder = Path.Combine(workspace.FolderPath, "courses", Course);
            var course = new Course(Course, folder, CourseConfiguration.Load(Path.Combine(folder, "course_config.json")));
            var findings = new[]
            {
                new SiteHealthFinding("mediaFolderMissing", "", "", true, Course, 1),
                new SiteHealthFinding("sectionIndexMissing", "", "", true, Course, 1),
            };
            var said = new List<string>();
            foreach (var (_, result) in SiteHealthRepair.Repair(findings, course, workspace.UndoList, workspace.UndoDoorOfATest))
                said.Add(result.ToString());
            return string.Join(", ", said);
        }
        // A preview's report lands as one step (#899 Win-18): the report the
        // mac's build would have written for the recorded step, each member's
        // after and each page's after as a splice of its whole before, landed
        // by the maker recorded, on the workspace's list and door.
        if (stepName is "preview" or "previewDatedAndQuoted")
        {
            string folder = Path.Combine(workspace.FolderPath, "courses", Course);
            var course = new Course(Course, folder, CourseConfiguration.Load(Path.Combine(folder, "course_config.json")));
            JsonElement recorded = Recorded(stepName);
            byte[] report = PreviewReportFromTheRecording(recorded);
            PreviewReportLanding landed = PreviewReportStep.Land(report, PreviewReportStep.Sha256Hex(report), course,
                new Plantoir.Core.Undo.UndoStepMaker(recorded.GetProperty("madeBy").GetString()!, PreviewReportStep.ActionKey),
                workspace.UndoList, workspace.UndoDoorOfATest);
            return landed.Made ? "landed" : "not landed " + landed.Said;
        }
        // The unit-word rename is the sheet's Rename, Unit to Module, on the
        // workspace's list and door (#899 Win-17).
        if (stepName == "renameUnitWord")
        {
            string courses = Path.Combine(workspace.FolderPath, "courses");
            string folder = Path.Combine(courses, Course);
            var course = new Course(Course, folder, CourseConfiguration.Load(Path.Combine(folder, "course_config.json")));
            UnitWordRenamePlan plan = UnitWordRenamer.Plan("Unit", "Module", UnitWordRenamer.Facts(course));
            UnitWordRenameOutcome outcome = UnitWordRenamer.Rename(plan, course, courses, workspace.UndoList, workspace.UndoDoorOfATest);
            return $"pages {outcome.PagesRenamed}, links {outcome.LinksRewritten}";
        }
        if (stepName == "startHowITeachPage")
        {
            var (outcome, page, problem) = HowITeachSettingsRow.Press(Path.Combine(workspace.FolderPath, "courses", Course), Course,
                betweenTheLookAndTheWrite: null, workspace.UndoList, workspace.UndoDoorOfATest);
            return $"{outcome} {page} {problem}";
        }
        // Show on Front Page is the sheet's button, pressed on the mac's
        // morning for the day it was asked (2026-09-30), on the offer made then.
        if (stepName == "showTodaysClassOnTheFrontPage")
        {
            var morning = new DateOnly(2026, 9, 30);
            var offer = workspace.TodaysClassOffer(Course, 1, morning)
                        ?? throw new InvalidOperationException("the morning offers no class for the front page");
            return workspace.ShowTodaysClass(Course, 1, morning, offer).ToString();
        }
        // Not Today is the same sheet's other button, answered on the mac's
        // morning for the class it offered (the mac's NotToday(day:classTitle:)
        // is given them directly too).
        if (stepName == "notTodayOnTheFrontPage")
        {
            string offered = Path.Combine(workspace.FolderPath, "courses", Course, "section1", "All Classes", "Unit 2, Day 5.md");
            return workspace.DeclineTodaysClass(Course, 1, new DateOnly(2026, 9, 30),
                new TodaysClassOnTheFrontPage.Offering("Unit 2, Day 5", "Unit 2, Day 4", offered)).ToString();
        }
        // The question at Deploy, answered with Unit 1, Day 3 left ticked at
        // its date, at the mac's moment, on the workspace's list and door.
        if (stepName == "keepClassesDatedLater")
        {
            string courseDirectory = Path.Combine(workspace.FolderPath, "courses", Course);
            string page = Path.Combine(courseDirectory, "section1", "All Classes", "Unit 1, Day 3.md");
            var ticked = new ClassesDatedLater.Page(ClassesDatedLater.PlaceOf(courseDirectory, page), "Unit 1, Day 3", new DateOnly(2026, 9, 14), true);
            return LaterClassesKept.KeepAtDeploy(workspace.FolderPath, Course, courseDirectory, 1, [ticked],
                new DateTime(2026, 9, 8, 11, 0, 0, DateTimeKind.Utc), new UndoStepMaker("sheet", "keepClassesDatedLater"),
                workspace.UndoList, workspace.UndoDoorOfATest).ToString();
        }
        // The links checklist's answered record, written with the values the
        // mac's LinksChecklistAnswered(offered:leftUnticked:) is given, at its
        // moment, on the workspace's list and door: the one file of
        // Dismiss (#991), and the record of the press's one step after its pages.
        if (stepName is "answerTheLinksChecklist" or "dismissHiddenPagesLine")
        {
            string courseDirectory = Path.Combine(workspace.FolderPath, "courses", Course);
            return LinksChecklist.WriteAnswered(workspace.FolderPath, Course, courseDirectory, 1,
                [stepName == LinksChecklist.DismissedActionKey ? "section1/All Classes/Unit 1, Day 2" : "section1/All Classes/Unit 1, Day 2.md"], [],
                new DateTime(2026, 9, 8, 11, 0, 0, DateTimeKind.Utc), new UndoStepMaker("sheet", stepName), workspace.UndoList, workspace.UndoDoorOfATest).ToString();
        }
        // Set School Year is the sheet's write, given the year and the day
        // the mac's SetSchoolYearSheet.write(2025, to:on:) was given, on the
        // workspace's list and door (#899 W8-11).
        // Save of Course Settings is the sheet's Save, given the edits the
        // mac's recording made (the first Marks tick, Tests, and the sidebar
        // hiding Media alone), on the workspace's list and door (#899 W8-12).
        // Add folder is Course Settings' + as it writes it (#986): the name in
        // the shared folders and the folder made, in one step, at the mac's
        // moment, with the bundled template and the course's curriculum pages,
        // on the workspace's list and door.
        if (stepName == "addFolder")
        {
            string courseDirectory = Path.Combine(workspace.FolderPath, "courses", Course);
            var configuration = CourseConfiguration.Load(Path.Combine(courseDirectory, "course_config.json"));
            string templatePath = Path.Combine(ContractLoader.RepositoryRoot, "support", Path.Combine(FolderScaffold.TemplatePathInSupport));
            var course = new Plantoir.Core.Models.Course(Course, courseDirectory, configuration);
            CourseConfiguration asOpened = configuration.ACopy();
            SettingsAutosave.Change? added = null;
            var page = new SettingsAutosave(() => configuration.Values, () => configuration.LastReadOrWritten(),
                change => { added = change; return Task.FromResult(new SettingsAutosave.Attempt(SettingsAutosave.Outcome.Done)); }, _ => { });
            configuration.SharedFolders = configuration.SharedFolders.Append("Labs").ToList();
            page.AlsoMakes(new SettingsAutosave.FolderToMake("Labs", FolderScope.Shared, FolderScaffold.ReadTemplate(templatePath),
                () => FolderScaffold.CurriculumPageNames(asOpened, courseDirectory), "2026-09-08T07:00:00.000-0400"));
            page.ValuesChanged();
            var report = Task.Run(() => CourseConfiguration.WriteOneChangeAsync(course, added!, workspace.UndoList, workspace.UndoDoorOfATest))
                .GetAwaiter().GetResult();
            return "folders created " + report.FoldersMade.Single().Made.FoldersCreated;
        }
        // Rename folder is the sheet's Rename, given the folder, the new name
        // and the scope the mac's CourseSettingsView.renameFolder was given,
        // with the settings change the sheet passes in, on the workspace's
        // list and door (#899 W8b-15b).
        if (stepName is "renameFolder" or "renameFolderPerSection")
        {
            string courseDirectory = Path.Combine(workspace.FolderPath, "courses", Course);
            string configPath = Path.Combine(courseDirectory, "course_config.json");
            var configuration = CourseConfiguration.Load(configPath);
            (string oldName, string newName, FolderScope scope) = stepName == "renameFolder"
                ? ("Concepts", "Ideas", FolderScope.Shared)
                : ("Tasks", "Assessments", FolderScope.PerSection);
            var settings = SpecialFolderRenamer.RenamingTheSettings(configuration, configPath, oldName, newName, scope, courseDirectory);
            return SpecialFolderRenamer.Rename(oldName, newName, scope, courseDirectory, configuration.SectionNumbers, settings,
                finishing: false, workspace.UndoList, workspace.UndoDoorOfATest).Message;
        }
        // Rename Course is the menu's Rename, given the code the mac's
        // CourseRenamer.rename was given, on the workspace's list and door
        // (#899 Win-26).
        if (stepName is "scheduleDeploy" or "scheduleDeployReplacing" or "cancelScheduledDeploy")
            return RunTheDeployForLater(stepName, workspace);
        if (stepName is "renameCourse" or "renameCourseWithASchedule")
        {
            string courseDirectory = Path.Combine(workspace.FolderPath, "courses", Course);
            var course = new Plantoir.Core.Models.Course(Course, courseDirectory,
                CourseConfiguration.Load(Path.Combine(courseDirectory, "course_config.json")));
            return CourseRenamer.Rename(course, "ICS4U", Path.Combine(workspace.FolderPath, "courses"), new[] { Course },
                workspace.UndoList, workspace.UndoDoorOfATest).NewCode;
        }
        if (stepName == "saveCourseSettings")
        {
            string courseDirectory = Path.Combine(workspace.FolderPath, "courses", Course);
            var course = new Plantoir.Core.Models.Course(Course, courseDirectory,
                CourseConfiguration.Load(Path.Combine(courseDirectory, "course_config.json")));
            course.Configuration.GradedFolders = ["Tests"];
            course.Configuration.HiddenItems = ["Media"];
            CourseConfiguration.SaveCourseSettings(course, workspace.UndoList, workspace.UndoDoorOfATest);
            return "saved";
        }
        if (stepName == "setSchoolYear")
        {
            string courseDirectory = Path.Combine(workspace.FolderPath, "courses", Course);
            var course = new Plantoir.Core.Models.Course(Course, courseDirectory,
                CourseConfiguration.Load(Path.Combine(courseDirectory, "course_config.json")));
            return ReferenceCourseUpkeep.WriteSchoolYear(course, 2025, new DateOnly(2026, 11, 20),
                workspace.UndoList, workspace.UndoDoorOfATest) ?? "filed";
        }
        var tools = new PlantoirTools(workspace);
        // The MCP server always hands a tool a progress (the SDK's own when the
        // client asked for none), so the replay does too: null is no caller's.
        var progress = new Progress<ProgressNotificationValue>(_ => { });
        CallToolResult answered = stepName switch
        {
            "publishPages" => tools.PublishPages(Course, 1, progress, pages: ["Unit 1, Day 2"], preview: false).GetAwaiter().GetResult(),
            "hidePages" => tools.UnpublishPages(Course, 1, progress, pages: ["Unit 1, Day 1"], preview: false).GetAwaiter().GetResult(),
            "publishPagesAWholeUnit" => tools.PublishPages(Course, 1, progress, pages: ["Unit 1"], preview: false).GetAwaiter().GetResult(),
            "publishClassForADate" => tools.PublishClassOn(Course, 1, "2026-09-10", progress, CancellationToken.None, preview: false).GetAwaiter().GetResult(),
            "addNextClass" => tools.AddNextClass(Course, 1),
            "addNextClassInANewUnit" => tools.AddNextClass(Course, 1, unit: "next"),
            "addClasses" => tools.AddClasses(Course, 1, unit: 2, howMany: 2),
            "addCurriculumMentions" => tools.AddCurriculumMentions(Course, 1, page: "Loops", codes: "A1.1"),
            "rememberTimetable" => tools.RememberTimetable(Course, 1, "2026-09-08; 2026-09-10; 2026-09-14"),
            "reDateClasses" => tools.ReDateClasses(Course, 1).GetAwaiter().GetResult(),
            "rollOverKeepingTheWebsite" => RollOverKeepingTheWebsite(tools, workspace),
            "rollOverOntoANewWebsite" => RollOverOntoANewWebsite(tools, workspace),
            "writeHowITeach" => tools.WriteHowITeach(Course, "I start every class with a question."),
            "getReadyForTheStartOfTheYear" => tools.PrepareForStartOfYear(Course, 1, workspace.PlanStartOfYear(Course, 1).Code),
            "makeRoomForClasses" => tools.MakeRoomForClasses(Course, 1, unit: 1, atDay: 2),
            "duplicateClass" => tools.AddNextClass(Course, 1, duplicate: "Unit 1, Day 1"),
            "duplicateAsTheNextClass" => tools.DuplicateAsTheNextClassFromTheMenu(Course, 1, "section1/All Classes/Unit 1, Day 1.md", planning: false),
            _ => throw new InvalidOperationException($"{stepName}: no Windows action is converted for it yet"),
        };
        return string.Join("\n", answered.Content.OfType<TextContentBlock>().Select(block => block.Text));
    }

    /// <summary>
    /// The built-in assistant's rollover keeping last year's website, its
    /// kept names stamped at the recorded moment (2026-09-08 07:00, the
    /// contract's <c>previous-2026-09-08_070000</c>).
    /// </summary>
    private static CallToolResult RollOverKeepingTheWebsite(PlantoirTools tools, AssistWorkspace workspace)
    {
        workspace.MomentOfTheRollover = new DateTime(2026, 9, 8, 7, 0, 0);
        return tools.ReDateClasses(Course, 1, website: "same", rollover: "yes").GetAwaiter().GetResult();
    }

    /// <summary>
    /// The built-in assistant's rollover onto a new website (#949 S7b2a), at
    /// the recorded moment: its website record released in the same step.
    /// </summary>
    private static CallToolResult RollOverOntoANewWebsite(PlantoirTools tools, AssistWorkspace workspace)
    {
        workspace.MomentOfTheRollover = new DateTime(2026, 9, 8, 7, 0, 0);
        return tools.ReDateClasses(Course, 1, website: "new", rollover: "yes").GetAwaiter().GetResult();
    }

    /// <summary>
    /// The held steps whose Windows action exists and runs on this fixture:
    /// each is run, the way <see cref="Run"/> runs a converted one, with the
    /// mac's arguments, so a held row is proven to fall short for its named
    /// reason (it writes its files and leaves no step of its own), never by a
    /// guard that can only throw.
    /// </summary>
    /// <remarks>Empty since #899 W7b2-2 converted Duplicate Class, its last row; kept for the next held step that runs here.</remarks>
    internal static readonly IReadOnlyList<string> HeldButRunnable = [];

    /// <summary>Runs the REAL Windows action of a held step that has one here (<see cref="HeldButRunnable"/>), with the mac's arguments.</summary>
    internal static string RunHeld(string stepName, AssistWorkspace workspace)
    {
        var tools = new PlantoirTools(workspace);
        CallToolResult answered = stepName switch
        {
            _ => throw new InvalidOperationException($"{stepName}: not a held step this fixture can run"),
        };
        return string.Join("\n", answered.Content.OfType<TextContentBlock>().Select(block => block.Text));
    }

    /// <summary>The action keys of every begin line in a list folder, oldest first.</summary>
    internal static List<string> BeginKeys(string journalFolder)
    {
        var keys = new List<string>();
        if (!Directory.Exists(journalFolder)) return keys;
        foreach (string segment in Directory.EnumerateFiles(journalFolder, "journal-*.jsonl").Order(StringComparer.Ordinal))
        {
            foreach (string line in File.ReadAllLines(segment))
            {
                if (JsonNode.Parse(line) is JsonObject read && (string?)read["event"] == "begin")
                    keys.Add((string?)read["step"]?["action"]?["key"] ?? "");
            }
        }
        return keys;
    }

    /// <summary>The newest begin line in a list folder, or null.</summary>
    internal static JsonObject? NewestBegin(string journalFolder)
    {
        JsonObject? last = null;
        if (!Directory.Exists(journalFolder)) return null;
        foreach (string segment in Directory.EnumerateFiles(journalFolder, "journal-*.jsonl").Order(StringComparer.Ordinal))
        {
            foreach (string line in File.ReadAllLines(segment))
            {
                if (JsonNode.Parse(line) is JsonObject read && (string?)read["event"] == "begin") last = read;
            }
        }
        return last;
    }

    /// <summary>
    /// Every file under <paramref name="folder"/> but the list's own
    /// (<paramref name="listFolder"/>), each as its relative path and its
    /// hash, sorted: two equal answers mean nothing was written, a backup
    /// included (#899 W7b2-10, review 1 L3).
    /// </summary>
    internal static List<string> EveryFileBut(string folder, string listFolder)
    {
        var files = new List<string>();
        string list = Path.GetFullPath(listFolder) + Path.DirectorySeparatorChar;
        foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
        {
            if (Path.GetFullPath(file).StartsWith(list, StringComparison.OrdinalIgnoreCase)) continue;
            files.Add(Path.GetRelativePath(folder, file).Replace('\\', '/') + " " + UndoCheck.Sha(File.ReadAllBytes(file)));
        }
        files.Sort(StringComparer.Ordinal);
        return files;
    }

    /// <summary>How many begin lines a list folder holds.</summary>
    internal static int Begins(string journalFolder)
    {
        int count = 0;
        if (!Directory.Exists(journalFolder)) return 0;
        foreach (string segment in Directory.EnumerateFiles(journalFolder, "journal-*.jsonl"))
        {
            foreach (string line in File.ReadAllLines(segment))
            {
                if (JsonNode.Parse(line) is JsonObject read && (string?)read["event"] == "begin") count++;
            }
        }
        return count;
    }
}

/// <summary>
/// #899 W7b1, item 0: each converted Windows action, run on the mac's
/// fixture with the mac's arguments and surface, leaves ONE new begin line
/// that is the recorded step's: its key, its <c>madeBy</c> word, its files in
/// the recorded order, its op kinds, its recomputes, and each file's after.
/// A recorded step whose Windows action is not converted yet is held by name
/// in <see cref="NamedGapLedger.UndoActionStepsOnWindows"/> and must still
/// fail.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class UndoActionStepsOnWindowsTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-undo-steps-on-windows-");

    // ---- Computed properties ---------------------------------------------------------

    private string Folder => Path.Combine(_root, "wf");
    private string ListFolder => Path.Combine(_root, "state", "undo");

    // ---- Functions -------------------------------------------------------------------

    /// <summary>A reference course's pages are locked: every lock goes before the folder does.</summary>
    public void Dispose() => ReferenceFixtures.Remove(_root);

    public static IEnumerable<object[]> RecordedSteps() =>
        WindowsActionsOnTheMacFixture.EveryRecordedStep().Select(step => new object[] { step.GetProperty("name").GetString()! });

    /// <summary>Every step held open by name is one the contract still records.</summary>
    [Fact]
    public void EveryHeldStepIsStillInTheContract() =>
        NamedGapLedger.StillNamed(NamedGapLedger.UndoActionStepsOnWindows, RecordedSteps().Select(row => (string)row[0]));

    /// <summary>A step is converted or held, never both.</summary>
    [Fact]
    public void NoConvertedStepIsHeld()
    {
        foreach (string name in WindowsActionsOnTheMacFixture.Converted)
            Assert.Null(NamedGapLedger.Holding(NamedGapLedger.UndoActionStepsOnWindows, name));
        foreach (string name in WindowsActionsOnTheMacFixture.HeldButRunnable)
            Assert.True(NamedGapLedger.Holding(NamedGapLedger.UndoActionStepsOnWindows, name) is not null, $"{name} is run as held and is not held");
    }

    /// <summary>The fixture's pages are the mac's wherever a recorded step names one: never a page this class made up.</summary>
    [Fact]
    public void TheFixtureIsTheMacsWhereverARecordedStepNamesAFile()
    {
        int checkedFiles = 0;
        foreach ((string path, string text) in WindowsActionsOnTheMacFixture.MacSection())
        {
            foreach (string name in new[] { "publishPages", "hidePages", "publishPagesAWholeUnit", "makeRoomForClasses", "addCurriculumMentions" })
            {
                foreach (JsonElement file in WindowsActionsOnTheMacFixture.Recorded(name).GetProperty("files").EnumerateArray())
                {
                    if (file.GetProperty("path").GetString() != path) continue;
                    Assert.True(file.GetProperty("before").GetString() == text, $"{name}: {path}'s before is not the fixture's");
                    checkedFiles++;
                }
            }
        }
        Assert.True(checkedFiles >= 6, $"only {checkedFiles} of the fixture's files are checked against a recorded before");
    }

    /// <summary>
    /// Curriculum mentions on a page that cannot be written (read-only): the
    /// step is refused before anything changes, said as "Nothing was
    /// changed.", the page and what to do (<c>anAssistantsOtherChanges</c>,
    /// ruling 222.15), no step on the list, the page as it was.
    /// </summary>
    [Fact]
    public void CurriculumMentionsOnAPageThatCannotBeWrittenChangeNothing()
    {
        JsonElement recorded = WindowsActionsOnTheMacFixture.Recorded("addCurriculumMentions");
        WindowsActionsOnTheMacFixture.Lay(Folder, recorded);
        string page = UndoDoor.FullPath(Folder, recorded.GetProperty("files")[0].GetProperty("path").GetString()!);
        byte[] before = File.ReadAllBytes(page);
        File.SetAttributes(page, FileAttributes.ReadOnly);
        try
        {
            var workspace = new AssistWorkspace(Folder, new FakeLauncher())
            {
                Surface = AssistSurface.Outside,
                UndoList = new UndoForThisProcess(ListFolder, null),
            };
            string answered = WindowsActionsOnTheMacFixture.Run("addCurriculumMentions", workspace);

            var rule = ContractLoader.LoadJson("shared-rules.json")["undo"]!["savesOfSeveralPages"]!;
            Assert.Equal(rule["anAssistantsOtherChanges"]!["openings"]!["addCurriculumMentions"] + " "
                + rule["aPageLockedOrReadOnly"]!["asAnAssistant"]!["aPage"]!["readOnly"]!["windows"]!.ToString().Replace("{page}", "Loops"), answered);
            Assert.Equal(before, File.ReadAllBytes(page));
            // The door's refused step is begun and closed "failed": never applied, never offered.
            Assert.Empty(WindowsActionsOnTheMacFixture.AppliedBegins(ListFolder));
        }
        finally { File.SetAttributes(page, FileAttributes.Normal); }
    }

    /// <summary>
    /// Curriculum mentions stopped by a full disk, at the page or at the Undo
    /// list: the opening, that the disk is full and to ask again (rulings 222.1
    /// and 222.15). MUST FAIL with "Nothing was changed: …" back.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CurriculumMentionsOnAFullDiskSaySo(bool atTheList)
    {
        JsonElement recorded = WindowsActionsOnTheMacFixture.Recorded("addCurriculumMentions");
        WindowsActionsOnTheMacFixture.Lay(Folder, recorded);
        string page = UndoDoor.FullPath(Folder, recorded.GetProperty("files")[0].GetProperty("path").GetString()!);
        byte[] before = File.ReadAllBytes(page);
        var workspace = new AssistWorkspace(Folder, new FakeLauncher())
        {
            Surface = AssistSurface.Outside,
            UndoList = new UndoForThisProcess(ListFolder, null),
            UndoSeams = atTheList
                ? new UndoSeams { AsTheBeginIsWritten = () => throw new IOException("what Windows says", unchecked((int)0x80070070)) }
                : new UndoSeams { StagingWriteFailsAt = index => index == 0 },
        };

        string answered = WindowsActionsOnTheMacFixture.Run("addCurriculumMentions", workspace);

        var rule = ContractLoader.LoadJson("shared-rules.json")["undo"]!["savesOfSeveralPages"]!;
        Assert.Equal(rule["anAssistantsOtherChanges"]!["openings"]!["addCurriculumMentions"] + " " + rule["aFullDisk"]!["asAnAssistant"]!["windows"], answered);
        Assert.Equal(before, File.ReadAllBytes(page));
    }

    /// <summary>
    /// Review 1, MEDIUM 2: curriculum mentions left part way (another program
    /// writes into the page as it is saved, and putting it back fails) answer
    /// the part-way sentence naming the kept file, never "That couldn’t be read".
    /// </summary>
    [Fact]
    public void CurriculumMentionsLeftPartWayAreSaidAsPartWay()
    {
        JsonElement recorded = WindowsActionsOnTheMacFixture.Recorded("addCurriculumMentions");
        WindowsActionsOnTheMacFixture.Lay(Folder, recorded);
        string page = UndoDoor.FullPath(Folder, recorded.GetProperty("files")[0].GetProperty("path").GetString()!);
        var workspace = new AssistWorkspace(Folder, new FakeLauncher())
        {
            Surface = AssistSurface.Outside,
            UndoList = new UndoForThisProcess(ListFolder, null),
            UndoSeams = new UndoSeams
            {
                BetweenKeepingAndRenaming = (_, fullPath) =>
                {
                    using var inPlace = new FileStream(fullPath, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
                    byte[] edit = Encoding.UTF8.GetBytes("written by hand\n");
                    inPlace.Write(edit);
                    inPlace.SetLength(edit.Length);
                },
                PutBackFailsAt = index => index == 0,
            },
        };

        string answered = WindowsActionsOnTheMacFixture.Run("addCurriculumMentions", workspace);

        Assert.StartsWith(AssistWording.PublishStoppedPartWay("the curriculum mentions", ""), answered);
        string kept = Assert.Single(Directory.GetFiles(Path.GetDirectoryName(page)!, "." + Path.GetFileName(page) + ".plantoir-undo-*-orig"));
        Assert.Contains(Path.GetFileName(kept), answered, StringComparison.Ordinal);
        Assert.DoesNotContain("couldn’t be read", answered, StringComparison.Ordinal);
    }

    /// <summary>
    /// The one helper both replays match an external with (#899 Win-29): a
    /// scheduled publish recorded in the mac's <c>{plist, script}</c> form,
    /// here section 2 at the recorded moment, is matched with the task
    /// Windows' place holds for that section in this working folder, laid by
    /// the helper on the stand-in; its before is skipped by name, and the
    /// task of another section is refused by its target.
    /// </summary>
    [Fact]
    public void TheMacsScheduleIsMatchedWithWindowsOwnTaskAndOnlyItsValueIsSkipped()
    {
        JsonElement recordedOne = WindowsActionsOnTheMacFixture.Recorded("renameCourseWithASchedule").GetProperty("externals")[0];
        string plist = Encoding.UTF8.GetString(Convert.FromBase64String(recordedOne.GetProperty("before").GetProperty("plist").GetString()!));
        string sectionTwo = plist.Replace("ICS3U.section1.", "ICS3U.section2.", StringComparison.Ordinal)
                                 .Replace("<string>ICS3U</string>\n\t\t<string>1</string>", "<string>ICS3U</string>\n\t\t<string>2</string>", StringComparison.Ordinal);
        Assert.NotEqual(plist, sectionTwo);
        var recordedStep = new JsonObject
        {
            ["externals"] = new JsonArray(new JsonObject
            {
                ["target"] = "scheduledDeploy:ca.russellgordon.Plantoir.deploy.ICS3U.section2.cf9ea590",
                ["before"] = new JsonObject
                {
                    ["plist"] = Convert.ToBase64String(Encoding.UTF8.GetBytes(sectionTwo)),
                    ["script"] = recordedOne.GetProperty("before").GetProperty("script").GetString(),
                },
            }),
        };
        JsonElement step = JsonDocument.Parse(recordedStep.ToJsonString()).RootElement;
        JsonElement recorded = step.GetProperty("externals")[0];

        WindowsActionsOnTheMacFixture.MacSchedule? schedule = WindowsActionsOnTheMacFixture.MacScheduleOf(recorded);
        Assert.NotNull(schedule);
        Assert.Equal(("ICS3U", 2, new DateTimeOffset(2099, 9, 8, 11, 0, 0, TimeSpan.Zero)), (schedule.Course, schedule.Section, schedule.When));

        Directory.CreateDirectory(Folder);
        using var scheduler = new FakeScheduler(_root);
        Dictionary<string, string> laid = WindowsActionsOnTheMacFixture.LayTheSchedules(scheduler, Folder, step);
        string name = TaskScheduling.NameFor("ICS3U", 2, Folder);
        UndoExternalReading reading = new UndoScheduledDeployPlaces().Read(UndoScheduledDeployPlaces.Family + name);
        Assert.False(reading.CannotTell);
        Assert.NotNull(reading.Value);
        var windows = new JsonObject
        {
            ["kind"] = UndoOp.External,
            ["target"] = UndoScheduledDeployPlaces.Family + name,
            ["before"] = JsonNode.Parse(reading.Value!.Spelled()!),
        };

        string? skipped = WindowsActionsOnTheMacFixture.MatchTheExternal("section 2", recorded, windows, Folder, laid);
        Assert.Equal(recorded.GetProperty("target").GetString() + ": " + WindowsActionsOnTheMacFixture.MacScheduleValueSkipped, skipped);

        windows["target"] = UndoScheduledDeployPlaces.Family + TaskScheduling.NameFor("ICS3U", 1, Folder);
        var refused = Assert.Throws<InvalidOperationException>(() => WindowsActionsOnTheMacFixture.MatchTheExternal("section 2", recorded, windows, Folder, laid));
        Assert.Contains(recorded.GetProperty("target").GetString()! + "'s target differs at byte", refused.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// Any other external is compared whole, byte for byte (#899 Win-29): a
    /// scheduled publish already in Windows' <c>{xml, job}</c> form, or
    /// another family, is never skipped, and a value one line end apart fails
    /// naming the target and each side's first differing byte.
    /// </summary>
    [Fact]
    public void AnyOtherExternalIsComparedWholeByteForByte()
    {
        foreach (string target in new[] { "scheduledDeploy:Plantoir deploy ICS3U section 1 0000abcd", "preference:showToday" })
        {
            JsonElement recorded = JsonDocument.Parse(new JsonObject
            {
                ["target"] = target,
                ["before"] = new JsonObject { ["xml"] = "<Task/>\n", ["job"] = "{}" },
            }.ToJsonString()).RootElement;
            var same = new JsonObject { ["kind"] = UndoOp.External, ["target"] = target, ["before"] = new JsonObject { ["xml"] = "<Task/>\n", ["job"] = "{}" } };
            Assert.Null(WindowsActionsOnTheMacFixture.MatchTheExternal("whole", recorded, same, Folder, new Dictionary<string, string>()));

            var trimmed = new JsonObject { ["kind"] = UndoOp.External, ["target"] = target, ["before"] = new JsonObject { ["xml"] = "<Task/>", ["job"] = "{}" } };
            var refused = Assert.Throws<InvalidOperationException>(() => WindowsActionsOnTheMacFixture.MatchTheExternal("whole", recorded, trimmed, Folder, new Dictionary<string, string>()));
            Assert.Contains(target + "'s before differs at byte ", refused.Message, StringComparison.Ordinal);
            Assert.EndsWith(": recorded 0x5C, Windows 0x22", refused.Message, StringComparison.Ordinal);
        }
    }

    [Theory]
    [MemberData(nameof(RecordedSteps))]
    public void TheWindowsActionLeavesTheRecordedStep(string name)
    {
        if (NamedGapLedger.Holding(NamedGapLedger.UndoActionStepsOnWindows, name) is { } held)
        {
            if (WindowsActionsOnTheMacFixture.HeldButRunnable.Contains(name))
                NamedGapLedger.HeldCaseStillStopsAtItsGap(held, () => HeldStillWritesWithoutItsStep(name), "wrote its files with no step of its own");
            else
                NamedGapLedger.HeldCaseStillStopsAtItsGap(held, () => MakeAndMatch(name), "no Windows action is converted for it yet");
            return;
        }
        MakeAndMatch(name);
    }

    /// <summary>
    /// A held step whose Windows action exists here: run it on the mac's
    /// fixture with the mac's arguments. It falls short for the reason the
    /// ledger names only when it CHANGED one of the recorded step's files and
    /// left no begin line under the recorded key. An action that changed
    /// nothing fails for another reason (a real failure); one that now makes
    /// the recorded step returns, which the ledger reads as the gap closing.
    /// </summary>
    private void HeldStillWritesWithoutItsStep(string name)
    {
        JsonElement recorded = WindowsActionsOnTheMacFixture.Recorded(name);
        WindowsActionsOnTheMacFixture.Lay(Folder, recorded);
        string key = recorded.GetProperty("action").GetString()!;
        var workspace = new AssistWorkspace(Folder, new FakeLauncher())
        {
            Surface = WindowsActionsOnTheMacFixture.SurfaceFor(recorded.GetProperty("madeBy").GetString()!.Split(':')[0]),
            UndoList = new UndoForThisProcess(ListFolder, null),
        };
        int keyedBefore = WindowsActionsOnTheMacFixture.BeginKeys(ListFolder).Count(made => made == key);
        string answered = WindowsActionsOnTheMacFixture.RunHeld(name, workspace);
        if (WindowsActionsOnTheMacFixture.BeginKeys(ListFolder).Count(made => made == key) > keyedBefore) return;

        var changed = new List<string>();
        foreach (JsonElement file in recorded.GetProperty("files").EnumerateArray())
        {
            string path = file.GetProperty("path").GetString()!;
            string full = UndoDoor.FullPath(Folder, path);
            byte[]? before = WindowsActionsOnTheMacFixture.Bytes(file.GetProperty("before"));
            byte[]? now = File.Exists(full) ? File.ReadAllBytes(full) : null;
            bool same = before is null ? now is null : now is not null && before.AsSpan().SequenceEqual(now);
            if (!same) changed.Add(path);
        }
        if (changed.Count == 0)
            throw new InvalidOperationException($"{name}: the Windows action changed none of the recorded step's files: {answered}");
        throw new InvalidOperationException($"{name}: wrote its files with no step of its own ({string.Join(" | ", changed)})");
    }

    /// <summary>
    /// Import for Reference of both courses at once, as the mac's recording
    /// ran it: two steps, one for each course, in the order they landed, each
    /// the recorded one (#823).
    /// </summary>
    [Fact]
    public void OneImportOfTwoCoursesIsTheTwoRecordedStepsInOrder()
    {
        WindowsActionsOnTheMacFixture.Lay(Folder, WindowsActionsOnTheMacFixture.Recorded("importForReference"));
        var workspace = new AssistWorkspace(Folder, new FakeLauncher())
        {
            Surface = AssistSurface.Menu,
            UndoList = new UndoForThisProcess(ListFolder, null),
        };

        string answered = WindowsActionsOnTheMacFixture.ImportFromLastYear(workspace, "ICS3U", "ICS4U");

        List<JsonObject> steps = WindowsActionsOnTheMacFixture.AppliedBegins(ListFolder);
        Assert.True(steps.Count == 2, $"{steps.Count} steps: {answered}");
        string[] names = ["importForReference", "importForReferenceSecondCourse"];
        for (int index = 0; index < names.Length; index++)
            MatchTheStep(names[index], WindowsActionsOnTheMacFixture.Recorded(names[index]), steps[index]["step"]!.AsObject(), new Dictionary<string, string>());
    }

    private void MakeAndMatch(string name)
    {
        if (!WindowsActionsOnTheMacFixture.Converted.Contains(name))
            throw new InvalidOperationException($"{name}: no Windows action is converted for it yet");
        JsonElement recorded = WindowsActionsOnTheMacFixture.Recorded(name);
        WindowsActionsOnTheMacFixture.Lay(Folder, recorded);
        // A step with externals: its schedules on the stand-in scheduler, in
        // Windows' own form (#899 Win-29).
        using FakeScheduler? scheduler = recorded.TryGetProperty("externals", out _) ? new FakeScheduler(_root) : null;
        // Task Scheduler gives back its own form of a definition (#949 S6c).
        if (scheduler is not null) scheduler.Normalises = UndoDeployLaterStepTests.AsTaskSchedulerGivesItBack;
        Dictionary<string, string> laid = scheduler is not null
            ? WindowsActionsOnTheMacFixture.LayTheSchedules(scheduler, Folder, recorded)
            : new Dictionary<string, string>();
        string madeBy = recorded.GetProperty("madeBy").GetString()!;
        var workspace = new AssistWorkspace(Folder, new FakeLauncher())
        {
            Surface = WindowsActionsOnTheMacFixture.SurfaceFor(madeBy),
            UndoList = new UndoForThisProcess(ListFolder, null),
        };
        int beginsBefore = WindowsActionsOnTheMacFixture.BeginKeys(ListFolder).Count;
        string answered = WindowsActionsOnTheMacFixture.Run(name, workspace);
        // ONE new step, the recorded one: never a step of Windows' own
        // beside it (review 2, M1).
        var wantKeys = new List<string> { recorded.GetProperty("action").GetString()! };
        List<string> newKeys = WindowsActionsOnTheMacFixture.BeginKeys(ListFolder).Skip(beginsBefore).ToList();
        Assert.True(wantKeys.SequenceEqual(newKeys), $"{name}: new steps {string.Join(", ", newKeys)}: {answered}");
        MatchTheStep(name, recorded, WindowsActionsOnTheMacFixture.NewestBegin(ListFolder)!["step"]!.AsObject(), laid);
    }

    /// <summary>One step on the list, and what it left on disk, against the recorded step.</summary>
    private void MatchTheStep(string name, JsonElement recorded, JsonObject step, IReadOnlyDictionary<string, string> laid)
    {
        string madeBy = recorded.GetProperty("madeBy").GetString()!;
        bool holdsOneMore = WindowsActionsOnTheMacFixture.WindowsOwnFileInTheStep.TryGetValue(name, out var ownFile);

        Assert.Equal(recorded.GetProperty("action").GetString(), (string?)step["action"]!["key"]);
        string madeByWord = ((string)step["madeBy"]!).Split(':')[0];
        Assert.Equal(madeBy, madeByWord);

        var kinds = new List<string>();
        var paths = new List<string>();
        var recomputes = new List<string>();
        var folderMoves = new List<string>();
        var fileMoves = new List<string>();
        var externalOps = new List<JsonObject>();
        foreach (JsonNode? op in step["ops"]!.AsArray())
        {
            string kind = (string)op!["kind"]!;
            kinds.Add(kind);
            // An external names no file: matched below, by the one helper (#899 Win-29).
            if (kind == UndoOp.External)
            {
                externalOps.Add(op.AsObject());
                continue;
            }
            // A folder moved whole names no file: its from, to and listing's hash (#899 W8b-15b).
            // A file's own move names its from, to and its bytes' hash (#899 Win-17).
            // A website record the rollover sets apart is a moveApart, a file's
            // own move by its kind (#949 S7b2a).
            if (kind is UndoOp.Move or UndoOp.MoveApart && op["sha"] is not null)
            {
                fileMoves.Add(kind + " " + (string)op["from"]! + " -> " + (string)op["to"]! + " " + (string)op["sha"]!);
                continue;
            }
            if (kind == UndoOp.Move)
            {
                folderMoves.Add((string)op["from"]! + " -> " + (string)op["to"]! + " " + (string?)op["listingSha"]);
                continue;
            }
            if (kind == UndoOp.Recompute)
            {
                recomputes.Add((string)op["maintainer"]! + " " + (string)op["path"]! + " " + (long)op["section"]!);
                continue;
            }
            string path = (string)op["path"]!;
            if (!paths.Contains(path)) paths.Add(path);
        }
        var recordedPaths = new List<string>();
        foreach (JsonElement file in recorded.GetProperty("files").EnumerateArray()) recordedPaths.Add(file.GetProperty("path").GetString()!);
        if (holdsOneMore) recordedPaths.Add(ownFile.Path);
        // A step with trees: each folder made, after the files, as the mac
        // orders its createTree ops (#899 W8-13).
        if (recorded.TryGetProperty("trees", out JsonElement recordedTrees))
        {
            foreach (JsonElement tree in recordedTrees.EnumerateArray()) recordedPaths.Add(tree.GetProperty("path").GetString()!);
        }
        Assert.True(recordedPaths.SequenceEqual(paths), $"{name}: files {string.Join(" | ", paths)}");
        var recordedFolderMoves = new List<string>();
        if (recorded.TryGetProperty("folderMoves", out JsonElement recordedMoves))
        {
            foreach (JsonElement moved in recordedMoves.EnumerateArray())
                recordedFolderMoves.Add(moved.GetProperty("from").GetString() + " -> " + moved.GetProperty("to").GetString()
                                        + " " + moved.GetProperty("listingSha").GetString());
        }
        Assert.True(recordedFolderMoves.SequenceEqual(folderMoves), $"{name}: folders moved {string.Join(" | ", folderMoves)}");
        var recordedFileMoves = new List<string>();
        if (recorded.TryGetProperty("moves", out JsonElement recordedFileMoveList))
        {
            foreach (JsonElement moved in recordedFileMoveList.EnumerateArray())
            {
                bool standsApart = moved.TryGetProperty("standsApart", out JsonElement apart) && apart.ValueKind == JsonValueKind.True;
                recordedFileMoves.Add((standsApart ? UndoOp.MoveApart : UndoOp.Move) + " " + moved.GetProperty("from").GetString() + " -> " + moved.GetProperty("to").GetString()
                                      + " " + UndoCheck.Sha(new UTF8Encoding(false).GetBytes(moved.GetProperty("content").GetString()!)));
            }
        }
        Assert.True(recordedFileMoves.SequenceEqual(fileMoves), $"{name}: files moved {string.Join(" | ", fileMoves)}");
        var recordedKinds = recorded.GetProperty("ops").EnumerateArray().Select(op => op.GetString()!).ToList();
        if (holdsOneMore)
        {
            // A file's op, so after the files and before a move that
            // carries no edit (opKinds.wholeOps' order), else before the
            // first recompute.
            int firstMove = recordedKinds.IndexOf(UndoOp.Move);
            int firstTree = recordedKinds.IndexOf(UndoOp.CreateTree);
            int firstRecompute = recordedKinds.IndexOf(UndoOp.Recompute);
            int at = firstMove >= 0 ? firstMove : firstTree >= 0 ? firstTree : firstRecompute < 0 ? recordedKinds.Count : firstRecompute;
            recordedKinds.Insert(at, ownFile.Op);
        }
        Assert.True(recordedKinds.SequenceEqual(kinds), $"{name}: ops {string.Join(",", kinds)}");
        var recordedRecomputes = new List<string>();
        foreach (JsonElement recompute in recorded.GetProperty("recomputes").EnumerateArray())
            recordedRecomputes.Add(recompute.GetProperty("maintainer").GetString() + " " + recompute.GetProperty("path").GetString() + " " + recompute.GetProperty("section").GetInt64());
        Assert.True(recordedRecomputes.SequenceEqual(recomputes), $"{name}: recomputes {string.Join(" | ", recomputes)}");
        // Each external op, in the recorded order, through the one helper
        // the trace replay uses too (#899 Win-29).
        var recordedExternals = new List<JsonElement>();
        if (recorded.TryGetProperty("externals", out JsonElement externals))
        {
            foreach (JsonElement external in externals.EnumerateArray()) recordedExternals.Add(external);
        }
        Assert.True(recordedExternals.Count == externalOps.Count, $"{name}: {externalOps.Count} external ops");
        for (int index = 0; index < externalOps.Count; index++)
        {
            string? skipped = WindowsActionsOnTheMacFixture.MatchTheExternal(name, recordedExternals[index], externalOps[index], Folder, laid);
            bool macForm = WindowsActionsOnTheMacFixture.MacScheduleOf(recordedExternals[index]) is not null;
            Assert.True(macForm == (skipped is not null), $"{name}: external {index + 1}: {skipped ?? "compared whole"}");
        }
        // A step with members: each editJSON op is the recorded member, its
        // path, key path, before and after, in the recorded order (#899 W8-11).
        if (recorded.TryGetProperty("members", out JsonElement members))
        {
            var editJsonOps = new List<JsonObject>();
            foreach (JsonNode? op in step["ops"]!.AsArray())
            {
                if ((string?)op!["kind"] == UndoOp.EditJson) editJsonOps.Add(op.AsObject());
            }
            Assert.True(members.GetArrayLength() == editJsonOps.Count, $"{name}: {editJsonOps.Count} editJSON ops");
            for (int index = 0; index < editJsonOps.Count; index++)
            {
                JsonElement member = members[index];
                JsonObject op = editJsonOps[index];
                Assert.Equal(member.GetProperty("path").GetString(), (string?)op["path"]);
                Assert.True(JsonNode.DeepEquals(JsonNode.Parse(member.GetProperty("keyPath").GetRawText()), op["keyPath"]), $"{name}: keyPath {op["keyPath"]?.ToJsonString()}");
                foreach (string side in new[] { "before", "after" })
                {
                    bool recordedHasIt = member.TryGetProperty(side, out JsonElement value);
                    Assert.True(recordedHasIt == op.ContainsKey(side), $"{name}: {side} {(recordedHasIt ? "missing" : "present")}");
                    if (recordedHasIt)
                        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(value.GetRawText()), op[side]), $"{name}: {side} {op[side]?.ToJsonString()}");
                }
            }
        }

        foreach (JsonElement file in recorded.GetProperty("files").EnumerateArray())
        {
            string path = file.GetProperty("path").GetString()!;
            string full = UndoDoor.FullPath(Folder, path);
            byte[]? want = WindowsActionsOnTheMacFixture.Bytes(file.GetProperty("after"));
            byte[]? have = File.Exists(full) ? File.ReadAllBytes(full) : null;
            if (WindowsActionsOnTheMacFixture.WindowsOwnJson.TryGetValue(name, out var json))
            {
                Assert.NotNull(want);
                Assert.NotNull(have);
                Assert.False(want!.AsSpan().SequenceEqual(have), $"{name}: {path} is now the mac's bytes: the measured difference closed");
                JsonNode mac = JsonNode.Parse(want)!;
                JsonNode windows = JsonNode.Parse(have!)!;
                foreach (string member in json.SameMembers)
                    Assert.True(JsonNode.DeepEquals(mac[member], windows[member]), $"{name}: {path}'s {member} is {windows[member]?.ToJsonString()}");
                continue;
            }
            Assert.True(want is null ? have is null : have is not null && want.AsSpan().SequenceEqual(have),
                        $"{name}: {path} after is not the recorded after:\n{(have is null ? "(absent)" : Encoding.UTF8.GetString(have))}");
        }
        // Each tree made is the recorded one: its folders, and every file's
        // bytes by its path inside it (#899 W8-13).
        if (recorded.TryGetProperty("trees", out JsonElement madeTrees))
        {
            foreach (JsonElement tree in madeTrees.EnumerateArray())
            {
                string path = tree.GetProperty("path").GetString()!;
                WindowsActionsOnTheMacFixture.TheFolderMadeIsTheRecordedOne(name, name, UndoDoor.FullPath(Folder, path), tree);
            }
        }
        if (holdsOneMore)
        {
            // The one file more holds what the action wrote down: the
            // section's dates the re-date used, under Windows' own source.
            byte[] bytes = File.ReadAllBytes(UndoDoor.FullPath(Folder, ownFile.Path));
            WindowsActionsOnTheMacFixture.TheOwnFileHoldsWhatTheActionWroteDown(name, ownFile.Path, bytes);
            if (name != "addSection") Assert.Equal(1, (int)JsonNode.Parse(bytes)!["section"]!);
        }
    }
}
