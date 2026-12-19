using System;
using System.Windows;
using System.Windows.Controls;

namespace BTL_DHMT_0304168_68Th2.Views
{
    public partial class TopMenuBarControl : UserControl
    {
        public event Action? NewModelRequested;
        public event Action? RunAnalysisRequested;
        public event Action? ExitRequested;
        public event Action? AboutRequested;
        public event Action<string>? ActionRequested;
        public event Action<string>? ViewPresetRequested;
        public event Action<string>? ZoomRequested;
        public event Action<string>? ToolSelected;
        public event Action<string, bool>? ToggleVisualRequested;
        public event Action<string, bool>? TogglePanelRequested;

        public TopMenuBarControl()
        {
            InitializeComponent();
        }

        public void SetVisualStates(bool isExtruded, bool showGrid, bool showSlabs)
        {
            MenuExtrudedView.IsChecked = isExtruded;
            MenuShowGrid.IsChecked = showGrid;
            MenuShowSlabs.IsChecked = showSlabs;
        }

        private void OnNewModelClick(object sender, RoutedEventArgs e) => NewModelRequested?.Invoke();
        private void OnRunAnalysisClick(object sender, RoutedEventArgs e) => RunAnalysisRequested?.Invoke();
        private void OnExitClick(object sender, RoutedEventArgs e) => ExitRequested?.Invoke();
        private void OnAboutClick(object sender, RoutedEventArgs e) => AboutRequested?.Invoke();

        private void OnMenuActionClick(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement fe && fe.Tag is string action)
            {
                ActionRequested?.Invoke(action);
            }
        }

        private void OnViewPresetClick(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement fe && fe.Tag is string preset)
            {
                ViewPresetRequested?.Invoke(preset);
            }
        }

        private void OnZoomClick(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement fe && fe.Tag is string direction)
            {
                ZoomRequested?.Invoke(direction);
            }
        }

        private void OnToolSelectedClick(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement fe && fe.Tag is string tool)
            {
                ToolSelected?.Invoke(tool);
            }
        }

        private void OnToggleVisualClick(object sender, RoutedEventArgs e)
        {
            if (sender is MenuItem mi && mi.Tag is string key)
            {
                ToggleVisualRequested?.Invoke(key, mi.IsChecked);
            }
        }

        private void OnTogglePanelClick(object sender, RoutedEventArgs e)
        {
            if (sender is MenuItem mi && mi.Tag is string panel)
            {
                TogglePanelRequested?.Invoke(panel, mi.IsChecked);
            }
        }
    }
}
