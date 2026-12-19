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
        public bool IsExpanded { get; set; }
        public ObservableCollection<ElementTreeNode> Elements { get; } = new();

        public StoryTreeNode(int storyIndex, string name, double elevation)
        {
            StoryIndex = storyIndex;
            Name = name;
            Elevation = elevation;
        }
    }

    /// <summary>Một dòng thông tin (b, h, dày, mác bê tông...) nằm dưới cấu kiện.</summary>
    public sealed class PropertyTreeNode
    {
        public ElementTreeNode Owner { get; }
        public string Label { get; }
        public string Value { get; }
        public bool IsExpanded { get; set; }

        public PropertyTreeNode(ElementTreeNode owner, string label, string value)
        {
            Owner = owner;
            Label = label;
            Value = value;
        }
    }

    public sealed class ElementTreeNode
    {
        public IStructuralElement Element { get; }
        public string Kind { get; }
        public string Name { get; }
        public bool IsExpanded { get; set; }
        public ObservableCollection<PropertyTreeNode> Properties { get; } = new();

        public ElementTreeNode(IStructuralElement element)
        {
            Element = element;
            Name = element.Name;
            var inv = CultureInfo.InvariantCulture;

            switch (element)
            {
                case ColumnRecord c:
                    Kind = "Column";
                    Properties.Add(new PropertyTreeNode(this, "Rộng b", string.Format(inv, "{0:0} mm", c.Width * 1000)));
                    Properties.Add(new PropertyTreeNode(this, "Cao h", string.Format(inv, "{0:0} mm", c.Depth * 1000)));
                    break;
                case BeamRecord b:
                    Kind = "Beam";
                    Properties.Add(new PropertyTreeNode(this, "Rộng b", string.Format(inv, "{0:0} mm", b.Width * 1000)));
                    Properties.Add(new PropertyTreeNode(this, "Cao h", string.Format(inv, "{0:0} mm", b.Height * 1000)));
                    break;
                case SlabRecord s:
                    Kind = "Slab";
                    Properties.Add(new PropertyTreeNode(this, "Dày t", string.Format(inv, "{0:0} mm", s.Thickness * 1000)));
                    break;
                default:
                    Kind = "Column";
                    break;
            }

            Properties.Add(new PropertyTreeNode(this, "Mác bê tông", element.ConcreteGrade));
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

            // Ghi nhớ các nút đang mở để cây không bị thu gọn mỗi khi mô hình thay đổi
            var openStories = new HashSet<int>(_stories.Where(x => x.IsExpanded).Select(x => x.StoryIndex));
            var openElements = new HashSet<Guid>(_stories.SelectMany(x => x.Elements).Where(x => x.IsExpanded).Select(x => x.Element.Id));
            _stories.Clear();

            var nodeMap = new List<StoryTreeNode>();
            foreach (StoryOption opt in realStories)
            {
                var node = new StoryTreeNode(opt.Index, $"Tầng {opt.Index + 1}", opt.ZTop)
                {
                    IsExpanded = openStories.Contains(opt.Index)
                };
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
                owner?.Elements.Add(new ElementTreeNode(el) { IsExpanded = openElements.Contains(el.Id) });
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

        /// <summary>Đánh dấu tầng đang làm việc trên cây (không phát lại sự kiện StorySelected).</summary>
        public void SelectStory(int storyIndex)
        {
            _syncingSelection = true;
            try
            {
                _lastSelectedElementId = null;
                ClearTreeSelection();

                StoryTreeNode? node = _stories.FirstOrDefault(s => s.StoryIndex == storyIndex);
                if (node == null) return;

                ModelTree.UpdateLayout();
                if (ModelTree.ItemContainerGenerator.ContainerFromItem(node) is TreeViewItem item)
                {
                    item.IsSelected = true;
                    item.BringIntoView();
                }
            }
            finally
            {
                _syncingSelection = false;
            }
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

            // Bấm vào dòng thông tin (b, h, mác...) thì chọn cấu kiện chứa nó
            ElementTreeNode? elNode = e.NewValue as ElementTreeNode
                                      ?? (e.NewValue as PropertyTreeNode)?.Owner;

            if (elNode != null)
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
