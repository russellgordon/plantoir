using Plantoir.Core.Undo;

namespace Plantoir.Core.Models;

/// <summary>Tests first (#899 Win-18): lands nothing yet.</summary>
internal static class PreviewReportStep
{
    // ---- Stored properties -----------------------------------------------------------

    internal const string ActionKey = "preview";

    internal static Action? AfterTheReadsAreCompared { get; set; }

    // ---- Functions -------------------------------------------------------------------

    internal static string? Sha256InLine(string line) => null;

    internal static IReadOnlyList<string>? Land(byte[] reportFile, string lineSha, Course course, UndoStepMaker maker,
                                                UndoForThisProcess? undo = null, UndoDoor? door = null) => null;
}
