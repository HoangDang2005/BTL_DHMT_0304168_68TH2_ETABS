using System;
using System.Windows;
using System.Windows.Controls;

namespace BTL_DHMT_0304168_68Th2.Views
{
    public partial class StatusBarControl : UserControl
    {
        public event Action? UnitsCycleRequested;

        public StatusBarControl()
        {
            InitializeComponent();
        }

        public void SetStatus(string message) => TxtStatusMessage.Text = message;

        public void SetUnits(string units) => BtnUnits.Content = units;

        private void OnUnitsButtonClick(object sender, RoutedEventArgs e) => UnitsCycleRequested?.Invoke();
    }
}
