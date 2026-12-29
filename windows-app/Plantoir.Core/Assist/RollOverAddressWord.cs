using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Core.Assist;

/// <summary>
/// The short word that tells a section's new Cloudflare website from its old
/// one (#915, the mac's <c>RollOverAddressWord</c>). A Cloudflare website is
/// named for the course, the section and the calendar year, and deploying goes
/// on with a website of that name, so a section rolled over to a new address
/// twice in one year would land on the old website. Roll Over asks for the
/// word, and leaves the whole name beside the section's website records, where
/// <c>deploy.py</c> reads it when it makes the website. In the contract as
/// <c>shared-rules.json</c> → <c>subjectMenus.rollOverSheet.addressWord</c>.
/// GitHub Pages works the same way (#669: <c>file-formats.json</c> →
/// <c>firstDeployMarkers.theNameForANewWebsite.gitHubPages</c>): its
/// repository is named as a Cloudflare website is.
/// </summary>
public static class RollOverAddressWord
{
    // ---- Types ------------------------------------------------------------------

    /// <summary>One website record the section keeps on a web host: its name, and the word in it, when a word made the name.</summary>
    public sealed record Kept(string Name, string Word = "");

    /// <summary>A web host the word names a new website on, and the section's records there, the newest first.</summary>
    /// <param name="Owner">The GitHub account the section's repositories are in; empty on Cloudflare.</param>
    public sealed record Host(string DestinationType, IReadOnlyList<Kept> Records, string Owner = "");

    /// <summary>What the word box holds, and what it is judged against.</summary>
    /// <param name="Hosts">The web hosts that need the word, in the course's own order; the address shown is the first one's.</param>
    /// <param name="Stem">The course, the section and the year, as a website's name has them.</param>
    public sealed record Question(IReadOnlyList<Host> Hosts, string Stem)
    {
        /// <summary>For a section on Cloudflare alone.</summary>
        public Question(IReadOnlyList<Kept> records, string stem) : this(new[] { new Host("cloudflare_pages", records) }, stem) { }

        /// <summary>The section's records on every host that needs the word.</summary>
        public IReadOnlyList<Kept> Records => Hosts.SelectMany(host => host.Records).ToList();

        /// <summary>What is in the box: always settled (<see cref="RollOverAddressWord.Settled(string)"/>).</summary>
        public string Word { get; init; } = "";

        /// <summary>Whether an earlier website of this section already has the word.</summary>
        public bool IsUsed => Hosts.Any(host => RollOverAddressWord.IsUsed(Word, host.Records, Stem));

        /// <summary>Whether Continue can be pressed.</summary>
        public bool GoesOn => Word.Length > 0 && !IsUsed;

        /// <summary>The new website's whole name, on the first host.</summary>
        public string Name => NameFor(Word, Hosts[0].Records, Stem);

        /// <summary>
        /// The address as the dialog shows it, with an ellipsis where the word
        /// goes until one is typed; GitHub's as its addresses are shown
        /// everywhere (<see cref="GitHubPagesAddress"/>).
        /// </summary>
        public string Address
        {
            get
            {
                string shownName = Word.Length == 0 ? Base(Hosts[0].Records, Stem) + "-\u2026" : Name;
                return Hosts[0].DestinationType == "github_pages"
                    ? GitHubPagesAddress.Of(Hosts[0].Owner, shownName)
                    : "https://" + shownName + ".pages.dev";
            }
        }

        /// <summary>The new website's whole name on one host, or null when that host needs no word.</summary>
        public string? NameOn(string destinationType) =>
            Hosts.FirstOrDefault(host => host.DestinationType == destinationType) is { } found ? NameFor(Word, found.Records, Stem) : null;
    }

    // ---- Stored properties --------------------------------------------------------

    public const int LongestWord = 12;

    /// <summary>The web hosts whose new websites Plantoir names by itself.</summary>
    public static readonly IReadOnlyList<string> DestinationTypes = Array.AsReadOnly(new[] { "cloudflare_pages", "github_pages" });

    /// <summary>The longest website name, as <c>deploy.py</c> makes one.</summary>
    public const int LongestName = 58;

    /// <summary>The key a rollover's call carries the word under.</summary>
    public const string Argument = "address_word";

    /// <summary>The words an assistant's example is taken from, the first not used: "roll this section over onto a new website, fall".</summary>
    public static readonly IReadOnlyList<string> ExampleWords = Array.AsReadOnly(new[] { "fall", "winter", "spring", "summer", "fall2" });

    // ---- The word and the name ------------------------------------------------------

