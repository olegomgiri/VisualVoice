using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace VoiceGeometry
{
    internal static class FolderPicker
    {
        private const uint PickFolders = 0x20, FileSystem = 0x40, PathMustExist = 0x800;
        private const uint KeepWorkingDirectory = 0x8, FileSystemPath = 0x80058000;
        private const int Canceled = unchecked((int)0x800704c7), NotRegistered = unchecked((int)0x80040154);

        public static string Choose(IWin32Window owner, string initialPath)
        {
            try { return ShowModern(owner.Handle, initialPath); }
            catch (COMException error)
            {
                if (error.ErrorCode != NotRegistered) throw;
                using (var fallback = new FolderBrowserDialog
                {
                    Description = "Папка для готовых видео Voice Geometry",
                    SelectedPath = initialPath,
                    ShowNewFolderButton = true
                })
                    return fallback.ShowDialog(owner) == DialogResult.OK ? fallback.SelectedPath : null;
            }
        }

        private static string ShowModern(IntPtr owner, string initialPath)
        {
            var dialog = (FileDialog)new ExplorerDialog();
            try
            {
                uint flags;
                dialog.GetOptions(out flags);
                dialog.SetOptions(flags | PickFolders | FileSystem | PathMustExist | KeepWorkingDirectory);
                dialog.SetTitle("Папка для готовых видео");
                dialog.SetOkButtonLabel("Сохранить сюда");
                if (!String.IsNullOrEmpty(initialPath) && Directory.Exists(initialPath))
                {
                    Guid interfaceId = typeof(ShellItem).GUID;
                    ShellItem folder;
                    if (SHCreateItemFromParsingName(initialPath, IntPtr.Zero, ref interfaceId, out folder) == 0)
                    {
                        try { dialog.SetFolder(folder); }
                        finally { Marshal.ReleaseComObject(folder); }
                    }
                }
                int result = dialog.Show(owner);
                if (result == Canceled) return null;
                Marshal.ThrowExceptionForHR(result);
                ShellItem item;
                dialog.GetResult(out item);
                try
                {
                    IntPtr path;
                    item.GetDisplayName(FileSystemPath, out path);
                    try { return Marshal.PtrToStringUni(path); }
                    finally { Marshal.FreeCoTaskMem(path); }
                }
                finally { Marshal.ReleaseComObject(item); }
            }
            finally { Marshal.ReleaseComObject(dialog); }
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int SHCreateItemFromParsingName(string path, IntPtr context, ref Guid type, out ShellItem item);

        [ComImport, Guid("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7")]
        private class ExplorerDialog { }

        // The declarations follow the IFileDialog vtable, including methods we do not call.
        [ComImport, Guid("42F85136-DB7E-439C-85F1-E4075D135FC8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface FileDialog
        {
            [PreserveSig] int Show(IntPtr parent);
            void SetFileTypes(uint count, IntPtr filters);
            void SetFileTypeIndex(uint index);
            void GetFileTypeIndex(out uint index);
            void Advise(IntPtr listener, out uint cookie);
            void Unadvise(uint cookie);
            void SetOptions(uint options);
            void GetOptions(out uint options);
            void SetDefaultFolder(ShellItem folder);
            void SetFolder(ShellItem folder);
            void GetFolder(out ShellItem folder);
            void GetCurrentSelection(out ShellItem item);
            void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string name);
            void GetFileName(out IntPtr name);
            void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string title);
            void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string label);
            void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string label);
            void GetResult(out ShellItem item);
        }

        [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ShellItem
        {
            void BindToHandler(IntPtr context, ref Guid handler, ref Guid type, out IntPtr item);
            void GetParent(out ShellItem parent);
            void GetDisplayName(uint kind, out IntPtr name);
        }
    }
}
