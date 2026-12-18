using System.Runtime.InteropServices;
using System.Text;

namespace Plantoir.Core.Undo;

/// <summary>What Windows says holds a file: nobody, or one or more holders with or without one name to say.</summary>
internal enum FileHoldersKind { NoneOrCannotTell, NoOneName, OneName }

/// <summary>
/// The answer about a file (Round 38 number 1; the review of Round 38 Windows,
/// MEDIUM 1): <see cref="Name"/> only for <see cref="FileHoldersKind.OneName"/>;
/// <see cref="OnlyPlantoir"/> when the only holders were Plantoir's own.
/// </summary>
internal sealed record FileHolders(FileHoldersKind Kind, string? Name = null, bool OnlyPlantoir = false)
{
    internal static readonly FileHolders NoneOrCannotTell = new(FileHoldersKind.NoneOrCannotTell);

    /// <summary>A holder other than Plantoir was found.</summary>
    internal bool AnotherHolderFound => Kind != FileHoldersKind.NoneOrCannotTell;
}

/// <summary>One holder as the Restart Manager lists it: its process, its application name, and its type (RM_APP_TYPE).</summary>
internal readonly record struct FileHolder(int ProcessId, string? AppName, int ApplicationType);

/// <summary>
/// Round 38 number 1 of 2026-12-12-RULINGS-pm (2026-12-18): which program is
/// holding a file open, so Edit ▸ Undo and Redo can name it. A seam, so a test
/// says who holds a file without opening one.
/// </summary>
internal interface IProgramUsingAFile
{
    /// <summary>Who holds <paramref name="fullPath"/> open, as Windows tells it. Never a guess.</summary>
    FileHolders WhoHolds(string fullPath);
}

/// <summary>
/// The look-up through the Restart Manager (rstrtmgr.dll: RmStartSession,
/// RmRegisterResources, RmGetList, RmEndSession), which lists the processes
/// holding a file and each one's application name (<c>strAppName</c>).
/// Stateless: no field changes after it is made, and its session is ended on
/// every path (thread-safe C#, 2026-12-18).
/// </summary>
internal sealed class ProgramUsingAFileByRestartManager(bool countsThisProcess = false) : IProgramUsingAFile
{
    // ---- Stored properties ---------------------------------------------------------

    /// <summary>The app's look-up: Plantoir itself is never the program named.</summary>
    internal static readonly IProgramUsingAFile ForTheApp = new ProgramUsingAFileByRestartManager();

    private const int ErrorMoreData = 234;

    /// <summary>CCH_RM_SESSION_KEY (a GUID as text) and its ending zero.</summary>
    private const int SessionKeyLength = 33;

    /// <summary>How many times a list that grew between the two calls is asked for again.</summary>
    private const int Attempts = 3;

    // ---- Functions -------------------------------------------------------------------

    public FileHolders WhoHolds(string fullPath)
    {
        if (!OperatingSystem.IsWindows()) return FileHolders.NoneOrCannotTell;
        try
        {
            return TheOneProgramOnWindows(fullPath);
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException or ExternalException)
        {
            return FileHolders.NoneOrCannotTell;
        }
    }

    private FileHolders TheOneProgramOnWindows(string fullPath)
    {
        var key = new StringBuilder(SessionKeyLength);
        if (RmStartSession(out uint session, 0, key) != 0) return FileHolders.NoneOrCannotTell;
        try
        {
            if (RmRegisterResources(session, 1, [fullPath], 0, null, 0, null) != 0) return FileHolders.NoneOrCannotTell;
            for (int attempt = 0; attempt < Attempts; attempt++)
            {
                uint given = 0;
                uint rebootReasons = 0;
                int result = RmGetList(session, out uint needed, ref given, null, ref rebootReasons);
                if (result == 0) return FileHolders.NoneOrCannotTell;   // nothing holds it
                if (result != ErrorMoreData) return FileHolders.NoneOrCannotTell;
                var holders = new RmProcessInfo[needed];
                given = needed;
                result = RmGetList(session, out needed, ref given, holders, ref rebootReasons);
                if (result == ErrorMoreData) continue;   // the list grew in between: asked again
                if (result != 0) return FileHolders.NoneOrCannotTell;
                var listed = new List<FileHolder>();
                for (int index = 0; index < (int)given && index < holders.Length; index++)
                    listed.Add(new FileHolder(holders[index].Process.ProcessId, holders[index].AppName, holders[index].ApplicationType));
                return Judge(listed, countsThisProcess ? -1 : Environment.ProcessId);
            }
            return FileHolders.NoneOrCannotTell;
        }
        finally
        {
            RmEndSession(session);
        }
    }

