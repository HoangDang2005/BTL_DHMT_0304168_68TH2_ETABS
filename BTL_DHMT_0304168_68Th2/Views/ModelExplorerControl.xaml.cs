using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using BTL_DHMT_0304168_68Th2.Models;

namespace BTL_DHMT_0304168_68Th2.Views
{
    public sealed class StoryTreeNode
    {
        public int StoryIndex { get; }
        public string Name { get; }
        public double Elevation { get; }
        public string Header => string.Format(CultureInfo.InvariantCulture, "{0}  (+{1:0.000})", Name, Elevation);
        public string CountText => Elements.Count > 0 ? $"({Elements.Count})" : string.Empty;
        public ObservableCollection<ElementTreeNode> Elements { get; } = new();

        public StoryTreeNode(int storyIndex, string name, double elevation)
        {
            StoryIndex = storyIndex;
            Name = name;
            Elevation = elevation;
        }
    }

    public sealed class ElementTreeNode
    {
        public IStructuralElement Element { get; }
        public string Kind { get; }
        public string Name { get; }
        public string SectionText { get; }

        public ElementTreeNode(IStructuralElement element)
        {
            Element = element;
            Name = element.Name;

            switch (element)
            {
                case ColumnRecord c:
                    Kind = "Column";
                    SectionText = string.Format(CultureInfo.InvariantCulture, "  {0:0}×{1:0}  {2}", c.Width * 1000, c.Depth * 1000, c.ConcreteGrade);
                    break;
                case BeamRecord b:
                    Kind = "Beam";
                    SectionText = string.Format(CultureInfo.InvariantCulture, "  {0:0}×{1:0}  {2}", b.Width * 1000, b.Height * 1000, b.ConcreteGrade);
                    break;
                case SlabRecord s:
                    Kind = "Slab";
                    SectionText = string.Format(CultureInfo.InvariantCulture, "  dày {0:0}  {1}", s.Thickness * 1000, s.ConcreteGrade);
                    break;
                default:
                    Kind = "Column";
                    SectionText = string.Empty;
                    break;
            }
        }
    }

    public partial class ModelExplorerControl : UserControl
    {
        private readonly ObservableCollection<StoryTreeNode> _stories = new();
        private bool _syncingSelection;
        private Guid? _lastSelectedElementId;

        public event Action<IStructuralElement>? ElementSelected;
        public event Action<int>? StorySelected;

        public ModelExplorerControl()
        {
            InitializeComponent();
            ModelTree.ItemsSource = _stories;
        }

        public void UpdateModel(IReadOnlyList<StoryOption> storyOptions, IReadOnlyList<IStructuralElement> elements)
        {
            var realStories = storyOptions.Where(s => !s.IsAllStories).ToList();
            if (realStories.Count == 0)
            {
                _stories.Clear();
                ModelTree.Visibility = Visibility.Collapsed;
                TxtEmptyHint.Visibility = Visibility.Visible;
                TxtTotalCount.Text = "0 cấu kiện";
                return;
            }

            _syncingSelection = true;
            _stories.Clear();

            var nodeMap = new List<StoryTreeNode>();
            foreach (StoryOption opt in realStories)
            {
                var node = new StoryTreeNode(opt.Index, $"Tầng {opt.Index + 1}", opt.ZTop);
                nodeMap.Add(node);
            }

            const double eps = 1e-3;
            foreach (IStructuralElement el in elements)
            {
                double targetZ = el switch
                {
                    ColumnRecord c => c.ZTop,
                    BeamRecord b => b.Z1,
                    SlabRecord s => s.Elevation,
                    _ => double.NaN
                };

                StoryTreeNode? owner = nodeMap.FirstOrDefault(n => Math.Abs(n.Elevation - targetZ) < eps)
                                       ?? nodeMap.FirstOrDefault();
                owner?.Elements.Add(new ElementTreeNode(el));
            }

            foreach (StoryTreeNode node in nodeMap)
                _stories.Add(node);

            ModelTree.Visibility = Visibility.Visible;
            TxtEmptyHint.Visibility = Visibility.Collapsed;
            TxtTotalCount.Text = $"{elements.Count} cấu kiện";

            // Khôi phục dòng đang chọn nếu cấu kiện vẫn tồn tại
            if (_lastSelectedElementId.HasValue)
                SelectElementById(_lastSelectedElementId.Value);

            _syncingSelection = false;
        }

        public void SyncSelection(IReadOnlyList<IStructuralElement> selected)
        {
            _syncingSelection = true;
            if (selected.Count == 1)
            {
                _lastSelectedElementId = selected[0].Id;
                SelectElementById(selected[0].Id);
            }
            else
            {
                _lastSelectedElementId = null;
                ClearTreeSelection();
            }
            _syncingSelection = false;
        }

        private void SelectElementById(Guid id)
        {
            ModelTree.UpdateLayout();
            foreach (StoryTreeNode story in _stories)
            {
                ElementTreeNode? match = story.Elements.FirstOrDefault(e => e.Element.Id == id);
                if (match == null) continue;

                if (ModelTree.ItemContainerGenerator.ContainerFromItem(story) is TreeViewItem storyItem)
                {
                    storyItem.IsExpanded = true;
                    storyItem.UpdateLayout();
                    if (storyItem.ItemContainerGenerator.ContainerFromItem(match) is TreeViewItem elItem)
                    {
                        elItem.IsSelected = true;
                        elItem.BringIntoView();
                    }
                }
                return;
            }
        }

        private void ClearTreeSelection()
        {
            foreach (StoryTreeNode story in _stories)
            {
                if (ModelTree.ItemContainerGenerator.ContainerFromItem(story) is not TreeViewItem storyItem)
                    continue;
                storyItem.IsSelected = false;
                foreach (ElementTreeNode el in story.Elements)
                {
                    if (storyItem.ItemContainerGenerator.ContainerFromItem(el) is TreeViewItem elItem)
                        elItem.IsSelected = false;
                }
            }
        }

        private void ModelTree_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
        {
            if (_syncingSelection) return;

            if (e.NewValue is ElementTreeNode elNode)
            {
                _lastSelectedElementId = elNode.Element.Id;
                ElementSelected?.Invoke(elNode.Element);
            }
            else if (e.NewValue is StoryTreeNode storyNode)
            {
                _lastSelectedElementId = null;
                StorySelected?.Invoke(storyNode.StoryIndex);
            }
        }
    }
}
