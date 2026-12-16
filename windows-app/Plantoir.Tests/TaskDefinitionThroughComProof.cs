using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using Plantoir.Core.Assist;

namespace Plantoir.Tests;

/// <summary>
/// #899 Win-30 step 0, a measurement (Category Proof, in no class list): a
/// Plantoir task registered from a file, its program in a folder whose name
/// holds letters outside the console's code page, read back three ways
/// (schtasks' pipe, Task Scheduler's COM interface, the registered file), and
/// COM from a worker thread and from a window thread. Writes its findings,
/// every letter above 127 as a \u escape, to <c>C:\dev\w30-step0.txt</c>.
/// Windows only; every task it registers is removed.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class TaskDefinitionThroughComProof
{
    // ---- Stored properties ---------------------------------------------------------

    private readonly List<string> _lines = [];

    // ---- Functions -------------------------------------------------------------------

    [Fact]
    [Trait("Category", "Proof")]
    public void Step0()
    {
        if (!OperatingSystem.IsWindows()) return;
        string root = Directory.CreateTempSubdirectory("plantoir-w30-step0").FullName;
        var guard = TaskScheduling.RealSchtasksGuardForTests;
        TaskScheduling.RealSchtasksGuardForTests = null;
        try
        {
            Note("user " + Environment.UserName + ", admin role " + IsAdministrator() + ", OEM code page " + GetOEMCP() + ", thread " + Thread.CurrentThread.GetApartmentState());
            Measure(root, "polish", "\u0141ukasz W\u00f3jcik");
            Measure(root, "chinese", "\u738b\u82b3");
            Measure(root, "ascii", "Ordinary");
        }
        finally
        {
            TaskScheduling.RealSchtasksGuardForTests = guard;
            TaskScheduling.ForgetTheList();
            try { Directory.Delete(root, recursive: true); } catch { }
            File.WriteAllLines(@"C:\dev\w30-step0.txt", _lines, Encoding.ASCII);
        }
    }

    private void Measure(string root, string label, string folderName)
    {
        string program = Path.Combine(root, "Users", folderName, "AppData", "Local", "Programs", "Plantoir", "Plantoir.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(program)!);
        File.WriteAllText(program, "");
        string name = TaskScheduling.NamePrefix + "W30PROBE " + label;
        string registered = TaskScheduling.TaskXml(program, name, DateTime.Now.AddDays(2));
        byte[] file = Concat(Encoding.Unicode.GetPreamble(), Encoding.Unicode.GetBytes(registered));
        string? refused = TaskScheduling.RegisterExactly(name, file);
        Note("[" + label + "] program " + Escaped(program) + " registered: " + (refused is null ? "yes" : Escaped(refused)));
        try
        {
            string piped = SchtasksPipe(name);
            string? first = ThroughCom(name, out string firstError);
            string? second = ThroughCom(name, out _);
            Note("[" + label + "] schtasks pipe command: " + Escaped(CommandOf(piped)));
            Note("[" + label + "] COM command: " + Escaped(CommandOf(first ?? "")) + (first is null ? " (COM failed: " + firstError + ")" : ""));
            Note("[" + label + "] COM read 2 equals read 1: " + (first is not null && first == second));
            Note("[" + label + "] COM equals registered text: " + (first == registered) + Difference(registered, first ?? ""));
            Note("[" + label + "] schtasks pipe equals registered text: " + (piped == registered) + Difference(registered, piped));
            Note("[" + label + "] COM equals schtasks pipe: " + (first == piped) + Difference(piped, first ?? ""));
            Note("[" + label + "] COM first line: " + Escaped(FirstLine(first ?? "")) + "; registered first line: " + Escaped(FirstLine(registered)) + "; pipe first line: " + Escaped(FirstLine(piped)));
            Note("[" + label + "] line ends CRLF/LF-only: registered " + Ends(registered) + ", COM " + Ends(first ?? "") + ", pipe " + Ends(piped));
            Note("[" + label + "] COM starts with BOM char: " + (first is not null && first.Length > 0 && first[0] == '\uFEFF') + "; pipe: " + (piped.Length > 0 && piped[0] == '\uFEFF'));

            foreach (ApartmentState apartment in new[] { ApartmentState.MTA, ApartmentState.STA })
            {
                string? read = null;
                string error = "";
                var thread = new Thread(() => read = ThroughCom(name, out error));
                thread.SetApartmentState(apartment);
                thread.Start();
                thread.Join();
                Note("[" + label + "] COM from a " + apartment + " thread equals read 1: " + (read is not null && read == first) + (read is null ? " (" + error + ")" : ""));
            }
        }
        finally
        {
            string? removed = TaskScheduling.RemoveByName(name);
            Note("[" + label + "] removed: " + (removed is null ? "yes" : Escaped(removed)));
        }
        string? gone = ThroughCom(name, out string goneError);
        Note("[" + label + "] COM for a task that is not there: " + (gone is null ? goneError : "gave text"));
    }

    /// <summary>schtasks /Query /TN /XML read from its pipe as Win-25 reads it (the OEM code page).</summary>
    private static string SchtasksPipe(string name)
    {
        var info = new ProcessStartInfo
        {
            FileName = Path.Combine(Environment.SystemDirectory, "schtasks.exe"),
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = TaskScheduling.DefinitionEncoding((int)GetOEMCP()),
        };
        foreach (string argument in new[] { "/Query", "/TN", name, "/XML" }) info.ArgumentList.Add(argument);
        using Process process = Process.Start(info)!;
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return output;
    }

    /// <summary>Task Scheduler's COM interface, late bound: Connect, GetFolder("\"), GetTask(name).Xml.</summary>
    private static string? ThroughCom(string name, out string error)
    {
        error = "";
        object? service = null;
        object? folder = null;
        object? task = null;
        try
        {
            Type type = Type.GetTypeFromProgID("Schedule.Service", throwOnError: true)!;
            service = Activator.CreateInstance(type)!;
            type.InvokeMember("Connect", BindingFlags.InvokeMethod, null, service, []);
            folder = type.InvokeMember("GetFolder", BindingFlags.InvokeMethod, null, service, ["\\"])!;
            task = folder.GetType().InvokeMember("GetTask", BindingFlags.InvokeMethod, null, folder, [name])!;
            return task.GetType().InvokeMember("Xml", BindingFlags.GetProperty, null, task, null) as string;
        }
        catch (Exception failure)
        {
            Exception inner = failure is TargetInvocationException { InnerException: { } wrapped } ? wrapped : failure;
            error = inner.GetType().Name + " 0x" + inner.HResult.ToString("X8") + " " + Escaped(inner.Message.Trim());
            return null;
        }
        finally
        {
            foreach (object? held in new[] { task, folder, service })
            {
                if (held is not null && Marshal.IsComObject(held)) Marshal.ReleaseComObject(held);
            }
        }
    }

    private void Note(string line) => _lines.Add(line);

    private static string CommandOf(string definition)
    {
        var match = System.Text.RegularExpressions.Regex.Match(definition, "<Command>([^<]*)</Command>");
        return match.Success ? match.Groups[1].Value : "(no Command)";
    }

    private static string FirstLine(string text)
    {
        string trimmed = text.TrimStart('\uFEFF');
        int end = trimmed.IndexOfAny(['\r', '\n']);
        return end < 0 ? trimmed : trimmed[..end];
    }

    private static string Ends(string text)
    {
        int crlf = 0;
        int lfOnly = 0;
        for (int index = 0; index < text.Length; index++)
        {
            if (text[index] != '\n') continue;
            if (index > 0 && text[index - 1] == '\r') crlf++;
            else lfOnly++;
        }
        return crlf + "/" + lfOnly;
    }

    private static string Difference(string expected, string actual)
    {
        if (expected == actual) return "";
        int index = 0;
        while (index < expected.Length && index < actual.Length && expected[index] == actual[index]) index++;
        string want = expected.Substring(index, Math.Min(40, expected.Length - index));
        string got = actual.Substring(index, Math.Min(40, actual.Length - index));
        return " (lengths " + expected.Length + "/" + actual.Length + ", first difference at " + index + ": expected '" + Escaped(want) + "' got '" + Escaped(got) + "')";
    }

    private static string Escaped(string text)
    {
        var escaped = new StringBuilder();
        foreach (char letter in text)
        {
            if (letter == '\r') escaped.Append("\\r");
            else if (letter == '\n') escaped.Append("\\n");
            else if (letter < 32 || letter > 126) escaped.Append("\\u").Append(((int)letter).ToString("x4"));
            else escaped.Append(letter);
        }
        return escaped.ToString();
    }

    private static byte[] Concat(byte[] first, byte[] second)
    {
        var both = new byte[first.Length + second.Length];
        first.CopyTo(both, 0);
        second.CopyTo(both, first.Length);
        return both;
    }

    private static bool IsAdministrator()
    {
        if (!OperatingSystem.IsWindows()) return false;
        var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
        return new System.Security.Principal.WindowsPrincipal(identity).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
    }

    [DllImport("kernel32.dll")]
    private static extern uint GetOEMCP();
}
