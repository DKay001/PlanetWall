// PetitPlanetWallpaper.cs  — 《星布谷地》方案A：桌面嵌入 + 热键切换 + 音频控制
// 编译目标：.NET Framework 4.x（用 Windows 自带的 csc.exe，见 build.bat）
// 需要以管理员身份运行（跨进程 SetParent / 控制音量需要管理员权限）。
//
// 使用说明见同目录「使用说明.md」。

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace PetitPlanetWallpaper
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
            if (!Config.GetBool("autoWindowed")) return;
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
            Text = "连接其它运行中的游戏";
            ClientSize = new Size(460, 360);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;

            var label = new Label { Text = "选择要连接的游戏（进程名 — 窗口标题）：", Dock = DockStyle.Top, Height = 32, Padding = new Padding(8, 9, 0, 0) };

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
        HotkeyForm _form;
        OverlayForm _overlay;
        StatusToastForm _toast;
        Timer _pollTimer;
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
            _icon.Icon = CreateTrayIcon();
            _icon.Text = "星布谷地动态壁纸";
            _icon.ContextMenuStrip = _menu;
            _icon.DoubleClick += (s, e) => ToggleMode();
            _icon.Visible = true;

            UpdateStatus();

            _pollTimer = new Timer();
            _pollTimer.Interval = 1000;
            _pollTimer.Tick += PollTick;

            Log.Write("程序已启动");
        }

        ContextMenuStrip _menu;

        void BuildMenu()
        {
            _menu = new ContextMenuStrip();

            _menu.Items.Add("启动游戏并嵌入", null, (s, e) => StartGame());
            _menu.Items.Add("连接已有窗口并嵌入", null, (s, e) => { Game.Embed(); if (!Game.Embedded) MessageBox.Show("嵌入失败：请确认游戏已设为「窗口化/无边框」，并查看同目录 log.txt 里的「WorkerW 诊断」信息。"); UpdateStatus(); });
            _menu.Items.Add("连接其它运行中的游戏…", null, (s, e) => ConnectOtherGame());
            _menu.Items.Add(new ToolStripSeparator());

            _modeItem = new ToolStripMenuItem("切换到操作模式");
            _modeItem.Click += (s, e) => ToggleMode();
            _menu.Items.Add(_modeItem);

            _operateMenu = new ToolStripMenuItem("操作模式");
            RefreshOperateMenu();
            _menu.Items.Add(_operateMenu);

            _menu.Items.Add("还原游戏为普通窗口", null, (s, e) => RestoreGameToNormal());

            _muteItem = new ToolStripMenuItem("游戏静音") { CheckOnClick = true };
            _muteItem.Checked = Config.GetBool("mute");
            _muteItem.CheckedChanged += (s, e) => { Audio.SetMute(Game.GetPid(), _muteItem.Checked); Config.Set("mute", _muteItem.Checked ? "true" : "false"); };
            _menu.Items.Add(_muteItem);

            var vol = new ToolStripMenuItem("音量");
            vol.DropDownItems.Add("25%", null, (s, e) => SetVolume(0.25f));
            vol.DropDownItems.Add("50%", null, (s, e) => SetVolume(0.50f));
            vol.DropDownItems.Add("75%", null, (s, e) => SetVolume(0.75f));
            vol.DropDownItems.Add("100%", null, (s, e) => SetVolume(1.0f));
            _menu.Items.Add(vol);

            _displayMenu = new ToolStripMenuItem("目标显示器");
            RefreshDisplayMenu();
            _menu.Items.Add(_displayMenu);

            var statusTipItem = new ToolStripMenuItem("状态提示") { CheckOnClick = true };
            statusTipItem.Checked = Config.GetBool("statusTip");
            statusTipItem.CheckedChanged += (s, e) => Config.Set("statusTip", statusTipItem.Checked ? "true" : "false");
            _menu.Items.Add(statusTipItem);

            var showDesktopItem = new ToolStripMenuItem("点按壁纸模式进入时显示桌面") { CheckOnClick = true };
            showDesktopItem.Checked = Config.GetBool("showDesktopOnOperate");
            showDesktopItem.CheckedChanged += (s, e) => Config.Set("showDesktopOnOperate", showDesktopItem.Checked ? "true" : "false");
            _menu.Items.Add(showDesktopItem);

            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add("切换为窗口模式", null, (s, e) => Game.SwitchToWindowed());
            _menu.Items.Add("切换为全屏", null, (s, e) => Game.SwitchToFullscreen());
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add("退出", null, (s, e) => ExitApp());
        }

        void RefreshDisplayMenu()
        {
            _displayMenu.DropDownItems.Clear();
            string current = Config.Get("targetDisplay");
            if (string.IsNullOrEmpty(current)) current = "primary";

            var primaryItem = new ToolStripMenuItem(string.Format("主显示器 · {0}x{1}",
                Screen.PrimaryScreen.Bounds.Width, Screen.PrimaryScreen.Bounds.Height));
            primaryItem.Checked = current.Equals("primary", StringComparison.OrdinalIgnoreCase);
            primaryItem.Click += (s, e) => PickDisplay("primary");
            _displayMenu.DropDownItems.Add(primaryItem);

            foreach (Screen sc in Screen.AllScreens)
            {
                if (sc.Primary) continue;
                string name = sc.DeviceName;
                var item = new ToolStripMenuItem(string.Format("{0} · {1}x{2}",
                    name, sc.Bounds.Width, sc.Bounds.Height));
                item.Checked = current.Equals(name, StringComparison.OrdinalIgnoreCase);
                item.Click += (s, e) => PickDisplay(name);
                _displayMenu.DropDownItems.Add(item);
            }
        }

        void PickDisplay(string target)
        {
            Config.Set("targetDisplay", target);
            if (Game.Embedded) { Game.Restore(); Game.Embed(); }
            RefreshDisplayMenu();
            UpdateStatus();
        }

        void RefreshOperateMenu()
        {
            _operateMenu.DropDownItems.Clear();
            string current = Config.Get("operateMode");

            var a = new ToolStripMenuItem("点按壁纸（适合星布谷地）");
            a.Checked = current.Equals("hideicons", StringComparison.OrdinalIgnoreCase);
            a.Click += (s, e) => { Config.Set("operateMode", "hideicons"); RefreshOperateMenu(); UpdateStatus(); };
            _operateMenu.DropDownItems.Add(a);

            var b = new ToolStripMenuItem("切换窗口（适合原神等）");
            b.Checked = current.Equals("front", StringComparison.OrdinalIgnoreCase);
            b.Click += (s, e) => { Config.Set("operateMode", "front"); RefreshOperateMenu(); UpdateStatus(); };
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
                if (!Game.Embedded) { _icon.Text = "星布谷地动态壁纸 · 未嵌入"; _modeItem.Text = "隐藏图标以操作游戏"; }
                else if (_iconsHidden) { _icon.Text = "星布谷地动态壁纸 · 操作模式（点壁纸）"; _modeItem.Text = "恢复桌面图标"; }
                else { _icon.Text = "星布谷地动态壁纸 · 壁纸模式"; _modeItem.Text = "隐藏图标以操作游戏"; }
            }
            else
            {
                if (Game.Embedded) { _icon.Text = "星布谷地动态壁纸 · 壁纸模式"; _modeItem.Text = "切换到操作模式（还原窗口）"; }
                else { _icon.Text = "星布谷地动态壁纸 · 普通窗口"; _modeItem.Text = "切换到壁纸模式"; }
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

        static Icon CreateTrayIcon()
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
                if (_muteItem.Checked) _muteItem.Checked = false;
            }
        }

        void StartGame()
        {
            string path = Config.Get("gamePath");
            if (!File.Exists(path)) { MessageBox.Show("找不到游戏：" + path + "\n请编辑 config.ini 的 gamePath。"); return; }
            try
            {
                Process.Start(path);
                Log.Write("已启动游戏：" + path);
            }
            catch (Exception e) { MessageBox.Show("启动失败：" + e.Message); return; }

            _pollTicks = 0;
            _pollTimer.Start();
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
                _icon.Dispose();
                _menu.Dispose();
                _form.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    // ============ 8. 入口 ============
    static class Program
    {
        [STAThread]
        static void Main()
        {
            Application.ThreadException += (s, e) =>
            {
                Log.Write("未处理异常: " + e.Exception);
                MessageBox.Show("程序出错：" + e.Exception.Message + "\n\n完整信息已写入 log.txt。", "星布谷地动态壁纸", MessageBoxButtons.OK, MessageBoxIcon.Error);
            };
            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
            {
                Log.Write("致命异常: " + (e.ExceptionObject == null ? "(null)" : e.ExceptionObject.ToString()));
            };

            bool createdNew;
            using (System.Threading.Mutex m = new System.Threading.Mutex(true, "PetitPlanetWallpaper_SingleInstance", out createdNew))
            {
                if (!createdNew)
                {
                    MessageBox.Show("程序已在运行（请看任务栏右下角托盘图标）。");
                    return;
                }
                Config.Load();
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new TrayApp());
            }
        }
    }
}
