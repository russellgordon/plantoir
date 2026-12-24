using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Plantoir.Core.Assist;

/// <summary>
/// Who started whom on this computer, for <see cref="WorkLease.HolderIsOwn"/>.
/// .NET's <see cref="Process"/> gives no parent, so the ids, parents and names
/// come from one Windows snapshot of the process table, taken when first asked
/// for, and each start from the process itself.
/// </summary>
internal sealed class ProcessTable
{
    private Dictionary<int, (int Parent, string Name)>? _processes;

    /// <summary>What the table says of a process, or null when it is not there or its start cannot be read.</summary>
    public WorkLease.ProcessFacts? Facts(int id)
    {
        _processes ??= Snapshot();
        if (!_processes.TryGetValue(id, out var entry)) return null;
        long started;
        try
        {
            using var process = Process.GetProcessById(id);
            started = process.StartTime.ToUniversalTime().Ticks;
        }
        catch (Exception problem) when (problem is ArgumentException or InvalidOperationException or Win32Exception or NotSupportedException)
        {
            return null;
        }
        return new WorkLease.ProcessFacts(id, entry.Parent, started, IsAPlantoirProgram(entry.Name));
    }

    /// <summary>Null when there is no name to compare.</summary>
    private static bool? IsAPlantoirProgram(string name)
    {
        if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
        if (name.Length == 0) return null;
        return WorkLease.PlantoirPrograms.Contains(name, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Every process, or none when Windows does not answer: every holder is then another program.</summary>
    private static Dictionary<int, (int Parent, string Name)> Snapshot()
    {
        var found = new Dictionary<int, (int, string)>();
        IntPtr snapshot = CreateToolhelp32Snapshot(SnapshotOfProcesses, 0);
        if (snapshot == new IntPtr(-1)) return found;
        try
        {
            var entry = new Entry { Size = (uint)Marshal.SizeOf<Entry>() };
            for (bool more = Process32FirstW(snapshot, ref entry); more; more = Process32NextW(snapshot, ref entry))
                found[(int)entry.Id] = ((int)entry.Parent, entry.Name ?? "");
        }
        finally { CloseHandle(snapshot); }
        return found;
    }

    private const uint SnapshotOfProcesses = 0x2;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Entry
    {
        public uint Size;
        public uint Usage;
        public uint Id;
        public IntPtr DefaultHeap;
        public uint Module;
        public uint Threads;
        public uint Parent;
        public int Priority;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string Name;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr CreateToolhelp32Snapshot(uint what, uint processId);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool Process32FirstW(IntPtr snapshot, ref Entry entry);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool Process32NextW(IntPtr snapshot, ref Entry entry);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);
}
