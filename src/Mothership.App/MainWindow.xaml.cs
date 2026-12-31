using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using EasyWindowsTerminalControl;
using Microsoft.Win32;
using Mothership.Audio;
using Mothership.Capture;
using Mothership.Core;
using Mothership.Explorer;
using Mothership.Jiggler;
using Mothership.Maintenance;
using Mothership.Notes;
using Mothership.PowerShell;
using Mothership.Snooper;
using Mothership.Telemetry;
using Mothership.Translator;
using Mothership.Viewer;
using Mothership.Visor;
using Mothership.Widgets;
using Mothership.Win32;

namespace Mothership.App;

public partial class MainWindow : Window
{
    private readonly ThemeService _themes;
    private readonly MothershipDatabase _db;
    private readonly PowerShellRouter _psRouter;
    private readonly SystemTelemetryService _telemetry;
    private readonly WidgetHostService _widgets;
    private readonly ClipboardHistoryService _clipboard;
    private readonly AudioControlService _audio;
    private readonly StellarJigglerService _jiggler;
    private readonly WindowSnapHookService _snapHook = new();
    private readonly MediaNowPlayingService _media = new();
    private readonly Action _summonLauncher;
    private readonly Action _summonClipboard;
    private readonly Action<Point?> _summonStartMenu;
    private readonly Func<bool> _toggleFloatingStartPill;
    private readonly Func<bool> _isFloatingStartPillVisible;
    private readonly System.Windows.Threading.DispatcherTimer _audioPillTimer;
    private readonly System.Windows.Threading.DispatcherTimer _sessionSaveTimer;
    private readonly System.Windows.Threading.DispatcherTimer _clockTimer;
    private readonly System.Windows.Threading.DispatcherTimer _transientStatusTimer;
    private int _audioPillInFlight;
    private string _lastAudioPillSig = "";
    private string _lastClockText = "";

    private AppearanceSettings _appearance;
    private SidebarConfig _sidebar;
    private NotesVaultService _notesVault;
    private StellarNotesView? _notesView;
    private StellarSnooperView? _snooperView;
    private VisorTelemetryService? _visorService;
    private StellarVisorView? _visorView;
    private AudioDeckView? _audioView;
    private StellarJigglerView? _jigglerView;
    private ForceDeleteView? _purgeView;
    private UniTranslatorView? _translatorView;
    private StellarViewerView? _viewerView;
    private SnapshotBayView? _captureView;
    private AlchemyBayView? _alchemyView;
    private PrismBayView? _prismView;
    private GlyphsBayView? _glyphsView;
    private RoutinesView? _routinesView;
    private QuickLookWindow? _quickLookWindow;
    private HolodeckControl? _holodeck;
    private HolodeckPopoutWindow? _holodeckPopout;
    private bool _holodeckDockedOpen;
    private bool _holodeckPoppedOut;
    private double _holodeckSavedWidth = 420;
    private MediaTrackSnapshot? _lastSystemMedia;
    private HolodeckPlaybackSnapshot? _lastHolodeckMedia;
    private bool _preferHolodeckMediaPill;
    private ImpactMapView? _impactMapView;
    private SettingsView? _settingsView;
    private TerminalCrtOverlay? _crtOverlay;
    private SnapZonesOverlayWindow? _snapOverlay;
    private ThemeDefinition? _cachedWallpaperTheme;
    private int _wallpaperSampleInFlight;

    private List<MonitorDescriptor> _monitors = [];
    private int _selectedMonitorIndex;
    private GlobalHotkeyRegistration? _hotkey;
    private GlobalHotkeyRegistration? _clipboardHotkey;
    private GlobalHotkeyRegistration? _micMuteHotkey;
    private bool _suppressQuickAudioSlider;
    private bool _isInitializing = true;
    private UpdateCheckResult? _pendingUpdate;
    private CancellationTokenSource? _updateDownloadCts;
    private bool _isDownloadingUpdate;
    private string? _pendingStartupLayout;
    private bool _allowClose;
    private string _layoutMode = "split";

    public MainWindow(
        ThemeService themes,
        MothershipDatabase db,
        PowerShellRouter psRouter,
        SystemTelemetryService telemetry,
        WidgetHostService widgets,
        ClipboardHistoryService clipboard,
        AudioControlService audio,
        StellarJigglerService jiggler,
        AppearanceSettings appearance,
        Action summonLauncher,
        Action summonClipboard,
        Action<Point?> summonStartMenu,
        Func<bool> toggleFloatingStartPill,
        Func<bool> isFloatingStartPillVisible)
    {
        InitializeComponent();
        _themes = themes;
        _db = db;
        _psRouter = psRouter;
        _telemetry = telemetry;
        _widgets = widgets;
        _clipboard = clipboard;
        _audio = audio;
        _jiggler = jiggler;
        _appearance = appearance;
        _sidebar = DeckCustomizationStore.LoadSidebar(_db);
        _notesVault = new NotesVaultService(_db);
        _summonLauncher = summonLauncher;
        _summonClipboard = summonClipboard;
        _summonStartMenu = summonStartMenu;
        _toggleFloatingStartPill = toggleFloatingStartPill;
        _isFloatingStartPillVisible = isFloatingStartPillVisible;

        _audio.AudioStateChanged += (_, _) => _ = RefreshAudioPillAsync();
        _audioPillTimer = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromSeconds(2.2),
        };
        _audioPillTimer.Tick += (_, _) =>
        {
            if (IsVisible) _ = RefreshAudioPillAsync();
        };