    /// <summary>
    /// What the box keeps of what is typed: letters and digits, capitals made
    /// small, at most twelve. Read by whole characters as the teacher sees
    /// them, so a letter with a separate accent goes with its accent.
    /// </summary>
    public static string Settled(string typed)
    {
        var kept = new StringBuilder();
        TextElementEnumerator characters = StringInfo.GetTextElementEnumerator(typed.ToLowerInvariant());
        while (characters.MoveNext() && kept.Length < LongestWord)
        {
            string character = characters.GetTextElement();
            if (character.Length == 1 && (char.IsAsciiLetterLower(character[0]) || char.IsAsciiDigit(character[0])))
                kept.Append(character);
        }
        return kept.ToString();
    }

    /// <summary>
    /// What the box holds after a change: what is before the caret and what is
    /// after it. When it is too long, what was typed last goes, never what was
    /// already there (<c>addressWord.fullCases</c>).
    /// </summary>
    public static (string Before, string After) Settled(string before, string after)
    {
        string keptAfter = Settled(after), keptBefore = Settled(before);
        int room = LongestWord - keptAfter.Length;
        return (keptBefore.Length > room ? keptBefore[..room] : keptBefore, keptAfter);
    }

    /// <summary>The word an assistant shows as its example: never one that is used.</summary>
    public static string Example(IReadOnlyList<Kept> records, string stem)
    {
        foreach (string word in ExampleWords)
        {
            if (!IsUsed(word, records, stem)) return word;
        }
        return ExampleWords[0];
    }

    /// <summary>
    /// The name a new website would have without a word: the newest record of
    /// this year, less its own word, so the surname in it is kept.
    /// </summary>
    public static string Base(IReadOnlyList<Kept> records, string stem)
    {
        foreach (Kept record in records)
        {
            if (record.Name != stem && !record.Name.StartsWith(stem + "-", StringComparison.Ordinal)) continue;
            string ending = "-" + record.Word;
            if (record.Word.Length > 0 && record.Name.EndsWith(ending, StringComparison.Ordinal))
                return record.Name[..^ending.Length];
            return record.Name;
        }
        return stem;
    }

    /// <summary>The new website's whole name. The word is never what is cut when the name is too long.</summary>
    public static string NameFor(string word, IReadOnlyList<Kept> records, string stem)
    {
        string start = Base(records, stem);
        int room = LongestName - word.Length - 1;
        if (start.Length > room) start = start[..room];
        return start.TrimEnd('-') + "-" + word;
    }

    /// <summary>
    /// Whether one of the section's websites already has the word. This
    /// computer's records only: a website made on another one is not seen.
    /// </summary>
    public static bool IsUsed(string word, IReadOnlyList<Kept> records, string stem)
    {
        if (word.Length == 0) return false;
        string wanted = NameFor(word, records, stem);
        foreach (Kept record in records)
        {
            if (record.Name == wanted) return true;
            if (record.Name.StartsWith(stem + "-", StringComparison.Ordinal)
                && record.Name.EndsWith("-" + word, StringComparison.Ordinal)) return true;
        }
        return false;
    }

    // ---- The name waiting for the next deploy ------------------------------------------

    /// <summary>
    /// <c>.cloudflare_sites/section&lt;N&gt;.address.json</c>, or GitHub
    /// Pages' in <c>.github_sites</c>: the word, and the whole name the next new website gets. <c>deploy.py</c> reads it, and
    /// only when the section has no website record.
    /// </summary>
    public static string WaitingPath(string courseDirectory, int section, string destinationType = "cloudflare_pages") =>
        Path.Combine(courseDirectory, DeployCommand.MarkerFolderName(destinationType), $"section{section}.address.json");

    /// <summary>
    /// Whether a name is waiting that none of the section's websites has: the
    /// next deploy then makes a website of its own.
    /// </summary>
    public static bool ANewNameIsWaiting(string courseDirectory, int section, IReadOnlyList<Kept> records, string destinationType = "cloudflare_pages")
    {
        if (RecordAt(WaitingPath(courseDirectory, section, destinationType)) is not { } waiting) return false;
        foreach (Kept record in records)
        {
            if (record.Name == waiting.Name) return false;
        }
        return true;
    }

    /// <summary>The file's text for a word that was chosen: the mac's, byte for byte.</summary>
    public static string WaitingText(string word, string name) =>
        "{\n  \"name\": \"" + name + "\",\n  \"word\": \"" + word + "\"\n}\n";

    /// <summary>The name and the word in a record; null when it cannot be read or names no website.</summary>
    internal static Kept? RecordAt(string path) =>
        ObjectAt(path) is { } record && TextIn(record, "name") is { Length: > 0 } name
            ? new Kept(name, TextIn(record, "word") ?? "")
            : null;

    /// <summary>A record as it is written; null when it is not there or cannot be read.</summary>
    internal static JsonObject? ObjectAt(string path)
    {
        try
        {
            return File.Exists(path) ? JsonNode.Parse(File.ReadAllText(path)) as JsonObject : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            return null;
        }
    }

    internal static string? TextIn(JsonObject record, string key) =>
        record[key] is JsonValue value && value.TryGetValue(out string? text) ? text : null;
}
