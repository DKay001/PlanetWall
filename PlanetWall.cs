// 布谷壁纸（PlanetWall）主程序：桌面嵌入 + 热键切换 + 音频控制
// 编译目标：.NET Framework 4.x（用 Windows 自带的 csc.exe，见 build.bat）
// 需要以管理员身份运行（跨进程 SetParent / 控制音量需要管理员权限）。
//
// 使用说明见同目录「使用说明.md」。

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace PlanetWall
{
    // ============ 1. Win32 原生函数与常量 ============
    static class Native
    {
        public const int GWL_STYLE = -16;

        public const long WS_CAPTION     = 0x00C00000L;
        public const long WS_THICKFRAME  = 0x00040000L;
        public const long WS_SYSMENU     = 0x00080000L;
        public const long WS_MINIMIZEBOX = 0x00020000L;
        public const long WS_MAXIMIZEBOX = 0x00010000L;
        public const long WS_BORDER      = 0x00800000L;
        public const long WS_DLGFRAME    = 0x00400000L;

        public const uint SWP_NOSIZE       = 0x0001;
        public const uint SWP_NOMOVE       = 0x0002;
        public const uint SWP_NOZORDER     = 0x0004;
        public const uint SWP_FRAMECHANGED = 0x0020;
        public const uint SWP_SHOWWINDOW   = 0x0040;

        public const int SW_HIDE = 0;
        public const int SW_SHOW = 5;
        public const int SW_RESTORE = 9;

        public const uint MOD_ALT     = 0x0001;
        public const uint MOD_CONTROL = 0x0002;
        public const uint MOD_SHIFT   = 0x0004;
        public const uint MOD_WIN     = 0x0008;
        public const int  WM_HOTKEY   = 0x0312;

        public const byte VK_MENU   = 0x12;
        public const byte VK_RETURN = 0x0D;
        public const uint KEYEVENTF_KEYUP = 0x0002;

        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowEx(IntPtr parent, IntPtr childAfter, string cls, string title);
        [DllImport("user32.dll", SetLastError = true)] public static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam, uint flags, uint timeout, out IntPtr result);
        [DllImport("user32.dll")] public static extern IntPtr SetParent(IntPtr child, IntPtr newParent);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr", SetLastError = true)] public static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int index);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr", SetLastError = true)] public static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int index, IntPtr newLong);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int cmd);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out int pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowTextLength(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint mods, uint vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
        [DllImport("user32.dll")] public static extern bool EnumChildWindows(IntPtr hWndParent, EnumWindowsProc cb, IntPtr lParam);
        [DllImport("user32.dll", EntryPoint = "GetClassNameW", CharSet = CharSet.Unicode, ExactSpelling = true)] static extern int GetClassNameW(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        public static string GetClassName(IntPtr hWnd)
        {
            var sb = new StringBuilder(256);
            GetClassNameW(hWnd, sb, sb.Capacity);
            return sb.ToString();
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT { public int Left, Top, Right, Bottom; }

        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
        [DllImport("user32.dll")] public static extern IntPtr GetParent(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern IntPtr SetFocus(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] public static extern bool SetLayeredWindowAttributes(IntPtr hWnd, uint crKey, byte bAlpha, uint dwFlags);
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr hIcon);
        [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] public static extern bool ReleaseCapture();
        [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X; public int Y; }
        [DllImport("user32.dll")] public static extern IntPtr MonitorFromPoint(POINT pt, uint flags);
        [DllImport("shcore.dll")] public static extern int GetDpiForMonitor(IntPtr hmon, int dpiType, out uint dpiX, out uint dpiY);
        [DllImport("shcore.dll")] public static extern int GetProcessDpiAwareness(IntPtr hprocess, out int value);

        public const int GWL_EXSTYLE = -20;
        public const long WS_EX_LAYERED = 0x00080000L;
        public const uint LWA_ALPHA = 0x2;

        // 找到"壁纸层 WorkerW"并顺带拿到"桌面图标层 SHELLDLL_DefView"句柄
        public static IntPtr GetWallpaperWorkerW(out IntPtr defView)
        {
            defView = IntPtr.Zero;
            IntPtr progman = FindWindow("Progman", null);
            if (progman == IntPtr.Zero)
            {
                Log.Write("WorkerW 诊断: 未找到 Progman");
                return IntPtr.Zero;
            }

            // 图标层 SHELLDLL_DefView 是 Progman 的子窗口
            defView = FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);

            // 首选：Progman 直接子窗口中"可见"的 WorkerW（真正画壁纸的层）
            IntPtr childWorker = FindVisibleChildWorkerW(progman);
            if (childWorker != IntPtr.Zero)
            {
                Log.Write("WorkerW 诊断: 使用 Progman 可见子 WorkerW " + childWorker);
                return childWorker;
            }

            // 否则发送 0x052C 让系统生成 WorkerW，再找一次
            IntPtr res;
            SendMessageTimeout(progman, 0x052C, new IntPtr(0xD), new IntPtr(0x1), 0x0000, 1000, out res);
            childWorker = FindVisibleChildWorkerW(progman);
            if (childWorker != IntPtr.Zero)
            {
                Log.Write("WorkerW 诊断: 发送 0x052C 后找到可见子 WorkerW " + childWorker);
                return childWorker;
            }

            // 回退：顶层可见、且不带 DefView 的 WorkerW
            IntPtr fallback = IntPtr.Zero;
            EnumWindows((h, l) =>
            {
                if (GetClassName(h) == "WorkerW" && IsWindowVisible(h) &&
                    FindWindowEx(h, IntPtr.Zero, "SHELLDLL_DefView", null) == IntPtr.Zero)
                { fallback = h; return false; }
                return true;
            }, IntPtr.Zero);

            Log.Write("WorkerW 诊断: 回退使用顶层 WorkerW " + fallback);
            return fallback;
        }

        static IntPtr FindVisibleChildWorkerW(IntPtr parent)
        {
            IntPtr found = IntPtr.Zero;
            EnumChildWindows(parent, (h, l) =>
            {
                if (GetClassName(h) == "WorkerW" && IsWindowVisible(h)) { found = h; return false; }
                return true;
            }, IntPtr.Zero);
            return found;
        }

        public static void SetDesktopIconsVisible(bool visible)
        {
            IntPtr defView;
            GetWallpaperWorkerW(out defView);
            if (defView != IntPtr.Zero)
                ShowWindow(defView, visible ? SW_SHOW : SW_HIDE);
        }
    }

    // ============ 2. 游戏窗口：定位 / 嵌入 / 还原 ============
    static class Game
    {
        static IntPtr _window = IntPtr.Zero;
        static IntPtr _origStyle = IntPtr.Zero;
        static Native.RECT _origRect;
        static bool _embedded = false;
        static bool _savedOriginal = false;
        static string _ensuredForProcess;

        public static IntPtr Window { get { return _window; } }
        public static bool Embedded { get { return _embedded; } }

        static string _overrideProcessName;

        public static void SetProcess(string name)
        {
            _overrideProcessName = name;
            _window = IntPtr.Zero;
            _origStyle = IntPtr.Zero;
            _savedOriginal = false;
            Log.Write("目标进程切换为: " + name);
        }

        public static string ProcessName
        {
            get
            {
                if (!string.IsNullOrEmpty(_overrideProcessName)) return _overrideProcessName;
                string n = Config.Get("processName");
                if (string.IsNullOrEmpty(n))
                {
                    try { n = Path.GetFileNameWithoutExtension(Config.Get("gamePath")); }
                    catch { n = "PetitPlanet"; }
                }
                return n;
            }
        }

        public static uint GetPid()
        {
            foreach (Process p in Process.GetProcesses())
                if (p.ProcessName.Equals(ProcessName, StringComparison.OrdinalIgnoreCase))
                    return (uint)p.Id;
            return 0;
        }

        public static Screen TargetScreen()
        {
            string t = Config.Get("targetDisplay");
            if (string.IsNullOrEmpty(t) || t.Equals("primary", StringComparison.OrdinalIgnoreCase))
                return Screen.PrimaryScreen;
            foreach (Screen s in Screen.AllScreens)
                if (s.DeviceName.Equals(t, StringComparison.OrdinalIgnoreCase))
                    return s;
            return Screen.PrimaryScreen;
        }

        static IntPtr FindWindowOfProcess(int pid)
        {
            IntPtr found = IntPtr.Zero;
            Native.EnumWindows((h, l) =>
            {
                int wp;
                Native.GetWindowThreadProcessId(h, out wp);
                if (wp == pid && Native.IsWindowVisible(h) && Native.GetWindowTextLength(h) > 0)
                {
                    found = h;
                    return false; // 找到即停
                }
                return true;
            }, IntPtr.Zero);
            return found;
        }

        public static IntPtr FindWindow()
        {
            string pn = ProcessName;
            // 先按进程名 + 主窗口句柄
            foreach (Process p in Process.GetProcesses())
            {
                if (p.ProcessName.Equals(pn, StringComparison.OrdinalIgnoreCase) && p.MainWindowHandle != IntPtr.Zero)
                    return p.MainWindowHandle;
            }
            // 再枚举顶层窗口按 PID 匹配
            foreach (Process p in Process.GetProcesses())
            {
                if (p.ProcessName.Equals(pn, StringComparison.OrdinalIgnoreCase))
                {
                    IntPtr h = FindWindowOfProcess(p.Id);
                    if (h != IntPtr.Zero) return h;
                }
            }
            // 游戏可能已嵌入壁纸层（成了子窗口），再搜所有顶层窗口的子窗口
            foreach (Process p in Process.GetProcesses())
            {
                if (p.ProcessName.Equals(pn, StringComparison.OrdinalIgnoreCase))
                {
                    IntPtr h = FindChildWindowOfProcess(p.Id);
                    if (h != IntPtr.Zero) return h;
                }
            }
            return IntPtr.Zero;
        }

        static IntPtr FindChildWindowOfProcess(int pid)
        {
            IntPtr found = IntPtr.Zero;
            Native.EnumWindows((top, l) =>
            {
                Native.EnumChildWindows(top, (ch, l2) =>
                {
                    int wp;
                    Native.GetWindowThreadProcessId(ch, out wp);
                    if (wp == pid && Native.IsWindowVisible(ch))
                    {
                        found = ch;
                        return false;
                    }
                    return true;
                }, IntPtr.Zero);
                return found == IntPtr.Zero;
            }, IntPtr.Zero);
            return found;
        }

        public static void Embed()
        {
            IntPtr w = FindWindow();
            if (w == IntPtr.Zero) { Log.Write("未找到游戏窗口（进程名：" + ProcessName + "）"); return; }

            // 若游戏已是壁纸层子窗口（上次异常退出的残留），先拆出并复位成普通窗口
            IntPtr parent = Native.GetParent(w);
            if (parent != IntPtr.Zero && Native.GetClassName(parent) == "WorkerW")
            {
                Native.SetParent(w, IntPtr.Zero);
                long def = Native.WS_CAPTION | Native.WS_THICKFRAME | Native.WS_SYSMENU
                         | Native.WS_MINIMIZEBOX | Native.WS_MAXIMIZEBOX | 0x10000000L; // + WS_VISIBLE
                Native.SetWindowLongPtr(w, Native.GWL_STYLE, new IntPtr(def));
                Rectangle tb = TargetScreen().Bounds;
                Native.SetWindowPos(w, IntPtr.Zero, tb.Left, tb.Top, tb.Width, tb.Height,
                                    Native.SWP_NOZORDER | Native.SWP_FRAMECHANGED | Native.SWP_SHOWWINDOW);
                Log.Write("检测到游戏已嵌入壁纸层，已先拆出复位");
            }

            // 若游戏不在窗口模式，先切换至窗口模式
            EnsureWindowed(w);

            // 切换后窗口句柄可能变化，重新查找
            w = FindWindow();
            if (w == IntPtr.Zero) { Log.Write("切换窗口模式后未找到游戏窗口"); return; }

            _window = w;
            if (!_savedOriginal)
            {
                _origStyle = Native.GetWindowLongPtr(w, Native.GWL_STYLE);
                Native.GetWindowRect(w, out _origRect);
                _savedOriginal = true;
            }

            // 去掉标题栏/边框/最大化最小化按钮 → 无边框
            long style = _origStyle.ToInt64();
            style &= ~(Native.WS_CAPTION | Native.WS_THICKFRAME | Native.WS_SYSMENU
                     | Native.WS_MINIMIZEBOX | Native.WS_MAXIMIZEBOX | Native.WS_BORDER | Native.WS_DLGFRAME);
            Native.SetWindowLongPtr(w, Native.GWL_STYLE, new IntPtr(style));

            IntPtr defView;
            IntPtr workerw = Native.GetWallpaperWorkerW(out defView);
            if (workerw == IntPtr.Zero)
            {
                Log.Write("未找到壁纸层 WorkerW，回退窗口样式");
                Native.SetWindowLongPtr(w, Native.GWL_STYLE, _origStyle);
                return;
            }

            Native.SetParent(w, workerw);
            Rectangle b = TargetScreen().Bounds;          // 目标屏在虚拟桌面中的位置
            Native.RECT wr;
            Native.GetWindowRect(workerw, out wr);        // WorkerW 覆盖的整个虚拟桌面
            int x = b.Left - wr.Left;                     // 换算成 WorkerW 内部坐标
            int y = b.Top - wr.Top;
            Native.SetWindowPos(w, IntPtr.Zero, x, y, b.Width, b.Height,
                                Native.SWP_NOZORDER | Native.SWP_FRAMECHANGED | Native.SWP_SHOWWINDOW);
            _embedded = true;
            Log.Write("已嵌入壁纸层（目标屏 " + b.Width + "x" + b.Height + "，位置 " + x + "," + y + "）");
        }

        public static void Restore()
        {
            if (_window == IntPtr.Zero) return;
            Log.Write("还原开始(操作模式): 窗口=" + _window);

            Native.SetParent(_window, IntPtr.Zero);

            // 铺满目标屏（屏幕坐标），保持无边框，方便全屏操作
            Rectangle tb = TargetScreen().Bounds;
            Native.SetWindowPos(_window, IntPtr.Zero, tb.Left, tb.Top, tb.Width, tb.Height,
                                Native.SWP_NOZORDER | Native.SWP_FRAMECHANGED | Native.SWP_SHOWWINDOW);

            Native.RECT rr;
            Native.GetWindowRect(_window, out rr);
            Log.Write(string.Format("还原后: parent={0} rect=({1},{2},{3},{4}) visible={5}",
                Native.GetParent(_window), rr.Left, rr.Top, rr.Right, rr.Bottom, Native.IsWindowVisible(_window)));

            BringToFront(_window);
            _embedded = false;
            Log.Write("已还原为普通窗口（铺满目标屏）");
        }

        public static void RestoreToNormal()
        {
            if (_window == IntPtr.Zero) return;
            Log.Write("还原为原始窗口: 窗口=" + _window);

            Native.SetParent(_window, IntPtr.Zero);
            if (_origStyle != IntPtr.Zero)
                Native.SetWindowLongPtr(_window, Native.GWL_STYLE, _origStyle);

            if (_origRect.Right > _origRect.Left && _origRect.Bottom > _origRect.Top)
            {
                Native.SetWindowPos(_window, IntPtr.Zero,
                    _origRect.Left, _origRect.Top,
                    _origRect.Right - _origRect.Left, _origRect.Bottom - _origRect.Top,
                    Native.SWP_NOZORDER | Native.SWP_FRAMECHANGED | Native.SWP_SHOWWINDOW);
            }

            BringToFront(_window);
            _embedded = false;
            Log.Write("已还原为原始窗口");
        }

        static void BringToFront(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return;
            Native.ShowWindow(hwnd, Native.SW_RESTORE);
            Native.ShowWindow(hwnd, Native.SW_SHOW);
            // 先 Alt 一下解除前台锁，让跨进程 SetForegroundWindow 能生效
            Native.keybd_event(Native.VK_MENU, 0, 0, UIntPtr.Zero);
            Native.keybd_event(Native.VK_MENU, 0, Native.KEYEVENTF_KEYUP, UIntPtr.Zero);
            // 置顶再取消置顶，把窗口顶到 Z 序最上层
            Native.SetWindowPos(hwnd, new IntPtr(-1), 0, 0, 0, 0,
                                Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_SHOWWINDOW);
            Native.SetWindowPos(hwnd, new IntPtr(-2), 0, 0, 0, 0,
                                Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_SHOWWINDOW);
            bool fg = Native.SetForegroundWindow(hwnd);
            Native.SetFocus(hwnd);
            Log.Write("BringToFront: SetForegroundWindow=" + fg);
        }

        public static bool IsWindowed(IntPtr w)
        {
            if (w == IntPtr.Zero) return false;
            long style = Native.GetWindowLongPtr(w, Native.GWL_STYLE).ToInt64();
            return (style & Native.WS_CAPTION) != 0; // 有标题栏 = 窗口模式
        }

        static void EnsureWindowed(IntPtr w)
        {
            string pn = ProcessName;
            if (pn == _ensuredForProcess) return; // 本进程已检测过，避免重复切换
            _ensuredForProcess = pn;

            if (IsWindowed(w)) return; // 已是窗口模式

            Log.Write("检测到游戏非窗口模式，发送 Alt+Enter 切换");
            SendAltEnter();

            for (int i = 0; i < 10; i++)
            {
                System.Threading.Thread.Sleep(500);
                IntPtr w2 = FindWindow();
                if (w2 == IntPtr.Zero) continue;
                if (IsWindowed(w2)) { Log.Write("已切换至窗口模式"); return; }
            }
            Log.Write("Alt+Enter 后仍未检测到窗口模式，继续尝试嵌入");
        }

        public static void SendAltEnter()
        {
            IntPtr w = FindWindow();
            if (w == IntPtr.Zero) { Log.Write("未找到游戏窗口，无法发送 Alt+Enter"); return; }
            Native.SetForegroundWindow(w);
            System.Threading.Thread.Sleep(120);
            Native.keybd_event(Native.VK_MENU, 0, 0, UIntPtr.Zero);
            Native.keybd_event(Native.VK_RETURN, 0, 0, UIntPtr.Zero);
            Native.keybd_event(Native.VK_RETURN, 0, Native.KEYEVENTF_KEYUP, UIntPtr.Zero);
            Native.keybd_event(Native.VK_MENU, 0, Native.KEYEVENTF_KEYUP, UIntPtr.Zero);
            Log.Write("已发送 Alt+Enter（切换全屏/窗口）");
        }

        public static void SwitchToWindowed()
        {
            IntPtr w = FindWindow();
            if (w == IntPtr.Zero) { Log.Write("未找到游戏窗口"); return; }
            if (IsWindowed(w)) { Log.Write("游戏已是窗口模式，无需切换"); return; }
            Log.Write("游戏为全屏/无边框，发送 Alt+Enter 切为窗口模式");
            SendAltEnter();
        }

        public static void SwitchToFullscreen()
        {
            IntPtr w = FindWindow();
            if (w == IntPtr.Zero) { Log.Write("未找到游戏窗口"); return; }
            if (!IsWindowed(w)) { Log.Write("游戏已是全屏模式，无需切换"); return; }
            Log.Write("游戏为窗口模式，发送 Alt+Enter 切为全屏");
            SendAltEnter();
        }
    }

    // ============ 3. 音频控制（CoreAudio：按进程调音量/静音） ============
    static class Audio
    {
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        class MMDeviceEnumerator { }

        [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceEnumerator
        {
            [PreserveSig] int EnumAudioEndpoints(int dataFlow, uint stateMask, out IntPtr devices);
            [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice endpoint);
            [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
            [PreserveSig] int RegisterEndpointNotificationCallback(IntPtr client);
            [PreserveSig] int UnregisterEndpointNotificationCallback(IntPtr client);
        }

        [Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDevice
        {
            [PreserveSig] int Activate(ref Guid iid, uint clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
            [PreserveSig] int OpenPropertyStore(uint access, out IntPtr store);
            [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
            [PreserveSig] int GetState(out uint state);
        }

        [Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioSessionManager2
        {
            // 注意：IAudioSessionManager2 继承自 IAudioSessionManager，前 4 个方法是继承来的，
            // GetSessionEnumerator 是第 5 个方法，顺序不能错（否则 vtable 错位导致崩溃）
            [PreserveSig] int GetAudioSessionControl(ref Guid sessionGuid, uint streamFlags, out IAudioSessionControl control);
            [PreserveSig] int GetSimpleAudioVolume(ref Guid sessionGuid, uint streamFlags, out ISimpleAudioVolume volume);
            [PreserveSig] int RegisterSessionNotification(IntPtr client);
            [PreserveSig] int UnregisterSessionNotification(IntPtr client);
            [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator enumerator);
        }

        [Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioSessionEnumerator
        {
            [PreserveSig] int GetCount(out int count);
            [PreserveSig] int GetSession(int index, out IAudioSessionControl session);
        }

        [Guid("F4B1A599-7266-4319-A8CA-E70ACB11E8CD"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioSessionControl
        {
            [PreserveSig] int GetState(out int state);
            [PreserveSig] int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string name);
            [PreserveSig] int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string value, ref Guid eventContext);
            [PreserveSig] int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string path);
            [PreserveSig] int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string value, ref Guid eventContext);
            [PreserveSig] int GetGroupingParam(out Guid groupingId);
            [PreserveSig] int SetGroupingParam(ref Guid overrideId, ref Guid eventContext);
            [PreserveSig] int RegisterAudioSessionNotification(IntPtr client);
            [PreserveSig] int UnregisterAudioSessionNotification(IntPtr client);
        }

        [Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioSessionControl2 : IAudioSessionControl
        {
            [PreserveSig] int GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
            [PreserveSig] int GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
            [PreserveSig] int GetProcessId(out uint pid);
            [PreserveSig] int IsSystemSoundsSession();
            [PreserveSig] int SetDuckingPreference(bool optOut);
        }

        [Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ISimpleAudioVolume
        {
            [PreserveSig] int SetMasterVolume(float level, ref Guid eventContext);
            [PreserveSig] int GetMasterVolume(out float level);
            [PreserveSig] int SetMute(bool mute, ref Guid eventContext);
            [PreserveSig] int GetMute(out bool mute);
        }

        static ISimpleAudioVolume FindGameVolume(uint pid)
        {
            try
            {
                var de = (IMMDeviceEnumerator)(new MMDeviceEnumerator());
                IMMDevice device;
                if (de.GetDefaultAudioEndpoint(0 /*eRender*/, 1 /*eMultimedia*/, out device) != 0)
                    return null;

                object o;
                Guid iid = new Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F");
                if (device.Activate(ref iid, 0x1 /*CLSCTX_INPROC_SERVER*/, IntPtr.Zero, out o) != 0)
                    return null;

                var mgr = (IAudioSessionManager2)o;
                IAudioSessionEnumerator en;
                if (mgr.GetSessionEnumerator(out en) != 0) return null;

                int count;
                if (en.GetCount(out count) != 0) return null;

                for (int i = 0; i < count; i++)
                {
                    IAudioSessionControl ctl;
                    if (en.GetSession(i, out ctl) != 0) continue;
                    var ctl2 = ctl as IAudioSessionControl2;
                    if (ctl2 == null) continue;
                    uint spid;
                    if (ctl2.GetProcessId(out spid) != 0) continue;
                    if (spid == pid)
                    {
                        var vol = ctl as ISimpleAudioVolume;
                        if (vol != null) return vol;
                    }
                }
            }
            catch (Exception e) { Log.Write("音频控制异常: " + e.Message); }
            return null;
        }

        public static bool SetMute(uint pid, bool mute)
        {
            var v = FindGameVolume(pid);
            if (v == null) { Log.Write("未找到游戏音频会话（进程可能尚未发声）"); return false; }
            try
            {
                Guid ctx = Guid.Empty;
                int hr = v.SetMute(mute, ref ctx);
                Log.Write("静音=" + mute + " (hr=0x" + hr.ToString("X8") + ")");
                return hr == 0;
            }
            catch (Exception e) { Log.Write("静音设置异常: " + e.Message); return false; }
        }

        public static bool SetVolume(uint pid, float level)
        {
            var v = FindGameVolume(pid);
            if (v == null) { Log.Write("未找到游戏音频会话（进程可能尚未发声）"); return false; }
            try
            {
                Guid ctx = Guid.Empty;
                int hr = v.SetMasterVolume(level, ref ctx);
                Log.Write("音量=" + (int)(level * 100) + "% (hr=0x" + hr.ToString("X8") + ")");
                return hr == 0;
            }
            catch (Exception e) { Log.Write("音量设置异常: " + e.Message); return false; }
        }
    }

    // ============ 4. 配置（INI：key=value） ============
    static class Config
    {
        static readonly Dictionary<string, string> _d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static readonly string _path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config.ini");

        static void Default(string k, string v) { if (!_d.ContainsKey(k)) _d[k] = v; }

        public static void Load()
        {
            Default("gamePath", @"F:\Program Files\miHoYo Launcher\games\PetitPlanet Game\PetitPlanet.exe");
            Default("processName", "PetitPlanet");
            Default("hotkeyToggle", "Ctrl+Alt+G");
            Default("hotkeyExit", "Ctrl+Alt+X");
            Default("operateMode", "hideicons"); // hideicons = 隐藏图标直接操作（推荐）；front = 还原成普通窗口
            Default("targetDisplay", "primary");
            Default("autoWindowed", "true");
            Default("statusTip", "true");
            Default("showDesktopOnOperate", "false");
            Default("autoStart", "false");
            Default("autoStartDelay", "20");
            Default("autoLaunchGame", "false");
            Default("mute", "false");
            Default("volume", "60");

            if (File.Exists(_path))
            {
                foreach (string raw in File.ReadAllLines(_path))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#") || line.StartsWith(";")) continue;
                    int i = line.IndexOf('=');
                    if (i < 0) continue;
                    string k = line.Substring(0, i).Trim();
                    string v = line.Substring(i + 1).Trim();
                    if (k.Length > 0) _d[k] = v;
                }
            }
        }

        public static string Get(string k) { string v; return _d.TryGetValue(k, out v) ? v : ""; }
        public static bool GetBool(string k) { bool b; return bool.TryParse(Get(k), out b) && b; }
        public static int GetInt(string k) { int n; return int.TryParse(Get(k), out n) ? n : 0; }

        public static void Set(string k, string v)
        {
            _d[k] = v;
            try
            {
                var lines = new List<string>();
                foreach (var kv in _d) lines.Add(kv.Key + "=" + kv.Value);
                File.WriteAllLines(_path, lines.ToArray());
            }
            catch (Exception e) { Log.Write("写配置失败: " + e.Message); }
        }
    }

    // ============ 5. 日志 ============
    static class Log
    {
        static readonly string _path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "log.txt");
        public static void Write(string msg)
        {
            try { File.AppendAllText(_path, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + msg + Environment.NewLine); }
            catch { }
        }
    }

    // ============ 6. 隐藏窗体：接收全局热键 ============
    class HotkeyForm : Form
    {
        public Action OnToggle;
        public Action OnExit;
        const int HOTKEY_TOGGLE = 1;
        const int HOTKEY_EXIT = 2;

        public bool Register()
        {
            bool ok = true;
            uint mods, vk;
            if (ParseHotkey(Config.Get("hotkeyToggle"), out mods, out vk))
                ok &= Native.RegisterHotKey(Handle, HOTKEY_TOGGLE, mods, vk);
            else Log.Write("热键格式无法解析: " + Config.Get("hotkeyToggle"));
            if (ParseHotkey(Config.Get("hotkeyExit"), out mods, out vk))
                ok &= Native.RegisterHotKey(Handle, HOTKEY_EXIT, mods, vk);
            else Log.Write("热键格式无法解析: " + Config.Get("hotkeyExit"));
            return ok;
        }

        static bool ParseHotkey(string s, out uint mods, out uint vk)
        {
            mods = 0; vk = 0;
            if (string.IsNullOrEmpty(s)) return false;
            foreach (string part in s.Split('+'))
            {
                string t = part.Trim().ToLower();
                switch (t)
                {
                    case "ctrl": case "control": mods |= Native.MOD_CONTROL; break;
                    case "alt":   mods |= Native.MOD_ALT; break;
                    case "shift": mods |= Native.MOD_SHIFT; break;
                    case "win":   mods |= Native.MOD_WIN; break;
                    default:
                        if (t.Length == 1) vk = (uint)t.ToUpperInvariant()[0];
                        else if (t.StartsWith("f"))
                        {
                            int n;
                            if (int.TryParse(t.Substring(1), out n) && n >= 1 && n <= 24) vk = (uint)(0x70 + n - 1);
                        }
                        else return false;
                        break;
                }
            }
            return vk != 0;
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_HOTKEY)
            {
                int id = m.WParam.ToInt32();
                if (id == HOTKEY_TOGGLE) { if (OnToggle != null) OnToggle(); }
                else if (id == HOTKEY_EXIT) { if (OnExit != null) OnExit(); }
            }
            base.WndProc(ref m);
        }

        public void Reload()
        {
            try
            {
                Native.UnregisterHotKey(Handle, HOTKEY_TOGGLE);
                Native.UnregisterHotKey(Handle, HOTKEY_EXIT);
            }
            catch { }
            Register();
        }
    }

    // ============ 6.5 透明输入转发层（操作模式：捕获鼠标/键盘转发给壁纸中的游戏） ============
    class OverlayForm : Form
    {
        public OverlayForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            Bounds = Game.TargetScreen().Bounds;
            Opacity = 0.01; // 触发分层窗口，避免 WinForms 默认按 Opacity=1 把透明层刷成不透明
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            // 再压到 alpha=1（约 0.4%），几乎完全透明但仍可接收点击
            Native.SetLayeredWindowAttributes(Handle, 0, 1, Native.LWA_ALPHA);
        }

        static bool ShouldForward(int msg)
        {
            switch (msg)
            {
                case 0x0100: case 0x0101: case 0x0102: case 0x0104: case 0x0105: // 键盘
                case 0x0200: case 0x0201: case 0x0202: case 0x0203: // 鼠标
                case 0x0204: case 0x0205: case 0x0206:
                case 0x0207: case 0x0208: case 0x0209:
                case 0x020A: case 0x020B: case 0x020C: case 0x020E: // 滚轮/侧键
                    return true;
                default: return false;
            }
        }

        protected override void WndProc(ref Message m)
        {
            IntPtr game = Game.Window;
            if (game != IntPtr.Zero && ShouldForward(m.Msg))
            {
                Native.PostMessage(game, (uint)m.Msg, m.WParam, m.LParam);
                return; // 吞掉，直接转交
            }
            base.WndProc(ref m);
        }
    }

    // ============ 6.6 半透明状态提示条（屏幕底部，不抢焦点、不挡点击） ============
    class StatusToastForm : Form
    {
        Label _label;
        Timer _timer;

        public StatusToastForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            Opacity = 0.85;
            BackColor = Color.FromArgb(28, 28, 32);

            _label = new Label();
            _label.Dock = DockStyle.Fill;
            _label.ForeColor = Color.White;
            _label.Font = new Font("Microsoft YaHei UI", 12f);
            _label.TextAlign = ContentAlignment.MiddleCenter;
            _label.AutoSize = false;
            Controls.Add(_label);

            _timer = new Timer();
            _timer.Interval = 2000;
            _timer.Tick += (s, e) => { _timer.Stop(); Hide(); };
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x00000020; // WS_EX_TRANSPARENT 点击穿透
                cp.ExStyle |= 0x00000080; // WS_EX_TOOLWINDOW 不占任务栏
                cp.ExStyle |= 0x08000000; // WS_EX_NOACTIVATE 不抢焦点
                return cp;
            }
        }

        public void ShowMessage(string msg)
        {
            _label.Text = msg;
            Size sz = TextRenderer.MeasureText(msg, _label.Font);
            int w = sz.Width + 52;
            int h = sz.Height + 26;
            Size = new Size(w, h);
            Screen sc = Game.TargetScreen();
            Rectangle b = sc.Bounds;
            Location = new Point(b.Left + (b.Width - w) / 2, b.Bottom - h - 70);
            Show();
            _timer.Stop();
            _timer.Start();
        }
    }

    // ============ 6.7 选择运行中游戏的对话框 ============
    class GamePickerForm : Form
    {
        ListBox _list = new ListBox();
        List<string> _names = new List<string>();
        public string SelectedProcessName = "";

        public GamePickerForm(List<KeyValuePair<string, string>> games)
        {
            Text = "选择游戏窗口";
            ClientSize = new Size(460, 360);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;

            var label = new Label { Text = "选择游戏窗口（进程名 — 窗口标题）：", Dock = DockStyle.Top, Height = 32, Padding = new Padding(8, 9, 0, 0) };

            _list.Dock = DockStyle.Fill;
            _list.IntegralHeight = false;
            _list.HorizontalScrollbar = true;
            foreach (var g in games)
            {
                _list.Items.Add(g.Key + "　—　" + g.Value);
                _names.Add(g.Key);
            }
            if (_list.Items.Count > 0) _list.SelectedIndex = 0;

            var panel = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 48, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(8), WrapContents = false };
            var ok = new Button { Text = "连接", Width = 90, Height = 30, DialogResult = DialogResult.OK };
            var cancel = new Button { Text = "取消", Width = 90, Height = 30, DialogResult = DialogResult.Cancel };
            panel.Controls.Add(ok);
            panel.Controls.Add(cancel);

            Controls.Add(_list);
            Controls.Add(label);
            Controls.Add(panel);

            AcceptButton = ok;
            CancelButton = cancel;
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            base.OnFormClosed(e);
            if (DialogResult == DialogResult.OK && _list.SelectedIndex >= 0 && _list.SelectedIndex < _names.Count)
                SelectedProcessName = _names[_list.SelectedIndex];
        }
    }

    // ============ 7. 托盘程序 ============
    class TrayApp : ApplicationContext
    {
        NotifyIcon _icon;
        ToolStripMenuItem _modeItem;
        ToolStripMenuItem _muteItem;
        ToolStripMenuItem _displayMenu;
        ToolStripMenuItem _operateMenu;
        ToolStripMenuItem _gameHeader;
        ToolStripMenuItem _showDesktopItem;
        ToolStripMenuItem _statusTipItem;
        bool _refreshingMenu;
        HotkeyForm _form;
        OverlayForm _overlay;
        StatusToastForm _toast;
        Timer _pollTimer;
        Timer _watchTimer;
        int _pollTicks;
        bool _iconsHidden = false;

        public TrayApp()
        {
            _form = new HotkeyForm();
            _form.ShowInTaskbar = false;
            IntPtr dummy = _form.Handle; // 强制创建句柄，用于注册热键
            _form.OnToggle = ToggleMode;
            _form.OnExit = ExitApp;
            _form.Register();

            BuildMenu();

            _icon = new NotifyIcon();
            _icon.Icon = AppIcon.Load();
            _icon.Text = "布谷壁纸";
            _icon.ContextMenuStrip = _menu;
            _icon.DoubleClick += (s, e) => ToggleMode();
            _icon.Visible = true;

            UpdateStatus();

            _pollTimer = new Timer();
            _pollTimer.Interval = 1000;
            _pollTimer.Tick += PollTick;

            _watchTimer = new Timer();
            _watchTimer.Interval = 3000;
            _watchTimer.Tick += WatchTick;
            _watchTimer.Start();

            Log.Write("程序已启动");

            if (Config.GetBool("autoLaunchGame"))
            {
                try { StartGame(true); } catch { }
            }
        }

        ContextMenuStrip _menu;

        void BuildMenu()
        {
            _menu = new ContextMenuStrip();

            _gameHeader = new ToolStripMenuItem("当前选择：星布谷地");
            _gameHeader.Enabled = false;
            _menu.Items.Add(_gameHeader);
            _menu.Items.Add(new ToolStripSeparator());

            _menu.Items.Add("打开设置…", null, (s, e) => OpenSettings());
            _menu.Items.Add(new ToolStripSeparator());

            _menu.Items.Add("启动游戏", null, (s, e) => StartGame(false));
            _menu.Items.Add("启动游戏并设置为壁纸", null, (s, e) => StartGame(true));
            _menu.Items.Add("选择游戏窗口（壁纸内容不对时选择）", null, (s, e) => ClaimWindow());
            _menu.Items.Add(new ToolStripSeparator());

            _modeItem = new ToolStripMenuItem("进入壁纸模式");
            _modeItem.Click += (s, e) => { if (!Game.Embedded) Game.Embed(); UpdateStatus(); };
            _menu.Items.Add(_modeItem);
            _menu.Items.Add("还原游戏为普通窗口", null, (s, e) => RestoreGameToNormal());
            _menu.Items.Add(new ToolStripSeparator());

            // 显示（按设置页顺序：显示模式 → 显示桌面 → 目标显示器）
            _operateMenu = new ToolStripMenuItem("显示模式");
            RefreshOperateMenu();
            _menu.Items.Add(_operateMenu);

            _showDesktopItem = new ToolStripMenuItem("遮罩模式进入时最小化其它窗口") { CheckOnClick = true };
            _showDesktopItem.Checked = Config.GetBool("showDesktopOnOperate");
            _showDesktopItem.CheckedChanged += (s, e) => { if (_refreshingMenu) return; Config.Set("showDesktopOnOperate", _showDesktopItem.Checked ? "true" : "false"); GameSlots.SaveActive(); SettingsForm.NotifyExternalChange(); };
            _menu.Items.Add(_showDesktopItem);

            _displayMenu = new ToolStripMenuItem("目标显示器");
            RefreshDisplayMenu();
            _menu.Items.Add(_displayMenu);
            _menu.Items.Add(new ToolStripSeparator());

            // 音频
            _muteItem = new ToolStripMenuItem("游戏静音") { CheckOnClick = true };
            _muteItem.Checked = Config.GetBool("mute");
            _muteItem.CheckedChanged += (s, e) => { if (_refreshingMenu) return; Audio.SetMute(Game.GetPid(), _muteItem.Checked); Config.Set("mute", _muteItem.Checked ? "true" : "false"); GameSlots.SaveActive(); SettingsForm.NotifyExternalChange(); };
            _menu.Items.Add(_muteItem);

            var vol = new ToolStripMenuItem("音量");
            vol.DropDownItems.Add("25%", null, (s, e) => SetVolume(0.25f));
            vol.DropDownItems.Add("50%", null, (s, e) => SetVolume(0.50f));
            vol.DropDownItems.Add("75%", null, (s, e) => SetVolume(0.75f));
            vol.DropDownItems.Add("100%", null, (s, e) => SetVolume(1.0f));
            _menu.Items.Add(vol);
            _menu.Items.Add(new ToolStripSeparator());

            // 通用
            _statusTipItem = new ToolStripMenuItem("屏幕底部显示状态提示") { CheckOnClick = true };
            _statusTipItem.Checked = Config.GetBool("statusTip");
            _statusTipItem.CheckedChanged += (s, e) => { if (_refreshingMenu) return; Config.Set("statusTip", _statusTipItem.Checked ? "true" : "false"); SettingsForm.NotifyExternalChange(); };
            _menu.Items.Add(_statusTipItem);

            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add("切换为窗口模式", null, (s, e) => Game.SwitchToWindowed());
            _menu.Items.Add("切换为全屏", null, (s, e) => Game.SwitchToFullscreen());
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add("退出", null, (s, e) => ExitApp());

            _menu.Opening += (s, e) => { GameSlots.SaveActive(); RefreshMenuState(); RefreshMenuChecks(); };
        }

        void RefreshMenuChecks()
        {
            _refreshingMenu = true;
            try
            {
                RefreshOperateMenu();
                RefreshDisplayMenu();
                if (_muteItem != null) _muteItem.Checked = Config.GetBool("mute");
                if (_showDesktopItem != null) _showDesktopItem.Checked = Config.GetBool("showDesktopOnOperate");
                if (_statusTipItem != null) _statusTipItem.Checked = Config.GetBool("statusTip");
            }
            finally { _refreshingMenu = false; }
        }

        void OpenSettings()
        {
            if (SettingsForm.IsOpen) { SettingsForm.ActivateOpen(); return; }
            try
            {
                using (var f = new SettingsForm())
                    f.ShowDialog();
            }
            catch (Exception e) { Log.Write("打开设置失败: " + e.Message); MessageBox.Show("打开设置失败：" + e.Message); }
            try { _form.Reload(); } catch { }
            UpdateStatus();
        }

        void RefreshDisplayMenu()
        {
            _displayMenu.DropDownItems.Clear();
            string current = Config.Get("targetDisplay");
            if (string.IsNullOrEmpty(current)) current = "primary";

            var screens = Screen.AllScreens;
            for (int i = 0; i < screens.Length; i++)
            {
                var sc = screens[i];
                string name = sc.Primary ? "主显示器" : sc.DeviceName;
                string value = sc.Primary ? "primary" : sc.DeviceName;
                var item = new ToolStripMenuItem(string.Format("{0}. {1} · {2}x{3}", i + 1, name, sc.Bounds.Width, sc.Bounds.Height));
                item.Checked = current.Equals(value, StringComparison.OrdinalIgnoreCase);
                item.Click += (s, e) => PickDisplay(value);
                _displayMenu.DropDownItems.Add(item);
            }
        }

        void PickDisplay(string target)
        {
            Config.Set("targetDisplay", target);
            GameSlots.SaveActive();
            SettingsForm.NotifyExternalChange();
            if (Game.Embedded) { Game.Restore(); Game.Embed(); }
            RefreshDisplayMenu();
            UpdateStatus();
        }

        void RefreshOperateMenu()
        {
            _operateMenu.DropDownItems.Clear();
            string current = Config.Get("operateMode");

            var a = new ToolStripMenuItem("遮罩模式（直接点壁纸）");
            a.Checked = current.Equals("hideicons", StringComparison.OrdinalIgnoreCase);
            a.Click += (s, e) => { Config.Set("operateMode", "hideicons"); GameSlots.SaveActive(); SettingsForm.NotifyExternalChange(); RefreshOperateMenu(); UpdateStatus(); };
            _operateMenu.DropDownItems.Add(a);

            var b = new ToolStripMenuItem("弹出模式（弹出游戏窗口）");
            b.Checked = current.Equals("front", StringComparison.OrdinalIgnoreCase);
            b.Click += (s, e) => { Config.Set("operateMode", "front"); GameSlots.SaveActive(); SettingsForm.NotifyExternalChange(); RefreshOperateMenu(); UpdateStatus(); };
            _operateMenu.DropDownItems.Add(b);
        }

        static List<KeyValuePair<string, string>> GetRunningGames()
        {
            var list = new List<KeyValuePair<string, string>>();
            var seen = new HashSet<string>();
            int selfId = Process.GetCurrentProcess().Id;
            foreach (Process p in Process.GetProcesses())
            {
                try
                {
                    if (p.Id == selfId) continue;
                    if (p.MainWindowHandle == IntPtr.Zero) continue;
                    string name = p.ProcessName;
                    if (string.IsNullOrEmpty(name) || seen.Contains(name.ToLowerInvariant())) continue;
                    seen.Add(name.ToLowerInvariant());
                    string title = p.MainWindowTitle;
                    if (string.IsNullOrEmpty(title)) title = "(无标题)";
                    list.Add(new KeyValuePair<string, string>(name, title));
                }
                catch { }
            }
            list.Sort((a, b) => string.Compare(a.Key, b.Key, StringComparison.OrdinalIgnoreCase));
            return list;
        }

        void ConnectOtherGame()
        {
            var games = GetRunningGames();
            if (games.Count == 0) { MessageBox.Show("没有找到带窗口的运行中程序。"); return; }

            string picked = null;
            using (var dlg = new GamePickerForm(games))
            {
                if (dlg.ShowDialog() == DialogResult.OK)
                    picked = dlg.SelectedProcessName;
            }
            if (string.IsNullOrEmpty(picked)) return;

            if (Game.Embedded) Game.Restore();   // 先还原当前已嵌入的游戏
            Game.SetProcess(picked);
            Game.Embed();
            UpdateStatus();
        }

        // 选择游戏窗口（壁纸内容不对时）
        void ClaimWindow() { ConnectOtherGame(); }

        void RestoreGameToNormal()
        {
            if (_overlay != null && !_overlay.IsDisposed) _overlay.Hide();
            bool wasOperate = _iconsHidden;
            _iconsHidden = false;
            Native.SetDesktopIconsVisible(true);
            if (wasOperate && Config.GetBool("showDesktopOnOperate")) UndoMinimizeAll();
            if (Game.Embedded) Game.RestoreToNormal();
            UpdateStatus();
            Log.Write("已还原游戏为普通窗口");
        }

        void UpdateStatus()
        {
            string mode = Config.Get("operateMode").ToLower();
            if (mode == "hideicons")
            {
                if (!Game.Embedded) _icon.Text = "布谷壁纸 · 未嵌入";
                else if (_iconsHidden) _icon.Text = "布谷壁纸 · 遮罩模式（可直接点）";
                else _icon.Text = "布谷壁纸 · 壁纸模式";
            }
            else
            {
                if (Game.Embedded) _icon.Text = "布谷壁纸 · 壁纸模式";
                else _icon.Text = "布谷壁纸 · 普通窗口";
            }
            RefreshMenuState();
        }

        void RefreshMenuState()
        {
            if (_gameHeader == null) return;
            if (GameSlots.Active == "1")
                _gameHeader.Text = "当前选择：星布谷地";
            else
            {
                string proc = Config.Get("processName");
                _gameHeader.Text = string.IsNullOrEmpty(proc) ? "当前选择：其他游戏" : ("当前选择：其他游戏（" + proc + "）");
            }
        }

        void ShowStatusTip(string msg)
        {
            if (!Config.GetBool("statusTip")) return;
            if (_toast == null || _toast.IsDisposed) _toast = new StatusToastForm();
            _toast.ShowMessage(msg);
        }

        static Type _shellType;
        static object _shell;

        static void MinimizeAllWindows()
        {
            try
            {
                if (_shellType == null) _shellType = Type.GetTypeFromProgID("Shell.Application");
                if (_shell == null) _shell = Activator.CreateInstance(_shellType);
                _shellType.InvokeMember("MinimizeAll", BindingFlags.InvokeMethod, null, _shell, null);
                Log.Write("已最小化所有窗口（显示桌面）");
            }
            catch (Exception e) { Log.Write("MinimizeAll 失败: " + e.Message); }
        }

        static void UndoMinimizeAll()
        {
            try
            {
                if (_shellType == null) _shellType = Type.GetTypeFromProgID("Shell.Application");
                if (_shell == null) _shell = Activator.CreateInstance(_shellType);
                _shellType.InvokeMember("UndoMinimizeALL", BindingFlags.InvokeMethod, null, _shell, null);
                Log.Write("已恢复窗口");
            }
            catch (Exception e) { Log.Write("UndoMinimizeALL 失败: " + e.Message); }
        }

        public static Icon CreateTrayIcon()
        {
            var bmp = new Bitmap(32, 32);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using (var pen = new Pen(Color.FromArgb(215, 240, 252), 2.4f))
                    g.DrawEllipse(pen, -3f, 10.5f, 38f, 11f); // 光环
                var r = new Rectangle(3, 3, 26, 26);
                using (var brush = new System.Drawing.Drawing2D.LinearGradientBrush(r, Color.FromArgb(95, 195, 230), Color.FromArgb(32, 108, 182), 55f))
                    g.FillEllipse(brush, r); // 行星主体
                using (var brush = new SolidBrush(Color.FromArgb(150, 255, 255, 255)))
                    g.FillEllipse(brush, 9, 7, 8, 7); // 高光
            }
            IntPtr hIcon = bmp.GetHicon();
            try { return (Icon)Icon.FromHandle(hIcon).Clone(); }
            finally { Native.DestroyIcon(hIcon); }
        }

        void SetVolume(float f)
        {
            if (Audio.SetVolume(Game.GetPid(), f))
            {
                Config.Set("volume", ((int)(f * 100)).ToString());
                GameSlots.SaveActive();
                SettingsForm.NotifyExternalChange();
                if (_muteItem.Checked) _muteItem.Checked = false;
            }
        }

        void StartGame(bool asWallpaper)
        {
            if (!EnsureGamePath()) return;
            string path = Config.Get("gamePath");
            try
            {
                Process.Start(path);
                Log.Write("已启动游戏：" + path);
            }
            catch (Exception e) { MessageBox.Show("启动失败：" + e.Message); return; }

            if (asWallpaper)
            {
                _pollTicks = 0;
                _pollTimer.Start();
            }
        }

        bool EnsureGamePath()
        {
            string path = Config.Get("gamePath");
            if (!string.IsNullOrEmpty(path) && File.Exists(path)) return true;
            if (GameSlots.Active == "1")
            {
                string p, proc;
                if (GameDetect.FindPetitPlanet(out p, out proc))
                {
                    Config.Set("g1.gamePath", p);
                    Config.Set("g1.processName", proc);
                    Config.Set("gamePath", p);
                    Config.Set("processName", proc);
                    GameSlots.SaveActive();
                    return true;
                }
            }
            using (var f = new CustomGameForm(path, Config.Get("processName")))
            {
                if (f.ShowDialog() != DialogResult.OK || string.IsNullOrEmpty(f.GamePath)) return false;
                Config.Set("gamePath", f.GamePath);
                Config.Set("processName", f.ProcessName);
                GameSlots.SaveActive();
            }
            return true;
        }

        void WatchTick(object s, EventArgs e)
        {
            if (!_iconsHidden) return;
            if (Game.GetPid() != 0) return; // 游戏还在运行
            // 游戏已退出 → 自动退出遮罩
            if (_overlay != null && !_overlay.IsDisposed) _overlay.Hide();
            _iconsHidden = false;
            Native.SetDesktopIconsVisible(true);
            if (Config.GetBool("showDesktopOnOperate")) UndoMinimizeAll();
            ShowStatusTip("游戏已退出，已自动退出遮罩模式");
            UpdateStatus();
            Log.Write("游戏已退出，自动退出遮罩模式");
        }

        void PollTick(object s, EventArgs e)
        {
            _pollTicks++;
            if (Game.FindWindow() != IntPtr.Zero)
            {
                _pollTimer.Stop();
                Game.Embed();
            }
            else if (_pollTicks > 90) // 最多等 90 秒
            {
                _pollTimer.Stop();
                Log.Write("等待游戏窗口超时（90 秒）");
                // 没找到进程窗口 → 弹出进程选择
                ClaimWindow();
            }
        }

        void ToggleMode()
        {
            string mode = Config.Get("operateMode").ToLower();
            if (mode == "hideicons")
            {
                // 保持嵌入壁纸层，只切换桌面图标的显示/隐藏，并开启/关闭输入转发
                if (!Game.Embedded) Game.Embed();
                _iconsHidden = !_iconsHidden;
                if (_iconsHidden)
                {
                    if (Config.GetBool("showDesktopOnOperate")) MinimizeAllWindows();
                    Native.SetDesktopIconsVisible(false);
                    if (_overlay == null || _overlay.IsDisposed) _overlay = new OverlayForm();
                    _overlay.Show();
                    _overlay.Activate();
                    Native.SetForegroundWindow(_overlay.Handle);
                    ShowStatusTip("已进入操作模式：直接点壁纸操作游戏");
                }
                else
                {
                    if (_overlay != null && !_overlay.IsDisposed) _overlay.Hide();
                    Native.SetDesktopIconsVisible(true);
                    if (Config.GetBool("showDesktopOnOperate")) UndoMinimizeAll();
                    ShowStatusTip("已回到壁纸模式");
                }
                Log.Write(_iconsHidden ? "已隐藏桌面图标并开启输入转发" : "已恢复桌面图标并关闭输入转发");
            }
            else
            {
                if (Game.Embedded) Game.Restore();
                else Game.Embed();
            }
            UpdateStatus();
        }

        void ExitApp()
        {
            try { GameSlots.SaveActive(); } catch { }
            if (_overlay != null && !_overlay.IsDisposed) _overlay.Hide();
            bool wasOperate = _iconsHidden;
            _iconsHidden = false;
            Native.SetDesktopIconsVisible(true);
            if (wasOperate && Config.GetBool("showDesktopOnOperate")) UndoMinimizeAll();
            if (Game.Embedded) Game.RestoreToNormal();
            try { Native.UnregisterHotKey(_form.Handle, 1); Native.UnregisterHotKey(_form.Handle, 2); } catch { }
            _icon.Visible = false;
            Log.Write("程序退出");
            ExitThread();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_overlay != null && !_overlay.IsDisposed) _overlay.Dispose();
                if (_toast != null && !_toast.IsDisposed) _toast.Dispose();
                if (_watchTimer != null) _watchTimer.Dispose();
                _icon.Dispose();
                _menu.Dispose();
                _form.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    // ============ 15. 开机自启（写入当前用户 Run 项） ============
    static class AutoStart
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string ValueName = "PlanetWall";

        public static void Apply(bool enable, int delaySeconds)
        {
            try
            {
                using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    if (key == null) return;
                    if (enable)
                    {
                        string exe = Application.ExecutablePath;
                        string cmd = "\"" + exe + "\"";
                        if (delaySeconds > 0) cmd += " --delay " + delaySeconds;
                        key.SetValue(ValueName, cmd, Microsoft.Win32.RegistryValueKind.String);
                    }
                    else
                        key.DeleteValue(ValueName, false);
                }
            }
            catch (Exception e) { Log.Write("开机自启设置失败: " + e.Message); }
        }
    }

    // ============ 16. 游戏槽位（星布谷地 / 其他游戏 各自保存设置） ============
    static class GameSlots
    {
        static readonly string[] Keys = {
            "gamePath","processName","hotkeyToggle","hotkeyExit","operateMode",
            "targetDisplay","mute","volume","showDesktopOnOperate"
        };

        public static string Active { get { return Config.Get("activeGame") == "2" ? "2" : "1"; } }

        static string SlotKey(string slot, string key) { return "g" + slot + "." + key; }

        static void SaveTo(string slot)
        {
            foreach (var k in Keys) Config.Set(SlotKey(slot, k), Config.Get(k));
        }

        static void LoadFrom(string slot)
        {
            foreach (var k in Keys) Config.Set(k, Config.Get(SlotKey(slot, k)));
        }

        public static void Init()
        {
            // 迁移：旧的无前缀配置作为「星布谷地」槽
            if (string.IsNullOrEmpty(Config.Get("g1.gamePath")))
                SaveTo("1");
            // 其他游戏槽默认（弹出模式 + 默认快捷键）
            if (string.IsNullOrEmpty(Config.Get("g2.hotkeyToggle")))
            {
                Config.Set("g2.gamePath", "");
                Config.Set("g2.processName", "");
                Config.Set("g2.hotkeyToggle", "Ctrl+Alt+G");
                Config.Set("g2.hotkeyExit", "Ctrl+Alt+X");
                Config.Set("g2.operateMode", "front");
                Config.Set("g2.targetDisplay", "primary");
                Config.Set("g2.mute", "false");
                Config.Set("g2.volume", "60");
                Config.Set("g2.showDesktopOnOperate", "false");
            }
            LoadFrom(Active);
        }

        public static void SwitchTo(string slot)
        {
            SaveTo(Active);
            Config.Set("activeGame", slot);
            LoadFrom(slot);
        }

        public static void SaveActive() { SaveTo(Active); }
    }

    // ============ 17. 星布谷地自动检测 ============
    static class GameDetect
    {
        public static bool FindPetitPlanet(out string path, out string process)
        {
            path = "";
            process = "PetitPlanet";

            // 1) 运行中的进程
            try
            {
                foreach (var p in Process.GetProcessesByName("PetitPlanet"))
                {
                    try
                    {
                        string exe = p.MainModule.FileName;
                        if (!string.IsNullOrEmpty(exe) && File.Exists(exe) && Path.GetFileName(exe).Equals("PetitPlanet.exe", StringComparison.OrdinalIgnoreCase))
                        { path = exe; process = p.ProcessName; return true; }
                    }
                    catch { }
                }
            }
            catch { }

            // 2) 候选路径：先按当前已存路径推演，再按各盘符常见位置
            var cands = new List<string>();
            string saved = Config.Get("g1.gamePath");
            if (!string.IsNullOrEmpty(saved))
            {
                cands.Add(saved);
                try
                {
                    string gameDir = Path.GetDirectoryName(saved);
                    if (!string.IsNullOrEmpty(gameDir))
                    {
                        cands.Add(Path.Combine(gameDir, "PetitPlanet.exe"));
                        string gamesDir = Path.GetDirectoryName(gameDir);
                        if (!string.IsNullOrEmpty(gamesDir))
                        {
                            cands.Add(Path.Combine(gamesDir, "PetitPlanet Game", "PetitPlanet.exe"));
                            cands.Add(Path.Combine(gamesDir, "星布谷地", "PetitPlanet.exe"));
                            string launcher = Path.GetDirectoryName(gamesDir);
                            if (!string.IsNullOrEmpty(launcher))
                            {
                                cands.Add(Path.Combine(launcher, "games", "PetitPlanet Game", "PetitPlanet.exe"));
                                cands.Add(Path.Combine(launcher, "games", "星布谷地", "PetitPlanet.exe"));
                            }
                        }
                    }
                }
                catch { }
            }

            var drives = new List<string>();
            try
            {
                foreach (var d in System.IO.DriveInfo.GetDrives())
                {
                    try { if (d.IsReady && d.DriveType == DriveType.Fixed) drives.Add(d.Name.Substring(0, 1)); }
                    catch { }
                }
            }
            catch { }
            if (drives.Count == 0) drives.AddRange(new[] { "C", "D", "E", "F" });
            string[] pf = { "Program Files", "Program Files (x86)" };
            string[] sub = {
                @"miHoYo Launcher\games\PetitPlanet Game\PetitPlanet.exe",
                @"miHoYo Launcher\games\星布谷地\PetitPlanet.exe",
                @"miHoYo Launcher\games\PetitPlanet\PetitPlanet.exe"
            };
            foreach (var d in drives)
                foreach (var f in pf)
                    foreach (var s in sub)
                        cands.Add(d + ":\\" + f + "\\" + s);

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var c in cands)
            {
                if (string.IsNullOrEmpty(c)) continue;
                if (!seen.Add(c)) continue;
                if (File.Exists(c) && Path.GetFileName(c).Equals("PetitPlanet.exe", StringComparison.OrdinalIgnoreCase))
                { path = c; return true; }
            }
            return false;
        }
    }

    // ============ 18. 快捷键识别对话框 ============
    class HotkeyCaptureForm : Form
    {
        public string Result = "";
        Label _label;

        public HotkeyCaptureForm()
        {
            Text = "识别快捷键";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(360, 150);
            BackColor = Ui.Bg;
            KeyPreview = true;

            _label = new Label();
            _label.Text = "请按下快捷键…\n支持 Ctrl / Alt / Shift + 字母、数字、F1~F12";
            _label.Dock = DockStyle.Fill;
            _label.TextAlign = ContentAlignment.MiddleCenter;
            _label.Font = Ui.F10;
            _label.ForeColor = Ui.Text;
            Controls.Add(_label);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            Keys key = keyData & Keys.KeyCode;
            if (key == Keys.ControlKey || key == Keys.Menu || key == Keys.ShiftKey ||
                key == Keys.LWin || key == Keys.RWin)
                return true;

            string name = KeyName(key);
            if (name == null) { _label.Text = "不支持的按键，请用字母 / 数字 / F1~F12"; return true; }

            var parts = new List<string>();
            if ((keyData & Keys.Control) != 0) parts.Add("Ctrl");
            if ((keyData & Keys.Alt) != 0) parts.Add("Alt");
            if ((keyData & Keys.Shift) != 0) parts.Add("Shift");
            if (parts.Count == 0) { _label.Text = "请至少加一个 Ctrl / Alt / Shift"; return true; }
            parts.Add(name);
            Result = string.Join("+", parts);
            DialogResult = DialogResult.OK;
            Close();
            return true;
        }

        static string KeyName(Keys k)
        {
            int v = (int)k;
            if (v >= (int)Keys.A && v <= (int)Keys.Z) return ((char)v).ToString();
            if (v >= (int)Keys.D0 && v <= (int)Keys.D9) return ((char)('0' + (v - (int)Keys.D0))).ToString();
            if (v >= (int)Keys.F1 && v <= (int)Keys.F12) return "F" + (v - (int)Keys.F1 + 1);
            if (v >= (int)Keys.NumPad0 && v <= (int)Keys.NumPad9) return ((char)('0' + (v - (int)Keys.NumPad0))).ToString();
            return null;
        }
    }

    // ============ 19. 自定义游戏选择对话框 ============
    class CustomGameForm : Form
    {
        TextBox _path;
        ComboBox _proc;
        public string GamePath = "";
        public string ProcessName = "";

        public CustomGameForm(string initPath, string initProc)
        {
            Text = "选择游戏路径 / 进程";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(520, 220);
            BackColor = Ui.Bg;
            Font = Ui.F10;

            Controls.Add(Ui.Lbl("游戏路径", 24, 20, Ui.F9, Ui.TextSoft));
            _path = Ui.Tb(24, 42, 360);
            _path.Text = initPath;
            Controls.Add(_path);
            var br = Ui.Btn("浏览…", 392, 42, 100, 30, Ui.Sky, Color.White);
            br.Click += (s, e) =>
            {
                using (var ofd = new OpenFileDialog())
                {
                    ofd.Filter = "可执行文件 (*.exe)|*.exe|所有文件 (*.*)|*.*";
                    if (ofd.ShowDialog() == DialogResult.OK)
                    {
                        _path.Text = ofd.FileName;
                        string guess = Path.GetFileNameWithoutExtension(ofd.FileName);
                        if (!string.IsNullOrEmpty(guess)) _proc.Text = guess;
                    }
                }
            };
            Controls.Add(br);

            Controls.Add(Ui.Lbl("进程名（从当前运行中的进程选择，也可手动填写）", 24, 86, Ui.F9, Ui.TextSoft));
            _proc = new ComboBox();
            _proc.DropDownStyle = ComboBoxStyle.DropDown;
            _proc.Font = Ui.F10;
            _proc.Location = new Point(24, 108);
            _proc.Width = 300;
            var names = new HashSet<string>();
            try
            {
                foreach (var p in Process.GetProcesses())
                {
                    try { if (!string.IsNullOrEmpty(p.ProcessName)) names.Add(p.ProcessName); } catch { }
                }
            }
            catch { }
            var sorted = new List<string>(names);
            sorted.Sort(StringComparer.OrdinalIgnoreCase);
            foreach (var n in sorted) _proc.Items.Add(n);
            _proc.Text = initProc;
            Controls.Add(_proc);
            Controls.Add(Ui.Lbl("若列表中没有游戏进程，请先启动游戏，再回来选择", 24, 138, Ui.F9, Ui.TextSoft));

            var ok = Ui.Btn("确定", 300, 172, 90, 34, Ui.Accent, Color.White);
            ok.DialogResult = DialogResult.OK;
            ok.Click += (s, e) => { GamePath = _path.Text.Trim(); ProcessName = _proc.Text.Trim(); };
            Controls.Add(ok);
            var cancel = Ui.Btn("取消", 400, 172, 90, 34, Ui.Soft, Ui.Text);
            cancel.DialogResult = DialogResult.Cancel;
            Controls.Add(cancel);
            AcceptButton = ok;
            CancelButton = cancel;
        }
    }

    // ============ 20. 标识显示器（每块屏幕闪大号编号） ============
    static class DisplayIdentify
    {
        public static void Show()
        {
            var forms = new List<Form>();
            var screens = Screen.AllScreens;
            for (int i = 0; i < screens.Length; i++)
            {
                var sc = screens[i];
                var f = new Form();
                f.FormBorderStyle = FormBorderStyle.None;
                f.StartPosition = FormStartPosition.Manual;
                f.Bounds = sc.Bounds;
                f.TopMost = true;
                f.BackColor = Color.Black;
                f.ShowInTaskbar = false;
                var lbl = new Label();
                lbl.Text = (i + 1).ToString();
                lbl.Dock = DockStyle.Fill;
                lbl.TextAlign = ContentAlignment.MiddleCenter;
                lbl.Font = new Font("Microsoft YaHei UI", Math.Max(60f, sc.Bounds.Height / 4f), FontStyle.Bold);
                lbl.ForeColor = Color.White;
                f.Controls.Add(lbl);
                f.Show();
                forms.Add(f);
            }
            var t = new Timer();
            t.Interval = 1500;
            t.Tick += (s, e) =>
            {
                t.Stop();
                foreach (var f in forms) { try { f.Close(); f.Dispose(); } catch { } }
                try { t.Dispose(); } catch { }
            };
            t.Start();
        }
    }

    // ============ 8. 入口 ============
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            int bootDelay = 0;
            try
            {
                for (int i = 0; i < args.Length - 1; i++)
                    if (args[i] == "--delay") { int.TryParse(args[i + 1], out bootDelay); break; }
            }
            catch { }

            Application.ThreadException += (s, e) =>
            {
                Log.Write("未处理异常: " + e.Exception);
                MessageBox.Show("程序出错：" + e.Exception.Message + "\n\n完整信息已写入 log.txt。", "布谷壁纸", MessageBoxButtons.OK, MessageBoxIcon.Error);
            };
            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
            {
                Log.Write("致命异常: " + (e.ExceptionObject == null ? "(null)" : e.ExceptionObject.ToString()));
            };

            bool createdNew;
            using (System.Threading.Mutex m = new System.Threading.Mutex(true, "PlanetWall_SingleInstance", out createdNew))
            {
                if (!createdNew)
                {
                    MessageBox.Show("程序已在运行（请看任务栏右下角托盘图标）。");
                    return;
                }
                if (bootDelay > 0)
                {
                    try { System.Threading.Thread.Sleep(Math.Min(bootDelay, 300) * 1000); } catch { }
                }
                Config.Load();
                try { AutoStart.Apply(Config.GetBool("autoStart"), Config.GetInt("autoStartDelay")); } catch { }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                // 首次运行（没有 config.ini）显示安装向导
                try
                {
                    if (!File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config.ini")))
                    {
                        using (var setup = new SetupForm())
                            setup.ShowDialog();
                    }
                }
                catch (Exception e) { Log.Write("安装向导异常: " + e.Message); }

                GameSlots.Init();
                Application.Run(new TrayApp());
            }
        }
    }

    // ============ 9. 图标加载 ============
    static class AppIcon
    {
        static Icon _icon;
        static Image _image;

        // 软件图标：背景版 PNG（托盘 + 窗体图标）
        public static Icon Load()
        {
            if (_icon != null) return _icon;
            try
            {
                var bytes = ReadRes("icon.png");
                if (bytes != null)
                {
                    using (var bmp = new Bitmap(new MemoryStream(bytes)))
                    {
                        IntPtr h = bmp.GetHicon();
                        _icon = Icon.FromHandle(h); // HICON 随程序存活，无需释放
                    }
                }
            }
            catch { }
            if (_icon == null)
            {
                try { _icon = TrayApp.CreateTrayIcon(); }
                catch { _icon = SystemIcons.Application; }
            }
            return _icon;
        }

        // 界面装饰：透明版 PNG
        public static Image ToImage()
        {
            if (_image != null) return _image;
            try
            {
                var bytes = ReadRes("icon_transparent.png");
                if (bytes != null) _image = new Bitmap(new MemoryStream(bytes));
            }
            catch { }
            if (_image == null)
            {
                try { _image = Load().ToBitmap(); } catch { }
            }
            return _image;
        }

        static byte[] ReadRes(string name)
        {
            try
            {
                var asm = System.Reflection.Assembly.GetExecutingAssembly();
                using (var s = asm.GetManifestResourceStream(name))
                {
                    if (s == null) return null;
                    var bytes = new byte[s.Length];
                    int read = 0;
                    while (read < bytes.Length)
                    {
                        int n = s.Read(bytes, read, bytes.Length - read);
                        if (n <= 0) break;
                        read += n;
                    }
                    return bytes;
                }
            }
            catch { return null; }
        }
    }

    // ============ 10. 界面主题（星布谷地风格：奶油底 + 薄荷绿 + 圆角卡片） ============
    static class Ui
    {
        public static readonly Color Bg = Color.FromArgb(255, 249, 238);
        public static readonly Color Card = Color.FromArgb(255, 255, 252);
        public static readonly Color Accent = Color.FromArgb(122, 199, 160);
        public static readonly Color Text = Color.FromArgb(74, 74, 74);
        public static readonly Color TextSoft = Color.FromArgb(150, 150, 150);
        public static readonly Color Border = Color.FromArgb(232, 222, 208);
        public static readonly Color Sky = Color.FromArgb(126, 200, 227);
        public static readonly Color Soft = Color.FromArgb(235, 228, 214);

        public static Font F9, F10, F11, F12, F15;
        static float _uiScale = 1f;

        static Ui()
        {
            BuildFonts();
        }

        // 按 DPI 缩放字体（像素单位），与手动 Scale 的控件边界保持一致
        public static void SetScale(float s)
        {
            if (s <= 0) s = 1f;
            if (Math.Abs(s - _uiScale) < 0.001f) return;
            _uiScale = s;
            BuildFonts();
        }

        static void BuildFonts()
        {
            float s = _uiScale;
            try { if (F9 != null) F9.Dispose(); } catch { }
            try { if (F10 != null) F10.Dispose(); } catch { }
            try { if (F11 != null) F11.Dispose(); } catch { }
            try { if (F12 != null) F12.Dispose(); } catch { }
            try { if (F15 != null) F15.Dispose(); } catch { }
            F9 = new Font("Microsoft YaHei UI", 12f * s, FontStyle.Regular, GraphicsUnit.Pixel);
            F10 = new Font("Microsoft YaHei UI", 13.33f * s, FontStyle.Regular, GraphicsUnit.Pixel);
            F11 = new Font("Microsoft YaHei UI", 14.67f * s, FontStyle.Regular, GraphicsUnit.Pixel);
            F12 = new Font("Microsoft YaHei UI", 16f * s, FontStyle.Bold, GraphicsUnit.Pixel);
            F15 = new Font("Microsoft YaHei UI", 20f * s, FontStyle.Bold, GraphicsUnit.Pixel);
        }

        public static GraphicsPath Round(Rectangle r, int rad)
        {
            var p = new GraphicsPath();
            int d = Math.Max(2, rad * 2);
            if (d > r.Height) d = r.Height;
            if (d > r.Width) d = r.Width;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static Label Lbl(string text, int x, int y, Font f, Color c)
        {
            var l = new Label();
            l.Text = text;
            l.AutoSize = true;
            l.Location = new Point(x, y);
            l.Font = f;
            l.ForeColor = c;
            l.BackColor = Color.Transparent;
            return l;
        }

        public static Button Btn(string text, int x, int y, int w, int h, Color fill, Color fore)
        {
            var b = new Button();
            b.Text = text;
            b.Location = new Point(x, y);
            b.Size = new Size(w, h);
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 0;
            b.BackColor = fill;
            b.ForeColor = fore;
            b.Font = F10;
            b.Cursor = Cursors.Hand;
            b.UseVisualStyleBackColor = false;
            return b;
        }

        public static TextBox Tb(int x, int y, int w)
        {
            var t = new TextBox();
            t.Location = new Point(x, y);
            t.Width = w;
            t.Font = F10;
            t.BorderStyle = BorderStyle.FixedSingle;
            t.BackColor = Color.White;
            return t;
        }

        public static CheckBox Chk(string text, int x, int y)
        {
            var c = new CheckBox();
            c.Text = text;
            c.AutoSize = true;
            c.Location = new Point(x, y);
            c.Font = F10;
            c.ForeColor = Text;
            c.BackColor = Card;
            return c;
        }

        public static RadioButton Rad(string text, int x, int y)
        {
            var r = new RadioButton();
            r.Text = text;
            r.AutoSize = true;
            r.Location = new Point(x, y);
            r.Font = F10;
            r.ForeColor = Text;
            r.BackColor = Card;
            return r;
        }
    }

    // ============ 11. 圆角白卡片面板 ============
    class CardPanel : Panel
    {
        public CardPanel()
        {
            BackColor = Ui.Bg;
            DoubleBuffered = true;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var path = Ui.Round(r, 16))
            using (var br = new SolidBrush(Ui.Card))
            using (var pen = new Pen(Ui.Border, 1))
            {
                e.Graphics.FillPath(br, path);
                e.Graphics.DrawPath(pen, path);
            }
            base.OnPaint(e);
        }
    }

    // ============ 12. 圆角无边框基窗体（自定义顶栏 + 拖动） ============
    class CozyForm : Form
    {
        protected Panel Body;
        protected float _appliedDpi = 1f;
        Timer _dpiTimer;
        bool _syncingDpi;
        string _title, _subtitle;
        Panel _header;

        public CozyForm(string title, string subtitle)
        {
            _title = title;
            _subtitle = subtitle;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            BackColor = Ui.Bg;
            DoubleBuffered = true;
            Font = Ui.F10;
            AutoScaleMode = AutoScaleMode.None;
            try { Icon = AppIcon.Load(); } catch { }
            FormClosed += (s, e) =>
            {
                try { if (_dpiTimer != null) { _dpiTimer.Stop(); _dpiTimer.Dispose(); } } catch { }
            };

            Body = new Panel();
            Body.Dock = DockStyle.Fill;
            Body.BackColor = Ui.Bg;
            Controls.Add(Body);

            BuildHeader();
        }

        // 构建（或重建）顶部栏：重建时先销毁旧的，保证从 96 DPI 基准重新构建，避免缩放累积
        protected void BuildHeader()
        {
            if (_header != null && !_header.IsDisposed)
            {
                Controls.Remove(_header);
                _header.Dispose();
            }
            _header = new Panel();
            _header.Dock = DockStyle.Top;
            _header.Height = 80;
            _header.BackColor = Ui.Bg;
            Controls.Add(_header);
            _header.MouseDown += DragForm;

            var pic = new PictureBox();
            pic.Size = new Size(44, 44);
            pic.Location = new Point(22, 18);
            pic.SizeMode = PictureBoxSizeMode.Zoom;
            pic.BackColor = Ui.Bg;
            try { pic.Image = AppIcon.ToImage(); } catch { }
            pic.MouseDown += DragForm;
            _header.Controls.Add(pic);

            var t = Ui.Lbl(_title, 76, 16, Ui.F12, Ui.Text);
            t.MouseDown += DragForm;
            _header.Controls.Add(t);

            var st = Ui.Lbl(_subtitle, 77, 44, Ui.F9, Ui.TextSoft);
            st.MouseDown += DragForm;
            _header.Controls.Add(st);

            var close = new Label();
            close.Text = "✕";
            close.Size = new Size(34, 34);
            close.TextAlign = ContentAlignment.MiddleCenter;
            close.Font = Ui.F11;
            close.ForeColor = Ui.TextSoft;
            close.Cursor = Cursors.Hand;
            close.BackColor = Ui.Bg;
            close.Click += (s, e) => Close();
            close.MouseEnter += (s, e) => close.ForeColor = Ui.Text;
            close.MouseLeave += (s, e) => close.ForeColor = Ui.TextSoft;
            _header.Controls.Add(close);
            close.Location = new Point(_header.Width - 46, 14);
            _header.Resize += (s, e) => { try { close.Location = new Point(_header.Width - 46, 14); } catch { } };
        }

        void DragForm(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                Native.ReleaseCapture();
                Native.SendMessage(Handle, 0xA1, new IntPtr(2), IntPtr.Zero);
            }
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            try
            {
                // 按鼠标所在显示器打开，并按该显示器 DPI 缩放整个窗体
                var cursor = Cursor.Position;
                var screen = Screen.FromPoint(cursor);
                float k = 1f;
                try
                {
                    // 关键：用鼠标点所在显示器取 DPI，避免窗体刚移动、MonitorFromWindow 仍指向旧屏
                    IntPtr hmon = Native.MonitorFromPoint(new Native.POINT { X = cursor.X, Y = cursor.Y }, 2);
                    uint dx, dy;
                    if (Native.GetDpiForMonitor(hmon, 0, out dx, out dy) == 0 && dx > 0)
                        k = dx / 96f;
                    else
                    {
                        uint dpi = Native.GetDpiForWindow(Handle);
                        if (dpi > 0) k = dpi / 96f;
                    }
                }
                catch { }
                Location = new Point(screen.Bounds.Left + 20, screen.Bounds.Top + 20);
                OnInitialScale(k, screen);
                try
                {
                    var sb = new System.Text.StringBuilder();
                    foreach (var sc in Screen.AllScreens)
                        sb.Append("[" + sc.DeviceName + " " + sc.Bounds.Width + "x" + sc.Bounds.Height + (sc.Primary ? " 主" : "") + "]");
                    int aware = -1;
                    try { Native.GetProcessDpiAwareness(IntPtr.Zero, out aware); } catch { }
                    uint wdpi = 0;
                    try { wdpi = Native.GetDpiForWindow(Handle); } catch { }
                    Log.Write("窗体 " + GetType().Name + ": aware=" + aware + " winDpi=" + wdpi + " k=" + k.ToString("0.##") + " 屏幕=" + sb + " 最终=" + ClientSize.Width + "x" + ClientSize.Height);
                }
                catch { }
            }
            catch { }
        }

        protected void ApplyDpi(float k)
        {
            if (k <= 0) k = 1f;
            float cur = _appliedDpi <= 0 ? 1f : _appliedDpi;
            float ratio = k / cur;
            if (ratio > 0 && Math.Abs(ratio - 1f) > 0.001f)
            {
                Scale(new SizeF(ratio, ratio));
                OnDpiScaled();
            }
            _appliedDpi = k;
        }

        protected virtual void OnDpiScaled() { }

        protected virtual void OnInitialScale(float k, Screen screen)
        {
            ApplyDpi(k);
            CapToScreen(screen);
        }

        protected void CapToScreen(Screen screen)
        {
            if (screen == null) screen = Screen.FromControl(this);
            var wa = screen.WorkingArea;
            int maxW = Math.Max(320, wa.Width - 32);
            int maxH = Math.Max(240, wa.Height - 48);
            int w = Math.Min(ClientSize.Width, maxW);
            int h = Math.Min(ClientSize.Height, maxH);
            if (w != ClientSize.Width || h != ClientSize.Height)
                ClientSize = new Size(w, h);
            // 居中并确保整个窗口完全落在工作区内（不被任务栏/屏幕边缘裁掉）
            int x = wa.Left + (wa.Width - Width) / 2;
            int y = wa.Top + (wa.Height - Height) / 2;
            if (x < wa.Left) x = wa.Left;
            if (y < wa.Top) y = wa.Top;
            if (x + Width > wa.Right) x = wa.Right - Width;
            if (y + Height > wa.Bottom) y = wa.Bottom - Height;
            Location = new Point(x, y);
            Log.Write("窗口适配: 工作区=" + wa.Width + "x" + wa.Height + " 尺寸=" + ClientSize.Width + "x" + ClientSize.Height + " 位置=" + Location.X + "," + Location.Y);
        }

        // 只做"压回工作区"，不重新居中；可在计时器里反复调用，防止系统按建议矩形把窗口撑超屏
        protected void ClampToScreen()
        {
            try
            {
                var screen = Screen.FromControl(this);
                var wa = screen.WorkingArea;
                int maxW = Math.Max(320, wa.Width - 32);
                int maxH = Math.Max(240, wa.Height - 48);
                int w = Math.Min(Width, maxW);
                int h = Math.Min(Height, maxH);
                if (w != Width || h != Height)
                {
                    ClientSize = new Size(w, h);
                    Log.Write("窗口超屏已压缩: " + w + "x" + h + " (工作区 " + wa.Width + "x" + wa.Height + ")");
                }
                int x = Left, y = Top;
                if (x < wa.Left) x = wa.Left;
                if (y < wa.Top) y = wa.Top;
                if (x + Width > wa.Right) x = wa.Right - Width;
                if (y + Height > wa.Bottom) y = wa.Bottom - Height;
                if (x != Left || y != Top)
                {
                    Location = new Point(x, y);
                    Log.Write("窗口越界已移回: " + x + "," + y);
                }
            }
            catch { }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            try { CapToScreen(Screen.FromControl(this)); } catch { }
            StartDpiWatch();
        }

        void StartDpiWatch()
        {
            if (_dpiTimer != null) return;
            _dpiTimer = new Timer();
            _dpiTimer.Interval = 400;
            _dpiTimer.Tick += (s, e) => SyncDpiToCurrentMonitor();
            _dpiTimer.Start();
        }

        // 拖动到不同缩放的屏幕时，自动按当前显示器 DPI 重新缩放
        void SyncDpiToCurrentMonitor()
        {
            if (_syncingDpi) return;
            _syncingDpi = true;
            try
            {
                IntPtr hmon = Native.MonitorFromWindow(Handle, 2);
                uint dx, dy;
                if (Native.GetDpiForMonitor(hmon, 0, out dx, out dy) == 0 && dx > 0)
                {
                    float k = dx / 96f;
                    if (Math.Abs(k - _appliedDpi) > 0.001f)
                    {
                        Log.Write("DPI变化: " + _appliedDpi.ToString("0.##") + " -> " + k.ToString("0.##") + " (hmon=" + hmon + " dpi=" + dx + ")");
                        OnMonitorDpiChanged(k, _appliedDpi);
                    }
                }
                ClampToScreen();
            }
            catch { }
            finally { _syncingDpi = false; }
        }

        protected virtual void OnMonitorDpiChanged(float newScale, float oldScale)
        {
            ApplyDpi(newScale);
            CapToScreen(Screen.FromControl(this));
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            try
            {
                using (var p = Ui.Round(new Rectangle(0, 0, Width, Height), 18))
                    Region = new Region(p);
            }
            catch { }
        }
    }

    // ============ 13. 设置窗口 ============
    class SettingsForm : CozyForm
    {
        RadioButton _rPetit, _rCustom;
        TextBox _info1, _info2;
        CardPanel _card1, _card2, _card3, _card4, _card5;
        Button _man1, _man2;
        TextBox _htToggle, _htExit;
        RadioButton _rMask, _rPopup;
        CheckBox _showDesk;
        Label _popupDesc, _targetLabel;
        ComboBox _display;
        Button _identifyBtn;
        List<string> _displayVals = new List<string>();
        CheckBox _mute, _statusTip, _autoStart, _autoLaunch;
        ComboBox _autoStartDelay;
        TrackBar _volume;
        Label _volLabel;
        bool _init;
        bool _shown;
        Timer _saveTimer;
        static readonly int[] DelayValues = { 0, 10, 20, 30, 60 };
        float S { get { return _shown ? _appliedDpi : 1f; } }

        public SettingsForm() : base("布谷壁纸 · 设置", "把游戏变成桌面壁纸")
        {
            ClientSize = new Size(620, 1050);
            BackColor = Ui.Bg;
            BuildBody();

            _saveTimer = new Timer();
            _saveTimer.Interval = 350;
            _saveTimer.Tick += (s, e) => { _saveTimer.Stop(); SaveAll(); };

            _init = true;
            LoadAll();
            _init = false;
            _open = this;
            Shown += (s, e) => { _shown = true; LayoutGameCard(); };
            FormClosed += (s, e) =>
            {
                if (_open == this) _open = null;
                try { _saveTimer.Stop(); _saveTimer.Dispose(); } catch { }
                try { Ui.SetScale(1f); } catch { }
            };
        }

        // 以 96 DPI 逻辑坐标构建整个界面；DPI 变化时用同一套代码重建
        void BuildBody()
        {
            var scroll = new Panel();
            scroll.Dock = DockStyle.Fill;
            scroll.AutoScroll = true;
            scroll.BackColor = Ui.Bg;
            Body.Controls.Add(scroll);

            var bar = new Panel();
            bar.Dock = DockStyle.Bottom;
            bar.Height = 76;
            bar.BackColor = Ui.Bg;
            Body.Controls.Add(bar);

            var reset = Ui.Btn("恢复默认设置", 24, 20, 130, 40, Ui.Soft, Ui.Text);
            reset.Click += (s, e) => ResetDefaults();
            bar.Controls.Add(reset);
            var closeBtn = Ui.Btn("关闭", 164, 20, 100, 40, Ui.Accent, Color.White);
            closeBtn.Click += (s, e) => Close();
            bar.Controls.Add(closeBtn);
            var openDir = Ui.Btn("打开程序目录", 452, 20, 130, 40, Ui.Soft, Ui.Text);
            openDir.Click += (s, e) => { try { Process.Start("explorer.exe", AppDomain.CurrentDomain.BaseDirectory); } catch { } };
            bar.Controls.Add(openDir);

            int cw = 566, cx = 24, y = 10;

            // ---- 游戏选择 ----
            _card1 = new CardPanel();
            _card1.Location = new Point(cx, y);
            _card1.Size = new Size(cw, 200);
            scroll.Controls.Add(_card1);
            _card1.Controls.Add(Ui.Lbl("游戏选择", 22, 14, Ui.F11, Ui.Text));
            _rPetit = Ui.Rad("星布谷地", 22, 44);
            _rCustom = Ui.Rad("其他游戏", 22, 124);
            _rPetit.CheckedChanged += (s, e) => { if (!_init && _rPetit.Checked) SwitchGame(1); };
            _rCustom.CheckedChanged += (s, e) => { if (!_init && _rCustom.Checked) SwitchGame(2); };
            _card1.Controls.Add(_rPetit);
            _card1.Controls.Add(_rCustom);
            var detect = Ui.Btn("自动检测", 110, 42, 76, 26, Ui.Sky, Color.White);
            detect.Click += (s, e) => ForceDetect();
            _card1.Controls.Add(detect);
            _man1 = Ui.Btn("手动选择", 192, 42, 84, 26, Ui.Soft, Ui.Text);
            _man1.Click += (s, e) => ManualPickPath(1);
            _card1.Controls.Add(_man1);
            _info1 = MakeInfo();
            _info1.Location = new Point(44, 70);
            _card1.Controls.Add(_info1);
            _man2 = Ui.Btn("手动选择", 110, 122, 84, 26, Ui.Soft, Ui.Text);
            _man2.Click += (s, e) => ManualPickPath(2);
            _card1.Controls.Add(_man2);
            _info2 = MakeInfo();
            _info2.Location = new Point(44, 150);
            _card1.Controls.Add(_info2);

            y += 200 + 12;

            // ---- 显示 ----
            _card2 = new CardPanel();
            _card2.Location = new Point(cx, y);
            _card2.Size = new Size(cw, 230);
            scroll.Controls.Add(_card2);
            _card2.Controls.Add(Ui.Lbl("显示", 22, 14, Ui.F11, Ui.Text));
            _card2.Controls.Add(Ui.Lbl("操作模式（可自行测试）", 22, 48, Ui.F9, Ui.TextSoft));
            _rMask = Ui.Rad("遮罩模式", 22, 72);
            _rPopup = Ui.Rad("弹出模式", 22, 146);
            _card2.Controls.Add(_rMask);
            _card2.Controls.Add(_rPopup);
            _card2.Controls.Add(Ui.Lbl("产生一个透明层，可直接点击，适用于「星布谷地」", 44, 94, Ui.F9, Ui.TextSoft));
            _showDesk = Ui.Chk("进入时最小化其它窗口（显示桌面）", 44, 116);
            _card2.Controls.Add(_showDesk);
            _popupDesc = Ui.Lbl("直接弹出游戏窗口，适用于「原神」等操作复杂的游戏", 44, 168, Ui.F9, Ui.TextSoft);
            _card2.Controls.Add(_popupDesc);
            _targetLabel = Ui.Lbl("目标显示器", 22, 196, Ui.F9, Ui.TextSoft);
            _card2.Controls.Add(_targetLabel);
            _display = new ComboBox();
            _display.DropDownStyle = ComboBoxStyle.DropDownList;
            _display.Location = new Point(160, 194);
            _display.Width = 220;
            _display.Font = Ui.F10;
            _card2.Controls.Add(_display);
            _identifyBtn = Ui.Btn("标识显示器", 390, 192, 100, 28, Ui.Sky, Color.White);
            _identifyBtn.Click += (s, e) => { try { DisplayIdentify.Show(); } catch { } };
            _card2.Controls.Add(_identifyBtn);
            _rMask.CheckedChanged += (s, e) => { if (_rMask.Checked) LayoutMode(); };
            _rPopup.CheckedChanged += (s, e) => { if (_rPopup.Checked) LayoutMode(); };

            y += 230 + 12;

            // ---- 音频 ----
            _card3 = new CardPanel();
            _card3.Location = new Point(cx, y);
            _card3.Size = new Size(cw, 110);
            scroll.Controls.Add(_card3);
            _card3.Controls.Add(Ui.Lbl("音频", 22, 14, Ui.F11, Ui.Text));
            _mute = Ui.Chk("启动时静音", 22, 48);
            _card3.Controls.Add(_mute);
            _card3.Controls.Add(Ui.Lbl("音量", 22, 80, Ui.F9, Ui.TextSoft));
            _volume = new TrackBar();
            _volume.Minimum = 0;
            _volume.Maximum = 100;
            _volume.TickStyle = TickStyle.None;
            _volume.Location = new Point(72, 74);
            _volume.Width = 360;
            _volume.Scroll += (s, e) => { if (_volLabel != null) _volLabel.Text = _volume.Value + "%"; };
            _card3.Controls.Add(_volume);
            _volLabel = Ui.Lbl("60%", 450, 80, Ui.F10, Ui.Text);
            _card3.Controls.Add(_volLabel);

            y += 110 + 12;

            // ---- 快捷键 ----
            _card4 = new CardPanel();
            _card4.Location = new Point(cx, y);
            _card4.Size = new Size(cw, 120);
            scroll.Controls.Add(_card4);
            _card4.Controls.Add(Ui.Lbl("快捷键", 22, 14, Ui.F11, Ui.Text));
            _card4.Controls.Add(Ui.Lbl("切换壁纸与操作游戏", 22, 50, Ui.F9, Ui.TextSoft));
            _htToggle = Ui.Tb(160, 50, 170);
            _card4.Controls.Add(_htToggle);
            var cap1 = Ui.Btn("识别", 340, 50, 70, 28, Ui.Sky, Color.White);
            cap1.Click += (s, e) => { var hk = CaptureHotkey(); if (hk != null) _htToggle.Text = hk; };
            _card4.Controls.Add(cap1);
            _card4.Controls.Add(Ui.Lbl("退出程序", 22, 82, Ui.F9, Ui.TextSoft));
            _htExit = Ui.Tb(160, 82, 170);
            _card4.Controls.Add(_htExit);
            var cap2 = Ui.Btn("识别", 340, 82, 70, 28, Ui.Sky, Color.White);
            cap2.Click += (s, e) => { var hk = CaptureHotkey(); if (hk != null) _htExit.Text = hk; };
            _card4.Controls.Add(cap2);

            y += 120 + 12;

            // ---- 通用 ----
            _card5 = new CardPanel();
            _card5.Location = new Point(cx, y);
            _card5.Size = new Size(cw, 170);
            scroll.Controls.Add(_card5);
            _card5.Controls.Add(Ui.Lbl("通用", 22, 14, Ui.F11, Ui.Text));
            _statusTip = Ui.Chk("屏幕底部显示状态提示", 22, 46);
            _autoStart = Ui.Chk("开机自动启动", 22, 78);
            _card5.Controls.Add(_statusTip);
            _card5.Controls.Add(_autoStart);
            _card5.Controls.Add(Ui.Lbl("启动延时", 150, 80, Ui.F9, Ui.TextSoft));
            _autoStartDelay = new ComboBox();
            _autoStartDelay.DropDownStyle = ComboBoxStyle.DropDownList;
            _autoStartDelay.Font = Ui.F10;
            _autoStartDelay.Location = new Point(210, 76);
            _autoStartDelay.Width = 90;
            _autoStartDelay.Items.AddRange(new object[] { "0 秒", "10 秒", "20 秒", "30 秒", "60 秒" });
            _card5.Controls.Add(_autoStartDelay);
            _card5.Controls.Add(Ui.Lbl("防止电脑开机时卡顿", 306, 80, Ui.F9, Ui.TextSoft));
            _autoLaunch = Ui.Chk("启动软件时自动启动游戏", 22, 112);
            _card5.Controls.Add(_autoLaunch);

            // 自动保存事件
            _htToggle.TextChanged += (s, e) => OnChanged();
            _htExit.TextChanged += (s, e) => OnChanged();
            _mute.CheckedChanged += (s, e) => OnChanged();
            _showDesk.CheckedChanged += (s, e) => OnChanged();
            _volume.ValueChanged += (s, e) => OnChanged();
            _display.SelectedIndexChanged += (s, e) => OnChanged();
            _statusTip.CheckedChanged += (s, e) => OnChanged();
            _autoStart.CheckedChanged += (s, e) => OnChanged();
            _autoStartDelay.SelectedIndexChanged += (s, e) => OnChanged();
            _autoLaunch.CheckedChanged += (s, e) => OnChanged();
            _rMask.CheckedChanged += (s, e) => OnChanged();
            _rPopup.CheckedChanged += (s, e) => OnChanged();
        }

        protected override void OnInitialScale(float k, Screen screen)
        {
            if (k > 1.001f)
                RebuildForDpi(k);
            else
            {
                ApplyDpi(1f);
                CapToScreen(screen);
            }
        }

        // DPI 变化（拖到不同缩放的屏幕）：按新 DPI 重建整个界面，避免增量缩放错乱
        protected override void OnMonitorDpiChanged(float newScale, float oldScale)
        {
            RebuildForDpi(newScale);
        }

        void RebuildForDpi(float scale)
        {
            Log.Write("重建界面开始: scale=" + scale.ToString("0.##") + " 旧尺寸=" + ClientSize.Width + "x" + ClientSize.Height);
            SuspendLayout();
            bool oldInit = _init;
            _init = true;
            try
            {
                var olds = new System.Collections.Generic.List<Control>();
                foreach (Control c in Body.Controls) olds.Add(c);
                Body.Controls.Clear();
                foreach (var c in olds) c.Dispose();
                Ui.SetScale(scale);
                _appliedDpi = 1f;
                ClientSize = new Size(620, 1050);
                BuildHeader();
                BuildBody();
                ApplyDpi(scale);
                CapToScreen(Screen.FromControl(this));
                LoadAll();
                _shown = true;
                LayoutGameCard();
                Log.Write("重建界面完成: applied=" + _appliedDpi.ToString("0.##") + " 尺寸=" + ClientSize.Width + "x" + ClientSize.Height + " 位置=" + Location.X + "," + Location.Y);
            }
            catch (Exception ex) { Log.Write("重建界面异常: " + ex); }
            finally
            {
                _init = oldInit;
                ResumeLayout(true);
            }
        }

        static SettingsForm _open;

        // 托盘里改了设置后，让开着的设置窗重新读取配置
        public static void NotifyExternalChange()
        {
            try { if (_open != null) _open.ReloadFromConfig(); } catch { }
        }

        public static bool IsOpen { get { return _open != null; } }

        public static void ActivateOpen()
        {
            try
            {
                if (_open == null) return;
                _open.Activate();
                Native.SetForegroundWindow(_open.Handle);
            }
            catch { }
        }

        protected override void OnDpiScaled()
        {
            try { if (_shown) LayoutGameCard(); } catch { }
        }

        void ReloadFromConfig()
        {
            if (_init) return;
            _init = true;
            try
            {
                ReloadPerGameFromConfig();
                _statusTip.Checked = Config.GetBool("statusTip");
                _autoStart.Checked = Config.GetBool("autoStart");
                _autoLaunch.Checked = Config.GetBool("autoLaunchGame");
                int delayVal = Config.GetInt("autoStartDelay");
                int di = 0;
                for (int i = 0; i < DelayValues.Length; i++) if (DelayValues[i] == delayVal) { di = i; break; }
                _autoStartDelay.SelectedIndex = di;
                UpdateGameSelection();
            }
            finally { _init = false; }
        }

        void OnChanged()
        {
            if (_init) return;
            if (_saveTimer == null) return;
            _saveTimer.Stop();
            _saveTimer.Start();
        }

        void ResetDefaults()
        {
            if (MessageBox.Show("确定恢复默认设置吗？\n（不会清除已选择的游戏路径）", "布谷壁纸", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            _htToggle.Text = "Ctrl+Alt+G";
            _htExit.Text = "Ctrl+Alt+X";
            _rMask.Checked = true;
            _rPopup.Checked = false;
            if (_display.Items.Count > 0) _display.SelectedIndex = 0;
            _mute.Checked = false;
            _showDesk.Checked = false;
            _volume.Value = 60;
            if (_volLabel != null) _volLabel.Text = "60%";
            _statusTip.Checked = true;
            _autoStart.Checked = false;
            _autoStartDelay.SelectedIndex = 2;
            _autoLaunch.Checked = false;
            SaveAll();
        }

        string CaptureHotkey()
        {
            using (var f = new HotkeyCaptureForm())
            {
                if (f.ShowDialog(this) == DialogResult.OK && !string.IsNullOrEmpty(f.Result))
                    return f.Result;
            }
            return null;
        }

        void LayoutMode()
        {
            bool mask = _rMask.Checked;
            float s = _appliedDpi <= 0 ? 1f : _appliedDpi;
            if (_showDesk != null) _showDesk.Visible = mask;
            int py = (int)((mask ? 146 : 116) * s);
            if (_rPopup != null) _rPopup.Location = new Point((int)(22 * s), py);
            if (_popupDesc != null) _popupDesc.Location = new Point((int)(44 * s), py + (int)(22 * s));
            if (_targetLabel != null) _targetLabel.Location = new Point((int)(22 * s), py + (int)(50 * s));
            if (_display != null) _display.Location = new Point((int)(160 * s), py + (int)(48 * s));
            if (_identifyBtn != null) _identifyBtn.Location = new Point((int)(390 * s), py + (int)(46 * s));
        }

        void SwitchGame(int slot)
        {
            if (GameSlots.Active == slot.ToString()) { UpdateGameSelection(); return; }
            ApplyPerGameToConfig();

            if (slot == 1)
            {
                if (string.IsNullOrEmpty(Config.Get("g1.gamePath")) || !File.Exists(Config.Get("g1.gamePath")))
                    TryDetectPetitPlanet();
                if (string.IsNullOrEmpty(Config.Get("g1.gamePath")))
                {
                    using (var f = new CustomGameForm("", "PetitPlanet"))
                    {
                        if (f.ShowDialog(this) != DialogResult.OK || string.IsNullOrEmpty(f.GamePath))
                        {
                            UpdateGameSelection();
                            return;
                        }
                        Config.Set("g1.gamePath", f.GamePath);
                        Config.Set("g1.processName", f.ProcessName);
                    }
                }
            }
            else if (string.IsNullOrEmpty(Config.Get("g2.gamePath")))
            {
                using (var f = new CustomGameForm(Config.Get("g2.gamePath"), Config.Get("g2.processName")))
                {
                    if (f.ShowDialog(this) != DialogResult.OK || string.IsNullOrEmpty(f.GamePath))
                    {
                        UpdateGameSelection();
                        return;
                    }
                    Config.Set("g2.gamePath", f.GamePath);
                    Config.Set("g2.processName", f.ProcessName);
                }
            }

            GameSlots.SwitchTo(slot.ToString());
            ReloadPerGameFromConfig();
            UpdateGameSelection();
        }

        void UpdateGameSelection()
        {
            bool isPetit = GameSlots.Active == "1";
            _rPetit.Checked = isPetit;
            _rCustom.Checked = !isPetit;
            _info1.Text = SlotInfo("1");
            _info2.Text = SlotInfo("2");
            LayoutGameCard();
        }

        void LayoutGameCard()
        {
            if (_card1 == null || _info1 == null || _info2 == null) return;
            float s = S;
            int h1 = InfoHeight(_info1.Text);
            _info1.Height = h1;
            int row2Y = _info1.Top + h1 + (int)(8 * s);
            if (_rCustom != null) _rCustom.Location = new Point((int)(22 * s), row2Y);
            if (_man2 != null) _man2.Location = new Point((int)(110 * s), row2Y - (int)(2 * s));
            _info2.Location = new Point((int)(44 * s), row2Y + (int)(26 * s));
            int h2 = InfoHeight(_info2.Text);
            _info2.Height = h2;
            int cardH = _info2.Top + h2 + (int)(10 * s);
            _card1.Height = cardH;

            int y = _card1.Top + cardH + (int)(12 * s);
            var cards = new[] { _card2, _card3, _card4, _card5 };
            foreach (var c in cards)
            {
                if (c == null) continue;
                c.Top = y;
                y += c.Height + (int)(12 * s);
            }
        }

        int InfoHeight(string text)
        {
            if (string.IsNullOrEmpty(text)) text = " ";
            int w = _info1 != null ? Math.Max(120, _info1.Width - 8) : 480;
            var sz = TextRenderer.MeasureText(text, Ui.F9, new Size(w, 0), TextFormatFlags.WordBreak);
            int min = TextRenderer.MeasureText("测", Ui.F9).Height * 2;
            int h = sz.Height + 8;
            return h < min ? min : h;
        }

        string SlotInfo(string slot)
        {
            string path = Config.Get("g" + slot + ".gamePath");
            string proc = Config.Get("g" + slot + ".processName");
            if (string.IsNullOrEmpty(path)) return "未设置（点「自动检测」或「手动选择」）";
            return "进程：" + proc + "\r\n路径：" + path;
        }

        TextBox MakeInfo()
        {
            var t = new TextBox();
            t.Multiline = true;
            t.ReadOnly = true;
            t.WordWrap = true;
            t.ScrollBars = ScrollBars.None;
            t.BorderStyle = BorderStyle.None;
            t.BackColor = Ui.Card;
            t.ForeColor = Ui.TextSoft;
            t.Font = Ui.F9;
            t.Width = 500;
            t.Height = 46;
            t.TabStop = false;
            return t;
        }

        bool TryDetectPetitPlanet()
        {
            string p, proc;
            if (GameDetect.FindPetitPlanet(out p, out proc))
            {
                Config.Set("g1.gamePath", p);
                Config.Set("g1.processName", proc);
                if (GameSlots.Active == "1") { Config.Set("gamePath", p); Config.Set("processName", proc); }
                return true;
            }
            return false;
        }

        void ForceDetect()
        {
            Cursor = Cursors.WaitCursor;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                string p = "", proc = "";
                bool ok = GameDetect.FindPetitPlanet(out p, out proc);
                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        try { Cursor = Cursors.Default; } catch { }
                        if (ok)
                        {
                            Config.Set("g1.gamePath", p);
                            Config.Set("g1.processName", proc);
                            if (GameSlots.Active == "1") { Config.Set("gamePath", p); Config.Set("processName", proc); }
                            UpdateGameSelection();
                            MessageBox.Show("已检测到星布谷地：\n" + p, "布谷壁纸", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        }
                        else
                        {
                            MessageBox.Show("未自动检测到星布谷地，请手动选择路径与进程。", "布谷壁纸", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            ManualPickPath(1);
                        }
                    }));
                }
                catch { }
            });
        }

        void ApplyPerGameToConfig()
        {
            Config.Set("hotkeyToggle", _htToggle.Text.Trim());
            Config.Set("hotkeyExit", _htExit.Text.Trim());
            Config.Set("operateMode", _rPopup.Checked ? "front" : "hideicons");
            if (_display.SelectedIndex >= 0 && _display.SelectedIndex < _displayVals.Count)
                Config.Set("targetDisplay", _displayVals[_display.SelectedIndex]);
            Config.Set("mute", _mute.Checked ? "true" : "false");
            Config.Set("showDesktopOnOperate", _showDesk.Checked ? "true" : "false");
            Config.Set("volume", _volume.Value.ToString());
        }

        void ReloadPerGameFromConfig()
        {
            _htToggle.Text = Config.Get("hotkeyToggle");
            _htExit.Text = Config.Get("hotkeyExit");
            string mode = Config.Get("operateMode");
            _rPopup.Checked = mode.Equals("front", StringComparison.OrdinalIgnoreCase);
            _rMask.Checked = !_rPopup.Checked;
            _mute.Checked = Config.GetBool("mute");
            _showDesk.Checked = Config.GetBool("showDesktopOnOperate");
            _volume.Value = Math.Max(0, Math.Min(100, Config.GetInt("volume")));
            _volLabel.Text = _volume.Value + "%";
            LoadDisplayCombo();
            LayoutMode();
        }

        void LoadDisplayCombo()
        {
            _display.Items.Clear();
            _displayVals.Clear();
            var screens = Screen.AllScreens;
            for (int i = 0; i < screens.Length; i++)
            {
                var sc = screens[i];
                string label = string.Format("{0}. {1} · {2}x{3}", i + 1, sc.Primary ? "主显示器" : sc.DeviceName, sc.Bounds.Width, sc.Bounds.Height);
                _display.Items.Add(label);
                _displayVals.Add(sc.Primary ? "primary" : sc.DeviceName);
            }
            if (_display.Items.Count == 0) { _display.Items.Add("1. 主显示器"); _displayVals.Add("primary"); }
            string cur = Config.Get("targetDisplay");
            if (string.IsNullOrEmpty(cur)) cur = "primary";
            int idx = -1;
            for (int i = 0; i < _displayVals.Count; i++)
                if (_displayVals[i].Equals(cur, StringComparison.OrdinalIgnoreCase)) { idx = i; break; }
            _display.SelectedIndex = idx >= 0 ? idx : 0;
        }

        void LoadAll()
        {
            ReloadPerGameFromConfig();
            _statusTip.Checked = Config.GetBool("statusTip");
            _autoStart.Checked = Config.GetBool("autoStart");
            _autoLaunch.Checked = Config.GetBool("autoLaunchGame");
            int delayVal = Config.GetInt("autoStartDelay");
            int di = 0;
            for (int i = 0; i < DelayValues.Length; i++) if (DelayValues[i] == delayVal) { di = i; break; }
            _autoStartDelay.SelectedIndex = di;
            UpdateGameSelection();
            LayoutMode();
        }

        void ManualPickPath(int slot)
        {
            string curPath = Config.Get("g" + slot + ".gamePath");
            string curProc = Config.Get("g" + slot + ".processName");
            using (var f = new CustomGameForm(curPath, curProc))
            {
                if (f.ShowDialog(this) != DialogResult.OK || string.IsNullOrEmpty(f.GamePath)) return;
                Config.Set("g" + slot + ".gamePath", f.GamePath);
                Config.Set("g" + slot + ".processName", f.ProcessName);
                if (GameSlots.Active == slot.ToString())
                {
                    Config.Set("gamePath", f.GamePath);
                    Config.Set("processName", f.ProcessName);
                }
                GameSlots.SaveActive();
                UpdateGameSelection();
            }
        }

        void SaveAll()
        {
            ApplyPerGameToConfig();
            GameSlots.SaveActive();
            Config.Set("statusTip", _statusTip.Checked ? "true" : "false");
            Config.Set("autoStart", _autoStart.Checked ? "true" : "false");
            int delay = DelayValues[_autoStartDelay.SelectedIndex];
            Config.Set("autoStartDelay", delay.ToString());
            Config.Set("autoLaunchGame", _autoLaunch.Checked ? "true" : "false");
            AutoStart.Apply(_autoStart.Checked, delay);
        }
    }

    // ============ 14. 首次安装向导（欢迎 → 风险提示 → 基本设置） ============
    class SetupForm : CozyForm
    {
        Panel[] _pages;
        int _page = 0;
        Button _next, _back;
        CheckBox _agree;
        TextBox _gamePath, _process;

        public SetupForm() : base("欢迎使用 布谷壁纸", "首次安装向导")
        {
            ClientSize = new Size(560, 560);
            BackColor = Ui.Bg;

            var scroll = new Panel();
            scroll.Dock = DockStyle.Fill;
            scroll.BackColor = Ui.Bg;
            Body.Controls.Add(scroll);

            var bar = new Panel();
            bar.Dock = DockStyle.Bottom;
            bar.Height = 80;
            bar.BackColor = Ui.Bg;
            Body.Controls.Add(bar);

            _back = Ui.Btn("上一步", 24, 20, 100, 40, Ui.Soft, Ui.Text);
            _back.Visible = false;
            _back.Click += (s, e) => Go(_page - 1);
            bar.Controls.Add(_back);

            _next = Ui.Btn("下一步", 190, 20, 140, 40, Ui.Accent, Color.White);
            _next.Click += (s, e) => { if (PageOk()) Go(_page + 1); };
            bar.Controls.Add(_next);

            _pages = new Panel[3];
            for (int i = 0; i < 3; i++)
            {
                _pages[i] = new Panel();
                _pages[i].Dock = DockStyle.Fill;
                _pages[i].BackColor = Ui.Bg;
                _pages[i].Visible = (i == 0);
                scroll.Controls.Add(_pages[i]);
            }

            // 第 0 页：欢迎
            var p0 = _pages[0];
            var big = new PictureBox();
            big.Size = new Size(150, 150);
            big.Location = new Point((560 - 150) / 2, 30);
            big.SizeMode = PictureBoxSizeMode.Zoom;
            big.BackColor = Ui.Bg;
            try { big.Image = AppIcon.ToImage(); } catch { }
            p0.Controls.Add(big);
            var t0 = Ui.Lbl("布谷壁纸", 0, 204, Ui.F15, Ui.Text);
            t0.AutoSize = false;
            t0.Width = 560;
            t0.TextAlign = ContentAlignment.MiddleCenter;
            p0.Controls.Add(t0);
            var d0 = Ui.Lbl("把游戏变成桌面壁纸，按热键直接操作。", 0, 248, Ui.F10, Ui.TextSoft);
            d0.AutoSize = false;
            d0.Width = 560;
            d0.TextAlign = ContentAlignment.MiddleCenter;
            p0.Controls.Add(d0);

            // 第 1 页：风险提示
            var p1 = _pages[1];
            p1.Controls.Add(Ui.Lbl("重要提示", 30, 24, Ui.F12, Ui.Text));
            var risk = new Label();
            risk.Text = "本工具通过修改游戏窗口、发送模拟按键、转发输入实现画面壁纸化与操作，\n可能违反游戏服务条款，存在账号封禁风险。\n\n请仅用于个人学习研究，后果自负；建议先用小号测试。";
            risk.Bounds = new Rectangle(30, 66, 500, 240);
            risk.Font = Ui.F10;
            risk.ForeColor = Ui.Text;
            risk.BackColor = Ui.Bg;
            p1.Controls.Add(risk);
            _agree = Ui.Chk("我已了解风险，自行承担后果", 30, 320);
            _agree.BackColor = Ui.Bg;
            p1.Controls.Add(_agree);

            // 第 2 页：基本设置
            var p2 = _pages[2];
            p2.Controls.Add(Ui.Lbl("基本设置", 30, 24, Ui.F12, Ui.Text));
            p2.Controls.Add(Ui.Lbl("游戏路径", 30, 74, Ui.F9, Ui.TextSoft));
            _gamePath = Ui.Tb(30, 96, 400);
            p2.Controls.Add(_gamePath);
            var br = Ui.Btn("浏览…", 440, 96, 90, 30, Ui.Sky, Color.White);
            br.Click += (s, e) =>
            {
                using (var ofd = new OpenFileDialog())
                {
                    ofd.Filter = "可执行文件 (*.exe)|*.exe|所有文件 (*.*)|*.*";
                    if (ofd.ShowDialog() == DialogResult.OK) _gamePath.Text = ofd.FileName;
                }
            };
            p2.Controls.Add(br);
            p2.Controls.Add(Ui.Lbl("进程名", 30, 140, Ui.F9, Ui.TextSoft));
            _process = Ui.Tb(30, 162, 300);
            p2.Controls.Add(_process);
            p2.Controls.Add(Ui.Lbl("可在任务管理器查看进程名；留空则自动取游戏路径的文件名。", 30, 200, Ui.F9, Ui.TextSoft));

            _gamePath.Text = Config.Get("gamePath");
            _process.Text = Config.Get("processName");
        }

        void Go(int i)
        {
            if (i < 0 || i >= _pages.Length) return;
            _page = i;
            for (int k = 0; k < _pages.Length; k++) _pages[k].Visible = (k == i);
            _back.Visible = i > 0;
            _next.Text = (i == _pages.Length - 1) ? "完成" : "下一步";
        }

        bool PageOk()
        {
            if (_page == 1 && !_agree.Checked)
            {
                MessageBox.Show("请先勾选「我已了解风险」。", "布谷壁纸");
                return false;
            }
            if (_page == _pages.Length - 1)
            {
                try
                {
                    Config.Set("gamePath", _gamePath.Text.Trim());
                    Config.Set("processName", _process.Text.Trim());
                }
                catch { }
                DialogResult = DialogResult.OK;
                Close();
                return false;
            }
            return true;
        }
    }
}
