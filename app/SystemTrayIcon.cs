using System.IO;
using System.Runtime.InteropServices;

namespace Sator;

public readonly record struct TrayMenuState(bool AltSpeedActive, int ActiveCount, string DownText, string UpText);

/// Native zero-dependency Win32 Windows 11 system tray icon controller for Sator.
public sealed class SystemTrayIcon : IDisposable
{
    public const string SingleInstanceShowMessageName = "Sator_ActivateExistingInstance_Msg";

    private const uint WM_ENDSESSION = 0x0016;
    private const uint WM_GETMINMAXINFO = 0x0024;
    private const uint WM_NCDESTROY = 0x0082;
    private const uint WM_LBUTTONUP = 0x0202;
    private const uint WM_LBUTTONDBLCLK = 0x0203;
    private const uint WM_RBUTTONUP = 0x0205;
    private const uint WM_APP = 0x8000;
    private const uint WM_TRAYICON = WM_APP + 0x104;

    private const nuint SubclassId = 0x53415452; // "SATR"
    private const uint TrayIconId = 1;

    private const uint NIM_ADD = 0x00000000;
    private const uint NIM_MODIFY = 0x00000001;
    private const uint NIM_DELETE = 0x00000002;

    private const uint NIF_MESSAGE = 0x00000001;
    private const uint NIF_ICON = 0x00000002;
    private const uint NIF_TIP = 0x00000004;
    private const uint NIF_INFO = 0x00000010;
    private const uint NIIF_INFO = 0x00000001;

    private const uint IMAGE_ICON = 1;
    private const uint LR_LOADFROMFILE = 0x00000010;
    private const int SM_CXSMICON = 49;
    private const int SM_CYSMICON = 50;
    private static readonly IntPtr IDI_APPLICATION = new(32512);
    private static readonly IntPtr HWND_BROADCAST = new(0xFFFF);

    private const uint MF_STRING = 0x00000000;
    private const uint MF_CHECKED = 0x00000008;
    private const uint MF_SEPARATOR = 0x00000800;

    private const uint TPM_RIGHTBUTTON = 0x0002;
    private const uint TPM_NONOTIFY = 0x0080;
    private const uint TPM_RETURNCMD = 0x0100;

    private const uint CmdOpen = 1001;
    private const uint CmdResumeAll = 1002;
    private const uint CmdPauseAll = 1003;
    private const uint CmdToggleAlt = 1004;
    private const uint CmdExit = 1005;

    private delegate IntPtr SubclassProc(
        IntPtr hWnd, uint uMsg, IntPtr wParam, IntPtr lParam,
        nuint uIdSubclass, nuint dwRefData);

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X; public int Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MINMAXINFO
    {
        public POINT ptReserved;
        public POINT ptMaxSize;
        public POINT ptMaxPosition;
        public POINT ptMinTrackSize;
        public POINT ptMaxTrackSize;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NOTIFYICONDATAW
    {
        public uint cbSize;
        public IntPtr hWnd;
        public uint uID;
        public uint uFlags;
        public uint uCallbackMessage;
        public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string szTip;
        public uint dwState;
        public uint dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string szInfo;
        public uint uTimeoutOrVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        public string szInfoTitle;
        public uint dwInfoFlags;
        public Guid guidItem;
        public IntPtr hBalloonIcon;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool Shell_NotifyIconW(uint dwMessage, ref NOTIFYICONDATAW lpData);
    [DllImport("comctl32.dll", SetLastError = true)]
    private static extern bool SetWindowSubclass(IntPtr hWnd, SubclassProc pfnSubclass, nuint uIdSubclass, nuint dwRefData);
    [DllImport("comctl32.dll", SetLastError = true)]
    private static extern bool RemoveWindowSubclass(IntPtr hWnd, SubclassProc pfnSubclass, nuint uIdSubclass);
    [DllImport("comctl32.dll", SetLastError = true)]
    private static extern IntPtr DefSubclassProc(IntPtr hWnd, uint uMsg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint RegisterWindowMessageW(string lpString);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool PostMessageW(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr LoadImageW(IntPtr hInst, string lpszName, uint uType, int cxDesired, int cyDesired, uint fuLoad);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr LoadIconW(IntPtr hInst, IntPtr lpIconName);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);
    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);
    [DllImport("user32.dll")]
    private static extern IntPtr CreatePopupMenu();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool AppendMenuW(IntPtr hMenu, uint uFlags, uint uIDNewItem, string? lpNewItem);
    [DllImport("user32.dll")]
    private static extern bool DestroyMenu(IntPtr hMenu);
    [DllImport("user32.dll")]
    private static extern uint TrackPopupMenuEx(IntPtr hMenu, uint fuFlags, int x, int y, IntPtr hwnd, IntPtr lptpm);
    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out POINT lpPoint);
    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hWnd);

