using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace VoltDock.Native
{
    public static class ShellLinkHelper
    {
        public static void CreateShortcut(
            string shortcutPath,
            string targetPath,
            string? arguments = null,
            string? workingDirectory = null,
            string? description = null,
            string? iconPath = null,
            int iconIndex = 0)
        {
            string? parent = Path.GetDirectoryName(shortcutPath);
            if (!string.IsNullOrWhiteSpace(parent))
            {
                Directory.CreateDirectory(parent);
            }

            var link = (IShellLinkW)new ShellLinkCoClass();
            try
            {
                link.SetPath(targetPath);
                if (!string.IsNullOrWhiteSpace(arguments))
                {
                    link.SetArguments(arguments);
                }
                if (!string.IsNullOrWhiteSpace(workingDirectory))
                {
                    link.SetWorkingDirectory(workingDirectory);
                }
                if (!string.IsNullOrWhiteSpace(description))
                {
                    link.SetDescription(description);
                }
                link.SetIconLocation(string.IsNullOrWhiteSpace(iconPath) ? targetPath : iconPath, iconIndex);

                var file = (IPersistFile)link;
                file.Save(shortcutPath, false);
            }
            finally
            {
                if (Marshal.IsComObject(link))
                {
                    Marshal.ReleaseComObject(link);
                }
            }
        }

        [ComImport]
        [Guid("00021401-0000-0000-C000-000000000046")]
        private class ShellLinkCoClass
        {
        }

        [ComImport]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        [Guid("000214F9-0000-0000-C000-000000000046")]
        private interface IShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cchMaxPath, out IntPtr pfd, uint fFlags);
            void GetIDList(out IntPtr ppidl);
            void SetIDList(IntPtr pidl);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cchMaxName);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cchMaxPath);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cchMaxPath);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
            void GetHotkey(out ushort pwHotkey);
            void SetHotkey(ushort wHotkey);
            void GetShowCmd(out int piShowCmd);
            void SetShowCmd(int iShowCmd);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cchIconPath, out int piIcon);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, uint dwReserved);
            void Resolve(IntPtr hwnd, uint fFlags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
        }
    }
}
