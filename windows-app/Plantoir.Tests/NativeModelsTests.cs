using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Xunit;
using Xunit.Abstractions;

namespace Plantoir.Tests;

/// <summary>
/// Runs only where the native runtime carries what turns a 3D model
/// (<c>runtime\vendor\three</c>, from <c>fetch-runtime.ps1</c> since #691).
/// Otherwise REPORTED as skipped, with the reason.
/// </summary>
public sealed class NativeModelsFactAttribute : FactAttribute
{
    public NativeModelsFactAttribute()
    {
        if (NativeRuntime.Folder is not { } runtime)
            Skip = "No native runtime here: run windows-app\\Vendor\\fetch-runtime.ps1, or set PLANTOIR_RUNTIME.";
        else if (!File.Exists(Path.Combine(runtime, "vendor", "three", "three.module.js")))
            Skip = "The native runtime predates three.js: re-run windows-app\\Vendor\\fetch-runtime.ps1.";
    }
}

/// <summary>
/// #691: three.js in the runtime is the pin's own files, and what a site gets
/// of it loads and reads a model. What the build does with a page's models is
/// <c>scripts\test_models.py</c>'s (<see cref="PythonToolchainTests"/>).
/// </summary>
public sealed class NativeModelsTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("plantoir-models").FullName;
    private readonly ITestOutputHelper _output;

    public NativeModelsTests(ITestOutputHelper output) => _output = output;

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private static string Runtime => NativeRuntime.Folder!;
    private static string Carried => Path.Combine(Runtime, "vendor", "three");

    private static JsonNode Pin()
    {
        foreach (var pin in ContractLoader.LoadJson("toolchain.json")["pins"]!.AsArray())
            if (pin!["pin"]!.ToString() == "three") return pin;
        throw new InvalidOperationException("contracts/toolchain.json has no pin called three");
    }

    /// <summary>The same check <c>verify.sh</c> makes of the image: the file count, the bytes and every module's hash.</summary>
    [NativeModelsFact]
    public void TheRuntimeCarriesThePinsOwnFiles()
    {
        var pin = Pin();
        string[] carried = Directory.GetFiles(Carried, "*", SearchOption.AllDirectories);
        long bytes = 0;
        foreach (string path in carried) bytes += new FileInfo(path).Length;
        _output.WriteLine($"{carried.Length} files, {bytes} bytes");

        foreach (var (name, hash) in pin["files"]!.AsObject())
        {
            string path = Path.Combine(Carried, name);
            Assert.True(File.Exists(path), $"runtime\\vendor\\three has no {name}");
            string found = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
            Assert.True(hash!.ToString() == found, $"{name} has SHA-256 {found}, not the pin's {hash}");
        }
        Assert.True(File.Exists(Path.Combine(Carried, "LICENSE")), "runtime\\vendor\\three has no LICENSE");
        Assert.Equal(pin["fileCount"]!.GetValue<int>(), carried.Length);
        Assert.Equal(pin["bytes"]!.GetValue<long>(), bytes);
    }

    /// <summary>
    /// The runtime's Python puts the viewer in a site as a build does
    /// (<c>page_features.install_gated_assets</c>). The site then holds the
    /// contract's files and no more, and its modules load side by side in the
    /// runtime's Node and read an STL file whose first word is "solid" though
    /// it is the binary kind.
    /// </summary>
    [NativeModelsFact]
    public void WhatASiteGetsLoadsAndReadsAModel()
    {
        string repository = ContractLoader.RepositoryRoot;
        string site = Directory.CreateDirectory(Path.Combine(_root, "site")).FullName;
        string install = Path.Combine(_root, "install.py");
        File.WriteAllText(install, """
            import os, sys
            repository, site, vendor = sys.argv[1:4]
            os.environ["PLANTOIR_CONTRACTS_DIR"] = os.path.join(repository, "contracts")
            sys.path.insert(0, os.path.join(repository, "scripts"))
            import page_features
            outcome = page_features.install_gated_assets(
                site, {"three": 1}, vendor_dir=vendor, support_dir=os.path.join(repository, "support"))
            sys.exit(0 if outcome["three"]["installed"] else 1)
            """);
        Run(Path.Combine(Runtime, "python", "python.exe"),
            "-I", "-X", "utf8", install, repository, site, Path.Combine(Runtime, "vendor"));

        string viewer = Path.Combine(site, "quartz", "static", "three");
        var given = new List<string>();
        foreach (string path in Directory.GetFiles(viewer, "*", SearchOption.AllDirectories))
            given.Add(Path.GetRelativePath(viewer, path));
        given.Sort(StringComparer.Ordinal);
        var expected = new List<string>();
        foreach (var name in ContractLoader.LoadJson("shared-rules.json")["modelFences"]!["viewer"]!["files"]!.AsArray())
            expected.Add(name!.ToString());
        expected.Sort(StringComparer.Ordinal);
        Assert.Equal(expected, given);

        // A browser reads the files as modules; Node is told to by this file.
        File.WriteAllText(Path.Combine(site, "package.json"), "{\"type\": \"module\"}");
        string check = Path.Combine(_root, "check.mjs");
        File.WriteAllText(check, """
            import { join } from "node:path"
            import { pathToFileURL } from "node:url"
            const load = (name) => import(pathToFileURL(join(process.argv[2], name)).href)
            const { REVISION } = await load("three.module.js")
            const { STLLoader } = await load("STLLoader.js")
            const { stlBytes } = await load("plantoir-view-rules.js")
            const { openModel } = await load("plantoir-viewer.js")
            // Two triangles, with nine bytes after them.
            const file = new ArrayBuffer(84 + 50 * 2 + 9)
            new Uint8Array(file).set(new TextEncoder().encode("solid made by a program"))
            const view = new DataView(file)
            view.setUint32(80, 2, true)
            for (let triangle = 0; triangle < 2; triangle++) {
              for (let number = 0; number < 9; number++) {
                view.setFloat32(84 + 50 * triangle + 12 + 4 * number, triangle + number, true)
              }
            }
            const corners = new STLLoader().parse(stlBytes(file, 2)).getAttribute("position").count
            console.log(JSON.stringify({ revision: REVISION, corners, viewer: typeof openModel }))
            """);
        string said = Run(Path.Combine(Runtime, "node", "node.exe"), check, viewer);
        _output.WriteLine(said);
        var answer = JsonNode.Parse(said)!;
        Assert.Equal(Pin()["value"]!.ToString().Split('.')[1], answer["revision"]!.ToString());
        Assert.Equal(6, answer["corners"]!.GetValue<int>());
        Assert.Equal("function", answer["viewer"]!.ToString());
    }

    /// <summary>Runs a program to its end and gives back what it printed; a failure is the test's, with what it said.</summary>
    private static string Run(string program, params string[] arguments)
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
