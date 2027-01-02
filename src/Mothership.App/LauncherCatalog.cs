using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using Mothership.Audio;
using Mothership.Core;
using Mothership.Jiggler;
using Mothership.Notes;
using Mothership.PowerShell;
using Mothership.Search;
using Mothership.Win32;

namespace Mothership.App;

public sealed record LauncherEntry(
    string Key,
    string Category,
    string Title,
    string Subtitle,
    Action Execute,
    Brush? SwatchBrush = null)
{
    public Visibility SwatchVisibility => SwatchBrush is not null ? Visibility.Visible : Visibility.Collapsed;
}

public sealed class LauncherCatalog
{
    private readonly ThemeService _themes;
    private readonly MothershipDatabase _db;
    private readonly FileSearchService _fileSearch;
    private readonly Action<TerminalProfileKind, string?, string?> _openTerminalTab;
    private readonly Action<string> _openFolderInExplorer;
    private readonly Action<string?>? _openStellarNotes;
    private readonly Action<string?, bool>? _openStellarSnooper;
    private readonly Action? _openStellarVisor;
    private readonly Action? _openAudioDeck;
    private readonly Action? _openStellarJiggler;
    private readonly Action? _openForceDeleter;
    private readonly Action? _openNetworkCleanup;
    private readonly Action? _openUniTranslator;
    private readonly Action? _openStellarViewer;
    private readonly Action<string>? _runShellCommand;
    private readonly Action<string, bool, bool>? _openSnapshotBay;
    private readonly Action? _openRoutinesBay;
    private readonly Action<WorkspaceRoutine>? _runRoutine;
    private readonly Action? _openPortRadar;
    private readonly Action? _openHolodeck;
    private readonly Action? _openAlchemyBay;
    private readonly Action? _openPrismBay;
    private readonly Action? _openGlyphsBay;
    private readonly Action? _openClipboardVault;
    private readonly ClipboardHistoryService? _clipboard;
    private readonly AudioControlService? _audio;
    private readonly StellarJigglerService? _jiggler;
    private readonly Lock _sync = new();

    private List<InstalledWindowsApp> _windowsApps = [];
    private List<LauncherEntry> _cachedEntries = [];
    private Dictionary<string, double> _cachedBoosts = new(StringComparer.OrdinalIgnoreCase);
    private bool _appsLoaded;
    private bool _snapshotBuilt;
    private int _refreshInFlight;

    public LauncherCatalog(
        ThemeService themes,
        MothershipDatabase db,
        FileSearchService fileSearch,
        Action<TerminalProfileKind, string?, string?> openTerminalTab,
        Action<string> openFolderInExplorer,
        Action<string?>? openStellarNotes = null,
        Action<string?, bool>? openStellarSnooper = null,
        Action? openStellarVisor = null,
        Action? openClipboardVault = null,
        ClipboardHistoryService? clipboard = null,
        Action? openAudioDeck = null,
        AudioControlService? audio = null,
        Action? openStellarJiggler = null,
        StellarJigglerService? jiggler = null,
        Action? openForceDeleter = null,
        Action? openNetworkCleanup = null,
        Action? openUniTranslator = null,
        Action? openStellarViewer = null,
        Action<string>? runShellCommand = null,
        Action<string, bool, bool>? openSnapshotBay = null,
        Action? openRoutinesBay = null,
        Action<WorkspaceRoutine>? runRoutine = null,
        Action? openPortRadar = null,
        Action? openHolodeck = null,
        Action? openAlchemyBay = null,
        Action? openPrismBay = null,
        Action? openGlyphsBay = null)
    {
        _themes = themes;
        _db = db;
        _fileSearch = fileSearch;
        _openTerminalTab = openTerminalTab;
        _openFolderInExplorer = openFolderInExplorer;
        _openStellarNotes = openStellarNotes;
        _openStellarSnooper = openStellarSnooper;
        _openStellarVisor = openStellarVisor;
        _openClipboardVault = openClipboardVault;
        _clipboard = clipboard;
        _openAudioDeck = openAudioDeck;
        _audio = audio;
        _openStellarJiggler = openStellarJiggler;
        _jiggler = jiggler;
        _openForceDeleter = openForceDeleter;
        _openNetworkCleanup = openNetworkCleanup;
        _openUniTranslator = openUniTranslator;
        _openStellarViewer = openStellarViewer;
        _runShellCommand = runShellCommand;
        _openSnapshotBay = openSnapshotBay;
        _openRoutinesBay = openRoutinesBay;
        _runRoutine = runRoutine;
        _openPortRadar = openPortRadar;
        _openHolodeck = openHolodeck;
        _openAlchemyBay = openAlchemyBay;
        _openPrismBay = openPrismBay;
        _openGlyphsBay = openGlyphsBay;
    }

