using System;
using System.Windows;

namespace BTL_DHMT_0304168_68Th2
{
    public partial class MainWindow : Window
    {
        private static readonly string[] UnitPresets = { "Units", "kN, m, C", "kip, ft, F", "N, mm, C" };

        private int _unitIndex;
        private bool _showExplorer = true;
        private bool _showProperties = true;

        public MainWindow()
        {
            InitializeComponent();
            WireEvents();
        }

        private void WireEvents()
        {
            // Top Menu Bar
            TopMenuBar.NewModelRequested += HandleNewModel;
            TopMenuBar.RunAnalysisRequested += () => MainStatusBar.SetStatus("Run Analysis");
            TopMenuBar.ExitRequested += Close;
            TopMenuBar.AboutRequested += ShowAbout;
            TopMenuBar.ActionRequested += msg => MainStatusBar.SetStatus(msg);
            TopMenuBar.ViewPresetRequested += HandleViewPreset;
            TopMenuBar.ZoomRequested += HandleZoom;
            TopMenuBar.ToolSelected += tool => MainStatusBar.SetStatus($"Tool: {tool}");
            TopMenuBar.ToggleVisualRequested += (key, enabled) =>
                MainStatusBar.SetStatus($"{key}: {(enabled ? "On" : "Off")}");
            TopMenuBar.TogglePanelRequested += TogglePanelVisibility;

            // Toolbar
            MainToolbar.NewModelRequested += HandleNewModel;
            MainToolbar.RunAnalysisRequested += () => MainStatusBar.SetStatus("Run Analysis");
            MainToolbar.ActionRequested += msg => MainStatusBar.SetStatus(msg);
            MainToolbar.ViewPresetRequested += HandleViewPreset;
            MainToolbar.ZoomRequested += HandleZoom;
            MainToolbar.NavigationModeChanged += isPan =>
            {
                MainViewport.SetPanMode(isPan);
                MainStatusBar.SetStatus(isPan ? "Tool: Pan" : "Tool: Rotate 3D");
            };
            MainToolbar.StoryStepRequested += delta =>
                MainStatusBar.SetStatus(delta > 0 ? "Story Up" : "Story Down");
            MainToolbar.ToggleVisualRequested += (key, enabled) =>
                MainStatusBar.SetStatus($"{key}: {(enabled ? "On" : "Off")}");
            MainToolbar.LockChanged += locked =>
                MainStatusBar.SetStatus(locked ? "Model Locked" : "Model Unlocked");
            MainToolbar.ToolSelected += tool => MainStatusBar.SetStatus($"Tool: {tool}");

            // Properties -> Viewport (dựng sẵn cả 2D và 3D, giữ view 2D)
            PropertiesPanel.GenerateModelRequested += (spanX, spanY, storyHeights) =>
            {
                if (!MainViewport.TryDrawGrid(spanX, spanY, out string status2D))
                {
                    PropertiesPanel.SetGridStatus(status2D);
                    MainStatusBar.SetStatus("Invalid grid spans");
                    return;
                }

                string heights = string.IsNullOrWhiteSpace(storyHeights) ? "3.6 3.6 3.6" : storyHeights;
                bool ok3D = MainViewport.TryBuild3DGrid(spanX, spanY, heights, out string status3D);

                MainViewport.SetViewMode(false);

                string combined = ok3D ? $"{status2D} | {status3D}" : $"{status2D} | {status3D}";
                PropertiesPanel.SetGridStatus(combined);
                MainStatusBar.SetStatus(combined);
            };

            // Status Bar
            MainStatusBar.UnitsCycleRequested += CycleUnits;
        }

        private void HandleNewModel()
        {
            if (!_showProperties)
                TogglePanelVisibility("Properties", true);

            PropertiesPanel.ShowNewModelForm();
            MainViewport.SetViewMode(false);
            MainStatusBar.SetStatus("New Model: Enter X/Y spans in Properties");
        }

        private void HandleViewPreset(string preset)
        {
            string normalized = preset.Replace("-", "").Trim();
            bool is3D = normalized.Equals("3D", StringComparison.OrdinalIgnoreCase);

            MainViewport.SetViewMode(is3D);
            MainStatusBar.SetStatus($"View: {preset}");
        }

        private void HandleZoom(string dir)
        {
            bool zoomIn = dir.Contains("In", StringComparison.OrdinalIgnoreCase);
            MainViewport.Zoom(zoomIn);
            MainStatusBar.SetStatus($"Zoom {dir}");
        }

        private void TogglePanelVisibility(string panel, bool visible)
        {
            if (panel == "Explorer") _showExplorer = visible;
            if (panel == "Properties") _showProperties = visible;

            if (!_showExplorer && !_showProperties)
            {
                ColLeftPanel.Width = new GridLength(0);
                ColLeftPanel.MinWidth = 0;
                LeftPanelContainer.Visibility = Visibility.Collapsed;
                return;
            }

            LeftPanelContainer.Visibility = Visibility.Visible;
            ColLeftPanel.MinWidth = 180;
            if (ColLeftPanel.Width.Value < 10)
                ColLeftPanel.Width = new GridLength(280);

            RowModelExplorer.Height = _showExplorer ? new GridLength(336, GridUnitType.Star) : new GridLength(0);
            RowModelExplorer.MinHeight = _showExplorer ? 120 : 0;
            RowProperties.Height = _showProperties ? new GridLength(360, GridUnitType.Star) : new GridLength(0);
            RowProperties.MinHeight = _showProperties ? 120 : 0;
        }

        private void CycleUnits()
        {
            _unitIndex = (_unitIndex + 1) % UnitPresets.Length;
            MainStatusBar.SetUnits(UnitPresets[_unitIndex]);
        }

        private void ShowAbout()
        {
            MessageBox.Show(
                "MiniProject3D - ETABS Concept UI\nWPF (.NET 8)",
                "About MiniProject3D",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
    }
}