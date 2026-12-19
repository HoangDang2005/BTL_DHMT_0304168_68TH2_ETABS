using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using BTL_DHMT_0304168_68Th2.Models;

namespace BTL_DHMT_0304168_68Th2.Views
{
    public partial class PropertiesControl : UserControl
    {
        private bool _syncingTool;
        private bool _syncingStory;

        public event Action<string, string, string>? GenerateModelRequested;
        public event Action<ViewportToolMode>? ToolModeRequested;
        public event Action<int>? StorySelectionChanged;
        public event Action<double, double, double, double, double>? SectionSizesChanged;
        public event Action<string, string, string>? ConcreteGradesChanged;
        public event Action<string?, double?, double?, string?>? EditSelectedRequested;
        public event Action? DeleteSelectedRequested;
        public event Action? UndoRequested;
        public event Action? RedoRequested;
        public event Action? ClearElementsRequested;

        public PropertiesControl()
        {
            InitializeComponent();

            foreach (ComboBox cmb in new[] { CmbColGrade, CmbBeamGrade, CmbSlabGrade, CmbSelGrade })
                cmb.ItemsSource = ConcreteGrades.All;
            CmbColGrade.SelectedItem = ConcreteGrades.Default;
            CmbBeamGrade.SelectedItem = ConcreteGrades.Default;
            CmbSlabGrade.SelectedItem = ConcreteGrades.Default;

            UpdateToolPanels(ViewportToolMode.Select);
        }

        /// <summary>Chỉ hiện các ô nhập thuộc về công cụ đang chọn (Cột / Dầm / Sàn).</summary>
        private void UpdateToolPanels(ViewportToolMode mode)
        {
            if (PanelColumnProps == null) return;
            PanelColumnProps.Visibility = mode == ViewportToolMode.DrawColumn ? Visibility.Visible : Visibility.Collapsed;
            PanelBeamProps.Visibility = mode == ViewportToolMode.DrawBeam ? Visibility.Visible : Visibility.Collapsed;
            PanelSlabProps.Visibility = mode == ViewportToolMode.DrawSlab ? Visibility.Visible : Visibility.Collapsed;
            TxtToolHint.Visibility = mode == ViewportToolMode.Select ? Visibility.Visible : Visibility.Collapsed;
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

        public void SetModelSummary(int columnCount, int beamCount, int slabCount)
        {
            TxtSummary.Text = $"Đã vẽ: {columnCount} cột, {beamCount} dầm, {slabCount} sàn";
        }

        public void SyncToolMode(ViewportToolMode mode)
        {
            _syncingTool = true;
            RbSelect.IsChecked = mode == ViewportToolMode.Select;
            RbColumn.IsChecked = mode == ViewportToolMode.DrawColumn;
            RbBeam.IsChecked = mode == ViewportToolMode.DrawBeam;
            RbSlab.IsChecked = mode == ViewportToolMode.DrawSlab;
            _syncingTool = false;
            UpdateToolPanels(mode);
        }

        public void SetStoryOptions(IReadOnlyList<StoryOption> options)
        {
            _syncingStory = true;
            CmbStory.ItemsSource = options;
            CmbStory.SelectedIndex = options.Count > 0 ? 0 : -1;
            _syncingStory = false;
        }

        public void SyncStorySelection(int storyIndex)
        {
            if (CmbStory.ItemsSource is not IEnumerable<StoryOption> items) return;
            StoryOption? target = items.FirstOrDefault(o => o.Index == storyIndex);
            if (target == null) return;
            _syncingStory = true;
            CmbStory.SelectedItem = target;
            _syncingStory = false;
        }

        public void UpdateSelection(IReadOnlyList<IStructuralElement> selected)
        {
            if (selected.Count == 0)
            {
                SelectionEditorPanel.Visibility = Visibility.Collapsed;
                return;
            }

            SelectionEditorPanel.Visibility = Visibility.Visible;
            var inv = CultureInfo.InvariantCulture;

            // Mác bê tông: hiện giá trị chung, để trống nếu các cấu kiện khác mác nhau
            string firstGrade = selected[0].ConcreteGrade;
            CmbSelGrade.SelectedItem = selected.All(x => x.ConcreteGrade == firstGrade) ? firstGrade : null;

            if (selected.Count == 1)
            {
                IStructuralElement el = selected[0];
                TxtSelTitle.Text = $"Đang chọn: {el.TypeName} {el.Name}";
                TxtSelName.Text = el.Name;
                TxtSelName.IsEnabled = true;

                switch (el)
                {
                    case ColumnRecord c:
                        SelDimsGrid.Visibility = Visibility.Visible;
                        PanelSelDim2.Visibility = Visibility.Visible;
                        LblSelDim1.Text = "Rộng b (m)";
                        LblSelDim2.Text = "Sâu h (m)";
                        TxtSelDim1.Text = c.Width.ToString("0.###", inv);
                        TxtSelDim2.Text = c.Depth.ToString("0.###", inv);
                        break;
                    case BeamRecord b:
                        SelDimsGrid.Visibility = Visibility.Visible;
                        PanelSelDim2.Visibility = Visibility.Visible;
                        LblSelDim1.Text = "Rộng b (m)";
                        LblSelDim2.Text = "Cao h (m)";
                        TxtSelDim1.Text = b.Width.ToString("0.###", inv);
                        TxtSelDim2.Text = b.Height.ToString("0.###", inv);
                        break;
                    case SlabRecord s:
                        SelDimsGrid.Visibility = Visibility.Visible;
                        PanelSelDim2.Visibility = Visibility.Collapsed;
                        LblSelDim1.Text = "Dày t (m)";
                        TxtSelDim1.Text = s.Thickness.ToString("0.###", inv);
                        TxtSelDim2.Text = string.Empty;
                        break;
                }
            }
            else
            {
                bool allCols = selected.All(x => x is ColumnRecord);
                bool allBeams = selected.All(x => x is BeamRecord);
                bool allSlabs = selected.All(x => x is SlabRecord);

                TxtSelTitle.Text = $"Đang chọn {selected.Count} cấu kiện";
                TxtSelName.Text = "(nhiều cấu kiện)";
                TxtSelName.IsEnabled = false;

                if (allCols)
                {
                    var c = (ColumnRecord)selected[0];
                    SelDimsGrid.Visibility = Visibility.Visible;
                    PanelSelDim2.Visibility = Visibility.Visible;
                    LblSelDim1.Text = "Cột b (m)";
                    LblSelDim2.Text = "Cột h (m)";
                    TxtSelDim1.Text = c.Width.ToString("0.###", inv);
                    TxtSelDim2.Text = c.Depth.ToString("0.###", inv);
                }
                else if (allBeams)
                {
                    var b = (BeamRecord)selected[0];
                    SelDimsGrid.Visibility = Visibility.Visible;
                    PanelSelDim2.Visibility = Visibility.Visible;
                    LblSelDim1.Text = "Dầm b (m)";
                    LblSelDim2.Text = "Dầm h (m)";
                    TxtSelDim1.Text = b.Width.ToString("0.###", inv);
                    TxtSelDim2.Text = b.Height.ToString("0.###", inv);
                }
                else if (allSlabs)
                {
                    var s = (SlabRecord)selected[0];
                    SelDimsGrid.Visibility = Visibility.Visible;
                    PanelSelDim2.Visibility = Visibility.Collapsed;
                    LblSelDim1.Text = "Dày t (m)";
                    TxtSelDim1.Text = s.Thickness.ToString("0.###", inv);
                    TxtSelDim2.Text = string.Empty;
                }
                else
                {
                    SelDimsGrid.Visibility = Visibility.Collapsed;
                }
            }
        }

        private void BtnDraw_Click(object sender, RoutedEventArgs e)
        {
            RaiseSectionSizes();
            RaiseConcreteGrades();
            GenerateModelRequested?.Invoke(TxtSpanX.Text, TxtSpanY.Text, TxtStoryHeights.Text);
        }

        private void RbTool_Checked(object sender, RoutedEventArgs e)
        {
            if (_syncingTool || !IsLoaded) return;
            ViewportToolMode mode = sender == RbColumn
                ? ViewportToolMode.DrawColumn
                : sender == RbBeam
                    ? ViewportToolMode.DrawBeam
                    : sender == RbSlab
                        ? ViewportToolMode.DrawSlab
                        : ViewportToolMode.Select;

            UpdateToolPanels(mode);
            RaiseSectionSizes();
            RaiseConcreteGrades();
            ToolModeRequested?.Invoke(mode);
        }

        private void CmbStory_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_syncingStory) return;
            if (CmbStory.SelectedItem is StoryOption opt)
                StorySelectionChanged?.Invoke(opt.Index);
        }

