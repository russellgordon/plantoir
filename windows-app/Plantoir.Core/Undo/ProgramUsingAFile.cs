using System.Runtime.InteropServices;
using System.Text;

namespace Plantoir.Core.Undo;

/// <summary>
/// Round 38 number 1 of 2026-12-12-RULINGS-pm (2026-12-18): which program is
/// holding a file open, so Edit ▸ Undo and Redo can name it. A seam, so a test
/// says who holds a file without opening one.
/// </summary>
internal interface IProgramUsingAFile
{
    /// <summary>
    /// The one program holding <paramref name="fullPath"/> open, by the name
    /// Windows gives it (Obsidian, OneDrive); null when Windows names none,
    /// names more than one, or cannot tell. Never a guess.
    /// </summary>
    string? TheOneProgramUsing(string fullPath);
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

    public string? TheOneProgramUsing(string fullPath)
    {
        if (!OperatingSystem.IsWindows()) return null;
        try
        {
            return TheOneProgramOnWindows(fullPath);
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException or ExternalException)
        {
            return null;
        }
    }

    private string? TheOneProgramOnWindows(string fullPath)
    {
        var key = new StringBuilder(SessionKeyLength);
        if (RmStartSession(out uint session, 0, key) != 0) return null;
        try
        {
            if (RmRegisterResources(session, 1, [fullPath], 0, null, 0, null) != 0) return null;
            for (int attempt = 0; attempt < Attempts; attempt++)
            {
                uint given = 0;
                uint rebootReasons = 0;
                int result = RmGetList(session, out uint needed, ref given, null, ref rebootReasons);
                if (result == 0) return null;   // nothing holds it
                if (result != ErrorMoreData) return null;
                var holders = new RmProcessInfo[needed];
                given = needed;
                result = RmGetList(session, out needed, ref given, holders, ref rebootReasons);
                if (result == ErrorMoreData) continue;   // the list grew in between: asked again
                if (result != 0) return null;
                return TheOneNameAmong(holders, (int)given);
            }
            return null;
        }
        finally
        {
            RmEndSession(session);
        }
    }

    /// <summary>
    /// The one application name among the holders (several processes of one
    /// program, Obsidian's for one, are one program); null for none, two
    /// different names, or a holder with no name.
    /// </summary>
    private string? TheOneNameAmong(RmProcessInfo[] holders, int count)
    {
        string? name = null;
        int ownProcess = Environment.ProcessId;
        for (int index = 0; index < count && index < holders.Length; index++)
        {
            RmProcessInfo holder = holders[index];
            if (!countsThisProcess && holder.Process.ProcessId == ownProcess) continue;
            string appName = (holder.AppName ?? "").Trim();
            if (appName.Length == 0) return null;
            if (name is null) name = appName;
            else if (!string.Equals(name, appName, StringComparison.Ordinal)) return null;
        }
        return name;
    }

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
