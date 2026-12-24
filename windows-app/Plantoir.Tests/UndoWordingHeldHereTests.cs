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
    // MARK: - Stored properties

    /// <summary>
    /// MAC ONLY by Round 38 numbers 8 and 9 (2026-12-18): never owed here, so
    /// not in the ledger (as SharedMediaWordingContractTests.MacOnlyKeys and
    /// the mac's saidOnlyOnWindows); each must stay in the contract and never
    /// be said in Windows code.
    /// </summary>
    private static readonly string[] SaidOnlyOnTheMac =
    [
        // editUndoCouldNotTellWhy and editRedoCouldNotTellWhy are said here since Round 39 number 1.
        "editUndoFileLocked", "editRedoFileLocked",
        "editUndoFileReadOnly", "editRedoFileReadOnly",
        "editUndoFileLockedWithSteps", "editRedoFileLockedWithSteps",
        "editUndoFileReadOnlyWithSteps", "editRedoFileReadOnlyWithSteps",
    ];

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
        foreach (string macOnly in SaidOnlyOnTheMac)
        {
            Assert.True(wording.ContainsKey(macOnly), $"{macOnly} is held as said only on the Mac, and the contract no longer has it: take it out of SaidOnlyOnTheMac.");
        }
        foreach (var (key, value) in wording)
        {
            bool macOnlyKey = Array.IndexOf(SaidOnlyOnTheMac, key) >= 0;
            if (!macOnlyKey) named.Add(key);
            string sentence = value!.ToString();
            string quoted = "\"" + sentence + "\"";
            // A C# literal writes a line break as \n (and a quote or backslash
            // escaped), so a sentence with paragraph breaks is looked for that way too.
            string escaped = "\"" + sentence.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n") + "\"";
            foreach (string code in everyCode)
            {
                if (code.Contains(quoted, StringComparison.Ordinal) || code.Contains(escaped, StringComparison.Ordinal))
                {
                    Assert.False(macOnlyKey, $"{key} is said only on the Mac (Round 38 numbers 8 and 9), and Windows code says it.");
                    saidHere.Add(key);
                    break;
                }
            }
        }

        // GapsIn fails, naming the row, for a held key the contract no longer has or that is said here.
        _ = NamedGapLedger.GapsIn(NamedGapLedger.UndoWordingHeldHere, named, saidHere);
    }
}
