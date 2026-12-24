using System.Text.RegularExpressions;

namespace Plantoir.Tests;

/// <summary>
/// #1064: no dialog holds WinUI's button-click deferral. A pending one is
/// marked completed when another dialog on the same thread is answered
/// meanwhile (a second window's, say), and the handler's own Complete then
/// throws "Deferral already completed." and ends the app (measured, #899
/// W8b-19a4a). A press that has work to wait for sets <c>args.Cancel</c> at
/// once and hides the dialog itself when the work is done.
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
                if (Regex.IsMatch(lines[index], @"\bGetDeferral\s*\(")) found.Add($"{relative}:{index + 1}");
            }
        }
        Assert.True(read > 50, $"only {read} files were read in {folder}");
        Assert.True(found.Count == 0, "a deferral is held at " + string.Join(", ", found));
    }
}
