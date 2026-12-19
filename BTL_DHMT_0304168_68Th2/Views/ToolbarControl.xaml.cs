using System;
using System.Windows;
using System.Windows.Controls;

namespace BTL_DHMT_0304168_68Th2.Views
{
    public partial class ToolbarControl : UserControl
    {
        public event Action? NewModelRequested;
        public event Action? RunAnalysisRequested;
        public event Action<string>? ActionRequested;
        public event Action<string>? ViewPresetRequested;
        public event Action<string>? ZoomRequested;
        public event Action<bool>? NavigationModeChanged;
        public event Action<int>? StoryStepRequested;
        public event Action<string, bool>? ToggleVisualRequested;
        public event Action<bool>? LockChanged;
        public event Action<string>? ToolSelected;

        public ToolbarControl()
        {
            InitializeComponent();
        }

        public void SyncStates(bool isExtruded, bool isPerspective, bool isPanMode, bool isLocked)
        {
            BtnExtrude.IsChecked = isExtruded;
            BtnPerspective.IsChecked = isPerspective;
            BtnPanMode.IsChecked = isPanMode;
            BtnWalkMode.IsChecked = !isPanMode;
            BtnLockModel.IsChecked = isLocked;
        }

        private void OnNewModelClick(object sender, RoutedEventArgs e) => NewModelRequested?.Invoke();
        private void OnRunAnalysisClick(object sender, RoutedEventArgs e) => RunAnalysisRequested?.Invoke();

        private void OnActionClick(object sender, RoutedEventArgs e)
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

        private void OnPanModeClick(object sender, RoutedEventArgs e)
        {
            bool isPan = BtnPanMode.IsChecked == true;
            if (isPan)
            {
                BtnWalkMode.IsChecked = false;
            }
            NavigationModeChanged?.Invoke(isPan);
        }

        private void OnWalkModeClick(object sender, RoutedEventArgs e)
        {
            bool isWalk = BtnWalkMode.IsChecked == true;
            if (isWalk)
            {
                BtnPanMode.IsChecked = false;
            }
            NavigationModeChanged?.Invoke(false);
        }

        private void OnStoryStepClick(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement fe && fe.Tag is string raw && int.TryParse(raw, out int delta))
            {
                StoryStepRequested?.Invoke(delta);
            }
        }

        private void OnTogglePerspectiveClick(object sender, RoutedEventArgs e) =>
            ToggleVisualRequested?.Invoke("Perspective", BtnPerspective.IsChecked == true);

        private void OnToggleExtrudeClick(object sender, RoutedEventArgs e) =>
            ToggleVisualRequested?.Invoke("Extrude", BtnExtrude.IsChecked == true);

        private void OnToggleJointLoadsClick(object sender, RoutedEventArgs e) =>
            ToggleVisualRequested?.Invoke("Joint Loads", BtnJointLoads.IsChecked == true);

        private void OnToggleFrameLoadsClick(object sender, RoutedEventArgs e) =>
            ToggleVisualRequested?.Invoke("Frame Loads", BtnFrameLoads.IsChecked == true);

        private void OnToggleShellLoadsClick(object sender, RoutedEventArgs e) =>
            ToggleVisualRequested?.Invoke("Shell Loads", BtnShellLoads.IsChecked == true);

        private void OnLockToggleClick(object sender, RoutedEventArgs e) =>
            LockChanged?.Invoke(BtnLockModel.IsChecked == true);

        private void OnToolSelectClick(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement fe && fe.Tag is string tool)
            {
                ToolSelected?.Invoke(tool);
            }
        }
    }
}
