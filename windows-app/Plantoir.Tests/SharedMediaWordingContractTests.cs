using System.Text;
using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.SharedMedia;

namespace Plantoir.Tests;

/// <summary>
/// <c>course-management.json</c> → <c>backups.sharedMedia.wording</c> (#912 W3):
/// every sentence the shared Media store can put in front of a teacher is the
/// contract's template by key, every placeholder filled with what the Backups list
/// shows, never a file name, a program's words or a word of the mechanism. A
/// translation of the mac's <c>SharedMediaContractTests</c> 306 to 470
/// (<c>testEveryStoreSentenceIsTheContractsWording</c>,
/// <c>testNoStoreSentenceNamesTheMachinery</c>, <c>testEveryPlaceholderIsFilled</c>,
/// <c>testNoBuiltSentenceNamesTheMechanism</c>, <c>testNoReasonIsWrittenInSwift</c>,
/// <c>testAnUnreadableNamesSentenceShowsNoFileName</c>,
/// <c>testEverySentenceNamesASmallBackupAsItsWholeTwin</c>); Back Up Now's own
/// door (<c>testBackUpNowsPlainFailureIsTheContractsWording</c>) is W9's.
/// </summary>
public sealed class SharedMediaWordingContractTests
{
    // ---- Stored properties ---------------------------------------------------------

    private const string SmallSample = "ICS3U_backup_2026-11-13_183800_assistant-section1_shared-media.zip";

    private const string WholeSample = "ICS3U_backup_2026-11-13_183800_assistant-section1.zip";

    private const string PathSample = "Media/unit 2/graph.png";

    private const int CountSample = 200000;

    private const string RawProgramWords = "zip error: C:\\Users\\x\\courses\\_backups\\ICS3U\\.writing-1.zip";

    /// <summary>The fillers for an unreadable name, which no store case says on its own.</summary>
    private static readonly string[] NotReadKeys = ["codeNotRead", "whenNotRead"];

    /// <summary>Back Up Now's own title and message (MP3), which no store case says: Back Up Now says them for a plain failure (W9, <c>CourseArchiver.AlertForAFailedBackUpNow</c>).</summary>
    private static readonly string[] BackUpNowKeys = ["backupCouldNotBeSavedTitle", "backupCouldNotBeSaved"];

    /// <summary>The Mac's own sentences (#912 night-6): "in the Finder", never said on Windows, which says the <c>OnWindows</c> twin.</summary>
    private static readonly string[] MacOnlyKeys = ["mediaFolderUnreadable"];

    /// <summary>The mac's barred words (CLAUDE.md rule 1; THE MODEL, line 4), compared word by word.</summary>
    private static readonly string[] BarredWords =
    [
        "store", "stores", "shared", "checksum", "checksums", "sha", "sha256", "json", "toolchain",
        "script", "list", "lists", "sweep", "sweeps", "zip", "unzip", "ditto", "small",
    ];

    // ---- Computed properties -------------------------------------------------------

    private static JsonObject Wording =>
        ContractLoader.LoadJson("course-management.json")["backups"]!["sharedMedia"]!["wording"]!.AsObject();

    // ---- Functions -----------------------------------------------------------------

    [Fact]
    public void EveryStoreSentenceIsTheContractsWording()
    {
        JsonObject wording = Wording;
        Assert.Equal(21, wording.Count);
        List<string> faults = [];
        foreach (KeyValuePair<string, JsonNode?> entry in wording)
        {
            string contractSentence = entry.Value!.GetValue<string>();
            string? template = SharedMediaWording.TemplateFor(entry.Key);
            if (Array.IndexOf(MacOnlyKeys, entry.Key) >= 0)
            {
                if (template is not null)
                {
                    faults.Add(entry.Key + ": the Mac's own sentence is held here");
                }
            }
            else if (template is null)
            {
                faults.Add(entry.Key + ": no template here");
            }
            else if (template != contractSentence)
            {
                faults.Add(entry.Key + ": \"" + template + "\" is not the contract's \"" + contractSentence + "\"");
            }
        }
        Assert.True(faults.Count == 0, string.Join("\n", faults));
    }

