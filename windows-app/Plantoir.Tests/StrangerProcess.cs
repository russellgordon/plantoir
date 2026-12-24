using System.Diagnostics;

namespace Plantoir.Tests;

/// <summary>
/// "Another program on this computer", for a test that needs a live holder of a
/// work lease (the mac's <c>StrangerProcess</c>, #962). A process the test run
/// starts itself is no use for that: its lease is this program's own
/// (<c>workLeases.ownDescendants</c>). So a script starts it and ends, and it is
/// nobody's child. It waits until it is ended; the caller ends it.
/// </summary>
internal static class StrangerProcess
{
    public static Process Start()
    {
        using var between = Process.Start(new ProcessStartInfo("powershell.exe",
            "-NoProfile -Command \"(Start-Process cmd.exe -ArgumentList '/d /c pause' -WindowStyle Hidden -PassThru).Id\"")
        { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })!;
        string? id = between.StandardOutput.ReadLine();
        between.WaitForExit();
        return Process.GetProcessById(int.Parse(id!));
    }
}