    public Task PreloadWindowsAppsAsync()
    {
        return Task.Run(() =>
        {
            var apps = AppsFolderService.GetInstalledAppsCached();
            lock (_sync)
            {
                _windowsApps = apps;
                _appsLoaded = true;
            }
            RebuildSnapshotInternal();
        });
    }

    /// <summary>
    /// Rebuilds the in-memory catalog snapshot (apps, audio devices, notes, routines, docked projects,
    /// tools, modules, themes, pinned snippets, launch boosts) off the UI thread so typing is &lt; 1ms.
    /// </summary>
    public Task RefreshSnapshotAsync()
    {
        if (Interlocked.CompareExchange(ref _refreshInFlight, 1, 0) != 0)
            return Task.CompletedTask;

        return Task.Run(() =>
        {
            try
            {
                RebuildSnapshotInternal();
            }
            finally
            {
                Interlocked.Exchange(ref _refreshInFlight, 0);
            }
        });
    }

    private void RebuildSnapshotInternal()
    {
        var entries = BuildAllEntries();
        var boosts = _db.GetLaunchBoosts();
        lock (_sync)
        {
            _cachedEntries = entries;
            _cachedBoosts = boosts;
            _snapshotBuilt = true;
        }
    }

    public List<LauncherEntry> Search(string query, int limit = 24, bool includeFileSearch = true)
    {
        var smartHits = new List<LauncherEntry>();
        foreach (var sr in SmartQueryEvaluator.Evaluate(query))
        {
            var r = sr;
            Brush? swatch = null;
            if (!string.IsNullOrWhiteSpace(r.SwatchHex))
            {
                try
                {
                    var c = (Color)ColorConverter.ConvertFromString(r.SwatchHex);
                    var sb = new SolidColorBrush(c);
                    sb.Freeze();
                    swatch = sb;
                }
                catch { }
            }

            Action exec = !string.IsNullOrWhiteSpace(r.ShellCommand)
                ? () =>
                {
                    if (_runShellCommand is not null) _runShellCommand(r.ShellCommand);
                    else _openTerminalTab(TerminalProfileKind.PowerShell7, MothershipPaths.Root, $"Ω {r.ShellCommand}");
                }
                : () =>
                {
                    try { Clipboard.SetText(r.CopyValue); } catch { }
                };

            smartHits.Add(new LauncherEntry(r.Key, r.Category, r.Title, r.Subtitle, exec, swatch));
        }

        // If user explicitly prefixed with '>' or '=', prioritize smart results at the very top
        if (smartHits.Count > 0 && (query.TrimStart().StartsWith('>') || query.TrimStart().StartsWith('=')))
            return smartHits;

        List<LauncherEntry> all;
        Dictionary<string, double> boosts;
        lock (_sync)
        {
            if (!_snapshotBuilt)
            {
                _cachedEntries = BuildAllEntries();
                _cachedBoosts = _db.GetLaunchBoosts();
                _snapshotBuilt = true;
            }
            all = _cachedEntries;
            boosts = _cachedBoosts;
        }

        var scored = new List<(LauncherEntry Entry, double Score)>(Math.Min(all.Count, 64) + smartHits.Count);
        foreach (var sh in smartHits)
            scored.Add((sh, 10_000.0));

        foreach (var entry in all)
        {
            var match = FuzzyMatcher.Score(query, entry.Title, entry.Subtitle + " " + entry.Category);
            if (match <= 0)
                continue;

            boosts.TryGetValue(entry.Key, out var boost);
            // When query is empty, surface Docked Projects, Themes, Tools, & most-used apps first
            var categoryBias = string.IsNullOrWhiteSpace(query)
                ? entry.Category switch
                {
                    "Dock" => 35.0,
                    "Tool" => 25.0,
                    "PS7" => 20.0,
                    "Theme" => 10.0,
                    _ => 0.0,
                }
                : 0.0;

            scored.Add((entry, match + boost + categoryBias));
        }

        // Instant File Search hits (Everything SDK or local C# index) when query >= 2 chars
        if (includeFileSearch && !string.IsNullOrWhiteSpace(query) && query.Trim().Length >= 2)
        {
            foreach (var hit in _fileSearch.Search(query, limit: 10))
            {
                var h = hit;
                var cat = h.IsDirectory ? "Dir" : "File";
                var entry = new LauncherEntry(
                    $"file:{h.FullPath}",
                    cat,
                    h.Name,
                    $"{h.ParentDir}  [{h.Source}]",
                    () =>
                    {
                        if (h.IsDirectory)
                            _openFolderInExplorer(h.FullPath);
                        else
                            Process.Start(new ProcessStartInfo(h.FullPath) { UseShellExecute = true });
                    });
                var s = FuzzyMatcher.Score(query, h.Name);
                boosts.TryGetValue(entry.Key, out var b);
                scored.Add((entry, s * 0.92 + b));
            }
        }

        return scored
            .OrderByDescending(x => x.Score)
            .ThenBy(x => x.Entry.Title, StringComparer.OrdinalIgnoreCase)
            .Take(limit)
            .Select(x => x.Entry)
            .ToList();
    }

