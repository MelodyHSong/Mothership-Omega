using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;
using Mothership.Core;

namespace Mothership.App;

/// <summary>
/// Holodeck link &amp; local media player (dockable beside Terminal OR popped out as floating PiP).
/// Features two-way volume sync + optional Volume Lock, tabbed Queue / Favorites / History panel
/// (with persistence, search, shuffle, Play Next, Repeat Track / Repeat Queue), curved CRT mode,
/// and background audio sync with MainWindow's Media Pill.
/// </summary>
public partial class HolodeckControl : UserControl, IDisposable
{
    private static Task<CoreWebView2Environment>? _sharedEnvTask;
    private static readonly object EnvLock = new();
    private static readonly double[] SpeedSteps = [1.0, 1.25, 1.5, 2.0, 0.5, 0.75];
    private const int MaxHistoryItems = 50;

    private readonly MothershipDatabase _db;
    private ThemeDefinition _theme;

    private readonly List<HolodeckMediaItem> _queue = [];
    private readonly List<HolodeckMediaItem> _favorites = [];
    private readonly List<HolodeckMediaItem> _history = [];
    private int _currentQueueIndex = -1;
    private HolodeckMediaItem? _currentItem;

    private bool _webInitStarted;
    private bool _webReady;
    private bool _playerPageReady;
    private bool _directWebMode;
    private bool _crtEnabled = true;
    private HolodeckLoopMode _loopMode = HolodeckLoopMode.Off;
    private bool _autoAdvance = true;
    private bool _isPlaying;
    private bool _isPoppedOut;
    private bool _disposed;
    private int _volume = 85;
    private bool _muted;
    private bool _lockVolume;
    private bool _suppressVolumeSlider = true;
    private int _speedIndex;
    private string _activeDrawerTab = "queue"; // queue | favs | history
    private string? _mappedLocalFolder;
    private Action? _pendingLoadAction;

    public event EventHandler<HolodeckPlaybackSnapshot>? StateChanged;
    public event EventHandler? PopoutToggleRequested;
    public event EventHandler? HideRequested;
    public event EventHandler<bool>? CrtModeChanged;

    public bool IsActive => _currentItem is not null;
    public bool IsPlaying => _isPlaying;
    public bool IsCrtEnabled => _crtEnabled;
    public string CurrentTitle => _currentItem?.Title ?? "";

    public HolodeckControl(MothershipDatabase db, ThemeDefinition theme)
    {
        InitializeComponent();
        _db = db;
        _theme = theme;

        _crtEnabled = db.GetSetting("holodeck_crt_enabled", "true").Equals("true", StringComparison.OrdinalIgnoreCase);
        if (int.TryParse(db.GetSetting("holodeck_volume", "85"), out var savedVol))
            _volume = Math.Clamp(savedVol, 0, 100);
        _lockVolume = db.GetSetting("holodeck_lock_volume", "false").Equals("true", StringComparison.OrdinalIgnoreCase);
        _autoAdvance = db.GetSetting("holodeck_auto_advance", "true").Equals("true", StringComparison.OrdinalIgnoreCase);
        if (Enum.TryParse<HolodeckLoopMode>(db.GetSetting("holodeck_loop_mode", "Off"), true, out var savedLoop))
            _loopMode = savedLoop;

        LoadQueueFromDb();
        LoadFavoritesFromDb();
        LoadHistoryFromDb();

        _suppressVolumeSlider = true;
        SliderHolodeckVolume.Value = _volume;
        ChkLockVolume.IsChecked = _lockVolume;
        _suppressVolumeSlider = false;

        UpdateToggleVisuals();
        RenderDrawer();

        Loaded += HolodeckControl_Loaded;
    }

    public void SetPoppedOutVisual(bool poppedOut)
    {
        _isPoppedOut = poppedOut;
        BtnPopout.Content = poppedOut ? "⤓" : "⧉";
        BtnPopout.ToolTip = poppedOut ? "Dock Holodeck back next to Terminal" : "Pop out into floating always-on-top window";
        BtnHide.Visibility = poppedOut ? Visibility.Collapsed : Visibility.Visible;
    }

    public void SetCrtEnabled(bool enabled, bool notify = true)
    {
        _crtEnabled = enabled;
        _db.SetSetting("holodeck_crt_enabled", enabled ? "true" : "false");
        UpdateToggleVisuals();
        PushCrtToWeb();
        if (notify) CrtModeChanged?.Invoke(this, enabled);
    }

    public void ApplyTheme(ThemeDefinition theme)
    {
        _theme = theme;
        UpdateToggleVisuals();
        PushThemeToWeb();
    }

    private static Task<CoreWebView2Environment> GetSharedEnvironmentAsync()
    {
        lock (EnvLock)
        {
            if (_sharedEnvTask is null)
            {
                var userData = Path.Combine(MothershipPaths.AppDataDir, "WebView2Data");
                Directory.CreateDirectory(userData);
                _sharedEnvTask = CoreWebView2Environment.CreateAsync(null, userData);
            }
            return _sharedEnvTask;
        }
    }

    private async void HolodeckControl_Loaded(object sender, RoutedEventArgs e)
    {
        if (_disposed || _webInitStarted) return;
        _webInitStarted = true;

        try
        {
            var env = await GetSharedEnvironmentAsync();
            if (_disposed) return;

            await PlayerWeb.EnsureCoreWebView2Async(env);
            if (_disposed || PlayerWeb.CoreWebView2 is null) return;

            PlayerWeb.DefaultBackgroundColor = System.Drawing.Color.Transparent;
            var s = PlayerWeb.CoreWebView2.Settings;
            s.AreDefaultContextMenusEnabled = true;
            s.AreDevToolsEnabled = false;
            s.IsStatusBarEnabled = false;
            s.IsZoomControlEnabled = false;

            var assetsDir = Path.Combine(AppContext.BaseDirectory, "Assets", "holodeck");
            Directory.CreateDirectory(assetsDir);
            PlayerWeb.CoreWebView2.SetVirtualHostNameToFolderMapping(
                HolodeckUrlResolver.PlayerHost,
                assetsDir,
                CoreWebView2HostResourceAccessKind.Allow);

            PlayerWeb.CoreWebView2.WebMessageReceived += CoreWebView2_WebMessageReceived;
            PlayerWeb.CoreWebView2.NavigationCompleted += CoreWebView2_NavigationCompleted;
            PlayerWeb.CoreWebView2.DocumentTitleChanged += CoreWebView2_DocumentTitleChanged;

            _webReady = true;
            PlayerWeb.CoreWebView2.Navigate($"https://{HolodeckUrlResolver.PlayerHost}/player.html");
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Holodeck WebView2 init error: {ex}");
        }
    }

