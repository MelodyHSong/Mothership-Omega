using System.Drawing;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Hardcodet.Wpf.TaskbarNotification;
using Mothership.Audio;
using Mothership.Capture;
using Mothership.Core;
using Mothership.Editor;
using Mothership.Explorer;
using Mothership.Jiggler;
using Mothership.Maintenance;
using Mothership.Notes;
using Mothership.PowerShell;
using Mothership.Search;
using Mothership.Snooper;
using Mothership.Telemetry;
using Mothership.Translator;
using Mothership.Viewer;
using Mothership.Visor;
using Mothership.Widgets;
using Mothership.Win32;

namespace Mothership.App;

public partial class App : Application
{
    private SingleInstanceService? _ipc;
    private MothershipDatabase? _db;
    private ThemeService? _themes;
    private PowerShellRouter? _psRouter;
    private FileSearchService? _fileSearch;
    private SystemTelemetryService? _telemetry;
    private WidgetHostService? _widgets;
    private ClipboardHistoryService? _clipboard;
    private AudioControlService? _audio;
    private StellarJigglerService? _jiggler;
    private LauncherCatalog? _catalog;
    private MainWindow? _mainWindow;
    private LauncherWindow? _launcherWindow;
    private ClipboardVaultWindow? _clipboardWindow;
    private StartMenuWindow? _startMenuWindow;
    private FloatingStartPillWindow? _floatingStartPill;
    private TaskbarIcon? _trayIcon;
    private Icon? _trayDrawingIcon;
    private Icon? _windowSmallIcon;
    private Icon? _windowBigIcon;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += (_, args) =>
        {
            LogCrash("DispatcherUnhandledException", args.Exception);
            MessageBox.Show($"Møthership Ω encountered an error:\n\n{args.Exception.Message}\n\nDetails logged to:\n{MothershipPaths.LogPath}",
                "Møthership Ω", MessageBoxButton.OK, MessageBoxImage.Error);
            args.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception ex)
                LogCrash("AppDomainUnhandledException", ex);
        };

        var isSmokeTest = e.Args.Any(a => a.Equals("--smoke-test", StringComparison.OrdinalIgnoreCase));
        if (isSmokeTest)
        {
            await RunSmokeTestAndExitAsync();
            return;
        }

        _ipc = new SingleInstanceService();
        if (!_ipc.TryAcquirePrimary())
        {
            string cmd = "activate";
            if (e.Args.Any(a => a.Equals("--launcher", StringComparison.OrdinalIgnoreCase)))
                cmd = "launcher";
            else if (e.Args.Any(a => a.Equals("--notes", StringComparison.OrdinalIgnoreCase) || a.Equals("--journal", StringComparison.OrdinalIgnoreCase)))
                cmd = "notes";
            else if (e.Args.Any(a => a.Equals("--snooper", StringComparison.OrdinalIgnoreCase)))
                cmd = "snooper";
            else if (e.Args.Any(a => a.Equals("--visor", StringComparison.OrdinalIgnoreCase) || a.Equals("--sweeper", StringComparison.OrdinalIgnoreCase)))
                cmd = "visor";
            else if (e.Args.Any(a => a.Equals("--audio", StringComparison.OrdinalIgnoreCase)))
                cmd = "audio";
            else if (e.Args.Any(a => a.Equals("--jiggler", StringComparison.OrdinalIgnoreCase)))
                cmd = "jiggler";
            else if (e.Args.Any(a => a.Equals("--purge", StringComparison.OrdinalIgnoreCase) || a.Equals("--maintenance", StringComparison.OrdinalIgnoreCase)))
                cmd = "purge";
            else if (e.Args.Any(a => a.Equals("--net-clean", StringComparison.OrdinalIgnoreCase)))
                cmd = "net-clean";
            else if (e.Args.Any(a => a.Equals("--translator", StringComparison.OrdinalIgnoreCase) || a.Equals("--translate", StringComparison.OrdinalIgnoreCase) || a.Equals("--lexicon", StringComparison.OrdinalIgnoreCase)))
                cmd = "translator";
            else if (e.Args.Any(a => a.Equals("--viewer", StringComparison.OrdinalIgnoreCase) || a.Equals("--preview", StringComparison.OrdinalIgnoreCase) || a.Equals("--inspector", StringComparison.OrdinalIgnoreCase)))
            {
                var fileArg = e.Args.FirstOrDefault(a => !a.StartsWith('-') && File.Exists(a));
                cmd = fileArg is not null ? $"viewer:{Path.GetFullPath(fileArg)}" : "viewer";
            }
            else if (e.Args.Any(a => a.Equals("--capture", StringComparison.OrdinalIgnoreCase) || a.Equals("--snapshot", StringComparison.OrdinalIgnoreCase)))
                cmd = "capture";
            else if (e.Args.Any(a => a.Equals("--alchemy", StringComparison.OrdinalIgnoreCase)))
                cmd = "alchemy";
            else if (e.Args.Any(a => a.Equals("--prism", StringComparison.OrdinalIgnoreCase) || a.Equals("--cipher", StringComparison.OrdinalIgnoreCase)))
                cmd = "prism";
            else if (e.Args.Any(a => a.Equals("--glyphs", StringComparison.OrdinalIgnoreCase) || a.Equals("--charmap", StringComparison.OrdinalIgnoreCase) || a.Equals("--kaomoji", StringComparison.OrdinalIgnoreCase)))
                cmd = "glyphs";
            else if (e.Args.Any(a => a.Equals("--color", StringComparison.OrdinalIgnoreCase) || a.Equals("--palette", StringComparison.OrdinalIgnoreCase)))
                cmd = "color";
            else if (e.Args.Any(a => a.Equals("--eyedropper", StringComparison.OrdinalIgnoreCase)))
                cmd = "eyedropper";
            else if (e.Args.Any(a => a.Equals("--routines", StringComparison.OrdinalIgnoreCase) || a.Equals("--scenes", StringComparison.OrdinalIgnoreCase)))
                cmd = "routines";
            else if (e.Args.Any(a => a.Equals("--ports", StringComparison.OrdinalIgnoreCase)))
                cmd = "ports";
            else if (e.Args.Any(a => a.Equals("--onboarding", StringComparison.OrdinalIgnoreCase)))
                cmd = "onboarding";
            else if (e.Args.Any(a => a.Equals("--forge", StringComparison.OrdinalIgnoreCase)))
                cmd = "forge";
            else if (e.Args.Any(a => a.Equals("--clipboard", StringComparison.OrdinalIgnoreCase)))
                cmd = "clipboard";
            else if (e.Args.Any(a => a.Equals("--start", StringComparison.OrdinalIgnoreCase)))
                cmd = "start";
            else if (e.Args.Any(a => a.Equals("--exit", StringComparison.OrdinalIgnoreCase) || a.Equals("--quit", StringComparison.OrdinalIgnoreCase)))
                cmd = "exit";
            else if (e.Args.FirstOrDefault(a => !a.StartsWith('-')) is { Length: > 0 } argPath)
            {
                if (File.Exists(argPath))
                    cmd = $"open-file:{Path.GetFullPath(argPath)}";
                else if (Directory.Exists(argPath))
                    cmd = $"open-dir:{Path.GetFullPath(argPath)}";
            }

            await SingleInstanceService.SendCommandToPrimaryAsync(cmd);
            Shutdown(0);
            return;
        }

        _db = new MothershipDatabase();
        var savedTheme = _db.GetSetting("theme", "bioluminescent-dusk");
        var appearance = DeckCustomizationStore.LoadAppearance(_db);
        _themes = new ThemeService(MothershipPaths.ThemesDir, savedTheme);
        ThemeResourceManager.Apply(_themes.ActiveTheme, appearance);

        _psRouter = new PowerShellRouter();
        _fileSearch = new FileSearchService();
        _telemetry = new SystemTelemetryService();
        _widgets = new WidgetHostService(_telemetry);
        _clipboard = new ClipboardHistoryService(_db);
        _audio = new AudioControlService(_db);
        _jiggler = new StellarJigglerService(_db);

        _catalog = new LauncherCatalog(
            _themes,
            _db,
            _fileSearch,
            (kind, dir, title) =>
            {
                Dispatcher.Invoke(() =>
                {
                    _mainWindow?.ShowAndFocus();
                    _mainWindow?.OpenTerminalTab(kind, dir, title);
                });
            },
            dir =>
            {
                Dispatcher.Invoke(() => _mainWindow?.OpenDirectoryInExplorer(dir));
            },
            notePath =>
            {
                Dispatcher.Invoke(() => _mainWindow?.OpenStellarNotes(notePath));
            },
            (dir, mapTree) =>
            {
                Dispatcher.Invoke(() => _mainWindow?.OpenStellarSnooper(dir, mapTree));
            },
            () =>
            {
                Dispatcher.Invoke(() => _mainWindow?.OpenStellarVisor());
            },
            () =>
            {
                Dispatcher.Invoke(() => _clipboardWindow?.Summon());
            },
            _clipboard,
            () =>
            {
                Dispatcher.Invoke(() => _mainWindow?.OpenAudioDeck());
            },
            _audio,
            () =>
            {
                Dispatcher.Invoke(() => _mainWindow?.OpenStellarJiggler());
            },
            _jiggler,
            () =>
            {
                Dispatcher.Invoke(() => _mainWindow?.OpenForceDeleter());
            },
            () =>
            {
                Dispatcher.Invoke(() => _mainWindow?.OpenStellarVisor(openNetworkCleanup: true));
            },
            () =>
            {
                Dispatcher.Invoke(() => _mainWindow?.OpenUniTranslator());
            },
            () =>
            {
                Dispatcher.Invoke(() => _mainWindow?.OpenStellarViewer());
            },
            cmd =>
            {
                Dispatcher.Invoke(() => _mainWindow?.RunCommandInDeckTerminal(cmd));
            },
            (mode, snip, eye) =>
            {
                Dispatcher.Invoke(() => _mainWindow?.OpenSnapshotBay(mode, snip, eye));
            },
            () =>
            {
                Dispatcher.Invoke(() => _mainWindow?.OpenRoutinesBay());
            },
            routine =>
            {
                Dispatcher.Invoke(() => _mainWindow?.ExecuteWorkspaceRoutine(routine));
            },
            () =>
            {
                Dispatcher.Invoke(() => _mainWindow?.OpenStellarVisor(openPortRadar: true));
            },
            () =>
            {
                Dispatcher.Invoke(() => _mainWindow?.OpenHolodeck());
            },
            () =>
            {
                Dispatcher.Invoke(() => _mainWindow?.OpenAlchemyBay());
            },
            () =>
            {
                Dispatcher.Invoke(() => _mainWindow?.OpenPrismBay());
            },
            () =>
            {
                Dispatcher.Invoke(() => _mainWindow?.OpenGlyphsBay());
            });

        _ = _catalog.PreloadWindowsAppsAsync();
        _ = _fileSearch.WarmupIndexAsync();

        _launcherWindow = new LauncherWindow(_catalog);
        _clipboardWindow = new ClipboardVaultWindow(
            _clipboard,
            text => Dispatcher.Invoke(() => _mainWindow?.PasteTextToActiveTerminal(text)),
            text => Dispatcher.Invoke(() => _mainWindow?.InsertTextInForge(text)));
        _startMenuWindow = new StartMenuWindow(
            _db,
            () => Dispatcher.Invoke(() => _mainWindow?.OpenSettingsStudio()),
            () => Dispatcher.Invoke(() => _mainWindow?.OpenDirectoryInExplorer(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile))),
            () => Dispatcher.Invoke(() => _clipboardWindow?.Summon()),
            () => Dispatcher.Invoke(() => _mainWindow?.OpenAudioDeck()));
        _ = _startMenuWindow.PreloadAsync();

        _floatingStartPill = new FloatingStartPillWindow(
            _db,
            _audio,
            anchor => Dispatcher.Invoke(() => _startMenuWindow?.Summon(anchor)),
            () => Dispatcher.Invoke(() => _mainWindow?.OpenAudioDeck()));

        _mainWindow = new MainWindow(
            _themes,
            _db,
            _psRouter,
            _telemetry,
            _widgets,
            _clipboard,
            _audio,
            _jiggler,
            appearance,
            () => _launcherWindow.Summon(),
            () => _clipboardWindow.Summon(),
            anchor => _startMenuWindow.Summon(anchor),
            ToggleFloatingStartPill,
            () => _floatingStartPill?.IsVisible == true);

        _ipc.CommandReceived += (_, cmd) =>
        {
            Dispatcher.Invoke(() =>
            {
                if (cmd.Equals("launcher", StringComparison.OrdinalIgnoreCase))
                    _launcherWindow.Summon();
                else if (cmd.Equals("clipboard", StringComparison.OrdinalIgnoreCase))
                    _clipboardWindow.Summon();
                else if (cmd.Equals("start", StringComparison.OrdinalIgnoreCase))
                    _startMenuWindow.Summon();
                else if (cmd.Equals("notes", StringComparison.OrdinalIgnoreCase))
                    _mainWindow.OpenStellarNotes();
                else if (cmd.Equals("snooper", StringComparison.OrdinalIgnoreCase))
                    _mainWindow.OpenStellarSnooper();
                else if (cmd.Equals("visor", StringComparison.OrdinalIgnoreCase))
                    _mainWindow.OpenStellarVisor();
                else if (cmd.Equals("audio", StringComparison.OrdinalIgnoreCase))
                    _mainWindow.OpenAudioDeck();
                else if (cmd.Equals("jiggler", StringComparison.OrdinalIgnoreCase))
                    _mainWindow.OpenStellarJiggler();
                else if (cmd.Equals("purge", StringComparison.OrdinalIgnoreCase))
                    _mainWindow.OpenForceDeleter();
                else if (cmd.Equals("net-clean", StringComparison.OrdinalIgnoreCase))
                    _mainWindow.OpenStellarVisor(openNetworkCleanup: true);
                else if (cmd.Equals("translator", StringComparison.OrdinalIgnoreCase))
                    _mainWindow.OpenUniTranslator();
                else if (cmd.Equals("viewer", StringComparison.OrdinalIgnoreCase))
                    _mainWindow.OpenStellarViewer();
                else if (cmd.StartsWith("viewer:", StringComparison.OrdinalIgnoreCase))
                    _mainWindow.OpenStellarViewer(cmd["viewer:".Length..]);
                else if (cmd.Equals("capture", StringComparison.OrdinalIgnoreCase))
                    _mainWindow.OpenSnapshotBay("snap");
                else if (cmd.Equals("alchemy", StringComparison.OrdinalIgnoreCase))
                    _mainWindow.OpenAlchemyBay();
                else if (cmd.Equals("prism", StringComparison.OrdinalIgnoreCase))
                    _mainWindow.OpenPrismBay();
                else if (cmd.Equals("glyphs", StringComparison.OrdinalIgnoreCase))
                    _mainWindow.OpenGlyphsBay();
                else if (cmd.Equals("color", StringComparison.OrdinalIgnoreCase))
                    _mainWindow.OpenSnapshotBay("color");
                else if (cmd.Equals("eyedropper", StringComparison.OrdinalIgnoreCase))
                    _mainWindow.OpenSnapshotBay("color", triggerEyedropper: true);
                else if (cmd.Equals("routines", StringComparison.OrdinalIgnoreCase))
                    _mainWindow.OpenRoutinesBay();
                else if (cmd.Equals("ports", StringComparison.OrdinalIgnoreCase))
                    _mainWindow.OpenStellarVisor(openPortRadar: true);
                else if (cmd.Equals("onboarding", StringComparison.OrdinalIgnoreCase))
                    _mainWindow.ShowOnboardingWizard();
                else if (cmd.Equals("exit", StringComparison.OrdinalIgnoreCase))
                    ExitApplication();
                else if (cmd.Equals("forge", StringComparison.OrdinalIgnoreCase))
                    _mainWindow.OpenFolderInForge(MothershipPaths.Root);
                else if (cmd.StartsWith("open-file:", StringComparison.OrdinalIgnoreCase))
                    _mainWindow.OpenFileInEditor(cmd["open-file:".Length..]);
                else if (cmd.StartsWith("open-dir:", StringComparison.OrdinalIgnoreCase))
                    _mainWindow.OpenDirectoryInExplorer(cmd["open-dir:".Length..]);
                else
                    _mainWindow.ShowAndFocus();
            });
        };

        SetupTrayIcon();
        _mainWindow.Show();
        _widgets.ApplyOnStartupIfEnabled();
        _jiggler.ApplyAutoEngageOnStartup();
        if (_db.GetSetting("floating_start_pill_enabled", "false").Equals("true", StringComparison.OrdinalIgnoreCase))
            _floatingStartPill.Show();

        // First-Run 3-Step Cozy Onboarding on genuinely brand-new installs (never interrupts existing users)
        if (string.IsNullOrEmpty(_db.GetSetting("onboarding_completed", "")) &&
            string.IsNullOrEmpty(_db.GetSetting("appearance_json", "")) &&
            e.Args.Length == 0)
        {
            _mainWindow.ShowOnboardingWizard();
        }

        // If launched directly with a Bay flag or file/folder argument
        if (e.Args.Any(a => a.Equals("--notes", StringComparison.OrdinalIgnoreCase) || a.Equals("--journal", StringComparison.OrdinalIgnoreCase)))
            _mainWindow.OpenStellarNotes();
        else if (e.Args.Any(a => a.Equals("--snooper", StringComparison.OrdinalIgnoreCase)))
            _mainWindow.OpenStellarSnooper(MothershipPaths.Root, mapTree: false);
        else if (e.Args.Any(a => a.Equals("--visor", StringComparison.OrdinalIgnoreCase) || a.Equals("--sweeper", StringComparison.OrdinalIgnoreCase)))
            _mainWindow.OpenStellarVisor();
        else if (e.Args.Any(a => a.Equals("--audio", StringComparison.OrdinalIgnoreCase)))
            _mainWindow.OpenAudioDeck();
        else if (e.Args.Any(a => a.Equals("--jiggler", StringComparison.OrdinalIgnoreCase)))
            _mainWindow.OpenStellarJiggler();
        else if (e.Args.Any(a => a.Equals("--purge", StringComparison.OrdinalIgnoreCase) || a.Equals("--maintenance", StringComparison.OrdinalIgnoreCase)))
            _mainWindow.OpenForceDeleter();
        else if (e.Args.Any(a => a.Equals("--net-clean", StringComparison.OrdinalIgnoreCase)))
            _mainWindow.OpenStellarVisor(openNetworkCleanup: true);
        else if (e.Args.Any(a => a.Equals("--translator", StringComparison.OrdinalIgnoreCase) || a.Equals("--translate", StringComparison.OrdinalIgnoreCase) || a.Equals("--lexicon", StringComparison.OrdinalIgnoreCase)))
            _mainWindow.OpenUniTranslator();
        else if (e.Args.Any(a => a.Equals("--viewer", StringComparison.OrdinalIgnoreCase) || a.Equals("--preview", StringComparison.OrdinalIgnoreCase) || a.Equals("--inspector", StringComparison.OrdinalIgnoreCase)))
        {
            var fileArg = e.Args.FirstOrDefault(a => !a.StartsWith('-') && File.Exists(a));
            _mainWindow.OpenStellarViewer(fileArg is not null ? Path.GetFullPath(fileArg) : null);
        }
        else if (e.Args.Any(a => a.Equals("--capture", StringComparison.OrdinalIgnoreCase) || a.Equals("--snapshot", StringComparison.OrdinalIgnoreCase)))
            _mainWindow.OpenSnapshotBay("snap");
        else if (e.Args.Any(a => a.Equals("--alchemy", StringComparison.OrdinalIgnoreCase)))
            _mainWindow.OpenAlchemyBay();
        else if (e.Args.Any(a => a.Equals("--prism", StringComparison.OrdinalIgnoreCase) || a.Equals("--cipher", StringComparison.OrdinalIgnoreCase)))
            _mainWindow.OpenPrismBay();
        else if (e.Args.Any(a => a.Equals("--glyphs", StringComparison.OrdinalIgnoreCase) || a.Equals("--charmap", StringComparison.OrdinalIgnoreCase) || a.Equals("--kaomoji", StringComparison.OrdinalIgnoreCase)))
            _mainWindow.OpenGlyphsBay();
        else if (e.Args.Any(a => a.Equals("--color", StringComparison.OrdinalIgnoreCase) || a.Equals("--palette", StringComparison.OrdinalIgnoreCase)))
            _mainWindow.OpenSnapshotBay("color");
        else if (e.Args.Any(a => a.Equals("--eyedropper", StringComparison.OrdinalIgnoreCase)))
            _mainWindow.OpenSnapshotBay("color", triggerEyedropper: true);
        else if (e.Args.Any(a => a.Equals("--routines", StringComparison.OrdinalIgnoreCase) || a.Equals("--scenes", StringComparison.OrdinalIgnoreCase)))
            _mainWindow.OpenRoutinesBay();
        else if (e.Args.Any(a => a.Equals("--ports", StringComparison.OrdinalIgnoreCase)))
            _mainWindow.OpenStellarVisor(openPortRadar: true);
        else if (e.Args.Any(a => a.Equals("--onboarding", StringComparison.OrdinalIgnoreCase)))
            _mainWindow.ShowOnboardingWizard();
        else if (e.Args.Any(a => a.Equals("--forge", StringComparison.OrdinalIgnoreCase)))
        {
            _mainWindow.OpenFolderInForge(MothershipPaths.Root);
            var readme = Path.Combine(MothershipPaths.Root, "README.md");
            var boot = Path.Combine(MothershipPaths.Root, "bootstrap.ps1");
            if (File.Exists(readme)) _mainWindow.OpenFileInEditor(readme);
            if (File.Exists(boot)) _mainWindow.OpenFileInEditor(boot);
        }
        else if (e.Args.Any(a => a.Equals("--clipboard", StringComparison.OrdinalIgnoreCase)))
            _clipboardWindow.Summon();
        else if (e.Args.Any(a => a.Equals("--start", StringComparison.OrdinalIgnoreCase)))
            _startMenuWindow.Summon();
        else if (e.Args.Any(a => a.Equals("--settings", StringComparison.OrdinalIgnoreCase)))
            _mainWindow.OpenSettingsStudio();
        else if (e.Args.Any(a => a.Equals("--exit", StringComparison.OrdinalIgnoreCase) || a.Equals("--quit", StringComparison.OrdinalIgnoreCase)))
            ExitApplication();
        else if (e.Args.FirstOrDefault(a => !a.StartsWith('-')) is { Length: > 0 } initialPath)
        {
            if (File.Exists(initialPath))
                _mainWindow.OpenFileInEditor(Path.GetFullPath(initialPath));
            else if (Directory.Exists(initialPath))
                _mainWindow.OpenDirectoryInExplorer(Path.GetFullPath(initialPath));
        }
    }

    public static Icon? LoadEmbeddedAppIcon(int width, int height)
    {
        try
        {
            var res = GetResourceStream(new Uri("pack://application:,,,/Assets/app_icon.ico", UriKind.Absolute));
            if (res?.Stream is not null)
            {
                using var s = res.Stream;
                return new Icon(s, width, height);
            }
        }
        catch { }

        var icoPath = Path.Combine(MothershipPaths.AssetsDir, "app_icon.ico");
        if (File.Exists(icoPath))
        {
            try { return new Icon(icoPath, width, height); } catch { }
        }

        try
        {
            if (!string.IsNullOrEmpty(Environment.ProcessPath) && File.Exists(Environment.ProcessPath))
                return Icon.ExtractAssociatedIcon(Environment.ProcessPath);
        }
        catch { }

        return null;
    }

    private void SetupTrayIcon()
    {
        _trayDrawingIcon = LoadEmbeddedAppIcon(32, 32) ?? LoadEmbeddedAppIcon(16, 16);
        _windowSmallIcon = LoadEmbeddedAppIcon(16, 16);
        _windowBigIcon = LoadEmbeddedAppIcon(32, 32);

        if (_mainWindow is not null && (_windowSmallIcon is not null || _windowBigIcon is not null))
        {
            _mainWindow.Loaded += (_, _) =>
            {
                var hwnd = new System.Windows.Interop.WindowInteropHelper(_mainWindow).Handle;
                WindowIconWin32.ApplyWindowIcons(
                    hwnd,
                    _windowSmallIcon?.Handle ?? 0,
                    _windowBigIcon?.Handle ?? 0);
            };
        }

        var menu = new ContextMenu();

        var miShow = new MenuItem { Header = "Ω Show Command Deck" };
        miShow.Click += (_, _) => _mainWindow?.ShowAndFocus();
        menu.Items.Add(miShow);

        var miStart = new MenuItem { Header = "❖ Cosmic Start Menu (Apps)" };
        miStart.Click += (_, _) => _startMenuWindow?.Summon();
        menu.Items.Add(miStart);

        var miSearch = new MenuItem { Header = "☆ Summon Fuzzy Launcher (Alt+Space)" };
        miSearch.Click += (_, _) => _launcherWindow?.Summon();
        menu.Items.Add(miSearch);

        var miClip = new MenuItem { Header = "📋 Cosmic Clipboard Vault (Ctrl+Shift+V)" };
        miClip.Click += (_, _) => _clipboardWindow?.Summon();
        menu.Items.Add(miClip);

        var miAudio = new MenuItem { Header = "♫ Audio Deck" };
        miAudio.Click += (_, _) => _mainWindow?.OpenAudioDeck();
        menu.Items.Add(miAudio);

        menu.Items.Add(new Separator());

        var miWidget = new MenuItem { Header = "❖ Toggle Desktop Telemetry Widget" };
        miWidget.Click += (_, _) => _widgets?.ToggleHud();
        menu.Items.Add(miWidget);

        var miDrag = new MenuItem { Header = "✥ Lock / Unlock Widget Drag" };
        miDrag.Click += (_, _) => _widgets?.ToggleHudClickThrough();
        menu.Items.Add(miDrag);

        var miJig = new MenuItem { Header = "🖱️ Toggle Jiggler (Keep Awake)" };
        miJig.Click += (_, _) => _jiggler?.Toggle();
        menu.Items.Add(miJig);

        menu.Items.Add(new Separator());

        var miExit = new MenuItem { Header = "✕ Exit Møthership Ω" };
        miExit.Click += (_, _) => ExitApplication();
        menu.Items.Add(miExit);

        _trayIcon = new TaskbarIcon
        {
            Icon = _trayDrawingIcon ?? SystemIcons.Application,
            ToolTipText = "Ω >_ Møthership Ω — Command Deck",
            ContextMenu = menu,
        };
        _trayIcon.TrayMouseDoubleClick += (_, _) => _mainWindow?.ShowAndFocus();
    }

    private static void LogCrash(string source, Exception ex)
    {
        try
        {
            File.AppendAllText(MothershipPaths.LogPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {source}:\n{ex}\n\n");
        }
        catch { }
    }

    private bool ToggleFloatingStartPill()
    {
        if (_floatingStartPill is null || _db is null) return false;
        if (_floatingStartPill.IsVisible)
        {
            _floatingStartPill.Hide();
            _db.SetSetting("floating_start_pill_enabled", "false");
            return false;
        }
        _floatingStartPill.Show();
        _db.SetSetting("floating_start_pill_enabled", "true");
        return true;
    }

    private void ExitApplication()
    {
        _trayIcon?.Dispose();
        _trayDrawingIcon?.Dispose();
        _windowSmallIcon?.Dispose();
        _windowBigIcon?.Dispose();
        _widgets?.Dispose();
        _clipboard?.Dispose();
        _audio?.Dispose();
        _jiggler?.Dispose();
        _floatingStartPill?.Dispose();
        _floatingStartPill?.Close();
        _startMenuWindow?.Close();
        _clipboardWindow?.Close();
        _launcherWindow?.ForceClose();
        _mainWindow?.ForceClose();
        _psRouter?.Dispose();
        _themes?.Dispose();
        _db?.Dispose();
        _ipc?.Dispose();
        Shutdown(0);
    }

    private async Task RunSmokeTestAndExitAsync()
    {
        var lines = new List<string>();
        try
        {
            using var db = new MothershipDatabase(Path.Combine(Path.GetTempPath(), $"mship_smoke_{Guid.NewGuid():N}.db"));
            db.SetSetting("probe", "ok");
            lines.Add($"SQLite: {db.GetSetting("probe")}");

            using var themes = new ThemeService(MothershipPaths.ThemesDir, "bioluminescent-dusk");
            ThemeResourceManager.Apply(themes.ActiveTheme);
            lines.Add($"Themes loaded: {themes.AvailableThemes.Count} (active: {themes.ActiveTheme.Id})");

            var monitors = MonitorService.GetMonitors();
            lines.Add($"Monitors: {string.Join(" | ", monitors.Select(m => m.Label))}");

            var apps = AppsFolderService.GetInstalledApps();
            lines.Add($"AppsFolder count: {apps.Count}");

            using var router = new PowerShellRouter();
            var r7 = await router.ExecuteAsync("$PSVersionTable.PSVersion.ToString()", PowerShellRuntime.PowerShell7);
            var r5 = await router.ExecuteAsync("$PSVersionTable.PSVersion.ToString()", PowerShellRuntime.WindowsPowerShell51);
            lines.Add($"PS7 in-proc: ok={r7.Success} ver={r7.Output} ({r7.Duration.TotalMilliseconds:0}ms)");
            lines.Add($"PS5.1 worker: ok={r5.Success} ver={r5.Output} ({r5.Duration.TotalMilliseconds:0}ms)");

            var pyDoctor = Path.Combine(MothershipPaths.ModulesDir, "doctor", "doctor.py");
            var pyRes = await router.RunPythonSidecarAsync(pyDoctor);
            lines.Add($"Python sidecar: ok={pyRes.Success} lines={pyRes.Output.Split('\n').Length}");

            // Native Win32 ConPTY session smoke test (powers CozyGlassTerminalControl)
            var ptyOut = new System.Text.StringBuilder();
            var ptyDone = new TaskCompletionSource<int>();
            using (var pty = new ConPtySession())
            {
                pty.OutputReceived += (_, chunk) => { lock (ptyOut) ptyOut.Append(chunk); };
                pty.Exited += (_, code) => ptyDone.TrySetResult(code);
                pty.Start("cmd.exe /c echo CONPTY_SMOKE_OK", MothershipPaths.Root, 100, 24);
                await Task.WhenAny(ptyDone.Task, Task.Delay(3000));
            }
            bool ptySaw = ptyOut.ToString().Contains("CONPTY_SMOKE_OK", StringComparison.Ordinal);
            lines.Add($"ConPTY native host: ok={ptySaw} len={ptyOut.Length}");

            var fileSearch = new FileSearchService();
            await fileSearch.WarmupIndexAsync(maxEntries: 4000);
            var fileHits = fileSearch.Search("bioluminescent", limit: 5);
            lines.Add($"FileSearch ({fileSearch.ActiveBackend}): 'bioluminescent' -> {fileHits.Count} hit(s), top='{fileHits.FirstOrDefault()?.Name}'");

            var catalog = new LauncherCatalog(themes, db, fileSearch, (_, _, _) => { }, _ => { });
            await catalog.PreloadWindowsAppsAsync();
            var swSearch = System.Diagnostics.Stopwatch.StartNew();
            List<LauncherEntry> matches = [];
            for (int k = 0; k < 20; k++)
                matches = catalog.Search("biolum", includeFileSearch: false);
            swSearch.Stop();
            lines.Add($"Fuzzy search 'biolum': {matches.Count} hit(s), top='{matches.FirstOrDefault()?.Title}', avgKeystroke={swSearch.Elapsed.TotalMilliseconds / 20.0:0.00}ms");

            // Milestone 2 & 3 Explorer + SQLite Tags & Notes checks
            var readmePath = Path.Combine(MothershipPaths.Root, "README.md");
            db.SetItemTag(readmePath, "Seafoam", "#5ED6C6");
            db.SetFolderNote(MothershipPaths.Root, "☆ Milestone 4 verified");
            var dirEntries = ExplorerService.ListDirectory(MothershipPaths.Root, db);
            var favs = ExplorerService.LoadFavorites();
            var readme = dirEntries.FirstOrDefault(x => x.Name.Equals("README.md", StringComparison.OrdinalIgnoreCase));
            lines.Add($"Explorer entries: {dirEntries.Count} (icons: {dirEntries.Count(x => x.Icon is not null)}, README tag: '{readme?.TagName}'), favs: {favs.Count}");

            // Milestone 4: Telemetry + Impact Map + Native Widget + Editor Guardrails
            var telemetry = new SystemTelemetryService();
            var sysSnap = telemetry.CaptureSystemMetrics();
            var impactGroups = telemetry.CaptureAppImpactGroups(12);
            lines.Add($"Telemetry: RAM {sysSnap.RamUsedGb:0.0}/{sysSnap.RamTotalGb:0}GB ({sysSnap.RamPercent:0}%), Disk {sysSnap.DiskFreeGb:0}GB free, AppGroups={impactGroups.Count}");

            using var widgetHost = new WidgetHostService(telemetry);
            var customWidgets = widgetHost.GetCustomWidgets();
            lines.Add($"WidgetHost: loaded '{widgetHost.CurrentHudConfig.Name}' (net={widgetHost.CurrentHudConfig.ShowNetwork}) & '{widgetHost.CurrentFocusConfig.Name}' ({widgetHost.CurrentFocusConfig.FocusMinutes}/{widgetHost.CurrentFocusConfig.BreakMinutes}m), sideloaded={customWidgets.Count} [{string.Join(", ", customWidgets.Select(c => $"{c.Id}:{c.Kind}"))}]");

            using (var media = new MediaNowPlayingService())
            {
                await media.InitializeAsync();
                lines.Add($"MediaSMTC: hasSession={media.Current.HasSession} title='{media.Current.Title}'");
            }

            // UI Polish: Appearance + Sidebar customization persistence check
            var appCfg = DeckCustomizationStore.LoadAppearance(db);
            appCfg.TerminalRetroCrt = true;
            DeckCustomizationStore.SaveAppearance(db, appCfg);
            var sbCfg = DeckCustomizationStore.LoadSidebar(db);
            DeckCustomizationStore.SaveSidebar(db, sbCfg);
            lines.Add($"Appearance: backdrop={appCfg.Backdrop} glass={appCfg.GlassOpacity:0.00} crt={appCfg.TerminalRetroCrt} wm={Path.GetFileName(appCfg.ResolveWatermarkPath())}");
            lines.Add($"Sidebar shortcuts: {sbCfg.CustomShortcuts.Count}");

            // Verify Editor CRLF & UTF-8 BOM preservation roundtrip
            var tmpEdit = Path.Combine(Path.GetTempPath(), $"mship_edit_{Guid.NewGuid():N}.ps1");
            try
            {
                EditorDocumentHelper.Save(tmpEdit, "Write-Host 'Ω'\nWrite-Host '☆'", useUtf8Bom: true, lineEnding: "\r\n");
                var loadedDoc = EditorDocumentHelper.Load(tmpEdit);
                lines.Add($"Editor BOM/CRLF guard: bom={loadedDoc.HasUtf8Bom} crlf={loadedDoc.LineEnding == "\r\n"}");
            }
            finally
            {
                if (File.Exists(tmpEdit)) File.Delete(tmpEdit);
            }

            // Phase 1: Stellar Notes Vault & Native Talking Notes voice verification
            var notesVault = new NotesVaultService(db);
            var existingNotes = notesVault.ListNotes();
            using (var speech = new TalkingNotesService())
            {
                lines.Add($"StellarNotes: vault='{Path.GetFileName(Directory.GetParent(notesVault.VaultDirectory)?.FullName ?? "")}\\{Path.GetFileName(notesVault.VaultDirectory)}' notes={existingNotes.Count} voices={speech.AvailableVoices.Count}");
            }

            // Phase 2: Stellar Snooper engines verification (Storage, Search, ASCII Tree)
            var snpStorage = await SnooperEngine.ScanStorageAsync(MothershipPaths.ThemesDir, 10, 5);
            var snpSearch = await SnooperEngine.SearchFilesAsync(MothershipPaths.ThemesDir, "biolum", "json", 10);
            var snpTree = await SnooperEngine.MapDirectoryAsync(MothershipPaths.ThemesDir, maxDepth: 2);
            lines.Add($"StellarSnooper: storageFiles={snpStorage.TotalFiles} ({SnooperEngine.FormatBytes(snpStorage.TotalBytes)}), searchHits={snpSearch.TotalMatches}, treeFiles={snpTree.FileCount}");

            // Phase 3: Stellar Visor network telemetry & alien lore verification
            var visor = new VisorTelemetryService();
            var nic = visor.DetectActiveAdapter();
            var pingMs = await visor.ProbeLatencyAsync();
            visor.SampleBandwidthAndRecord();
            lines.Add($"StellarVisor: nic='{nic.Name}' ip={nic.IPv4} ping={pingMs:0.0}ms kaomojis={visor.Lore.AlienKaomojis.Optimal.Count} quotes={visor.Lore.AlienMessages.Count}");

            // Forge Live Git service, Quick-Open file scan, Markdown preview, & Workspace Session Restore check
            var gitSnap = await ForgeGitService.GetRepoSnapshotAsync(MothershipPaths.Root);
            var wsFiles = await ForgeGitService.CollectWorkspaceFilesAsync(MothershipPaths.Root, includeHidden: false, maxFiles: 500);
            var mdDoc = CosmicMarkdownRenderer.Render("# Møthership Ω\n- **Cozy** `ClearGlass` *preview*\n```ps1\nWrite-Host 'Ω'\n```");
            var probeSession = new WorkspaceSessionState
            {
                LayoutMode = "editor",
                DualPane = true,
                LeftExplorerTabs = [MothershipPaths.Root],
                ForgeWorkspaceRoot = MothershipPaths.Root,
                ForgeOpenFiles = [Path.Combine(MothershipPaths.Root, "README.md")],
                ForgeActiveFile = Path.Combine(MothershipPaths.Root, "README.md"),
            };
            WorkspaceSessionStore.Save(db, probeSession);
            var restoredSession = WorkspaceSessionStore.Load(db);
            lines.Add($"ForgeGit: isRepo={gitSnap.IsGitRepo} branch='{gitSnap.BranchName}' branches={gitSnap.LocalBranches.Count} stashes={gitSnap.StashCount} changed={gitSnap.ChangedFiles.Count} commits={gitSnap.RecentCommits.Count}");
            lines.Add($"ForgeIDE: quickOpenFiles={wsFiles.Count} mdBlocks={mdDoc.Blocks.Count} sessionRestore={restoredSession?.LayoutMode == "editor" && restoredSession.ForgeOpenFiles.Count == 1}");

            // Explorer Drag & Drop transfer & self-drop guard roundtrip
            var tmpDnd = Path.Combine(Path.GetTempPath(), $"mship_dnd_{Guid.NewGuid():N}");
            try
            {
                var subA = Path.Combine(tmpDnd, "srcDir");
                var subB = Path.Combine(tmpDnd, "dstDir");
                Directory.CreateDirectory(subA);
                Directory.CreateDirectory(subB);
                var sampleFile = Path.Combine(subA, "probe.txt");
                File.WriteAllText(sampleFile, "hello");

                bool blocksSelfDrop = !ExplorerTransferHelper.CanDropPathsIntoFolder([subA], subA, isCopy: false);
                var copyRes = ExplorerTransferHelper.TransferPaths([sampleFile], subB, move: false);
                var dupCopyRes = ExplorerTransferHelper.TransferPaths([sampleFile], subB, move: false);
                bool copiedBoth = File.Exists(Path.Combine(subB, "probe.txt")) && File.Exists(Path.Combine(subB, "probe - Copy.txt"));
                var moveRes = ExplorerTransferHelper.TransferPaths([sampleFile], tmpDnd, move: true);
                bool movedOk = !File.Exists(sampleFile) && File.Exists(Path.Combine(tmpDnd, "probe.txt"));
                lines.Add($"ExplorerDnD: selfGuard={blocksSelfDrop} copy={copyRes.Succeeded} dupCopy={dupCopyRes.Succeeded} copiedBoth={copiedBoth} move={moveRes.Succeeded} movedOk={movedOk}");
            }
            finally
            {
                if (Directory.Exists(tmpDnd)) Directory.Delete(tmpDnd, recursive: true);
            }

            // Phase C: SQLite Clipboard History & Pinned Cosmic Snippet Vault roundtrip
            var clipId1 = db.UpsertClipboardEntry("git status --short", "WindowsTerminal", pin: true, label: "Git Short");
            var clipId2 = db.UpsertClipboardEntry("dotnet build Mothership.sln", "Code", pin: false);
            var dupId2 = db.UpsertClipboardEntry("dotnet build Mothership.sln", "Code", pin: false);
            var clipMatches = db.GetClipboardHistory("git");
            var clearedCount = db.ClearUnpinnedClipboardHistory();
            var remainingAfterClear = db.GetClipboardHistory();
            lines.Add($"ClipboardVault: dedupe={clipId2 == dupId2} searchHits={clipMatches.Count} cleared={clearedCount} pinnedSurvived={remainingAfterClear.Count == 1 && remainingAfterClear[0].Id == clipId1}");

            // v1.1 Phase 1: Native WASAPI Audio Deck probe
            using (var audio = new AudioControlService(db))
            {
                var snap = audio.CaptureSnapshot(includeSessions: true);
                var profs = audio.LoadProfiles();
                lines.Add($"AudioDeck: out='{snap.DefaultOutputName}' vol={snap.MasterVolumePercent}% muted={snap.IsMasterMuted} outDevs={snap.OutputDevices.Count} inDevs={snap.InputDevices.Count} sessions={snap.Sessions.Count} profiles={profs.Count}");
            }

            // v1.1 Phase 2: Cosmic Start Pill pinned apps & native icon extractor probe
            if (apps.Count > 0)
            {
                var sampleApp = apps[0];
                db.PinApp(sampleApp.AppUserModelId, sampleApp.Name);
                var pinnedList = db.GetPinnedApps();
                var sampleIcon = AppIconCache.GetIcon(sampleApp.AppUserModelId, 32);
                db.UnpinApp(sampleApp.AppUserModelId);
                lines.Add($"StartPill: pinnedRoundtrip={pinnedList.Count == 1} iconExtracted={sampleIcon is not null} sample='{sampleApp.Name}'");
            }

            using (var ico16 = LoadEmbeddedAppIcon(16, 16))
            using (var ico32 = LoadEmbeddedAppIcon(32, 32))
            {
                lines.Add($"AppIcons: embedded16={ico16 is not null} ({ico16?.Width}x{ico16?.Height}) embedded32={ico32 is not null} ({ico32?.Width}x{ico32?.Height})");
            }

            // Phase 1 Bays Expansion: Native Stellar Jiggler config & lifecycle probe
            using (var jig = new StellarJigglerService(db))
            {
                jig.UpdateConfig(c => { c.Mode = "zen"; c.IntervalSeconds = 45; });
                var cfg = jig.GetConfig();
                jig.Start();
                var snapOn = jig.GetSnapshot();
                jig.Stop();
                var snapOff = jig.GetSnapshot();
                lines.Add($"StellarJiggler: mode={cfg.Mode} interval={cfg.IntervalSeconds}s engaged={snapOn.IsEngaged} stopped={!snapOff.IsEngaged}");
            }

            // Phase 2 Bays Expansion: ForceDeleter safety guard + Restart Manager + temp delete probe
            var (blocksRoot, _) = ForceDeleteService.ValidateTargetPath(@"C:\");
            var (blocksWin, _) = ForceDeleteService.ValidateTargetPath(Environment.GetFolderPath(Environment.SpecialFolder.Windows));
            var tmpPurge = Path.Combine(Path.GetTempPath(), $"mship_purge_{Guid.NewGuid():N}");
            Directory.CreateDirectory(tmpPurge);
            var tmpRo = Path.Combine(tmpPurge, "readonly.txt");
            File.WriteAllText(tmpRo, "test");
            File.SetAttributes(tmpRo, FileAttributes.ReadOnly);
            var locksFound = await ForceDeleteService.ScanLocksAsync(tmpPurge);
            var delRes = await ForceDeleteService.ForceDeleteAsync(tmpPurge, killLockingProcesses: false, allowRobocopyFallback: true);
            lines.Add($"ForceDeleter: blocksRoot={!blocksRoot} blocksWin={!blocksWin} locks={locksFound.Count} deleted={delRes.Success} method={delRes.MethodUsed}");

            // Phase 3 Bays Expansion: UniTranslator script detection, sanitizer, rename & undo probe
            var jaHint = UniTranslatorService.DetectScriptHint("テストフォルダ");
            var clean = UniTranslatorService.SanitizeBaseName("Hello: World?* ");
            var tmpTr = Path.Combine(Path.GetTempPath(), $"mship_tr_{Guid.NewGuid():N}");
            Directory.CreateDirectory(tmpTr);
            try
            {
                var origFile = Path.Combine(tmpTr, "テスト.txt");
                File.WriteAllText(origFile, "ok");
                var trItems = new List<TranslationPreviewItem>
                {
                    new()
                    {
                        IsDirectory = false,
                        ParentDirectory = tmpTr,
                        FullPath = origFile,
                        OriginalName = "テスト.txt",
                        OriginalBaseName = "テスト",
                        Extension = ".txt",
                        DetectedCode = "JA",
                        DetectedLabel = "Japanese",
                        ProposedBaseName = "Test",
                        IsSelected = true,
                        Status = "Ready",
                    },
                };
                var batch = UniTranslatorService.ApplyRenames(trItems);
                bool renamedOk = File.Exists(Path.Combine(tmpTr, "Test.txt"));
                var (restored, undoErrs) = UniTranslatorService.UndoBatch(batch.Applied);
                bool undoneOk = File.Exists(origFile) && undoErrs == 0;
                var chunks = UniTranslatorService.SplitIntoParagraphChunks("Para one.\n\nPara two.", maxChars: 12);
                var lexView = new UniTranslatorView();
                lines.Add($"UniTranslator: jaHint={jaHint} clean='{clean}' renamed={renamedOk} undone={undoneOk} restored={restored} langs={UniTranslatorService.SupportedLanguages.Count} chunks={chunks.Count} uiOk={lexView is not null}");
            }
            finally
            {
                if (Directory.Exists(tmpTr)) Directory.Delete(tmpTr, true);
            }

            // Phase 4 Bays Expansion: Stellar Viewer 3D/CSV/ZIP/Hex/Classifier probe
            var tmpVw = Path.Combine(Path.GetTempPath(), $"mship_vw_{Guid.NewGuid():N}");
            Directory.CreateDirectory(tmpVw);
            try
            {
                var objPath = Path.Combine(tmpVw, "probe.obj");
                File.WriteAllText(objPath, "o ProbeTri\nv 0 0 0\nv 1 0 0\nv 0 1 0\nv 0 0 1\nf 1 2 3\nf 1 2 4\nf 1 3 4\nf 2 3 4\n");
                var mesh = Mesh3DParser.Load(objPath);

                var csvPath = Path.Combine(tmpVw, "probe.csv");
                File.WriteAllText(csvPath, "Asset,Type,Size\nStarfighter,FBX,128KB\nCrystal,PNG,64KB\n");
                var csv = AssetInspectors.ParseCsv(csvPath);

                var zipPath = Path.Combine(tmpVw, "probe.zip");
                using (var z = System.IO.Compression.ZipFile.Open(zipPath, System.IO.Compression.ZipArchiveMode.Create))
                {
                    var ze = z.CreateEntry("manifest.txt");
                    using var sw = new StreamWriter(ze.Open());
                    sw.Write("Mothership Viewer Probe");
                }
                var zipEntries = AssetInspectors.InspectZip(zipPath);
                var hex = AssetInspectors.BuildHexDump(objPath, 64);

                lines.Add($"StellarViewer: mode={AssetInspectors.ClassifyFile(objPath)} objVerts={mesh.Vertices.Count} objTris={mesh.Triangles.Count} csvRows={csv.Rows.Count} zipEntries={zipEntries.Count} hexOk={hex.Contains("00000000")}");
            }
            finally
            {
                if (Directory.Exists(tmpVw)) Directory.Delete(tmpVw, true);
            }

            // v1.3 Phase A: SmartQueryEvaluator (Calc, Color, Units, Shell) probe
            var qCalc = SmartQueryEvaluator.Evaluate("= (1920 * 1080) / 16");
            var qColor = SmartQueryEvaluator.Evaluate("#5ED6C6");
            var qUnit = SmartQueryEvaluator.Evaluate("4.2 gb to mb");
            var qShell = SmartQueryEvaluator.Evaluate("> echo ok");
            lines.Add($"SmartLauncher: calc='{qCalc.FirstOrDefault()?.CopyValue}' colors={qColor.Count} unit='{qUnit.FirstOrDefault()?.CopyValue}' shell='{qShell.FirstOrDefault()?.ShellCommand}'");

            // v1.3 Phase B: Port Radar + PaletteAnalyzer Theme Forge + Workspace Routines probe
            var listeningPorts = PortRadarService.ScanListeningPorts();
            var sw1 = PaletteAnalyzer.CreateSwatch(94, 214, 198, "Primary");
            var sw2 = PaletteAnalyzer.CreateSwatch(167, 155, 255, "Secondary");
            var forgedTheme = PaletteAnalyzer.BuildClearGlassThemeFromPalette("Smoke Horizon", [sw1, sw2]);
            var routinesList = RoutineStore.Load(db);
            RoutineStore.Save(db, routinesList);
            lines.Add($"PhaseB: listeningPorts={listeningPorts.Count} forgedTheme='{forgedTheme.Id}' ({forgedTheme.Accents.Primary}) wcag={sw1.WcagDarkBadge} routines={routinesList.Count}");

            // v1.3 Phase C: Wallpaper-Adaptive ClearGlass + System-Wide Snap Zones layout probe
            var priMon = monitors.FirstOrDefault();
            var zPriority = priMon is not null ? WindowSnapHookService.ComputeZones(priMon, "priority", 8) : [];
            var zQuad = priMon is not null ? WindowSnapHookService.ComputeZones(priMon, "quadrants", 8) : [];
            var wpHarmonized = WallpaperThemeHarmonizer.BuildHarmonizedTheme(themes.ActiveTheme);
            lines.Add($"PhaseC: snapPriority={zPriority.Count} snapQuad={zQuad.Count} wpHarmonized={wpHarmonized is not null} ({wpHarmonized?.Accents.Primary ?? "none"})");

            // v1.3 Phase D: Ship Profile (.mship-profile.zip) export/import roundtrip & UpdateCheck version probe
            var tmpProfDir = Path.Combine(Path.GetTempPath(), $"mship_prof_{Guid.NewGuid():N}");
            Directory.CreateDirectory(tmpProfDir);
            var tmpProfZip = Path.Combine(tmpProfDir, "probe.mship-profile.zip");
            var tmpExtract = Path.Combine(tmpProfDir, "imported");
            try
            {
                var exp = ShipProfileService.ExportProfile(db, tmpProfZip, includeDockedWorkspaces: false);
                var imp = ShipProfileService.ImportProfile(db, tmpProfZip, overrideTargetRoot: tmpExtract);
                lines.Add($"PhaseD: ver={UpdateCheckService.GetCurrentVersionString()} profExport={exp.Success} (t={exp.ThemeCount},w={exp.WidgetCount},s={exp.SettingCount}) profImport={imp.Success}");
            }
            finally
            {
                if (Directory.Exists(tmpProfDir)) Directory.Delete(tmpProfDir, recursive: true);
            }

            // v1.4 Explorer Phase 1: Create, Rename (incl. case-only), Tag Migration, Clipboard & Undo probe
            var tmpEx = Path.Combine(Path.GetTempPath(), $"mship_ex1_{Guid.NewGuid():N}");
            Directory.CreateDirectory(tmpEx);
            try
            {
                var f1 = ExplorerFileOps.CreateNewFolder(tmpEx, "Alpha");
                var f2 = ExplorerFileOps.CreateNewFolder(tmpEx, "Alpha");
                var doc1 = ExplorerFileOps.CreateNewFile(tmpEx, "notes.md");
                db.SetItemTag(doc1, "Seafoam", "#5ED6C6");
                var docRenamed = ExplorerFileOps.RenameEntry(doc1, "NOTES.md", db);
                var docRenamed2 = ExplorerFileOps.RenameEntry(docRenamed, "guide.md", db);
                var tagsAfter = db.GetTagsInFolder(tmpEx);
                bool tagMigrated = tagsAfter.ContainsKey(docRenamed2.TrimEnd('\\').ToLowerInvariant());

                // Undo Rename
                var undoRen = ExplorerFileOps.ExecuteUndo(
                    new ExplorerUndoRecord(ExplorerUndoKind.Rename, "Rename", [new ExplorerUndoItem(docRenamed, docRenamed2, false)]), db);
                bool undoRenOk = undoRen.Ok && File.Exists(docRenamed);

                // Duplicate + Undo Copy
                var dup = ExplorerTransferHelper.TransferPaths([docRenamed], tmpEx, move: false);
                bool dupOk = dup.Succeeded == 1 && dup.Transferred.Count == 1 && File.Exists(dup.Transferred[0].TargetPath);
                var undoDup = ExplorerFileOps.ExecuteUndo(
                    new ExplorerUndoRecord(ExplorerUndoKind.Copy, "Copy", dup.Transferred), db);
                bool undoDupOk = undoDup.Ok && !File.Exists(dup.Transferred[0].TargetPath);

                // Native Windows Clipboard Cut/Copy roundtrip
                bool clipSet = ExplorerFileOps.SetWindowsClipboardFiles([docRenamed], isCut: true);
                var (clipPaths, clipIsCut) = ExplorerFileOps.GetWindowsClipboardFiles();
                bool clipOk = clipSet && clipIsCut && clipPaths.Length == 1 && clipPaths[0].Equals(docRenamed, StringComparison.OrdinalIgnoreCase);
                ExplorerFileOps.ClearWindowsClipboard();

                // Permanent delete
                var (permDel, permErrs) = ExplorerFileOps.PermanentDelete([f2]);
                bool permOk = permDel == 1 && permErrs.Count == 0 && !Directory.Exists(f2);

                db.ClearItemTag(docRenamed);
                lines.Add($"ExplorerP1: uniqueFolder={Path.GetFileName(f2) == "Alpha (2)"} caseRename={Path.GetFileName(docRenamed) == "NOTES.md"} tagMigrated={tagMigrated} undoRen={undoRenOk} dup={dupOk} undoDup={undoDupOk} clipCut={clipOk} permDel={permOk}");

                // v1.4 Explorer Phase 2: Hidden filtering, Sorting, ZIP Compress/Extract, Folder Size & Quick Access Pin
                var hiddenFile = Path.Combine(tmpEx, ".secret.txt");
                File.WriteAllText(hiddenFile, "hidden content");
                File.SetAttributes(hiddenFile, FileAttributes.Hidden);
                var listNoHidden = ExplorerService.ListDirectory(tmpEx, db, showHidden: false);
                var listWithHidden = ExplorerService.ListDirectory(tmpEx, db, showHidden: true);
                bool hiddenFilterOk = !listNoHidden.Any(x => x.Name == ".secret.txt") &&
                                      listWithHidden.Any(x => x.Name == ".secret.txt" && x.IsHidden);

                var bigFile = Path.Combine(tmpEx, "z_big.bin");
                File.WriteAllBytes(bigFile, new byte[4096]);
                var allForSort = ExplorerService.ListDirectory(tmpEx, db, showHidden: false);
                var sortedSizeDesc = ExplorerService.SortEntries(allForSort, ExplorerSortColumn.Size, ascending: false);
                bool sortOk = sortedSizeDesc.Count >= 3 && sortedSizeDesc[0].IsDirectory && sortedSizeDesc.First(x => !x.IsDirectory).Name == "z_big.bin";

                var zipPath = await ExplorerFileOps.CompressToZipAsync([f1, bigFile], tmpEx);
                var (extDest, extCount) = await ExplorerFileOps.ExtractZipAsync(zipPath, tmpEx, createSubfolder: true);
                bool zipOk = File.Exists(zipPath) && Directory.Exists(extDest) && extCount >= 1;

                var (fBytes, fFiles, fDirs) = await ExplorerFileOps.ComputeFolderSizeAsync(tmpEx);
                bool sizeCalcOk = fBytes >= 4096 && fFiles >= 3;

                db.PinFolder(f1, "ProbePin");
                bool pinnedOk = db.GetPinnedFolders().Any(p => p.FolderPath.Equals(f1.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase));
                db.UnpinFolder(f1);
                bool unpinnedOk = !db.GetPinnedFolders().Any(p => p.FolderPath.Equals(f1.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase));

                lines.Add($"ExplorerP2: hiddenFilter={hiddenFilterOk} sortFoldersFirst={sortOk} zipRoundtrip={zipOk} (ext={extCount}) sizeCalc={sizeCalcOk} ({fBytes}B,{fFiles}f,{fDirs}d) pin={pinnedOk && unpinnedOk}");

                // v1.4 Explorer Phase 3: %ENV% & ~ path expansion + breadcrumb subfolder listing
                var expTemp = ExplorerFileOps.ExpandUserPath("%TEMP%");
                var expHome = ExplorerFileOps.ExpandUserPath("~");
                var expSub = ExplorerFileOps.ExpandUserPath("~/Desktop");
                var subs = ExplorerService.ListSubfolders(tmpEx, showHidden: false);
                bool envOk = Directory.Exists(expTemp) && Directory.Exists(expHome) && expSub.StartsWith(expHome, StringComparison.OrdinalIgnoreCase);
                bool subsOk = subs.Any(s => s.Label == "Alpha");
                lines.Add($"ExplorerP3: envExpand={envOk} breadcrumbSubs={subsOk} (count={subs.Count})");

                // v1.4 Auto-Update Parser Probe
                const string sampleReleaseJson = """
                    {
                      "tag_name": "v1.4.0",
                      "html_url": "https://github.com/MelodyHSong/Mothership-Omega/releases/tag/v1.4.0",
                      "body": "### Highlights\n- Full Explorer Replacement\n- Auto-Updater Toast",
                      "assets": [
                        { "name": "MothershipOmega-Setup-v1.4.0.exe", "size": 92000000, "browser_download_url": "https://example.invalid/MothershipOmega-Setup-v1.4.0.exe" },
                        { "name": "MothershipOmega-v1.4.0-win-x64-Portable.zip", "size": 130000000, "browser_download_url": "https://example.invalid/Portable.zip" }
                      ]
                    }
                    """;
                var parsedUpd = UpdateCheckService.ParseReleaseJson(sampleReleaseJson, "1.3.0", "https://github.com/MelodyHSong/Mothership-Omega/releases");
                bool updParseOk = parsedUpd.UpdateAvailable &&
                                  parsedUpd.LatestVersion == "1.4.0" &&
                                  parsedUpd.InstallerFileName == "MothershipOmega-Setup-v1.4.0.exe" &&
                                  !string.IsNullOrWhiteSpace(parsedUpd.PortableDownloadUrl) &&
                                  !string.IsNullOrWhiteSpace(parsedUpd.ReleaseNotes);
                lines.Add($"AutoUpdater: parseOk={updParseOk} asset='{parsedUpd.InstallerFileName}' notes='{parsedUpd.ReleaseNotes}'");

                // v1.5 Holodeck URL Resolver Probe
                var ytWatch = HolodeckUrlResolver.Resolve("https://www.youtube.com/watch?v=jfKfPfyJRdk&t=1m30s");
                var ytShort = HolodeckUrlResolver.Resolve("https://youtu.be/dQw4w9WgXcQ");
                var twCh = HolodeckUrlResolver.Resolve("https://www.twitch.tv/lofi");
                var vimeo = HolodeckUrlResolver.Resolve("https://vimeo.com/76979871");
                var directMp4 = HolodeckUrlResolver.Resolve("https://example.invalid/clip.mp4");
                bool holoOk = ytWatch is { Kind: HolodeckMediaKind.YouTube, VideoId: "jfKfPfyJRdk", StartSeconds: 90 } &&
                              ytShort is { Kind: HolodeckMediaKind.YouTube, VideoId: "dQw4w9WgXcQ" } &&
                              twCh is { Kind: HolodeckMediaKind.Twitch, VideoId: "lofi" } &&
                              vimeo is { Kind: HolodeckMediaKind.Vimeo, VideoId: "76979871" } &&
                              directMp4 is { Kind: HolodeckMediaKind.DirectVideo };
                using (var holoCtrl = new HolodeckControl(db, themes.ActiveTheme))
                {
                    holoOk = holoOk && holoCtrl.IsCrtEnabled;
                }
                lines.Add($"Holodeck: resolveOk={holoOk} ytStart={ytWatch?.StartSeconds}s twitch='{twCh?.Title}'");

                // v1.6 Phase 1: Batch File Renamer (plan + safe two-pass apply) & SHA-256 / MD5 Checksum Verifier
                var batchDir = Path.Combine(tmpEx, "batch_probe");
                Directory.CreateDirectory(batchDir);
                var b1 = Path.Combine(batchDir, "tex_old_a.txt");
                var b2 = Path.Combine(batchDir, "tex_old_b.txt");
                File.WriteAllText(b1, "mothership-hash-test");
                File.WriteAllText(b2, "second");
                var batchEntries = ExplorerService.ListDirectory(batchDir, db);
                var plan = ExplorerFileOps.BuildBatchRenamePlan(
                    batchEntries,
                    new ExplorerFileOps.BatchRenameOptions(
                        FindText: "old",
                        ReplaceText: "new",
                        Prefix: "v1_",
                        NumberMode: "Suffix",
                        StartNumber: 1,
                        NumberPad: 2));
                var batchRes = ExplorerFileOps.ApplyBatchRename(plan, db);
                bool batchRenOk = batchRes.Applied.Count == 2 &&
                                  batchRes.Errors.Count == 0 &&
                                  File.Exists(Path.Combine(batchDir, "v1_tex_new_a_01.txt")) &&
                                  File.Exists(Path.Combine(batchDir, "v1_tex_new_b_02.txt"));
                var hashRes = await ExplorerFileOps.ComputeChecksumsAsync(Path.Combine(batchDir, "v1_tex_new_a_01.txt"));
                var expectedSha = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes("mothership-hash-test"))).ToLowerInvariant();
                var expectedMd5 = Convert.ToHexString(System.Security.Cryptography.MD5.HashData(System.Text.Encoding.UTF8.GetBytes("mothership-hash-test"))).ToLowerInvariant();
                bool hashOk = hashRes.Sha256 == expectedSha && hashRes.Md5 == expectedMd5;
                lines.Add($"ExplorerP4: batchRen={batchRenOk} ({batchRes.Applied.Count}/2) checksumOk={hashOk}");

                // v1.6 Phase 2: Expanded Inspector Workstation (MD, HTML, SVG, PDF, DOCX, RTF)
                var mdProbePath = Path.Combine(tmpEx, "probe.md");
                File.WriteAllText(mdProbePath, "# Cosmic Spec\n\n- [x] **Markdown** ready\n\n| Key | Val |\n|---|---|\n| A | 1 |\n");
                var mdRendered = DocumentInspectors.RenderMarkdownFile(mdProbePath);
                var docxProbePath = Path.Combine(tmpEx, "probe.docx");
                using (var z = System.IO.Compression.ZipFile.Open(docxProbePath, System.IO.Compression.ZipArchiveMode.Create))
                {
                    var eCore = z.CreateEntry("docProps/core.xml");
                    using (var sw = new StreamWriter(eCore.Open()))
                        sw.Write("<cp:coreProperties xmlns:cp=\"http://schemas.openxmlformats.org/package/2006/metadata/core-properties\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\"><dc:title>Bridge Manual</dc:title><dc:creator>Melody</dc:creator></cp:coreProperties>");
                    var eDoc = z.CreateEntry("word/document.xml");
                    using (var sw = new StreamWriter(eDoc.Open()))
                        sw.Write("<w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:body><w:p><w:r><w:t>Hello from Møthership DOCX</w:t></w:r></w:p></w:body></w:document>");
                }
                var docxParsed = DocumentInspectors.ParseDocx(docxProbePath);
                bool clsOk = AssetInspectors.ClassifyFile("a.md") == "MARKDOWN" &&
                             AssetInspectors.ClassifyFile("a.html") == "HTML" &&
                             AssetInspectors.ClassifyFile("a.svg") == "HTML" &&
                             AssetInspectors.ClassifyFile("a.pdf") == "PDF" &&
                             AssetInspectors.ClassifyFile("a.docx") == "DOCUMENT" &&
                             AssetInspectors.ClassifyFile("a.rtf") == "RTF";
                lines.Add($"InspectorDocs: classify={clsOk} mdHtml={mdRendered.HtmlDocument.Contains("<table>")} docxTitle='{docxParsed.Title}' docxWords={docxParsed.WordCount}");

                // v1.6 Phase 3: Alchemy Texture & Image Batch Lab (PNG -> resized JPG + multi-size ICO)
                var alcDir = Path.Combine(tmpEx, "alchemy");
                Directory.CreateDirectory(alcDir);
                var srcPng = Path.Combine(alcDir, "sample.png");
                var wb = new System.Windows.Media.Imaging.WriteableBitmap(256, 256, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null);
                var px = new byte[256 * 256 * 4];
                for (int p = 0; p < px.Length; p += 4) { px[p] = 198; px[p + 1] = 214; px[p + 2] = 94; px[p + 3] = 255; }
                wb.WritePixels(new Int32Rect(0, 0, 256, 256), px, 256 * 4, 0);
                using (var fs = File.Create(srcPng))
                {
                    var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
                    enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(wb));
                    enc.Save(fs);
                }
                var alcJpg = ImageAlchemyService.ProcessOne(srcPng, new AlchemyOptions(OutputFormat: "JPG", ResizeMode: "Max128", Grayscale: true, OutputDirectory: alcDir));
                var alcIco = ImageAlchemyService.ProcessOne(srcPng, new AlchemyOptions(OutputFormat: "ICO", ResizeMode: "Keep", OutputDirectory: alcDir));
                bool alcOk = alcJpg.Success && alcJpg.NewWidth == 128 && alcJpg.NewHeight == 128 && File.Exists(alcJpg.OutputPath) &&
                             alcIco.Success && File.Exists(alcIco.OutputPath) && new FileInfo(alcIco.OutputPath).Length > 100;
                lines.Add($"Alchemy: ok={alcOk} jpg={alcJpg.NewWidth}x{alcJpg.NewHeight} ({alcJpg.NewBytes}B) ico={alcIco.NewBytes}B");

                // v1.6 Phase 4: Prism Transform Pipeline (AES-256-GCM roundtrip, GZip roundtrip, JSON Sort, HTML/SQL Tidy, JWT)
                var aesEnc = PrismChefEngine.Bake("Secret Mothership Payload Ω", [new PrismRecipeStep { Op = PrismChefEngine.FindOp("aes_enc")!, Param1 = "starlight-key" }]);
                var aesDec = PrismChefEngine.Bake(aesEnc.Output, [new PrismRecipeStep { Op = PrismChefEngine.FindOp("aes_dec")!, Param1 = "starlight-key" }]);
                var gzRound = PrismChefEngine.Bake("Hello Cosmic GZip!", [
                    new PrismRecipeStep { Op = PrismChefEngine.FindOp("gzip_enc")! },
                    new PrismRecipeStep { Op = PrismChefEngine.FindOp("gzip_dec")! },
                ]);
                var jsonSort = PrismChefEngine.Bake("{\"z\":1,\"a\":2}", [new PrismRecipeStep { Op = PrismChefEngine.FindOp("json_sort")! }]);
                var sqlTidy = PrismChefEngine.Bake("select id, name from ships where active = 1 order by id", [new PrismRecipeStep { Op = PrismChefEngine.FindOp("sql_pretty")! }]);
                var htmlTidy = PrismChefEngine.Bake("<div><p>hi</p></div>", [new PrismRecipeStep { Op = PrismChefEngine.FindOp("html_pretty")! }]);
                bool prismOk = aesEnc.Success && aesDec.Success && aesDec.Output == "Secret Mothership Payload Ω" &&
                               gzRound.Success && gzRound.Output == "Hello Cosmic GZip!" &&
                               jsonSort.Success && jsonSort.Output.IndexOf("\"a\"", StringComparison.Ordinal) < jsonSort.Output.IndexOf("\"z\"", StringComparison.Ordinal) &&
                               sqlTidy.Success && sqlTidy.Output.Contains("SELECT") && sqlTidy.Output.Contains("\nFROM") &&
                               htmlTidy.Success && htmlTidy.Output.Contains("  <p>");
                lines.Add($"Prism: ok={prismOk} ops={PrismChefEngine.Catalog.Count} aesRoundtrip={aesDec.Output == "Secret Mothership Payload Ω"}");

                // v1.6 Phase 5: Glyphs Character Map, Kaomoji, Special ASCII & Unicode Block Explorer
                var gSearchOmega = GlyphCatalog.Search("omega");
                var gSearchShrug = GlyphCatalog.Search("shrug");
                var gSearchHex = GlyphCatalog.Search("U+2726");
                var gMeta = GlyphCatalog.Inspect("✦", "Four-Pointed Star");
                var gBlock = GlyphCatalog.EnumerateUnicodeBlock(GlyphCatalog.UnicodeBlocks.First(b => b.Name == "Box Drawing"));
                var gStyled = GlyphCatalog.TransformText("Mothership", "small_caps");
                bool glyphsOk = GlyphCatalog.AllCurated.Count >= 600 &&
                                GlyphCatalog.GetKaomoji().Count >= 120 &&
                                GlyphCatalog.GetAscii().Count >= 30 &&
                                gSearchOmega.Any(x => x.Text == "Ω") &&
                                gSearchShrug.Any(x => x.Text.Contains("(ツ)")) &&
                                gSearchHex.FirstOrDefault()?.Text == "✦" &&
                                gMeta.CodePointLabel == "U+2726" &&
                                gMeta.HtmlEntity == "&#x2726;" &&
                                gMeta.Utf8Hex == "E2 9C A6" &&
                                gBlock.Count >= 100 &&
                                gStyled != "Mothership";
                lines.Add($"Glyphs: ok={glyphsOk} curated={GlyphCatalog.AllCurated.Count} kaomoji={GlyphCatalog.GetKaomoji().Count} ascii={GlyphCatalog.GetAscii().Count} blocks={GlyphCatalog.UnicodeBlocks.Count}");

                // v2.0.1 Barcode & QR Engine probe (ISO QR + Code 128B + Code 39 + PNG writer)
                var qrMat = BarcodeQrEngine.EncodeQr("https://papersaucer.com");
                var qrPng = BarcodeQrEngine.EncodeQrPng(qrMat, modulePx: 8, quietModules: 4, darkOnLight: true);
                var qrTerm = BarcodeQrEngine.RenderQrTerminalHalfBlocks(qrMat);
                var b128 = BarcodeQrEngine.EncodeCode128B("MSHIP-2026");
                var b39 = BarcodeQrEngine.EncodeCode39("MSHIP-2026");
                var bPng = BarcodeQrEngine.EncodeBarcodePng(b128);
                bool pngHeaderOk = qrPng.Length > 100 && qrPng[0] == 137 && qrPng[1] == 80 && qrPng[2] == 78 && qrPng[3] == 71 &&
                                   bPng.Length > 100 && bPng[0] == 137 && bPng[1] == 80 && bPng[2] == 78 && bPng[3] == 71;
                bool finderOk = qrMat[0, 0] && qrMat[0, 6] && qrMat[6, 0] && !qrMat[1, 1] && qrMat[3, 3];
                bool qrOk = pngHeaderOk && finderOk && qrTerm.Contains('█') && b128.Length > 60 && b39.Length > 60;
                lines.Add($"BarcodeQr: ok={qrOk} qr={qrMat.GetLength(0)}x{qrMat.GetLength(0)} qrPng={qrPng.Length}B c128={b128.Length}m c39={b39.Length}m");
            }
            finally
            {
                if (Directory.Exists(tmpEx)) Directory.Delete(tmpEx, recursive: true);
            }

            lines.Add("CSHARP_MILESTONE4_SMOKE_OK");
        }
        catch (Exception ex)
        {
            lines.Add("SMOKE_ERROR: " + ex);
        }

        var reportPath = Path.Combine(MothershipPaths.AppDataDir, "smoke-test-report.txt");
        File.WriteAllLines(reportPath, lines);
        Shutdown(lines.LastOrDefault() == "CSHARP_MILESTONE4_SMOKE_OK" ? 0 : 1);
    }
}
