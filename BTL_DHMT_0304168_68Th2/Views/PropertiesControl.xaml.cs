using System;
using System.Windows;
using System.Windows.Controls;

namespace BTL_DHMT_0304168_68Th2.Views
{
    public partial class PropertiesControl : UserControl
    {
        public event Action<string, string, string>? GenerateModelRequested;

        public PropertiesControl()
        {
            InitializeComponent();
        }

        public void ShowNewModelForm()
        {
            DefaultPropertiesPanel.Visibility = Visibility.Collapsed;
            NewModelGridPanel.Visibility = Visibility.Visible;
            TxtStatus.Text = string.Empty;
        }

        public void SetGridStatus(string message)
        {
            TxtStatus.Text = message;
        }

        private void BtnDraw_Click(object sender, RoutedEventArgs e)
        {
            GenerateModelRequested?.Invoke(TxtSpanX.Text, TxtSpanY.Text, TxtStoryHeights.Text);
        }
    }
}