using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Plantoir.Core.Models;

namespace Plantoir.Services;

/// <summary>
/// Windows' own folder picker for a deploy folder (#986). A folder that opens
/// but cannot be deployed into is refused when Select Folder is pressed: the
/// picker says why in <see cref="CourseConfiguration.DeployFolderProblem"/>'s
/// words and stays open. The teacher can go through any folder that opens.
/// </summary>
/// <remarks>
/// The same common item dialog the WinRT <c>FolderPicker</c> shows, asked for
/// directly because only <c>IFileDialogEvents.OnFileOk</c> can refuse a choice.
/// It runs on a thread of its own, so neither the picker nor the check of a
/// slow drive holds the window's thread. Windows' picker cannot grey a folder;
/// one that cannot be opened is refused by Windows itself.
/// </remarks>
internal static class DeployFolderPicker
{
    /// <summary>Shows the picker over <paramref name="owner"/>; the folder's path, or null for Cancel.</summary>
    public static Task<string?> Ask(IntPtr owner)
    {
        var answer = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { answer.SetResult(Show(owner)); }
            catch (Exception ex)
            {
                App.LogDiagnostic($"The deploy folder's picker could not be shown: {ex.Message}");
                answer.SetResult(null);
            }
        }) { IsBackground = true, Name = "Deploy folder picker" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return answer.Task;
    }

    private static string? Show(IntPtr owner)
    {
        var dialog = (IFileDialog)new FileOpenDialog();
        try
        {
            dialog.GetOptions(out uint options);
            dialog.SetOptions(options | PickFolders | ForceFileSystem | PathMustExist);
            dialog.Advise(new RefusesWhatCannotBeUsed(), out uint cookie);
            int result = dialog.Show(owner);
            dialog.Unadvise(cookie);
            if (result == Cancelled) return null;
            Marshal.ThrowExceptionForHR(result);
            return PathOf(dialog);
        }
        finally { Marshal.ReleaseComObject(dialog); }
    }

    private static string PathOf(IFileDialog dialog)
    {
        dialog.GetResult(out IShellItem item);
        item.GetDisplayName(FileSystemPath, out string path);
        return path;
    }

    private sealed class RefusesWhatCannotBeUsed : IFileDialogEvents
    {
        public int OnFileOk(IFileDialog dialog)
        {
            if (CourseConfiguration.DeployFolderProblem(PathOf(dialog)) is not { } problem) return Accept;
            ((IOleWindow)dialog).GetWindow(out IntPtr window);
            var title = new StringBuilder(256);
            GetWindowText(window, title, title.Capacity);
            MessageBox(window, problem, title.ToString(), OkAndNoIcon);
            return Refuse;
        }

        public int OnFolderChanging(IFileDialog dialog, IShellItem folder) => Accept;
        public int OnFolderChange(IFileDialog dialog) => Accept;
        public int OnSelectionChange(IFileDialog dialog) => Accept;
        public int OnShareViolation(IFileDialog dialog, IShellItem item, out int response) { response = 0; return Accept; }
        public int OnTypeChange(IFileDialog dialog) => Accept;
        public int OnOverwrite(IFileDialog dialog, IShellItem item, out int response) { response = 0; return Accept; }
    }

    // ---- Windows' own ---------------------------------------------------------------

    private const int Accept = 0;   // S_OK
    private const int Refuse = 1;   // S_FALSE: the dialog stays open
    private const int Cancelled = unchecked((int)0x800704C7);
    private const uint PickFolders = 0x20;
    private const uint ForceFileSystem = 0x40;
    private const uint PathMustExist = 0x800;
    private const uint FileSystemPath = 0x80058000;
    private const uint OkAndNoIcon = 0x0;   // ruling 219.4: a problem has no icon on Windows

    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "MessageBoxW")]
    private static extern int MessageBox(IntPtr owner, string text, string caption, uint type);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetWindowTextW")]
    private static extern int GetWindowText(IntPtr window, StringBuilder text, int length);

    [ComImport, Guid("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7")]
    private class FileOpenDialog { }

    [ComImport, Guid("00000114-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IOleWindow
    {
        void GetWindow(out IntPtr window);
        void ContextSensitiveHelp([MarshalAs(UnmanagedType.Bool)] bool enter);
    }

    [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem
    {
        void BindToHandler(IntPtr context, ref Guid handler, ref Guid interfaceId, out IntPtr result);
        void GetParent(out IShellItem parent);
        void GetDisplayName(uint form, [MarshalAs(UnmanagedType.LPWStr)] out string name);
        void GetAttributes(uint mask, out uint attributes);
        void Compare(IShellItem other, uint hint, out int order);
    }

    [ComImport, Guid("973510DB-7D7F-452B-8975-74A85828D354"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFileDialogEvents
    {
        [PreserveSig] int OnFileOk(IFileDialog dialog);
        [PreserveSig] int OnFolderChanging(IFileDialog dialog, IShellItem folder);
        [PreserveSig] int OnFolderChange(IFileDialog dialog);
        [PreserveSig] int OnSelectionChange(IFileDialog dialog);
        [PreserveSig] int OnShareViolation(IFileDialog dialog, IShellItem item, out int response);
        [PreserveSig] int OnTypeChange(IFileDialog dialog);
        [PreserveSig] int OnOverwrite(IFileDialog dialog, IShellItem item, out int response);
    }

    // Every member down to the last one used, in the order Windows declares them.
    [ComImport, Guid("42F85136-DB7E-439C-85F1-E4075D135FC8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFileDialog
    {
        [PreserveSig] int Show(IntPtr owner);
        void SetFileTypes(uint count, IntPtr types);
        void SetFileTypeIndex(uint index);
        void GetFileTypeIndex(out uint index);
        void Advise(IFileDialogEvents events, out uint cookie);
        void Unadvise(uint cookie);
        void SetOptions(uint options);
        void GetOptions(out uint options);
        void SetDefaultFolder(IShellItem folder);
        void SetFolder(IShellItem folder);
        void GetFolder(out IShellItem folder);
        void GetCurrentSelection(out IShellItem item);
        void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string name);
        void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string name);
        void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string title);
        void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string label);
        void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string label);
        void GetResult(out IShellItem item);
    }
}
