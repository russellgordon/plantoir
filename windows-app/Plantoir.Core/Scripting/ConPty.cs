using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Plantoir.Core.Scripting;

/// <summary>
/// A Windows pseudo console (ConPTY) with a child process attached.
///
/// The toolchain's launchers end in `docker exec -it`, which insists on a
/// real terminal on stdin — plain redirected pipes make that step fail.
/// This is the Windows analogue of the macOS app's openpty()-based
/// PseudoTerminal: the child sees a console; we read its merged output
/// and write its keystrokes.
/// </summary>
public sealed class ConPtyProcess : IDisposable
{
    private readonly SafeFileHandle _inputWrite;   // we write keystrokes here
    private readonly SafeFileHandle _outputRead;   // we read merged output here
    private nint _pseudoConsole;                    // zeroed once closed (ClosePty)
    /// <summary>
    /// The program's own handle. The run's end lets it go on one thread while
    /// the watcher waits on it and a stop ends the program on others: each call
    /// keeps it open until it has returned (#1096), so neither the handle nor
    /// the program's number is ever another program's meanwhile.
    /// </summary>
    private readonly SafeProcessHandle _processHandle;
    private readonly nint _threadHandle;
    private readonly nint _attributeList;
    private bool _disposed;
    private SafeFileHandle? _writingEndForTests;

    /// <summary>What a test kept with <c>keepTheWritingEndForTests</c> is let go, and the reader comes to the end.</summary>
    internal void LetGoOfTheWritingEndForTests() => _writingEndForTests?.Dispose();

    public int ProcessId { get; }

    /// <summary>
    /// The screen width the app's own launcher runs get (#662): wider than any
    /// machine line a build prints today, so <c>PLANTOIR_HEALTH:</c> and the
    /// other markers reach their readers whole. A width, not a cure — a line
    /// longer than this still splits the same way — which is why, since #666,
    /// the shared Python keeps every machine line to
    /// <c>machineLineLength.maxCharacters</c> (half this, for wide characters;
    /// pinned by <c>MachineLineLengthContractTests</c>). Why 8192 and not the 32767 a
    /// <c>short</c> allows: Windows PowerShell 5.1 pads every progress frame
    /// to the full width, so <c>Invoke-WebRequest</c>'s progress costs bytes
    /// and time in proportion to it. The measurements are in
    /// documentation/12-windows-app.md → "How wide the console is, and why".
    /// </summary>
    public const short LauncherColumns = 8192;

    private ConPtyProcess(SafeFileHandle inputWrite, SafeFileHandle outputRead,
                          nint pseudoConsole, nint processHandle, nint threadHandle,
                          nint attributeList, int processId)
    {
        _inputWrite = inputWrite;
        _outputRead = outputRead;
        _pseudoConsole = pseudoConsole;
        _processHandle = new SafeProcessHandle(processHandle, ownsHandle: true);
        _threadHandle = threadHandle;
        _attributeList = attributeList;
        ProcessId = processId;
    }

    /// <summary>
    /// Starts <paramref name="commandLine"/> attached to a fresh pseudo console.
    ///
    /// CAUTION (verified live): the child binds its std handles to the new
    /// pseudo console only when THIS process's std handles are clean —
    /// console handles or none, as in a GUI app. A creator whose own stdio
    /// is redirected to pipes leaks those handles into the child, and
    /// wsl.exe then reports "the input device is not a TTY", breaking every
    /// interactive docker exec. Since #155 (bundle 8) Start ZEROES this
    /// process's std handles around CreateProcessW, which measured enough to
    /// bind the child to its pseudo console from a redirected parent
    /// (Plantoir.Tests.ConPtyRedirectedParentTests). Launching harnesses with
    /// their own console (ShellExecute) is still the safer habit.
    /// </summary>
    // The width matters because a line LONGER than the screen does not
    // always come back as one line. Measured 2026-10-23 (#662): when a line
    // wraps on the bottom row while something redraws the screen (Quartz's
    // spinner), ConPTY sends the first `columns` characters, a REAL CR LF to
    // scroll, then a cursor move back to the last column of the row above
    // (ESC[29;400H) and the rest of the line starting again from that
    // column's character. A reader that strips the cursor move sees two
    // lines, the second beginning with a repeated character. 400 is kept as
    // the default for PtyDriver and the harnesses (#623's work reads this
    // output at this width); the app's own runs pass LauncherColumns.
    public static ConPtyProcess Start(string commandLine, string workingDirectory,
                                      short columns = 400, short rows = 30,
                                      IReadOnlyDictionary<string, string>? extraEnvironment = null) =>
        Start(commandLine, workingDirectory, columns, rows, extraEnvironment, keepTheWritingEndForTests: false, holdsItsTree: false);