    /// <summary>RmMainWindow and RmOtherWindow: a program with a window the teacher can close.</summary>
    private const int MainWindow = 1;
    private const int OtherWindow = 2;

    /// <summary>
    /// The holders judged (the review of Round 38 Windows, LOW 1): Plantoir's
    /// own process (<paramref name="ownProcess"/>) and any other Plantoir
    /// process (the scheduled deploy's runner, plantoir-mcp) are Plantoir's
    /// own, never named; a name is said only when every other holder is a
    /// windowed program and all give one non-empty name. A service, a critical
    /// process, Explorer, a nameless holder or two different names: a holder,
    /// but no one name ("another program").
    /// </summary>
    internal static FileHolders Judge(IReadOnlyList<FileHolder> holders, int ownProcess)
    {
        string? name = null;
        bool another = false;
        bool oneName = true;
        bool plantoirHeldIt = false;
        foreach (FileHolder holder in holders)
        {
            string appName = (holder.AppName ?? "").Trim();
            if (holder.ProcessId == ownProcess || IsPlantoir(appName))
            {
                plantoirHeldIt = true;
                continue;
            }
            another = true;
            if (appName.Length == 0 || holder.ApplicationType is not (MainWindow or OtherWindow)) oneName = false;
            else if (name is null) name = appName;
            else if (!string.Equals(name, appName, StringComparison.Ordinal)) oneName = false;
        }
        if (!another) return FileHolders.NoneOrCannotTell with { OnlyPlantoir = plantoirHeldIt };
        if (oneName && name is not null) return new FileHolders(FileHoldersKind.OneName, name);
        return new FileHolders(FileHoldersKind.NoOneName);
    }

    /// <summary>Plantoir, or one of its own programs (plantoir-mcp), by the name Windows gives it.</summary>
    private static bool IsPlantoir(string appName) =>
        appName.StartsWith("Plantoir", StringComparison.OrdinalIgnoreCase);

    // ---- Restart Manager ---------------------------------------------------------------

    [StructLayout(LayoutKind.Sequential)]
    private struct RmUniqueProcess
    {
        public int ProcessId;
        public System.Runtime.InteropServices.ComTypes.FILETIME ProcessStartTime;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct RmProcessInfo
    {
        public RmUniqueProcess Process;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string AppName;          // CCH_RM_MAX_APP_NAME + 1
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string ServiceShortName;  // CCH_RM_MAX_SVC_NAME + 1
        public int ApplicationType;
        public uint AppStatus;
        public uint TerminalServicesSessionId;
        [MarshalAs(UnmanagedType.Bool)] public bool Restartable;
    }

    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
    private static extern int RmStartSession(out uint sessionHandle, int sessionFlags, StringBuilder sessionKey);

    [DllImport("rstrtmgr.dll")]
    private static extern int RmEndSession(uint sessionHandle);

    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
    private static extern int RmRegisterResources(uint sessionHandle, uint fileCount, string[] fileNames,
                                                  uint applicationCount, RmUniqueProcess[]? applications,
                                                  uint serviceCount, string[]? serviceNames);

    [DllImport("rstrtmgr.dll")]
    private static extern int RmGetList(uint sessionHandle, out uint processInfoNeeded, ref uint processInfo,
                                        [In, Out] RmProcessInfo[]? affectedApps, ref uint rebootReasons);
}