    /// <summary>
    /// "Could not be read" says what to do next (#912 pm-1; the mac's
    /// <c>testCouldNotBeReadGivesTheReasonThenTheNextStep</c>): the reason as before, a blank
    /// line, then the next step naming the same path, byte for byte.
    /// </summary>
    [Fact]
    public void CouldNotBeReadGivesTheReasonThenTheNextStep()
    {
        const string expectedTemplate =
            "\"{PATH}\" could not be read, so no backup was saved.\n\n"
            + "Wait for the working folder to finish syncing, then try again. "
            + "If it happens again, open \"{PATH}\" to check that the file is not damaged.";
        Assert.Equal(expectedTemplate, Wording["mediaUnreadable"]!.GetValue<string>());
        Assert.Equal(expectedTemplate, SharedMediaWording.MediaUnreadable);

        string sentence = SharedMediaProblem.MediaUnreadable(PathSample).Message;
        string quotedPath = "\"" + PathSample + "\"";
        Assert.Equal(2, sentence.Split(quotedPath).Length - 1);
        Assert.Equal(2, sentence.Split('\n').Length - 1);
        Assert.Equal(1, sentence.Split("\n\n").Length - 1);
        Assert.StartsWith(quotedPath + " could not be read, so no backup was saved.\n\nWait", sentence, StringComparison.Ordinal);
    }

    /// <summary>
    /// A folder inside Media that cannot be listed gets its own ending (#912 night-6w; the
    /// mac's <c>testAFolderThatCannotBeReadGetsItsOwnEnding</c>): the file's reason, a blank
    /// line, then the folder's ending in File Explorer, the same path in both places.
    /// </summary>
    [Fact]
    public void AFolderThatCannotBeReadGetsItsOwnEnding()
    {
        const string expectedTemplate =
            "\"{PATH}\" could not be read, so no backup was saved.\n\n"
            + "Wait for the working folder to finish syncing, then try again. "
            + "If it happens again, open the folder \"{PATH}\" in File Explorer to check that it can be opened.";
        Assert.Equal(expectedTemplate, Wording["mediaFolderUnreadableOnWindows"]!.GetValue<string>());
        Assert.Equal(expectedTemplate, SharedMediaWording.MediaFolderUnreadableOnWindows);

        string sentence = SharedMediaProblem.MediaFolderUnreadable("Media/unit 2").Message;
        string quotedPath = "\"Media/unit 2\"";
        Assert.Equal(2, sentence.Split(quotedPath).Length - 1);
        Assert.Equal(1, sentence.Split("in File Explorer").Length - 1);
        Assert.Equal(1, sentence.Split("\n\n").Length - 1);
        Assert.Equal(2, sentence.Split('\n').Length - 1);
        Assert.DoesNotContain("Finder", sentence, StringComparison.Ordinal);
        Assert.StartsWith(quotedPath + " could not be read, so no backup was saved.\n\nWait", sentence, StringComparison.Ordinal);
    }

