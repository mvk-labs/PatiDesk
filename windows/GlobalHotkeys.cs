using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PatiDesk;

public enum HotkeyAction
{
    JumpIcons = 1,
    SwitchLevel = 3,
    CatsPlay = 4,
    ToggleHide = 5,
    QuickMenu = 6
}

/// <summary>
/// Lightweight Win32 global hotkey listener (RegisterHotKey + WM_HOTKEY on HWND_MESSAGE).
/// Zero background threads, zero polling, conflict-safe per-binding status reporting!
/// </summary>
public sealed class GlobalHotkeys : NativeWindow, IDisposable
{
    private const int WM_HOTKEY = 0x0312;

    [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private readonly Action<HotkeyAction> _onHotkey;
    private readonly List<int> _registeredIds = new();
    private readonly Dictionary<HotkeyAction, bool> _status = new();
    private bool _disposed;

    public IReadOnlyDictionary<HotkeyAction, bool> Status => _status;

    public GlobalHotkeys(Action<HotkeyAction> onHotkey)
    {
        _onHotkey = onHotkey;
        CreateHandle(new CreateParams { Caption = "PatiDeskHotkeys", Parent = new IntPtr(-3) /* HWND_MESSAGE */ });
    }

    public void Apply(PatiSettings settings)
    {
        if (_disposed || Handle == IntPtr.Zero) return;
        UnregisterAll();
        _status.Clear();

        if (!settings.EnableGlobalHotkeys) return;

        TryRegister(HotkeyAction.JumpIcons, settings.HotkeyIcons);
        TryRegister(HotkeyAction.SwitchLevel, settings.HotkeySwitch);
        TryRegister(HotkeyAction.CatsPlay, settings.HotkeyPlay);
        TryRegister(HotkeyAction.ToggleHide, settings.HotkeyHide);
        TryRegister(HotkeyAction.QuickMenu, settings.HotkeyMenu);
    }

    private void TryRegister(HotkeyAction action, HotkeyBinding binding)
    {
        if (!binding.Enabled)
        {
            _status[action] = false;
            return;
        }
        int vk = binding.ToVirtualKey();
        if (vk <= 0)
        {
            _status[action] = false;
            return;
        }
        int id = (int)action;
        bool ok = RegisterHotKey(Handle, id, binding.ToModifiers(), (uint)vk);
        if (ok) _registeredIds.Add(id);
        _status[action] = ok;
    }

    public bool IsRegistered(HotkeyAction action) => _status.TryGetValue(action, out bool ok) && ok;

    public string SummaryReport() =>
        string.Join(" ", Enum.GetValues<HotkeyAction>().Select(a => $"{a}={(IsRegistered(a) ? "OK" : "OFF/CONFLICT")}"));

    private void UnregisterAll()
    {
        foreach (int id in _registeredIds)
        {
            try { UnregisterHotKey(Handle, id); } catch { }
        }
        _registeredIds.Clear();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_HOTKEY)
        {
            int id = m.WParam.ToInt32();
            if (Enum.IsDefined(typeof(HotkeyAction), id))
                _onHotkey((HotkeyAction)id);
            m.Result = IntPtr.Zero;
            return;
        }
        base.WndProc(ref m);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        UnregisterAll();
        if (Handle != IntPtr.Zero) DestroyHandle();
    }
}