    /// <summary>
    /// The same, and a test can keep the output pipe's writing end open, as a
    /// program that inherited it by accident does (#1100): the reader then
    /// never comes to the end of the stream until
    /// <see cref="LetGoOfTheWritingEndForTests"/>. With
    /// <paramref name="holdsItsTree"/> the program and all it starts are ended
    /// together (<see cref="LauncherTree"/>).
    /// </summary>
    internal static ConPtyProcess Start(string commandLine, string workingDirectory, short columns, short rows,
                                        IReadOnlyDictionary<string, string>? extraEnvironment, bool keepTheWritingEndForTests,
                                        bool holdsItsTree)
    {
        // Everything opened below, given back if the launch is refused (#930):
        // nothing will ever read this terminal.
        SafeFileHandle? inputRead = null, inputWrite = null, outputRead = null, outputWrite = null;
        nint pseudoConsole = nint.Zero, attributeList = nint.Zero;
        bool attributeListIsReady = false;
        LauncherTree? tree = null;
        void GiveEverythingBack()
        {
            // The pipes first: closing a pseudo console can wait for its
            // output to be read, unless the reading end is already closed.
            inputRead?.Dispose();
            inputWrite?.Dispose();
            outputRead?.Dispose();
            outputWrite?.Dispose();
            if (pseudoConsole != nint.Zero) ClosePseudoConsole(pseudoConsole);
            if (attributeListIsReady) DeleteProcThreadAttributeList(attributeList);
            if (attributeList != nint.Zero) Marshal.FreeHGlobal(attributeList);
            tree?.Dispose();
        }
        try
        {
            // Pipes: child's stdin comes from inputRead; child's stdout/stderr go to outputWrite.
            if (!CreatePipe(out inputRead, out inputWrite, nint.Zero, 0))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "CreatePipe (input)");
            if (!CreatePipe(out outputRead, out outputWrite, nint.Zero, 0))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "CreatePipe (output)");

            var size = new COORD { X = columns, Y = rows };
            int hr = CreatePseudoConsole(size, inputRead, outputWrite, 0, out pseudoConsole);
            if (hr != 0) throw new Win32Exception(hr, "CreatePseudoConsole");

            // The pseudo console holds its own duplicates of the child-side ends.
            inputRead.Dispose();
            if (!keepTheWritingEndForTests) outputWrite.Dispose();