    [Fact]
    public void EveryProblemsSentenceIsItsTemplateFilled()
    {
        JsonObject wording = Wording;
        HashSet<string> keysSampled = new(StringComparer.Ordinal);
        foreach ((SharedMediaProblem problem, Dictionary<string, string> values) in EveryProblemSample())
        {
            string key = ContractKey(problem.Case);
            keysSampled.Add(key);
            Assert.True(wording.ContainsKey(key), "No backups.sharedMedia.wording." + key);
            string expected = wording[key]!.GetValue<string>();
            foreach (KeyValuePair<string, string> fill in values)
            {
                expected = expected.Replace(fill.Key, fill.Value, StringComparison.Ordinal);
            }
            Assert.Equal(expected, problem.Message);
            Assert.DoesNotContain("{", problem.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("}", problem.Message, StringComparison.Ordinal);
        }
        HashSet<string> caseKeys = new(StringComparer.Ordinal);
        foreach (KeyValuePair<string, JsonNode?> entry in wording)
        {
            caseKeys.Add(entry.Key);
        }
        foreach (string key in NotReadKeys)
        {
            caseKeys.Remove(key);
        }
        foreach (string key in BackUpNowKeys)
        {
            caseKeys.Remove(key);
        }
        foreach (string key in MacOnlyKeys)
        {
            caseKeys.Remove(key);
        }
        Assert.True(caseKeys.SetEquals(keysSampled), "Every key has a case, and every case a key");
        Assert.Equal(Enum.GetValues<SharedMediaProblemCase>().Length, keysSampled.Count);
    }

    [Fact]
    public void NoSentenceNamesTheMachinery()
    {
        JsonObject wording = Wording;
        Assert.NotEmpty(wording);
        List<string> faults = [];
        foreach (KeyValuePair<string, JsonNode?> entry in wording)
        {
            string template = SharedMediaWording.TemplateFor(entry.Key) ?? entry.Value!.GetValue<string>();
            List<string> words = LowercaseWords(template);
            foreach (string barred in BarredWords)
            {
                if (words.Contains(barred))
                {
                    faults.Add(entry.Key + " says \"" + barred + "\"");
                }
            }
        }

        List<string> barredBuiltWords = new(BarredWords) { "pending" };
        string[] barredText =
        [
            SharedMediaNames.SmallBackupEnding, ".zip", SharedMediaNames.Marker, ".writing-",
            SharedMediaNames.StoreFolder, RawProgramWords,
        ];
        foreach ((SharedMediaProblem problem, _) in EveryProblemSample())
        {
            string sentence = problem.Message;
            List<string> words = LowercaseWords(sentence);
            foreach (string barred in barredBuiltWords)
            {
                if (words.Contains(barred))
                {
                    faults.Add(sentence + " says \"" + barred + "\"");
                }
            }
            foreach (string text in barredText)
            {
                if (sentence.Contains(text, StringComparison.Ordinal))
                {
                    faults.Add(sentence + " holds \"" + text + "\"");
                }
            }
        }
        Assert.True(faults.Count == 0, string.Join("\n", faults));
    }

    [Fact]
    public void ASmallBackupIsNamedAsItsWholeTwin()
    {
        BackupItem whole = BackupItem.From(WholeSample, "ICS3U")
            ?? throw new InvalidOperationException("the whole sample no longer reads as a backup");
        (string Code, string When) shown = SharedMediaWording.ShownInBackups(SmallSample);
        Assert.Equal(whole.CourseCode, shown.Code);
        Assert.Equal(whole.WhenDescription, shown.When);
        Assert.Equal(SharedMediaWording.ShownInBackups(WholeSample), shown);

        SharedMediaProblem[] forSmall =
        [
            SharedMediaProblem.NameAlreadyTaken(SmallSample),
            SharedMediaProblem.ListUnreadable(SmallSample),
            SharedMediaProblem.MediaNotPutBack(SmallSample),
        ];
        SharedMediaProblem[] forWhole =
        [
            SharedMediaProblem.NameAlreadyTaken(WholeSample),
            SharedMediaProblem.ListUnreadable(WholeSample),
            SharedMediaProblem.MediaNotPutBack(WholeSample),
        ];
        for (int index = 0; index < forSmall.Length; index++)
        {
            string sentence = forSmall[index].Message;
            Assert.Contains(whole.WhenDescription, sentence, StringComparison.Ordinal);
            Assert.DoesNotContain("shared-media", sentence, StringComparison.Ordinal);
            Assert.Equal(forWhole[index].Message, sentence);
        }
    }

    [Fact]
    public void AnUnreadableNameShowsNoFileName()
    {
        JsonObject wording = Wording;
        string codeNotRead = wording["codeNotRead"]!.GetValue<string>();
        string whenNotRead = wording["whenNotRead"]!.GetValue<string>();
        string template = wording["listUnreadable"]!.GetValue<string>();

        Assert.Equal((codeNotRead, whenNotRead), SharedMediaWording.ShownInBackups("not a backup.zip"));

        (string Name, string Code)[] cases =
        [
            ("not a backup.zip", codeNotRead),
            ("notes.zip", codeNotRead),
            ("ICS3U_backup_not-a-time_shared-media.zip", "ICS3U"),
        ];
        foreach ((string name, string code) in cases)
        {
            string sentence = SharedMediaProblem.ListUnreadable(name).Message;
            string stem = Path.GetFileNameWithoutExtension(name);
            Assert.DoesNotContain(stem, sentence, StringComparison.Ordinal);
            Assert.DoesNotContain("_backup_", sentence, StringComparison.Ordinal);
            Assert.DoesNotContain(".zip", sentence, StringComparison.Ordinal);
            string expected = template
                .Replace("{CODE}", code, StringComparison.Ordinal)
                .Replace("{WHEN}", whenNotRead, StringComparison.Ordinal);
            Assert.Equal(expected, sentence);
        }
    }

    [Fact]
    public void AProgramsWordsNeverReachTheSentence()
    {
        SharedMediaProblem[] problems =
        [
            SharedMediaProblem.CouldNotSave(RawProgramWords),
            SharedMediaProblem.CouldNotKeepForUndo(RawProgramWords),
        ];
        string[] pieces = ["zip error", "C:\\Users", "_backups", ".writing-1", RawProgramWords];
        foreach (SharedMediaProblem problem in problems)
        {
            Assert.Equal(RawProgramWords, problem.ProgramWords);
            foreach (string piece in pieces)
            {
                Assert.DoesNotContain(piece, problem.Message, StringComparison.Ordinal);
                Assert.Contains(piece, problem.ProgramWords!, StringComparison.Ordinal);
            }
        }
        Assert.Null(SharedMediaProblem.MediaUnreadable(PathSample).ProgramWords);
    }

    /// <summary>
    /// The mac's <c>testNoReasonIsWrittenInSwift</c> (412 to 427) bars a sentence
    /// handed to <c>couldNotSave("…")</c> in the store's source. Translated: no
    /// string literal in <c>Plantoir.Core/SharedMedia/*.cs</c> outside
    /// <c>SharedMediaWording.cs</c> both holds a space and ends in a full stop, so
    /// no sentence is written outside the templates, whichever case it is handed to.
    /// Comments are left out.
    /// </summary>
    [Fact]
    public void NoReasonIsWrittenInCode()
    {
        string folder = Path.Combine(WindowsApp, "Plantoir.Core", "SharedMedia");
        List<string> hits = [];
        int scanned = 0;
        foreach (string file in Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories))
        {
            if (Path.GetFileName(file) == "SharedMediaWording.cs")
            {
                continue;
            }
            scanned++;
            string[] lines = File.ReadAllLines(file);
            for (int index = 0; index < lines.Length; index++)
            {
                foreach (string literal in StringLiteralsIn(lines[index]))
                {
                    if (literal.Contains(' ') && literal.EndsWith('.'))
                    {
                        hits.Add(Path.GetFileName(file) + ":" + (index + 1) + " \"" + literal + "\"");
                    }
                }
            }
        }
        Assert.True(scanned >= 5, "scanned " + scanned + " files in " + folder);
        Assert.True(hits.Count == 0, string.Join("\n", hits));
    }

