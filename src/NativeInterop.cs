using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace NotchFlow
{
    public class AudioDeviceItem
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public bool IsDefault { get; set; }
        public bool IsInput { get; set; }
    }

    public class SystemStats
    {
        public double CpuPercent { get; set; }
        public double RamPercent { get; set; }
        public double RamUsedGb { get; set; }
        public double RamTotalGb { get; set; }
        public int BatteryPercent { get; set; }
        public bool HasBattery { get; set; }
        public bool IsCharging { get; set; }
        public bool HasGpuStats { get; set; }
        public int GpuPercent { get; set; }
        public int GpuTempC { get; set; }
        public string GpuName { get; set; }
    }

    public static class NativeInterop
    {
        // Window styles
        public const int GWL_EXSTYLE = -20;
        public const int WS_EX_TOOLWINDOW = 0x00000080;
        public const int WS_EX_NOACTIVATE = 0x08000000;
        public const int WS_EX_TOPMOST = 0x00000008;

        // Window messages
        public const int WM_HOTKEY = 0x0312;
        public const int WM_CLIPBOARDUPDATE = 0x031D;

        // Hotkey modifiers
        public const uint MOD_ALT = 0x0001;
        public const uint MOD_CONTROL = 0x0002;
        public const uint MOD_SHIFT = 0x0004;
        public const uint MOD_NOREPEAT = 0x4000;

        // Virtual keys
        public const byte VK_MEDIA_NEXT_TRACK = 0xB0;
        public const byte VK_MEDIA_PREV_TRACK = 0xB1;
        public const byte VK_MEDIA_PLAY_PAUSE = 0xB3;
        public const byte VK_LWIN = 0x5B;
        public const byte VK_LSHIFT = 0xA0;
        public const byte VK_S = 0x53;
        public const uint KEYEVENTF_KEYUP = 0x0002;

        // SetWindowPos flags
        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        public const uint SWP_NOMOVE = 0x0002;
        public const uint SWP_NOSIZE = 0x0001;
        public const uint SWP_NOACTIVATE = 0x0010;
        public const uint SWP_SHOWWINDOW = 0x0040;

        [DllImport("user32.dll")]
        public static extern int GetWindowLong(IntPtr hwnd, int index);

        [DllImport("user32.dll")]
        public static extern int SetWindowLong(IntPtr hwnd, int index, int newStyle);

        [DllImport("user32.dll")]
        public static extern bool SetWindowPos(IntPtr hwnd, IntPtr hwndInsertAfter, int x, int y, int cx, int cy, uint flags);

        [DllImport("user32.dll")]
        public static extern bool RegisterHotKey(IntPtr hwnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll")]
        public static extern bool UnregisterHotKey(IntPtr hwnd, int id);

        [DllImport("user32.dll")]
        public static extern bool AddClipboardFormatListener(IntPtr hwnd);

        [DllImport("user32.dll")]
        public static extern bool RemoveClipboardFormatListener(IntPtr hwnd);

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        public static extern IntPtr GetDesktopWindow();

        [DllImport("user32.dll")]
        public static extern IntPtr GetShellWindow();

        [DllImport("user32.dll")]
        public static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);

        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        public static extern int GetClassName(IntPtr hwnd, StringBuilder className, int maxCount);

        [DllImport("user32.dll")]
        public static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

        [DllImport("user32.dll")]
        public static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

        [DllImport("user32.dll")]
        public static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

        [DllImport("user32.dll")]
        public static extern bool LockWorkStation();

        // Exclude our overlay from screen capture so live Liquid Glass captures what's behind it with zero flicker
        public const uint WDA_NONE = 0x00000000;
        public const uint WDA_EXCLUDEFROMCAPTURE = 0x00000011;

        [DllImport("user32.dll")]
        public static extern bool SetWindowDisplayAffinity(IntPtr hwnd, uint dwAffinity);

        [DllImport("user32.dll")]
        public static extern IntPtr GetDC(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

        [DllImport("gdi32.dll")]
        public static extern IntPtr CreateCompatibleDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        public static extern bool DeleteDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        public static extern IntPtr SelectObject(IntPtr hdc, IntPtr hgdiobj);

        [DllImport("gdi32.dll")]
        public static extern bool DeleteObject(IntPtr hObject);

        [DllImport("gdi32.dll")]
        public static extern bool BitBlt(IntPtr hdcDest, int nXDest, int nYDest, int nWidth, int nHeight,
            IntPtr hdcSrc, int nXSrc, int nYSrc, int dwRop);

        [DllImport("gdi32.dll")]
        public static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFO pbmi, uint iUsage,
            out IntPtr ppvBits, IntPtr hSection, uint dwOffset);

        [StructLayout(LayoutKind.Sequential)]
        public struct BITMAPINFOHEADER
        {
            public uint biSize;
            public int biWidth;
            public int biHeight;
            public ushort biPlanes;
            public ushort biBitCount;
            public uint biCompression;
            public uint biSizeImage;
            public int biXPelsPerMeter;
            public int biYPelsPerMeter;
            public uint biClrUsed;
            public uint biClrImportant;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct BITMAPINFO
        {
            public BITMAPINFOHEADER bmiHeader;
            public uint bmiColors;
        }

        public const int SRCCOPY = 0x00CC0020;

        public static bool EnableExcludeFromCapture(IntPtr hwnd)
        {
            try { return SetWindowDisplayAffinity(hwnd, WDA_EXCLUDEFROMCAPTURE); }
            catch { return false; }
        }

        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetCursorPos(out POINT lpPoint);

        [DllImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GlobalMemoryStatusEx([In, Out] MEMORYSTATUSEX lpBuffer);

        [DllImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetSystemTimes(out FILETIME idleTime, out FILETIME kernelTime, out FILETIME userTime);

        [DllImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS status);

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT { public int X; public int Y; }

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        public struct MONITORINFO
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public uint dwFlags;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct FILETIME
        {
            public uint dwLowDateTime;
            public uint dwHighDateTime;
            public ulong ToUInt64() { return ((ulong)dwHighDateTime << 32) | dwLowDateTime; }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private class MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
            public MEMORYSTATUSEX() { dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX)); }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SYSTEM_POWER_STATUS
        {
            public byte ACLineStatus;
            public byte BatteryFlag;
            public byte BatteryLifePercent;
            public byte SystemStatusFlag;
            public int BatteryLifeTime;
            public int BatteryFullLifeTime;
        }

        public static void ApplyToolWindowStyle(IntPtr hwnd, bool noActivate)
        {
            int ex = GetWindowLong(hwnd, GWL_EXSTYLE);
            ex |= WS_EX_TOOLWINDOW | WS_EX_TOPMOST;
            if (noActivate) ex |= WS_EX_NOACTIVATE;
            else ex &= ~WS_EX_NOACTIVATE;
            SetWindowLong(hwnd, GWL_EXSTYLE, ex);
        }

        public static void ForceTopMost(IntPtr hwnd)
        {
            SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        }

        public enum FullscreenMode
        {
            None,
            Video,
            Game
        }

        private static readonly HashSet<string> _videoAndBrowserProcesses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            // Browsers (fullscreen is almost always video: YouTube, Netflix, Twitch, etc.)
            "chrome", "msedge", "brave", "firefox", "opera", "operagx", "vivaldi",
            "arc", "zen", "waterfox", "librewolf", "chromium", "thorium", "floorp",
            "iexplore", "browser",
            // Video & media players
            "vlc", "mpv", "potplayermini64", "potplayermini", "potplayer64", "potplayer",
            "mpc-hc64", "mpc-hc", "mpc-be64", "mpc-be", "wmplayer", "video.ui",
            "microsoft.media.player", "smplayer", "kmplayer", "gomplayer", "bsplayer",
            "iina", "celluloid", "haruna", "quicktimeplayer", "divx",
            // Streaming apps
            "netflix", "primevideo", "disneyplus", "plex", "plexmediaplayer",
            "kodi", "stremio", "jellyfin", "emby", "twitch", "crunchyroll"
        };

        public static FullscreenMode GetFullscreenMode(IntPtr myHwnd)
        {
            IntPtr fg = GetForegroundWindow();
            if (fg == IntPtr.Zero || fg == myHwnd || fg == GetDesktopWindow() || fg == GetShellWindow())
                return FullscreenMode.None;

            StringBuilder sb = new StringBuilder(128);
            GetClassName(fg, sb, sb.Capacity);
            string cls = sb.ToString();
            if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd" || cls == "Shell_SecondaryTrayWnd")
                return FullscreenMode.None;

            uint fgPid;
            GetWindowThreadProcessId(fg, out fgPid);
            if (fgPid == (uint)Process.GetCurrentProcess().Id)
                return FullscreenMode.None;

            RECT wr;
            if (!GetWindowRect(fg, out wr)) return FullscreenMode.None;

            IntPtr mon = MonitorFromWindow(fg, 2); // MONITOR_DEFAULTTONEAREST
            if (mon == IntPtr.Zero) return FullscreenMode.None;
            MONITORINFO mi = new MONITORINFO();
            mi.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
            if (!GetMonitorInfo(mon, ref mi)) return FullscreenMode.None;

            int tol = 2;
            bool covers = wr.Left <= mi.rcMonitor.Left + tol &&
                          wr.Top <= mi.rcMonitor.Top + tol &&
                          wr.Right >= mi.rcMonitor.Right - tol &&
                          wr.Bottom >= mi.rcMonitor.Bottom - tol;
            if (!covers) return FullscreenMode.None;

            try
            {
                using (Process proc = Process.GetProcessById((int)fgPid))
                {
                    string name = proc.ProcessName;
                    if (!string.IsNullOrEmpty(name) && _videoAndBrowserProcesses.Contains(name))
                        return FullscreenMode.Video;
                }
            }
            catch
            {
                // Protected/elevated fullscreen process (e.g., anti-cheat games like Valorant) -> treat as game
                return FullscreenMode.Game;
            }

            return FullscreenMode.Game;
        }

        public static bool IsFullscreenAppActive(IntPtr myHwnd)
        {
            return GetFullscreenMode(myHwnd) != FullscreenMode.None;
        }

        public static void SendMediaKey(byte vk)
        {
            keybd_event(vk, 0, 0, UIntPtr.Zero);
            keybd_event(vk, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
        }

        public static void TriggerScreenshot()
        {
            keybd_event(VK_LWIN, 0, 0, UIntPtr.Zero);
            keybd_event(VK_LSHIFT, 0, 0, UIntPtr.Zero);
            keybd_event(VK_S, 0, 0, UIntPtr.Zero);
            keybd_event(VK_S, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
            keybd_event(VK_LSHIFT, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
            keybd_event(VK_LWIN, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
        }

        public static void TriggerStartMenu()
        {
            keybd_event(VK_LWIN, 0, 0, UIntPtr.Zero);
            keybd_event(VK_LWIN, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
        }

        public static void TriggerShowDesktop()
        {
            keybd_event(VK_LWIN, 0, 0, UIntPtr.Zero);
            keybd_event((byte)'D', 0, 0, UIntPtr.Zero);
            keybd_event((byte)'D', 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
            keybd_event(VK_LWIN, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
        }

        // =====================================================================
        // Taskbar & Window Enumeration Interop (macOS Dock)
        // =====================================================================
        public const int SW_HIDE = 0;
        public const int SW_SHOW = 5;
        public const int SW_MINIMIZE = 6;
        public const int SW_RESTORE = 9;
        public const uint GW_OWNER = 4;
        public const int GWL_STYLE = -16;
        public const int WS_VISIBLE = 0x10000000;
        public const int WS_EX_APPWINDOW = 0x00040000;
        public const uint WM_CLOSE = 0x0010;
        public const uint WM_GETICON = 0x007F;
        public const int ICON_BIG = 1;
        public const int ICON_SMALL2 = 2;
        public const int GCLP_HICON = -14;
        public const int GCLP_HICONSM = -34;
        public const uint SMTO_ABORTIFHUNG = 0x0002;
        public const int DWMWA_CLOAKED = 14;
        public const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
        public const uint SHGFI_ICON = 0x000000100;
        public const uint SHGFI_LARGEICON = 0x000000000;
        public const uint SHGFI_USEFILEATTRIBUTES = 0x000000010;
        public const uint SHGSI_ICON = 0x000000100;
        public const uint SHGSI_LARGEICON = 0x000000000;
        public const int SIID_RECYCLER = 31;
        public const int SIID_RECYCLERFULL = 32;

        public delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        public static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        public static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter, string lpszClass, string lpszWindow);

        [DllImport("user32.dll")]
        public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        public static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool BringWindowToTop(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        public static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll")]
        public static extern int GetWindowTextLength(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

        [DllImport("user32.dll")]
        public static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        public static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam,
            uint fuFlags, uint uTimeout, out IntPtr lpdwResult);

        [DllImport("user32.dll", EntryPoint = "GetClassLongPtr")]
        private static extern IntPtr GetClassLongPtr64(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "GetClassLong")]
        private static extern uint GetClassLong32(IntPtr hWnd, int nIndex);

        public static IntPtr GetClassLongSafe(IntPtr hWnd, int nIndex)
        {
            if (IntPtr.Size == 8) return GetClassLongPtr64(hWnd, nIndex);
            return new IntPtr(GetClassLong32(hWnd, nIndex));
        }

        [DllImport("user32.dll")]
        public static extern bool DestroyIcon(IntPtr hIcon);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, uint dwProcessId);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool CloseHandle(IntPtr hObject);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool QueryFullProcessImageName(IntPtr hProcess, int dwFlags, StringBuilder lpExeName, ref int lpdwSize);

        [DllImport("dwmapi.dll")]
        public static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        public struct SHFILEINFO
        {
            public IntPtr hIcon;
            public int iIcon;
            public uint dwAttributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string szDisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
            public string szTypeName;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct SHSTOCKICONINFO
        {
            public uint cbSize;
            public IntPtr hIcon;
            public int iSysImageIndex;
            public int iIcon;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string szPath;
        }

        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        public struct SHQUERYRBINFO
        {
            public int cbSize;
            public long i64Size;
            public long i64NumItems;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Auto)]
        public static extern IntPtr SHGetFileInfo(string pszPath, uint dwFileAttributes, ref SHFILEINFO psfi, uint cbFileInfo, uint uFlags);

        [DllImport("shell32.dll", SetLastError = false)]
        public static extern int SHGetStockIconInfo(int siid, uint uFlags, ref SHSTOCKICONINFO psii);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern int SHQueryRecycleBin(string pszRootPath, ref SHQUERYRBINFO pSHQueryRBInfo);

        public static string GetProcessPath(uint pid)
        {
            IntPtr hProc = IntPtr.Zero;
            try
            {
                hProc = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
                if (hProc == IntPtr.Zero) return null;
                StringBuilder sb = new StringBuilder(1024);
                int size = sb.Capacity;
                if (QueryFullProcessImageName(hProc, 0, sb, ref size))
                    return sb.ToString();
            }
            catch { }
            finally
            {
                if (hProc != IntPtr.Zero) CloseHandle(hProc);
            }
            return null;
        }

        public static bool IsWindowCloaked(IntPtr hwnd)
        {
            try
            {
                int cloaked = 0;
                if (DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, out cloaked, sizeof(int)) == 0)
                    return cloaked != 0;
            }
            catch { }
            return false;
        }

        public static bool IsRecycleBinEmpty()
        {
            try
            {
                SHQUERYRBINFO info = new SHQUERYRBINFO();
                info.cbSize = Marshal.SizeOf(typeof(SHQUERYRBINFO));
                if (SHQueryRecycleBin(null, ref info) == 0)
                    return info.i64NumItems == 0;
            }
            catch { }
            return true;
        }

        private static bool _taskbarHiddenByUs;

        public static void HideWindowsTaskbar()
        {
            try
            {
                IntPtr main = FindWindow("Shell_TrayWnd", null);
                if (main != IntPtr.Zero)
                {
                    ShowWindow(main, SW_HIDE);
                    _taskbarHiddenByUs = true;
                }
                IntPtr sec = IntPtr.Zero;
                while ((sec = FindWindowEx(IntPtr.Zero, sec, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero)
                {
                    ShowWindow(sec, SW_HIDE);
                    _taskbarHiddenByUs = true;
                }
            }
            catch { }
        }

        public static void ShowWindowsTaskbar()
        {
            try
            {
                IntPtr main = FindWindow("Shell_TrayWnd", null);
                if (main != IntPtr.Zero)
                    ShowWindow(main, SW_SHOW);
                IntPtr sec = IntPtr.Zero;
                while ((sec = FindWindowEx(IntPtr.Zero, sec, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero)
                    ShowWindow(sec, SW_SHOW);
                _taskbarHiddenByUs = false;
            }
            catch { }
        }

        public static void EnsureTaskbarRestored(bool restartExplorerIfNeeded)
        {
            ShowWindowsTaskbar();
            if (!restartExplorerIfNeeded) return;
            try
            {
                if (!IsTaskbarVisible())
                {
                    foreach (Process p in Process.GetProcessesByName("explorer"))
                    {
                        try { p.Kill(); } catch { }
                    }
                    Process.Start("explorer.exe");
                }
            }
            catch { }
        }

        public static bool IsTaskbarVisible()
        {
            try
            {
                IntPtr main = FindWindow("Shell_TrayWnd", null);
                return main != IntPtr.Zero && IsWindowVisible(main);
            }
            catch { return false; }
        }

        public static bool WasTaskbarHiddenByUs()
        {
            return _taskbarHiddenByUs;
        }

        public static void OpenUri(string uri)
        {
            try { Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true }); }
            catch { }
        }

        // System metrics state
        private static ulong _lastIdle;
        private static ulong _lastKernel;
        private static ulong _lastUser;
        private static bool _hasLastCpu;
        private static DateTime _lastGpuPoll = DateTime.MinValue;
        private static bool _gpuUnavailable;
        private static int _cachedGpuPct;
        private static int _cachedGpuTemp;
        private static string _cachedGpuName = "";
        private static bool _hasGpuStats;

        public static SystemStats ReadSystemStats(bool pollGpu)
        {
            SystemStats s = new SystemStats();

            FILETIME idle, kernel, user;
            if (GetSystemTimes(out idle, out kernel, out user))
            {
                ulong i = idle.ToUInt64();
                ulong k = kernel.ToUInt64();
                ulong u = user.ToUInt64();
                if (_hasLastCpu)
                {
                    ulong di = i - _lastIdle;
                    ulong dk = k - _lastKernel;
                    ulong du = u - _lastUser;
                    ulong total = dk + du;
                    if (total > 0)
                    {
                        double busy = (double)(total - di) * 100.0 / (double)total;
                        s.CpuPercent = Math.Max(0, Math.Min(100, busy));
                    }
                }
                _lastIdle = i;
                _lastKernel = k;
                _lastUser = u;
                _hasLastCpu = true;
            }

            MEMORYSTATUSEX mem = new MEMORYSTATUSEX();
            if (GlobalMemoryStatusEx(mem))
            {
                s.RamPercent = mem.dwMemoryLoad;
                s.RamTotalGb = mem.ullTotalPhys / (1024.0 * 1024.0 * 1024.0);
                s.RamUsedGb = (mem.ullTotalPhys - mem.ullAvailPhys) / (1024.0 * 1024.0 * 1024.0);
            }

            SYSTEM_POWER_STATUS pwr;
            if (GetSystemPowerStatus(out pwr))
            {
                if (pwr.BatteryFlag != 128 && pwr.BatteryFlag != 255 && pwr.BatteryLifePercent <= 100)
                {
                    s.HasBattery = true;
                    s.BatteryPercent = pwr.BatteryLifePercent;
                    s.IsCharging = (pwr.ACLineStatus == 1);
                }
            }

            if (pollGpu && (DateTime.UtcNow - _lastGpuPoll).TotalSeconds >= 2.5)
            {
                _lastGpuPoll = DateTime.UtcNow;
                System.Threading.ThreadPool.QueueUserWorkItem(delegate
                {
                    if (!_gpuUnavailable)
                    {
                        try
                        {
                            string smi = "nvidia-smi";
                            string sys32Smi = System.IO.Path.Combine(Environment.SystemDirectory, "nvidia-smi.exe");
                            string nvSmi = @"C:\Program Files\NVIDIA Corporation\NVSMI\nvidia-smi.exe";
                            if (System.IO.File.Exists(sys32Smi)) smi = sys32Smi;
                            else if (System.IO.File.Exists(nvSmi)) smi = nvSmi;

                            ProcessStartInfo psi = new ProcessStartInfo(smi, "--query-gpu=name,utilization.gpu,temperature.gpu --format=csv,noheader,nounits");
                            psi.UseShellExecute = false;
                            psi.RedirectStandardOutput = true;
                            psi.CreateNoWindow = true;
                            using (Process p = Process.Start(psi))
                            {
                                string line = p.StandardOutput.ReadLine();
                                p.WaitForExit(1500);
                                if (!string.IsNullOrEmpty(line))
                                {
                                    string[] parts = line.Split(',');
                                    if (parts.Length >= 3)
                                    {
                                        double util, temp;
                                        if (double.TryParse(parts[1].Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out util)
                                            && double.TryParse(parts[2].Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out temp))
                                        {
                                            _cachedGpuName = parts[0].Trim();
                                            _cachedGpuPct = (int)Math.Max(0, Math.Min(100, Math.Round(util)));
                                            _cachedGpuTemp = (int)Math.Max(0, Math.Round(temp));
                                            _hasGpuStats = true;
                                            return;
                                        }
                                    }
                                }
                            }
                        }
                        catch (System.ComponentModel.Win32Exception)
                        {
                            _gpuUnavailable = true;
                        }
                        catch
                        {
                        }
                    }

                    // Fallback: Windows GPU Engine Performance Counters (works for NVIDIA / AMD / Intel)
                    try
                    {
                        PerformanceCounterCategory cat = new PerformanceCounterCategory("GPU Engine");
                        string[] names = cat.GetInstanceNames();
                        List<PerformanceCounter> counters = new List<PerformanceCounter>();
                        for (int i = 0; i < names.Length; i++)
                        {
                            if (names[i].EndsWith("engtype_3D", StringComparison.OrdinalIgnoreCase))
                            {
                                counters.Add(new PerformanceCounter("GPU Engine", "Utilization Percentage", names[i], true));
                            }
                        }
                        if (counters.Count > 0)
                        {
                            for (int i = 0; i < counters.Count; i++) { try { counters[i].NextValue(); } catch { } }
                            System.Threading.Thread.Sleep(250);
                            float total = 0f;
                            for (int i = 0; i < counters.Count; i++)
                            {
                                try { total += counters[i].NextValue(); } catch { }
                                try { counters[i].Dispose(); } catch { }
                            }
                            _cachedGpuPct = (int)Math.Max(0, Math.Min(100, Math.Round(total)));
                            if (string.IsNullOrEmpty(_cachedGpuName)) _cachedGpuName = "GPU (3D Engine)";
                            _hasGpuStats = true;
                        }
                    }
                    catch { }
                });
            }

            s.HasGpuStats = _hasGpuStats;
            s.GpuPercent = _cachedGpuPct;
            s.GpuTempC = _cachedGpuTemp;
            s.GpuName = _cachedGpuName;
            return s;
        }

        // Power plan management via powercfg
        public const string POWER_SAVER_GUID = "a1841308-3541-4fab-bc81-f71556f20b4a";
        public const string POWER_BALANCED_GUID = "381b4222-f694-41f0-9685-ff5bb260df2e";
        public const string POWER_HIGH_PERF_GUID = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";
        public const string POWER_ULTIMATE_GUID = "e9a42b02-d5df-448d-aa00-03f14749eb61";

        public static string GetActivePowerPlanGuid()
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("powercfg", "/getactivescheme");
                psi.UseShellExecute = false;
                psi.RedirectStandardOutput = true;
                psi.CreateNoWindow = true;
                using (Process p = Process.Start(psi))
                {
                    string output = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(1500);
                    if (!string.IsNullOrEmpty(output))
                    {
                        System.Text.RegularExpressions.Match m = System.Text.RegularExpressions.Regex.Match(
                            output, @"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}");
                        if (m.Success) return m.Value.ToLowerInvariant();
                    }
                }
            }
            catch { }
            return "";
        }

        public static bool SetPowerPlan(string guid)
        {
            return SetPowerPlan(guid, null);
        }

        public static bool SetPowerPlan(string guid, string friendlyName)
        {
            string activeGuid = guid;
            if (RunPowerCfg("/setactive " + activeGuid)) return true;

            // Try matching an existing power scheme by name
            if (!string.IsNullOrEmpty(friendlyName))
            {
                string existing = FindPowerPlanGuidByName(friendlyName);
                if (!string.IsNullOrEmpty(existing) && RunPowerCfg("/setactive " + existing))
                    return true;
            }

            // Duplicate built-in hidden scheme (e.g. Ultimate Performance) and activate it
            string created = DuplicatePowerPlan(guid);
            if (!string.IsNullOrEmpty(created) && RunPowerCfg("/setactive " + created))
                return true;

            return false;
        }

        private static bool RunPowerCfg(string args)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("powercfg", args);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                using (Process p = Process.Start(psi))
                {
                    p.WaitForExit(2000);
                    return p.ExitCode == 0;
                }
            }
            catch { return false; }
        }

        private static string DuplicatePowerPlan(string guid)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("powercfg", "-duplicatescheme " + guid);
                psi.UseShellExecute = false;
                psi.RedirectStandardOutput = true;
                psi.CreateNoWindow = true;
                using (Process p = Process.Start(psi))
                {
                    string output = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(2000);
                    if (!string.IsNullOrEmpty(output))
                    {
                        System.Text.RegularExpressions.Match m = System.Text.RegularExpressions.Regex.Match(
                            output, @"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}");
                        if (m.Success) return m.Value.ToLowerInvariant();
                    }
                }
            }
            catch { }
            return "";
        }

        private static string FindPowerPlanGuidByName(string nameContains)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("powercfg", "/list");
                psi.UseShellExecute = false;
                psi.RedirectStandardOutput = true;
                psi.CreateNoWindow = true;
                using (Process p = Process.Start(psi))
                {
                    string output = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(2000);
                    if (!string.IsNullOrEmpty(output))
                    {
                        string[] lines = output.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                        for (int i = 0; i < lines.Length; i++)
                        {
                            if (lines[i].IndexOf(nameContains, StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                System.Text.RegularExpressions.Match m = System.Text.RegularExpressions.Regex.Match(
                                    lines[i], @"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}");
                                if (m.Success) return m.Value.ToLowerInvariant();
                            }
                        }
                    }
                }
            }
            catch { }
            return "";
        }

        public class NetAdapterInfo
        {
            public bool Connected { get; set; }
            public string Name { get; set; }
            public string Ip { get; set; }
            public long SpeedBps { get; set; }

            public string SpeedText
            {
                get
                {
                    if (!Connected || SpeedBps <= 0) return "";
                    double mbps = SpeedBps / 1000000.0;
                    if (mbps >= 1000.0) return string.Format("{0:0.#} Gbps", mbps / 1000.0);
                    return string.Format("{0:0} Mbps", mbps);
                }
            }
        }

        public class NetworkSummary
        {
            public NetAdapterInfo Ethernet { get; set; }
            public NetAdapterInfo Wifi { get; set; }
        }

        public static NetworkSummary ReadNetworkSummary()
        {
            NetworkSummary summary = new NetworkSummary();
            summary.Ethernet = new NetAdapterInfo { Name = "Ethernet", Connected = false };
            summary.Wifi = new NetAdapterInfo { Name = "Wi-Fi", Connected = false };
            try
            {
                foreach (System.Net.NetworkInformation.NetworkInterface ni in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.Loopback ||
                        ni.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.Tunnel)
                        continue;

                    bool isWifi = ni.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.Wireless80211;
                    bool isEth = ni.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.Ethernet ||
                                 ni.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.GigabitEthernet ||
                                 ni.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.FastEthernetT;

                    if (!isWifi && !isEth) continue;

                    bool isUp = ni.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up;
                    string ip = "";
                    if (isUp)
                    {
                        foreach (System.Net.NetworkInformation.UnicastIPAddressInformation ua in ni.GetIPProperties().UnicastAddresses)
                        {
                            if (ua.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
                            {
                                ip = ua.Address.ToString();
                                break;
                            }
                        }
                    }

                    NetAdapterInfo target = isWifi ? summary.Wifi : summary.Ethernet;
                    if (isUp || !target.Connected)
                    {
                        target.Connected = isUp;
                        target.Name = ni.Name;
                        target.Ip = ip;
                        target.SpeedBps = isUp ? ni.Speed : 0;
                    }
                }
            }
            catch { }
            return summary;
        }
    }

    // =========================================================================
    // Windows CoreAudio Interop (Volume, Global Mic Mute, Peak Meter, Switcher)
    // =========================================================================
    public static class CoreAudio
    {
        private const int eRender = 0;
        private const int eCapture = 1;
        private const int eConsole = 0;
        private const int eMultimedia = 1;
        private const int eCommunications = 2;
        private const int DEVICE_STATE_ACTIVE = 0x00000001;
        private const int STGM_READ = 0;

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        private class MMDeviceEnumeratorCom { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            int EnumAudioEndpoints(int dataFlow, int stateMask, out IMMDeviceCollection devices);
            int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice endpoint);
            int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
            int RegisterEndpointNotificationCallback(IntPtr client);
            int UnregisterEndpointNotificationCallback(IntPtr client);
        }

        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceCollection
        {
            int GetCount(out uint count);
            int Item(uint index, out IMMDevice device);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
            int OpenPropertyStore(int stgmAccess, out IPropertyStore props);
            int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
            int GetState(out int state);
        }

        [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IPropertyStore
        {
            int GetCount(out uint count);
            int GetAt(uint index, out PROPERTYKEY key);
            int GetValue(ref PROPERTYKEY key, out PROPVARIANT value);
            int SetValue(ref PROPERTYKEY key, ref PROPVARIANT value);
            int Commit();
        }

        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        private struct PROPERTYKEY
        {
            public Guid fmtid;
            public uint pid;
            public PROPERTYKEY(Guid g, uint p) { fmtid = g; pid = p; }
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct PROPVARIANT
        {
            [FieldOffset(0)] public ushort vt;
            [FieldOffset(8)] public IntPtr ptr;
        }

        [DllImport("ole32.dll")]
        private static extern int PropVariantClear(ref PROPVARIANT pvar);

        [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioEndpointVolume
        {
            int RegisterControlChangeNotify(IntPtr notify);
            int UnregisterControlChangeNotify(IntPtr notify);
            int GetChannelCount(out uint count);
            int SetMasterVolumeLevel(float levelDB, ref Guid eventContext);
            int SetMasterVolumeLevelScalar(float level, ref Guid eventContext);
            int GetMasterVolumeLevel(out float levelDB);
            int GetMasterVolumeLevelScalar(out float level);
            int SetChannelVolumeLevel(uint channel, float levelDB, ref Guid eventContext);
            int SetChannelVolumeLevelScalar(uint channel, float level, ref Guid eventContext);
            int GetChannelVolumeLevel(uint channel, out float levelDB);
            int GetChannelVolumeLevelScalar(uint channel, out float level);
            int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid eventContext);
            int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
        }

        [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioMeterInformation
        {
            int GetPeakValue(out float peak);
        }

        // Undocumented IPolicyConfig used by EarTrumpet / SoundSwitch / NotchPixel for 1-click default device switch
        [ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")]
        private class PolicyConfigClientCom { }

        [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IPolicyConfig
        {
            int GetMixFormat([MarshalAs(UnmanagedType.LPWStr)] string deviceId, IntPtr format);
            int GetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string deviceId, int def, IntPtr format);
            int ResetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string deviceId);
            int SetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string deviceId, IntPtr format, IntPtr mixFormat);
            int GetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string deviceId, int def, IntPtr min, IntPtr max);
            int SetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string deviceId, IntPtr period);
            int GetShareMode([MarshalAs(UnmanagedType.LPWStr)] string deviceId, IntPtr mode);
            int SetShareMode([MarshalAs(UnmanagedType.LPWStr)] string deviceId, IntPtr mode);
            int GetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string deviceId, int bFx, IntPtr key, IntPtr pv);
            int SetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string deviceId, int bFx, IntPtr key, IntPtr pv);
            int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string deviceId, int role);
            int SetEndpointVisibility([MarshalAs(UnmanagedType.LPWStr)] string deviceId, int visible);
        }

        private static readonly Guid IID_IAudioEndpointVolume = new Guid("5CDF2C82-841E-4546-9722-0CF74078229A");
        private static readonly Guid IID_IAudioMeterInformation = new Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064");
        private static readonly PROPERTYKEY PKEY_Device_FriendlyName = new PROPERTYKEY(new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), 14);

        private static IAudioEndpointVolume GetEndpointVolume(int dataFlow)
        {
            try
            {
                IMMDeviceEnumerator enumerator = (IMMDeviceEnumerator)(new MMDeviceEnumeratorCom());
                IMMDevice device;
                enumerator.GetDefaultAudioEndpoint(dataFlow, eMultimedia, out device);
                if (device == null) return null;
                Guid iid = IID_IAudioEndpointVolume;
                object o;
                device.Activate(ref iid, 23, IntPtr.Zero, out o);
                Marshal.ReleaseComObject(device);
                Marshal.ReleaseComObject(enumerator);
                return o as IAudioEndpointVolume;
            }
            catch { return null; }
        }

        public static double GetMasterVolume()
        {
            try
            {
                IAudioEndpointVolume v = GetEndpointVolume(eRender);
                if (v == null) return 0.5;
                float level = 0;
                v.GetMasterVolumeLevelScalar(out level);
                Marshal.ReleaseComObject(v);
                return Math.Max(0, Math.Min(1, level));
            }
            catch { return 0.5; }
        }

        public static void SetMasterVolume(double level)
        {
            try
            {
                IAudioEndpointVolume v = GetEndpointVolume(eRender);
                if (v == null) return;
                Guid ctx = Guid.Empty;
                v.SetMasterVolumeLevelScalar((float)Math.Max(0, Math.Min(1, level)), ref ctx);
                Marshal.ReleaseComObject(v);
            }
            catch { }
        }

        public static bool GetMasterMute()
        {
            try
            {
                IAudioEndpointVolume v = GetEndpointVolume(eRender);
                if (v == null) return false;
                bool mute = false;
                v.GetMute(out mute);
                Marshal.ReleaseComObject(v);
                return mute;
            }
            catch { return false; }
        }

        public static void SetMasterMute(bool mute)
        {
            try
            {
                IAudioEndpointVolume v = GetEndpointVolume(eRender);
                if (v == null) return;
                Guid ctx = Guid.Empty;
                v.SetMute(mute, ref ctx);
                Marshal.ReleaseComObject(v);
            }
            catch { }
        }

        public static bool GetMicMute()
        {
            try
            {
                IAudioEndpointVolume v = GetEndpointVolume(eCapture);
                if (v == null) return false;
                bool mute = false;
                v.GetMute(out mute);
                Marshal.ReleaseComObject(v);
                return mute;
            }
            catch { return false; }
        }

        public static bool ToggleMicMute()
        {
            try
            {
                bool next = !GetMicMute();
                SetAllMicrophonesMute(next);
                return next;
            }
            catch { return false; }
        }

        public static void SetAllMicrophonesMute(bool mute)
        {
            try
            {
                IMMDeviceEnumerator enumerator = (IMMDeviceEnumerator)(new MMDeviceEnumeratorCom());
                IMMDeviceCollection col;
                enumerator.EnumAudioEndpoints(eCapture, DEVICE_STATE_ACTIVE, out col);
                uint count = 0;
                col.GetCount(out count);
                Guid ctx = Guid.Empty;
                for (uint i = 0; i < count; i++)
                {
                    IMMDevice dev;
                    col.Item(i, out dev);
                    if (dev != null)
                    {
                        try
                        {
                            Guid iid = IID_IAudioEndpointVolume;
                            object o;
                            dev.Activate(ref iid, 23, IntPtr.Zero, out o);
                            IAudioEndpointVolume vol = o as IAudioEndpointVolume;
                            if (vol != null)
                            {
                                vol.SetMute(mute, ref ctx);
                                Marshal.ReleaseComObject(vol);
                            }
                        }
                        catch { }
                        Marshal.ReleaseComObject(dev);
                    }
                }
                Marshal.ReleaseComObject(col);
                Marshal.ReleaseComObject(enumerator);
            }
            catch { }
        }

        public static double GetOutputPeakLevel()
        {
            try
            {
                IMMDeviceEnumerator enumerator = (IMMDeviceEnumerator)(new MMDeviceEnumeratorCom());
                IMMDevice device;
                enumerator.GetDefaultAudioEndpoint(eRender, eMultimedia, out device);
                if (device == null) return 0;
                Guid iid = IID_IAudioMeterInformation;
                object o;
                device.Activate(ref iid, 23, IntPtr.Zero, out o);
                IAudioMeterInformation meter = o as IAudioMeterInformation;
                float peak = 0;
                if (meter != null)
                {
                    meter.GetPeakValue(out peak);
                    Marshal.ReleaseComObject(meter);
                }
                Marshal.ReleaseComObject(device);
                Marshal.ReleaseComObject(enumerator);
                return Math.Max(0, Math.Min(1, peak));
            }
            catch { return 0; }
        }

        public static List<AudioDeviceItem> ListDevices(bool isInput)
        {
            List<AudioDeviceItem> list = new List<AudioDeviceItem>();
            try
            {
                int flow = isInput ? eCapture : eRender;
                IMMDeviceEnumerator enumerator = (IMMDeviceEnumerator)(new MMDeviceEnumeratorCom());
                string defaultId = "";
                try
                {
                    IMMDevice defDev;
                    enumerator.GetDefaultAudioEndpoint(flow, eMultimedia, out defDev);
                    if (defDev != null)
                    {
                        defDev.GetId(out defaultId);
                        Marshal.ReleaseComObject(defDev);
                    }
                }
                catch { }

                IMMDeviceCollection col;
                enumerator.EnumAudioEndpoints(flow, DEVICE_STATE_ACTIVE, out col);
                uint count = 0;
                col.GetCount(out count);
                for (uint i = 0; i < count; i++)
                {
                    IMMDevice dev;
                    col.Item(i, out dev);
                    if (dev == null) continue;
                    string id;
                    dev.GetId(out id);
                    string name = "Audio Device";
                    try
                    {
                        IPropertyStore store;
                        dev.OpenPropertyStore(STGM_READ, out store);
                        PROPERTYKEY key = PKEY_Device_FriendlyName;
                        PROPVARIANT val;
                        store.GetValue(ref key, out val);
                        if (val.vt == 31 && val.ptr != IntPtr.Zero) // VT_LPWSTR
                            name = Marshal.PtrToStringUni(val.ptr);
                        PropVariantClear(ref val);
                        Marshal.ReleaseComObject(store);
                    }
                    catch { }
                    list.Add(new AudioDeviceItem
                    {
                        Id = id,
                        Name = name,
                        IsDefault = string.Equals(id, defaultId, StringComparison.OrdinalIgnoreCase),
                        IsInput = isInput
                    });
                    Marshal.ReleaseComObject(dev);
                }
                Marshal.ReleaseComObject(col);
                Marshal.ReleaseComObject(enumerator);
            }
            catch { }
            return list;
        }

        public static bool SetDefaultDevice(string deviceId)
        {
            try
            {
                IPolicyConfig pc = (IPolicyConfig)(new PolicyConfigClientCom());
                pc.SetDefaultEndpoint(deviceId, eConsole);
                pc.SetDefaultEndpoint(deviceId, eMultimedia);
                pc.SetDefaultEndpoint(deviceId, eCommunications);
                Marshal.ReleaseComObject(pc);
                return true;
            }
            catch { return false; }
        }
    }
}
