using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using Mothership.Core;
using Mothership.Win32;

namespace Mothership.App;

public partial class OnboardingOverlay : UserControl
{
    private MothershipDatabase? _db;
    private ThemeService? _themes;
    private AppearanceSettings? _appearance;
    private int _step = 1;
    private string _selectedMascot = "saucer";
    private string _selectedLanding = "Desktop";

    public event EventHandler<AppearanceSettings>? AppearancePreviewRequested;
    public event EventHandler? OnboardingFinished;

    public OnboardingOverlay()
    {
        InitializeComponent();
    }

    public void Begin(MothershipDatabase db, ThemeService themes, AppearanceSettings appearance)
    {
        _db = db;
        _themes = themes;
        _appearance = appearance;
        _step = 1;
        _selectedMascot = "saucer";
        _selectedLanding = string.IsNullOrWhiteSpace(appearance.StartupFolderMode) ? "Desktop" : appearance.StartupFolderMode;

        TxtPilotName.Text = Environment.UserName;
        ChkObWallpaper.IsChecked = appearance.WallpaperAdaptiveTint;
        ChkObSnapZones.IsChecked = appearance.SnapZonesEnabled;
        ChkObStartup.IsChecked = StartupRegistryService.IsDeckStartupEnabled();

        UpdateMascotButtons();
        UpdateLandingButtons();
        RenderStep();
        Visibility = Visibility.Visible;
    }

    private void RenderStep()
    {
        Step1Panel.Visibility = _step == 1 ? Visibility.Visible : Visibility.Collapsed;
        Step2Panel.Visibility = _step == 2 ? Visibility.Visible : Visibility.Collapsed;
        Step3Panel.Visibility = _step == 3 ? Visibility.Visible : Visibility.Collapsed;

        TxtStepTitle.Text = _step switch
        {
            1 => "Step 1 of 3 — Pilot & Saucer Greeting",
            2 => "Step 2 of 3 — ClearGlass Aesthetic",
            _ => "Step 3 of 3 — Landing Pad & Docking",
        };
        TxtStepDots.Text = _step switch
        {
            1 => "●  ○  ○",
            2 => "○  ●  ○",
            _ => "○  ○  ●",
        };

        BtnBack.Visibility = _step > 1 ? Visibility.Visible : Visibility.Collapsed;
        BtnNext.Content = _step < 3 ? "Next →" : "🚀 Launch Bridge";
    }

    private void BtnMascot_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string m })
        {
            _selectedMascot = m;
            UpdateMascotButtons();
        }
    }

    private void UpdateMascotButtons()
    {
        var accent = (Style)Resources["ObAccentBtn"];
        var normal = (Style)Resources["ObBtn"];
        BtnMascotSaucer.Style = _selectedMascot == "saucer" ? accent : normal;
        BtnMascotCopilot.Style = _selectedMascot == "copilot" ? accent : normal;
        BtnMascotSakura.Style = _selectedMascot == "sakura" ? accent : normal;
        BtnMascotMinimal.Style = _selectedMascot == "minimal" ? accent : normal;
    }

    private void BtnPickTheme_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string themeId } || _themes is null || _db is null) return;
        _themes.SelectTheme(themeId);
        _db.SetSetting("theme", themeId);
    }

    private void BtnPickWatermark_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string file } || _appearance is null || _db is null) return;
        if (string.IsNullOrWhiteSpace(file))
        {
            _appearance.WatermarkImagePath = "";
        }
        else
        {
            var candidate = Path.Combine(MothershipPaths.AssetsDir, file);
            if (File.Exists(candidate))
                _appearance.WatermarkImagePath = candidate;
        }
        _appearance.WatermarkEnabled = true;
        DeckCustomizationStore.SaveAppearance(_db, _appearance);
        AppearancePreviewRequested?.Invoke(this, _appearance);
    }

    private void ChkObWallpaper_Click(object sender, RoutedEventArgs e)
    {
        if (_appearance is null || _db is null) return;
        _appearance.WallpaperAdaptiveTint = ChkObWallpaper.IsChecked == true;
        DeckCustomizationStore.SaveAppearance(_db, _appearance);
        AppearancePreviewRequested?.Invoke(this, _appearance);
    }

    private void BtnLanding_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string land })
        {
            _selectedLanding = land;
            UpdateLandingButtons();
        }
    }

    private void UpdateLandingButtons()
    {
        var accent = (Style)Resources["ObAccentBtn"];
        var normal = (Style)Resources["ObBtn"];
        BtnLandDesktop.Style = _selectedLanding == "Desktop" ? accent : normal;
        BtnLandHome.Style = _selectedLanding == "Home" ? accent : normal;
        BtnLandLast.Style = _selectedLanding == "LastSession" ? accent : normal;
    }

    private void BtnBack_Click(object sender, RoutedEventArgs e)
    {
        if (_step > 1) { _step--; RenderStep(); }
    }

    private void BtnNext_Click(object sender, RoutedEventArgs e)
    {
        if (_step < 3)
        {
            _step++;
            RenderStep();
            return;
        }

        CommitAndClose();
    }

    private void BtnSkip_Click(object sender, RoutedEventArgs e)
    {
        _db?.SetSetting("onboarding_completed", "true");
        Visibility = Visibility.Collapsed;
        OnboardingFinished?.Invoke(this, EventArgs.Empty);
    }

    private void CommitAndClose()
    {
        if (_db is not null && _appearance is not null)
        {
            _appearance.StartupFolderMode = _selectedLanding;
            _appearance.WallpaperAdaptiveTint = ChkObWallpaper.IsChecked == true;
            _appearance.SnapZonesEnabled = ChkObSnapZones.IsChecked == true;
            DeckCustomizationStore.SaveAppearance(_db, _appearance);
            AppearancePreviewRequested?.Invoke(this, _appearance);

            SaveGreetingToConfigJson(TxtPilotName.Text.Trim(), _selectedMascot);

            if (ChkObStartup.IsChecked == true)
            {
                var exe = Environment.ProcessPath;
                if (!string.IsNullOrWhiteSpace(exe))
                    StartupRegistryService.SetDeckStartup(true, exe);
            }

            _db.SetSetting("onboarding_completed", "true");
        }

        Visibility = Visibility.Collapsed;
        OnboardingFinished?.Invoke(this, EventArgs.Empty);
    }

    private static void SaveGreetingToConfigJson(string pilotName, string mascot)
    {
        try
        {
            if (!File.Exists(MothershipPaths.ConfigJson)) return;
            var node = JsonNode.Parse(File.ReadAllText(MothershipPaths.ConfigJson)) as JsonObject;
            if (node is null) return;
            var shell = node["shell"] as JsonObject ?? new JsonObject();
            shell["greeting_style"] = mascot;
            shell["pilot_name"] = pilotName.Equals(Environment.UserName, StringComparison.OrdinalIgnoreCase) ? "" : pilotName;
            node["shell"] = shell;
            File.WriteAllText(MothershipPaths.ConfigJson, node.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }
}
