using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace ClassRollCall.Themes
{
    internal static class WindowFrame
    {
        private const int DwmwaWindowCornerPreference = 33;
        private const int DwmwcpRound = 2;
        private const int DwmwcpRoundSmall = 3;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsWindowArranged(IntPtr hwnd);

        public static void ApplyRoundedCorners(Window window, bool small)
        {
            IntPtr handle = new WindowInteropHelper(window).Handle;
            if (handle == IntPtr.Zero) return;
            int preference = small ? DwmwcpRoundSmall : DwmwcpRound;
            try
            {
                // Windows 11 draws the silhouette and its outside shadow. Older systems ignore the request.
                DwmSetWindowAttribute(handle, DwmwaWindowCornerPreference, ref preference, sizeof(int));
            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
        }

        public static bool IsArranged(Window window)
        {
            if (window == null) return false;
            IntPtr handle = new WindowInteropHelper(window).Handle;
            if (handle == IntPtr.Zero) return false;
            try
            {
                // True while Windows has arranged the window to a screen edge or corner.
                return IsWindowArranged(handle);
            }
            catch (EntryPointNotFoundException) { return false; }
            catch (DllNotFoundException) { return false; }
        }
    }
}