            // Attribute list carrying the pseudo console handle, and the job
            // the program starts in when its tree is held.
            int attributes = holdsItsTree ? 2 : 1;
            nint attributeListSize = nint.Zero;
            InitializeProcThreadAttributeList(nint.Zero, attributes, 0, ref attributeListSize);
            // One handle more at the end: the list only points at the job's,
            // which must stay there for as long as the list does.
            int jobAt = (int)attributeListSize;
            attributeList = Marshal.AllocHGlobal(jobAt + nint.Size);
            if (!InitializeProcThreadAttributeList(attributeList, attributes, 0, ref attributeListSize))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "InitializeProcThreadAttributeList");
            attributeListIsReady = true;
            if (!UpdateProcThreadAttribute(attributeList, 0, PROC_THREAD_ATTRIBUTE_PSEUDOCONSOLE,
                                           pseudoConsole, nint.Size, nint.Zero, nint.Zero))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "UpdateProcThreadAttribute");
            if (holdsItsTree)
            {
                tree = new LauncherTree();
                Marshal.WriteIntPtr(attributeList, jobAt, tree.HandleForTheStart);
                if (!UpdateProcThreadAttribute(attributeList, 0, PROC_THREAD_ATTRIBUTE_JOB_LIST,
                                               attributeList + jobAt, nint.Size, nint.Zero, nint.Zero))
                    throw new Win32Exception(Marshal.GetLastWin32Error(), "UpdateProcThreadAttribute (job)");
            }

            var startupInfo = new STARTUPINFOEX();
            startupInfo.StartupInfo.cb = Marshal.SizeOf<STARTUPINFOEX>();
            startupInfo.lpAttributeList = attributeList;

            string? environmentBlock = BuildEnvironmentBlock(extraEnvironment);

            // #155: a creator whose OWN std handles are pipes (a test host, a
            // shell redirect) hands them to the child instead of the pseudo
            // console — measured: from `dotnet test`'s host (stdout=pipe,
            // stderr=pipe) "cmd /c echo PTY-OK" left only ConPTY's two mode
            // sequences in the transcript; with the handles zeroed around
            // CreateProcessW it arrives. Zeroed under ONE process-wide gate and
            // put back in finally, so two Starts cannot interleave and leave a
            // handle zeroed. Rejected: FreeConsole (#155 — it detaches the whole
            // process), and reusing the per-instance _ptyGate (it would not
            // serialise two Starts). Cost: while the gate is held, another thread
            // writing to Console loses that output; the GUI app writes none.
            bool created;
            int refusedBecause = 0;
            PROCESS_INFORMATION processInfo;
            lock (s_stdHandleGate)
            {
                nint savedIn = GetStdHandle(STD_INPUT_HANDLE), savedOut = GetStdHandle(STD_OUTPUT_HANDLE), savedErr = GetStdHandle(STD_ERROR_HANDLE);
                try
                {
                    SetStdHandle(STD_INPUT_HANDLE, nint.Zero);
                    SetStdHandle(STD_OUTPUT_HANDLE, nint.Zero);
                    SetStdHandle(STD_ERROR_HANDLE, nint.Zero);
                    created = CreateProcessW(
                        null, commandLine, nint.Zero, nint.Zero, bInheritHandles: false,
                        EXTENDED_STARTUPINFO_PRESENT | CREATE_UNICODE_ENVIRONMENT,
                        environmentBlock, workingDirectory, ref startupInfo, out processInfo);
                    // Read here: putting the handles back below sets it again.
                    if (!created) refusedBecause = Marshal.GetLastWin32Error();
                }
                finally
                {
                    SetStdHandle(STD_INPUT_HANDLE, savedIn);
                    SetStdHandle(STD_OUTPUT_HANDLE, savedOut);
                    SetStdHandle(STD_ERROR_HANDLE, savedErr);
                }
            }
            if (!created) throw new Win32Exception(refusedBecause, $"CreateProcess: {commandLine}");

            return new ConPtyProcess(inputWrite, outputRead, pseudoConsole,
                                     processInfo.hProcess, processInfo.hThread,
                                     attributeList, processInfo.dwProcessId)
            {
                _writingEndForTests = keepTheWritingEndForTests ? outputWrite : null,
                _tree = tree,
            };
        }
        catch
        {
            GiveEverythingBack();
            throw;
        }
    }

    private static string? BuildEnvironmentBlock(IReadOnlyDictionary<string, string>? extra)
    {
        if (extra is null || extra.Count == 0) return null;   // inherit as-is
        var variables = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (System.Collections.DictionaryEntry entry in Environment.GetEnvironmentVariables())
            variables[(string)entry.Key] = (string?)entry.Value ?? "";
        foreach (var (key, value) in extra) variables[key] = value;
        var block = new System.Text.StringBuilder();
        foreach (var (key, value) in variables.OrderBy(v => v.Key, StringComparer.OrdinalIgnoreCase))
            block.Append(key).Append('=').Append(value).Append('\0');
        block.Append('\0');
        return block.ToString();
    }

    /// <summary>Reads output bytes; returns 0 at end of stream (console closed or handle disposed).</summary>
    public int ReadOutput(byte[] buffer)
    {
        try
        {
            if (!ReadFile(_outputRead, buffer, buffer.Length, out int read, nint.Zero))
                return 0;   // broken pipe = console closed
            return read;
        }
        catch (ObjectDisposedException)
        {
            return 0;       // the pty was closed/disposed from another thread
        }
    }

    public void WriteInput(ReadOnlySpan<byte> bytes)
    {
        byte[] rented = bytes.ToArray();
        if (!WriteFile(_inputWrite, rented, rented.Length, out _, nint.Zero))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "WriteFile (pty input)");
    }

    public bool HasExited
    {
        get
        {
            try
            {
                if (!GetExitCodeProcess(_processHandle, out uint code)) return true;
                return code != STILL_ACTIVE;
            }
            catch (ObjectDisposedException)
            {
                return true;    // the run is over and has let it go
            }
        }
    }

    public int? ExitCode
    {
        get
        {
            try
            {
                if (!GetExitCodeProcess(_processHandle, out uint code)) return null;
                return code == STILL_ACTIVE ? null : unchecked((int)code);
            }
            catch (ObjectDisposedException)
            {
                return null;    // the run is over and has let it go
            }
        }
    }

    public bool WaitForExit(int milliseconds)
    {
        try
        {
            return WaitForSingleObject(_processHandle, (uint)milliseconds) == 0;
        }
        catch (ObjectDisposedException)
        {
            return false;       // the run is over and has let it go
        }
    }

    /// <summary>The program and all it started, when its start asked for them to be held together.</summary>
    private LauncherTree? _tree;

    /// <summary>
    /// Ends whatever the program has left behind and waits until it is gone
    /// (#992): asked once the program itself has ended. Nothing at all when its
    /// tree is not held. <see cref="NothingIsLeft"/> is the answer.
    /// </summary>
    internal void EndWhatIsLeft()
    {
        if (_tree is { } tree) _somethingIsLeft = !(EndsItsTreeForTests ?? tree.EndAndWait)();
    }

    /// <summary>Whether every program of the tree had gone when it was last asked; from any thread.</summary>
    internal bool NothingIsLeft => !_somethingIsLeft;

    private volatile bool _somethingIsLeft;

    /// <summary>What a tree that would not end answers.</summary>
    internal volatile Func<bool>? EndsItsTreeForTests;

    /// <summary>Terminates the child process tree (the script and its docker/wsl children).</summary>
    public void Kill()
    {
        if (_tree is { } tree)
        {
            tree.End();
            return;
        }
        bool isKeptOpen = false;
        try
        {
            // Kept open until the program has been ended: while it is, no other
            // program can have this number.
            _processHandle.DangerousAddRef(ref isKeptOpen);
            BeforeTheKillForTests?.Invoke();
            try
            {
                // Kill descendants first — powershell.exe's children (wsl.exe) would
                // otherwise keep the pty open and the read loop alive.
                using var self = System.Diagnostics.Process.GetProcessById(ProcessId);
                self.Kill(entireProcessTree: true);
            }
            catch
            {
                TerminateProcess(_processHandle, 1);
            }
        }
        catch (ObjectDisposedException)
        {
            // The run is over and has let the program go: there is nothing to end.
        }
        finally
        {
            if (isKeptOpen) _processHandle.DangerousRelease();
        }
    }

    /// <summary>#1096: a test ends the run here, between a stop's look and its act.</summary>
    internal Action? BeforeTheKillForTests { get; set; }

    /// <summary>#1096: whether the program's handle is open, so its number is still its own.</summary>
    internal bool IsItsNumberItsOwn => !_processHandle.IsClosed;

    private readonly object _ptyGate = new();

    /// <summary>
    /// Closes the pseudo console. Call after the child exits so the output
    /// read loop observes end-of-stream. Idempotent and safe from any thread —
    /// the watcher and Dispose can both call it.
    /// </summary>
    public void ClosePty()
    {
        lock (_ptyGate)
        {
            if (_pseudoConsole == nint.Zero) return;
            var handle = _pseudoConsole;
            _pseudoConsole = nint.Zero;
            ClosePseudoConsole(handle);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        ClosePty();
        _inputWrite.Dispose();
        _outputRead.Dispose();
        if (_attributeList != nint.Zero)
        {
            DeleteProcThreadAttributeList(_attributeList);
            Marshal.FreeHGlobal(_attributeList);
        }
        CloseHandle(_threadHandle);
        _processHandle.Dispose();
        _tree?.Dispose();
    }

    private const uint EXTENDED_STARTUPINFO_PRESENT = 0x00080000;
    private const uint CREATE_UNICODE_ENVIRONMENT = 0x00000400;
    private const uint STILL_ACTIVE = 259;
    private const int STD_INPUT_HANDLE = -10;
    private const int STD_OUTPUT_HANDLE = -11;
    private const int STD_ERROR_HANDLE = -12;
    private static readonly nint PROC_THREAD_ATTRIBUTE_PSEUDOCONSOLE = 0x00020016;
    private static readonly nint PROC_THREAD_ATTRIBUTE_JOB_LIST = 0x0002000D;

    [StructLayout(LayoutKind.Sequential)]
    private struct COORD { public short X; public short Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct PROCESS_INFORMATION
    {
        public nint hProcess;
        public nint hThread;
        public int dwProcessId;
        public int dwThreadId;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct STARTUPINFO
    {
        public int cb;
        public string? lpReserved;
        public string? lpDesktop;
        public string? lpTitle;
        public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
        public short wShowWindow, cbReserved2;
        public nint lpReserved2, hStdInput, hStdOutput, hStdError;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct STARTUPINFOEX
    {
        public STARTUPINFO StartupInfo;
        public nint lpAttributeList;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CreatePipe(out SafeFileHandle hReadPipe, out SafeFileHandle hWritePipe, nint lpPipeAttributes, int nSize);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern int CreatePseudoConsole(COORD size, SafeFileHandle hInput, SafeFileHandle hOutput, uint dwFlags, out nint phPC);

    [DllImport("kernel32.dll")]
    private static extern int ClosePseudoConsole(nint hPC);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool InitializeProcThreadAttributeList(nint lpAttributeList, int dwAttributeCount, int dwFlags, ref nint lpSize);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool UpdateProcThreadAttribute(nint lpAttributeList, uint dwFlags, nint attribute, nint lpValue, nint cbSize, nint lpPreviousValue, nint lpReturnSize);

    [DllImport("kernel32.dll")]
    private static extern void DeleteProcThreadAttributeList(nint lpAttributeList);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CreateProcessW(string? lpApplicationName, string lpCommandLine, nint lpProcessAttributes, nint lpThreadAttributes, bool bInheritHandles, uint dwCreationFlags, string? lpEnvironment, string? lpCurrentDirectory, ref STARTUPINFOEX lpStartupInfo, out PROCESS_INFORMATION lpProcessInformation);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool ReadFile(SafeFileHandle hFile, byte[] lpBuffer, int nNumberOfBytesToRead, out int lpNumberOfBytesRead, nint lpOverlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool WriteFile(SafeFileHandle hFile, byte[] lpBuffer, int nNumberOfBytesToWrite, out int lpNumberOfBytesWritten, nint lpOverlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetExitCodeProcess(SafeProcessHandle hProcess, out uint lpExitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint WaitForSingleObject(SafeProcessHandle hHandle, uint dwMilliseconds);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool TerminateProcess(SafeProcessHandle hProcess, uint uExitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(nint hObject);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern nint GetStdHandle(int nStdHandle);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetStdHandle(int nStdHandle, nint hHandle);

    private static readonly object s_stdHandleGate = new();
}