    [Fact]
    public void TheScanFindsASentenceAndSkipsAComment()
    {
        Assert.Equal(["Try again."], StringLiteralsIn("throw Fail(\"Try again.\"); // \"not this one.\""));
        Assert.Empty(StringLiteralsIn("/// <summary>\"A sentence in a comment.\"</summary>"));
        Assert.Equal(["a \"b\" c."], StringLiteralsIn("x = \"a \\\"b\\\" c.\";"));
        Assert.Equal(["/"], StringLiteralsIn("if (a == \"/\") // \"x y.\""));
    }

    // ---- Helpers -------------------------------------------------------------------

    /// <summary>Every problem case with a sample, and what fills each placeholder of its sentence.</summary>
    private static List<(SharedMediaProblem Problem, Dictionary<string, string> Values)> EveryProblemSample()
    {
        BackupItem whole = BackupItem.From(WholeSample, "ICS3U")
            ?? throw new InvalidOperationException("the whole sample no longer reads as a backup");
        Dictionary<string, string> shown = new() { ["{CODE}"] = "ICS3U", ["{WHEN}"] = whole.WhenDescription };
        Dictionary<string, string> path = new() { ["{PATH}"] = PathSample };
        Dictionary<string, string> none = [];
        return
        [
            (SharedMediaProblem.NotASmallBackupName("ICS3U 2026-11-13.zip"), none),
            (SharedMediaProblem.NameAlreadyTaken(SmallSample), shown),
            (SharedMediaProblem.MediaUnreadable(PathSample), path),
            (SharedMediaProblem.MediaFolderUnreadable("Media/unit 2"), new Dictionary<string, string> { ["{PATH}"] = "Media/unit 2" }),
            (SharedMediaProblem.MediaNameCannotBeKept(PathSample), path),
            (SharedMediaProblem.MediaChangedWhileBeingSaved(PathSample), path),
            (SharedMediaProblem.StoreCopyDidNotMatch(PathSample), path),
            (SharedMediaProblem.MediaHasTooManyEntries(CountSample), new Dictionary<string, string> { ["{COUNT}"] = CountSample.ToString("N0") }),
            (SharedMediaProblem.CouldNotSave(RawProgramWords), none),
            (SharedMediaProblem.BackupFolderUnreadable(), none),
            (SharedMediaProblem.BackupDidNotReadBack(), none),
            (SharedMediaProblem.RestoreFolderUnreadable(), none),
            (SharedMediaProblem.CouldNotMakeAFolder("Media/unit 2"), new Dictionary<string, string> { ["{PATH}"] = "Media/unit 2" }),
            (SharedMediaProblem.ListUnreadable(SmallSample), shown),
            (SharedMediaProblem.CouldNotKeepForUndo("step-1"), none),
            (SharedMediaProblem.MediaNotPutBack(SmallSample), shown),
        ];
    }

