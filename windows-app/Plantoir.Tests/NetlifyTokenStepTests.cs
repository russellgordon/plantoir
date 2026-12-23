using System.Text.RegularExpressions;

namespace Plantoir.Tests;

/// <summary>
/// <c>deploy.ps1</c>'s Netlify token step says what <c>deploy.sh</c>'s says
/// about an expiry (#952): the next deploy names the token that no longer
/// works and clears it, so "nothing on screen to say why" is no longer true.
/// The Cloudflare step about an expiry is <c>deploy.sh</c>'s too.
/// </summary>
public class NetlifyTokenStepTests
{
    /// <summary>Step 4, from its number to step 5's, as one line, a dash written the plain way deploy.ps1 writes it.</summary>
    private static string StepFour(string launcher)
    {
        string text = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, launcher));
        var step = Assert.Single(Regex.Matches(text, @"  4\. Change the expiry . it starts at 7 days\.(?<rest>.*?)\r?\n  5\. ", RegexOptions.Singleline));
        return Regex.Replace(step.Groups["rest"].Value, @"\s+", " ").Trim().Replace('\u2014', '-');
    }

    /// <summary>The Cloudflare step 6, read the same way.</summary>
    private static string CloudflareStepSix(string launcher)
    {
        string text = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, launcher));
        var step = Assert.Single(Regex.Matches(text, @"  6\. Under ""TTL"",(?<rest>.*?)\r?\n  7\. ", RegexOptions.Singleline));
        return Regex.Replace(step.Groups["rest"].Value, @"\s+", " ").Trim().Replace('\u2014', '-');
    }

    [Fact]
    public void TheCloudflareExpiryStepIsTheMacs()
    {
        string windows = CloudflareStepSix("deploy.ps1");
        Assert.EndsWith("The next deploy then says the saved token no longer works, and clears it.", windows);
        Assert.Equal(CloudflareStepSix("deploy.sh"), windows);
    }

    [Fact]
    public void TheExpiryStepIsTheMacs()
    {
        string windows = StepFour("deploy.ps1");
        Assert.DoesNotContain("nothing on screen to say why", windows);
        Assert.EndsWith("The next deploy then says the saved token no longer works, and clears it.", windows);
        Assert.Equal(StepFour("deploy.sh"), windows);
    }
}
