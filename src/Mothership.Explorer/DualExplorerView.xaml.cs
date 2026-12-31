using System.Windows;
using System.Windows.Controls;
using Mothership.Core;

namespace Mothership.Explorer;

public partial class DualExplorerView : UserControl
{
    private ExplorerView _activePane;
    private bool _isDualPane;

    public bool IsDualPane => _isDualPane;
    public string CurrentDirectory => _activePane.CurrentDirectory;

    public event EventHandler<string>? CurrentDirectoryChanged;
    public event EventHandler<string>? SyncActiveTerminalRequested;
    public event EventHandler<TerminalActionRequest>? OpenTerminalActionRequested;
    public event EventHandler<string>? OpenInEditorRequested;
    public event EventHandler<string>? OpenFolderInForgeRequested;
    public event EventHandler<string>? OpenInNotesRequested;
    public event EventHandler<string>? SnoopFolderRequested;
    public event EventHandler<string>? MapTreeRequested;
    public event EventHandler<string>? ForceDeleteRequested;
    public event EventHandler<string>? TranslateFolderRequested;
    public event EventHandler<string>? PreviewInViewerRequested;
    public event EventHandler<string>? QuickPeekRequested;
    public event EventHandler<string>? SelectedFileChanged;
    public event EventHandler<string>? BrowseFolderInInspectorRequested;
    public event EventHandler<(string Path, bool EnqueueOnly)>? PlayInHolodeckRequested;
    public event EventHandler<IReadOnlyList<string>>? SendToAlchemyRequested;

    public DualExplorerView()
    {
        InitializeComponent();
        _activePane = LeftPane;

        WirePane(LeftPane, RightPane);
        WirePane(RightPane, LeftPane);
    }

    private void WirePane(ExplorerView pane, ExplorerView other)
    {
        pane.GetOtherPaneDirectory = () => _isDualPane ? other.CurrentDirectory : null;
        pane.RefreshOtherPane = () =>
        {
            if (_isDualPane) other.RefreshCurrentFolder();
        };

        pane.PaneActivated += (_, _) => SetActivePane(pane);
        pane.CurrentDirectoryChanged += (_, dir) =>
        {
            if (pane == _activePane)
                CurrentDirectoryChanged?.Invoke(this, dir);
        };
        pane.SyncActiveTerminalRequested += (_, dir) => SyncActiveTerminalRequested?.Invoke(this, dir);
        pane.OpenTerminalActionRequested += (_, req) => OpenTerminalActionRequested?.Invoke(this, req);
        pane.OpenInEditorRequested += (_, file) => OpenInEditorRequested?.Invoke(this, file);
        pane.OpenFolderInForgeRequested += (_, dir) => OpenFolderInForgeRequested?.Invoke(this, dir);
        pane.OpenInNotesRequested += (_, file) => OpenInNotesRequested?.Invoke(this, file);
        pane.SnoopFolderRequested += (_, dir) => SnoopFolderRequested?.Invoke(this, dir);
        pane.MapTreeRequested += (_, dir) => MapTreeRequested?.Invoke(this, dir);
        pane.ForceDeleteRequested += (_, path) => ForceDeleteRequested?.Invoke(this, path);
        pane.TranslateFolderRequested += (_, dir) => TranslateFolderRequested?.Invoke(this, dir);
        pane.PreviewInViewerRequested += (_, file) => PreviewInViewerRequested?.Invoke(this, file);
        pane.QuickPeekRequested += (_, file) => QuickPeekRequested?.Invoke(this, file);
        pane.SelectedFileChanged += (_, file) => SelectedFileChanged?.Invoke(this, file);
        pane.BrowseFolderInInspectorRequested += (_, dir) => BrowseFolderInInspectorRequested?.Invoke(this, dir);
        pane.PlayInHolodeckRequested += (_, req) => PlayInHolodeckRequested?.Invoke(this, req);
        pane.SendToAlchemyRequested += (_, paths) => SendToAlchemyRequested?.Invoke(this, paths);
    }

    public void AttachDatabase(MothershipDatabase db)
    {
        LeftPane.AttachDatabase(db);
        RightPane.AttachDatabase(db);
    }

    public void ApplyWatermark(AppearanceSettings appearance)
    {
        LeftPane.ApplyWatermark(appearance);
        RightPane.ApplyWatermark(appearance);
    }

    public void RefreshFavorites()
    {
        LeftPane.RefreshFavorites();
        RightPane.RefreshFavorites();
    }

    public void NavigateTo(string path)
    {
        _activePane.NavigateTo(path);
    }

    public void SetDefaultDirectory(string path)
    {
        LeftPane.SetDefaultDirectory(path);
        RightPane.SetDefaultDirectory(path);
    }

    public void ExportSession(WorkspaceSessionState state)
    {
        var (leftPaths, leftIdx) = LeftPane.ExportTabs();
        var (rightPaths, rightIdx) = RightPane.ExportTabs();
        state.DualPane = _isDualPane;
        state.LeftExplorerTabs = leftPaths;
        state.LeftExplorerActiveIndex = leftIdx;
        state.RightExplorerTabs = rightPaths;
        state.RightExplorerActiveIndex = rightIdx;
    }

    public void RestoreSession(WorkspaceSessionState state)
    {
        LeftPane.RestoreTabs(state.LeftExplorerTabs, state.LeftExplorerActiveIndex);
        RightPane.RestoreTabs(state.RightExplorerTabs, state.RightExplorerActiveIndex);
    }

    public void SetDualPane(bool enabled)
    {
        _isDualPane = enabled;

        if (enabled)
        {
            SplitterCol.Width = new GridLength(8);
            RightCol.Width = new GridLength(1, GridUnitType.Star);
            PaneSplitter.Visibility = Visibility.Visible;
            RightPane.Visibility = Visibility.Visible;

            // Keep both panes roomy: Left keeps Sidebar, Right focuses on files without duplicate sidebar
            LeftPane.SetChromeVisibility(showSidebar: true, showPreview: false);
            RightPane.SetChromeVisibility(showSidebar: false, showPreview: false);

            SetActivePane(_activePane);
        }
        else
        {
            SplitterCol.Width = new GridLength(0);
            RightCol.Width = new GridLength(0);
            PaneSplitter.Visibility = Visibility.Collapsed;
            RightPane.Visibility = Visibility.Collapsed;

            LeftPane.SetChromeVisibility(showSidebar: true, showPreview: true);
            _activePane = LeftPane;
            LeftPane.SetActiveHighlight(false);
            RightPane.SetActiveHighlight(false);
        }
    }

    private void SetActivePane(ExplorerView pane)
    {
        _activePane = pane;
        if (_isDualPane)
        {
            LeftPane.SetActiveHighlight(pane == LeftPane);
            RightPane.SetActiveHighlight(pane == RightPane);
        }
        else
        {
            LeftPane.SetActiveHighlight(false);
            RightPane.SetActiveHighlight(false);
        }
    }
}
