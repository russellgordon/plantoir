using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// A website check leaves nothing on the teacher's disk for good (#1233): what
/// WebView2 did not remove of a check's profile, Plantoir removes on the first
/// use of the browser in the next session (<c>PreviewBrowserEnvironment</c>;
/// that it is called there is <c>WebsiteCheckSourceTests</c>').
/// </summary>
public sealed class WebsiteCheckProfilesTests : IDisposable
{
    private readonly string _browserData = Path.Combine(Path.GetTempPath(), "plantoir-check-profiles-" + Guid.NewGuid().ToString("N")[..8]);

    public void Dispose()
    {
        try { Directory.Delete(_browserData, true); } catch { }
    }

    /// <summary>A file of the profile folder <paramref name="folder"/>, as the browser keeps it.</summary>
    private string Write(string folder, params string[] file)
    {
        string path = Path.Combine(new[] { _browserData, "EBWebView", folder }.Concat(file).ToArray());
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "the browser's own");
        return path;
    }

    private string Folder(string name) => Path.Combine(_browserData, "EBWebView", name);

    [Fact]
    public void WhatEarlierChecksLeftGoesWholeOrInPart()
    {
        // Whole, as a check stopped with Plantoir leaves it.
        Write("WV2Profile_website-check-1", "Preferences");
        Write("WV2Profile_website-check-1", "Network", "Cookies");
        // In part, as seen on a real PC.
        Write("WV2Profile_website-check-7", "WebStorage", "QuotaManager");
        Directory.CreateDirectory(Folder("WV2Profile_website-check-36"));
        WebsiteCheckProfiles.RemoveLeftovers(_browserData);
        Assert.Empty(Directory.GetDirectories(Path.Combine(_browserData, "EBWebView")));
    }

    [Fact]
    public void NothingElseIsTouched()
    {
        string[] others =
        {
            Write("Default", "Preferences"),
            Write("WV2Profile_plans", "Preferences"),
            Write("website-check-1", "Preferences"),
            Write("Default", "WV2Profile_website-check-1", "Preferences"),   // not directly in the folder of profiles
        };
        string beside = Path.Combine(_browserData, "WV2Profile_website-check-1");
        Directory.CreateDirectory(beside);
        Write("WV2Profile_website-check-1", "Preferences");
        WebsiteCheckProfiles.RemoveLeftovers(_browserData);
        Assert.All(others, file => Assert.True(File.Exists(file), file));
        Assert.True(Directory.Exists(beside), beside);
        Assert.False(Directory.Exists(Folder("WV2Profile_website-check-1")));
    }

    /// <summary>A folder with a file still held is left without a word, the others go, and it goes the next time.</summary>
    [Fact]
    public void AHeldFileIsLeftForTheNextTime()
    {
        string held = Write("WV2Profile_website-check-1", "WebStorage", "QuotaManager");
        Write("WV2Profile_website-check-2", "Preferences");
        using (new FileStream(held, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            WebsiteCheckProfiles.RemoveLeftovers(_browserData);
            Assert.True(File.Exists(held));
            Assert.False(Directory.Exists(Folder("WV2Profile_website-check-2")));
        }
        WebsiteCheckProfiles.RemoveLeftovers(_browserData);
        Assert.False(Directory.Exists(Folder("WV2Profile_website-check-1")));
    }

    /// <summary>Before the first browser there is no folder at all.</summary>
    [Fact]
    public void AFirstEverSessionHasNothingToRemove()
    {
        WebsiteCheckProfiles.RemoveLeftovers(_browserData);
        Assert.False(Directory.Exists(_browserData));
    }
}
