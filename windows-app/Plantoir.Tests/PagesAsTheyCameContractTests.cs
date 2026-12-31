using System.Text;
using System.Text.Json.Nodes;
using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// #1194: which pages are still as Plantoir wrote them, against every case of
/// <c>contracts/file-formats.json</c> → <c>pagesAsTheyCame</c>, so the record
/// setup writes is the one this app reads and adds to.
/// </summary>
public sealed class PagesAsTheyCameContractTests
{
    private static JsonNode Contract => ContractLoader.LoadJson("file-formats.json")["pagesAsTheyCame"]!;

    private static byte[] Bytes(string text) => new UTF8Encoding(false).GetBytes(text);

    private static byte[]? BytesOrNone(JsonNode? text) => (string?)text is { } said ? Bytes(said) : null;

    private static byte[] PageOf(JsonNode one) =>
        (string?)one["pageBytes"] is { } hexadecimal ? Convert.FromHexString(hexadecimal) : Bytes((string)one["page"]!);

    private static List<string> DigestsOf(JsonNode? pages) =>
        pages!.AsArray().Select(page => PagesAsTheyCame.DigestOf(Bytes((string)page!))!).ToList();

    [Fact]
    public void TheRecordAndItsSettingsAreTheContracts()
    {
        string course = Path.Combine("courses", "<CODE>");
        Assert.Equal((string?)Contract["path"], PagesAsTheyCame.RecordPath(course).Replace('\\', '/'));
        Assert.Equal(Contract["settingsThatCount"]!.AsArray().Select(name => (string)name!), PagesAsTheyCame.SettingsThatCount);
    }

    /// <summary>MUST FAIL with a byte-order mark kept, with a lone carriage return kept, and with a page that is not UTF-8 given a digest.</summary>
    [Fact]
    public void EveryPageHasTheContractsDigest()
    {
        var cases = Contract["digestCases"]!.AsArray();
        Assert.True(cases.Count >= 35, $"{cases.Count} cases");
        var digests = new Dictionary<string, string?>();
        var wrong = new List<string>();
        foreach (JsonNode? one in cases)
        {
            string name = (string)one!["name"]!;
            string? digest = PagesAsTheyCame.DigestOf(PageOf(one));
            digests[name] = digest;
            if (digest != (string?)one["digest"]) wrong.Add($"{name}: {digest ?? "none"}");
        }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
        foreach (JsonNode? one in cases)
        {
            string name = (string)one!["name"]!;
            if ((string?)one["sameAs"] is { } same) Assert.True(digests[same] == digests[name], name);
            if ((string?)one["notTheSameAs"] is { } other) Assert.True(digests[other] != digests[name], name);
        }
    }

    [Fact]
    public void EveryRecordIsReadAsTheContractSays()
    {
        var cases = Contract["readingCases"]!.AsArray();
        Assert.True(cases.Count >= 9, $"{cases.Count} cases");
        foreach (JsonNode? one in cases)
        {
            IEnumerable<string> read = PagesAsTheyCame.DigestsIn(BytesOrNone(one!["file"])).Order(StringComparer.Ordinal);
            Assert.True(one["expect"]!.AsArray().Select(digest => (string)digest!).SequenceEqual(read), (string?)one["name"]);
        }
    }

    /// <summary>Byte for byte, and a record that holds them all already is not written again. MUST FAIL with what was there left out.</summary>
    [Fact]
    public void EveryRecordAddedToIsTheContracts()
    {
        var cases = Contract["addingCases"]!.AsArray();
        Assert.True(cases.Count >= 6, $"{cases.Count} cases");
        foreach (JsonNode? one in cases)
        {
            byte[]? after = PagesAsTheyCame.Adding(DigestsOf(one!["pages"]), BytesOrNone(one["file"]));
            string? said = after is null ? null : Encoding.UTF8.GetString(after);
            Assert.True((string?)one["expectFile"] == said, $"{(string?)one["name"]}:\n{said}");
        }
    }

    /// <summary>MUST FAIL with the two settings left out of the digest.</summary>
    [Fact]
    public void EveryPageIsAsItCameOrNotAsTheContractSays()
    {
        var cases = Contract["asItCameCases"]!.AsArray();
        Assert.True(cases.Count >= 9, $"{cases.Count} cases");
        foreach (JsonNode? one in cases)
        {
            IReadOnlySet<string> record = PagesAsTheyCame.DigestsIn(PagesAsTheyCame.Adding(DigestsOf(one!["written"]), null));
            Assert.True((bool)one["expect"]! == PagesAsTheyCame.IsAsItCame(PageOf(one), record), (string?)one["name"]);
        }
    }

    /// <summary><c>eitherFormCases</c>, and every page of the rewrite's own cases, each form written and the other read. MUST FAIL with the other form not read.</summary>
    [Fact]
    public void APageIsAsItCameInEitherForm()
    {
        var cases = Contract["eitherFormCases"]!.AsArray();
        Assert.True(cases.Count >= 11, $"{cases.Count} cases");
        foreach (JsonNode? one in cases)
        {
            IReadOnlySet<string> record = PagesAsTheyCame.DigestsIn(PagesAsTheyCame.Adding(DigestsOf(one!["written"]), null));
            Assert.True((bool)one["expect"]! == PagesAsTheyCame.IsAsItCame(PageOf(one), record), (string?)one["name"]);
        }
        foreach (JsonNode? one in ContractLoader.LoadJson("shared-rules.json")["curriculumRules"]!["connectionForms"]!["rewrite"]!["cases"]!.AsArray())
        {
            string listed = (string)one!["listed"]!, folded = (string)one["folded"]!;
            foreach ((string written, string read) in new[] { (listed, folded), (folded, listed) })
            {
                var known = new HashSet<string>(StringComparer.Ordinal) { PagesAsTheyCame.DigestOf(Bytes(written))! };
                Assert.True(PagesAsTheyCame.IsAsItCame(Bytes(read), known), (string?)one["name"]);
            }
        }
    }
}
