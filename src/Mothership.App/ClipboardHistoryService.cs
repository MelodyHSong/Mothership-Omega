using System.Windows;
using Mothership.Core;
using Mothership.Win32;

namespace Mothership.App;

/// <summary>
/// Monitors Windows clipboard updates via native Win32 WM_CLIPBOARDUPDATE, persists
/// deduplicated text history & pinned Cosmic Snippets in SQLite, and provides
/// privacy pause & safe self-copy guards.
/// </summary>
public sealed class ClipboardHistoryService : IDisposable
{
    private const int MaxClipboardTextLength = 200_000;
    private readonly MothershipDatabase _db;
    private nint _attachedHwnd;
    private string? _suppressNextText;
    private DateTime _suppressUntilUtc = DateTime.MinValue;
    private bool _isPaused;

    public bool IsPaused => _isPaused;

    public event EventHandler? HistoryChanged;
    public event EventHandler<bool>? PauseStateChanged;

    public ClipboardHistoryService(MothershipDatabase db)
    {
        _db = db;
        _isPaused = _db.GetSetting("clipboard_paused", "false").Equals("true", StringComparison.OrdinalIgnoreCase);
    }

    public void AttachToWindow(nint hwnd)
    {
        if (_attachedHwnd != 0)
            ClipboardListenerWin32.Detach(_attachedHwnd);

        _attachedHwnd = hwnd;
        ClipboardListenerWin32.Attach(hwnd);

        // Seed initial clipboard text if present and recording is active
        if (!_isPaused)
            OnClipboardUpdated();
    }

    public void SetPaused(bool paused)
    {
        if (_isPaused == paused) return;
        _isPaused = paused;
        _db.SetSetting("clipboard_paused", paused ? "true" : "false");
        PauseStateChanged?.Invoke(this, paused);
    }

    public void TogglePaused() => SetPaused(!_isPaused);

    public void OnClipboardUpdated()
    {
        if (_isPaused) return;

        var text = TryReadClipboardText();
        if (string.IsNullOrWhiteSpace(text) || text.Length > MaxClipboardTextLength)
            return;

        if (DateTime.UtcNow <= _suppressUntilUtc &&
            string.Equals(_suppressNextText, text, StringComparison.Ordinal))
        {
            _suppressNextText = null;
            return;
        }

        var sourceApp = ClipboardListenerWin32.GetForegroundProcessName();
        _db.UpsertClipboardEntry(text, sourceApp);
        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }

    public List<ClipboardEntry> Query(string? search = null, bool pinnedOnly = false, int limit = 150)
        => _db.GetClipboardHistory(search, pinnedOnly, limit);

    public long AddSnippet(string label, string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return 0;
        var id = _db.UpsertClipboardEntry(text, sourceApp: "Snippet Vault", pin: true, label: label);
        HistoryChanged?.Invoke(this, EventArgs.Empty);
        return id;
    }

    public bool CopyEntryToClipboard(ClipboardEntry entry)
    {
        if (string.IsNullOrEmpty(entry.Text)) return false;

        _suppressNextText = entry.Text;
        _suppressUntilUtc = DateTime.UtcNow.AddSeconds(2);

        if (TryWriteClipboardText(entry.Text))
        {
            _db.RecordClipboardUse(entry.Id);
            HistoryChanged?.Invoke(this, EventArgs.Empty);
            return true;
        }
        return false;
    }

    public void TogglePin(ClipboardEntry entry)
    {
        _db.SetClipboardPinned(entry.Id, !entry.IsPinned);
        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }

    public void UpdateLabel(long id, string label)
    {
        _db.SetClipboardLabel(id, label);
        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Delete(long id)
    {
        _db.DeleteClipboardEntry(id);
        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }

    public int ClearUnpinned()
    {
        var removed = _db.ClearUnpinnedClipboardHistory();
        HistoryChanged?.Invoke(this, EventArgs.Empty);
        return removed;
    }

    private static string? TryReadClipboardText()
    {
        // Other Windows apps briefly lock the clipboard right when WM_CLIPBOARDUPDATE fires.
        for (int attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                if (!Clipboard.ContainsText())
                    return null;
                return Clipboard.GetText();
            }
            catch
            {
                Thread.Sleep(25);
            }
        }
        return null;
    }

    private static bool TryWriteClipboardText(string text)
    {
        for (int attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                Clipboard.SetText(text);
                return true;
            }
            catch
            {
                Thread.Sleep(25);
            }
        }
        return false;
    }

    public void Dispose()
    {
        if (_attachedHwnd != 0)
        {
            ClipboardListenerWin32.Detach(_attachedHwnd);
            _attachedHwnd = 0;
        }
    }
}
