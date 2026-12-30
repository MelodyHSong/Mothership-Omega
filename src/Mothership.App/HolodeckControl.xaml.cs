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
/// VRChat-inspired Holodeck link video player control (dockable beside Terminal OR popped out as floating PiP).
/// Supports YouTube IFrame API, Twitch, Vimeo, Streamable, SoundCloud, local .mp4/.webm/.mp3 drag-drop,
/// Queue + Favorites + Recent History, independent volume & speed, curved CRT barrel-warp screen effect,
/// and background audio sync with MainWindow's Media Pill.
/// </summary>
public partial class HolodeckControl : UserControl, IDisposable
{
    private static Task<CoreWebView2Environment>? _sharedEnvTask;
    private static readonly object EnvLock = new();
    private static readonly double[] SpeedSteps = [1.0, 1.25, 1.5, 2.0, 0.5, 0.75];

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
    private bool _loopEnabled;
    private bool _isPlaying;
    private bool _isPoppedOut;
    private bool _disposed;
    private int _volume = 85;
    private bool _muted;
    private int _speedIndex;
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

        LoadFavoritesFromDb();
        LoadHistoryFromDb();
        UpdateToggleVisuals();
        RenderQueueAndFavorites();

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
            UpdateHistoryTitle(_currentItem.OriginalUrl, docTitle);
            EmitSnapshot();
        }
    }

    private async void CoreWebView2_NavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        if (!_directWebMode || PlayerWeb.CoreWebView2 is null) return;
        await InjectDirectWebCrtAsync();
        await PushDirectWebAudioAndSpeedAsync();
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
                PushVolumeAndSpeedToWeb();
                SendCommand(new { action = "setLoop", loop = _loopEnabled });
                var pending = _pendingLoadAction;
                _pendingLoadAction = null;
                pending?.Invoke();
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
                    UpdateHistoryTitle(_currentItem.OriginalUrl, title);
                    RenderQueueAndFavorites();
                }

                EmitSnapshot();

                if (ended && !_loopEnabled && _currentQueueIndex + 1 < _queue.Count)
                    PlayQueueIndex(_currentQueueIndex + 1);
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
    public void PlayUrlOrFile(string input, bool enqueueOnly = false)
    {
        var item = HolodeckUrlResolver.Resolve(input);
        if (item is null) return;

        _ = EnrichTitleAsync(item);

        if (enqueueOnly && _currentItem is not null)
        {
            _queue.Add(item);
            RenderQueueAndFavorites();
            EmitSnapshot();
            return;
        }

        _queue.Add(item);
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
                UpdateHistoryTitle(item.OriginalUrl, friendly);
                RenderQueueAndFavorites();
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
        UpdateFavoriteButton();
        RenderQueueAndFavorites();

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
            PushVolumeAndSpeedToWeb();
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
    }

    public void PlayPreviousInQueue()
    {
        if (_currentQueueIndex > 0)
            PlayQueueIndex(_currentQueueIndex - 1);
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

    private void PushVolumeAndSpeedToWeb()
    {
        if (_directWebMode)
        {
            _ = PushDirectWebAudioAndSpeedAsync();
        }
        else
        {
            SendCommand(new { action = "setVolume", volume = _volume, muted = _muted });
            SendCommand(new { action = "setRate", rate = SpeedSteps[_speedIndex] });
        }
    }

    private async Task PushDirectWebAudioAndSpeedAsync()
    {
        if (!_webReady || PlayerWeb.CoreWebView2 is null) return;
        try
        {
            var vol = (_volume / 100.0).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
            var rate = SpeedSteps[_speedIndex].ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
            var muted = _muted ? "true" : "false";
            await PlayerWeb.CoreWebView2.ExecuteScriptAsync(
                $"document.querySelectorAll('video,audio').forEach(m => {{ m.volume = {vol}; m.muted = {muted}; m.playbackRate = {rate}; }});");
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
        var snap = new HolodeckPlaybackSnapshot(
            IsActive: _currentItem is not null,
            IsPlaying: _isPlaying,
            Title: _currentItem?.Title ?? "",
            SourceLabel: _currentItem?.SourceLabel ?? "Holodeck",
            HasPrev: _currentQueueIndex > 0,
            HasNext: _currentQueueIndex >= 0 && _currentQueueIndex + 1 < _queue.Count);
        StateChanged?.Invoke(this, snap);
    }

    // ------------------------------------------------------------------
    // QUEUE, FAVORITES & RECENTLY WATCHED HISTORY (SQLITE)
    // ------------------------------------------------------------------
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
            foreach (var h in saved.Take(15))
            {
                var resolved = HolodeckUrlResolver.Resolve(h.Url);
                if (resolved is not null)
                {
                    if (!string.IsNullOrWhiteSpace(h.Title)) resolved.Title = h.Title;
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
            var list = _history.Take(15).Select(h => new SavedHolodeckEntry(h.Title, h.OriginalUrl)).ToList();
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
        });
        if (_history.Count > 15) _history.RemoveRange(15, _history.Count - 15);
        SaveHistoryToDb();
    }

    private void UpdateHistoryTitle(string url, string title)
    {
        var hit = _history.FirstOrDefault(h => h.OriginalUrl.Equals(url, StringComparison.OrdinalIgnoreCase));
        if (hit is not null && !string.Equals(hit.Title, title, StringComparison.Ordinal))
        {
            hit.Title = title;
            SaveHistoryToDb();
        }
    }

    private sealed record SavedHolodeckEntry(string Title, string Url);

    private void UpdateToggleVisuals()
    {
        BtnCrt.Style = (Style)Resources[_crtEnabled ? "HoloAccentBtn" : "HoloBtn"];
        BtnLoop.Style = (Style)Resources[_loopEnabled ? "HoloAccentBtn" : "HoloBtn"];
        BtnDirectWeb.Style = (Style)Resources[_directWebMode ? "HoloAccentBtn" : "HoloBtn"];
        BtnQueueDrawer.Style = (Style)Resources[QueueDrawer.Visibility == Visibility.Visible ? "HoloAccentBtn" : "HoloBtn"];

        double rate = SpeedSteps[_speedIndex];
        BtnSpeed.Content = $"{rate:0.##}x";
        BtnSpeed.Style = (Style)Resources[Math.Abs(rate - 1.0) > 0.01 ? "HoloAccentBtn" : "HoloBtn"];

        BtnVolume.Content = _muted || _volume == 0 ? "🔇" : $"🔊 {_volume}%";
        BtnVolume.Style = (Style)Resources[_muted ? "HoloAccentBtn" : "HoloBtn"];

        ScreenBezel.BorderBrush = (Brush)Application.Current.Resources[_crtEnabled ? "BrushAccentPrimary" : "BrushBorderSubtle"];
        ScreenBezel.BorderThickness = new Thickness(_crtEnabled ? 1.2 : 1.0);
    }

    private void UpdateFavoriteButton()
    {
        bool isFav = _currentItem is not null &&
            _favorites.Any(f => f.OriginalUrl.Equals(_currentItem.OriginalUrl, StringComparison.OrdinalIgnoreCase));
        BtnFav.Content = isFav ? "★" : "☆";
        BtnFav.Style = (Style)Resources[isFav ? "HoloAccentBtn" : "HoloBtn"];
    }

    private void RenderQueueAndFavorites()
    {
        TxtQueueHeader.Text = $"📡 UP NEXT QUEUE ({_queue.Count})";
        QueueListPanel.Children.Clear();

        if (_queue.Count == 0)
        {
            QueueListPanel.Children.Add(MakeMutedHint("Queue is empty. Paste a link and click + to queue tracks."));
        }
        else
        {
            for (int i = 0; i < _queue.Count; i++)
            {
                int idx = i;
                var item = _queue[i];
                bool isCurrent = idx == _currentQueueIndex;
                QueueListPanel.Children.Add(BuildDrawerRow(
                    title: isCurrent ? $"▶ {item.Title}" : item.Title,
                    subtitle: item.SourceLabel,
                    highlight: isCurrent,
                    onPlay: () => PlayQueueIndex(idx),
                    onRemove: () =>
                    {
                        _queue.RemoveAt(idx);
                        if (_currentQueueIndex == idx) _currentQueueIndex = -1;
                        else if (_currentQueueIndex > idx) _currentQueueIndex--;
                        RenderQueueAndFavorites();
                        EmitSnapshot();
                    },
                    onMoveUp: idx > 0 ? () => MoveQueueItem(idx, -1) : null,
                    onMoveDown: idx + 1 < _queue.Count ? () => MoveQueueItem(idx, +1) : null));
            }
        }

        FavoritesListPanel.Children.Clear();
        if (_favorites.Count == 0)
        {
            FavoritesListPanel.Children.Add(MakeMutedHint("Click ☆ while playing to pin favorite streams or videos."));
        }
        else
        {
            foreach (var fav in _favorites.ToList())
            {
                var f = fav;
                FavoritesListPanel.Children.Add(BuildDrawerRow(
                    title: f.Title,
                    subtitle: f.SourceLabel,
                    highlight: false,
                    onPlay: () => PlayUrlOrFile(f.OriginalUrl, enqueueOnly: false),
                    onRemove: () =>
                    {
                        _favorites.Remove(f);
                        SaveFavoritesToDb();
                        UpdateFavoriteButton();
                        RenderQueueAndFavorites();
                    }));
            }
        }

        HistoryListPanel.Children.Clear();
        if (_history.Count == 0)
        {
            HistoryListPanel.Children.Add(MakeMutedHint("Recent links you play will appear here."));
        }
        else
        {
            foreach (var hist in _history.ToList())
            {
                var h = hist;
                HistoryListPanel.Children.Add(BuildDrawerRow(
                    title: h.Title,
                    subtitle: h.SourceLabel,
                    highlight: false,
                    onPlay: () => PlayUrlOrFile(h.OriginalUrl, enqueueOnly: false),
                    onRemove: () =>
                    {
                        _history.Remove(h);
                        SaveHistoryToDb();
                        RenderQueueAndFavorites();
                    }));
            }
        }
    }

    private void MoveQueueItem(int idx, int delta)
    {
        int target = idx + delta;
        if (target < 0 || target >= _queue.Count) return;
        (_queue[idx], _queue[target]) = (_queue[target], _queue[idx]);
        if (_currentQueueIndex == idx) _currentQueueIndex = target;
        else if (_currentQueueIndex == target) _currentQueueIndex = idx;
        RenderQueueAndFavorites();
        EmitSnapshot();
    }

    private static TextBlock MakeMutedHint(string text) => new()
    {
        Text = text,
        FontSize = 10.5,
        Foreground = (Brush)Application.Current.Resources["BrushTextMuted"],
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(2, 3, 2, 3),
    };

    private Border BuildDrawerRow(
        string title,
        string subtitle,
        bool highlight,
        Action onPlay,
        Action onRemove,
        Action? onMoveUp = null,
        Action? onMoveDown = null)
    {
        var dp = new DockPanel();
        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (onMoveUp is not null)
        {
            var up = new Button { Content = "↑", Style = (Style)Resources["HoloBtn"], Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(3, 1, 3, 1), FontSize = 9.5 };
            up.Click += (_, e) => { e.Handled = true; onMoveUp(); };
            actions.Children.Add(up);
        }
        if (onMoveDown is not null)
        {
            var dn = new Button { Content = "↓", Style = (Style)Resources["HoloBtn"], Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(3, 1, 3, 1), FontSize = 9.5 };
            dn.Click += (_, e) => { e.Handled = true; onMoveDown(); };
            actions.Children.Add(dn);
        }
        var rm = new Button
        {
            Content = "✕",
            Style = (Style)Resources["HoloBtn"],
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(4, 1, 4, 1),
            FontSize = 9.5,
        };
        rm.Click += (_, e) => { e.Handled = true; onRemove(); };
        actions.Children.Add(rm);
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
        });
        sp.Children.Add(new TextBlock
        {
            Text = subtitle,
            FontFamily = (FontFamily)Application.Current.Resources["FontMono"],
            FontSize = 9,
            Foreground = (Brush)Application.Current.Resources["BrushTextMuted"],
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
        try
        {
            if (Clipboard.ContainsFileDropList())
            {
                var files = Clipboard.GetFileDropList();
                if (files.Count > 0 && !string.IsNullOrWhiteSpace(files[0]))
                {
                    PlayUrlOrFile(files[0]!, enqueueOnly: false);
                    return;
                }
            }
            if (Clipboard.ContainsText())
            {
                var text = Clipboard.GetText()?.Trim();
                if (!string.IsNullOrWhiteSpace(text))
                    PlayUrlOrFile(text, enqueueOnly: false);
            }
        }
        catch { }
    }

    private void BtnQueueAdd_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(UrlBox.Text)) return;
        PlayUrlOrFile(UrlBox.Text, enqueueOnly: true);
        UrlBox.Text = "";
    }

    private void BtnFav_Click(object sender, RoutedEventArgs e)
    {
        if (_currentItem is null) return;
        var existing = _favorites.FirstOrDefault(f => f.OriginalUrl.Equals(_currentItem.OriginalUrl, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            _favorites.Remove(existing);
        }
        else
        {
            _favorites.Add(new HolodeckMediaItem
            {
                OriginalUrl = _currentItem.OriginalUrl,
                Title = _currentItem.Title,
                Kind = _currentItem.Kind,
                SourceLabel = _currentItem.SourceLabel,
                IsFavorite = true,
            });
        }
        SaveFavoritesToDb();
        UpdateFavoriteButton();
        RenderQueueAndFavorites();
    }

    private void BtnQueueDrawer_Click(object sender, RoutedEventArgs e)
    {
        QueueDrawer.Visibility = QueueDrawer.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        UpdateToggleVisuals();
    }

    private void BtnClearQueue_Click(object sender, RoutedEventArgs e)
    {
        _queue.Clear();
        _currentQueueIndex = -1;
        RenderQueueAndFavorites();
        EmitSnapshot();
    }

    private void BtnClearHistory_Click(object sender, RoutedEventArgs e)
    {
        _history.Clear();
        SaveHistoryToDb();
        RenderQueueAndFavorites();
    }

    private void BtnOpenLocalMedia_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Open Video or Audio in Holodeck",
            Filter = "Media Files (*.mp4;*.webm;*.mkv;*.mov;*.mp3;*.wav;*.ogg;*.flac;*.m4a)|*.mp4;*.webm;*.mkv;*.mov;*.mp3;*.wav;*.ogg;*.flac;*.m4a|All Files|*.*",
        };
        if (dlg.ShowDialog() == true)
            PlayUrlOrFile(dlg.FileName, enqueueOnly: false);
    }

    private void BtnLoop_Click(object sender, RoutedEventArgs e)
    {
        _loopEnabled = !_loopEnabled;
        UpdateToggleVisuals();
        SendCommand(new { action = "setLoop", loop = _loopEnabled });
    }

    private void BtnSpeed_Click(object sender, RoutedEventArgs e)
    {
        _speedIndex = (_speedIndex + 1) % SpeedSteps.Length;
        UpdateToggleVisuals();
        PushVolumeAndSpeedToWeb();
    }

    private void BtnVolume_Click(object sender, RoutedEventArgs e)
    {
        _muted = !_muted;
        UpdateToggleVisuals();
        PushVolumeAndSpeedToWeb();
    }

    private void BtnVolume_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        e.Handled = true;
        int step = e.Delta > 0 ? 5 : -5;
        _volume = Math.Clamp(_volume + step, 0, 100);
        if (_volume > 0 && _muted) _muted = false;
        _db.SetSetting("holodeck_volume", _volume.ToString());
        UpdateToggleVisuals();
        PushVolumeAndSpeedToWeb();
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
