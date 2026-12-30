using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using Mothership.Audio;
using Mothership.Core;

namespace Mothership.App;

public partial class RoutinesView : UserControl
{
    private readonly MothershipDatabase _db;
    private readonly ThemeService _themes;
    private readonly AudioControlService _audio;
    private List<WorkspaceRoutine> _routines = [];
    private WorkspaceRoutine? _selected;

    public event EventHandler<WorkspaceRoutine>? RunRoutineRequested;

    public RoutinesView(MothershipDatabase db, ThemeService themes, AudioControlService audio)
    {
        InitializeComponent();
        _db = db;
        _themes = themes;
        _audio = audio;
        RefreshAll();
    }

    public void RefreshAll()
    {
        _routines = RoutineStore.Load(_db);

        ComboTheme.Items.Clear();
        ComboTheme.Items.Add("(No theme change)");
        foreach (var t in _themes.AvailableThemes)
            ComboTheme.Items.Add(t.Id);

        ComboAudioProfile.Items.Clear();
        ComboAudioProfile.Items.Add("(No audio profile change)");
        foreach (var p in _audio.LoadProfiles())
            ComboAudioProfile.Items.Add(p.Name);

        if (_selected is null || !_routines.Any(r => r.Id == _selected.Id))
            _selected = _routines.FirstOrDefault();

        RenderCards();
        LoadSelectedToEditor();
    }

    private void RenderCards()
    {
        RoutinesListPanel.Children.Clear();
        foreach (var routine in _routines)
        {
            var r = routine;
            bool active = _selected?.Id == r.Id;

            var card = new Border
            {
                Background = (Brush)Application.Current.Resources[active ? "BrushHover" : "BrushPanelElevated"],
                BorderBrush = (Brush)Application.Current.Resources[active ? "BrushAccentPrimary" : "BrushBorderSubtle"],
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 0, 0, 7),
                Cursor = Cursors.Hand,
            };

            var dp = new DockPanel();
            var runBtn = new Button
            {
                Content = "▶",
                Style = (Style)Resources["RtAccentBtn"],
                Padding = new Thickness(9, 4, 9, 4),
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = $"Run '{r.Name}' now",
            };
            DockPanel.SetDock(runBtn, Dock.Right);
            runBtn.Click += (_, e) =>
            {
                e.Handled = true;
                RunRoutineRequested?.Invoke(this, r);
                TxtRoutineStatus.Text = $"▶ Launched scene '{r.Name}'";
            };
            dp.Children.Add(runBtn);

            var info = new StackPanel();
            info.Children.Add(new TextBlock
            {
                Text = $"{r.Icon}  {r.Name}",
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = (Brush)Application.Current.Resources["BrushTextPrimary"],
            });
            info.Children.Add(new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(r.Description) ? "Custom workspace scene" : r.Description,
                FontSize = 10,
                Foreground = (Brush)Application.Current.Resources["BrushTextMuted"],
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 2, 0, 0),
            });
            dp.Children.Add(info);

            card.Child = dp;
            card.MouseLeftButtonUp += (_, _) =>
            {
                _selected = r;
                RenderCards();
                LoadSelectedToEditor();
            };
            RoutinesListPanel.Children.Add(card);
        }
    }

    private void LoadSelectedToEditor()
    {
        EditorPanel.IsEnabled = _selected is not null;
        if (_selected is null) return;

        TxtIcon.Text = _selected.Icon;
        TxtName.Text = _selected.Name;
        TxtDesc.Text = _selected.Description;
        ComboTheme.SelectedItem = string.IsNullOrWhiteSpace(_selected.ThemeId) ? "(No theme change)" : _selected.ThemeId;
        if (ComboTheme.SelectedIndex < 0) ComboTheme.SelectedIndex = 0;

        ComboAudioProfile.SelectedItem = string.IsNullOrWhiteSpace(_selected.AudioProfile) ? "(No audio profile change)" : _selected.AudioProfile;
        if (ComboAudioProfile.SelectedIndex < 0) ComboAudioProfile.SelectedIndex = 0;

        TxtExplorerFolder.Text = _selected.ExplorerFolder;
        TxtForgeFolder.Text = _selected.ForgeFolder;
        TxtHolodeckUrl.Text = _selected.HolodeckUrl;
        ChkJiggler.IsChecked = _selected.EngageJiggler;
        ChkFocus.IsChecked = _selected.StartFocusTimer;
        TxtLaunchTargets.Text = string.Join(Environment.NewLine, _selected.LaunchTargets);
    }

    private void CommitEditorToSelected()
    {
        if (_selected is null) return;
        _selected.Icon = string.IsNullOrWhiteSpace(TxtIcon.Text) ? "✦" : TxtIcon.Text.Trim();
        _selected.Name = string.IsNullOrWhiteSpace(TxtName.Text) ? "Untitled Scene" : TxtName.Text.Trim();
        _selected.Description = TxtDesc.Text.Trim();
        _selected.ThemeId = ComboTheme.SelectedIndex <= 0 ? "" : ComboTheme.SelectedItem?.ToString() ?? "";
        _selected.AudioProfile = ComboAudioProfile.SelectedIndex <= 0 ? "" : ComboAudioProfile.SelectedItem?.ToString() ?? "";
        _selected.ExplorerFolder = TxtExplorerFolder.Text.Trim();
        _selected.ForgeFolder = TxtForgeFolder.Text.Trim();
        _selected.HolodeckUrl = TxtHolodeckUrl.Text.Trim();
        _selected.EngageJiggler = ChkJiggler.IsChecked == true;
        _selected.StartFocusTimer = ChkFocus.IsChecked == true;
        _selected.LaunchTargets = TxtLaunchTargets.Text
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();

        RoutineStore.Save(_db, _routines);
        RenderCards();
    }

    private void BtnNewRoutine_Click(object sender, RoutedEventArgs e)
    {
        var r = new WorkspaceRoutine { Icon = "✦", Name = "New Scene", Description = "Custom 1-click workspace setup" };
        _routines.Add(r);
        _selected = r;
        RoutineStore.Save(_db, _routines);
        RenderCards();
        LoadSelectedToEditor();
        TxtRoutineStatus.Text = "Created new scene — configure & click Save";
    }

    private void BtnSaveSelected_Click(object sender, RoutedEventArgs e)
    {
        CommitEditorToSelected();
        TxtRoutineStatus.Text = $"✓ Saved '{_selected?.Name}'";
    }

    private void BtnRunSelected_Click(object sender, RoutedEventArgs e)
    {
        CommitEditorToSelected();
        if (_selected is null) return;
        RunRoutineRequested?.Invoke(this, _selected);
        TxtRoutineStatus.Text = $"▶ Launched scene '{_selected.Name}'";
    }

    private void BtnDeleteSelected_Click(object sender, RoutedEventArgs e)
    {
        if (_selected is null) return;
        _routines.RemoveAll(r => r.Id == _selected.Id);
        RoutineStore.Save(_db, _routines);
        _selected = _routines.FirstOrDefault();
        RenderCards();
        LoadSelectedToEditor();
        TxtRoutineStatus.Text = "Deleted scene";
    }

    private void BtnPickExplorerFolder_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "Select Explorer Folder for Scene" };
        if (dlg.ShowDialog() == true) TxtExplorerFolder.Text = dlg.FolderName;
    }

    private void BtnPickForgeFolder_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "Select Forge Workspace Folder for Scene" };
        if (dlg.ShowDialog() == true) TxtForgeFolder.Text = dlg.FolderName;
    }
}
