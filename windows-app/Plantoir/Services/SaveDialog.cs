using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Plantoir.Services;

/// <summary>
/// Windows' own Save As dialog, opened in a folder of the app's choosing
/// (#487: the course's Media, for a circuit just drawn). WinUI's
/// <c>FileSavePicker</c>, which the problem report uses, can start only in one
/// of Windows' own places (Desktop, Documents), so this asks the shell's
/// dialog itself. It asks before it replaces a file, as every Save As does.
/// </summary>
/// <remarks>
/// The dialog runs on a thread of its own, single-threaded apartment, with the
/// window as its owner: the window takes no press while it is up, and still
/// draws (as <see cref="DeployFolderPicker"/> does). Nothing is shared between
/// the threads but the answer.
/// </remarks>
internal static class SaveDialog
{
    /// <summary>Where the teacher chose to save, or null when they pressed Cancel.</summary>
    /// <param name="owner">The window the dialog belongs to.</param>
    /// <param name="folder">Where it starts; null leaves that to Windows.</param>
    /// <param name="name">The name it offers, with its ending.</param>
    public static Task<string?> AskAsync(IntPtr owner, string? folder, string name)
    {
        var answer = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { answer.SetResult(Ask(owner, folder, name)); }
            catch (Exception error) { answer.SetException(error); }
        })
        { IsBackground = true, Name = "Save As" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return answer.Task;
    }

    private static string? Ask(IntPtr owner, string? folder, string name)
    {
        var dialog = (IFileDialog)new FileSaveDialog();
        try
        {
            dialog.GetOptions(out uint options);
            dialog.SetOptions(options | OverwritePrompt | ForceFileSystem | PathMustExist);
            if (folder is not null)
            {
                SHCreateItemFromParsingName(folder, IntPtr.Zero, typeof(IShellItem).GUID, out IShellItem start);
                dialog.SetFolder(start);
            }
            dialog.SetFileName(name);
            // Added when the teacher types a name with no ending.
            string ending = System.IO.Path.GetExtension(name).TrimStart('.');
            if (ending.Length > 0) dialog.SetDefaultExtension(ending);

            int shown = dialog.Show(owner);
            if (shown == Cancelled) return null;
            Marshal.ThrowExceptionForHR(shown);
            dialog.GetResult(out IShellItem chosen);
            chosen.GetDisplayName(FileSystemPath, out string path);
            return path;
        }
        finally { Marshal.ReleaseComObject(dialog); }
    }

    // ---- The shell's own names ----

    private const int Cancelled = unchecked((int)0x800704C7);   // HRESULT_FROM_WIN32(ERROR_CANCELLED)
    private const uint OverwritePrompt = 0x2;                    // FOS_OVERWRITEPROMPT
    private const uint ForceFileSystem = 0x40;                   // FOS_FORCEFILESYSTEM
    private const uint PathMustExist = 0x800;                    // FOS_PATHMUSTEXIST
    private const uint FileSystemPath = 0x80058000;              // SIGDN_FILESYSPATH

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    private static extern void SHCreateItemFromParsingName(string path, IntPtr context, [MarshalAs(UnmanagedType.LPStruct)] Guid riid, out IShellItem item);

    [ComImport, Guid("C0B4E2F3-BA21-4773-8DBA-335EC946EB8B")]
    private class FileSaveDialog { }

    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem
    {
        void BindToHandler(IntPtr context, ref Guid handler, ref Guid riid, out IntPtr result);
        void GetParent(out IShellItem parent);
        void GetDisplayName(uint form, [MarshalAs(UnmanagedType.LPWStr)] out string name);
    }

    /// <summary>IFileDialog, in the order of its own table (shobjidl_core.h), as far as the last call made here.</summary>
    [ComImport, Guid("42f85136-db7e-439c-85f1-e4075d135fc8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFileDialog
    {
        [PreserveSig] int Show(IntPtr owner);   // IModalWindow's one call
        void SetFileTypes(uint count, IntPtr types);
        void SetFileTypeIndex(uint index);
        void GetFileTypeIndex(out uint index);
        void Advise(IntPtr events, out uint cookie);
        void Unadvise(uint cookie);
        void SetOptions(uint options);
        void GetOptions(out uint options);
        void SetDefaultFolder(IShellItem folder);
        void SetFolder(IShellItem folder);
        void GetFolder(out IShellItem folder);
        void GetCurrentSelection(out IShellItem item);
        void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string name);
        void GetFileName(out IntPtr name);
        void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string title);
        void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string label);
        void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string label);
        void GetResult(out IShellItem item);
        void AddPlace(IShellItem item, int place);
        void SetDefaultExtension([MarshalAs(UnmanagedType.LPWStr)] string extension);
    }
}
