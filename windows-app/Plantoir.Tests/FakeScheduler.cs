using Plantoir.Core.Assist;
using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// A stand-in for Task Scheduler AND for the folder the job files live in, so
/// a test can schedule, list, cancel and run deploys without touching the real
/// scheduler or the teacher's <c>%LOCALAPPDATA%\Plantoir\scheduled</c>.
/// </summary>
/// <remarks>
/// Process-wide (it sets <see cref="TaskScheduling.SchtasksForTests"/> and
/// <see cref="TaskScheduling.ScheduledDirectoryForTests"/>), so every class
/// that uses one belongs in the <c>SharedActivityState</c> collection, and
/// disposing it puts both back.
/// </remarks>
internal sealed class FakeScheduler : IDisposable
{
    /// <summary>Registered task names, and what "Next Run Time" says for each.</summary>
    public Dictionary<string, string> Tasks { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Every name /Delete was asked for, in order.</summary>
    public List<string> Deleted { get; } = new();

    /// <summary>Every name /Run started, in order (#1179). Nothing is run.</summary>
    public List<string> Started { get; } = new();

    /// <summary>Every /Create, as its arguments.</summary>
    public List<IReadOnlyList<string>> Created { get; } = new();

    /// <summary>The task definition each /Create /XML carried, read at the moment of the call.</summary>
    public List<string> CreatedXml { get; } = new();

    /// <summary>What the task's job file said at the moment each /Create was called.</summary>
    public List<string?> JobAtCreate { get; } = new();

    /// <summary>
    /// The definition each registered task holds, as <c>/Query /XML</c> gives
    /// it back (#899 Win-25): the text of the last <c>/Create /XML</c> file.
    /// </summary>
    public Dictionary<string, string> Definitions { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The exact bytes of each <c>/Create /XML</c> file, read at the moment of the call.</summary>
    public List<byte[]> CreatedXmlBytes { get; } = new();

    /// <summary>Every call, in order, as its first argument and the task it names (<c>/Query</c> of the whole list names none).</summary>
    public List<string> Calls { get; } = new();

    public bool DeletingFails { get; set; }

    /// <summary>Tasks whose removal is refused, by name (#899 Win-26: one schedule of several the scheduler will not let go).</summary>
    public HashSet<string> RefusesToDelete { get; } = new(StringComparer.OrdinalIgnoreCase);
    public bool CreatingFails { get; set; }

    /// <summary>Tasks whose registration is refused, by name (#949 S6 fix round: the reading accepted, the real task's registration refused).</summary>
    public HashSet<string> RefusesToCreate { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Removal refused for every task whose name starts so (#949 S6 fix round: a reading task, whose name holds a fresh guid, that will not go).</summary>
    public string? RefusesToDeleteStartingWith { get; set; }

    /// <summary>
    /// What Task Scheduler makes of a definition it registers (#949 S6b,
    /// measured on VM A 2026-12-18: elements reordered and re-indented, its
    /// own <c>RegistrationInfo</c> naming the task, defaults dropped), given the
    /// task's name and the text registered; null keeps the text as written.
    /// </summary>
    public Func<string, string, string>? Normalises { get; set; }

    public string Directory { get; }

    public FakeScheduler(string root)
    {
        Directory = Path.Combine(root, "scheduled-state");
        System.IO.Directory.CreateDirectory(Directory);
        TaskScheduling.ScheduledDirectoryForTests = Directory;
        TaskScheduling.RunnerExecutableForTests = @"C:\Program Files\Plantoir\Plantoir.exe";
        TaskScheduling.SchtasksForTests = Answer;
    }

    public void Dispose()
    {
        TaskScheduling.SchtasksForTests = null;
        TaskScheduling.ScheduledDirectoryForTests = null;
        TaskScheduling.RunnerExecutableForTests = null;
    }

    /// <summary>A task set since bundle 3: its job file names its folder.</summary>
    public string AddNew(string workingFolder, string course, int section, DateTimeOffset? when = null,
                         params string[] promised)
    {
        string name = TaskScheduling.NameFor(course, section, workingFolder);
        File.WriteAllText(TaskScheduling.JobPath(name), ScheduledRun.WriteJob(
            new ScheduledRun.Job(name, workingFolder, course, section, when ?? DateTimeOffset.Now.AddDays(1), promised)));
        Tasks[name] = "10/1/2026 6:30:00 AM";
        return name;
    }

    /// <summary>A task set before #309: the old name, and a wrapper naming its folder.</summary>
    public string AddOld(string workingFolder, string course, int section)
    {
        string name = TaskScheduling.OldNameFor(course, section);
        File.WriteAllText(TaskScheduling.WrapperScriptPath(name),
            $"$toolchainScripts = Join-Path '{workingFolder.Replace("'", "''")}' '.toolchain\\scripts'\n" +
            $"    Set-Content -LiteralPath $outcomeFile -Value @($kind, $where, '{course}', '{section}') -Encoding utf8\n");
        Tasks[name] = "10/1/2026 6:30:00 AM";
        return name;
    }

    private (int ExitCode, string Output) Answer(IReadOnlyList<string> arguments)
    {
        string name = Named(arguments);
        Calls.Add(arguments.Count > 0 ? $"{arguments[0]} {name}".TrimEnd() : "");
        if (arguments.Contains("/Create"))
        {
            Created.Add(arguments);
            int xml = arguments.ToList().IndexOf("/XML");
            string? definition = null;
            if (xml >= 0)
            {
                definition = File.ReadAllText(arguments[xml + 1]);
                CreatedXml.Add(definition);
                CreatedXmlBytes.Add(File.ReadAllBytes(arguments[xml + 1]));
            }
            string job = TaskScheduling.JobPath(name);
            JobAtCreate.Add(File.Exists(job) ? File.ReadAllText(job) : null);
            if (CreatingFails || RefusesToCreate.Contains(name)) return (1, "ERROR: Access is denied.");
            Tasks[name] = "10/1/2026 6:30:00 AM";
            if (definition is not null) Definitions[name] = Normalises is { } normalise ? normalise(name, definition) : definition;
            return (0, "SUCCESS");
        }
        if (arguments.Contains("/Delete"))
        {
            if (DeletingFails || RefusesToDelete.Contains(name)
                || (RefusesToDeleteStartingWith is { } start && name.StartsWith(start, StringComparison.Ordinal))) return (1, "ERROR: Access is denied.");
            Deleted.Add(name);
            Definitions.Remove(name);
            return Tasks.Remove(name) ? (0, "SUCCESS") : (1, "ERROR: The system cannot find the file specified.");
        }
        if (arguments.Contains("/Run"))
        {
            if (!Tasks.ContainsKey(name)) return (1, "ERROR: The system cannot find the file specified.");
            Started.Add(name);
            return (0, "SUCCESS");
        }
        if (arguments.Contains("/Query") && arguments.Contains("/XML"))
        {
            if (!Tasks.ContainsKey(name)) return (1, "ERROR: The system cannot find the file specified.");
            return Definitions.TryGetValue(name, out string? held) ? (0, held) : (0, "<Task/>");
        }
        if (arguments.Contains("/Query") && arguments.Contains("CSV"))
        {
            string csv = string.Join("\n", Tasks.Select(task => $"\"\\{task.Key}\",\"{task.Value}\",\"Ready\""));
            return (0, csv);
        }
        if (arguments.Contains("/Query"))
            return Tasks.ContainsKey(name) ? (0, "") : (1, "ERROR: The system cannot find the file specified.");
        return (1, "unexpected call");
    }

    private static string Named(IReadOnlyList<string> arguments)
    {
        int at = arguments.ToList().IndexOf("/TN");
        return at >= 0 && at + 1 < arguments.Count ? arguments[at + 1] : "";
    }

    /// <summary>A working folder with a course in it, as the run and the removal read one.</summary>
    public static string WorkingFolderWith(string root, string name, string course, string configJson)
    {
        string folder = Path.Combine(root, name);
        string courseDir = Path.Combine(folder, "courses", course);
        System.IO.Directory.CreateDirectory(courseDir);
        File.WriteAllText(Path.Combine(courseDir, "course_config.json"), configJson);
        File.WriteAllText(Path.Combine(folder, "deploy.ps1"), "# stub");
        File.WriteAllText(Path.Combine(folder, "preview.ps1"), "# stub");
        return folder;
    }
}
