using System.Drawing;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Hardcodet.Wpf.TaskbarNotification;
using Mothership.Core;
using Mothership.Explorer;
using Mothership.PowerShell;
using Mothership.Search;
using Mothership.Win32;

namespace Mothership.App;

public partial class App : Application
{
    private SingleInstanceService? _ipc;
    private MothershipDatabase? _db;
    private ThemeService? _themes;
    private PowerShellRouter? _psRouter;
    private FileSearchService? _fileSearch;
    private LauncherCatalog? _catalog;
    private MainWindow? _mainWindow;
    private LauncherWindow? _launcherWindow;
    private TaskbarIcon? _trayIcon;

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
            var cmd = e.Args.Any(a => a.Equals("--launcher", StringComparison.OrdinalIgnoreCase))
                ? "launcher"
                : "activate";
            await SingleInstanceService.SendCommandToPrimaryAsync(cmd);
            Shutdown(0);
            return;
        }

        _db = new MothershipDatabase();
        var savedTheme = _db.GetSetting("theme", "bioluminescent-dusk");
        _themes = new ThemeService(MothershipPaths.ThemesDir, savedTheme);
        ThemeResourceManager.Apply(_themes.ActiveTheme);

        _psRouter = new PowerShellRouter();
        _fileSearch = new FileSearchService();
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
            });

        // Preload shell:AppsFolder and file index asynchronously without blocking startup
        _ = _catalog.PreloadWindowsAppsAsync();
        _ = _fileSearch.WarmupIndexAsync();

        _launcherWindow = new LauncherWindow(_catalog);
        _mainWindow = new MainWindow(_themes, _db, _psRouter, () => _launcherWindow.Summon());

        _ipc.CommandReceived += (_, cmd) =>
        {
            Dispatcher.Invoke(() =>
            {
                if (cmd.Equals("launcher", StringComparison.OrdinalIgnoreCase))
                    _launcherWindow.Summon();
                else
                    _mainWindow.ShowAndFocus();
            });
        };

        SetupTrayIcon();
        _mainWindow.Show();
    }

    private void SetupTrayIcon()
    {
        Icon? icon = null;
        var icoPath = Path.Combine(MothershipPaths.AssetsDir, "app_icon.ico");
        if (File.Exists(icoPath))
        {
            try { icon = new Icon(icoPath); } catch { }
        }

        var menu = new ContextMenu();

        var miShow = new MenuItem { Header = "Ω Show Command Deck" };
        miShow.Click += (_, _) => _mainWindow?.ShowAndFocus();
        menu.Items.Add(miShow);

        var miSearch = new MenuItem { Header = "☆ Summon Fuzzy Launcher" };
        miSearch.Click += (_, _) => _launcherWindow?.Summon();
        menu.Items.Add(miSearch);

        menu.Items.Add(new Separator());

        var miExit = new MenuItem { Header = "✕ Exit Møthership Ω" };
        miExit.Click += (_, _) => ExitApplication();
        menu.Items.Add(miExit);

        _trayIcon = new TaskbarIcon
        {
            Icon = icon ?? SystemIcons.Application,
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

    private void ExitApplication()
    {
        _trayIcon?.Dispose();
        _launcherWindow?.Close();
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

            var fileSearch = new FileSearchService();
            await fileSearch.WarmupIndexAsync(maxEntries: 4000);
            var fileHits = fileSearch.Search("bioluminescent", limit: 5);
            lines.Add($"FileSearch ({fileSearch.ActiveBackend}): 'bioluminescent' -> {fileHits.Count} hit(s), top='{fileHits.FirstOrDefault()?.Name}'");

            var catalog = new LauncherCatalog(themes, db, fileSearch, (_, _, _) => { }, _ => { });
            await catalog.PreloadWindowsAppsAsync();
            var matches = catalog.Search("biolum");
            lines.Add($"Fuzzy search 'biolum': {matches.Count} hit(s), top='{matches.FirstOrDefault()?.Title}'");

            // Milestone 2 & 3 Explorer + SQLite Tags & Notes checks
            var readmePath = Path.Combine(MothershipPaths.Root, "README.md");
            db.SetItemTag(readmePath, "Seafoam", "#5ED6C6");
            db.SetFolderNote(MothershipPaths.Root, "☆ Milestone 3 test note");
            var dirEntries = ExplorerService.ListDirectory(MothershipPaths.Root, db);
            var favs = ExplorerService.LoadFavorites();
            var readme = dirEntries.FirstOrDefault(x => x.Name.Equals("README.md", StringComparison.OrdinalIgnoreCase));
            var readmePrev = readme is not null ? FilePreviewHelper.BuildPreview(readme) : null;
            var iconCount = dirEntries.Count(x => x.Icon is not null);
            lines.Add($"Explorer entries: {dirEntries.Count} (icons: {iconCount}, README tag: '{readme?.TagName}'), favorites/drives: {favs.Count}");
            lines.Add($"Folder note roundtrip: '{db.GetFolderNote(MothershipPaths.Root)}'");
            lines.Add($"Preview README.md: kind={readmePrev?.Kind} len={readmePrev?.TextContent?.Length ?? 0}");

            lines.Add("CSHARP_MILESTONE3_SMOKE_OK");
        }
        catch (Exception ex)
        {
            lines.Add("SMOKE_ERROR: " + ex);
        }

        var reportPath = Path.Combine(MothershipPaths.AppDataDir, "smoke-test-report.txt");
        File.WriteAllLines(reportPath, lines);
        Shutdown(lines.LastOrDefault() == "CSHARP_MILESTONE3_SMOKE_OK" ? 0 : 1);
    }
}