    private readonly IntPtr _hWnd;
    private readonly SubclassProc _subclassProc;
    private readonly uint _taskbarCreatedMsg;
    private readonly uint _singleInstanceShowMsg;
    private IntPtr _hIcon;
    private bool _ownsIcon;
    private bool _iconAdded;
    private bool _disposed;
    private string _tooltip = "Sator";
    private int _minWidthDip = 960;
    private int _minHeightDip = 580;

    public event Action? OpenRequested;
    public event Action? ResumeAllRequested;
    public event Action? PauseAllRequested;
    public event Action? ToggleAltSpeedRequested;
    public event Action? ExitRequested;
    public event Action? SystemShutdownRequested;

    public Func<TrayMenuState>? MenuStateProvider { get; set; }

    public SystemTrayIcon(IntPtr hWnd, string? iconPath)
    {
        _hWnd = hWnd;
        _subclassProc = WindowProc;
        _taskbarCreatedMsg = RegisterWindowMessageW("TaskbarCreated");
        _singleInstanceShowMsg = RegisterWindowMessageW(SingleInstanceShowMessageName);

        LoadAppIcon(iconPath);
        SetWindowSubclass(_hWnd, _subclassProc, SubclassId, 0);
        AddIcon();
    }

    public static void NotifyExistingInstance()
    {
        uint msg = RegisterWindowMessageW(SingleInstanceShowMessageName);
        if (msg != 0)
            PostMessageW(HWND_BROADCAST, msg, IntPtr.Zero, IntPtr.Zero);
    }

    private void LoadAppIcon(string? iconPath)
    {
        int cx = Math.Max(16, GetSystemMetrics(SM_CXSMICON));
        int cy = Math.Max(16, GetSystemMetrics(SM_CYSMICON));
        if (!string.IsNullOrWhiteSpace(iconPath) && File.Exists(iconPath))
        {
            _hIcon = LoadImageW(IntPtr.Zero, iconPath, IMAGE_ICON, cx, cy, LR_LOADFROMFILE);
            if (_hIcon != IntPtr.Zero)
            {
                _ownsIcon = true;
                return;
            }
        }
        _hIcon = LoadIconW(IntPtr.Zero, IDI_APPLICATION);
        _ownsIcon = false;
    }

    private void AddIcon()
    {
        if (_disposed) return;
        var nid = new NOTIFYICONDATAW
        {
            cbSize = (uint)Marshal.SizeOf<NOTIFYICONDATAW>(),
            hWnd = _hWnd,
            uID = TrayIconId,
            uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP,
            uCallbackMessage = WM_TRAYICON,
            hIcon = _hIcon,
            szTip = _tooltip,
            szInfo = string.Empty,
            szInfoTitle = string.Empty
        };
        _iconAdded = Shell_NotifyIconW(NIM_ADD, ref nid);
    }

    public void UpdateTooltip(string tip)
    {
        if (_disposed || !_iconAdded) return;
        string clean = tip.Length > 120 ? tip[..120] : tip;
        if (clean == _tooltip) return;
        _tooltip = clean;
        var nid = new NOTIFYICONDATAW
        {
            cbSize = (uint)Marshal.SizeOf<NOTIFYICONDATAW>(),
            hWnd = _hWnd,
            uID = TrayIconId,
            uFlags = NIF_TIP,
            szTip = _tooltip,
            szInfo = string.Empty,
            szInfoTitle = string.Empty
        };
        Shell_NotifyIconW(NIM_MODIFY, ref nid);
    }

    public void ShowNotification(string title, string body)
    {
        if (_disposed || !_iconAdded) return;
        var nid = new NOTIFYICONDATAW
        {
            cbSize = (uint)Marshal.SizeOf<NOTIFYICONDATAW>(),
            hWnd = _hWnd,
            uID = TrayIconId,
            uFlags = NIF_INFO,
            szTip = _tooltip,
            szInfoTitle = title.Length > 60 ? title[..60] : title,
            szInfo = body.Length > 240 ? body[..240] : body,
            dwInfoFlags = NIIF_INFO
        };
        Shell_NotifyIconW(NIM_MODIFY, ref nid);
    }