    /// <summary>The contract key a case's sentence comes from (the mac's <c>contractKey(for:)</c>).</summary>
    private static string ContractKey(SharedMediaProblemCase problemCase)
    {
        switch (problemCase)
        {
            case SharedMediaProblemCase.NotASmallBackupName: return "notASmallBackupName";
            case SharedMediaProblemCase.NameAlreadyTaken: return "nameAlreadyTaken";
            case SharedMediaProblemCase.MediaUnreadable: return "mediaUnreadable";
            case SharedMediaProblemCase.MediaFolderUnreadable: return "mediaFolderUnreadableOnWindows";
            case SharedMediaProblemCase.MediaNameCannotBeKept: return "mediaNameCannotBeKept";
            case SharedMediaProblemCase.MediaChangedWhileBeingSaved: return "mediaChangedWhileBeingSaved";
            case SharedMediaProblemCase.StoreCopyDidNotMatch: return "copyDidNotMatch";
            case SharedMediaProblemCase.MediaHasTooManyEntries: return "tooManyEntries";
            case SharedMediaProblemCase.CouldNotSave: return "couldNotSave";
            case SharedMediaProblemCase.BackupFolderUnreadable: return "backupFolderUnreadable";
            case SharedMediaProblemCase.BackupDidNotReadBack: return "backupDidNotReadBack";
            case SharedMediaProblemCase.RestoreFolderUnreadable: return "restoreFolderUnreadable";
            case SharedMediaProblemCase.CouldNotMakeAFolder: return "couldNotMakeAFolder";
            case SharedMediaProblemCase.ListUnreadable: return "listUnreadable";
            case SharedMediaProblemCase.CouldNotKeepForUndo: return "couldNotKeepForUndo";
            case SharedMediaProblemCase.MediaNotPutBack: return "mediaNotPutBack";
            default: throw new ArgumentOutOfRangeException(nameof(problemCase), problemCase, null);
        }
    }

    /// <summary>The mac's <c>lowercaseWords(in:)</c>: runs of letters and digits, lower-cased.</summary>
    private static List<string> LowercaseWords(string sentence)
    {
        List<string> words = [];
        StringBuilder current = new();
        foreach (char character in sentence.ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(character))
            {
                current.Append(character);
            }
            else
            {
                if (current.Length > 0)
                {
                    words.Add(current.ToString());
                }
                current.Clear();
            }
        }
        if (current.Length > 0)
        {
            words.Add(current.ToString());
        }
        return words;
    }

    /// <summary>
    /// The ordinary string literals on one line of C#, escapes read, stopping at a
    /// <c>//</c> comment outside a literal. A character literal (<c>'"'</c>) is stepped over.
    /// </summary>
    private static List<string> StringLiteralsIn(string line)
    {
        List<string> literals = [];
        int index = 0;
        while (index < line.Length)
        {
            char character = line[index];
            if (character == '/' && index + 1 < line.Length && line[index + 1] == '/')
            {
                break;
            }
            if (character == '\'')
            {
                int close = line.IndexOf('\'', index + (index + 1 < line.Length && line[index + 1] == '\\' ? 3 : 2));
                index = close < 0 ? line.Length : close + 1;
                continue;
            }
            if (character == '"')
            {
                StringBuilder literal = new();
                index++;
                while (index < line.Length && line[index] != '"')
                {
                    if (line[index] == '\\' && index + 1 < line.Length)
                    {
                        index++;
                    }
                    literal.Append(line[index]);
                    index++;
                }
                literals.Add(literal.ToString());
                index++;
                continue;
            }
            index++;
        }
        return literals;
    }

    private static string WindowsApp
    {
        get
        {
            DirectoryInfo? directory = new(AppContext.BaseDirectory);
            for (int step = 0; step < 10 && directory is not null; step++, directory = directory.Parent)
            {
                string candidate = Path.Combine(directory.FullName, "windows-app", "Plantoir.Core");
                if (Directory.Exists(candidate))
                {
                    return Path.Combine(directory.FullName, "windows-app");
                }
            }
            throw new DirectoryNotFoundException("Could not find windows-app/ above the test assembly.");
        }
    }
}
