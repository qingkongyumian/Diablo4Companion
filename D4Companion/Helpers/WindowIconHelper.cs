using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace D4Companion.Helpers
{
    /// <summary>
    /// Permanently prevents the Windows 11 Taskbar generic white-icon bug on WPF/MahApps windows.
    /// Root cause: WPF registers HwndWrapper window classes with hIcon=NULL (GCLP_HICON=0); during heavy
    /// cold-start initialization, explorer.exe's SendMessageTimeout(WM_GETICON) times out, falls back
    /// to GCLP_HICON (NULL), and caches the generic white icon until a post-idle WM_SETICON arrives.
    /// </summary>
    public static class WindowIconHelper
    {
        private const int WM_SETICON = 0x0080;
        private const int ICON_SMALL = 0;
        private const int ICON_BIG = 1;
        private const int ICON_SMALL2 = 2;
        private const int GCLP_HICON = -14;
        private const int GCLP_HICONSM = -34;
        private const uint IMAGE_ICON = 1;
        private const uint LR_LOADFROMFILE = 0x00000010;
        private const uint LR_SHARED = 0x00008000;
        private const int SM_CXICON = 11;
        private const int SM_CXSMICON = 49;
        private const int Win32AppIconResourceId = 32512;

        private static readonly object Sync = new();
        private static IntPtr _bigIcon = IntPtr.Zero;
        private static IntPtr _smallIcon = IntPtr.Zero;
        private static bool _iconsLoaded;

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SetCurrentProcessExplicitAppUserModelID(string appId);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr GetModuleHandle(string? lpModuleName);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadImage(IntPtr hInst, IntPtr lpszName, uint uType, int cxDesired, int cyDesired, uint fuLoad);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadImage(IntPtr hInst, string lpszName, uint uType, int cxDesired, int cyDesired, uint fuLoad);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", EntryPoint = "SetClassLongPtrW", SetLastError = true)]
        private static extern IntPtr SetClassLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

        [DllImport("user32.dll", EntryPoint = "SetClassLongW", SetLastError = true)]
        private static extern uint SetClassLong32(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll")]
        private static extern int GetSystemMetrics(int nIndex);

        public static void SetProcessAppUserModelId()
        {
            try
            {
                SetCurrentProcessExplicitAppUserModelID("D4Companion.Sanctuary.App");
            }
            catch
            {
                // Non-fatal on restricted environments
            }
        }

        public static void Attach(Window window)
        {
            if (window == null) return;

            window.SourceInitialized += (_, _) => ApplyNativeIcons(window);
            window.ContentRendered += (_, _) =>
            {
                // Re-apply once UI thread is completely idle so Windows 11 XAML Taskbar refreshes
                // even if HSHELL_WINDOWCREATED timed out during heavy startup work.
                window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () => ApplyNativeIcons(window));

                var timer = new DispatcherTimer(DispatcherPriority.Background, window.Dispatcher)
                {
                    Interval = TimeSpan.FromMilliseconds(600)
                };
                timer.Tick += (_, _) =>
                {
                    timer.Stop();
                    ApplyNativeIcons(window);
                };
                timer.Start();
            };

            if (new WindowInteropHelper(window).Handle != IntPtr.Zero)
            {
                ApplyNativeIcons(window);
            }
        }

        public static void ApplyNativeIcons(Window window)
        {
            if (window == null) return;

            try
            {
                IntPtr hwnd = new WindowInteropHelper(window).Handle;
                if (hwnd == IntPtr.Zero) return;

                EnsureIconsLoaded();
                if (_bigIcon == IntPtr.Zero && _smallIcon == IntPtr.Zero) return;

                IntPtr big = _bigIcon != IntPtr.Zero ? _bigIcon : _smallIcon;
                IntPtr small = _smallIcon != IntPtr.Zero ? _smallIcon : _bigIcon;

                // 1. Populate the Win32 Window Class icons (prevents GCLP_HICON == NULL fallback!)
                SetClassLongPtrSafe(hwnd, GCLP_HICON, big);
                SetClassLongPtrSafe(hwnd, GCLP_HICONSM, small);

                // 2. Push WM_SETICON directly to the HWND so Explorer / Win11 Taskbar updates immediately
                SendMessage(hwnd, WM_SETICON, (IntPtr)ICON_BIG, big);
                SendMessage(hwnd, WM_SETICON, (IntPtr)ICON_SMALL, small);
                SendMessage(hwnd, WM_SETICON, (IntPtr)ICON_SMALL2, small);
            }
            catch
            {
                // Keep UI resilient
            }
        }

        private static void EnsureIconsLoaded()
        {
            if (_iconsLoaded) return;
            lock (Sync)
            {
                if (_iconsLoaded) return;
                _iconsLoaded = true;

                int bigSize = Math.Max(48, GetSystemMetrics(SM_CXICON));
                int smallSize = Math.Max(16, GetSystemMetrics(SM_CXSMICON));

                // Primary: load directly from our EXE's embedded Win32 #32512 icon group (always crisp across DPIs)
                IntPtr hModule = GetModuleHandle(null);
                if (hModule != IntPtr.Zero)
                {
                    _bigIcon = LoadImage(hModule, (IntPtr)Win32AppIconResourceId, IMAGE_ICON, bigSize, bigSize, LR_SHARED);
                    _smallIcon = LoadImage(hModule, (IntPtr)Win32AppIconResourceId, IMAGE_ICON, smallSize, smallSize, LR_SHARED);
                }

                // Fallback: load from Images\app.ico on disk if hosted externally
                if (_bigIcon == IntPtr.Zero || _smallIcon == IntPtr.Zero)
                {
                    string icoPath = Path.Combine(AppContext.BaseDirectory, "Images", "app.ico");
                    if (File.Exists(icoPath))
                    {
                        if (_bigIcon == IntPtr.Zero)
                            _bigIcon = LoadImage(IntPtr.Zero, icoPath, IMAGE_ICON, bigSize, bigSize, LR_LOADFROMFILE);
                        if (_smallIcon == IntPtr.Zero)
                            _smallIcon = LoadImage(IntPtr.Zero, icoPath, IMAGE_ICON, smallSize, smallSize, LR_LOADFROMFILE);
                    }
                }
            }
        }

        private static void SetClassLongPtrSafe(IntPtr hWnd, int nIndex, IntPtr dwNewLong)
        {
            if (IntPtr.Size == 8)
                SetClassLongPtr64(hWnd, nIndex, dwNewLong);
            else
                SetClassLong32(hWnd, nIndex, dwNewLong.ToInt32());
        }
    }
}
