using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;

namespace Mothership.Win32;

public sealed class GlobalHotkeyRegistration : IDisposable
{
    public const int WmHotKey = 0x0312;
    public const int LauncherHotkeyId = 0x4D53;
    public const int ClipboardHotkeyId = 0x4D54;
    public const int MicMuteHotkeyId = 0x4D55;

    private readonly HWND _hwnd;
    private readonly int _id;
    private bool _registered;

    public int Id => _id;
    public string DisplayBinding { get; }
    public bool IsRegistered => _registered;

    private GlobalHotkeyRegistration(HWND hwnd, int id, string displayBinding, bool registered)
    {
        _hwnd = hwnd;
        _id = id;
        DisplayBinding = displayBinding;
        _registered = registered;
    }

    public static GlobalHotkeyRegistration RegisterLauncherHotkey(nint hwnd, int id = LauncherHotkeyId)
    {
        var handle = new HWND(hwnd);
        const uint vkSpace = 0x20;

        // Primary choice: Alt+Space (with MOD_NOREPEAT)
        if (PInvoke.RegisterHotKey(handle, id, HOT_KEY_MODIFIERS.MOD_ALT | HOT_KEY_MODIFIERS.MOD_NOREPEAT, vkSpace))
            return new GlobalHotkeyRegistration(handle, id, "Alt+Space", true);

        // Fallback 1: Ctrl+Alt+Space
        if (PInvoke.RegisterHotKey(handle, id, HOT_KEY_MODIFIERS.MOD_CONTROL | HOT_KEY_MODIFIERS.MOD_ALT | HOT_KEY_MODIFIERS.MOD_NOREPEAT, vkSpace))
            return new GlobalHotkeyRegistration(handle, id, "Ctrl+Alt+Space", true);

        // Fallback 2: Ctrl+Shift+Space
        if (PInvoke.RegisterHotKey(handle, id, HOT_KEY_MODIFIERS.MOD_CONTROL | HOT_KEY_MODIFIERS.MOD_SHIFT | HOT_KEY_MODIFIERS.MOD_NOREPEAT, vkSpace))
            return new GlobalHotkeyRegistration(handle, id, "Ctrl+Shift+Space", true);

        return new GlobalHotkeyRegistration(handle, id, "Unavailable", false);
    }

    public static GlobalHotkeyRegistration RegisterClipboardHotkey(nint hwnd, int id = ClipboardHotkeyId)
    {
        var handle = new HWND(hwnd);
        const uint vkV = 0x56;

        // Primary choice: Ctrl+Shift+V (with MOD_NOREPEAT)
        if (PInvoke.RegisterHotKey(handle, id, HOT_KEY_MODIFIERS.MOD_CONTROL | HOT_KEY_MODIFIERS.MOD_SHIFT | HOT_KEY_MODIFIERS.MOD_NOREPEAT, vkV))
            return new GlobalHotkeyRegistration(handle, id, "Ctrl+Shift+V", true);

        // Fallback 1: Ctrl+Alt+V
        if (PInvoke.RegisterHotKey(handle, id, HOT_KEY_MODIFIERS.MOD_CONTROL | HOT_KEY_MODIFIERS.MOD_ALT | HOT_KEY_MODIFIERS.MOD_NOREPEAT, vkV))
            return new GlobalHotkeyRegistration(handle, id, "Ctrl+Alt+V", true);

        return new GlobalHotkeyRegistration(handle, id, "Unavailable", false);
    }

    public static GlobalHotkeyRegistration RegisterMicMuteHotkey(nint hwnd, int id = MicMuteHotkeyId)
    {
        var handle = new HWND(hwnd);
        const uint vkM = 0x4D;

        if (PInvoke.RegisterHotKey(handle, id, HOT_KEY_MODIFIERS.MOD_CONTROL | HOT_KEY_MODIFIERS.MOD_SHIFT | HOT_KEY_MODIFIERS.MOD_NOREPEAT, vkM))
            return new GlobalHotkeyRegistration(handle, id, "Ctrl+Shift+M", true);

        if (PInvoke.RegisterHotKey(handle, id, HOT_KEY_MODIFIERS.MOD_CONTROL | HOT_KEY_MODIFIERS.MOD_ALT | HOT_KEY_MODIFIERS.MOD_NOREPEAT, vkM))
            return new GlobalHotkeyRegistration(handle, id, "Ctrl+Alt+M", true);

        return new GlobalHotkeyRegistration(handle, id, "Unavailable", false);
    }

    public void Dispose()
    {
        if (_registered)
        {
            PInvoke.UnregisterHotKey(_hwnd, _id);
            _registered = false;
        }
    }
}
