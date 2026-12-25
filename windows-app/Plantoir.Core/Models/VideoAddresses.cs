using System.Text.RegularExpressions;

namespace Plantoir.Core.Models;

/// <summary>
/// Whether a page shows a YouTube or Vimeo video: an address the class website
/// makes a player of, written as a picture (<c>contracts/shared-rules.json</c>
/// → <c>videoEmbeds</c>). The addresses are those of the site's own
/// <c>videoRules.js</c> → <c>playerFor</c>.
/// </summary>
public static class VideoAddresses
{
    // ---- Stored properties -----------------------------------------------------------

    private const RegexOptions Plainly = RegexOptions.CultureInvariant;

    /// <summary>A picture: its words, which may hold brackets of their own, then its address, in angle brackets or not, and a title.</summary>
    private static readonly Regex Picture = new(
        @"(?<!\\)!\[(?:[^\[\]\\]|\\.|\[[^\[\]]*\])*\]\([ \t]*(?:<(?<address>[^<>\n]*)>|(?<address>[^\s<>()]+))"
        + @"(?:\s+(?:""[^""]*""|'[^']*'|\([^()]*\)))?\s*\)", Plainly);

    private static readonly Regex AtYouTube = new(
        @"^(?:(?:https?:)?//)?(?:[a-z0-9-]+\.)*(?:youtube(?:-nocookie|kids|education)?\.com|youtube\.googleapis\.com|youtu\.be)/",
        Plainly | RegexOptions.IgnoreCase);

    private static readonly Regex YouTubeVideo = new(
        @"^.*(?:youtu.be/|v/|u/[A-Za-z0-9_]/|embed/|watch\?v=|&v=)(?<id>[^#&?]*).*", Plainly);

    private static readonly Regex YouTubePlaylist = new(@"[?&]list=", Plainly);

    private static readonly Regex YouTubeHost = new(@"(?:^|\.)youtube\.com$", Plainly | RegexOptions.IgnoreCase);

    private static readonly Regex ShortOrLive = new(@"^/(?:shorts|live)/[A-Za-z0-9_-]{11}/?$", Plainly);

    private static readonly Regex LettersAndNumbers = new(@"^[A-Za-z0-9]+$", Plainly);

    private static readonly Regex VimeoPrivacyPartAsked = new(@"[?&]h=(?<part>[^&#]*)", Plainly);

    // ---- Functions -------------------------------------------------------------------

    /// <summary>Whether the page shows a video, outside its code and comments.</summary>
    public static bool AreOn(string text)
    {
        if (!text.Contains("](", StringComparison.Ordinal)) return false;
        return MarkdownCode.MatchesOutside(Picture, text).Any(picture => HasAPlayer(picture.Groups["address"].Value));
    }

    /// <summary>Whether the website makes a player of <paramref name="address"/>.</summary>
    public static bool HasAPlayer(string address)
    {
        if (Uri.TryCreate(address, UriKind.Absolute, out Uri? read) && read.Scheme is "https" or "http"
            && read.Host is "vimeo.com" or "www.vimeo.com" or "player.vimeo.com")
            return IsOneVimeoVideo(read);
        return IsAYouTubePlayer(address);
    }

    private static bool IsAYouTubePlayer(string address)
    {
        if (!AtYouTube.IsMatch(address)) return false;
        if (YouTubePlaylist.IsMatch(address)) return true;
        if (Uri.TryCreate(address, UriKind.Absolute, out Uri? read) && YouTubeHost.IsMatch(read.Host) && ShortOrLive.IsMatch(read.AbsolutePath)) return true;
        return YouTubeVideo.Match(address) is { Success: true } video && video.Groups["id"].Length == 11;
    }

    private static bool IsOneVimeoVideo(Uri address)
    {
        string[] parts = address.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        string? privacyPart = null;
        if (address.Host == "player.vimeo.com")
        {
            if (parts is not ["video", var played] || !IsANumber(played)) return false;
        }
        else
        {
            switch (parts)
            {
                case [var id] when IsANumber(id): break;
                case [var id, var part] when IsANumber(id): privacyPart = part; break;
                case ["channels", _, var id] when IsANumber(id): break;
                case ["groups", _, "videos", var id] when IsANumber(id): break;
                case ["showcase", _, "video", var id] when IsANumber(id): break;
                case ["manage", "videos", var id] when IsANumber(id): break;
                // After the number, the privacy part or the name of one of Vimeo's settings pages, which is not asked about.
                case ["manage", "videos", var id, _] when IsANumber(id): break;
                default: return false;
            }
        }
        privacyPart ??= VimeoPrivacyPartAsked.Match(address.Query) is { Success: true } asked && asked.Groups["part"].Length > 0
            ? asked.Groups["part"].Value : null;
        return privacyPart is null || LettersAndNumbers.IsMatch(privacyPart);
    }

    private static bool IsANumber(string part) => part.Length > 0 && part.All(char.IsAsciiDigit);
}
