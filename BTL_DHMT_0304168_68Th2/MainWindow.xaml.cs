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
            TopMenuBar.NewModelRequested += () => MainStatusBar.SetStatus("New Model");
            TopMenuBar.RunAnalysisRequested += () => MainStatusBar.SetStatus("Run Analysis");
            TopMenuBar.ExitRequested += Close;
            TopMenuBar.AboutRequested += ShowAbout;
            TopMenuBar.ActionRequested += msg => MainStatusBar.SetStatus(msg);
            TopMenuBar.ViewPresetRequested += preset => MainStatusBar.SetStatus($"View: {preset}");
            TopMenuBar.ZoomRequested += dir => MainStatusBar.SetStatus($"Zoom {dir}");
            TopMenuBar.ToolSelected += tool => MainStatusBar.SetStatus($"Tool: {tool}");
            TopMenuBar.ToggleVisualRequested += (key, enabled) =>
                MainStatusBar.SetStatus($"{key}: {(enabled ? "On" : "Off")}");
            TopMenuBar.TogglePanelRequested += TogglePanelVisibility;

            // Toolbar
            MainToolbar.NewModelRequested += () => MainStatusBar.SetStatus("New Model");
            MainToolbar.RunAnalysisRequested += () => MainStatusBar.SetStatus("Run Analysis");
            MainToolbar.ActionRequested += msg => MainStatusBar.SetStatus(msg);
            MainToolbar.ViewPresetRequested += preset => MainStatusBar.SetStatus($"View: {preset}");
            MainToolbar.ZoomRequested += dir => MainStatusBar.SetStatus($"Zoom {dir}");
            MainToolbar.NavigationModeChanged += isPan =>
                MainStatusBar.SetStatus(isPan ? "Tool: Pan" : "Tool: Rotate 3D");
            MainToolbar.StoryStepRequested += delta =>
                MainStatusBar.SetStatus(delta > 0 ? "Story Up" : "Story Down");
            MainToolbar.ToggleVisualRequested += (key, enabled) =>
                MainStatusBar.SetStatus($"{key}: {(enabled ? "On" : "Off")}");
            MainToolbar.LockChanged += locked =>
                MainStatusBar.SetStatus(locked ? "Model Locked" : "Model Unlocked");
            MainToolbar.ToolSelected += tool => MainStatusBar.SetStatus($"Tool: {tool}");

            // Status Bar
            MainStatusBar.UnitsCycleRequested += CycleUnits;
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
            {
                ColLeftPanel.Width = new GridLength(280);
            }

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