    public void ExecuteAndRecord(LauncherEntry entry)
    {
        _ = Task.Run(() =>
        {
            try
            {
                _db.RecordLaunch(entry.Key, entry.Category, entry.Title);
                var freshBoosts = _db.GetLaunchBoosts();
                lock (_sync) _cachedBoosts = freshBoosts;
            }
            catch { }
        });
        entry.Execute();
    }

    private List<LauncherEntry> BuildAllEntries()
    {
        var entries = new List<LauncherEntry>();

        // 1. Quick Shell Launchers & Stellar Bays
        if (_openStellarNotes is not null)
        {
            entries.Add(new("bay:stellar-notes", "Bay", "☆ Journal", "Notes catalog, pins, & voice read-aloud",
                () => _openStellarNotes(null)));

            try
            {
                var vault = new NotesVaultService(_db);
                foreach (var note in vault.ListNotes())
                {
                    var n = note;
                    var star = n.IsPinned ? "☆ " : "";
                    entries.Add(new(
                        $"note:{n.FullPath}",
                        "Note",
                        $"{star}{n.Title}",
                        $"{n.Preview}  •  {n.FormattedDate}",
                        () => _openStellarNotes(n.FullPath)));
                }
            }
            catch { }
        }

        if (_openStellarSnooper is not null)
        {
            entries.Add(new("bay:stellar-snooper", "Bay", "🔍 Snooper", "Storage analyzer, relevance file search, & ASCII tree mapper",
                () => _openStellarSnooper(null, false)));
            entries.Add(new("bay:stellar-mapper", "Bay", "🗺 Map Directory Tree (Snooper)", "Generate a visual ASCII directory map (├──, └──)",
                () => _openStellarSnooper(MothershipPaths.Root, true)));
        }

        if (_openStellarVisor is not null)
        {
            entries.Add(new("bay:stellar-visor", "Bay", "📡 Sweeper", "Network monitor, bandwidth hologram, latency radar, & cache cleanup",
                () => _openStellarVisor()));
        }

        if (_openAudioDeck is not null)
        {
            entries.Add(new("bay:audio-deck", "Audio", "♫ Audio Deck", "Master volume, output/input device switcher, per-app mixer & Cozy profiles",
                () => _openAudioDeck()));
        }

        if (_openStellarJiggler is not null)
        {
            entries.Add(new("bay:stellar-jiggler", "Bay", "🖱️ Jiggler", "Keep awake, native Windows wake-lock, 4 mouse trajectories, & activity guard",
                () => _openStellarJiggler()));
        }

        if (_openForceDeleter is not null)
        {
            entries.Add(new("bay:force-deleter", "Bay", "🔥 Purge", "Force delete locked files, Restart Manager lock scanner, Robocopy wipe, & reboot erase",
                () => _openForceDeleter()));
        }

        if (_openNetworkCleanup is not null)
        {
            entries.Add(new("bay:net-cleanup", "Bay", "🧹 Network Cache Cleanup (Sweeper)", "Flush DNS, release/renew IP, reset Winsock & TCP/IP stack, clear ARP",
                () => _openNetworkCleanup()));
        }

        if (_openUniTranslator is not null)
        {
            entries.Add(new("bay:uni-translator", "Bay", "🌐 Lexicon", "Text translator (21 languages + romanization) & bulk file/folder name translator with undo",
                () => _openUniTranslator()));
        }

        if (_openStellarViewer is not null)
        {
            entries.Add(new("bay:stellar-viewer", "Bay", "🧊 Inspector", "Universal 3D viewer, RGBA texture, Docs/MD/HTML/SVG/PDF/RTF, font, audio, CSV/ZIP & Hex",
                () => _openStellarViewer()));
        }

        if (_openAlchemyBay is not null)
        {
            entries.Add(new("bay:alchemy", "Bay", "🧪 Alchemy — Texture & Image Batch Lab", "Batch resize (Power-of-2 VRChat/Unity), convert PNG/JPG/BMP/TIFF/ICO, strip EXIF & pixel ops",
                () => _openAlchemyBay()));
        }

        if (_openPrismBay is not null)
        {
            entries.Add(new("bay:prism", "Bay", "🧰 Prism — Crypto, Encoding & Code Tidy", "AES-256-GCM, SHA/MD5/HMAC, Base64/Hex/JWT/GZip, JSON/XML/HTML/CSS/JS/SQL Tidy",
                () => _openPrismBay()));
        }

        if (_openGlyphsBay is not null)
        {
            entries.Add(new("bay:glyphs", "Bay", "✦ Glyphs — Character Map, Kaomoji & ASCII", "Symbols, 130+ kaomoji, box-drawing & ASCII dividers, Unicode blocks & styled text",
                () => _openGlyphsBay()));
        }

        if (_openSnapshotBay is not null)
        {
            entries.Add(new("bay:snapshot", "Bay", "📸 Snapshot & Color Lab", "Region snip, full-screen capture, annotate, desktop eyedropper & theme generator",
                () => _openSnapshotBay("snap", false, false)));
            entries.Add(new("capture:snip", "Tool", "✂ Region Snip (Snapshot)", "Capture any screen region across monitors with quick annotations",
                () => _openSnapshotBay("snap", true, false)));
            entries.Add(new("bay:color-lab", "Bay", "🎨 Color Lab", "Extract 6-color harmony palette from image/wallpaper, WCAG contrast & forge theme",
                () => _openSnapshotBay("color", false, false)));
            entries.Add(new("capture:eyedropper", "Tool", "💧 Pick Desktop Pixel (Eyedropper)", "Sample any pixel across monitors with magnified 9x9 loupe & copy HEX",
                () => _openSnapshotBay("color", false, true)));
        }

        if (_openPortRadar is not null)
        {
            entries.Add(new("bay:port-radar", "Bay", "🔌 Port & Localhost Radar (Sweeper)", "Inspect listening TCP ports, open http://localhost:PORT, or kill stuck dev servers",
                () => _openPortRadar()));
        }

        if (_openHolodeck is not null)
        {
            entries.Add(new("bay:holodeck", "Bay", "📡 Holodeck — Link Video Player", "Watch YouTube, Twitch, Vimeo, SoundCloud & local videos beside Terminal or popped out with CRT mode",
                () => _openHolodeck()));
        }

        if (_openRoutinesBay is not null)
        {
            entries.Add(new("bay:routines", "Bay", "⏱️ Routines (Workspace Scenes)", "Create & trigger 1-click workspace scenes (theme, audio, folders, Jiggler, Focus, apps)",
                () => _openRoutinesBay()));
        }

        if (_runRoutine is not null)
        {
            try
            {
                foreach (var routine in RoutineStore.Load(_db))
                {
                    var r = routine;
                    entries.Add(new($"routine:{r.Id}", "Scene", $"▶ {r.Icon} {r.Name}", string.IsNullOrWhiteSpace(r.Description) ? "Run Workspace Scene" : r.Description,
                        () => _runRoutine(r)));
                }
            }
            catch { }
        }

        if (_jiggler is not null)
        {
            var snap = _jiggler.GetSnapshot();
            entries.Add(new("jiggler:toggle", "Bay",
                snap.IsEngaged ? "⏸ Disengage Jiggler" : "✦ Engage Jiggler (Keep Awake)",
                snap.IsEngaged ? $"Currently ENGAGED ({snap.Mode}, {snap.IntervalSeconds}s)" : "Start wake-lock & idle prevention immediately",
                () => _jiggler.Toggle()));
        }

        if (_audio is not null)
        {
            entries.Add(new("audio:toggle-mic-mute", "Audio", "🎙 Toggle Microphone Mute", "Mute or unmute default Windows microphone (Ctrl+Shift+M)",
                () => _audio.ToggleMicMute()));
            entries.Add(new("audio:toggle-master-mute", "Audio", "🔊 Toggle Master Audio Mute", "Mute or unmute default Windows playback output",
                () => _audio.ToggleMasterMute()));
            try
            {
                var snap = _audio.CaptureSnapshot(includeSessions: false);
                foreach (var dev in snap.OutputDevices)
                {
                    var d = dev;
                    entries.Add(new(
                        $"audio:out:{d.Id}",
                        "Audio",
                        $"Audio Output: {d.FriendlyName}",
                        d.IsDefault ? "Currently active Windows playback device" : "Switch default Windows playback device",
                        () => _audio.SwitchDefaultDevice(d.Id)));
                }
            }
            catch { }
        }

        if (_openClipboardVault is not null)
        {
            entries.Add(new("bay:clipboard-vault", "Clip", "📋 Cosmic Clipboard Vault", "Search clipboard history & pinned Cosmic Snippets (Ctrl+Shift+V)",
                () => _openClipboardVault()));
        }

        if (_clipboard is not null)
        {
            try
            {
                foreach (var clip in _clipboard.Query(pinnedOnly: true, limit: 40))
                {
                    var c = clip;
                    var compact = c.Text.Replace("\r\n", " ").Replace("\n", " ").Trim();
                    if (compact.Length > 90) compact = compact[..90] + "…";
                    var title = string.IsNullOrWhiteSpace(c.Label) ? $"☆ {compact}" : $"☆ {c.Label}";
                    entries.Add(new(
                        $"clip:{c.Id}",
                        "Clip",
                        title,
                        $"Copy pinned snippet • {compact}",
                        () => _clipboard.CopyEntryToClipboard(c)));
                }
            }
            catch { }
        }

        entries.Add(new("shell:ps7", "PS7", "New PowerShell 7 Terminal", "Open an embedded Ω PowerShell 7 tab",
            () => _openTerminalTab(TerminalProfileKind.PowerShell7, null, "Ω PS7")));
        entries.Add(new("shell:ps51", "PS5.1", "New Windows PowerShell 5.1 Terminal", "Open a legacy Windows PowerShell 5.1 tab",
            () => _openTerminalTab(TerminalProfileKind.PowerShell51, null, "PS 5.1")));
        entries.Add(new("shell:python", "Py", "New Python REPL Terminal", "Open an interactive Python 3 console tab",
            () => _openTerminalTab(TerminalProfileKind.Python, null, "Python")));
        entries.Add(new("shell:cmd", "CMD", "New Command Prompt Terminal", "Open a Windows CMD tab",
            () => _openTerminalTab(TerminalProfileKind.Cmd, null, "CMD")));

        // 2. Docked Projects (dock.json)
        foreach (var proj in WorkspaceDataLoader.LoadDockedProjects())
        {
            var p = proj;
            entries.Add(new(
                $"dock:{p.Name}",
                "Dock",
                p.Name,
                string.IsNullOrWhiteSpace(p.Description) ? p.Path : $"{p.Description} • {p.Path}",
                () => _openTerminalTab(TerminalProfileKind.PowerShell7, p.Path, $"Ω {p.Name}")));
        }

        // 3. Universal Tools (tools.json)
        foreach (var tool in WorkspaceDataLoader.LoadTools())
        {
            var t = tool;
            var cat = t.Type.Equals("python", StringComparison.OrdinalIgnoreCase) ? "Py" : "Tool";
            entries.Add(new(
                $"tool:{t.Slug}",
                cat,
                t.Name,
                string.IsNullOrWhiteSpace(t.Description) ? t.Target : t.Description,
                () => LaunchRegisteredTool(t)));
        }

        // 4. Built-In Modules (modules/*/module.json)
        foreach (var mod in WorkspaceDataLoader.LoadModules())
        {
            var m = mod;
            var cat = m.Runtime.Equals("python", StringComparison.OrdinalIgnoreCase) ? "Py" : "PS7";
            foreach (var cmd in m.GetAllCommands())
            {
                var c = cmd;
                entries.Add(new(
                    $"mod:{m.Slug}:{c}",
                    cat,
                    c,
                    $"{m.Name} — {m.Description}",
                    () => _openTerminalTab(TerminalProfileKind.PowerShell7, MothershipPaths.Root, $"Ω {c}")));
            }
        }

        // 5. Swappable Themes (themes/*.json)
        foreach (var theme in _themes.AvailableThemes)
        {
            var th = theme;
            entries.Add(new(
                $"theme:{th.Id}",
                "Theme",
                $"Theme: {th.Name}",
                th.Description,
                () =>
                {
                    _themes.SelectTheme(th.Id);
                    _db.SetSetting("theme", th.Id);
                }));
        }

        // 6. Installed Windows Apps (shell:AppsFolder)
        List<InstalledWindowsApp> appsSnapshot;
        lock (_sync)
            appsSnapshot = _appsLoaded ? [.. _windowsApps] : [];

        foreach (var app in appsSnapshot)
        {
            var a = app;
            entries.Add(new(
                $"app:{a.AppUserModelId}",
                "App",
                a.Name,
                "Windows Application",
                () => AppsFolderService.LaunchApp(a)));
        }

        return entries;
    }

    private void LaunchRegisteredTool(RegisteredTool tool)
    {
        var target = MothershipPaths.ExpandTokens(tool.Target);
        var args = MothershipPaths.ExpandTokens(tool.Args);
        var cwd = MothershipPaths.ExpandTokens(tool.Cwd);
        var dir = (!string.IsNullOrWhiteSpace(cwd) && Directory.Exists(cwd)) ? cwd : MothershipPaths.Root;

        switch (tool.Type.ToLowerInvariant())
        {
            case "folder":
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{target}\"") { UseShellExecute = true });
                break;
            case "url":
            case "exe":
                Process.Start(new ProcessStartInfo(target, args) { UseShellExecute = true, WorkingDirectory = dir });
                break;
            default:
                _openTerminalTab(TerminalProfileKind.PowerShell7, dir, $"Ω {tool.Name}");
                break;
        }
    }
}
