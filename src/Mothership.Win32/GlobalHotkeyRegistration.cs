using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;

namespace Mothership.Win32;

public sealed class GlobalHotkeyRegistration : IDisposable
{
    public const int WmHotKey = 0x0312;
    private readonly HWND _hwnd;
    private readonly int _id;
    private bool _registered;

    public string DisplayBinding { get; }
    public bool IsRegistered => _registered;

    private GlobalHotkeyRegistration(HWND hwnd, int id, string displayBinding, bool registered)
    {
        _hwnd = hwnd;
        _id = id;
        DisplayBinding = displayBinding;
        _registered = registered;
    }

    public static GlobalHotkeyRegistration RegisterLauncherHotkey(nint hwnd, int id = 0x4D53)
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

    public void Dispose()
    {
        if (_registered)
        {
            PInvoke.UnregisterHotKey(_hwnd, _id);
            _registered = false;
        }
    }
}
