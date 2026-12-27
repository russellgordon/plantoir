using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Plantoir.Core.Scripting;

/// <summary>
/// A launcher and every program it starts, held together by a Windows job
/// object so that all of them can be ended (#824, #992). Control-C ends
/// PowerShell first, and once a parent has gone its children can no longer be
/// found through it: a share's Python or its upload would work on while the
/// share is put back. A job keeps them all, whoever started them.
///
/// <para>The tree also goes when this hold does, so nothing of a share works on
/// once Plantoir has quit or been ended: the next opening finds it stopped.</para>
/// </summary>
internal sealed class LauncherTree : IDisposable
{
    // MARK: - Stored properties

    /// <summary>How long a program that has been ended may take to be gone. It runs nothing more meanwhile.</summary>
    private static readonly TimeSpan LongestEnding = TimeSpan.FromSeconds(10);

    private readonly SafeFileHandle _job;

    // MARK: - Initializer

    public LauncherTree()
    {
        _job = CreateJobObjectW(nint.Zero, null);
        if (_job.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error(), "CreateJobObject");
        var limits = new ExtendedLimits();
        limits.Basic.LimitFlags = KillOnJobClose;
        if (SetInformationJobObject(_job, ExtendedLimitInformation, ref limits, (uint)Marshal.SizeOf<ExtendedLimits>())) return;
        int refusedBecause = Marshal.GetLastWin32Error();
        _job.Dispose();
        throw new Win32Exception(refusedBecause, "SetInformationJobObject");
    }

    /// <summary>A hold on something that is no job, so that Windows refuses what is asked of it.</summary>
    internal LauncherTree(SafeFileHandle jobForTests) => _job = jobForTests;

    // MARK: - Functions

    /// <summary>The job itself, for the start that puts the launcher in it.</summary>
    internal nint HandleForTheStart => _job.DangerousGetHandle();

    /// <summary>
    /// Puts a program that has started into the tree, with everything it starts
    /// from now on (#903). What it had started before is not held, so its caller
    /// lets it start nothing until this has answered.
    /// </summary>
    public bool Hold(SafeProcessHandle program) => AssignProcessToJobObject(_job, program);

    /// <summary>Ends every program of the tree, and waits for none.</summary>
    public void End()
    {
        try
        {
            TerminateJobObject(_job, 1);
        }
        catch (ObjectDisposedException)
        {
            // The hold has been let go, and the tree with it.
        }
    }

    /// <summary>
    /// Ends whatever is left of the tree and waits until it is gone. Each
    /// program's own end is waited for. True when nothing is left; false when
    /// something still is, or when Windows will not say.
    /// </summary>
    public bool EndAndWait()
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            while (true)
            {
                if (Running() is not { } left)
                {
                    TerminateJobObject(_job, 1);
                    return false;
                }
                if (left.Count == 0) return true;
                TimeSpan rest = LongestEnding - clock.Elapsed;
                if (rest <= TimeSpan.Zero) return false;
                TerminateJobObject(_job, 1);
                foreach (int id in left)
                {
                    using SafeProcessHandle program = OpenProcess(Synchronize | QueryLimitedInformation, false, id);
                    if (program.IsInvalid) { Thread.Yield(); continue; }
                    // The number may be another program's by now.
                    if (!IsProcessInJob(program, _job, out bool isOfTheTree) || !isOfTheTree) continue;
                    WaitForSingleObject(program, (uint)Math.Max(1, rest.TotalMilliseconds));
                }
            }
        }
        catch (ObjectDisposedException)
        {
            return true;
        }
    }

    /// <summary>The numbers of the programs of the tree that run now; null when Windows will not say.</summary>
    internal List<int>? Running()
    {
        const int most = 1024;
        int size = 2 * sizeof(uint) + most * nint.Size;
        nint list = Marshal.AllocHGlobal(size);
        try
        {
            var ids = new List<int>();
            if (!QueryInformationJobObject(_job, BasicProcessIdList, list, (uint)size, out _)
                && Marshal.GetLastWin32Error() != MoreData) return null;
            int count = Marshal.ReadInt32(list, sizeof(uint));
            for (int i = 0; i < Math.Min(count, most); i++)
                ids.Add((int)Marshal.ReadIntPtr(list, 2 * sizeof(uint) + i * nint.Size));
            return ids;
        }
        finally
        {
            Marshal.FreeHGlobal(list);
        }
    }

    public void Dispose() => _job.Dispose();

    // MARK: - Windows

    private const int BasicProcessIdList = 3;
    private const int ExtendedLimitInformation = 9;
    private const uint KillOnJobClose = 0x2000;
    private const int MoreData = 234;
    private const uint Synchronize = 0x00100000;
    private const uint QueryLimitedInformation = 0x1000;

    [StructLayout(LayoutKind.Sequential)]
    private struct BasicLimits
    {
        public long PerProcessUserTimeLimit;
        public long PerJobUserTimeLimit;
        public uint LimitFlags;
        public nuint MinimumWorkingSetSize;
        public nuint MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public nuint Affinity;
        public uint PriorityClass;
        public uint SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IoCounters
    {
        public ulong ReadOperations, WriteOperations, OtherOperations, ReadBytes, WriteBytes, OtherBytes;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ExtendedLimits
    {
        public BasicLimits Basic;
        public IoCounters Io;
        public nuint ProcessMemoryLimit;
        public nuint JobMemoryLimit;
        public nuint PeakProcessMemoryUsed;
        public nuint PeakJobMemoryUsed;
    }

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern SafeFileHandle CreateJobObjectW(nint attributes, string? name);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetInformationJobObject(SafeFileHandle job, int kind, ref ExtendedLimits limits, uint size);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool QueryInformationJobObject(SafeFileHandle job, int kind, nint answer, uint size, out uint used);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool TerminateJobObject(SafeFileHandle job, uint exitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AssignProcessToJobObject(SafeFileHandle job, SafeProcessHandle process);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool IsProcessInJob(SafeProcessHandle process, SafeFileHandle job, out bool isInIt);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeProcessHandle OpenProcess(uint access, bool inherit, int id);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint WaitForSingleObject(SafeProcessHandle process, uint milliseconds);
}
