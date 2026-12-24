using System.Runtime.InteropServices;
using AudioBack.Core.Configuration;

namespace AudioBack.App.Services;

public sealed record TrayMenuItem(string Text, Action? Action = null);

/// <summary>Tray icon, its menu, notifications and the global shortcut, on the window's message loop.</summary>
internal sealed class NativeShell : IDisposable
{
    private const int WmHotkey = 0x0312, WmContextMenu = 0x007B, WmTray = 0x8001;
    private const int NinSelect = 0x400, NinKeySelect = 0x401, NinBalloonClick = 0x405;
    private const int NimAdd = 0, NimModify = 1, NimDelete = 2, NimSetVersion = 4;
    private const int NifMessage = 1, NifIcon = 2, NifTip = 4, NifInfo = 0x10, NifShowTip = 0x80;
    private const int HotkeyId = 1;

    private readonly nint _window;
    private readonly SubclassProc _proc;
    private readonly Dictionary<string, nint> _icons = [];
    private readonly uint _taskbarCreated = RegisterWindowMessage("TaskbarCreated");
    private string _icon = "app", _tip = "";

    public NativeShell(nint window)
    {
        _window = window;
        _proc = WindowProc;
        SetWindowSubclass(window, _proc, 1, 0);
        Add();
    }

    public event Action? Activated;
    public event Action? HotkeyPressed;
    public Func<IReadOnlyList<TrayMenuItem>> Menu { get; set; } = () => [];

    /// <returns>False when another application already owns the shortcut.</returns>
    public bool SetHotkey(Hotkey hotkey)
    {
        UnregisterHotKey(_window, HotkeyId);
        if (hotkey == Hotkey.None) return true;
        const int noRepeat = 0x4000;
        return RegisterHotKey(_window, HotkeyId, (int)hotkey.Modifiers | noRepeat, hotkey.VirtualKey);
    }

    public void ClearHotkey() => UnregisterHotKey(_window, HotkeyId);

    /// <param name="icon">Name of an .ico file in Assets.</param>
    public void Update(string icon, string tip)
    {
        if (icon == _icon && tip == _tip) return;
        _icon = icon;
        _tip = tip;
        var data = Data(NifIcon | NifTip | NifShowTip);
        Shell_NotifyIcon(NimModify, ref data);
    }

    public void Notify(string title, string text)
    {
        var data = Data(NifInfo);
        data.InfoTitle = Limit(title, 63);
        data.Info = Limit(text, 255);
        Shell_NotifyIcon(NimModify, ref data);
    }

    public void Dispose()
    {
        ClearHotkey();
        var data = Data(0);
        Shell_NotifyIcon(NimDelete, ref data);
        RemoveWindowSubclass(_window, _proc, 1);
        foreach (nint icon in _icons.Values) DestroyIcon(icon);
    }

    private void Add()
    {
        var data = Data(NifMessage | NifIcon | NifTip | NifShowTip);
        Shell_NotifyIcon(NimAdd, ref data);
        data.Version = 4;
        Shell_NotifyIcon(NimSetVersion, ref data);
    }

    private NotifyIconData Data(int flags) => new()
    {
        Size = Marshal.SizeOf<NotifyIconData>(),
        Window = _window,
        Id = 1,
        Flags = flags,
        CallbackMessage = WmTray,
        Icon = LoadIcon(_icon),
        Tip = Limit(_tip, 127),
        Info = "",
        InfoTitle = "",
    };

    private nint LoadIcon(string name)
    {
        if (_icons.TryGetValue(name, out nint icon)) return icon;
        const int imageIcon = 1, fromFile = 0x10;
        int size = 16 * GetDpiForWindow(_window) / 96;
        return _icons[name] = LoadImage(0, Path.Combine(AppContext.BaseDirectory, "Assets", name + ".ico"), imageIcon, size, size, fromFile);
    }

    private nint WindowProc(nint window, uint message, nint wParam, nint lParam, nuint id, nuint reference)
    {
        if (message == WmHotkey && wParam == HotkeyId)
        {
            HotkeyPressed?.Invoke();
        }
        else if (message == WmTray)
        {
            int code = (int)(lParam & 0xFFFF);
            if (code is NinSelect or NinKeySelect or NinBalloonClick) Activated?.Invoke();
            else if (code == WmContextMenu) ShowMenu();
        }
        else if (message == _taskbarCreated)
        {
            Add();
        }

        return DefSubclassProc(window, message, wParam, lParam);
    }

    private void ShowMenu()
    {
        const int grayed = 1, separator = 0x800, returnCommand = 0x100, rightButton = 2;
        IReadOnlyList<TrayMenuItem> items = Menu();
        nint menu = CreatePopupMenu();
        for (int i = 0; i < items.Count; i++)
        {
            int flags = items[i].Text.Length == 0 ? separator : items[i].Action is null ? grayed : 0;
            AppendMenu(menu, flags, i + 1, items[i].Text);
        }

        GetCursorPos(out Point point);
        SetForegroundWindow(_window);
        int choice = TrackPopupMenu(menu, returnCommand | rightButton, point.X, point.Y, 0, _window, 0);
        DestroyMenu(menu);
        if (choice > 0) items[choice - 1].Action?.Invoke();
    }

    private static string Limit(string text, int length) => text.Length <= length ? text : text[..length];

    private delegate nint SubclassProc(nint window, uint message, nint wParam, nint lParam, nuint id, nuint reference);

    [StructLayout(LayoutKind.Sequential)]
    private struct Point
    {
        public int X, Y;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NotifyIconData
    {
        public int Size;
        public nint Window;
        public int Id, Flags, CallbackMessage;
        public nint Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
        public int State, StateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Info;
        public int Version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string InfoTitle;
        public int InfoFlags;
        public Guid Item;
        public nint BalloonIcon;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "Shell_NotifyIconW")]
    private static extern bool Shell_NotifyIcon(int message, ref NotifyIconData data);

    [DllImport("comctl32.dll")] private static extern bool SetWindowSubclass(nint window, SubclassProc proc, nuint id, nuint reference);
    [DllImport("comctl32.dll")] private static extern bool RemoveWindowSubclass(nint window, SubclassProc proc, nuint id);
    [DllImport("comctl32.dll")] private static extern nint DefSubclassProc(nint window, uint message, nint wParam, nint lParam);
    [DllImport("user32.dll")] private static extern bool RegisterHotKey(nint window, int id, int modifiers, int key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(nint window, int id);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "RegisterWindowMessageW")] private static extern uint RegisterWindowMessage(string name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "LoadImageW")] private static extern nint LoadImage(nint instance, string name, int type, int width, int height, int flags);
    [DllImport("user32.dll")] private static extern bool DestroyIcon(nint icon);
    [DllImport("user32.dll")] private static extern int GetDpiForWindow(nint window);
    [DllImport("user32.dll")] private static extern nint CreatePopupMenu();
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "AppendMenuW")] private static extern bool AppendMenu(nint menu, int flags, nint id, string text);
    [DllImport("user32.dll")] private static extern bool DestroyMenu(nint menu);
    [DllImport("user32.dll")] private static extern int TrackPopupMenu(nint menu, int flags, int x, int y, int reserved, nint window, nint rect);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Point point);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint window);
}
