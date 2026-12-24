using System.Diagnostics;
using System.Globalization;
using Plantoir.Core.Assist;

namespace Plantoir.UndoHarness;

/// <summary>
/// #868: two real programs take a section of one course at one moment, as the
/// doors do (take, then look). Two sections go side by side every time; one
/// section never goes to both.
/// </summary>
internal static class LeaseRuns
{
    // ---- Stored properties -----------------------------------------------------------

    private const string Course = "ICS3U";

    // ---- Functions -------------------------------------------------------------------

    /// <summary>Exit 0 when two sections always went side by side and one section never went twice.</summary>
    internal static int TwoPrograms(string folder, int rounds)
    {
        Directory.CreateDirectory(Path.Combine(folder, "courses"));
        using Process one = Start(folder);
        using Process two = Start(folder);
        try
        {
            bool sideBySide = Run("two-sections", one, two, 1, 2, held: 0, rounds).Both == rounds;
            bool neverBoth = Run("one-section", one, two, 1, 1, held: 0, rounds).Both == 0;
            // Measured, not judged: the first program holds Section 3 already, so
            // its file is written again and not made (notes/868-section-holds.md, set aside).
            Run("one-section-added", one, two, 1, 1, held: 3, rounds);
            return sideBySide && neverBoth ? 0 : 1;
        }
        finally
        {
            one.StandardInput.Close();
            two.StandardInput.Close();
            one.WaitForExit();
            two.WaitForExit();
        }
    }

    private static (int Both, int Neither) Run(string name, Process one, Process two, int sectionOfOne, int sectionOfTwo, int held, int rounds)
    {
        int both = 0, neither = 0;
        for (int round = 0; round < rounds; round++)
        {
            Tell(one, $"hold {held}");
            Hear(one);
            long at = DateTime.UtcNow.AddMilliseconds(5).Ticks;
            Tell(one, string.Create(CultureInfo.InvariantCulture, $"take {sectionOfOne} {at}"));
            Tell(two, string.Create(CultureInfo.InvariantCulture, $"take {sectionOfTwo} {at}"));
            bool oneWent = Hear(one) == "WENT";
            bool twoWent = Hear(two) == "WENT";
            if (oneWent && twoWent) both++;
            if (!oneWent && !twoWent) neither++;
            // Both have answered before either lets go, so neither looks at a lease that is ending.
            Tell(one, "free");
            Tell(two, "free");
            Hear(one);
            Hear(two);
        }
        Console.WriteLine($"RESULT leases {name} rounds={rounds} both={both} neither={neither} one={rounds - both - neither}");
        return (both, neither);
    }

    /// <summary>One program: does what each line it is told says, and answers each with one line.</summary>
    internal static int Child(string folder)
    {
        WorkLease.Held? already = null;
        WorkLease.Held? taken = null;
        while (Console.ReadLine() is { } line)
        {
            string[] words = line.Split(' ');
            switch (words[0])
            {
                case "hold":
                    int held = int.Parse(words[1], CultureInfo.InvariantCulture);
                    already = held > 0 ? WorkLease.Take(folder, Course, WorkLease.Building, held) : null;
                    Say("HELD");
                    break;
                case "take":
                    int section = int.Parse(words[1], CultureInfo.InvariantCulture);
                    long at = long.Parse(words[2], CultureInfo.InvariantCulture);
                    while (DateTime.UtcNow.Ticks < at) Thread.SpinWait(20);
                    taken = WorkLease.Take(folder, Course, WorkLease.Building, section);
                    Say(WorkLease.InTheWay(WorkLease.Asker.ABuild, folder, Course, taken.Claim, section) is null ? "WENT" : "DECLINED");
                    break;
                case "free":
                    taken?.Dispose();
                    already?.Dispose();
                    Say("FREE");
                    break;
            }
        }
        return 0;
    }

    private static Process Start(string folder)
    {
        var start = new ProcessStartInfo(Environment.ProcessPath!) { RedirectStandardInput = true, RedirectStandardOutput = true, UseShellExecute = false };
        start.ArgumentList.Add("child-leases");
        start.ArgumentList.Add(folder);
        return Process.Start(start)!;
    }

    private static void Tell(Process child, string line)
    {
        child.StandardInput.WriteLine(line);
        child.StandardInput.Flush();
    }

    private static string Hear(Process child) =>
        child.StandardOutput.ReadLine() ?? throw new InvalidOperationException("a program ended before it answered");

    private static void Say(string line)
    {
        Console.WriteLine(line);
        Console.Out.Flush();
    }
}