    private IntPtr WindowProc(IntPtr hWnd, uint uMsg, IntPtr wParam, IntPtr lParam, nuint uIdSubclass, nuint dwRefData)
    {
        if (uMsg == WM_GETMINMAXINFO && lParam != IntPtr.Zero)
        {
            uint dpi = Math.Max(96u, GetDpiForWindow(hWnd));
            double scale = dpi / 96.0;
            var mmi = Marshal.PtrToStructure<MINMAXINFO>(lParam);
            mmi.ptMinTrackSize.X = (int)Math.Round(_minWidthDip * scale);
            mmi.ptMinTrackSize.Y = (int)Math.Round(_minHeightDip * scale);
            Marshal.StructureToPtr(mmi, lParam, false);
            return IntPtr.Zero;
        }

        if (uMsg == WM_TRAYICON)
        {
            uint mouseMsg = (uint)(lParam.ToInt64() & 0xFFFF);
            if (mouseMsg is WM_LBUTTONUP or WM_LBUTTONDBLCLK)
            {
                OpenRequested?.Invoke();
                return IntPtr.Zero;
            }
            if (mouseMsg == WM_RBUTTONUP)
            {
                ShowContextMenu();
                return IntPtr.Zero;
            }
        }
        else if (uMsg == _taskbarCreatedMsg && _taskbarCreatedMsg != 0)
        {
            AddIcon();
        }
        else if (uMsg == _singleInstanceShowMsg && _singleInstanceShowMsg != 0)
        {
            OpenRequested?.Invoke();
            return IntPtr.Zero;
        }
        else if (uMsg == WM_ENDSESSION && wParam != IntPtr.Zero)
        {
            SystemShutdownRequested?.Invoke();
        }
        else if (uMsg == WM_NCDESTROY)
        {
            Dispose();
        }

        return DefSubclassProc(hWnd, uMsg, wParam, lParam);
    }

    private void ShowContextMenu()
    {
        var hMenu = CreatePopupMenu();
        if (hMenu == IntPtr.Zero) return;

        try
        {
            var st = MenuStateProvider?.Invoke() ?? new TrayMenuState(false, 0, "0 B/s", "0 B/s");
            AppendMenuW(hMenu, MF_STRING, CmdOpen, L10n.Get("tray_open"));
            AppendMenuW(hMenu, MF_SEPARATOR, 0, null);
            AppendMenuW(hMenu, MF_STRING, CmdResumeAll, L10n.Get("tray_resume_all"));
            AppendMenuW(hMenu, MF_STRING, CmdPauseAll, L10n.Get("tray_pause_all"));
            AppendMenuW(hMenu, MF_STRING | (st.AltSpeedActive ? MF_CHECKED : 0), CmdToggleAlt, L10n.Get("tray_alt_speed"));
            AppendMenuW(hMenu, MF_SEPARATOR, 0, null);
            AppendMenuW(hMenu, MF_STRING, CmdExit, L10n.Get("tray_exit"));

            GetCursorPos(out var pt);
            SetForegroundWindow(_hWnd);
            uint cmd = TrackPopupMenuEx(hMenu, TPM_RIGHTBUTTON | TPM_NONOTIFY | TPM_RETURNCMD, pt.X, pt.Y, _hWnd, IntPtr.Zero);
            switch (cmd)
            {
                case CmdOpen: OpenRequested?.Invoke(); break;
                case CmdResumeAll: ResumeAllRequested?.Invoke(); break;
                case CmdPauseAll: PauseAllRequested?.Invoke(); break;
                case CmdToggleAlt: ToggleAltSpeedRequested?.Invoke(); break;
                case CmdExit: ExitRequested?.Invoke(); break;
            }
        }
        finally
        {
            DestroyMenu(hMenu);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_iconAdded)
        {
            var nid = new NOTIFYICONDATAW
            {
                cbSize = (uint)Marshal.SizeOf<NOTIFYICONDATAW>(),
                hWnd = _hWnd,
                uID = TrayIconId
            };
            Shell_NotifyIconW(NIM_DELETE, ref nid);
            _iconAdded = false;
        }
        RemoveWindowSubclass(_hWnd, _subclassProc, SubclassId);
        if (_ownsIcon && _hIcon != IntPtr.Zero)
        {
            DestroyIcon(_hIcon);
            _hIcon = IntPtr.Zero;
        }
    }
}
