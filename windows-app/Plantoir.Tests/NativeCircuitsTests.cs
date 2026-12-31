using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Xunit.Abstractions;

namespace Plantoir.Tests;

/// <summary>
/// Runs only where the native runtime carries the circuit simulator
/// (<c>runtime\vendor\circuitjs</c>, from <c>fetch-runtime.ps1</c> since #487).
/// Otherwise REPORTED as skipped, with the reason.
/// </summary>
public sealed class NativeCircuitsFactAttribute : FactAttribute
{
    public NativeCircuitsFactAttribute()
    {
        if (NativeRuntime.Folder is not { } runtime)
            Skip = "No native runtime here: run windows-app\\Vendor\\fetch-runtime.ps1, or set PLANTOIR_RUNTIME.";
        else if (!File.Exists(Path.Combine(runtime, "vendor", "circuitjs", "circuitjs.js")))
            Skip = "The native runtime predates the circuit simulator: re-run windows-app\\Vendor\\fetch-runtime.ps1.";
    }
}

/// <summary>
/// #487: the simulator in the runtime is the pin's own, licence and source
/// with it, and the runtime's Node answers the drawing page from it. What the
/// build does with a page's circuits is <c>scripts\test_circuits.py</c>'s
/// (<see cref="PythonToolchainTests"/>).
/// </summary>
public sealed class NativeCircuitsTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("plantoir-circuits").FullName;
    private readonly ITestOutputHelper _output;

    public NativeCircuitsTests(ITestOutputHelper output) => _output = output;

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private static string Runtime => NativeRuntime.Folder!;
    private static string Carried => Path.Combine(Runtime, "vendor", "circuitjs");

    private static JsonNode Pin()
    {
        foreach (var pin in ContractLoader.LoadJson("toolchain.json")["pins"]!.AsArray())
            if (pin!["pin"]!.ToString() == "circuitjs") return pin;
        throw new InvalidOperationException("contracts/toolchain.json has no pin called circuitjs");
    }

    /// <summary>The same check <c>verify.sh</c> makes of the image: the file count, the built program's hashes, and what the licence asks for.</summary>
    [NativeCircuitsFact]
    public void TheRuntimeCarriesThePinsOwnFiles()
    {
        var pin = Pin();
        foreach (var (name, hash) in pin["files"]!.AsObject())
        {
            string found = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(Carried, name)))).ToLowerInvariant();
            Assert.True(hash!.ToString() == found, $"{name} has SHA-256 {found}, not the pin's {hash}");
        }
        foreach (string name in new[] { "COPYING.txt", "README.txt", "source.zip", "licence.html" })
            Assert.True(File.Exists(Path.Combine(Carried, name)), $"runtime\\vendor\\circuitjs has no {name}");
        Assert.Equal(pin["fileCount"]!.GetValue<int>(), Directory.GetFiles(Carried, "*", SearchOption.AllDirectories).Length);
    }

    /// <summary>
    /// The runtime's Node, asking <c>support\quartz\cli\plantoirDrawing.mjs</c>
    /// as the preview's server does: the page opens on the contract's empty
    /// sheet, each of the contract's addresses is answered or refused, and a
    /// Windows path does not climb out of the folder.
    /// </summary>
    [NativeCircuitsFact]
    public void ThePreviewsServerAnswersTheDrawingPage()
    {
        var drawing = ContractLoader.LoadJson("shared-rules.json")["circuitFences"]!["drawingPage"]!;
        string check = Path.Combine(_root, "check.mjs");
        File.WriteAllText(check, """
            import { pathToFileURL } from "node:url"
            const [module, folder, ...addresses] = process.argv.slice(2)
            const { answerDrawing } = await import(pathToFileURL(module).href)
            const answers = addresses.map((address) => {
              const said = { status: 0, location: "", bytes: 0 }
              const res = {
                writeHead(status, headers) { said.status = status; said.location = headers.Location ?? "" },
                end(data) { said.bytes = data ? Buffer.byteLength(data) : 0 },
              }
              said.answered = answerDrawing(address, res, folder)
              return said
            })
            console.log(JSON.stringify(answers))
            """);
        string address = drawing["address"]!.ToString();
        var asked = new List<string> { address, address + drawing["opens"], address + "..%5C..%5Cmanifest.json" };
        var files = new List<string?>();
        foreach (var one in drawing["cases"]!.AsArray())
        {
            // The page itself, asked for bare, is the first question's.
            if (one!["address"]!.ToString() == address) continue;
            asked.Add(one["address"]!.ToString());
            files.Add(one["file"]?.ToString());
        }
        string module = Path.Combine(ContractLoader.RepositoryRoot, "support", "quartz", "cli", "plantoirDrawing.mjs");
        string said = Run(Path.Combine(Runtime, "node", "node.exe"), [check, module, Carried, .. asked]);
        _output.WriteLine(said);
        var answers = JsonNode.Parse(said)!.AsArray();

        Assert.Equal(302, answers[0]!["status"]!.GetValue<int>());
        Assert.Equal(address + drawing["opens"], answers[0]!["location"]!.ToString());
        Assert.Equal(200, answers[1]!["status"]!.GetValue<int>());
        Assert.Equal(new FileInfo(Path.Combine(Carried, "index.html")).Length, answers[1]!["bytes"]!.GetValue<long>());
        Assert.False(answers[2]!["answered"]!.GetValue<bool>(), "a path with backslashes left the simulator's folder");
        for (int index = 0; index < files.Count; index++)
        {
            var answer = answers[index + 3]!;
            Assert.True(files[index] is not null == answer["answered"]!.GetValue<bool>(), $"{asked[index + 3]}: {answer}");
            if (files[index] is not null) Assert.Equal(200, answer["status"]!.GetValue<int>());
        }
    }

    /// <summary>Runs a program to its end and gives back what it printed; a failure is the test's, with what it said.</summary>
    private static string Run(string program, string[] arguments)
    {
        var start = new ProcessStartInfo(program)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (string argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        var printed = process.StandardOutput.ReadToEndAsync();
        var complaints = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(120_000))
        {
            process.Kill(entireProcessTree: true);
            Assert.Fail($"{Path.GetFileName(program)} did not finish in two minutes");
        }
        Assert.True(process.ExitCode == 0, $"{Path.GetFileName(program)} ended with {process.ExitCode}: {printed.Result}{complaints.Result}");
        return printed.Result;
    }
}
