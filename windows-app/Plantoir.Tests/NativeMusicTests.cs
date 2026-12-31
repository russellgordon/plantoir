using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;
using Xunit;
using Xunit.Abstractions;

namespace Plantoir.Tests;

/// <summary>
/// Runs only where the native runtime carries the music engine
/// (<c>runtime\vendor\music-engine</c>, from <c>fetch-runtime.ps1</c> since
/// #679). Otherwise REPORTED as skipped, with the reason.
/// </summary>
public sealed class NativeMusicFactAttribute : FactAttribute
{
    public NativeMusicFactAttribute()
    {
        if (NativeRuntime.Folder is not { } runtime)
            Skip = "No native runtime here: run windows-app\\Vendor\\fetch-runtime.ps1, or set PLANTOIR_RUNTIME.";
        else if (!File.Exists(Path.Combine(runtime, "vendor", "music-engine", "node_modules", "abcjs", "package.json")))
            Skip = "The native runtime predates the music engine: re-run windows-app\\Vendor\\fetch-runtime.ps1.";
    }
}

/// <summary>
/// #679: a page's tunes, drawn natively by the runtime's own node, abcjs and
/// linkedom through the shared <c>support\music\plantoir-music.mjs</c>. What
/// the build does with the answers is <c>scripts\test_music.py</c>'s
/// (<see cref="PythonToolchainTests"/>).
/// </summary>
public sealed class NativeMusicTests
{
    private readonly ITestOutputHelper _output;

    public NativeMusicTests(ITestOutputHelper output) => _output = output;

    private static JsonNode Rules =>
        ContractLoader.LoadJson("shared-rules.json")["musicFences"]!;

    /// <summary>The 0-based program a percussion clef plays on (musicFences.sounds.percussion, ruling 305.8).</summary>
    private static int PercussionProgram
    {
        get
        {
            JsonNode sounds = Rules["sounds"]!;
            string sound = sounds["percussion"]!["sound"]!.ToString();
            int program = sounds["names"]!.AsArray().Select(name => name!.ToString()).ToList().IndexOf(sound);
            Assert.True(program >= 0, sound + " is not one of the 128 sounds");
            return program;
        }
    }

    /// <summary>Starts the helper, sends it each tune in turn, and gives back its answers in order.</summary>
    private static List<JsonNode> Draw(params string[] tunes)
    {
        string runtime = NativeRuntime.Folder!;
        var start = new ProcessStartInfo(Path.Combine(runtime, "node", "node.exe"))
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardInputEncoding = new UTF8Encoding(false),
        };
        start.ArgumentList.Add(Path.Combine(ContractLoader.RepositoryRoot, "support", "music", "plantoir-music.mjs"));
        start.ArgumentList.Add("--engine");
        start.ArgumentList.Add(Path.Combine(runtime, "vendor", "music-engine"));
        start.ArgumentList.Add("--options");
        start.ArgumentList.Add(Rules["drawing"]!["options"]!.ToJsonString());
        start.ArgumentList.Add("--percussion");
        start.ArgumentList.Add(PercussionProgram.ToString(System.Globalization.CultureInfo.InvariantCulture));

        using var helper = Process.Start(start)!;
        var complaints = helper.StandardError.ReadToEndAsync();
        var answers = new List<JsonNode>();
        try
        {
            string? ready = helper.StandardOutput.ReadLine();
            Assert.True(ready is not null, "the helper did not start: " + (ready is null ? complaints.Result : ""));
            Assert.Equal(Rules["engine"]!["version"]!.ToString(), JsonNode.Parse(ready!)!["abcjs"]?.ToString());
            for (int index = 0; index < tunes.Length; index++)
            {
                var job = new JsonObject { ["id"] = index.ToString(), ["abc"] = tunes[index] };
                helper.StandardInput.WriteLine(job.ToJsonString());
                helper.StandardInput.Flush();
                answers.Add(JsonNode.Parse(helper.StandardOutput.ReadLine()!)!);
            }
        }
        finally
        {
            helper.StandardInput.Close();
            if (!helper.WaitForExit(30_000)) helper.Kill(entireProcessTree: true);
        }
        return answers;
    }

    [NativeMusicFact]
    public void ATuneIsDrawnTheSameInTwoProcesses()
    {
        const string scale = "X:1\nT:G major scale\nM:4/4\nL:1/4\nK:G\nG A B c | d e f g |]\n";
        var first = Draw(scale)[0];
        var second = Draw(scale)[0];
        Assert.True(first["ok"]!.GetValue<bool>(), first.ToJsonString());
        Assert.Equal(8, first["notes"]!.GetValue<int>());
        string html = first["html"]!.ToString();
        Assert.StartsWith("<div", html);
        Assert.Contains("viewBox", html);
        Assert.Equal(html, second["html"]!.ToString());
        _output.WriteLine($"{Encoding.UTF8.GetByteCount(html)} bytes of drawing");
    }

    [NativeMusicFact]
    public void EveryNeededCaseIsTheEnginesOwnAnswer()
    {
        var cases = Rules["sounds"]!["needed"]!["cases"]!.AsArray();
        Assert.NotEmpty(cases);
        var tunes = new List<string>();
        foreach (var one in cases) tunes.Add(one!["abc"]!.ToString());
        var answers = Draw(tunes.ToArray());
        for (int index = 0; index < cases.Count; index++)
        {
            Assert.True(answers[index]["ok"]!.GetValue<bool>(), answers[index].ToJsonString());
            Assert.Equal(cases[index]!["programs"]!.ToJsonString(), answers[index]["programs"]!.ToJsonString());
        }
    }
}