        _sessionSaveTimer = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromSeconds(1.2),
        };
        _sessionSaveTimer.Tick += (_, _) =>
        {
            _sessionSaveTimer.Stop();
            SaveWorkspaceSessionNow(asyncWrite: true);
        };

        _clockTimer = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromSeconds(1),
        };
        _clockTimer.Tick += (_, _) => UpdateStatusClock();

        _transientStatusTimer = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromSeconds(3.5),
        };
        _transientStatusTimer.Tick += (_, _) =>
        {
            _transientStatusTimer.Stop();
            UpdateStatusBar();
        };

        // Yield starfield repaints while user is actively scrolling, typing, or dragging sliders
        PreviewMouseWheel += (_, _) => StarfieldLayer.NotifyUserInteraction();
        PreviewKeyDown += (_, _) => StarfieldLayer.NotifyUserInteraction();
        PreviewMouseDown += (_, _) => StarfieldLayer.NotifyUserInteraction();

        _themes.ThemeChanged += OnThemeChanged;
        _widgets.HudConfigChanged += (_, _) => Dispatcher.Invoke(RefreshWidgetControls);
        _widgets.FocusConfigChanged += (_, _) => Dispatcher.Invoke(RefreshWidgetControls);
        _widgets.FocusTimerTicked += (_, _) => Dispatcher.Invoke(RefreshWidgetControls);
        _media.TrackChanged += (_, snap) => Dispatcher.BeginInvoke(() => RenderMediaPill(snap));
        _jiggler.StatusChanged += OnJigglerStatusChanged;
        _snapHook.DragUpdated += (_, upd) => Dispatcher.BeginInvoke(() =>
        {
            EnsureSnapOverlay().ShowZones(upd.Monitor, upd.Zones, upd.HoveredZoneIndex);
        });
        _snapHook.DragEnded += (_, _) => Dispatcher.BeginInvoke(() => _snapOverlay?.HideOverlay());

        LocationChanged += (_, _) => SyncCrtOverlay();
        SizeChanged += (_, _) => SyncCrtOverlay();
        StateChanged += (_, _) => SyncCrtOverlay();
        IsVisibleChanged += (_, _) => SyncCrtOverlay();

        DeckExplorer.AttachDatabase(_db);
        DeckExplorer.SyncActiveTerminalRequested += (_, dir) => SyncActiveTerminalToDirectory(dir);
        DeckExplorer.OpenTerminalActionRequested += (_, req) =>
        {
            if (_layoutMode is "explorer" or "settings")
                ApplyLayoutMode("split");
            OpenTerminalTab(req.Runtime, req.WorkingDirectory, req.TabTitle, req.CommandToRun);
        };
        DeckExplorer.OpenInEditorRequested += (_, file) => OpenFileInEditor(file);
        DeckExplorer.OpenFolderInForgeRequested += (_, dir) => OpenFolderInForge(dir);
        DeckExplorer.OpenInNotesRequested += (_, file) => OpenStellarNotes(file);
        DeckExplorer.SnoopFolderRequested += (_, dir) => OpenStellarSnooper(dir, mapTree: false);
        DeckExplorer.MapTreeRequested += (_, dir) => OpenStellarSnooper(dir, mapTree: true);
        DeckExplorer.ForceDeleteRequested += (_, path) => OpenForceDeleter(path);
        DeckExplorer.TranslateFolderRequested += (_, dir) => OpenUniTranslator(dir);
        DeckExplorer.PreviewInViewerRequested += (_, file) => OpenStellarViewer(file);
        DeckExplorer.QuickPeekRequested += (_, file) => QuickPeekFile(file);
        DeckExplorer.SelectedFileChanged += (_, file) => _quickLookWindow?.UpdateIfOpen(file);
        DeckExplorer.BrowseFolderInInspectorRequested += (_, dir) => BrowseFolderInInspector(dir);
        DeckExplorer.PlayInHolodeckRequested += (_, req) => OpenHolodeck(req.Path, req.EnqueueOnly);
        DeckExplorer.SendToAlchemyRequested += (_, paths) => OpenAlchemyBay(paths);
        DeckExplorer.CurrentDirectoryChanged += (_, _) =>
        {
            UpdateStatusBar();
            SaveWorkspaceSession();
        };

        DeckEditor.GetActiveThemePath = () => Path.Combine(MothershipPaths.ThemesDir, $"{_themes.ActiveTheme.Id}.json");
        DeckEditor.GetWidgetConfigPath = () => _widgets.HudConfigPath;
        DeckEditor.RunScriptRequested += (_, req) => OpenTerminalTab(req.Runtime, req.Directory, req.TabTitle, req.Command);
        DeckEditor.FileSaved += (_, savedPath) => UpdateStatusBar($"Saved {Path.GetFileName(savedPath)} (live hot-reload active)");
        DeckEditor.SessionChanged += (_, _) => SaveWorkspaceSession();

        OnboardingLayer.AppearancePreviewRequested += (_, app) => ApplyAppearanceLive(app, resampleWallpaper: app.WallpaperAdaptiveTint);
        OnboardingLayer.OnboardingFinished += (_, _) =>
        {
            _settingsView?.LoadAllFields();
            UpdateStatusBar("🚀 Welcome aboard Møthership Ω!");
        };
    }

    public void ShowOnboardingWizard()
    {
        ShowAndFocus();
        OnboardingLayer.Begin(_db, _themes, _appearance);
    }

    private void ReloadAllAfterProfileImport()
    {
        var savedTheme = _db.GetSetting("theme", _themes.ActiveTheme.Id);
        _themes.ReloadAll(savedTheme, notify: false);
        _appearance = DeckCustomizationStore.LoadAppearance(_db);
        _sidebar = DeckCustomizationStore.LoadSidebar(_db);
        ApplySidebarConfig();
        LoadDockedProjects();
        ApplyAppearanceLive(_appearance, resampleWallpaper: _appearance.WallpaperAdaptiveTint);
        _routinesView?.RefreshAll();
        UpdateStatusBar("📥 Ship Profile imported & hot-reloaded!");
    }

    public void ForceClose()
    {
        _allowClose = true;
        Close();
    }

    public void ShowAndFocus()
    {
        Show();
        if (WindowState == WindowState.Minimized)
            WindowState = WindowState.Normal;
        var hwnd = new WindowInteropHelper(this).EnsureHandle();
        MonitorService.BringToFront(hwnd);
        Activate();
        Dispatcher.BeginInvoke(SyncCrtOverlay);
    }

    public void OpenFileInEditor(string filePath)
    {
        ShowAndFocus();
        DeckEditor.OpenFile(filePath);
        ApplyLayoutMode("editor");
    }

    public void OpenFolderInForge(string folderPath)
    {
        ShowAndFocus();
        DeckEditor.OpenWorkspaceFolder(folderPath);
        ApplyLayoutMode("editor");
    }

    public void OpenStellarNotes(string? filePath = null)
    {
        ShowAndFocus();
        var view = EnsureNotesView();
        ApplyLayoutMode("notes");
        if (!string.IsNullOrWhiteSpace(filePath) && File.Exists(filePath))
            view.OpenExternalNote(filePath);
    }

    public void OpenStellarSnooper(string? folderPath = null, bool mapTree = false)
    {
        ShowAndFocus();
        var view = EnsureSnooperView();
        ApplyLayoutMode("snooper");
        if (!string.IsNullOrWhiteSpace(folderPath) && Directory.Exists(folderPath))
        {
            if (mapTree) view.OpenAndMapFolder(folderPath);
            else view.OpenAndSnoopFolder(folderPath);
        }
    }

    public void OpenStellarVisor(bool openNetworkCleanup = false, bool openPortRadar = false)
    {
        ShowAndFocus();
        var view = EnsureVisorView();
        ApplyLayoutMode("visor");
        if (openNetworkCleanup)
            view.OpenNetworkCleanupPanel();
        else if (openPortRadar)
            view.OpenPortRadarPanel();
    }

    public void OpenAudioDeck()
    {
        ShowAndFocus();
        EnsureAudioView();
        ApplyLayoutMode("audio");
    }

    public void OpenStellarJiggler()
    {
        ShowAndFocus();
        EnsureJigglerView();
        ApplyLayoutMode("jiggler");
    }

    public void OpenForceDeleter(string? targetPath = null)
    {
        ShowAndFocus();
        var view = EnsurePurgeView();
        ApplyLayoutMode("purge");
        if (!string.IsNullOrWhiteSpace(targetPath))
            view.LoadTargetAndScan(targetPath);
    }

    public void OpenUniTranslator(string? folderPath = null)
    {
        ShowAndFocus();
        var view = EnsureTranslatorView();
        ApplyLayoutMode("translator");
        if (!string.IsNullOrWhiteSpace(folderPath))
            view.LoadFolder(folderPath, autoPreview: false);
    }

    public void OpenStellarViewer(string? filePath = null)
    {
        ShowAndFocus();
        var view = EnsureViewerView();
        ApplyLayoutMode("viewer");
        if (!string.IsNullOrWhiteSpace(filePath) && File.Exists(filePath))
            view.OpenFile(filePath);
    }

    public void OpenSnapshotBay(string mode = "snap", bool triggerSnip = false, bool triggerEyedropper = false)
    {
        ShowAndFocus();
        var view = EnsureCaptureView();
        ApplyLayoutMode("capture");
        view.SelectMode(mode);
        if (triggerSnip) view.TriggerRegionSnip();
        else if (triggerEyedropper) view.TriggerDesktopEyedropper();
    }

    public void OpenAlchemyBay(IEnumerable<string>? paths = null)
    {
        ShowAndFocus();
        var view = EnsureAlchemyView();
        ApplyLayoutMode("alchemy");
        if (paths is not null)
            view.EnqueuePaths(paths);
    }

    public void OpenPrismBay()
    {
        ShowAndFocus();
        EnsurePrismView();
        ApplyLayoutMode("prism");
    }

    public void OpenGlyphsBay()
    {
        ShowAndFocus();
        EnsureGlyphsView();
        ApplyLayoutMode("glyphs");
    }

    public void OpenRoutinesBay()
    {
        ShowAndFocus();
        EnsureRoutinesView().RefreshAll();
        ApplyLayoutMode("routines");
    }

    public void ExecuteWorkspaceRoutine(WorkspaceRoutine routine)
    {
        ShowAndFocus();
        var done = new List<string>();

        if (!string.IsNullOrWhiteSpace(routine.ThemeId) && _themes.SelectTheme(routine.ThemeId))
        {
            _db.SetSetting("theme", routine.ThemeId);
            done.Add($"theme={routine.ThemeId}");
        }

        if (!string.IsNullOrWhiteSpace(routine.AudioProfile))
        {
            var prof = _audio.LoadProfiles().FirstOrDefault(p => p.Name.Equals(routine.AudioProfile, StringComparison.OrdinalIgnoreCase));
            if (prof is not null)
            {
                _ = Task.Run(() => _audio.ApplyProfile(prof));
                done.Add($"audio={prof.Name}");
            }
        }

        var expDir = MothershipPaths.ExpandTokens(routine.ExplorerFolder);
        if (!string.IsNullOrWhiteSpace(expDir) && Directory.Exists(expDir))
        {
            OpenDirectoryInExplorer(expDir);
            done.Add("explorer");
        }

        var forgeDir = MothershipPaths.ExpandTokens(routine.ForgeFolder);
        if (!string.IsNullOrWhiteSpace(forgeDir) && Directory.Exists(forgeDir))
        {
            OpenFolderInForge(forgeDir);
            done.Add("forge");
        }

        if (routine.EngageJiggler)
        {
            _jiggler.Start();
            done.Add("jiggler");
        }

        if (routine.StartFocusTimer)
        {
            if (!_widgets.IsFocusRunning) _widgets.ToggleFocusWidget();
            if (!_widgets.IsFocusTimerActive) _widgets.StartOrPauseFocus();
            RefreshWidgetControls();
            done.Add("focus");
        }

        if (!string.IsNullOrWhiteSpace(routine.HolodeckUrl))
        {
            OpenHolodeck(MothershipPaths.ExpandTokens(routine.HolodeckUrl));
            done.Add("holodeck");
        }

        foreach (var rawTarget in routine.LaunchTargets)
        {
            var target = MothershipPaths.ExpandTokens(rawTarget).Trim();
            if (string.IsNullOrWhiteSpace(target)) continue;
            try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); } catch { }
        }

        UpdateStatusBar($"✦ Scene '{routine.Name}' engaged ({string.Join(", ", done)})");
    }

    public void QuickPeekFile(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath)) return;
        _quickLookWindow ??= new QuickLookWindow(
            file => OpenStellarViewer(file),
            file => OpenFileInEditor(file));
        _quickLookWindow.PeekFile(filePath, this);
    }

    public void BrowseFolderInInspector(string folderPath)
    {
        if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath))
        {
            OpenStellarViewer();
            return;
        }

        try
        {
            var files = Directory.EnumerateFiles(folderPath)
                .OrderBy(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase)
                .ToList();
            var preferred = files.FirstOrDefault(f => AssetInspectors.ClassifyFile(f) is "3D" or "IMAGE" or "FONT" or "AUDIO")
                            ?? files.FirstOrDefault();
            OpenStellarViewer(preferred);
        }
        catch
        {
            OpenStellarViewer();
        }
    }

    public void RunCommandInDeckTerminal(string command)
    {
        if (string.IsNullOrWhiteSpace(command)) return;
        ShowAndFocus();
        if (_layoutMode is "explorer" or "settings")
            ApplyLayoutMode("split");
        OpenTerminalTab(TerminalProfileKind.PowerShell7, DeckExplorer.CurrentDirectory, "Ω Quick", command);
    }

    public void OpenDirectoryInExplorer(string path)
    {
        ShowAndFocus();
        if (_layoutMode is "terminal" or "impact" or "editor" or "settings")
            ApplyLayoutMode("split");
        DeckExplorer.NavigateTo(path);
    }

    public void PasteTextToActiveTerminal(string text)
    {
        if (string.IsNullOrEmpty(text)) return;
        ShowAndFocus();
        if (_layoutMode is "explorer" or "settings")
            ApplyLayoutMode("split");

        if (TerminalTabs.Items.Count == 0)
            OpenTerminalTab(TerminalProfileKind.PowerShell7, DeckExplorer.CurrentDirectory, "Ω PS7");

        if (TerminalTabs.SelectedItem is TabItem { Tag: CozyGlassTerminalControl cozy })
        {
            cozy.SendInput(text);
            cozy.FocusTerminal();
            UpdateStatusBar($"Pasted {text.Length:N0} chars into active terminal");
            return;
        }

        if (TerminalTabs.SelectedItem is TabItem { Tag: EasyTerminalControl ctrl } && ctrl.ConPTYTerm is not null)
        {
            try
            {
                ctrl.ConPTYTerm.WriteToTerm(text.AsSpan());
                UpdateStatusBar($"Pasted {text.Length:N0} chars into active terminal");
            }
            catch { }
        }
    }

    public void InsertTextInForge(string text)
    {
        if (string.IsNullOrEmpty(text)) return;
        ShowAndFocus();
        ApplyLayoutMode("editor");
        DeckEditor.InsertTextAtCaret(text);
        UpdateStatusBar($"Inserted {text.Length:N0} chars in Forge");
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        LoadMonitorsAndDock();
        LoadDockedProjects();
        ApplySidebarConfig();
        RegisterGlobalHotkey();
        RefreshWidgetControls();

        // Create owned click-through CRT scanline / phosphor glow / watermark overlay
        _crtOverlay = new TerminalCrtOverlay { Owner = this };

        ApplyAppearanceLive(_appearance);

        var session = WorkspaceSessionStore.Load(_db);
        var savedLayout = _pendingStartupLayout ?? session?.LayoutMode ?? _db.GetSetting("deck_layout", "split");
        _pendingStartupLayout = null;
        ApplyLayoutMode(savedLayout);

        var savedDual = session?.DualPane ?? _db.GetSetting("dual_pane", "false").Equals("true", StringComparison.OrdinalIgnoreCase);
        ApplyDualPane(savedDual);

        string? lastSessionDir = null;
        if (session is not null && session.LeftExplorerTabs.Count > 0)
        {
            int idx = Math.Clamp(session.LeftExplorerActiveIndex, 0, session.LeftExplorerTabs.Count - 1);
            lastSessionDir = session.LeftExplorerTabs[idx];
        }

        var startupDir = _appearance.ResolveStartupFolder(lastSessionDir);
        DeckExplorer.SetDefaultDirectory(startupDir);

        if (session is not null)
        {
            if (string.Equals(_appearance.StartupFolderMode, "LastSession", StringComparison.OrdinalIgnoreCase))
            {
                DeckExplorer.RestoreSession(session);
            }
            DeckEditor.RestoreSession(session.ForgeWorkspaceRoot, session.ForgeOpenFiles, session.ForgeActiveFile);
        }

        var initialTermDir = string.Equals(_appearance.StartupFolderMode, "LastSession", StringComparison.OrdinalIgnoreCase)
            ? DeckExplorer.CurrentDirectory
            : startupDir;

        OpenTerminalTab(TerminalProfileKind.PowerShell7, initialTermDir, "Ω PS7");
        _ = _media.InitializeAsync();
        _ = RefreshAudioPillAsync();
        _audioPillTimer.Start();
        UpdateStatusClock();
        _clockTimer.Start();
        RenderJigglerPill(_jiggler.GetSnapshot());
        _isInitializing = false;
        UpdateStatusBar();
        Dispatcher.BeginInvoke(SyncCrtOverlay);
        _ = CheckForUpdatesOnLaunchAsync();
    }

    // ------------------------------------------------------------------
    // AUTO-UPDATE CHECK ON LAUNCH, CLEARGLASS TOAST & ONE-CLICK SELF-UPDATE
    // ------------------------------------------------------------------
    private async Task CheckForUpdatesOnLaunchAsync()
    {
        if (!_db.GetSetting("updates_check_on_launch", "true").Equals("true", StringComparison.OrdinalIgnoreCase))
            return;

        try
        {
            await Task.Delay(4000);
            var res = await UpdateCheckService.CheckLatestAsync();
            if (!res.UpdateAvailable)
                return;

            var skipped = _db.GetSetting("updates_skipped_version", "");
            if (!string.IsNullOrWhiteSpace(skipped) &&
                skipped.Equals(res.LatestVersion, StringComparison.OrdinalIgnoreCase))
                return;

            await Dispatcher.InvokeAsync(() => ShowUpdateToast(res));
        }
        catch
        {
            // Quiet on launch — never nag on offline/private errors
        }
    }

    public void ShowUpdateToast(UpdateCheckResult update, bool autoStartDownload = false)
    {
        _pendingUpdate = update;
        TxtUpdateToastTitle.Text = $"🛸 Update Available — v{update.LatestVersion}";
        var sizeText = update.InstallerSizeBytes > 0
            ? $" ({update.InstallerSizeBytes / (1024.0 * 1024.0):0.0} MB)"
            : "";
        var notesLine = string.IsNullOrWhiteSpace(update.ReleaseNotes)
            ? $"v{update.CurrentVersion} → v{update.LatestVersion}{sizeText} is ready to install."
            : $"v{update.CurrentVersion} → v{update.LatestVersion}{sizeText}\n{update.ReleaseNotes}";
        TxtUpdateToastBody.Text = notesLine;

        UpdateProgressPanel.Visibility = Visibility.Collapsed;
        BtnUpdateToastInstall.IsEnabled = true;
        BtnUpdateToastInstall.Content = string.IsNullOrWhiteSpace(update.InstallerDownloadUrl)
            ? "✦ Open Release"
            : "⬇ Download & Update";
        BtnUpdateToastCancel.Visibility = Visibility.Collapsed;
        BtnUpdateToastNotes.Visibility = Visibility.Visible;
        BtnUpdateToastSkip.Visibility = Visibility.Visible;
        UpdateToastBorder.Visibility = Visibility.Visible;

        if (autoStartDownload && !_isDownloadingUpdate)
            _ = DownloadAndInstallPendingUpdateAsync();
    }

    private async Task DownloadAndInstallPendingUpdateAsync()
    {
        var upd = _pendingUpdate;
        if (upd is null || _isDownloadingUpdate) return;

        if (string.IsNullOrWhiteSpace(upd.InstallerDownloadUrl))
        {
            try { Process.Start(new ProcessStartInfo(upd.ReleaseUrl) { UseShellExecute = true }); } catch { }
            return;
        }

        _isDownloadingUpdate = true;
        _updateDownloadCts = new CancellationTokenSource();
        UpdateProgressPanel.Visibility = Visibility.Visible;
        UpdateDownloadBar.IsIndeterminate = false;
        UpdateDownloadBar.Value = 0;
        TxtUpdateDownloadPct.Text = $"Connecting to GitHub Releases for v{upd.LatestVersion}...";
        BtnUpdateToastInstall.IsEnabled = false;
        BtnUpdateToastCancel.Visibility = Visibility.Visible;
        BtnUpdateToastSkip.Visibility = Visibility.Collapsed;

        try
        {
            var progress = new Progress<UpdateDownloadProgress>(p =>
            {
                if (p.TotalBytes > 0)
                {
                    UpdateDownloadBar.IsIndeterminate = false;
                    UpdateDownloadBar.Value = p.Percent;
                    TxtUpdateDownloadPct.Text =
                        $"Downloading v{upd.LatestVersion}... {p.Percent:0}%  ({p.BytesDownloaded / (1024.0 * 1024.0):0.0} / {p.TotalBytes / (1024.0 * 1024.0):0.0} MB)";
                }
                else
                {
                    UpdateDownloadBar.IsIndeterminate = true;
                    TxtUpdateDownloadPct.Text =
                        $"Downloading v{upd.LatestVersion}... {p.BytesDownloaded / (1024.0 * 1024.0):0.0} MB";
                }
            });

            var installerPath = await UpdateCheckService.DownloadInstallerAsync(upd, progress, _updateDownloadCts.Token);

            UpdateDownloadBar.IsIndeterminate = false;
            UpdateDownloadBar.Value = 100;
            TxtUpdateDownloadPct.Text = UpdateCheckService.IsInstalledBuild()
                ? $"✦ Installing v{upd.LatestVersion} & restarting Møthership Ω..."
                : $"✦ Launching v{upd.LatestVersion} installer...";

            await Task.Delay(450);

            if (UpdateCheckService.LaunchSelfUpdater(installerPath))
            {
                if (UpdateCheckService.IsInstalledBuild())
                {
                    ForceClose();
                    Application.Current.Shutdown();
                }
                else
                {
                    UpdateToastBorder.Visibility = Visibility.Collapsed;
                    UpdateStatusBar($"✦ Launched v{upd.LatestVersion} Setup wizard");
                }
            }
        }
        catch (OperationCanceledException)
        {
            TxtUpdateDownloadPct.Text = "Download cancelled.";
            BtnUpdateToastInstall.IsEnabled = true;
            BtnUpdateToastCancel.Visibility = Visibility.Collapsed;
            BtnUpdateToastSkip.Visibility = Visibility.Visible;
        }
        catch (Exception ex)
        {
            TxtUpdateDownloadPct.Text = $"Download failed: {ex.Message}";
            BtnUpdateToastInstall.IsEnabled = true;
            BtnUpdateToastCancel.Visibility = Visibility.Collapsed;
            BtnUpdateToastSkip.Visibility = Visibility.Visible;
        }
        finally
        {
            _isDownloadingUpdate = false;
            try { _updateDownloadCts?.Dispose(); } catch { }
            _updateDownloadCts = null;
        }
    }

    private void BtnUpdateToastInstall_Click(object sender, RoutedEventArgs e) =>
        _ = DownloadAndInstallPendingUpdateAsync();

    private void BtnUpdateToastCancel_Click(object sender, RoutedEventArgs e)
    {
        try { _updateDownloadCts?.Cancel(); } catch { }
    }

    private void BtnUpdateToastNotes_Click(object sender, RoutedEventArgs e)
    {
        if (_pendingUpdate is null) return;
        try { Process.Start(new ProcessStartInfo(_pendingUpdate.ReleaseUrl) { UseShellExecute = true }); } catch { }
    }

    private void BtnUpdateToastSkip_Click(object sender, RoutedEventArgs e)
    {
        if (_pendingUpdate is not null)
            _db.SetSetting("updates_skipped_version", _pendingUpdate.LatestVersion);
        UpdateToastBorder.Visibility = Visibility.Collapsed;
        UpdateStatusBar($"Skipped update notification for v{_pendingUpdate?.LatestVersion}");
    }

    private void BtnUpdateToastMute_Click(object sender, RoutedEventArgs e)
    {
        _db.SetSetting("updates_check_on_launch", "false");
        _settingsView?.LoadAllFields();
        UpdateToastBorder.Visibility = Visibility.Collapsed;
        UpdateStatusBar("Launch update notifications disabled (re-enable anytime in Settings)");
    }

    private void BtnUpdateToastDismiss_Click(object sender, RoutedEventArgs e)
    {
        if (_isDownloadingUpdate)
        {
            try { _updateDownloadCts?.Cancel(); } catch { }
        }
        UpdateToastBorder.Visibility = Visibility.Collapsed;
    }

    public void SaveWorkspaceSession()
    {
        if (_isInitializing) return;
        _sessionSaveTimer.Stop();
        _sessionSaveTimer.Start();
    }

    private void SaveWorkspaceSessionNow(bool asyncWrite)
    {
        if (_isInitializing) return;
        try
        {
            var state = new WorkspaceSessionState
            {
                LayoutMode = _layoutMode == "settings" ? _db.GetSetting("deck_layout", "split") : _layoutMode,
            };
            DeckExplorer.ExportSession(state);
            var (forgeRoot, forgeFiles, forgeActive) = DeckEditor.ExportSession();
            state.ForgeWorkspaceRoot = forgeRoot;
            state.ForgeOpenFiles = forgeFiles;
            state.ForgeActiveFile = forgeActive;

            if (asyncWrite)
                _ = Task.Run(() => { try { WorkspaceSessionStore.Save(_db, state); } catch { } });
            else
                WorkspaceSessionStore.Save(_db, state);
        }
        catch { }
    }

    private SnapZonesOverlayWindow EnsureSnapOverlay()
    {
        return _snapOverlay ??= new SnapZonesOverlayWindow();
    }

    private void TriggerWallpaperHarmonizeAsync()
    {
        if (Interlocked.CompareExchange(ref _wallpaperSampleInFlight, 1, 0) != 0)
            return;

        var baseTheme = _themes.ActiveTheme;
        _ = Task.Run(() => WallpaperThemeHarmonizer.BuildHarmonizedTheme(baseTheme))
            .ContinueWith(t =>
            {
                Interlocked.Exchange(ref _wallpaperSampleInFlight, 0);
                if (t.IsCompletedSuccessfully && t.Result is not null)
                {
                    Dispatcher.BeginInvoke(() =>
                    {
                        _cachedWallpaperTheme = t.Result;
                        if (_appearance.WallpaperAdaptiveTint)
                            ApplyAppearanceLive(_appearance, resampleWallpaper: false);
                    });
                }
            });
    }

    private void ApplyAppearanceLive(AppearanceSettings appearance, bool resampleWallpaper = false)
    {
        _appearance = appearance;

        if (!_appearance.WallpaperAdaptiveTint)
        {
            _cachedWallpaperTheme = null;
        }
        else if (resampleWallpaper || _cachedWallpaperTheme is null || _cachedWallpaperTheme.Id != _themes.ActiveTheme.Id)
        {
            TriggerWallpaperHarmonizeAsync();
        }

        var effectiveTheme = (_appearance.WallpaperAdaptiveTint && _cachedWallpaperTheme is not null)
            ? _cachedWallpaperTheme
            : _themes.ActiveTheme;

        ThemeResourceManager.Apply(effectiveTheme, _appearance);

        // Configure zero-idle-CPU System-Wide Shift+Drag Snap Zones hook
        _snapHook.Configure(_appearance.SnapZonesEnabled, _appearance.SnapZonesLayout, _appearance.SnapZonesGap);

        // Windows 11 DWM Acrylic / Mica frosted glass backdrop + suppress accent titlebar bleed
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != 0)
        {
            if (HwndSource.FromHwnd(hwnd)?.CompositionTarget is HwndTarget target)
                target.BackgroundColor = System.Windows.Media.Colors.Transparent;

            var kind = _appearance.Backdrop switch
            {
                "ClearGlass" => BackdropKind.ClearGlass,
                "Mica" => BackdropKind.Mica,
                "MicaAlt" => BackdropKind.MicaAlt,
                "Solid" => BackdropKind.Solid,
                _ => BackdropKind.Acrylic,
            };
            var bdr = ThemeResourceManager.ParseColor(effectiveTheme.Surfaces.BorderSubtle, "#2E4A52");
            int bdrRef = (bdr.B << 16) | (bdr.G << 8) | bdr.R;
            DwmBackdropService.ApplyBackdrop(hwnd, kind, bdrRef);
        }

        Opacity = Math.Clamp(_appearance.WindowOpacity, 0.70, 1.0);
        StarfieldLayer.Configure(_appearance.AmbientStarfield, effectiveTheme);
        RenderMediaPill(_media.Current);
        DeckExplorer.ApplyWatermark(_appearance);

        foreach (var item in TerminalTabs.Items)
        {
            if (item is TabItem tab)
            {
                if (tab.Tag is CozyGlassTerminalControl cozy)
                    cozy.ApplyAppearance(effectiveTheme, _appearance);
                else if (tab.Tag is EasyTerminalControl ctrl)
                    TerminalTabHost.ApplyTheme(ctrl, effectiveTheme, _appearance);
            }
        }

        _crtOverlay?.ApplySettings(_appearance, effectiveTheme);
        _widgets.NotifyThemeChanged();
        SyncCrtOverlay();
        UpdateStatusClock();
        UpdateStatusBar();
    }

    private void SyncCrtOverlay()
    {
        if (_crtOverlay is null) return;
        // CozyGlassTerminalControl renders its own strictly-contained GPU CRT bloom, scanlines,
        // and behind-text PNG watermark inside WPF — only show the floating overlay for NativeConPty tabs.
        if (TerminalPanel.Visibility == Visibility.Visible &&
            TerminalTabs.SelectedItem is TabItem { Tag: EasyTerminalControl nativeCtrl })
        {
            bool wantOverlay = _appearance.TerminalRetroCrt || (_appearance.WatermarkEnabled && _appearance.WatermarkOnTerminal);
            _crtOverlay.SyncBoundsToElement(nativeCtrl, wantOverlay);
        }
        else
        {
            _crtOverlay.SyncBoundsToElement(TerminalPanel, shouldShow: false);
        }
    }

    private void ApplySidebarConfig()
    {
        SecShellConsoles.Visibility = _sidebar.ShowShellConsoles ? Visibility.Visible : Visibility.Collapsed;
        SecDockedWorkspaces.Visibility = _sidebar.ShowDockedWorkspaces ? Visibility.Visible : Visibility.Collapsed;
        SecCustomShortcuts.Visibility = _sidebar.ShowCustomShortcuts ? Visibility.Visible : Visibility.Collapsed;
        SecWidgetControls.Visibility = _sidebar.ShowWidgetControls ? Visibility.Visible : Visibility.Collapsed;

        CustomShortcutsList.ItemsSource = null;
        CustomShortcutsList.ItemsSource = _sidebar.CustomShortcuts;
    }

    private StellarNotesView EnsureNotesView()
    {
        if (_notesView is null)
        {
            _notesView = new StellarNotesView(_notesVault);
            NotesHost.Content = _notesView;
        }
        return _notesView;
    }

    private StellarSnooperView EnsureSnooperView()
    {
        if (_snooperView is null)
        {
            _snooperView = new StellarSnooperView();
            _snooperView.OpenDirectoryInExplorerRequested += (_, dir) => OpenDirectoryInExplorer(dir);
            SnooperHost.Content = _snooperView;
        }
        return _snooperView;
    }

    private StellarVisorView EnsureVisorView()
    {
        if (_visorView is null)
        {
            _visorService ??= new VisorTelemetryService();
            _visorView = new StellarVisorView(_visorService);
            _visorView.OpenLoreFileRequested += (_, path) => OpenFileInEditor(path);
            VisorHost.Content = _visorView;
        }
        return _visorView;
    }

    private AudioDeckView EnsureAudioView()
    {
        if (_audioView is null)
        {
            _audioView = new AudioDeckView(_audio);
            AudioHost.Content = _audioView;
        }
        return _audioView;
    }

    private StellarJigglerView EnsureJigglerView()
    {
        if (_jigglerView is null)
        {
            _jigglerView = new StellarJigglerView(_jiggler);
            JigglerHost.Content = _jigglerView;
        }
        return _jigglerView;
    }

    private ForceDeleteView EnsurePurgeView()
    {
        if (_purgeView is null)
        {
            _purgeView = new ForceDeleteView();
            _purgeView.OpenNetworkCleanupRequested += (_, _) => OpenStellarVisor(openNetworkCleanup: true);
            PurgeHost.Content = _purgeView;
        }
        return _purgeView;
    }

    private UniTranslatorView EnsureTranslatorView()
    {
        if (_translatorView is null)
        {
            _translatorView = new UniTranslatorView();
            _translatorView.OpenDirectoryInExplorerRequested += (_, dir) => OpenDirectoryInExplorer(dir);
            TranslatorHost.Content = _translatorView;
        }
        return _translatorView;
    }

    private StellarViewerView EnsureViewerView()
    {
        if (_viewerView is null)
        {
            _viewerView = new StellarViewerView();
            _viewerView.OpenInForgeRequested += (_, file) => OpenFileInEditor(file);
            ViewerHost.Content = _viewerView;
        }
        return _viewerView;
    }

    private SnapshotBayView EnsureCaptureView()
    {
        if (_captureView is null)
        {
            _captureView = new SnapshotBayView
            {
                HideHostWindowForCapture = () => Hide(),
                RestoreHostWindowAfterCapture = () => ShowAndFocus(),
            };
            _captureView.OpenInInspectorRequested += (_, path) => OpenStellarViewer(path);
            _captureView.GeneratedThemeRequested += (_, theme) =>
            {
                _themes.ReloadAll(theme.Id, notify: true);
                _db.SetSetting("theme", theme.Id);
                UpdateStatusBar($"✨ Forged & applied '{theme.Name}' theme");
            };
            CaptureHost.Content = _captureView;
        }
        return _captureView;
    }

    private AlchemyBayView EnsureAlchemyView()
    {
        if (_alchemyView is null)
        {
            _alchemyView = new AlchemyBayView();
            _alchemyView.OpenDirectoryInExplorerRequested += (_, dir) => OpenDirectoryInExplorer(dir);
            AlchemyHost.Content = _alchemyView;
        }
        return _alchemyView;
    }

    private PrismBayView EnsurePrismView()
    {
        if (_prismView is null)
        {
            _prismView = new PrismBayView();
            PrismHost.Content = _prismView;
        }
        return _prismView;
    }

    private GlyphsBayView EnsureGlyphsView()
    {
        if (_glyphsView is null)
        {
            _glyphsView = new GlyphsBayView(_db);
            _glyphsView.SendToTerminalRequested += (_, text) => PasteTextToActiveTerminal(text);
            _glyphsView.InsertInForgeRequested += (_, text) => InsertTextInForge(text);
            GlyphsHost.Content = _glyphsView;
        }
        return _glyphsView;
    }

    private RoutinesView EnsureRoutinesView()
    {
        if (_routinesView is null)
        {
            _routinesView = new RoutinesView(_db, _themes, _audio);
            _routinesView.RunRoutineRequested += (_, routine) => ExecuteWorkspaceRoutine(routine);
            RoutinesHost.Content = _routinesView;
        }
        return _routinesView;
    }

    private ImpactMapView EnsureImpactMap()
    {
        if (_impactMapView is null)
        {
            _impactMapView = new ImpactMapView(_telemetry);
            _impactMapView.OpenFolderRequested += (_, dir) => OpenDirectoryInExplorer(dir);
            _impactMapView.InspectInPowerShellRequested += (_, req) =>
                OpenTerminalTab(TerminalProfileKind.PowerShell7, MothershipPaths.Root, req.Title, req.PsCommand);
            ImpactMapHost.Content = _impactMapView;
        }
        return _impactMapView;
    }

    private SettingsView EnsureSettingsView()
    {
        if (_settingsView is null)
        {
            _settingsView = new SettingsView(_themes, _db, _psRouter, _widgets, _appearance, _sidebar);
            _settingsView.AppearanceChanged += (_, app) => ApplyAppearanceLive(app);
            _settingsView.SidebarChanged += (_, sb) =>
            {
                _sidebar = sb;
                ApplySidebarConfig();
            };
            _settingsView.DockProjectsChanged += (_, _) => LoadDockedProjects();
            _settingsView.DeckMonitorSelected += (_, monIdx) =>
            {
                _monitors = MonitorService.GetMonitors();
                SnapToMonitor(monIdx);
            };
            _settingsView.OpenFileInEditorRequested += (_, path) => OpenFileInEditor(path);
            _settingsView.ResampleWallpaperRequested += (_, _) =>
            {
                _cachedWallpaperTheme = null;
                ApplyAppearanceLive(_appearance, resampleWallpaper: true);
            };
            _settingsView.PreviewSnapZonesRequested += (_, req) =>
            {
                _monitors = MonitorService.GetMonitors();
                var mon = _monitors.ElementAtOrDefault(_selectedMonitorIndex) ?? _monitors.FirstOrDefault();
                if (mon is not null)
                    EnsureSnapOverlay().PreviewOnMonitor(mon, req.Layout, req.Gap);
            };
            _settingsView.ProfileImported += (_, _) => ReloadAllAfterProfileImport();
            _settingsView.ShowOnboardingRequested += (_, _) => ShowOnboardingWizard();
            _settingsView.DownloadUpdateRequested += (_, upd) => ShowUpdateToast(upd, autoStartDownload: true);
            _settingsView.HolodeckCrtChanged += (_, enabled) => _holodeck?.SetCrtEnabled(enabled, notify: false);
            SettingsHost.Content = _settingsView;
        }
        else
        {
            _settingsView.LoadAllFields();
        }
        return _settingsView;
    }

    private void ApplyLayoutMode(string mode)
    {
        _layoutMode = mode switch
        {
            "explorer" => "explorer",
            "terminal" => "terminal",
            "notes" => "notes",
            "snooper" => "snooper",
            "visor" => "visor",
            "audio" => "audio",
            "jiggler" => "jiggler",
            "purge" => "purge",
            "translator" => "translator",
            "viewer" => "viewer",
            "capture" => "capture",
            "alchemy" => "alchemy",
            "prism" => "prism",
            "glyphs" => "glyphs",
            "routines" => "routines",
            "impact" => "impact",
            "editor" => "editor",
            "settings" => "settings",
            _ => "split",
        };
        if (_isInitializing)
            _pendingStartupLayout = _layoutMode;

        var accent = (Style)Resources["AccentButton"];
        var cozy = (Style)Resources["CozyButton"];
        BtnModeSplit.Style = _layoutMode == "split" ? accent : cozy;
        BtnModeExplorer.Style = _layoutMode == "explorer" ? accent : cozy;
        BtnModeTerminal.Style = _layoutMode == "terminal" ? accent : cozy;
        BtnBays.Style = _layoutMode is "notes" or "snooper" or "visor" or "audio" or "jiggler" or "purge" or "translator" or "viewer" or "capture" or "alchemy" or "prism" or "glyphs" or "routines" or "impact" ? accent : cozy;
        BtnBays.Content = _layoutMode switch
        {
            "notes" => "☆ Journal ▾",
            "snooper" => "🔍 Snooper ▾",
            "visor" => "📡 Sweeper ▾",
            "audio" => "♫ Audio ▾",
            "jiggler" => "🖱️ Jiggler ▾",
            "purge" => "🔥 Purge ▾",
            "translator" => "🌐 Lexicon ▾",
            "viewer" => "🧊 Inspector ▾",
            "capture" => "📸 Snapshot ▾",
            "alchemy" => "🧪 Alchemy ▾",
            "prism" => "🧰 Prism ▾",
            "glyphs" => "✦ Glyphs ▾",
            "routines" => "⏱️ Routines ▾",
            "impact" => "📊 Impact ▾",
            _ => "✦ Bays ▾",
        };
        BtnModeEditor.Style = _layoutMode == "editor" ? accent : cozy;
        BtnModeSettings.Style = _layoutMode == "settings" ? accent : cozy;

        DeckExplorer.Visibility = (_layoutMode is "split" or "explorer") ? Visibility.Visible : Visibility.Collapsed;
        NotesHost.Visibility = _layoutMode == "notes" ? Visibility.Visible : Visibility.Collapsed;
        SnooperHost.Visibility = _layoutMode == "snooper" ? Visibility.Visible : Visibility.Collapsed;
        VisorHost.Visibility = _layoutMode == "visor" ? Visibility.Visible : Visibility.Collapsed;
        AudioHost.Visibility = _layoutMode == "audio" ? Visibility.Visible : Visibility.Collapsed;
        JigglerHost.Visibility = _layoutMode == "jiggler" ? Visibility.Visible : Visibility.Collapsed;
        PurgeHost.Visibility = _layoutMode == "purge" ? Visibility.Visible : Visibility.Collapsed;
        TranslatorHost.Visibility = _layoutMode == "translator" ? Visibility.Visible : Visibility.Collapsed;
        ViewerHost.Visibility = _layoutMode == "viewer" ? Visibility.Visible : Visibility.Collapsed;
        CaptureHost.Visibility = _layoutMode == "capture" ? Visibility.Visible : Visibility.Collapsed;
        AlchemyHost.Visibility = _layoutMode == "alchemy" ? Visibility.Visible : Visibility.Collapsed;
        PrismHost.Visibility = _layoutMode == "prism" ? Visibility.Visible : Visibility.Collapsed;
        GlyphsHost.Visibility = _layoutMode == "glyphs" ? Visibility.Visible : Visibility.Collapsed;
        RoutinesHost.Visibility = _layoutMode == "routines" ? Visibility.Visible : Visibility.Collapsed;
        ImpactMapHost.Visibility = _layoutMode == "impact" ? Visibility.Visible : Visibility.Collapsed;
        DeckEditor.Visibility = _layoutMode == "editor" ? Visibility.Visible : Visibility.Collapsed;
        SettingsHost.Visibility = _layoutMode == "settings" ? Visibility.Visible : Visibility.Collapsed;

        if (_layoutMode == "notes")
            EnsureNotesView();
        else if (_layoutMode == "snooper")
            EnsureSnooperView();
        else if (_layoutMode == "visor")
            EnsureVisorView();
        else if (_layoutMode == "audio")
            EnsureAudioView();
        else if (_layoutMode == "jiggler")
            EnsureJigglerView();
        else if (_layoutMode == "purge")
            EnsurePurgeView();
        else if (_layoutMode == "translator")
            EnsureTranslatorView();
        else if (_layoutMode == "viewer")
            EnsureViewerView();
        else if (_layoutMode == "capture")
            EnsureCaptureView();
        else if (_layoutMode == "alchemy")
            EnsureAlchemyView();
        else if (_layoutMode == "prism")
            EnsurePrismView();
        else if (_layoutMode == "glyphs")
            EnsureGlyphsView();
        else if (_layoutMode == "routines")
            EnsureRoutinesView().RefreshAll();
        else if (_layoutMode == "impact")
            _ = EnsureImpactMap().RefreshAsync();
        else if (_layoutMode == "settings")
            EnsureSettingsView();

        if (_layoutMode is "explorer" or "settings")
        {
            TopWorkspaceHost.Visibility = Visibility.Visible;
            DeckSplitter.Visibility = Visibility.Collapsed;
            TerminalPanel.Visibility = Visibility.Collapsed;
            TopWorkspaceRow.Height = new GridLength(1, GridUnitType.Star);
            DeckSplitterRow.Height = new GridLength(0);
            TerminalRow.Height = new GridLength(0);
        }
        else if (_layoutMode == "terminal")
        {
            TopWorkspaceHost.Visibility = Visibility.Collapsed;
            DeckSplitter.Visibility = Visibility.Collapsed;
            TerminalPanel.Visibility = Visibility.Visible;
            TopWorkspaceRow.Height = new GridLength(0);
            DeckSplitterRow.Height = new GridLength(0);
            TerminalRow.Height = new GridLength(1, GridUnitType.Star);
        }
        else
        {
            TopWorkspaceHost.Visibility = Visibility.Visible;
            DeckSplitter.Visibility = Visibility.Visible;
            TerminalPanel.Visibility = Visibility.Visible;
            TopWorkspaceRow.Height = new GridLength(_layoutMode is "editor" or "notes" or "snooper" or "visor" or "audio" or "jiggler" or "purge" or "translator" or "viewer" or "capture" or "alchemy" or "prism" or "glyphs" or "routines" ? 1.50 : 1.18, GridUnitType.Star);
            DeckSplitterRow.Height = new GridLength(8);
            TerminalRow.Height = new GridLength(1, GridUnitType.Star);
        }

        if (!_isInitializing && _layoutMode != "settings")
        {
            _db.SetSetting("deck_layout", _layoutMode);
            SaveWorkspaceSession();
        }

        Dispatcher.BeginInvoke(SyncCrtOverlay);
    }

    private void ApplyDualPane(bool enabled)
    {
        DeckExplorer.SetDualPane(enabled);
        BtnToggleDual.Style = (Style)Resources[enabled ? "AccentButton" : "CozyButton"];
        if (enabled && _layoutMode is "terminal" or "notes" or "snooper" or "visor" or "audio" or "jiggler" or "purge" or "translator" or "viewer" or "capture" or "alchemy" or "prism" or "glyphs" or "routines" or "impact" or "editor" or "settings")
            ApplyLayoutMode("split");
        if (!_isInitializing)
        {
            _db.SetSetting("dual_pane", enabled ? "true" : "false");
            SaveWorkspaceSession();
        }
    }

    private void RefreshWidgetControls()
    {
        var cfg = _widgets.CurrentHudConfig;
        bool running = _widgets.IsHudRunning || cfg.Enabled;
        BtnWidgetToggle.Content = running ? "■ Hide Telemetry Widget" : "▶ Show Telemetry Widget";
        BtnWidgetToggle.Style = (Style)Resources[running ? "AccentButton" : "CozyButton"];
        BtnWidgetDrag.Content = cfg.ClickThrough ? "🔒 Locked" : "✥ Dragging";
        BtnWidgetPin.Content = cfg.PinToDesktop ? "📌 Desktop" : "Topmost";

        bool focusOn = _widgets.IsFocusRunning || _widgets.CurrentFocusConfig.Enabled;
        BtnFocusToggle.Content = focusOn ? "■ Hide Focus Widget" : "🌱 Show Focus Widget";
        BtnFocusToggle.Style = (Style)Resources[focusOn ? "AccentButton" : "CozyButton"];
        BtnFocusPlayPause.Content = _widgets.IsFocusTimerActive
            ? $"⏸ {_widgets.FocusCountdownText}"
            : $"▶ {_widgets.FocusCountdownText}";

        bool pillOn = _isFloatingStartPillVisible();
        BtnFloatingStartPillToggle.Content = pillOn ? "■ Hide Desktop Launch Pill" : "❖ Show Desktop Launch Pill";
        BtnFloatingStartPillToggle.Style = (Style)Resources[pillOn ? "AccentButton" : "CozyButton"];
    }

    private void RenderMediaPill(MediaTrackSnapshot snap)
    {
        _lastSystemMedia = snap;
        // If System Media starts playing while Holodeck isn't playing, automatically show System Media
        if (snap.HasSession && snap.IsPlaying && (_lastHolodeckMedia is null || !_lastHolodeckMedia.IsPlaying))
            _preferHolodeckMediaPill = false;
        RefreshUnifiedMediaPill();
    }

    private void RefreshUnifiedMediaPill()
    {
        if (!_appearance.ShowMediaPill)
        {
            MediaPillBorder.Visibility = Visibility.Collapsed;
            return;
        }

        bool hasHolo = _lastHolodeckMedia is { IsActive: true };
        bool hasSys = _lastSystemMedia is { HasSession: true };

        if (!hasHolo && !hasSys)
        {
            MediaPillBorder.Visibility = Visibility.Collapsed;
            return;
        }

        bool showHolo = hasHolo && (_preferHolodeckMediaPill || !hasSys);
        bool bothActive = hasHolo && hasSys;

        if (showHolo && _lastHolodeckMedia is not null)
        {
            MediaArtFrame.Visibility = Visibility.Collapsed;
            ImgMediaArt.Source = null;
            BtnMediaSourceBadge.Content = bothActive ? "📡 ⇄" : "📡";
            BtnMediaSourceBadge.ToolTip = bothActive
                ? "Controlling Holodeck — click to switch to System Media (Spotify / Browser)"
                : "Controlling Holodeck";
            var title = string.IsNullOrWhiteSpace(_lastHolodeckMedia.Title)
                ? _lastHolodeckMedia.SourceLabel
                : _lastHolodeckMedia.Title;
            TxtMediaTrack.Text = title;
            TxtMediaTrack.ToolTip = $"Holodeck ({_lastHolodeckMedia.SourceLabel}) — click to open Holodeck";
            BtnMediaPlayPause.Content = _lastHolodeckMedia.IsPlaying ? "⏸" : "▶";
            BtnMediaStop.Visibility = Visibility.Visible;
            MediaPillBorder.BorderBrush = (System.Windows.Media.Brush)Application.Current.Resources["BrushAccentPrimary"];
        }
        else if (_lastSystemMedia is not null)
        {
            MediaArtFrame.Visibility = _lastSystemMedia.Thumbnail is not null ? Visibility.Visible : Visibility.Collapsed;
            ImgMediaArt.Source = _lastSystemMedia.Thumbnail;
            BtnMediaSourceBadge.Content = bothActive ? "♫ ⇄" : "♫";
            BtnMediaSourceBadge.ToolTip = bothActive
                ? "Controlling System Media — click to switch to Holodeck"
                : "Controlling Windows Media";
            var label = string.IsNullOrWhiteSpace(_lastSystemMedia.Artist)
                ? _lastSystemMedia.Title
                : $"{_lastSystemMedia.Title} — {_lastSystemMedia.Artist}";
            TxtMediaTrack.Text = label;
            TxtMediaTrack.ToolTip = label;
            BtnMediaPlayPause.Content = _lastSystemMedia.IsPlaying ? "⏸" : "▶";
            BtnMediaStop.Visibility = Visibility.Collapsed;
            MediaPillBorder.BorderBrush = (System.Windows.Media.Brush)Application.Current.Resources["BrushBorderSubtle"];
        }

        MediaPillBorder.Visibility = Visibility.Visible;
    }

    // ------------------------------------------------------------------
    // HOLODECK LINK VIDEO PLAYER (DOCKED BESIDE TERMINAL + FLOATING PIP)
    // ------------------------------------------------------------------
    private HolodeckControl EnsureHolodeck()
    {
        if (_holodeck is null)
        {
            if (double.TryParse(_db.GetSetting("holodeck_width", "420"), out var savedW))
                _holodeckSavedWidth = Math.Clamp(savedW, 280, 760);

            _holodeck = new HolodeckControl(_db, _themes.ActiveTheme);
            _holodeck.StateChanged += (_, snap) => Dispatcher.BeginInvoke(() =>
            {
                bool becameActive = snap.IsActive && (_lastHolodeckMedia is null || !_lastHolodeckMedia.IsActive || snap.IsPlaying);
                _lastHolodeckMedia = snap;
                if (becameActive) _preferHolodeckMediaPill = true;
                _holodeckPopout?.UpdateTitle(snap.Title);
                UpdateHolodeckToggleButton();
                RefreshUnifiedMediaPill();
            });
            _holodeck.PopoutToggleRequested += (_, _) => ToggleHolodeckPopout();
            _holodeck.HideRequested += (_, _) => SetHolodeckDockedOpen(false);
            _holodeck.CrtModeChanged += (_, _) => _settingsView?.LoadAllFields();
            HolodeckDockHost.Content = _holodeck;
        }
        return _holodeck;
    }

    public void OpenHolodeck(string? urlOrFile = null, bool enqueueOnly = false)
    {
        ShowAndFocus();
        if (_layoutMode is "explorer" or "settings")
            ApplyLayoutMode("split");

        var holo = EnsureHolodeck();
        if (_holodeckPoppedOut && _holodeckPopout is not null)
        {
            if (_holodeckPopout.IsClickThrough)
                _holodeckPopout.SetClickThrough(false);
            _holodeckPopout.Activate();
        }
        else
        {
            SetHolodeckDockedOpen(true);
        }

        if (!string.IsNullOrWhiteSpace(urlOrFile))
            holo.PlayUrlOrFile(urlOrFile, enqueueOnly: enqueueOnly);
    }

    private void BtnToggleHolodeck_Click(object sender, RoutedEventArgs e)
    {
        if (_holodeckPoppedOut && _holodeckPopout is not null)
        {
            if (_holodeckPopout.IsClickThrough)
            {
                _holodeckPopout.SetClickThrough(false);
                _holodeckPopout.Activate();
                UpdateStatusBar("🔓 Holodeck PiP mouse control unlocked");
                return;
            }
            DockHolodeckBack();
            return;
        }

        EnsureHolodeck();
        SetHolodeckDockedOpen(!_holodeckDockedOpen);
    }

    private void SetHolodeckDockedOpen(bool open)
    {
        _holodeckDockedOpen = open;
        if (open && !_holodeckPoppedOut)
        {
            var holo = EnsureHolodeck();
            if (!ReferenceEquals(HolodeckDockHost.Content, holo))
                HolodeckDockHost.Content = holo;
            HolodeckSplitterCol.Width = new GridLength(6);
            HolodeckCol.Width = new GridLength(Math.Clamp(_holodeckSavedWidth, 280, 760));
            HolodeckSplitter.Visibility = Visibility.Visible;
            HolodeckDockHost.Opacity = 1;
            HolodeckDockHost.IsHitTestVisible = true;
        }
        else
        {
            // Keep HolodeckDockHost alive in the tree at Width=0 so background audio NEVER suspends,
            // while returning the Terminal to 100% of its normal full width!
            HolodeckSplitterCol.Width = new GridLength(0);
            HolodeckCol.Width = new GridLength(0);
            HolodeckSplitter.Visibility = Visibility.Collapsed;
            HolodeckDockHost.Opacity = 0;
            HolodeckDockHost.IsHitTestVisible = false;
        }

        UpdateHolodeckToggleButton();
        Dispatcher.BeginInvoke(SyncCrtOverlay);
    }

    private void ToggleHolodeckPopout()
    {
        if (_holodeckPoppedOut)
        {
            DockHolodeckBack();
            return;
        }

        var holo = EnsureHolodeck();
        _holodeckPoppedOut = true;
        _holodeckDockedOpen = false;

        // Immediately restore Terminal to 100% normal full width!
        HolodeckDockHost.Content = null;
        SetHolodeckDockedOpen(false);

        _holodeckPopout = new HolodeckPopoutWindow();
        _holodeckPopout.DockBackRequested += (_, _) => DockHolodeckBack();
        _holodeckPopout.ClickThroughChanged += (_, ct) =>
        {
            UpdateHolodeckToggleButton();
            if (ct) UpdateStatusBar("🔒 Holodeck PiP click-through ON — click '🔓 Unlock PiP' to restore control");
        };
        holo.SetPoppedOutVisual(true);
        _holodeckPopout.AttachHolodeck(holo);
        _holodeckPopout.Show();
        _holodeckPopout.Activate();
        UpdateHolodeckToggleButton();
    }

    private void DockHolodeckBack()
    {
        if (!_holodeckPoppedOut || _holodeck is null) return;
        _holodeckPoppedOut = false;

        var pop = _holodeckPopout;
        _holodeckPopout = null;
        pop?.CloseForDock();

        _holodeck.SetPoppedOutVisual(false);
        HolodeckDockHost.Content = _holodeck;
        SetHolodeckDockedOpen(true);
    }

    private void HolodeckSplitter_DragCompleted(object sender, System.Windows.Controls.Primitives.DragCompletedEventArgs e)
    {
        if (_holodeckDockedOpen && HolodeckCol.ActualWidth >= 260)
        {
            _holodeckSavedWidth = Math.Clamp(HolodeckCol.ActualWidth, 280, 760);
            _db.SetSetting("holodeck_width", $"{_holodeckSavedWidth:0}");
        }
        Dispatcher.BeginInvoke(SyncCrtOverlay);
    }

    private void UpdateHolodeckToggleButton()
    {
        bool activeBg = _lastHolodeckMedia is { IsActive: true };
        bool playing = _lastHolodeckMedia is { IsPlaying: true };

        if (_holodeckPoppedOut)
        {
            bool locked = _holodeckPopout?.IsClickThrough == true;
            BtnToggleHolodeck.Content = locked ? "🔓 Unlock PiP" : "📡 Popped";
            BtnToggleHolodeck.Style = (Style)Resources["AccentButton"];
        }
        else if (_holodeckDockedOpen)
        {
            BtnToggleHolodeck.Content = "📡 Holodeck";
            BtnToggleHolodeck.Style = (Style)Resources["AccentButton"];
        }
        else if (activeBg)
        {
            BtnToggleHolodeck.Content = playing ? "📡 Playing ●" : "📡 Paused";
            BtnToggleHolodeck.Style = (Style)Resources["CozyButton"];
        }
        else
        {
            BtnToggleHolodeck.Content = "📡 Holodeck";
            BtnToggleHolodeck.Style = (Style)Resources["CozyButton"];
        }
    }

    private void SyncActiveTerminalToDirectory(string dir)
    {
        if (_layoutMode is "explorer" or "settings")
            ApplyLayoutMode("split");

        if (TerminalTabs.SelectedItem is TabItem { Tag: CozyGlassTerminalControl cozy })
        {
            var escaped = dir.Replace("'", "''");
            cozy.SendInput($"Set-Location -LiteralPath '{escaped}'\r");
            UpdateStatusBar($"Synced active terminal -> {dir}");
            return;
        }

        if (TerminalTabs.SelectedItem is TabItem { Tag: EasyTerminalControl ctrl } && ctrl.ConPTYTerm is not null)
        {
            try
            {
                var escaped = dir.Replace("'", "''");
                var cmd = $"Set-Location -LiteralPath '{escaped}'\r";
                ctrl.ConPTYTerm.WriteToTerm(cmd.AsSpan());
                UpdateStatusBar($"Synced active terminal -> {dir}");
                return;
            }
            catch { }
        }

        OpenTerminalTab(TerminalProfileKind.PowerShell7, dir, $"Ω {Path.GetFileName(dir.TrimEnd('\\'))}");
    }

    private void RegisterGlobalHotkey()
    {
        var hwnd = new WindowInteropHelper(this).EnsureHandle();
        var source = HwndSource.FromHwnd(hwnd);
        source?.AddHook(WndProc);

        _hotkey = GlobalHotkeyRegistration.RegisterLauncherHotkey(hwnd);
        TxtHotkeyBadge.Text = $"  {_hotkey.DisplayBinding}";

        _clipboardHotkey = GlobalHotkeyRegistration.RegisterClipboardHotkey(hwnd);
        BtnClipboardVault.ToolTip = $"Open Cosmic Clipboard & Snippet Vault ({_clipboardHotkey.DisplayBinding})";
        _micMuteHotkey = GlobalHotkeyRegistration.RegisterMicMuteHotkey(hwnd);
        _clipboard.AttachToWindow(hwnd);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == GlobalHotkeyRegistration.WmHotKey)
        {
            int id = wParam.ToInt32();
            if (id == GlobalHotkeyRegistration.ClipboardHotkeyId)
                _summonClipboard();
            else if (id == GlobalHotkeyRegistration.MicMuteHotkeyId)
            {
                _ = Task.Run(() => _audio.ToggleMicMute()).ContinueWith(t =>
                    Dispatcher.BeginInvoke(() =>
                    {
                        bool muted = t.IsCompletedSuccessfully && t.Result;
                        _ = RefreshAudioPillAsync();
                        UpdateStatusBar(muted ? "🔇 Microphone MUTED (Ctrl+Shift+M)" : "🎙 Microphone LIVE (Ctrl+Shift+M)");
                    }));
            }
            else
                _summonLauncher();
            handled = true;
        }
        else if (msg == ClipboardListenerWin32.WmClipboardUpdate)
        {
            _clipboard.OnClipboardUpdated();
        }
        else if (msg == 0x001A && wParam.ToInt32() == 0x0014 && _appearance.WallpaperAdaptiveTint)
        {
            // WM_SETTINGCHANGE (SPI_SETDESKWALLPAPER) — auto-reharmonize ClearGlass tint!
            _cachedWallpaperTheme = null;
            TriggerWallpaperHarmonizeAsync();
        }
        return IntPtr.Zero;
    }

    private void LoadMonitorsAndDock()
    {
        _monitors = MonitorService.GetMonitors();

        var savedIdxStr = _db.GetSetting("dock_monitor", "0");
        if (!int.TryParse(savedIdxStr, out var monIdx) || monIdx < 0 || monIdx >= _monitors.Count)
            monIdx = 0;

        _selectedMonitorIndex = monIdx;
        SnapToMonitor(monIdx);
    }

    public void SnapToMonitor(int monitorIndex)
    {
        if (monitorIndex < 0 || monitorIndex >= _monitors.Count)
            return;

        _selectedMonitorIndex = monitorIndex;
        var hwnd = new WindowInteropHelper(this).EnsureHandle();
        MonitorService.DockWindowToMonitor(hwnd, _monitors[monitorIndex], margin: 12);
        _db.SetSetting("dock_monitor", monitorIndex.ToString());
        UpdateStatusBar();
        Dispatcher.BeginInvoke(SyncCrtOverlay);
    }

    private void LoadDockedProjects()
    {
        var projects = WorkspaceDataLoader.LoadDockedProjects();
        DockItemsList.ItemsSource = null;
        DockItemsList.ItemsSource = projects;
        TxtEmptyDockHint.Visibility = projects.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        DeckExplorer.RefreshFavorites();
    }

    public void OpenTerminalTab(TerminalProfileKind kind, string? workingDirectory, string? customTitle = null, string? initialCommand = null)
    {
        var title = customTitle ?? kind switch
        {
            TerminalProfileKind.PowerShell7 => "Ω PS7",
            TerminalProfileKind.PowerShell51 => "PS 5.1",
            TerminalProfileKind.Python => "Python",
            _ => "CMD",
        };

        // Always use CozyGlassTerminalControl (DirectComposition WebView2 + native ConPTY)
        // which renders with true per-pixel transparency inside AllowsTransparency="True" windows.
        var cozyControl = new CozyGlassTerminalControl(kind, workingDirectory, _themes.ActiveTheme, _appearance, initialCommand);
        cozyControl.LinkActivated += (_, uri) => HandleTerminalLink(cozyControl, uri);
        object termControl = cozyControl;

        var headerPanel = new StackPanel { Orientation = Orientation.Horizontal };
        headerPanel.Children.Add(new TextBlock
        {
            Text = title,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0),
        });

        var tab = new TabItem
        {
            Header = headerPanel,
            Content = termControl,
            Tag = termControl,
        };

        var closeBtn = new Button
        {
            Content = "×",
            Width = 18,
            Height = 18,
            Padding = new Thickness(0),
            Background = System.Windows.Media.Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Foreground = (System.Windows.Media.Brush)Application.Current.Resources["BrushTextMuted"],
            Cursor = Cursors.Hand,
            VerticalAlignment = VerticalAlignment.Center,
        };
        closeBtn.Click += (_, _) => CloseTerminalTab(tab);
        headerPanel.Children.Add(closeBtn);

        TerminalTabs.Items.Add(tab);
        TerminalTabs.SelectedItem = tab;
        UpdateStatusBar();
        Dispatcher.BeginInvoke(SyncCrtOverlay);
    }

    private void HandleTerminalLink(CozyGlassTerminalControl term, string rawUri)
    {
        if (string.IsNullOrWhiteSpace(rawUri)) return;
        var uri = rawUri.Trim();

        try
        {
            if (uri.StartsWith("mship://run/", StringComparison.OrdinalIgnoreCase))
            {
                var cmd = Uri.UnescapeDataString(uri[12..])
                    .Replace("\r", " ")
                    .Replace("\n", " ")
                    .Trim();
                if (!string.IsNullOrWhiteSpace(cmd))
                {
                    term.SendInput(cmd + "\r");
                    term.FocusTerminal();
                    UpdateStatusBar($"⚡ Running: {cmd}");
                }
                return;
            }

            if (uri.StartsWith("mship://bay/", StringComparison.OrdinalIgnoreCase))
            {
                var bay = Uri.UnescapeDataString(uri[12..]).Trim().ToLowerInvariant();
                switch (bay)
                {
                    case "forge":
                    case "editor":
                        ApplyLayoutMode("editor");
                        break;
                    case "audio":
                        OpenAudioDeck();
                        break;
                    case "jiggler":
                        OpenStellarJiggler();
                        break;
                    case "purge":
                    case "maintenance":
                        OpenForceDeleter();
                        break;
                    case "netclean":
                        OpenStellarVisor(openNetworkCleanup: true);
                        break;
                    case "translator":
                    case "translate":
                    case "lexicon":
                        OpenUniTranslator();
                        break;
                    case "viewer":
                    case "preview":
                    case "inspector":
                        OpenStellarViewer();
                        break;
                    case "notes":
                    case "journal":
                        OpenStellarNotes();
                        break;
                    case "snooper":
                        OpenStellarSnooper();
                        break;
                    case "visor":
                    case "sweeper":
                        OpenStellarVisor();
                        break;
                    case "ports":
                        OpenStellarVisor(openPortRadar: true);
                        break;
                    case "capture":
                    case "snapshot":
                        OpenSnapshotBay("snap");
                        break;
                    case "alchemy":
                        OpenAlchemyBay();
                        break;
                    case "prism":
                    case "cipher":
                        OpenPrismBay();
                        break;
                    case "glyphs":
                    case "charmap":
                    case "kaomoji":
                        OpenGlyphsBay();
                        break;
                    case "holodeck":
                        OpenHolodeck();
                        break;
                    case "color":
                    case "palette":
                        OpenSnapshotBay("color");
                        break;
                    case "routines":
                    case "scenes":
                        OpenRoutinesBay();
                        break;
                    case "impact":
                        ApplyLayoutMode("impact");
                        break;
                    case "settings":
                        OpenSettingsStudio();
                        break;
                    case "explorer":
                        ApplyLayoutMode("explorer");
                        break;
                    case "split":
                        ApplyLayoutMode("split");
                        break;
                    case "clipboard":
                        _summonClipboard();
                        break;
                    case "apps":
                    case "start":
                        _summonStartMenu(null);
                        break;
                }
                UpdateStatusBar($"✦ Opened {bay} bay");
                return;
            }

            if (uri.StartsWith("mship://open/", StringComparison.OrdinalIgnoreCase))
            {
                var path = Uri.UnescapeDataString(uri[13..]).Trim();
                if (Directory.Exists(path))
                {
                    OpenDirectoryInExplorer(path);
                    UpdateStatusBar($"📁 Explorer -> {path}");
                }
                else if (File.Exists(path))
                {
                    OpenFileInEditor(path);
                    UpdateStatusBar($"⚒ Forge -> {Path.GetFileName(path)}");
                }
                return;
            }

            if (uri.StartsWith("mship://snoop/", StringComparison.OrdinalIgnoreCase))
            {
                var path = Uri.UnescapeDataString(uri[14..]).Trim();
                OpenStellarSnooper(Directory.Exists(path) ? path : null, mapTree: false);
                UpdateStatusBar($"🔍 Snooping {path}");
                return;
            }

            if (uri.StartsWith("mship://forge/", StringComparison.OrdinalIgnoreCase))
            {
                var path = Uri.UnescapeDataString(uri[14..]).Trim();
                if (Directory.Exists(path))
                    OpenFolderInForge(path);
                else if (File.Exists(path))
                    OpenFileInEditor(path);
                return;
            }

            if (uri.StartsWith("mship://viewer/", StringComparison.OrdinalIgnoreCase))
            {
                var path = Uri.UnescapeDataString(uri[15..]).Trim();
                if (File.Exists(path))
                    OpenStellarViewer(path);
                else
                    OpenStellarViewer();
                return;
            }

            if (uri.StartsWith("file://", StringComparison.OrdinalIgnoreCase) && Uri.TryCreate(uri, UriKind.Absolute, out var fileUri))
            {
                var localPath = fileUri.LocalPath;
                if (Directory.Exists(localPath))
                    OpenDirectoryInExplorer(localPath);
                else if (File.Exists(localPath))
                    OpenFileInEditor(localPath);
                return;
            }

            if (uri.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                uri.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
            {
                Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
                UpdateStatusBar($"🌐 Opened {uri}");
            }
        }
        catch { }
    }

    private void CloseTerminalTab(TabItem tab)
    {
        if (tab.Tag is CozyGlassTerminalControl cozy)
        {
            try { cozy.Dispose(); } catch { }
        }
        else if (tab.Tag is EasyTerminalControl ctrl)
        {
            try { ctrl.ConPTYTerm?.StopExternalTermOnly(); } catch { }
            try { ctrl.DisconnectConPTYTerm(); } catch { }
        }
        TerminalTabs.Items.Remove(tab);
        UpdateStatusBar();
        Dispatcher.BeginInvoke(SyncCrtOverlay);
    }

    private void TerminalTabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (TerminalTabs.SelectedItem is TabItem { Tag: CozyGlassTerminalControl cozy })
            Dispatcher.BeginInvoke(cozy.FocusTerminal);
        Dispatcher.BeginInvoke(SyncCrtOverlay);
    }

    private void OnThemeChanged(object? sender, ThemeDefinition theme)
    {
        Dispatcher.Invoke(() =>
        {
            ApplyAppearanceLive(_appearance);
            _holodeck?.ApplyTheme(theme);
            UpdateStatusBar();
        });
    }

    private void UpdateStatusBar(string? transientNote = null)
    {
        if (!string.IsNullOrWhiteSpace(transientNote))
        {
            TxtStatusLeft.Text = $"☆ {_themes.ActiveTheme.Name}  •  {transientNote}";
            _transientStatusTimer.Stop();
            _transientStatusTimer.Start();
            return;
        }

        int tabs = TerminalTabs.Items.Count;
        string tabText = tabs == 1 ? "1 tab" : $"{tabs} tabs";
        TxtStatusLeft.Text = $"☆ {_themes.ActiveTheme.Name}  •  {tabText}";
    }

    private void UpdateStatusClock()
    {
        var now = DateTime.Now;
        var fmt = _appearance.StatusClock24h ? "ddd, MMM d  •  HH:mm" : "ddd, MMM d  •  h:mm tt";
        var formatted = now.ToString(fmt);
        if (formatted != _lastClockText)
        {
            _lastClockText = formatted;
            TxtStatusClock.Text = formatted;
        }
    }

    private void TxtStatusLeft_Click(object sender, MouseButtonEventArgs e) => OpenSettingsStudio();

    private void TxtStatusClock_Click(object sender, MouseButtonEventArgs e) => ToggleStatusClock24h();

    private void MenuClockToggle24h_Click(object sender, RoutedEventArgs e) => ToggleStatusClock24h();

    private void ToggleStatusClock24h()
    {
        _appearance.StatusClock24h = !_appearance.StatusClock24h;
        DeckCustomizationStore.SaveAppearance(_db, _appearance);
        _lastClockText = "";
        UpdateStatusClock();
        _settingsView?.LoadAllFields();
        UpdateStatusBar(_appearance.StatusClock24h ? "Clock: 24-hour format" : "Clock: 12-hour format");
    }

    private void TerminalPanel_SizeChanged(object sender, SizeChangedEventArgs e) => SyncCrtOverlay();

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
            SnapToMonitor(Math.Max(0, _selectedMonitorIndex));
        else if (e.LeftButton == MouseButtonState.Pressed)
            DragMove();
    }

    public void OpenSettingsStudio()
    {
        ShowAndFocus();
        ApplyLayoutMode("settings");
    }

    private void BtnModeSplit_Click(object sender, RoutedEventArgs e) => ApplyLayoutMode("split");
    private void BtnModeExplorer_Click(object sender, RoutedEventArgs e) => ApplyLayoutMode("explorer");
    private void BtnModeTerminal_Click(object sender, RoutedEventArgs e) => ApplyLayoutMode("terminal");
    private void BtnBays_Click(object sender, RoutedEventArgs e) => BaysPopup.IsOpen = !BaysPopup.IsOpen;
    private void BtnBayNotes_Click(object sender, RoutedEventArgs e) { BaysPopup.IsOpen = false; ApplyLayoutMode("notes"); }
    private void BtnBaySnooper_Click(object sender, RoutedEventArgs e) { BaysPopup.IsOpen = false; ApplyLayoutMode("snooper"); }
    private void BtnBayVisor_Click(object sender, RoutedEventArgs e) { BaysPopup.IsOpen = false; ApplyLayoutMode("visor"); }
    private void BtnBayAudio_Click(object sender, RoutedEventArgs e) { BaysPopup.IsOpen = false; ApplyLayoutMode("audio"); }
    private void BtnBayJiggler_Click(object sender, RoutedEventArgs e) { BaysPopup.IsOpen = false; ApplyLayoutMode("jiggler"); }
    private void BtnBayPurge_Click(object sender, RoutedEventArgs e) { BaysPopup.IsOpen = false; ApplyLayoutMode("purge"); }
    private void BtnBayTranslator_Click(object sender, RoutedEventArgs e) { BaysPopup.IsOpen = false; ApplyLayoutMode("translator"); }
    private void BtnBayViewer_Click(object sender, RoutedEventArgs e) { BaysPopup.IsOpen = false; ApplyLayoutMode("viewer"); }
    private void BtnBayCapture_Click(object sender, RoutedEventArgs e) { BaysPopup.IsOpen = false; OpenSnapshotBay("snap"); }
    private void BtnBayAlchemy_Click(object sender, RoutedEventArgs e) { BaysPopup.IsOpen = false; OpenAlchemyBay(); }
    private void BtnBayPrism_Click(object sender, RoutedEventArgs e) { BaysPopup.IsOpen = false; OpenPrismBay(); }
    private void BtnBayGlyphs_Click(object sender, RoutedEventArgs e) { BaysPopup.IsOpen = false; OpenGlyphsBay(); }
    private void BtnBayRoutines_Click(object sender, RoutedEventArgs e) { BaysPopup.IsOpen = false; OpenRoutinesBay(); }
    private void BtnBayImpact_Click(object sender, RoutedEventArgs e) { BaysPopup.IsOpen = false; ApplyLayoutMode("impact"); }

    private void OnJigglerStatusChanged(object? sender, JigglerStatusSnapshot snap)
    {
        Dispatcher.BeginInvoke(() => RenderJigglerPill(snap));
    }

    private void RenderJigglerPill(JigglerStatusSnapshot snap)
    {
        if (!snap.IsEngaged)
        {
            if (JigglerPillBorder.Visibility != Visibility.Collapsed)
                JigglerPillBorder.Visibility = Visibility.Collapsed;
            return;
        }

        if (JigglerPillBorder.Visibility != Visibility.Visible)
            JigglerPillBorder.Visibility = Visibility.Visible;

        string label = snap.IsPulsing ? "Pulsing" : (snap.IsGuardActive ? "Active" : $"Awake {snap.RemainingSeconds}s");
        if (TxtJigglerPillText.Text != label)
            TxtJigglerPillText.Text = label;

        var brushKey = (snap.IsPulsing || snap.IsGuardActive) ? "BrushWarmAlert" : "BrushSuccess";
        var brush = (System.Windows.Media.Brush)Application.Current.Resources[brushKey];
        TxtJigglerPillDot.Foreground = brush;
        JigglerPillBorder.BorderBrush = brush;
    }

    private void JigglerPill_Click(object sender, MouseButtonEventArgs e) => OpenStellarJiggler();

    private void JigglerPill_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton is MouseButton.Right or MouseButton.Middle)
        {
            _jiggler.Stop();
            UpdateStatusBar("🖱️ Jiggler disengaged");
            e.Handled = true;
        }
    }
    private void BtnModeEditor_Click(object sender, RoutedEventArgs e) => ApplyLayoutMode("editor");
    private void BtnModeSettings_Click(object sender, RoutedEventArgs e) => ApplyLayoutMode("settings");
    private void BtnEditSidebar_Click(object sender, RoutedEventArgs e) => ApplyLayoutMode("settings");
    private void BtnToggleDual_Click(object sender, RoutedEventArgs e) => ApplyDualPane(!DeckExplorer.IsDualPane);

    private void BtnQuickAddDock_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "Pin Workspace Folder to Sidebar" };
        if (dlg.ShowDialog() != true) return;
        var path = dlg.FolderName;
        var name = Path.GetFileName(path.TrimEnd('\\')) is { Length: > 0 } leaf ? leaf.ToLowerInvariant() : "workspace";
        var projects = WorkspaceDataLoader.LoadDockedProjects();
        projects.RemoveAll(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        projects.Add(new DockProject { Name = name, Path = path, Description = "" });
        WorkspaceDataLoader.SaveDockedProjects(projects);
        LoadDockedProjects();
    }

    private void CustomShortcut_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: SidebarShortcut sc }) return;
        var target = MothershipPaths.ExpandTokens(sc.Target);
        var args = MothershipPaths.ExpandTokens(sc.Args);

        switch (sc.Kind.ToLowerInvariant())
        {
            case "folder":
                OpenDirectoryInExplorer(target);
                break;
            case "exe":
            case "url":
                try { Process.Start(new ProcessStartInfo(target, args) { UseShellExecute = true }); } catch { }
                break;
            case "python":
                if (_layoutMode is "explorer" or "settings") ApplyLayoutMode("split");
                OpenTerminalTab(TerminalProfileKind.PowerShell7, MothershipPaths.Root, $"Py {sc.Label}", $"python '{target.Replace("'", "''")}' {args}".Trim());
                break;
            case "ps51":
                if (_layoutMode is "explorer" or "settings") ApplyLayoutMode("split");
                OpenTerminalTab(TerminalProfileKind.PowerShell51, DeckExplorer.CurrentDirectory, $"PS5.1 {sc.Label}", target);
                break;
            default:
                if (_layoutMode is "explorer" or "settings") ApplyLayoutMode("split");
                OpenTerminalTab(TerminalProfileKind.PowerShell7, DeckExplorer.CurrentDirectory, $"Ω {sc.Label}", target);
                break;
        }
    }

    private void BtnWidgetToggle_Click(object sender, RoutedEventArgs e) { _widgets.ToggleHud(); RefreshWidgetControls(); }
    private void BtnWidgetDrag_Click(object sender, RoutedEventArgs e) { _widgets.ToggleHudClickThrough(); RefreshWidgetControls(); }
    private void BtnWidgetPin_Click(object sender, RoutedEventArgs e) { _widgets.ToggleHudPinToDesktop(); RefreshWidgetControls(); }
    private void BtnEditWidgetJson_Click(object sender, RoutedEventArgs e) => OpenFileInEditor(_widgets.HudConfigPath);

    private void BtnFocusToggle_Click(object sender, RoutedEventArgs e) { _widgets.ToggleFocusWidget(); RefreshWidgetControls(); }
    private void BtnFocusPlayPause_Click(object sender, RoutedEventArgs e) { _widgets.StartOrPauseFocus(); RefreshWidgetControls(); }
    private void BtnFocusReset_Click(object sender, RoutedEventArgs e) { _widgets.ResetFocus(); RefreshWidgetControls(); }

    private bool IsControllingHolodeckInPill =>
        _lastHolodeckMedia is { IsActive: true } && (_preferHolodeckMediaPill || _lastSystemMedia is not { HasSession: true });

    private void BtnMediaSourceBadge_Click(object sender, RoutedEventArgs e)
    {
        if (_lastHolodeckMedia is { IsActive: true } && _lastSystemMedia is { HasSession: true })
        {
            _preferHolodeckMediaPill = !_preferHolodeckMediaPill;
            RefreshUnifiedMediaPill();
        }
        else if (IsControllingHolodeckInPill)
        {
            OpenHolodeck();
        }
    }

    private void TxtMediaTrack_Click(object sender, MouseButtonEventArgs e)
    {
        if (IsControllingHolodeckInPill)
            OpenHolodeck();
    }

    private void BtnMediaPrev_Click(object sender, RoutedEventArgs e)
    {
        if (IsControllingHolodeckInPill) _holodeck?.PlayPreviousInQueue();
        else _ = _media.PreviousTrackAsync();
    }

    private void BtnMediaPlayPause_Click(object sender, RoutedEventArgs e)
    {
        if (IsControllingHolodeckInPill && _holodeck is not null) _ = _holodeck.TogglePlayPauseAsync();
        else _ = _media.TogglePlayPauseAsync();
    }

    private void BtnMediaNext_Click(object sender, RoutedEventArgs e)
    {
        if (IsControllingHolodeckInPill) _holodeck?.PlayNextInQueue();
        else _ = _media.NextTrackAsync();
    }

    private void BtnMediaStop_Click(object sender, RoutedEventArgs e)
    {
        _holodeck?.StopAndUnload();
    }

    // ------------------------------------------------------------------
    // AUDIO PILL & QUICK-MIXER POPOVER (100% NON-BLOCKING)
    // ------------------------------------------------------------------
    private async Task RefreshAudioPillAsync(bool forceFullPopup = false)
    {
        if (Interlocked.CompareExchange(ref _audioPillInFlight, 1, 0) != 0)
            return;

        try
        {
            bool popupOpen = forceFullPopup || AudioQuickPopup.IsOpen;
            if (popupOpen)
            {
                var snap = await Task.Run(() => _audio.CaptureSnapshot(includeSessions: true));
                await Dispatcher.InvokeAsync(() =>
                {
                    ApplyAudioPillVisuals(snap.MasterVolumePercent, snap.IsMasterMuted, snap.HasMic, snap.IsMicMuted);
                    if (AudioQuickPopup.IsOpen)
                        PopulateAudioQuickPopup(snap);
                }, System.Windows.Threading.DispatcherPriority.Background);
            }
            else
            {
                var quick = await Task.Run(() => _audio.CaptureQuickMasterSnapshot());
                await Dispatcher.InvokeAsync(() =>
                    ApplyAudioPillVisuals(quick.MasterVolumePercent, quick.IsMasterMuted, quick.HasMic, quick.IsMicMuted),
                    System.Windows.Threading.DispatcherPriority.Background);
            }
        }
        catch { }
        finally
        {
            Interlocked.Exchange(ref _audioPillInFlight, 0);
        }
    }

    private void ApplyAudioPillVisuals(int masterVol, bool isMasterMuted, bool hasMic, bool isMicMuted)
    {
        var sig = $"{masterVol}:{isMasterMuted}:{hasMic}:{isMicMuted}";
        if (sig == _lastAudioPillSig)
            return;
        _lastAudioPillSig = sig;

        TxtAudioPillIcon.Text = isMasterMuted ? "🔇" : (masterVol >= 60 ? "🔊" : (masterVol > 0 ? "🔉" : "🔈"));
        TxtAudioPillIcon.Foreground = (System.Windows.Media.Brush)Application.Current.Resources[
            isMasterMuted ? "BrushDestructive" : "BrushAccentPrimary"];
        TxtAudioPillVol.Text = isMasterMuted ? "MUTE" : $"{masterVol}%";
        TxtAudioPillMic.Text = hasMic && isMicMuted ? "• 🎙✕" : "";
    }

    private void PopulateAudioQuickPopup(AudioSnapshot snap)
    {
        _suppressQuickAudioSlider = true;
        SliderQuickMaster.Value = snap.MasterVolumePercent;
        TxtQuickMasterPct.Text = $"{snap.MasterVolumePercent}%";
        _suppressQuickAudioSlider = false;

        BtnQuickMasterMute.Content = snap.IsMasterMuted ? "🔇" : "🔊";
        BtnQuickMicMute.IsEnabled = snap.HasMic;
        BtnQuickMicMute.Content = !snap.HasMic
            ? "🎙 No Microphone Detected"
            : (snap.IsMicMuted ? "🔇 Microphone MUTED (Ctrl+Shift+M)" : "🎙 Microphone Live (Ctrl+Shift+M)");

        var accent = (Style)Resources["AccentButton"];
        var cozy = (Style)Resources["CozyButton"];

        QuickOutputDevicesPanel.Children.Clear();
        foreach (var dev in snap.OutputDevices.Take(5))
        {
            var d = dev;
            var btn = new Button
            {
                Style = d.IsDefault ? accent : cozy,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(8, 4, 8, 4),
                FontSize = 10.5,
                Margin = new Thickness(0, 0, 0, 4),
                Content = d.IsDefault ? $"● {d.FriendlyName}" : $"○ {d.FriendlyName}",
            };
            btn.Click += (_, _) =>
            {
                _ = Task.Run(() => _audio.SwitchDefaultDevice(d.Id)).ContinueWith(_ =>
                    Dispatcher.BeginInvoke(() => _ = RefreshAudioPillAsync(forceFullPopup: true)));
            };
            QuickOutputDevicesPanel.Children.Add(btn);
        }

        QuickAppSessionsPanel.Children.Clear();
        var activeSessions = snap.Sessions.Take(4).ToList();
        TxtQuickAppsHeader.Visibility = activeSessions.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var sess in activeSessions)
        {
            var s = sess;
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
            var pct = new TextBlock
            {
                Text = $"{(int)Math.Round(s.Volume * 100f)}%",
                Width = 34,
                TextAlignment = TextAlignment.Right,
                FontFamily = (System.Windows.Media.FontFamily)Application.Current.Resources["FontMono"],
                FontSize = 10,
                Foreground = (System.Windows.Media.Brush)Application.Current.Resources["BrushTextMuted"],
                VerticalAlignment = VerticalAlignment.Center,
            };
            DockPanel.SetDock(pct, Dock.Right);

            var lbl = new TextBlock
            {
                Text = s.AppName,
                Width = 92,
                FontSize = 10.5,
                Foreground = (System.Windows.Media.Brush)Application.Current.Resources["BrushTextSecondary"],
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0),
            };
            DockPanel.SetDock(lbl, Dock.Left);

            var sl = new Slider
            {
                Minimum = 0,
                Maximum = 100,
                Value = Math.Round(s.Volume * 100f),
                VerticalAlignment = VerticalAlignment.Center,
            };
            sl.ValueChanged += (_, args) =>
            {
                int v = (int)Math.Round(args.NewValue);
                pct.Text = $"{v}%";
                _ = Task.Run(() => _audio.SetSessionVolume(s.ProcessId, s.IsSystemSounds, v));
            };

            row.Children.Add(pct);
            row.Children.Add(lbl);
            row.Children.Add(sl);
            QuickAppSessionsPanel.Children.Add(row);
        }
    }

    private void AudioPill_Click(object sender, MouseButtonEventArgs e)
    {
        AudioQuickPopup.IsOpen = !AudioQuickPopup.IsOpen;
        if (AudioQuickPopup.IsOpen)
            _ = RefreshAudioPillAsync(forceFullPopup: true);
    }

    private void AudioPill_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Middle)
        {
            _ = Task.Run(() => _audio.ToggleMasterMute()).ContinueWith(_ =>
                Dispatcher.BeginInvoke(() => _ = RefreshAudioPillAsync()));
            e.Handled = true;
        }
    }

    private void AudioPill_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        int step = e.Delta > 0 ? 2 : -2;
        _ = Task.Run(() => _audio.StepMasterVolume(step)).ContinueWith(t =>
            Dispatcher.BeginInvoke(() =>
            {
                _ = RefreshAudioPillAsync();
                if (t.IsCompletedSuccessfully)
                    UpdateStatusBar($"🔊 Master Volume: {t.Result}%");
            }));
        e.Handled = true;
    }

    private void SliderQuickMaster_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppressQuickAudioSlider || _audio is null || TxtQuickMasterPct is null) return;
        int val = (int)Math.Round(e.NewValue);
        TxtQuickMasterPct.Text = $"{val}%";
        _ = Task.Run(() => _audio.SetMasterVolume(val, notify: false));
    }

    private void BtnQuickMasterMute_Click(object sender, RoutedEventArgs e)
    {
        _ = Task.Run(() => _audio.ToggleMasterMute()).ContinueWith(_ =>
            Dispatcher.BeginInvoke(() => _ = RefreshAudioPillAsync(forceFullPopup: true)));
    }

    private void BtnQuickMicMute_Click(object sender, RoutedEventArgs e)
    {
        _ = Task.Run(() => _audio.ToggleMicMute()).ContinueWith(_ =>
            Dispatcher.BeginInvoke(() => _ = RefreshAudioPillAsync(forceFullPopup: true)));
    }

    private void BtnOpenFullAudioDeck_Click(object sender, RoutedEventArgs e)
    {
        AudioQuickPopup.IsOpen = false;
        OpenAudioDeck();
    }

    private void BtnLauncher_Click(object sender, RoutedEventArgs e) => _summonLauncher();
    private void BtnClipboardVault_Click(object sender, RoutedEventArgs e) => _summonClipboard();
    private void BtnStartPill_Click(object sender, RoutedEventArgs e)
    {
        var anchor = BtnStartPill.PointToScreen(new Point(0, BtnStartPill.ActualHeight));
        _summonStartMenu(anchor);
    }
    private void BtnFloatingStartPillToggle_Click(object sender, RoutedEventArgs e)
    {
        _toggleFloatingStartPill();
        RefreshWidgetControls();
    }
    private void BtnMinimize_Click(object sender, RoutedEventArgs e) => Hide();
    private void BtnHide_Click(object sender, RoutedEventArgs e) => Hide();
    private void BtnDock_Click(object sender, RoutedEventArgs e) => SnapToMonitor(Math.Max(0, _selectedMonitorIndex));

    private void BtnNewPs7_Click(object sender, RoutedEventArgs e) => OpenTerminalTab(TerminalProfileKind.PowerShell7, DeckExplorer.CurrentDirectory, "Ω PS7");
    private void BtnNewPs51_Click(object sender, RoutedEventArgs e) => OpenTerminalTab(TerminalProfileKind.PowerShell51, DeckExplorer.CurrentDirectory, "PS 5.1");
    private void BtnNewPy_Click(object sender, RoutedEventArgs e) => OpenTerminalTab(TerminalProfileKind.Python, DeckExplorer.CurrentDirectory, "Python");
    private void BtnNewCmd_Click(object sender, RoutedEventArgs e) => OpenTerminalTab(TerminalProfileKind.Cmd, DeckExplorer.CurrentDirectory, "CMD");

    private void DockProject_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: DockProject proj })
        {
            OpenDirectoryInExplorer(proj.Path);
            SyncActiveTerminalToDirectory(proj.Path);
        }
    }

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        _sessionSaveTimer.Stop();
        SaveWorkspaceSessionNow(asyncWrite: false);
        if (!_allowClose)
        {
            e.Cancel = true;
            Hide();
            return;
        }

        _themes.ThemeChanged -= OnThemeChanged;
        _jiggler.StatusChanged -= OnJigglerStatusChanged;
        _audioPillTimer.Stop();
        _clockTimer.Stop();
        _transientStatusTimer.Stop();
        _hotkey?.Dispose();
        _clipboardHotkey?.Dispose();
        _micMuteHotkey?.Dispose();
        try { _media.Dispose(); } catch { }
        try { _audioView?.Dispose(); } catch { }
        try { _jigglerView?.Dispose(); } catch { }
        try { _notesView?.Dispose(); } catch { }
        try { _snooperView?.Dispose(); } catch { }
        try { _visorView?.Dispose(); } catch { }
        try { _viewerView?.Dispose(); } catch { }
        try { _holodeckPopout?.CloseForDock(); } catch { }
        try { _holodeck?.Dispose(); } catch { }
        try { _quickLookWindow?.Close(); } catch { }
        try { _snapHook.Dispose(); } catch { }
        try { _snapOverlay?.Close(); } catch { }
        try { _crtOverlay?.Close(); } catch { }

        foreach (var item in TerminalTabs.Items.OfType<TabItem>().ToList())
            CloseTerminalTab(item);
    }
}
