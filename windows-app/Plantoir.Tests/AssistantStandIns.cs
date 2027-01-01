using System.Runtime.CompilerServices;
using Plantoir.Core.Assist;

namespace Plantoir.Tests;

/// <summary>
/// The outside assistants of a test (#1242). From the moment the suite is
/// loaded every door looks in an empty place of the suite's own, so a Claude
/// Code, Codex or GitHub Copilot this PC really has is never found, and so
/// never started, whatever a test calls. A test that opens a door puts its
/// stand-ins in a folder and holds one of these over it: that folder is then
/// the only place looked in. <c>AssistantSearchScanTests</c> goes red for a
/// test file that reaches a door without one.
/// </summary>
/// <remarks>The places are the whole process's: a class that holds one is in
/// <see cref="SharedActivityState"/>, which runs beside nothing else.</remarks>
internal sealed class AssistantStandIns : IDisposable
{
    /// <summary>Where the suite looks when no test holds a folder: nothing is ever there.</summary>
    internal static AssistantSearch Nowhere { get; } =
        AssistantSearch.Only(Path.Combine(TestAppDataRedirect.ScratchRoot, "no-assistant-is-here"));

    [ModuleInitializer]
    internal static void NoneIsFoundUntilATestSaysSo() => AssistantSearch.UseForTests(Nowhere);

    internal AssistantStandIns(string folder) => AssistantSearch.UseForTests(AssistantSearch.Only(folder));

    /// <summary>Puts a PC's worth of places in, for a test of what is found on a PC that has the assistants.</summary>
    internal AssistantStandIns(AssistantSearch places) => AssistantSearch.UseForTests(places);

    /// <summary>Back to nowhere, never to this PC's own places.</summary>
    public void Dispose() => AssistantSearch.UseForTests(Nowhere);
}
