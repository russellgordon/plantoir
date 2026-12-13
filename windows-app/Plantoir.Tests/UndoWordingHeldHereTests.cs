using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// <c>shared-rules.json</c> → <c>undo.wording</c>: a sentence Windows does not say yet is held
/// by name in <see cref="NamedGapLedger"/> under <see cref="NamedGapLedger.UndoWordingHeldHere"/>
/// (the mac's pm-5 Rename Course sentences, the #1079 sweep's rider). A held sentence that
/// appears in Windows code, or leaves the contract, fails here, so its row goes with it.
/// </summary>
public sealed class UndoWordingHeldHereTests
{
    // MARK: - Functions

    [Fact]
    public void EveryHeldUndoSentenceIsStillInTheContractAndNotYetSaidHere()
    {
        var wording = ContractLoader.LoadJson("shared-rules.json")!["undo"]!["wording"]!.AsObject();
        var everyCode = new List<string>();
        string root = Path.Combine(ContractLoader.RepositoryRoot, "windows-app");
        foreach (string project in new[] { "Plantoir", "Plantoir.Core" })
        {
            foreach (string file in Directory.EnumerateFiles(Path.Combine(root, project), "*.cs", SearchOption.AllDirectories))
            {
                string relative = Path.GetRelativePath(root, file).Replace('\\', '/');
                if (relative.Contains("/bin/", StringComparison.Ordinal) || relative.Contains("/obj/", StringComparison.Ordinal)) continue;
                everyCode.Add(File.ReadAllText(file));
            }
        }
        var saidHere = new List<string>();
        var named = new List<string>();
        foreach (var (key, value) in wording)
        {
            named.Add(key);
            string quoted = "\"" + value!.ToString() + "\"";
            foreach (string code in everyCode)
            {
                if (code.Contains(quoted, StringComparison.Ordinal))
                {
                    saidHere.Add(key);
                    break;
                }
            }
        }

        // GapsIn fails, naming the row, for a held key the contract no longer has or that is said here.
        _ = NamedGapLedger.GapsIn(NamedGapLedger.UndoWordingHeldHere, named, saidHere);
    }
}
