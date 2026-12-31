using System.Text.RegularExpressions;

namespace Plantoir.Tests;

/// <summary>
/// #1064: no dialog holds WinUI's button-click deferral. A pending one is
/// marked completed when another dialog on the same thread is answered
/// meanwhile (a second window's, say), and the handler's own Complete then
/// throws "Deferral already completed." and ends the app (measured, #899
/// W8b-19a4a). A press that has work to wait for sets <c>args.Cancel</c> at
/// once and hides the dialog itself when the work is done. The browser's
/// download (#487) is no dialog's button: WebView2 gives its own event a
/// deferral, the one way to hold a download while Windows asks where to save.
/// </summary>
public class DialogDeferralRuleTests
{
    [Fact]
    public void NoDialogHoldsItsButtonClickDeferral()
    {
        string folder = Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir");
        string separator = Path.DirectorySeparatorChar.ToString();
        var found = new List<string>();
        int read = 0;
        foreach (string file in Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(folder, file);
            if (relative.StartsWith("obj" + separator) || relative.StartsWith("bin" + separator)) continue;
            read++;
            string[] lines = File.ReadAllLines(file);
            for (int index = 0; index < lines.Length; index++)
            {
                if (lines[index].TrimStart().StartsWith("//", StringComparison.Ordinal)) continue;
                if (!Regex.IsMatch(lines[index], @"\bGetDeferral\s*\(")) continue;
                if (!IsInADownloadsHandler(lines, index)) found.Add($"{relative}:{index + 1}");
            }
        }
        Assert.True(read > 50, $"only {read} files were read in {folder}");
        Assert.True(found.Count == 0, "a deferral is held at " + string.Join(", ", found));
    }

    /// <summary>Whether the nearest event named above the line, the one whose arguments are held, is WebView2's of a download.</summary>
    private static bool IsInADownloadsHandler(string[] lines, int index)
    {
        for (int above = index; above >= 0; above--)
        {
            Match arguments = Regex.Match(lines[above], @"\b(\w+EventArgs)\s+\w+\)");
            if (arguments.Success) return arguments.Groups[1].Value == "CoreWebView2DownloadStartingEventArgs";
            if (lines[above].Contains("=>") || lines[above].Contains("+=")) return false;   // a handler that does not say what it is given
        }
        return false;
    }
}