    private void CoreWebView2_DocumentTitleChanged(object? sender, object e)
    {
        if (!_directWebMode || _currentItem is null || PlayerWeb.CoreWebView2 is null) return;
        var docTitle = PlayerWeb.CoreWebView2.DocumentTitle?.Trim();
        if (!string.IsNullOrWhiteSpace(docTitle))
        {
            _currentItem.Title = docTitle;
            UpdateTitlesEverywhere(_currentItem.OriginalUrl, docTitle);
            EmitSnapshot();
        }
    }

    private async void CoreWebView2_NavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        if (!_directWebMode || PlayerWeb.CoreWebView2 is null) return;
        await InjectDirectWebCrtAsync();
        await PushDirectWebVolumeAsync();
        await PushDirectWebSpeedAsync();
    }

    private void CoreWebView2_WebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (_disposed) return;
        try
        {
            using var doc = JsonDocument.Parse(e.WebMessageAsJson);
            var root = doc.RootElement;
            if (!root.TryGetProperty("type", out var typeProp)) return;
            var type = typeProp.GetString();

            if (type == "ready")
            {
                _playerPageReady = true;
                PushThemeToWeb();
                PushCrtToWeb();
                PushVolumeToWeb();
                PushSpeedToWeb();
                SendCommand(new { action = "setLoop", loop = _loopMode == HolodeckLoopMode.Track });
                var pending = _pendingLoadAction;
                _pendingLoadAction = null;
                pending?.Invoke();
            }
            else if (type == "volumeChanged")
            {
                // Player UI volume changed by the user (e.g. YouTube slider) — adopt cleanly so we never fight or snap back!
                if (_lockVolume) return;
                if (root.TryGetProperty("volume", out var vEl) && vEl.TryGetInt32(out var v))
                    _volume = Math.Clamp(v, 0, 100);
                if (root.TryGetProperty("muted", out var mEl))
                    _muted = mEl.GetBoolean();

                _db.SetSetting("holodeck_volume", _volume.ToString());
                _suppressVolumeSlider = true;
                SliderHolodeckVolume.Value = _volume;
                _suppressVolumeSlider = false;
                UpdateToggleVisuals();
            }
            else if (type == "state")
            {
                bool playing = root.TryGetProperty("playing", out var pEl) && pEl.GetBoolean();
                bool ended = root.TryGetProperty("ended", out var eEl) && eEl.GetBoolean();
                var title = root.TryGetProperty("title", out var tEl) ? (tEl.GetString() ?? "").Trim() : "";

                _isPlaying = playing;
                if (_currentItem is not null && !string.IsNullOrWhiteSpace(title))
                {
                    _currentItem.Title = title;
                    UpdateTitlesEverywhere(_currentItem.OriginalUrl, title);
                }

                EmitSnapshot();

                if (ended && _loopMode != HolodeckLoopMode.Track && _autoAdvance)
                {
                    if (_currentQueueIndex + 1 < _queue.Count)
                        PlayQueueIndex(_currentQueueIndex + 1);
                    else if (_loopMode == HolodeckLoopMode.Queue && _queue.Count > 0)
                        PlayQueueIndex(0);
                }
            }
            else if (type == "requestDirectWeb")
            {
                if (_currentItem is not null)
                    LoadDirectWebPage(_currentItem);
            }
        }
        catch { }
    }

    // ------------------------------------------------------------------
    // PLAYBACK, QUEUE & MEDIA PILL PUBLIC CONTROLS
    // ------------------------------------------------------------------
    public void PlayUrlOrFile(string input, bool enqueueOnly = false, bool insertNext = false)
    {
        var item = HolodeckUrlResolver.Resolve(input);
        if (item is null) return;

        _ = EnrichTitleAsync(item);

        if ((enqueueOnly || insertNext) && _currentItem is not null)
        {
            if (insertNext && _currentQueueIndex >= 0 && _currentQueueIndex < _queue.Count)
                _queue.Insert(_currentQueueIndex + 1, item);
            else
                _queue.Add(item);

            SaveQueueToDb();
            RenderDrawer();
            EmitSnapshot();
            return;
        }

        _queue.Add(item);
        SaveQueueToDb();
        PlayQueueIndex(_queue.Count - 1);
    }

    private async Task EnrichTitleAsync(HolodeckMediaItem item)
    {
        var friendly = await HolodeckUrlResolver.TryFetchFriendlyTitleAsync(item);
        if (!string.IsNullOrWhiteSpace(friendly))
        {
            await Dispatcher.InvokeAsync(() =>
            {
                item.Title = friendly;
                UpdateTitlesEverywhere(item.OriginalUrl, friendly);
                if (ReferenceEquals(_currentItem, item))
                    EmitSnapshot();
            });
        }
    }

    private void PlayQueueIndex(int index)
    {
        if (index < 0 || index >= _queue.Count) return;
        _currentQueueIndex = index;
        var item = _queue[index];
        _currentItem = item;
        UrlBox.Text = item.OriginalUrl;
        RecordHistory(item);
        SaveQueueToDb();
        UpdateFavoriteButton();
        RenderDrawer();

        if (_directWebMode || item.Kind == HolodeckMediaKind.WebPage)
        {
            LoadDirectWebPage(item);
            return;
        }

        LoadIntoEmbedPlayer(item);
    }

    private void LoadIntoEmbedPlayer(HolodeckMediaItem item)
    {
        _directWebMode = false;
        UpdateToggleVisuals();

        void DispatchLoad()
        {
            if (!_webReady || PlayerWeb.CoreWebView2 is null) return;

            if (item.Kind == HolodeckMediaKind.YouTube)
            {
                SendCommand(new
                {
                    action = "loadYouTube",
                    videoId = item.VideoId,
                    playlistId = item.PlaylistId,
                    startSeconds = item.StartSeconds,
                    title = item.Title,
                });
            }
            else if (item.Kind is HolodeckMediaKind.DirectVideo or HolodeckMediaKind.DirectAudio)
            {
                SendCommand(new
                {
                    action = item.Kind == HolodeckMediaKind.DirectAudio ? "loadAudio" : "loadVideo",
                    mediaUrl = item.EmbedUrl,
                    title = item.Title,
                });
            }
            else if (item.Kind is HolodeckMediaKind.LocalVideo or HolodeckMediaKind.LocalAudio)
            {
                var dir = Path.GetDirectoryName(item.OriginalUrl);
                var file = Path.GetFileName(item.OriginalUrl);
                if (!string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir))
                {
                    if (!string.Equals(_mappedLocalFolder, dir, StringComparison.OrdinalIgnoreCase))
                    {
                        PlayerWeb.CoreWebView2.SetVirtualHostNameToFolderMapping(
                            HolodeckUrlResolver.LocalMediaHost,
                            dir,
                            CoreWebView2HostResourceAccessKind.Allow);
                        _mappedLocalFolder = dir;
                    }
                    var mediaUrl = $"https://{HolodeckUrlResolver.LocalMediaHost}/{Uri.EscapeDataString(file)}";
                    SendCommand(new
                    {
                        action = item.Kind == HolodeckMediaKind.LocalAudio ? "loadAudio" : "loadVideo",
                        mediaUrl,
                        title = item.Title,
                    });
                }
            }
            else
            {
                SendCommand(new
                {
                    action = "loadIframe",
                    embedUrl = item.EmbedUrl,
                    title = item.Title,
                    sourceLabel = item.SourceLabel,
                });
            }
            _isPlaying = true;
            PushVolumeToWeb();
            PushSpeedToWeb();
            EmitSnapshot();
        }

        if (!_webReady)
        {
            _pendingLoadAction = DispatchLoad;
            return;
        }

        var curSrc = PlayerWeb.CoreWebView2?.Source ?? "";
        if (!_playerPageReady || !curSrc.StartsWith($"https://{HolodeckUrlResolver.PlayerHost}/", StringComparison.OrdinalIgnoreCase))
        {
            _playerPageReady = false;
            _pendingLoadAction = DispatchLoad;
            PlayerWeb.CoreWebView2?.Navigate($"https://{HolodeckUrlResolver.PlayerHost}/player.html");
            return;
        }

        DispatchLoad();
    }

    private void LoadDirectWebPage(HolodeckMediaItem item)
    {
        _directWebMode = true;
        UpdateToggleVisuals();
        _isPlaying = true;
        EmitSnapshot();

        if (!_webReady || PlayerWeb.CoreWebView2 is null)
        {
            _pendingLoadAction = () => PlayerWeb.CoreWebView2?.Navigate(item.OriginalUrl);
            return;
        }

        _playerPageReady = false;
        PlayerWeb.CoreWebView2.Navigate(item.OriginalUrl);
    }

    public async Task TogglePlayPauseAsync()
    {
        if (_currentItem is null || !_webReady || PlayerWeb.CoreWebView2 is null) return;

        if (_directWebMode)
        {
            try
            {
                var res = await PlayerWeb.CoreWebView2.ExecuteScriptAsync("""
                    (() => {
                      const m = document.querySelector('video, audio');
                      if (!m) return 'none';
                      if (m.paused) { m.play(); return 'playing'; }
                      m.pause(); return 'paused';
                    })()
                    """);
                if (res.Contains("playing", StringComparison.OrdinalIgnoreCase)) _isPlaying = true;
                else if (res.Contains("paused", StringComparison.OrdinalIgnoreCase)) _isPlaying = false;
                EmitSnapshot();
            }
            catch { }
        }
        else
        {
            SendCommand(new { action = "togglePlayPause" });
        }
    }

    public void PlayNextInQueue()
    {
        if (_currentQueueIndex + 1 < _queue.Count)
            PlayQueueIndex(_currentQueueIndex + 1);
        else if (_loopMode == HolodeckLoopMode.Queue && _queue.Count > 0)
            PlayQueueIndex(0);
    }

    public void PlayPreviousInQueue()
    {
        if (_currentQueueIndex > 0)
            PlayQueueIndex(_currentQueueIndex - 1);
        else if (_loopMode == HolodeckLoopMode.Queue && _queue.Count > 0)
            PlayQueueIndex(_queue.Count - 1);
    }

    public void StopAndUnload()
    {
        _currentItem = null;
        _isPlaying = false;
        _directWebMode = false;
        UpdateToggleVisuals();
        UpdateFavoriteButton();

        if (_webReady && PlayerWeb.CoreWebView2 is not null)
        {
            if (_playerPageReady)
                SendCommand(new { action = "stop" });
            else
                PlayerWeb.CoreWebView2.Navigate($"https://{HolodeckUrlResolver.PlayerHost}/player.html");
        }

        EmitSnapshot();
    }

    private void SendCommand(object cmd)
    {
        if (!_webReady || !_playerPageReady || PlayerWeb.CoreWebView2 is null) return;
        try
        {
            var json = JsonSerializer.Serialize(cmd);
            _ = PlayerWeb.CoreWebView2.ExecuteScriptAsync($"window.holodeckCommand && window.holodeckCommand({json});");
        }
        catch { }
    }

    private void PushThemeToWeb()
    {
        SendCommand(new
        {
            action = "setTheme",
            accent = _theme.Accents.Primary,
            accent2 = _theme.Accents.Secondary,
        });
    }

    private void PushCrtToWeb()
    {
        if (_directWebMode)
            _ = InjectDirectWebCrtAsync();
        else
            SendCommand(new { action = "setCrt", enabled = _crtEnabled });
    }

    private void PushVolumeToWeb()
    {
        if (_directWebMode)
            _ = PushDirectWebVolumeAsync();
        else
            SendCommand(new { action = "setVolume", volume = _volume, muted = _muted, lockVolume = _lockVolume });
    }

    private void PushSpeedToWeb()
    {
        if (_directWebMode)
            _ = PushDirectWebSpeedAsync();
        else
            SendCommand(new { action = "setRate", rate = SpeedSteps[_speedIndex] });
    }

    private async Task PushDirectWebVolumeAsync()
    {
        if (!_webReady || PlayerWeb.CoreWebView2 is null) return;
        try
        {
            var vol = (_volume / 100.0).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
            var muted = _muted ? "true" : "false";
            await PlayerWeb.CoreWebView2.ExecuteScriptAsync(
                $"document.querySelectorAll('video,audio').forEach(m => {{ m.volume = {vol}; m.muted = {muted}; }});");
        }
        catch { }
    }

    private async Task PushDirectWebSpeedAsync()
    {
        if (!_webReady || PlayerWeb.CoreWebView2 is null) return;
        try
        {
            var rate = SpeedSteps[_speedIndex].ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
            await PlayerWeb.CoreWebView2.ExecuteScriptAsync(
                $"document.querySelectorAll('video,audio').forEach(m => {{ m.playbackRate = {rate}; }});");
        }
        catch { }
    }

    private async Task InjectDirectWebCrtAsync()
    {
        if (!_webReady || PlayerWeb.CoreWebView2 is null) return;
        try
        {
            if (_crtEnabled)
            {
                var accent = _theme.Accents.Primary;
                var js = $$"""
                    (() => {
                      let el = document.getElementById('__mship_holo_crt');
                      if (!el) {
                        el = document.createElement('div');
                        el.id = '__mship_holo_crt';
                        Object.assign(el.style, {
                          position: 'fixed', inset: '0', pointerEvents: 'none', zIndex: '2147483647',
                          borderRadius: '14px',
                          background: 'repeating-linear-gradient(to bottom, transparent 0px, transparent 2px, rgba(0,0,0,0.20) 3px, rgba(0,0,0,0.20) 4px), radial-gradient(ellipse at center, transparent 55%, rgba(0,0,0,0.40) 100%)',
                          boxShadow: 'inset 0 0 18px rgba(0,0,0,0.65), inset 0 0 2px {{accent}}'
                        });
                        document.documentElement.appendChild(el);
                      }
                      el.style.display = 'block';
                    })()
                    """;
                await PlayerWeb.CoreWebView2.ExecuteScriptAsync(js);
            }
            else
            {
                await PlayerWeb.CoreWebView2.ExecuteScriptAsync(
                    "(() => { const el = document.getElementById('__mship_holo_crt'); if (el) el.style.display = 'none'; })()");
            }
        }
        catch { }
    }

    private void EmitSnapshot()
    {
        bool hasNext = (_currentQueueIndex >= 0 && _currentQueueIndex + 1 < _queue.Count) ||
                       (_loopMode == HolodeckLoopMode.Queue && _queue.Count > 1);
        bool hasPrev = _currentQueueIndex > 0 ||
                       (_loopMode == HolodeckLoopMode.Queue && _queue.Count > 1);
        var snap = new HolodeckPlaybackSnapshot(
            IsActive: _currentItem is not null,
            IsPlaying: _isPlaying,
            Title: _currentItem?.Title ?? "",
            SourceLabel: _currentItem?.SourceLabel ?? "Holodeck",
            HasPrev: hasPrev,
            HasNext: hasNext);
        StateChanged?.Invoke(this, snap);
    }

    // ------------------------------------------------------------------
    // PERSISTENCE: QUEUE, FAVORITES & HISTORY (SQLITE)
    // ------------------------------------------------------------------
    private sealed record SavedHolodeckEntry(string Title, string Url, DateTime? WatchedAtUtc = null);
    private sealed record SavedQueueState(int CurrentIndex, List<SavedHolodeckEntry> Items);

    private void LoadQueueFromDb()
    {
        _queue.Clear();
        _currentQueueIndex = -1;
        try
        {
            var raw = _db.GetSetting("holodeck_queue", "");
            if (string.IsNullOrWhiteSpace(raw)) return;
            var saved = JsonSerializer.Deserialize<SavedQueueState>(raw);
            if (saved?.Items is null) return;
            foreach (var entry in saved.Items)
            {
                var resolved = HolodeckUrlResolver.Resolve(entry.Url);
                if (resolved is not null)
                {
                    if (!string.IsNullOrWhiteSpace(entry.Title)) resolved.Title = entry.Title;
                    _queue.Add(resolved);
                }
            }
            if (saved.CurrentIndex >= 0 && saved.CurrentIndex < _queue.Count)
                _currentQueueIndex = saved.CurrentIndex;
        }
        catch { }
    }

    private void SaveQueueToDb()
    {
        try
        {
            var state = new SavedQueueState(
                _currentQueueIndex,
                _queue.Select(q => new SavedHolodeckEntry(q.Title, q.OriginalUrl)).ToList());
            _db.SetSetting("holodeck_queue", JsonSerializer.Serialize(state));
        }
        catch { }
    }

    private void LoadFavoritesFromDb()
    {
        _favorites.Clear();
        try
        {
            var raw = _db.GetSetting("holodeck_favorites", "");
            if (string.IsNullOrWhiteSpace(raw)) return;
            var saved = JsonSerializer.Deserialize<List<SavedHolodeckEntry>>(raw);
            if (saved is null) return;
            foreach (var f in saved)
            {
                var resolved = HolodeckUrlResolver.Resolve(f.Url);
                if (resolved is not null)
                {
                    if (!string.IsNullOrWhiteSpace(f.Title)) resolved.Title = f.Title;
                    resolved.IsFavorite = true;
                    _favorites.Add(resolved);
                }
            }
        }
        catch { }
    }

    private void SaveFavoritesToDb()
    {
        try
        {
            var list = _favorites.Select(f => new SavedHolodeckEntry(f.Title, f.OriginalUrl)).ToList();
            _db.SetSetting("holodeck_favorites", JsonSerializer.Serialize(list));
        }
        catch { }
    }

    private void LoadHistoryFromDb()
    {
        _history.Clear();
        try
        {
            var raw = _db.GetSetting("holodeck_history", "");
            if (string.IsNullOrWhiteSpace(raw)) return;
            var saved = JsonSerializer.Deserialize<List<SavedHolodeckEntry>>(raw);
            if (saved is null) return;
            foreach (var h in saved.Take(MaxHistoryItems))
            {
                var resolved = HolodeckUrlResolver.Resolve(h.Url);
                if (resolved is not null)
                {
                    if (!string.IsNullOrWhiteSpace(h.Title)) resolved.Title = h.Title;
                    resolved.WatchedAtUtc = h.WatchedAtUtc ?? DateTime.UtcNow;
                    _history.Add(resolved);
                }
            }
        }
        catch { }
    }

    private void SaveHistoryToDb()
    {
        try
        {
            var list = _history.Take(MaxHistoryItems)
                .Select(h => new SavedHolodeckEntry(h.Title, h.OriginalUrl, h.WatchedAtUtc))
                .ToList();
            _db.SetSetting("holodeck_history", JsonSerializer.Serialize(list));
        }
        catch { }
    }

    private void RecordHistory(HolodeckMediaItem item)
    {
        _history.RemoveAll(h => h.OriginalUrl.Equals(item.OriginalUrl, StringComparison.OrdinalIgnoreCase));
        _history.Insert(0, new HolodeckMediaItem
        {
            OriginalUrl = item.OriginalUrl,
            Title = item.Title,
            Kind = item.Kind,
            SourceLabel = item.SourceLabel,
            WatchedAtUtc = DateTime.UtcNow,
        });
        if (_history.Count > MaxHistoryItems)
            _history.RemoveRange(MaxHistoryItems, _history.Count - MaxHistoryItems);
        SaveHistoryToDb();
    }

    private void UpdateTitlesEverywhere(string url, string title)
    {
        bool histDirty = false;
        foreach (var h in _history.Where(x => x.OriginalUrl.Equals(url, StringComparison.OrdinalIgnoreCase)))
        {
            if (!string.Equals(h.Title, title, StringComparison.Ordinal)) { h.Title = title; histDirty = true; }
        }
        if (histDirty) SaveHistoryToDb();

        bool qDirty = false;
        foreach (var q in _queue.Where(x => x.OriginalUrl.Equals(url, StringComparison.OrdinalIgnoreCase)))
        {
            if (!string.Equals(q.Title, title, StringComparison.Ordinal)) { q.Title = title; qDirty = true; }
        }
        if (qDirty) SaveQueueToDb();

        RenderDrawer();
    }

    private bool IsFavorited(string url) =>
        _favorites.Any(f => f.OriginalUrl.Equals(url, StringComparison.OrdinalIgnoreCase));

    private void ToggleFavoriteFor(HolodeckMediaItem item)
    {
        var existing = _favorites.FirstOrDefault(f => f.OriginalUrl.Equals(item.OriginalUrl, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            _favorites.Remove(existing);
        }
        else
        {
            _favorites.Insert(0, new HolodeckMediaItem
            {
                OriginalUrl = item.OriginalUrl,
                Title = item.Title,
                Kind = item.Kind,
                SourceLabel = item.SourceLabel,
                IsFavorite = true,
            });
        }
        SaveFavoritesToDb();
        UpdateFavoriteButton();
        RenderDrawer();
    }

    // ------------------------------------------------------------------
    // VISUALS & TABBED DRAWER RENDERING
    // ------------------------------------------------------------------
    private void UpdateToggleVisuals()
    {
        BtnCrt.Style = (Style)Resources[_crtEnabled ? "HoloAccentBtn" : "HoloBtn"];
        BtnDirectWeb.Style = (Style)Resources[_directWebMode ? "HoloAccentBtn" : "HoloBtn"];

        bool drawerOpen = QueueDrawer.Visibility == Visibility.Visible;
        BtnQueueDrawer.Style = (Style)Resources[drawerOpen ? "HoloAccentBtn" : "HoloBtn"];
        BtnQueueDrawer.Content = _queue.Count > 0 ? $"☰ {_queue.Count}" : "☰";

        BtnLoop.Content = _loopMode switch
        {
            HolodeckLoopMode.Track => "↻1",
            HolodeckLoopMode.Queue => "🔁",
            _ => "↻",
        };
        BtnLoop.Style = (Style)Resources[_loopMode != HolodeckLoopMode.Off ? "HoloAccentBtn" : "HoloBtn"];
        BtnLoop.ToolTip = _loopMode switch
        {
            HolodeckLoopMode.Track => "Loop: Repeat Current Track (click for Repeat Queue)",
            HolodeckLoopMode.Queue => "Loop: Repeat Entire Queue (click for Off)",
            _ => "Loop: Off (click for Repeat Track)",
        };

        BtnAutoAdvance.Style = (Style)Resources[_autoAdvance ? "HoloAccentBtn" : "HoloBtn"];

        double rate = SpeedSteps[_speedIndex];
        BtnSpeed.Content = $"{rate:0.##}x";
        BtnSpeed.Style = (Style)Resources[Math.Abs(rate - 1.0) > 0.01 ? "HoloAccentBtn" : "HoloBtn"];

        var lockMark = _lockVolume ? "🔒" : "";
        BtnVolume.Content = _muted || _volume == 0 ? $"🔇{lockMark}" : $"🔊 {_volume}%{lockMark}";
        BtnVolume.Style = (Style)Resources[(_muted || _lockVolume) ? "HoloAccentBtn" : "HoloBtn"];

        TxtPopupVolLabel.Text = _muted ? "🔇 MUTED" : $"🔊 VOLUME — {_volume}%";
        BtnPopupMute.Content = _muted ? "Unmute" : "Mute";
    }

    private void UpdateFavoriteButton()
    {
        bool isFav = _currentItem is not null && IsFavorited(_currentItem.OriginalUrl);
        BtnFav.Content = isFav ? "★" : "☆";
        BtnFav.Style = (Style)Resources[isFav ? "HoloAccentBtn" : "HoloBtn"];
    }

    private void RenderDrawer()
    {
        BtnTabQueue.Content = $"📋 Queue ({_queue.Count})";
        BtnTabFavs.Content = $"☆ Favs ({_favorites.Count})";
        BtnTabHistory.Content = $"🕒 Hist ({_history.Count})";

        BtnTabQueue.Style = (Style)Resources[_activeDrawerTab == "queue" ? "HoloAccentBtn" : "HoloBtn"];
        BtnTabFavs.Style = (Style)Resources[_activeDrawerTab == "favs" ? "HoloAccentBtn" : "HoloBtn"];
        BtnTabHistory.Style = (Style)Resources[_activeDrawerTab == "history" ? "HoloAccentBtn" : "HoloBtn"];

        QueueControlsBar.Visibility = _activeDrawerTab == "queue" ? Visibility.Visible : Visibility.Collapsed;
        FavsControlsBar.Visibility = _activeDrawerTab == "favs" ? Visibility.Visible : Visibility.Collapsed;
        HistoryControlsBar.Visibility = _activeDrawerTab == "history" ? Visibility.Visible : Visibility.Collapsed;

        UpdateToggleVisuals();
        DrawerListPanel.Children.Clear();

        if (_activeDrawerTab == "queue")
        {
            int remaining = _currentQueueIndex >= 0 ? Math.Max(0, _queue.Count - _currentQueueIndex - 1) : _queue.Count;
            TxtQueueSummary.Text = _queue.Count == 0
                ? "Queue empty"
                : $"{_queue.Count} track(s) • {remaining} up next";

            if (_queue.Count == 0)
            {
                DrawerListPanel.Children.Add(MakeMutedHint("Queue is empty. Paste a link and click + or add from Favorites / History."));
                return;
            }

            for (int i = 0; i < _queue.Count; i++)
            {
                int idx = i;
                var item = _queue[i];
                bool isCurrent = idx == _currentQueueIndex;
                bool isFav = IsFavorited(item.OriginalUrl);
                bool canPlayNext = _currentQueueIndex >= 0 && idx > _currentQueueIndex + 1;

                DrawerListPanel.Children.Add(BuildDrawerRow(
                    title: isCurrent ? $"▶ {item.Title}" : $"{idx + 1}. {item.Title}",
                    subtitle: item.SourceLabel,
                    highlight: isCurrent,
                    dimmed: _currentQueueIndex > idx,
                    onPlay: () => PlayQueueIndex(idx),
                    extraButtons:
                    [
                        .. (canPlayNext ? [MakeMiniBtn("⤒", "Move to Play Next", () => MoveQueueItemTo(idx, _currentQueueIndex + 1))] : Array.Empty<Button>()),
                        .. (idx > 0 ? [MakeMiniBtn("↑", "Move up", () => MoveQueueItem(idx, -1))] : Array.Empty<Button>()),
                        .. (idx + 1 < _queue.Count ? [MakeMiniBtn("↓", "Move down", () => MoveQueueItem(idx, +1))] : Array.Empty<Button>()),
                        MakeMiniBtn(isFav ? "★" : "☆", isFav ? "Remove favorite" : "Pin favorite", () => ToggleFavoriteFor(item)),
                        MakeMiniBtn("✕", "Remove from queue", () => RemoveQueueIndex(idx)),
                    ]));
            }
        }
        else if (_activeDrawerTab == "favs")
        {
            var q = TxtFavSearch.Text.Trim();
            var items = string.IsNullOrEmpty(q)
                ? _favorites
                : _favorites.Where(f =>
                    f.Title.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                    f.SourceLabel.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                    f.OriginalUrl.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();

            if (items.Count == 0)
            {
                DrawerListPanel.Children.Add(MakeMutedHint(
                    _favorites.Count == 0
                        ? "Click ☆ while playing (or in Queue/History) to pin favorites."
                        : "No favorites match your filter."));
                return;
            }

            foreach (var fav in items.ToList())
            {
                var f = fav;
                DrawerListPanel.Children.Add(BuildDrawerRow(
                    title: f.Title,
                    subtitle: f.SourceLabel,
                    highlight: _currentItem?.OriginalUrl.Equals(f.OriginalUrl, StringComparison.OrdinalIgnoreCase) == true,
                    dimmed: false,
                    onPlay: () => PlayUrlOrFile(f.OriginalUrl, enqueueOnly: false),
                    extraButtons:
                    [
                        MakeMiniBtn("+Q", "Add to end of queue", () => PlayUrlOrFile(f.OriginalUrl, enqueueOnly: true)),
                        MakeMiniBtn("⏭", "Insert as Play Next", () => PlayUrlOrFile(f.OriginalUrl, enqueueOnly: true, insertNext: true)),
                        MakeMiniBtn("📋", "Copy link", () => CopyLink(f.OriginalUrl)),
                        MakeMiniBtn("✕", "Remove favorite", () => ToggleFavoriteFor(f)),
                    ]));
            }
        }
        else
        {
            var items = GetFilteredHistory();
            if (items.Count == 0)
            {
                DrawerListPanel.Children.Add(MakeMutedHint(
                    _history.Count == 0
                        ? "Recently played links will appear here (up to 50)."
                        : "No history entries match your search."));
                return;
            }

            foreach (var hist in items)
            {
                var h = hist;
                bool isFav = IsFavorited(h.OriginalUrl);
                var ago = h.FormatWatchedAgo();
                var sub = string.IsNullOrEmpty(ago) ? h.SourceLabel : $"{h.SourceLabel}  •  {ago}";

                DrawerListPanel.Children.Add(BuildDrawerRow(
                    title: h.Title,
                    subtitle: sub,
                    highlight: _currentItem?.OriginalUrl.Equals(h.OriginalUrl, StringComparison.OrdinalIgnoreCase) == true,
                    dimmed: false,
                    onPlay: () => PlayUrlOrFile(h.OriginalUrl, enqueueOnly: false),
                    extraButtons:
                    [
                        MakeMiniBtn("+Q", "Add to end of queue", () => PlayUrlOrFile(h.OriginalUrl, enqueueOnly: true)),
                        MakeMiniBtn("⏭", "Insert as Play Next", () => PlayUrlOrFile(h.OriginalUrl, enqueueOnly: true, insertNext: true)),
                        MakeMiniBtn(isFav ? "★" : "☆", isFav ? "Unpin favorite" : "Pin favorite", () => ToggleFavoriteFor(h)),
                        MakeMiniBtn("📋", "Copy link", () => CopyLink(h.OriginalUrl)),
                        MakeMiniBtn("✕", "Delete from history", () =>
                        {
                            _history.Remove(h);
                            SaveHistoryToDb();
                            RenderDrawer();
                        }),
                    ]));
            }
        }
    }

    private List<HolodeckMediaItem> GetFilteredHistory()
    {
        var q = TxtHistSearch.Text.Trim();
        return string.IsNullOrEmpty(q)
            ? _history.ToList()
            : _history.Where(h =>
                h.Title.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                h.SourceLabel.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                h.OriginalUrl.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    private void RemoveQueueIndex(int idx)
    {
        if (idx < 0 || idx >= _queue.Count) return;
        _queue.RemoveAt(idx);
        if (_currentQueueIndex == idx) _currentQueueIndex = -1;
        else if (_currentQueueIndex > idx) _currentQueueIndex--;
        SaveQueueToDb();
        RenderDrawer();
        EmitSnapshot();
    }

    private void MoveQueueItem(int idx, int delta) => MoveQueueItemTo(idx, idx + delta);

    private void MoveQueueItemTo(int from, int to)
    {
        if (from < 0 || from >= _queue.Count || to < 0 || to >= _queue.Count || from == to) return;
        var currentRef = (_currentQueueIndex >= 0 && _currentQueueIndex < _queue.Count) ? _queue[_currentQueueIndex] : null;
        var item = _queue[from];
        _queue.RemoveAt(from);
        _queue.Insert(to, item);
        _currentQueueIndex = currentRef is not null ? _queue.IndexOf(currentRef) : -1;
        SaveQueueToDb();
        RenderDrawer();
        EmitSnapshot();
    }

    private static void CopyLink(string url)
    {
        try { Clipboard.SetText(url); } catch { }
    }

    private Button MakeMiniBtn(string label, string tooltip, Action onClick)
    {
        var b = new Button
        {
            Content = label,
            Style = (Style)Resources["HoloMiniBtn"],
            ToolTip = tooltip,
        };
        b.Click += (_, e) => { e.Handled = true; onClick(); };
        return b;
    }

    private static TextBlock MakeMutedHint(string text) => new()
    {
        Text = text,
        FontSize = 10.5,
        Foreground = (Brush)Application.Current.Resources["BrushTextMuted"],
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(3, 8, 3, 4),
    };

    private Border BuildDrawerRow(
        string title,
        string subtitle,
        bool highlight,
        bool dimmed,
        Action onPlay,
        Button[] extraButtons)
    {
        var dp = new DockPanel();
        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var b in extraButtons) actions.Children.Add(b);
        DockPanel.SetDock(actions, Dock.Right);
        dp.Children.Add(actions);

        var sp = new StackPanel { Cursor = Cursors.Hand };
        sp.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 11,
            FontWeight = highlight ? FontWeights.SemiBold : FontWeights.Normal,
            Foreground = (Brush)Application.Current.Resources[highlight ? "BrushAccentPrimary" : "BrushTextPrimary"],
            TextTrimming = TextTrimming.CharacterEllipsis,
            ToolTip = title,
        });
        sp.Children.Add(new TextBlock
        {
            Text = subtitle,
            FontFamily = (FontFamily)Application.Current.Resources["FontMono"],
            FontSize = 9,
            Foreground = (Brush)Application.Current.Resources["BrushTextMuted"],
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        sp.MouseLeftButtonUp += (_, _) => onPlay();
        dp.Children.Add(sp);

        return new Border
        {
            Background = (Brush)Application.Current.Resources[highlight ? "BrushHover" : "BrushPanelElevated"],
            BorderBrush = (Brush)Application.Current.Resources[highlight ? "BrushAccentPrimary" : "BrushBorderSubtle"],
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(7, 4, 4, 4),
            Margin = new Thickness(0, 0, 0, 4),
            Opacity = dimmed ? 0.62 : 1.0,
            Child = dp,
        };
    }

    // ------------------------------------------------------------------
    // UI EVENT HANDLERS & DRAG-DROP
    // ------------------------------------------------------------------
    private void UrlBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        TxtUrlPlaceholder.Visibility = string.IsNullOrEmpty(UrlBox.Text) ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UrlBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            PlayUrlOrFile(UrlBox.Text, enqueueOnly: false);
            e.Handled = true;
        }
    }

    private void BtnPastePlay_Click(object sender, RoutedEventArgs e)
    {
        var link = TryReadClipboardLink();
        if (!string.IsNullOrWhiteSpace(link))
            PlayUrlOrFile(link, enqueueOnly: false);
    }

    private void BtnQueueAdd_Click(object sender, RoutedEventArgs e)
    {
        var candidate = UrlBox.Text.Trim();
        // Smart +: if URL box is empty or already matches the currently playing link, pull from clipboard!
        if (string.IsNullOrWhiteSpace(candidate) ||
            (_currentItem is not null && candidate.Equals(_currentItem.OriginalUrl, StringComparison.OrdinalIgnoreCase)))
        {
            var clip = TryReadClipboardLink();
            if (!string.IsNullOrWhiteSpace(clip))
            {
                PlayUrlOrFile(clip, enqueueOnly: true);
                return;
            }
        }
        if (string.IsNullOrWhiteSpace(candidate)) return;
        PlayUrlOrFile(candidate, enqueueOnly: true);
        if (_currentItem is not null)
            UrlBox.Text = _currentItem.OriginalUrl;
    }

    private static string? TryReadClipboardLink()
    {
        try
        {
            if (Clipboard.ContainsFileDropList())
            {
                var files = Clipboard.GetFileDropList();
                if (files.Count > 0 && !string.IsNullOrWhiteSpace(files[0]))
                    return files[0];
            }
            if (Clipboard.ContainsText())
                return Clipboard.GetText()?.Trim();
        }
        catch { }
        return null;
    }

    private void BtnFav_Click(object sender, RoutedEventArgs e)
    {
        if (_currentItem is null) return;
        ToggleFavoriteFor(_currentItem);
    }

    private void BtnQueueDrawer_Click(object sender, RoutedEventArgs e)
    {
        bool open = QueueDrawer.Visibility != Visibility.Visible;
        QueueDrawer.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        DrawerSplitter.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        DrawerSpacerCol.Width = new GridLength(open ? 6 : 0);
        double targetW = ActualWidth > 0 ? Math.Clamp(ActualWidth * 0.46, 215, 296) : 268;
        DrawerCol.Width = new GridLength(open ? targetW : 0);
        RenderDrawer();
    }

    private void BtnTabQueue_Click(object sender, RoutedEventArgs e) { _activeDrawerTab = "queue"; RenderDrawer(); }
    private void BtnTabFavs_Click(object sender, RoutedEventArgs e) { _activeDrawerTab = "favs"; RenderDrawer(); }
    private void BtnTabHistory_Click(object sender, RoutedEventArgs e) { _activeDrawerTab = "history"; RenderDrawer(); }

    private void DrawerFilter_TextChanged(object sender, TextChangedEventArgs e)
    {
        TxtFavSearchPh.Visibility = string.IsNullOrEmpty(TxtFavSearch.Text) ? Visibility.Visible : Visibility.Collapsed;
        TxtHistSearchPh.Visibility = string.IsNullOrEmpty(TxtHistSearch.Text) ? Visibility.Visible : Visibility.Collapsed;
        RenderDrawer();
    }

    private void BtnQueuePrev_Click(object sender, RoutedEventArgs e) => PlayPreviousInQueue();
    private void BtnQueueNext_Click(object sender, RoutedEventArgs e) => PlayNextInQueue();

    private void BtnQueueShuffle_Click(object sender, RoutedEventArgs e)
    {
        int start = _currentQueueIndex >= 0 ? _currentQueueIndex + 1 : 0;
        if (_queue.Count - start < 2) return;
        var rng = Random.Shared;
        for (int i = _queue.Count - 1; i > start; i--)
        {
            int j = rng.Next(start, i + 1);
            (_queue[i], _queue[j]) = (_queue[j], _queue[i]);
        }
        SaveQueueToDb();
        RenderDrawer();
        EmitSnapshot();
    }

    private void BtnAutoAdvance_Click(object sender, RoutedEventArgs e)
    {
        _autoAdvance = !_autoAdvance;
        _db.SetSetting("holodeck_auto_advance", _autoAdvance ? "true" : "false");
        UpdateToggleVisuals();
    }

    private void BtnClearPlayedQueue_Click(object sender, RoutedEventArgs e)
    {
        if (_currentQueueIndex <= 0) return;
        _queue.RemoveRange(0, _currentQueueIndex);
        _currentQueueIndex = 0;
        SaveQueueToDb();
        RenderDrawer();
        EmitSnapshot();
    }

    private void BtnClearQueue_Click(object sender, RoutedEventArgs e)
    {
        _queue.Clear();
        _currentQueueIndex = -1;
        SaveQueueToDb();
        RenderDrawer();
        EmitSnapshot();
    }

    private void BtnQueueAllFavs_Click(object sender, RoutedEventArgs e)
    {
        if (_favorites.Count == 0) return;
        bool hadCurrent = _currentItem is not null;
        int firstAdded = _queue.Count;
        foreach (var fav in _favorites)
        {
            var resolved = HolodeckUrlResolver.Resolve(fav.OriginalUrl);
            if (resolved is not null)
            {
                resolved.Title = fav.Title;
                _queue.Add(resolved);
            }
        }
        SaveQueueToDb();
        if (!hadCurrent && firstAdded < _queue.Count)
            PlayQueueIndex(firstAdded);
        else
            RenderDrawer();
        EmitSnapshot();
    }

    private void BtnQueueFilteredHistory_Click(object sender, RoutedEventArgs e)
    {
        var items = GetFilteredHistory();
        if (items.Count == 0) return;
        bool hadCurrent = _currentItem is not null;
        int firstAdded = _queue.Count;
        foreach (var h in items)
        {
            var resolved = HolodeckUrlResolver.Resolve(h.OriginalUrl);
            if (resolved is not null)
            {
                resolved.Title = h.Title;
                _queue.Add(resolved);
            }
        }
        SaveQueueToDb();
        if (!hadCurrent && firstAdded < _queue.Count)
            PlayQueueIndex(firstAdded);
        else
            RenderDrawer();
        EmitSnapshot();
    }

    private void BtnClearHistory_Click(object sender, RoutedEventArgs e)
    {
        _history.Clear();
        SaveHistoryToDb();
        RenderDrawer();
    }

    private void BtnOpenLocalMedia_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Open Video or Audio in Holodeck",
            Filter = "Media Files (*.mp4;*.webm;*.mkv;*.mov;*.mp3;*.wav;*.ogg;*.flac;*.m4a)|*.mp4;*.webm;*.mkv;*.mov;*.mp3;*.wav;*.ogg;*.flac;*.m4a|All Files|*.*",
            Multiselect = true,
        };
        if (dlg.ShowDialog() == true && dlg.FileNames.Length > 0)
        {
            PlayUrlOrFile(dlg.FileNames[0], enqueueOnly: false);
            for (int i = 1; i < dlg.FileNames.Length; i++)
                PlayUrlOrFile(dlg.FileNames[i], enqueueOnly: true);
        }
    }

    private void BtnLoop_Click(object sender, RoutedEventArgs e)
    {
        _loopMode = _loopMode switch
        {
            HolodeckLoopMode.Off => HolodeckLoopMode.Track,
            HolodeckLoopMode.Track => HolodeckLoopMode.Queue,
            _ => HolodeckLoopMode.Off,
        };
        _db.SetSetting("holodeck_loop_mode", _loopMode.ToString());
        UpdateToggleVisuals();
        SendCommand(new { action = "setLoop", loop = _loopMode == HolodeckLoopMode.Track });
        EmitSnapshot();
    }

    private void BtnSpeed_Click(object sender, RoutedEventArgs e)
    {
        _speedIndex = (_speedIndex + 1) % SpeedSteps.Length;
        UpdateToggleVisuals();
        PushSpeedToWeb();
    }

    private void BtnVolume_Click(object sender, RoutedEventArgs e)
    {
        VolumePopup.IsOpen = !VolumePopup.IsOpen;
    }

    private void BtnVolume_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        ToggleMute();
    }

    private void BtnPopupMute_Click(object sender, RoutedEventArgs e) => ToggleMute();

    private void ToggleMute()
    {
        _muted = !_muted;
        UpdateToggleVisuals();
        PushVolumeToWeb();
    }

    private void SliderHolodeckVolume_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppressVolumeSlider || !IsInitialized || _db is null) return;
        ApplyUserVolume((int)Math.Round(e.NewValue));
    }

    private void BtnVolPreset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string s } && int.TryParse(s, out var val))
        {
            _suppressVolumeSlider = true;
            SliderHolodeckVolume.Value = val;
            _suppressVolumeSlider = false;
            ApplyUserVolume(val);
        }
    }

    private void ChkLockVolume_Changed(object sender, RoutedEventArgs e)
    {
        if (_suppressVolumeSlider || !IsInitialized || _db is null) return;
        _lockVolume = ChkLockVolume.IsChecked == true;
        _db.SetSetting("holodeck_lock_volume", _lockVolume ? "true" : "false");
        UpdateToggleVisuals();
        SendCommand(new { action = "setLockVolume", lockVolume = _lockVolume });
    }

    private void ApplyUserVolume(int vol)
    {
        _volume = Math.Clamp(vol, 0, 100);
        if (_volume > 0 && _muted) _muted = false;
        _db.SetSetting("holodeck_volume", _volume.ToString());
        UpdateToggleVisuals();
        PushVolumeToWeb();
    }

    private void BtnVolume_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        e.Handled = true;
        int step = e.Delta > 0 ? 5 : -5;
        int next = Math.Clamp(_volume + step, 0, 100);
        _suppressVolumeSlider = true;
        SliderHolodeckVolume.Value = next;
        _suppressVolumeSlider = false;
        ApplyUserVolume(next);
    }

    private void BtnCrt_Click(object sender, RoutedEventArgs e) => SetCrtEnabled(!_crtEnabled);

    private void BtnDirectWeb_Click(object sender, RoutedEventArgs e)
    {
        if (_currentItem is null)
        {
            _directWebMode = !_directWebMode;
            UpdateToggleVisuals();
            return;
        }

        if (_directWebMode)
            LoadIntoEmbedPlayer(_currentItem);
        else
            LoadDirectWebPage(_currentItem);
    }

    private void BtnPopout_Click(object sender, RoutedEventArgs e) => PopoutToggleRequested?.Invoke(this, EventArgs.Empty);
    private void BtnStop_Click(object sender, RoutedEventArgs e) => StopAndUnload();
    private void BtnHide_Click(object sender, RoutedEventArgs e) => HideRequested?.Invoke(this, EventArgs.Empty);

    private void UserControl_DragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop) || e.Data.GetDataPresent(DataFormats.UnicodeText))
            e.Effects = DragDropEffects.Copy;
        else
            e.Effects = DragDropEffects.None;
        e.Handled = true;
    }

    private void UserControl_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop) && e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
        {
            PlayUrlOrFile(files[0], enqueueOnly: false);
            for (int i = 1; i < files.Length; i++)
                PlayUrlOrFile(files[i], enqueueOnly: true);
            e.Handled = true;
            return;
        }

        if (e.Data.GetDataPresent(DataFormats.UnicodeText) && e.Data.GetData(DataFormats.UnicodeText) is string text)
        {
            PlayUrlOrFile(text, enqueueOnly: false);
            e.Handled = true;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { PlayerWeb.Dispose(); } catch { }
    }
}
