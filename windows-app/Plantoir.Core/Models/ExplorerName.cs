using System.Runtime.InteropServices;

namespace Plantoir.Core.Models;

/// <summary>
/// A folder's name as File Explorer shows it (#996): for an ordinary folder
/// its own name, for a drive "Local Disk (C:)", for a folder Windows names in
/// the teacher's language that name. Asks the shell, which may read the disk
/// or a network: never call it on the interface thread.
/// </summary>
public static class ExplorerName
{
    public static string Of(string folder)
    {
        var info = new ShellFileInfo();
        nint answered = SHGetFileInfoW(folder, 0, ref info, (uint)Marshal.SizeOf<ShellFileInfo>(), DisplayNameWanted);
        return answered != 0 && !string.IsNullOrEmpty(info.DisplayName) ? info.DisplayName : new FolderCrumb(folder).DisplayName;
    }

    private const uint DisplayNameWanted = 0x200;   // SHGFI_DISPLAYNAME

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShellFileInfo
    {
        public nint Icon;
        public int IconIndex;
        public uint Attributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string DisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string TypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern nint SHGetFileInfoW(string path, uint attributes, ref ShellFileInfo info, uint size, uint flags);
}
