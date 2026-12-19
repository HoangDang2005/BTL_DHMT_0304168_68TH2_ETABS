using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using BTL_DHMT_0304168_68Th2.Models;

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
            KeyDown += MainWindow_KeyDown;
            WireEvents();
        }

        private void WireEvents()
        {
            // Top Menu Bar
            TopMenuBar.NewModelRequested += HandleNewModel;
            TopMenuBar.RunAnalysisRequested += () => MainStatusBar.SetStatus("Run Analysis");
            TopMenuBar.ExitRequested += Close;
            TopMenuBar.AboutRequested += ShowAbout;
            TopMenuBar.ActionRequested += HandleAction;
            TopMenuBar.ViewPresetRequested += HandleViewPreset;
            TopMenuBar.ZoomRequested += HandleZoom;
            TopMenuBar.ToolSelected += HandleToolSelected;
            TopMenuBar.ToggleVisualRequested += (key, enabled) =>
                MainStatusBar.SetStatus($"{key}: {(enabled ? "On" : "Off")}");
            TopMenuBar.TogglePanelRequested += TogglePanelVisibility;

            // Toolbar
            MainToolbar.NewModelRequested += HandleNewModel;
            MainToolbar.RunAnalysisRequested += () => MainStatusBar.SetStatus("Run Analysis");
            MainToolbar.ActionRequested += HandleAction;
            MainToolbar.ViewPresetRequested += HandleViewPreset;
            MainToolbar.ZoomRequested += HandleZoom;
            MainToolbar.NavigationModeChanged += isPan =>
            {
                MainViewport.SetPanMode(isPan);
                MainStatusBar.SetStatus(isPan ? "Tool: Pan" : "Tool: Select / Orbit");
            };
            MainToolbar.StoryStepRequested += delta =>
            {
                int idx = MainViewport.StepStory(delta);   // trạng thái hiển thị do viewport báo qua StatusMessageChanged
                if (idx >= 0)
                {
                    PropertiesPanel.SyncStorySelection(idx);
                    ModelExplorer.SelectStory(idx);
                }
            };
            MainToolbar.ToggleVisualRequested += (key, enabled) =>
                MainStatusBar.SetStatus($"{key}: {(enabled ? "On" : "Off")}");
            MainToolbar.LockChanged += locked =>
                MainStatusBar.SetStatus(locked ? "Model Locked" : "Model Unlocked");
            MainToolbar.ToolSelected += HandleToolSelected;

            // Viewport -> ModelExplorer / Properties / StatusBar
            MainViewport.StatusMessageChanged += msg => MainStatusBar.SetStatus(msg);
            MainViewport.ToolModeChanged += mode => PropertiesPanel.SyncToolMode(mode);
            MainViewport.StoryOptionsChanged += options => PropertiesPanel.SetStoryOptions(options);
            MainViewport.ModelSummaryChanged += (cols, beams, slabs) => PropertiesPanel.SetModelSummary(cols, beams, slabs);
            MainViewport.ModelChanged += (stories, elements) => ModelExplorer.UpdateModel(stories, elements);
            MainViewport.SelectionChanged += selected =>
            {
                PropertiesPanel.UpdateSelection(selected);
                ModelExplorer.SyncSelection(selected);
            };

            // ModelExplorer -> Viewport / Properties
            ModelExplorer.ElementSelected += el => MainViewport.SelectSingleElement(el);
            ModelExplorer.StorySelected += idx =>
            {
                MainViewport.SetActiveStory(idx);
                PropertiesPanel.SyncStorySelection(idx);
            };

            // Properties -> Viewport
            PropertiesPanel.GenerateModelRequested += (spanX, spanY, storyHeights) =>
            {
                if (!MainViewport.TryDrawGrid(spanX, spanY, out string status2D))
                {
                    PropertiesPanel.SetGridStatus(status2D);
                    MainStatusBar.SetStatus("Invalid grid spans");
                    return;
                }

                string heights = string.IsNullOrWhiteSpace(storyHeights) ? "3.6 3.6 3.6" : storyHeights;
                MainViewport.TryBuild3DGrid(spanX, spanY, heights, out string status3D);

                MainViewport.SetViewMode(false);
                MainViewport.SetToolMode(ViewportToolMode.DrawColumn);

                string combined = $"{status2D} | {status3D}";
                PropertiesPanel.SetGridStatus(combined);
                MainStatusBar.SetStatus(combined);
            };
            PropertiesPanel.UpdateModelRequested += (spanX, spanY, storyHeights) =>
            {
                string heights = string.IsNullOrWhiteSpace(storyHeights) ? "3.6 3.6 3.6" : storyHeights;
                bool ok = MainViewport.TryUpdateGrid(spanX, spanY, heights, out string status);
                PropertiesPanel.SetGridStatus(status);
                MainStatusBar.SetStatus(status);
                if (ok)
                {
                    // Combo tầng bị dựng lại → đồng bộ với tầng đang làm việc của viewport
                    PropertiesPanel.SyncStorySelection(MainViewport.ActiveStoryIndex);
                    ModelExplorer.SelectStory(MainViewport.ActiveStoryIndex);
                }
            };
            PropertiesPanel.ToolModeRequested += mode => MainViewport.SetToolMode(mode);
            PropertiesPanel.StorySelectionChanged += idx => MainViewport.SetActiveStory(idx);
            PropertiesPanel.SectionSizesChanged += (cw, cd, bw, bh, st) => MainViewport.SetSectionSizes(cw, cd, bw, bh, st);
            PropertiesPanel.ConcreteGradesChanged += (cg, bg, sg) => MainViewport.SetConcreteGrades(cg, bg, sg);
            PropertiesPanel.EditSelectedRequested += (name, d1, d2, grade) => MainViewport.ApplyEditToSelected(name, d1, d2, grade);
            PropertiesPanel.DeleteSelectedRequested += () => MainViewport.DeleteSelected();

            // Status Bar
            MainStatusBar.UnitsCycleRequested += CycleUnits;
        }

        private void HandleAction(string action)
        {
            switch (action)
            {
                case "Undo":
                    MainViewport.Undo();
                    break;
                case "Redo":
                    MainViewport.Redo();
                    break;
                case "Delete":
                    MainViewport.DeleteSelected();
                    break;
                default:
                    MainStatusBar.SetStatus(action);
                    break;
            }
        }

        private void HandleToolSelected(string tool)
        {
            switch (tool)
            {
                case "Select":
                    MainViewport.SetToolMode(ViewportToolMode.Select);
                    break;
                case "DrawColumn":
                    MainViewport.SetToolMode(ViewportToolMode.DrawColumn);
                    break;
                case "DrawBeam":
                    MainViewport.SetToolMode(ViewportToolMode.DrawBeam);
                    break;
                case "DrawSlab":
                    MainViewport.SetToolMode(ViewportToolMode.DrawSlab);
                    break;
                default:
                    MainStatusBar.SetStatus($"Tool: {tool}");
                    break;
            }
        }

        private void MainWindow_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.OriginalSource is TextBox) return;

            if (e.Key == Key.Z && Keyboard.Modifiers == ModifierKeys.Control)
            {
                MainViewport.Undo();
                e.Handled = true;
            }
            else if (e.Key == Key.Y && Keyboard.Modifiers == ModifierKeys.Control)
            {
                MainViewport.Redo();
                e.Handled = true;
            }
            else if (e.Key == Key.Delete)
            {
                MainViewport.DeleteSelected();
                e.Handled = true;
            }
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
            if (normalized.Equals("Reset", StringComparison.OrdinalIgnoreCase))
            {
                MainViewport.ResetView();
                MainStatusBar.SetStatus("View: Reset");
                return;
            }

            if (normalized.Equals("Elevation", StringComparison.OrdinalIgnoreCase))
            {
                if (MainViewport.SetElevationView())
                    MainStatusBar.SetStatus("View: Elevation 2D (mặt đứng) - chọn trục ở góc phải trên hoặc PageUp/PageDown");
                return;
            }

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
