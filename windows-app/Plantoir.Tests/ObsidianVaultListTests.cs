using System.Text;
using System.Text.Json.Nodes;
using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// Adding a course to Obsidian's own list (#1008, <c>obsidianNeverClosedUnasked.afterClosing.rule</c>):
/// a list Plantoir could not read whole is left exactly as it is, since a new
/// one would lose every course in it. Every list here is a file this test
/// makes in a temporary folder; the teacher's own is never reached.
/// </summary>
public sealed class ObsidianVaultListTests : IDisposable
{
    private const string Course = @"C:\w\MPM2D";

    private readonly string _folder = Directory.CreateTempSubdirectory("plantoir-obsidian-list-").FullName;

    private string List => Path.Combine(_folder, "obsidian", "obsidian.json");

    public void Dispose()
    {
        try { Directory.Delete(_folder, recursive: true); } catch { }
    }

    private byte[] Write(byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(List)!);
        File.WriteAllBytes(List, bytes);
        return bytes;
    }

    private byte[] Write(string text) => Write(Encoding.UTF8.GetBytes(text));

    private static string TwoCourses =>
        """{"vaults":{"a1":{"path":"C:\\w\\ICS3U","ts":1700000000000,"open":true},"b2":{"path":"C:\\w\\ICS4U","ts":1700000000001}},"updateDisabled":true,"seen":"2026-12-23T10:00:00Z"}""";

    private void IsLeftExactlyAsItWas(byte[] before)
    {
        Assert.False(ObsidianVaultList.Add(List, Course));
        Assert.Equal(before, File.ReadAllBytes(List));
        Assert.Equal(new[] { List }, Directory.GetFiles(Path.GetDirectoryName(List)!));
    }

    /// <summary>Cut short anywhere: the write that made it never finished. Every length but the whole is refused.</summary>
    [Fact]
    public void AListThatIsCutShortIsLeftExactlyAsItIs()
    {
        for (int length = 0; length < TwoCourses.Length; length++)
            IsLeftExactlyAsItWas(Write(TwoCourses[..length]));
    }

    [Theory]
    [InlineData("""{"vaults":[{"path":"C:\\w\\ICS3U"}],"x":1}""")]
    [InlineData("""{"vaults":null}""")]
    [InlineData("""{"vaults":"C:\\w\\ICS3U"}""")]
    [InlineData("""["C:\\w\\ICS3U"]""")]
    [InlineData("not a list")]
    [InlineData("""{"vaults":{}} {"vaults":{}}""")]
    public void AListOfAnotherShapeIsLeftExactlyAsItIs(string text) => IsLeftExactlyAsItWas(Write(text));

    /// <summary>What a power cut leaves on Windows: the right length, and nothing but zeros. And bytes that are not text.</summary>
    [Fact]
    public void AListThatIsNotTextIsLeftExactlyAsItIs()
    {
        IsLeftExactlyAsItWas(Write(new byte[200]));
        byte[] broken = Encoding.UTF8.GetBytes(TwoCourses);
        broken[TwoCourses.IndexOf("ICS4U", StringComparison.Ordinal)] = 0xFF;
        IsLeftExactlyAsItWas(Write(broken));
    }

    /// <summary>Another program holds the list: not read, not written, and said.</summary>
    [Fact]
    public void AListAnotherProgramHoldsIsLeftAndSaid()
    {
        byte[] before = Write(TwoCourses);
        using (new FileStream(List, FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.False(ObsidianVaultList.Add(List, Course));
        // Read shared, but not to be replaced: the read works and the write does not.
        using (new FileStream(List, FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.False(ObsidianVaultList.Add(List, Course));
        IsWhole(before);
        Assert.True(ObsidianVaultList.Add(List, Course));
    }

    private void IsWhole(byte[] before)
    {
        Assert.Equal(before, File.ReadAllBytes(List));
        Assert.Equal(new[] { List }, Directory.GetFiles(Path.GetDirectoryName(List)!));
    }

    [Fact]
    public void ACourseIsAddedAndEverythingElseIsKept()
    {
        Write(TwoCourses);
        Assert.True(ObsidianVaultList.Add(List, Course));
        JsonNode list = JsonNode.Parse(File.ReadAllText(List))!;
        var vaults = list["vaults"]!.AsObject();
        Assert.Equal(3, vaults.Count);
        Assert.Equal("""{"path":"C:\\w\\ICS3U","ts":1700000000000,"open":true}""", vaults["a1"]!.ToJsonString());
        Assert.Equal("""{"path":"C:\\w\\ICS4U","ts":1700000000001}""", vaults["b2"]!.ToJsonString());
        Assert.Equal(Course, vaults.Single(v => v.Key is not ("a1" or "b2")).Value!["path"]!.ToString());
        Assert.True(list["updateDisabled"]!.GetValue<bool>());
        Assert.Equal("2026-12-23T10:00:00Z", list["seen"]!.ToString());
        Assert.Equal(new[] { List }, Directory.GetFiles(Path.GetDirectoryName(List)!));
        Assert.False(File.GetAttributes(List).HasFlag(FileAttributes.Hidden));
    }

    /// <summary>What a Plantoir ended part way left beside the list goes with the next write; nothing else beside it does.</summary>
    [Fact]
    public void AnEarlierWritesLeftoverIsRemovedAndNothingElse()
    {
        Write(TwoCourses);
        string folder = Path.GetDirectoryName(List)!;
        string leftover = Path.Combine(folder, ".obsidian.json.plantoir-0a1b2c3d.tmp");
        string[] others =
        {
            "obsidian.log", ".obsidian.json.tmp", ".obsidian.json.plantoir-0a1b2c3.tmp", ".obsidian.json.plantoir-0a1b2c3d.tmp.keep",
            ".other.json.plantoir-0a1b2c3d.tmp", "x.obsidian.json.plantoir-0a1b2c3d.tmp",
        };
        File.WriteAllText(leftover, "{");
        foreach (string other in others) File.WriteAllText(Path.Combine(folder, other), "kept");
        // The name is the one Plantoir gives, so this test follows it.
        Assert.Matches(@"^\.obsidian\.json\.plantoir-[0-9a-f]{8}\.tmp$", Path.GetFileName(HeldFiles.TemporaryBeside(List)));

        Assert.True(ObsidianVaultList.Add(List, Course));
        Assert.Equal(others.Append("obsidian.json").OrderBy(n => n, StringComparer.Ordinal),
            Directory.GetFiles(folder).Select(f => Path.GetFileName(f)!).OrderBy(n => n, StringComparer.Ordinal));
    }

    /// <summary>
    /// The list is swapped, never written in place, where a full disk or a
    /// crash would cut it short (source text: neither can be made here).
    /// </summary>
    [Fact]
    public void TheListIsSwappedInWholeAndNeverWrittenInPlace()
    {
        string code = string.Join("\n", File.ReadAllLines(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir.Core", "Models", "ObsidianVaultList.cs"))
            .Where(line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal)));
        int written = code.IndexOf("new FileStream(temporary, FileMode.CreateNew,", StringComparison.Ordinal);
        int flushed = code.IndexOf("stream.Flush(flushToDisk: true);", StringComparison.Ordinal);
        int swapped = code.IndexOf("File.Move(temporary, listPath, overwrite: true);", StringComparison.Ordinal);
        Assert.True(written > 0 && flushed > written && swapped > flushed, $"written {written}, flushed {flushed}, swapped {swapped}");
        Assert.DoesNotMatch(@"File\.(?:Write|Append|Create|Open|Copy|Replace)\w*\(", code);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(code, @"FileMode\.(?!Open\b)\w+"));
        Assert.DoesNotContain("new StreamWriter(", code);
    }

    /// <summary>No list at all: Obsidian has never made one, so there is nothing to lose.</summary>
    [Fact]
    public void WithNoListAtAllOneIsMade()
    {
        Assert.True(ObsidianVaultList.Add(List, Course));
        var vaults = JsonNode.Parse(File.ReadAllText(List))!["vaults"]!.AsObject();
        Assert.Equal(Course, vaults.Single().Value!["path"]!.ToString());
    }

    /// <summary>Already in the list, itself or inside a larger one: nothing is written.</summary>
    [Theory]
    [InlineData(@"C:\w\ics3u")]
    [InlineData(@"C:\w\ICS4U\")]
    public void ACourseAlreadyInTheListIsLeftAlone(string course)
    {
        byte[] before = Write(TwoCourses);
        Assert.True(ObsidianVaultList.Add(List, course));
        IsWhole(before);
    }
}