        private void SectionBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (!IsLoaded) return;
            RaiseSectionSizes();
        }

        private void RaiseSectionSizes()
        {
            if (TryParsePositive(TxtColWidth?.Text, out double colW) &&
                TryParsePositive(TxtColDepth?.Text, out double colD) &&
                TryParsePositive(TxtBeamWidth?.Text, out double beamW) &&
                TryParsePositive(TxtBeamHeight?.Text, out double beamH) &&
                TryParsePositive(TxtSlabThickness?.Text, out double slabT))
            {
                SectionSizesChanged?.Invoke(colW, colD, beamW, beamH, slabT);
            }
        }

        private void GradeBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!IsLoaded) return;
            RaiseConcreteGrades();
        }

        private void RaiseConcreteGrades()
        {
            if (CmbColGrade?.SelectedItem is string cg &&
                CmbBeamGrade?.SelectedItem is string bg &&
                CmbSlabGrade?.SelectedItem is string sg)
            {
                ConcreteGradesChanged?.Invoke(cg, bg, sg);
            }
        }

        private void BtnApplyEdit_Click(object sender, RoutedEventArgs e) => CommitSelectionEdit();

        private void SelEditor_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                CommitSelectionEdit();
                e.Handled = true;
            }
        }

        private void CommitSelectionEdit()
        {
            string? name = TxtSelName.IsEnabled ? TxtSelName.Text : null;
            double? d1 = SelDimsGrid.Visibility == Visibility.Visible && TryParsePositive(TxtSelDim1.Text, out double v1) ? v1 : null;
            double? d2 = SelDimsGrid.Visibility == Visibility.Visible && PanelSelDim2.Visibility == Visibility.Visible && TryParsePositive(TxtSelDim2.Text, out double v2) ? v2 : null;
            string? grade = CmbSelGrade.SelectedItem as string;
            EditSelectedRequested?.Invoke(name, d1, d2, grade);
        }

        private void BtnDeleteSelected_Click(object sender, RoutedEventArgs e) => DeleteSelectedRequested?.Invoke();

        private static bool TryParsePositive(string? text, out double value)
        {
            value = 0;
            if (string.IsNullOrWhiteSpace(text)) return false;
            string s = text.Trim().Replace(',', '.');
            return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && value >= 0.05;
        }

        private void BtnUndo_Click(object sender, RoutedEventArgs e) => UndoRequested?.Invoke();
        private void BtnRedo_Click(object sender, RoutedEventArgs e) => RedoRequested?.Invoke();
        private void BtnClear_Click(object sender, RoutedEventArgs e) => ClearElementsRequested?.Invoke();
    }
}
