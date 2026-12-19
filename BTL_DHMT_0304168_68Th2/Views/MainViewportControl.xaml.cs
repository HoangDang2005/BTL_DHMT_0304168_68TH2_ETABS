using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Shapes;
using BTL_DHMT_0304168_68Th2.Models;

namespace BTL_DHMT_0304168_68Th2.Views
{
    public partial class MainViewportControl : UserControl
    {
        private double _scale = 40;
        private double _originX = 80;
        private double _originY = 600;

        private const double PaddingPx = 70;
        private const double AxisExtension = 1.2;
        private const double BubbleRadius = 14;
        private const double DimOffset = 1.2;
        private const double DefaultColumnSize = 0.40;
        private const double DefaultBeamWidth = 0.22;
        private const double DefaultBeamHeight = 0.40;
        private const double DefaultSlabThickness = 0.12;
        private const double SnapThresholdPx = 18;
        private const double DragThresholdPx = 4;

        private double _columnWidth = DefaultColumnSize;
        private double _columnDepth = DefaultColumnSize;
        private double _beamWidth = DefaultBeamWidth;
        private double _beamHeight = DefaultBeamHeight;
        private double _slabThickness = DefaultSlabThickness;
        private string _columnGrade = ConcreteGrades.Default;
        private string _beamGrade = ConcreteGrades.Default;
        private string _slabGrade = ConcreteGrades.Default;

        private double[]? _lastXs;
        private double[]? _lastYs;
        private double[]? _lastZs;

        // =====================================================================
        // MÔ HÌNH KHUNG, LỰA CHỌN, UNDO & CÁC LỚP HIỂN THỊ 3D (Z-UP)
        // =====================================================================
        private readonly GridFrameModel _frame = new();
        private readonly UndoStack _undo = new();
        private readonly HashSet<IStructuralElement> _selected = new();
        private readonly Dictionary<IStructuralElement, MeshGeometry3D> _meshOf3D = new();

        private readonly Model3DGroup _lightsGroup = new();
        private readonly Model3DGroup _gridGroup = new();
        private readonly Model3DGroup _opaqueGroup = new();
        private readonly Model3DGroup _transparentGroup = new();
        private readonly Model3DGroup _previewGroup = new();
        private bool _sceneInitialized;

        // Vật liệu 3D (theo màu sắc SceneBuilder.cs của MiniProject3D)
        private static readonly Material ColumnMaterial = CreateSolidMaterial(Color.FromRgb(120, 144, 156), 0.25, 24);
        private static readonly Material BeamMaterial = CreateSolidMaterial(Color.FromRgb(239, 138, 60), 0.25, 24);
        private static readonly Material SlabMaterial = CreateSolidMaterial(Color.FromArgb(150, 156, 204, 101), 0.1, 8);
        private static readonly Material PreviewMaterial = CreateSolidMaterial(Color.FromArgb(120, 37, 99, 235), 0, 1);
        private static readonly Material ColumnSelectedMaterial = CreateHighlightMaterial(ColumnMaterial);
        private static readonly Material BeamSelectedMaterial = CreateHighlightMaterial(BeamMaterial);
        private static readonly Material SlabSelectedMaterial = CreateHighlightMaterial(SlabMaterial);

        private PerspectiveCamera? _camera;
        private Point3D _target = new(0, 0, 0);
        private double _yawDeg = -35;
        private double _pitchDeg = 25;
        private double _distance = 35;
        private const double FovHDeg = 55;

        private Point _lastMouse;
        private Point _dragStart;
        private bool _isNavigating;
        private bool _isBoxSelecting;
        private bool _isPanMode;
        private bool _is3DMode;
        private bool _isElevationView;

        // Mặt đứng 2D: mặt phẳng cắt hiện tại (trục A,B,C... hoặc 1,2,3...)
        private ElevationPlane? _elvPlane;
        private bool _syncingElvUi;

        /// <summary>Mặt phẳng cắt của mặt đứng: x = Coord (IsXPlane) hoặc y = Coord.</summary>
        private sealed record ElevationPlane(bool IsXPlane, double Coord, string Label)
        {
            /// <summary>Độ sâu của mặt phẳng theo hướng nhìn (càng lớn càng xa mắt).</summary>
            public double Depth => IsXPlane ? -Coord : Coord;
            public override string ToString() => Label;
        }

        private enum ElvKind { Slab = 0, Beam = 1, Column = 2 }

        /// <summary>Một hình chiếu của cấu kiện lên mặt đứng; Poly nằm trong toạ độ (h, z) của thế giới.</summary>
        private sealed class ElvItem
        {
            public IStructuralElement Element { get; }
            public ElvKind Kind { get; }
            public bool InPlane { get; }
            public Point[] Poly { get; }

            public ElvItem(IStructuralElement element, ElvKind kind, bool inPlane, Point[] poly)
            {
                Element = element;
                Kind = kind;
                InPlane = inPlane;
                Poly = poly;
            }
        }

        private ViewportToolMode _toolMode = ViewportToolMode.Select;
        private int _activeStoryIndex = -1;
        private bool _syncingToolUi;

        // Trạng thái công cụ vẽ dầm & sàn (theo Tools.cs của MiniProject3D)
        private P2? _beamStart;
        private readonly List<P2> _slabPoints = new();
        private P2? _hoverGridPoint;

        public event Action<string>? StatusMessageChanged;
        public event Action<ViewportToolMode>? ToolModeChanged;
        public event Action<IReadOnlyList<StoryOption>>? StoryOptionsChanged;
        public event Action<int, int, int>? ModelSummaryChanged; // (columns, beams, slabs)
        public event Action<IReadOnlyList<IStructuralElement>>? SelectionChanged;
        public event Action<IReadOnlyList<StoryOption>, IReadOnlyList<IStructuralElement>>? ModelChanged;

        public ViewportToolMode CurrentToolMode => _toolMode;
        public int ActiveStoryIndex => _activeStoryIndex;
        public int ColumnCount => _frame.Columns.Count;
        public int BeamCount => _frame.Beams.Count;
        public int SlabCount => _frame.Slabs.Count;

        public MainViewportControl()
        {
            InitializeComponent();
        }

        private static Material CreateSolidMaterial(Color color, double ks, double shininess)
        {
            var group = new MaterialGroup();
            group.Children.Add(new DiffuseMaterial(new SolidColorBrush(color)));
            if (ks > 0)
            {
                byte s = (byte)(255 * ks);
                group.Children.Add(new SpecularMaterial(new SolidColorBrush(Color.FromRgb(s, s, s)), shininess));
            }
            group.Freeze();
            return group;
        }

        private static Material CreateHighlightMaterial(Material baseMat)
        {
            var group = new MaterialGroup();
            group.Children.Add(baseMat);
            group.Children.Add(new EmissiveMaterial(new SolidColorBrush(Color.FromRgb(185, 105, 0))));
            group.Freeze();
            return group;
        }

        // =====================================================================
        // QUẢN LÝ CHẾ ĐỘ XEM, CÔNG CỤ, TẦNG & TIẾT DIỆN
        // =====================================================================

        public void SetViewMode(bool is3D)
        {
            _is3DMode = is3D;
            _isElevationView = false;
            GridCanvas.Visibility = is3D ? Visibility.Collapsed : Visibility.Visible;
            Viewport3D.Visibility = is3D ? Visibility.Visible : Visibility.Collapsed;
            if (ElevationPanel != null) ElevationPanel.Visibility = Visibility.Collapsed;

            CancelTransientInteraction();

            if (!is3D && _lastXs != null && _lastYs != null)
                Redraw();
            else if (is3D)
                RebuildAll3D();

            UpdateHintText();
        }

        /// <summary>
        /// Xem mặt đứng 2D (ETABS "Set Elevation View"): chiếu thẳng lên mặt phẳng đứng đi qua một trục
        /// lưới. Trục ngang là X (mặt phẳng y = const) hoặc Y (mặt phẳng x = const), trục đứng là Z.
        /// Trả về false nếu chưa có mô hình nhiều tầng.
        /// </summary>
        public bool SetElevationView()
        {
            if (_lastXs == null || _lastYs == null || _frame.StoriesZ.Count < 2)
            {
                StatusMessageChanged?.Invoke("Chưa có mô hình: hãy New Model → nhập lưới trục và chiều cao tầng trước khi xem mặt đứng.");
                return false;
            }

            // Mặt đứng chỉ để xem/chọn; công cụ vẽ cần mặt bằng nên quay về Select
            if (_toolMode != ViewportToolMode.Select)
                SetToolMode(ViewportToolMode.Select);
            CancelTransientInteraction();

            List<ElevationPlane> planes = BuildElevationPlanes();
            ElevationPlane chosen =
                (_elvPlane != null
                    ? planes.FirstOrDefault(p => p.IsXPlane == _elvPlane.IsXPlane && Math.Abs(p.Coord - _elvPlane.Coord) < 1e-6)
                    : null) ?? planes[0];

            _syncingElvUi = true;
            CmbElevationPlane.ItemsSource = planes;
            CmbElevationPlane.SelectedItem = chosen;
            _syncingElvUi = false;
            _elvPlane = chosen;

            _is3DMode = false;
            _isElevationView = true;
            GridCanvas.Visibility = Visibility.Visible;
            Viewport3D.Visibility = Visibility.Collapsed;
            ElevationPanel.Visibility = Visibility.Visible;

            Redraw();
            UpdateHintText();
            return true;
        }

        private List<ElevationPlane> BuildElevationPlanes()
        {
            var list = new List<ElevationPlane>();
            if (_lastYs != null)
            {
                for (int j = 0; j < _lastYs.Length; j++)
                    list.Add(new ElevationPlane(false, _lastYs[j],
                        $"Trục {(char)('A' + j)}  (Y = {_lastYs[j]:0.###} m)"));
            }
            if (_lastXs != null)
            {
                for (int i = 0; i < _lastXs.Length; i++)
                    list.Add(new ElevationPlane(true, _lastXs[i],
                        $"Trục {i + 1}  (X = {_lastXs[i]:0.###} m)"));
            }
            return list;
        }

        private void CmbElevationPlane_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_syncingElvUi || CmbElevationPlane.SelectedItem is not ElevationPlane plane) return;

            _elvPlane = plane;
            CancelTransientInteraction();
            Redraw();
            UpdateHintText();
            StatusMessageChanged?.Invoke($"Mặt đứng: {plane.Label}");
        }

        private void ElevationPanel_SwallowMouse(object sender, RoutedEventArgs e)
            => e.Handled = true; // không cho sự kiện chuột lọt xuống viewport (quét chọn / zoom)

        public void SetPanMode(bool isPan)
        {
            _isPanMode = isPan;
            if (isPan && _toolMode != ViewportToolMode.Select)
                SetToolMode(ViewportToolMode.Select);
            UpdateCursor();
        }

        public void SetToolMode(ViewportToolMode mode)
        {
            // Công cụ vẽ cột / dầm / sàn làm việc trên mặt bằng → thoát mặt đứng về Plan
            if (_isElevationView && mode != ViewportToolMode.Select)
                SetViewMode(false);

            _toolMode = mode;
            CancelTransientInteraction();

            if (!_syncingToolUi)
            {
                _syncingToolUi = true;
                QuickSelect.IsChecked = mode == ViewportToolMode.Select;
                QuickColumn.IsChecked = mode == ViewportToolMode.DrawColumn;
                QuickBeam.IsChecked = mode == ViewportToolMode.DrawBeam;
                QuickSlab.IsChecked = mode == ViewportToolMode.DrawSlab;
                _syncingToolUi = false;
            }

            UpdateCursor();
            UpdateHintText();
            ToolModeChanged?.Invoke(mode);
            StatusMessageChanged?.Invoke(GetToolHint());
        }

        public void SetActiveStory(int storyIndex)
        {
            _activeStoryIndex = storyIndex;
            CancelTransientInteraction();
            RefreshScene();
            UpdateHintText();
        }

        /// <summary>
        /// Nút "Move Up/Down One Story": đưa mặt bằng (Plan) lên hoặc xuống đúng 1 tầng.
        /// Đang ở chế độ "Tất cả tầng": Up → tầng 1, Down → tầng trên cùng.
        /// Trả về chỉ số tầng đang làm việc sau khi bước (-1 nếu chưa có tầng).
        /// </summary>
        public int StepStory(int delta)
        {
            int storyCount = _frame.StoriesZ.Count - 1;
            if (storyCount < 1)
            {
                StatusMessageChanged?.Invoke("Chưa có tầng nào: hãy New Model → nhập lưới trục và chiều cao tầng.");
                return -1;
            }

            // Nút này điều khiển mặt bằng → từ 3D / mặt đứng quay về Plan để thấy ngay kết quả
            if (_is3DMode || _isElevationView)
                SetViewMode(false);

            int cur = _activeStoryIndex;
            int next = (cur < 0 || cur >= storyCount)
                ? (delta > 0 ? 0 : storyCount - 1)
                : Math.Clamp(cur + Math.Sign(delta), 0, storyCount - 1);

            if (next == cur)
            {
                StatusMessageChanged?.Invoke(delta > 0
                    ? $"Đã ở tầng trên cùng ({GetActiveStoryLabel()})."
                    : $"Đã ở tầng dưới cùng ({GetActiveStoryLabel()}).");
                return cur;
            }

            SetActiveStory(next);
            StatusMessageChanged?.Invoke($"Mặt bằng {GetActiveStoryLabel()}");
            return next;
        }

        public void SetSectionSizes(double colWidth, double colDepth, double beamWidth, double beamHeight, double slabThickness)
        {
            if (colWidth >= 0.05) _columnWidth = colWidth;
            if (colDepth >= 0.05) _columnDepth = colDepth;
            if (beamWidth >= 0.05) _beamWidth = beamWidth;
            if (beamHeight >= 0.05) _beamHeight = beamHeight;
            if (slabThickness >= 0.05) _slabThickness = slabThickness;
        }

        public void SetConcreteGrades(string columnGrade, string beamGrade, string slabGrade)
        {
            if (!string.IsNullOrWhiteSpace(columnGrade)) _columnGrade = columnGrade;
            if (!string.IsNullOrWhiteSpace(beamGrade)) _beamGrade = beamGrade;
            if (!string.IsNullOrWhiteSpace(slabGrade)) _slabGrade = slabGrade;
        }

        public bool Undo()
        {
            CancelTransientInteraction();
            if (!_undo.Undo())
            {
                StatusMessageChanged?.Invoke("Không có thao tác để hoàn tác.");
                return false;
            }

            PruneSelection();
            RefreshScene();
            NotifySummary();
            NotifySelection();
            StatusMessageChanged?.Invoke($"Đã hoàn tác ({SummaryShort()}).");
            return true;
        }

        public bool Redo()
        {
            CancelTransientInteraction();
            if (!_undo.Redo())
            {
                StatusMessageChanged?.Invoke("Không có thao tác để làm lại.");
                return false;
            }

            PruneSelection();
            RefreshScene();
            NotifySummary();
            NotifySelection();
            StatusMessageChanged?.Invoke($"Đã làm lại ({SummaryShort()}).");
            return true;
        }

        public bool DeleteSelected()
        {
            if (_selected.Count == 0)
            {
                StatusMessageChanged?.Invoke("Chưa chọn cấu kiện nào để xóa.");
                return false;
            }

            var toDelete = _selected.ToList();
            var cmds = toDelete.Select(el => (IUndoCommand)new DelegateCommand(
                execute: () => _frame.RemoveElement(el),
                undo: () => _frame.AddElement(el)));

            _undo.Do(new BatchCommand(cmds));
            _selected.Clear();
            RefreshScene();
            NotifySummary();
            NotifySelection();
            StatusMessageChanged?.Invoke($"Đã xóa {toDelete.Count} cấu kiện (Ctrl+Z để hoàn tác).");
            return true;
        }

        public void ApplyEditToSelected(string? newName, double? dim1, double? dim2, string? newGrade = null)
        {
            if (_selected.Count == 0) return;

            var cmds = new List<IUndoCommand>();

            // Đổi tên khi chỉ chọn 1 cấu kiện
            if (_selected.Count == 1 && !string.IsNullOrWhiteSpace(newName))
            {
                IStructuralElement el = _selected.First();
                string oldName = el.Name;
                string trimmed = newName.Trim();
                if (oldName != trimmed)
                {
                    cmds.Add(new DelegateCommand(
                        execute: () => el.Name = trimmed,
                        undo: () => el.Name = oldName));
                }
            }

            // Đổi tiết diện / chiều dày (cho phép sửa hàng loạt khi cùng loại)
            if (dim1.HasValue && dim1.Value >= 0.05)
            {
                foreach (IStructuralElement el in _selected)
                {
                    switch (el)
                    {
                        case ColumnRecord col:
                            double oldCW = col.Width, oldCD = col.Depth;
                            double newCW = dim1.Value;
                            double newCD = dim2.HasValue && dim2.Value >= 0.05 ? dim2.Value : dim1.Value;
                            if (Math.Abs(oldCW - newCW) > 1e-6 || Math.Abs(oldCD - newCD) > 1e-6)
                            {
                                cmds.Add(new DelegateCommand(
                                    execute: () => { col.Width = newCW; col.Depth = newCD; },
                                    undo: () => { col.Width = oldCW; col.Depth = oldCD; }));
                            }
                            break;

                        case BeamRecord bm:
                            double oldBW = bm.Width, oldBH = bm.Height;
                            double newBW = dim1.Value;
                            double newBH = dim2.HasValue && dim2.Value >= 0.05 ? dim2.Value : oldBH;
                            if (Math.Abs(oldBW - newBW) > 1e-6 || Math.Abs(oldBH - newBH) > 1e-6)
                            {
                                cmds.Add(new DelegateCommand(
                                    execute: () => { bm.Width = newBW; bm.Height = newBH; },
                                    undo: () => { bm.Width = oldBW; bm.Height = oldBH; }));
                            }
                            break;

                        case SlabRecord sl:
                            double oldT = sl.Thickness;
                            double newT = dim1.Value;
                            if (Math.Abs(oldT - newT) > 1e-6)
                            {
                                cmds.Add(new DelegateCommand(
                                    execute: () => sl.Thickness = newT,
                                    undo: () => sl.Thickness = oldT));
                            }
                            break;
                    }
                }
            }

            // Đổi mác bê tông (áp dụng cho tất cả cấu kiện đang chọn)
            if (!string.IsNullOrWhiteSpace(newGrade))
            {
                foreach (IStructuralElement el in _selected)
                {
                    string oldGrade = el.ConcreteGrade;
                    string grade = newGrade;
                    if (oldGrade != grade)
                    {
                        cmds.Add(new DelegateCommand(
                            execute: () => el.ConcreteGrade = grade,
                            undo: () => el.ConcreteGrade = oldGrade));
                    }
                }
            }

            if (cmds.Count == 0)
            {
                StatusMessageChanged?.Invoke("Không có thay đổi nào để áp dụng.");
                return;
            }

            _undo.Do(new BatchCommand(cmds));
            RefreshScene();
            NotifySummary();
            NotifySelection();
            StatusMessageChanged?.Invoke($"Đã cập nhật {_selected.Count} cấu kiện đang chọn.");
        }

        public void ClearElements()
        {
            if (_frame.Columns.Count == 0 && _frame.Beams.Count == 0 && _frame.Slabs.Count == 0)
            {
                StatusMessageChanged?.Invoke("Không có cột, dầm hoặc sàn nào để xóa.");
                return;
            }

            var oldCols = _frame.Columns.ToList();
            var oldBeams = _frame.Beams.ToList();
            var oldSlabs = _frame.Slabs.ToList();
            _undo.Do(new DelegateCommand(
                execute: () =>
                {
                    _frame.Columns.Clear();
                    _frame.Beams.Clear();
                    _frame.Slabs.Clear();
                },
                undo: () =>
                {
                    _frame.Columns.Clear();
                    _frame.Beams.Clear();
                    _frame.Slabs.Clear();
                    _frame.Columns.AddRange(oldCols);
                    _frame.Beams.AddRange(oldBeams);
                    _frame.Slabs.AddRange(oldSlabs);
                }));

            _selected.Clear();
            CancelTransientInteraction();
            RefreshScene();
            NotifySummary();
            NotifySelection();
            StatusMessageChanged?.Invoke("Đã xóa toàn bộ cột, dầm và sàn (Ctrl+Z để hoàn tác).");
        }

        public void ClearSelection()
        {
            if (_selected.Count == 0) return;
            _selected.Clear();
            RefreshScene();
            NotifySelection();
        }

        public void SelectSingleElement(IStructuralElement element)
        {
            _selected.Clear();
            _selected.Add(element);
            RefreshScene();
            NotifySelection();
            StatusMessageChanged?.Invoke($"Đang chọn: {element.TypeName} {element.Name} (Del để xóa, sửa tiết diện ở Properties).");
        }

        private void PruneSelection()
        {
            var alive = new HashSet<IStructuralElement>(_frame.AllElements());
            _selected.RemoveWhere(el => !alive.Contains(el));
        }

        private string SummaryShort()
            => $"{_frame.Columns.Count} cột, {_frame.Beams.Count} dầm, {_frame.Slabs.Count} sàn";

        private void QuickTool_Checked(object sender, RoutedEventArgs e)
        {
            if (_syncingToolUi || !IsLoaded) return;
            ViewportToolMode mode = sender == QuickColumn
                ? ViewportToolMode.DrawColumn
                : sender == QuickBeam
                    ? ViewportToolMode.DrawBeam
                    : sender == QuickSlab
                        ? ViewportToolMode.DrawSlab
                        : ViewportToolMode.Select;

            SetToolMode(mode);
            ViewportHost.Focus();
        }

        private void UpdateCursor()
        {
            ViewportHost.Cursor = _toolMode switch
            {
                ViewportToolMode.DrawColumn => Cursors.Cross,
                ViewportToolMode.DrawBeam => Cursors.Cross,
                ViewportToolMode.DrawSlab => Cursors.Cross,
                _ => _isPanMode ? Cursors.SizeAll : Cursors.Arrow
            };
        }

        private string GetToolHint()
        {
            string storyTag = GetActiveStoryLabel();
            return _toolMode switch
            {
                ViewportToolMode.DrawColumn =>
                    $"Vẽ cột [{storyTag}]: kéo chuột quét vùng giao điểm (không cho phép vẽ trùng)",
                ViewportToolMode.DrawBeam when _beamStart == null =>
                    $"Vẽ dầm [{storyTag}]: click giao điểm đầu trên lưới trục",
                ViewportToolMode.DrawBeam =>
                    $"Vẽ dầm [{storyTag}]: click giao điểm cuối để nối tiếp (Esc / chuột phải để dừng)",
                ViewportToolMode.DrawSlab when _slabPoints.Count == 0 =>
                    $"Vẽ sàn [{storyTag}]: click các đỉnh giao điểm tạo đa giác sàn",
                ViewportToolMode.DrawSlab =>
                    $"Vẽ sàn [{storyTag}]: đã chọn {_slabPoints.Count} đỉnh — Enter / double-click / click lại đỉnh đầu để khép",
                _ when _isElevationView =>
                    "Mặt đứng: click / Ctrl+click / kéo khung để chọn | Chuột phải hoặc giữa: dời | Lăn chuột: zoom | PageUp/PageDown: đổi trục",
                _ =>
                    _is3DMode
                        ? "Chọn: click / Ctrl+click / kéo khung | Chuột phải hoặc giữa: xoay 3D | Del: xóa"
                        : "Chọn: click / Ctrl+click / kéo khung | Chuột phải hoặc giữa: dời | Del: xóa"
            };
        }

        private string GetActiveStoryLabel()
        {
            if (_activeStoryIndex < 0 || _activeStoryIndex >= _frame.StoriesZ.Count - 1)
                return "Tất cả tầng";
            return $"T{_activeStoryIndex + 1} ({_frame.StoriesZ[_activeStoryIndex + 1]:0.##}m)";
        }

        private void UpdateHintText()
        {
            if (TxtToolHint != null)
                TxtToolHint.Text = GetToolHint();
        }

        private void CancelTransientInteraction()
        {
            _isBoxSelecting = false;
            _beamStart = null;
            _slabPoints.Clear();
            _hoverGridPoint = null;
            SelRect.Visibility = Visibility.Collapsed;
            OverlayCanvas.Children.Clear();
            _previewGroup.Children.Clear();
        }

        private void NotifySummary()
        {
            ModelSummaryChanged?.Invoke(_frame.Columns.Count, _frame.Beams.Count, _frame.Slabs.Count);
            ModelChanged?.Invoke(_frame.GetStoryOptions(), _frame.AllElements().ToList());
        }

        private void NotifySelection()
            => SelectionChanged?.Invoke(_selected.ToList());

        public void Zoom(bool zoomIn)
        {
            if (_is3DMode)
            {
                Zoom3D(zoomIn ? 0.85 : 1.15);
                return;
            }

            if (_lastXs == null || _lastYs == null) return;
            // Nút zoom trên toolbar: zoom quanh tâm viewport
            ZoomAt2D(zoomIn ? 1.15 : 0.85,
                     new Point(ViewportHost.ActualWidth / 2.0, ViewportHost.ActualHeight / 2.0));
        }

        /// <summary>Zoom 2D (mặt bằng / mặt đứng) giữ nguyên điểm dưới con trỏ: điểm đó không bị trượt khi zoom.</summary>
        private void ZoomAt2D(double factor, Point anchor)
        {
            double newScale = Math.Clamp(_scale * factor, 2, 200);
            double k = newScale / _scale;
            _originX = anchor.X - (anchor.X - _originX) * k;
            _originY = anchor.Y - (anchor.Y - _originY) * k;
            _scale = newScale;
            Redraw2DOnly();
        }

        /// <summary>
        /// Zoom 3D. Có anchor: dời điểm nhìn (target) sao cho điểm 3D dưới con trỏ (trên mặt phẳng
        /// vuông góc hướng nhìn đi qua target) giữ nguyên vị trí trên màn hình.
        /// </summary>
        private void Zoom3D(double factor, Point? anchor = null)
        {
            double oldDist = _distance;
            double newDist = Math.Clamp(oldDist * factor, 4.0, 250.0);

            if (anchor.HasValue && _camera != null && Math.Abs(newDist - oldDist) > 1e-9)
            {
                var (origin, dir) = RayFromPixel(anchor.Value);
                Point3D p = origin + dir * oldDist;           // dir có thành phần dọc hướng nhìn = 1
                double r = newDist / oldDist;
                _target = _target + (p - _target) * (1.0 - r);
            }

            _distance = newDist;
            UpdateCamera();
        }

        public void ResetView()
        {
            if (_is3DMode)
                FitCamera3D();
            else if (_lastXs != null && _lastYs != null)
                Redraw();
        }

        private void UpdateCamera()
        {
            if (_camera == null) return;

            double yaw = _yawDeg * Math.PI / 180.0;
            double pitch = _pitchDeg * Math.PI / 180.0;

            double cosP = Math.Cos(pitch);
            var eye = new Point3D(
                _target.X + _distance * cosP * Math.Cos(yaw),
                _target.Y + _distance * cosP * Math.Sin(yaw),
                _target.Z + _distance * Math.Sin(pitch));

            _camera.Position = eye;
            _camera.LookDirection = _target - eye;
            _camera.UpDirection = new Vector3D(0, 0, 1);
        }

        private void FitCamera3D()
        {
            var (minX, maxX, minY, maxY, minZ, maxZ) = _frame.Bounds();
            _target = new Point3D((minX + maxX) / 2.0, (minY + maxY) / 2.0, (minZ + maxZ) / 2.0);
            double spanMax = Math.Max(maxX - minX, Math.Max(maxY - minY, maxZ - minZ));
            _distance = spanMax * 2.0 + 8.0;
            _yawDeg = -35;
            _pitchDeg = 25;

            _camera = new PerspectiveCamera
            {
                FieldOfView = FovHDeg,
                NearPlaneDistance = 0.05,
                FarPlaneDistance = Math.Max(1000, _distance * 20)
            };
            UpdateCamera();
            Viewport3D.Camera = _camera;
        }

        // =====================================================================
        // CHIẾU 3D, BẮT ĐIỂM & TIA PICKING (THEO OrbitCamera.cs & Picking.cs)
        // =====================================================================

        private (Vector3D F, Vector3D S, Vector3D U) CameraBasis()
        {
            Vector3D f = _camera!.LookDirection;
            f.Normalize();
            Vector3D s = Vector3D.CrossProduct(f, _camera.UpDirection);
            s.Normalize();
            Vector3D u = Vector3D.CrossProduct(s, f);
            return (f, s, u);
        }

        private (Point3D Origin, Vector3D Direction) RayFromPixel(Point mousePx)
        {
            double w = Math.Max(ViewportHost.ActualWidth, 1);
            double h = Math.Max(ViewportHost.ActualHeight, 1);
            double xn = 2 * mousePx.X / w - 1;
            double yn = 1 - 2 * mousePx.Y / h;

            var (f, s, u) = CameraBasis();
            double tanHalf = Math.Tan(_camera!.FieldOfView * Math.PI / 360.0);
            Vector3D dir = f + s * (xn * tanHalf) + u * (yn * tanHalf * (h / w));
            return (_camera.Position, dir);
        }

        private bool Project3D(Point3D p, out double sx, out double sy)
        {
            sx = sy = 0;
            if (_camera == null) return false;

            double w = Math.Max(ViewportHost.ActualWidth, 1);
            double h = Math.Max(ViewportHost.ActualHeight, 1);
            var (f, s, u) = CameraBasis();

            Vector3D d = p - _camera.Position;
            double depth = Vector3D.DotProduct(d, f);
            if (depth <= 1e-6) return false;

            double tanHalf = Math.Tan(_camera.FieldOfView * Math.PI / 360.0);
            double halfW = depth * tanHalf;
            double halfH = halfW * (h / w);

            double xn = Vector3D.DotProduct(d, s) / halfW;
            double yn = Vector3D.DotProduct(d, u) / halfH;
            sx = (xn + 1) / 2.0 * w;
            sy = (1 - yn) / 2.0 * h;
            return true;
        }

        private bool TryHitHorizontalPlane(Point mousePx, double zPlane, out Point3D hit)
        {
            hit = default;
            if (_camera == null) return false;

            var (origin, dir) = RayFromPixel(mousePx);
            if (Math.Abs(dir.Z) < 1e-12) return false;
            double t = (zPlane - origin.Z) / dir.Z;
            if (t <= 0) return false;

            hit = origin + dir * t;
            return true;
        }

        private double GetWorkElevation()
        {
            if (_frame.StoriesZ.Count < 2) return 0;
            if (_activeStoryIndex >= 0 && _activeStoryIndex < _frame.StoriesZ.Count - 1)
                return _frame.StoriesZ[_activeStoryIndex + 1];
            return _frame.StoriesZ[1];
        }

        private bool TrySnapIntersection(Point mousePx, out P2 snapped)
        {
            snapped = default;
            if (_lastXs == null || _lastYs == null || _lastXs.Length == 0 || _lastYs.Length == 0)
                return false;

            double bestDist = SnapThresholdPx;
            bool found = false;

            if (!_is3DMode)
            {
                foreach (double x in _lastXs)
                {
                    foreach (double y in _lastYs)
                    {
                        Point p = ToScreen(x, y);
                        double d = (p - mousePx).Length;
                        if (d <= bestDist)
                        {
                            bestDist = d;
                            snapped = new P2(x, y);
                            found = true;
                        }
                    }
                }
            }
            else
            {
                double z = GetWorkElevation();
                foreach (double x in _lastXs)
                {
                    foreach (double y in _lastYs)
                    {
                        if (!Project3D(new Point3D(x, y, z), out double sx, out double sy))
                            continue;
                        double d = Math.Sqrt((sx - mousePx.X) * (sx - mousePx.X) + (sy - mousePx.Y) * (sy - mousePx.Y));
                        if (d <= bestDist)
                        {
                            bestDist = d;
                            snapped = new P2(x, y);
                            found = true;
                        }
                    }
                }

                if (!found && TryHitHorizontalPlane(mousePx, z, out Point3D hit))
                {
                    double w = Math.Max(ViewportHost.ActualWidth, 1);
                    double tanHalf = Math.Tan(FovHDeg * Math.PI / 360.0);
                    double metersPerPx = 2 * _distance * tanHalf / w;
                    double tol = SnapThresholdPx * metersPerPx;

                    double gx = _lastXs.OrderBy(x => Math.Abs(x - hit.X)).First();
                    double gy = _lastYs.OrderBy(y => Math.Abs(y - hit.Y)).First();
                    double d = Math.Sqrt((gx - hit.X) * (gx - hit.X) + (gy - hit.Y) * (gy - hit.Y));
                    if (d <= tol)
                    {
                        snapped = new P2(gx, gy);
                        found = true;
                    }
                }
            }

            return found;
        }

        // =====================================================================
        // HIT TEST & BOX SELECT CẤU KIỆN TRÊN 2D & 3D
        // =====================================================================

        private bool IsColumnVisibleIn2D(ColumnRecord col)
        {
            if (_activeStoryIndex < 0 || _activeStoryIndex >= _frame.StoriesZ.Count - 1) return true;
            double z0 = _frame.StoriesZ[_activeStoryIndex];
            double z1 = _frame.StoriesZ[_activeStoryIndex + 1];
            return Math.Abs(col.ZBottom - z0) < 1e-3 && Math.Abs(col.ZTop - z1) < 1e-3;
        }

        private bool IsBeamVisibleIn2D(BeamRecord beam)
        {
            if (_activeStoryIndex < 0 || _activeStoryIndex >= _frame.StoriesZ.Count - 1) return true;
            double targetZ = _frame.StoriesZ[_activeStoryIndex + 1];
            return Math.Abs(beam.Z1 - targetZ) < 1e-3 && Math.Abs(beam.Z2 - targetZ) < 1e-3;
        }

        private bool IsSlabVisibleIn2D(SlabRecord slab)
        {
            if (_activeStoryIndex < 0 || _activeStoryIndex >= _frame.StoriesZ.Count - 1) return true;
            double targetZ = _frame.StoriesZ[_activeStoryIndex + 1];
            return Math.Abs(slab.Elevation - targetZ) < 1e-3;
        }

        private IStructuralElement? PickElementAt(Point mousePx)
        {
            if (_isElevationView)
                return PickElevationAt(mousePx);

            if (_is3DMode)
            {
                if (_camera == null) return null;
                var (origin, dir) = RayFromPixel(mousePx);
                IStructuralElement? best = null;
                double bestT = double.MaxValue;

                foreach (var (el, mesh) in _meshOf3D)
                {
                    if (Picking3D.HitMesh(origin, dir, mesh, out double t) && t < bestT)
                    {
                        bestT = t;
                        best = el;
                    }
                }
                return best;
            }

            // Trong 2D: ưu tiên chọn Cột -> Dầm -> Sàn
            for (int i = _frame.Columns.Count - 1; i >= 0; i--)
            {
                ColumnRecord c = _frame.Columns[i];
                if (!IsColumnVisibleIn2D(c)) continue;
                Point pt = ToScreen(c.X, c.Y);
                double wPx = Math.Max(10, c.Width * _scale);
                double dPx = Math.Max(10, c.Depth * _scale);
                if (Math.Abs(mousePx.X - pt.X) <= wPx / 2 + 2 &&
                    Math.Abs(mousePx.Y - pt.Y) <= dPx / 2 + 2)
                    return c;
            }

            var mouseP2 = new P2(mousePx.X, mousePx.Y);
            for (int i = _frame.Beams.Count - 1; i >= 0; i--)
            {
                BeamRecord b = _frame.Beams[i];
                if (!IsBeamVisibleIn2D(b)) continue;
                Point p1 = ToScreen(b.X1, b.Y1);
                Point p2 = ToScreen(b.X2, b.Y2);
                double tol = Math.Max(5, b.Width * _scale / 2.0 + 3);
                if (Geometry2D.DistancePointToSegment(mouseP2, new P2(p1.X, p1.Y), new P2(p2.X, p2.Y)) <= tol)
                    return b;
            }

            for (int i = _frame.Slabs.Count - 1; i >= 0; i--)
            {
                SlabRecord s = _frame.Slabs[i];
                if (!IsSlabVisibleIn2D(s)) continue;
                var polyPx = s.Boundary.Select(q => { Point sp = ToScreen(q.X, q.Y); return new P2(sp.X, sp.Y); }).ToList();
                if (Geometry2D.PointInPolygon(mouseP2, polyPx))
                    return s;
            }

            return null;
        }

        private List<IStructuralElement> SelectElementsInBox(Point p0, Point p1, bool crossing)
        {
            var result = new List<IStructuralElement>();
            double l = Math.Min(p0.X, p1.X);
            double r = Math.Max(p0.X, p1.X);
            double t = Math.Min(p0.Y, p1.Y);
            double b = Math.Max(p0.Y, p1.Y);

            if (_isElevationView)
                return SelectElevationInBox(p0, p1, crossing);

            if (_is3DMode)
            {
                if (_camera == null) return result;
                (bool Ok, double X, double Y) ProjectFn(Point3D pt)
                {
                    bool ok = Project3D(pt, out double sx, out double sy);
                    return (ok, sx, sy);
                }

                foreach (var (el, mesh) in _meshOf3D)
                {
                    if (Picking3D.InSelectionBox3D(mesh, ProjectFn, l, r, t, b, crossing))
                        result.Add(el);
                }
                return result;
            }

            // 2D Window / Crossing
            foreach (ColumnRecord c in _frame.Columns)
            {
                if (!IsColumnVisibleIn2D(c)) continue;
                Point pt = ToScreen(c.X, c.Y);
                double hw = Math.Max(8, c.Width * _scale) / 2.0;
                double hd = Math.Max(8, c.Depth * _scale) / 2.0;
                double minX = pt.X - hw, maxX = pt.X + hw, minY = pt.Y - hd, maxY = pt.Y + hd;
                bool hit = crossing
                    ? !(maxX < l || minX > r || maxY < t || minY > b)
                    : (minX >= l && maxX <= r && minY >= t && maxY <= b);
                if (hit) result.Add(c);
            }

            foreach (BeamRecord bm in _frame.Beams)
            {
                if (!IsBeamVisibleIn2D(bm)) continue;
                Point a = ToScreen(bm.X1, bm.Y1);
                Point c = ToScreen(bm.X2, bm.Y2);
                bool hit = crossing
                    ? Geometry2D.SegmentsIntersectRect2D(a, c, l, r, t, b)
                    : (a.X >= l && a.X <= r && a.Y >= t && a.Y <= b &&
                       c.X >= l && c.X <= r && c.Y >= t && c.Y <= b);
                if (hit) result.Add(bm);
            }

            foreach (SlabRecord sl in _frame.Slabs)
            {
                if (!IsSlabVisibleIn2D(sl)) continue;
                var pts = sl.Boundary.Select(q => ToScreen(q.X, q.Y)).ToList();
                bool hit;
                if (!crossing)
                {
                    hit = pts.All(q => q.X >= l && q.X <= r && q.Y >= t && q.Y <= b);
                }
                else
                {
                    hit = pts.Any(q => q.X >= l && q.X <= r && q.Y >= t && q.Y <= b);
                    if (!hit)
                    {
                        for (int i = 0; i < pts.Count && !hit; i++)
                            hit = Geometry2D.SegmentsIntersectRect2D(pts[i], pts[(i + 1) % pts.Count], l, r, t, b);
                    }
                    if (!hit)
                    {
                        var polyP2 = pts.Select(q => new P2(q.X, q.Y)).ToList();
                        var center = new P2((l + r) / 2.0, (t + b) / 2.0);
                        hit = Geometry2D.PointInPolygon(center, polyP2);
                    }
                }
                if (hit) result.Add(sl);
            }

            return result;
        }

        private List<P2> FindIntersectionsInRect(Point p0, Point p1, bool crossing)
        {
            var result = new List<P2>();
            if (_lastXs == null || _lastYs == null) return result;

            double l = Math.Min(p0.X, p1.X);
            double r = Math.Max(p0.X, p1.X);
            double t = Math.Min(p0.Y, p1.Y);
            double b = Math.Max(p0.Y, p1.Y);

            foreach (double x in _lastXs)
            {
                foreach (double y in _lastYs)
                {
                    if (IsIntersectionInBox(x, y, l, r, t, b, crossing))
                        result.Add(new P2(x, y));
                }
            }

            return result;
        }

        private bool IsIntersectionInBox(double x, double y, double l, double r, double t, double b, bool crossing)
        {
            if (!_is3DMode)
            {
                Point p = ToScreen(x, y);
                return p.X >= l && p.X <= r && p.Y >= t && p.Y <= b;
            }

            if (_activeStoryIndex >= 0 && _activeStoryIndex < _frame.StoriesZ.Count - 1)
            {
                double z0 = _frame.StoriesZ[_activeStoryIndex];
                double z1 = _frame.StoriesZ[_activeStoryIndex + 1];
                bool topOk = Project3D(new Point3D(x, y, z1), out double tx, out double ty)
                             && tx >= l && tx <= r && ty >= t && ty <= b;
                bool botOk = Project3D(new Point3D(x, y, z0), out double bx, out double by)
                             && bx >= l && bx <= r && by >= t && by <= b;
                return crossing ? (topOk || botOk) : topOk;
            }

            if (_frame.StoriesZ.Count < 2)
                return Project3D(new Point3D(x, y, 0), out double px, out double py)
                       && px >= l && px <= r && py >= t && py <= b;

            if (crossing)
            {
                foreach (double z in _frame.StoriesZ)
                {
                    if (Project3D(new Point3D(x, y, z), out double sx, out double sy)
                        && sx >= l && sx <= r && sy >= t && sy <= b)
                        return true;
                }
                return false;
            }

            bool baseInside = Project3D(new Point3D(x, y, _frame.StoriesZ[0]), out double b0x, out double b0y)
                              && b0x >= l && b0x <= r && b0y >= t && b0y <= b;
            bool roofInside = Project3D(new Point3D(x, y, _frame.StoriesZ[^1]), out double r0x, out double r0y)
                              && r0x >= l && r0x <= r && r0y >= t && r0y <= b;
            return baseInside && roofInside;
        }

        // =====================================================================
        // LƯỚI TRỤC, SÀN, DẦM, CỘT 2D (MẶT PHẲNG XY)
        // =====================================================================

        public bool TryDrawGrid(string spanXText, string spanYText, out string statusMessage)
        {
            if (!TryParseSpans(spanXText, out double[] spanX) ||
                !TryParseSpans(spanYText, out double[] spanY))
            {
                statusMessage = "Dữ liệu nhịp không hợp lệ. Ví dụ: 6 6 7.2";
                return false;
            }

            _lastXs = Accumulate(spanX);
            _lastYs = Accumulate(spanY);

            _frame.GridX.Clear();
            _frame.GridX.AddRange(_lastXs);
            _frame.GridY.Clear();
            _frame.GridY.AddRange(_lastYs);

            _frame.ClearElements();
            _selected.Clear();
            _undo.Clear();
            CancelTransientInteraction();

            SetViewMode(false);
            Redraw();
            NotifySummary();
            NotifySelection();
            statusMessage = $"2D: {_lastXs.Length} trục X, {_lastYs.Length} trục Y (chưa có cột/dầm/sàn)";
            return true;
        }

        /// <summary>
        /// Nút "Update": áp nhịp X/Y và chiều cao tầng mới nhưng GIỮ cột, dầm, sàn đã vẽ.
        /// Mỗi cấu kiện bám theo chỉ số trục: trục thứ i của lưới cũ → trục thứ i của lưới mới
        /// (thêm nhịp / thêm tầng ở cuối: cấu kiện cũ đứng yên; sửa độ dài nhịp / chiều cao tầng:
        /// các cấu kiện phía sau dời theo). Cấu kiện nằm trên trục / tầng bị bớt đi sẽ bị xóa.
        /// </summary>
        public bool TryUpdateGrid(string spanXText, string spanYText, string storyHeightsText, out string statusMessage)
        {
            if (_lastXs == null || _lastYs == null || _frame.StoriesZ.Count < 2)
            {
                statusMessage = "Chưa có mô hình để cập nhật - hãy bấm \"Vẽ lưới trục\" trước.";
                return false;
            }

            if (!TryParseSpans(spanXText, out double[] spanX) ||
                !TryParseSpans(spanYText, out double[] spanY) ||
                !TryParseSpans(storyHeightsText, out double[] storyHeights))
            {
                statusMessage = "Dữ liệu nhịp hoặc chiều cao tầng không hợp lệ. Ví dụ: 6 6 7.2";
                return false;
            }

            double[] oldX = _lastXs.ToArray();
            double[] oldY = _lastYs.ToArray();
            double[] oldZ = _frame.StoriesZ.ToArray();
            double[] newX = Accumulate(spanX);
            double[] newY = Accumulate(spanY);
            double[] newZ = Accumulate(storyHeights);

            // Ánh xạ một toạ độ cũ sang toạ độ mới theo chỉ số trục; false = trục đó không còn
            static bool Map(double[] oldGrid, double[] newGrid, double v, out double result)
            {
                for (int i = 0; i < oldGrid.Length; i++)
                {
                    if (Math.Abs(oldGrid[i] - v) < 1e-3)
                    {
                        result = i < newGrid.Length ? newGrid[i] : 0;
                        return i < newGrid.Length;
                    }
                }
                result = v; // không nằm trên lưới cũ: giữ nguyên
                return true;
            }

            // Bước 1: tính toạ độ mới cho mọi cấu kiện, chưa thay đổi gì
            var colMoves = new List<(ColumnRecord El, double X, double Y, double Zb, double Zt)>();
            var beamMoves = new List<(BeamRecord El, double X1, double Y1, double Z1, double X2, double Y2, double Z2)>();
            var slabMoves = new List<(SlabRecord El, double Z, List<P2> Pts)>();
            var removed = new List<IStructuralElement>();

            foreach (ColumnRecord c in _frame.Columns)
            {
                if (Map(oldX, newX, c.X, out double x) && Map(oldY, newY, c.Y, out double y) &&
                    Map(oldZ, newZ, c.ZBottom, out double zb) && Map(oldZ, newZ, c.ZTop, out double zt))
                    colMoves.Add((c, x, y, zb, zt));
                else
                    removed.Add(c);
            }

            foreach (BeamRecord b in _frame.Beams)
            {
                if (Map(oldX, newX, b.X1, out double x1) && Map(oldY, newY, b.Y1, out double y1) && Map(oldZ, newZ, b.Z1, out double z1) &&
                    Map(oldX, newX, b.X2, out double x2) && Map(oldY, newY, b.Y2, out double y2) && Map(oldZ, newZ, b.Z2, out double z2))
                    beamMoves.Add((b, x1, y1, z1, x2, y2, z2));
                else
                    removed.Add(b);
            }

            foreach (SlabRecord sl in _frame.Slabs)
            {
                bool ok = Map(oldZ, newZ, sl.Elevation, out double ze);
                var pts = new List<P2>();
                foreach (P2 q in sl.Boundary)
                {
                    if (ok && Map(oldX, newX, q.X, out double qx) && Map(oldY, newY, q.Y, out double qy))
                        pts.Add(new P2(qx, qy));
                    else
                        ok = false;
                }

                if (ok) slabMoves.Add((sl, ze, pts));
                else removed.Add(sl);
            }

            // Bước 2: áp dụng
            foreach (IStructuralElement el in removed)
                _frame.RemoveElement(el);

            foreach (var m in colMoves)
            {
                m.El.X = m.X; m.El.Y = m.Y; m.El.ZBottom = m.Zb; m.El.ZTop = m.Zt;
            }
            foreach (var m in beamMoves)
            {
                m.El.X1 = m.X1; m.El.Y1 = m.Y1; m.El.Z1 = m.Z1;
                m.El.X2 = m.X2; m.El.Y2 = m.Y2; m.El.Z2 = m.Z2;
            }
            foreach (var m in slabMoves)
            {
                m.El.Elevation = m.Z;
                for (int i = 0; i < m.Pts.Count; i++) m.El.Boundary[i] = m.Pts[i];
            }

            _lastXs = newX;
            _lastYs = newY;
            _lastZs = newZ;
            _frame.GridX.Clear(); _frame.GridX.AddRange(newX);
            _frame.GridY.Clear(); _frame.GridY.AddRange(newY);
            _frame.StoriesZ.Clear(); _frame.StoriesZ.AddRange(newZ);

            // Lịch sử Undo/Redo tham chiếu toạ độ cũ nên không còn hợp lệ
            _undo.Clear();
            PruneSelection();
            CancelTransientInteraction();
            if (_activeStoryIndex >= newZ.Length - 1) _activeStoryIndex = -1;

            EnsureScene3D();
            if (_isElevationView)
            {
                SetElevationView();          // dựng lại danh sách trục + vẽ lại
            }
            else if (_is3DMode)
            {
                RebuildAll3D();              // giữ nguyên góc nhìn hiện tại
            }
            else
            {
                Redraw();
                RebuildAll3D();
            }

            StoryOptionsChanged?.Invoke(_frame.GetStoryOptions());
            NotifySummary();
            NotifySelection();
            UpdateHintText();

            int kept = colMoves.Count + beamMoves.Count + slabMoves.Count;
            statusMessage = $"Update: {newX.Length} trục X, {newY.Length} trục Y, {newZ.Length - 1} tầng | giữ {kept} cấu kiện"
                            + (removed.Count > 0 ? $", xóa {removed.Count} cấu kiện nằm trên trục/tầng đã bỏ" : string.Empty);
            return true;
        }

        private void GridCanvas_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (!_is3DMode && _lastXs != null && _lastYs != null)
                Redraw();
        }

        private void RefreshScene()
        {
            if (!_is3DMode && _lastXs != null && _lastYs != null)
                Redraw2DOnly();
            RebuildAll3D();
        }

        private void Redraw()
        {
            if (_lastXs == null || _lastYs == null) return;
            if (GridCanvas.ActualWidth < 2 * PaddingPx + 50 || GridCanvas.ActualHeight < 2 * PaddingPx + 50)
                return;

            if (_isElevationView)
                FitElevationToCanvas();
            else
                FitToCanvas(_lastXs[^1], _lastYs[^1]);
            Redraw2DOnly();
        }

        private void Redraw2DOnly()
        {
            if (_lastXs == null || _lastYs == null) return;

            if (_isElevationView)
            {
                DrawElevation();
                return;
            }

            GridCanvas.Children.Clear();
            DrawAxes(_lastXs, _lastYs);
            DrawIntersectionNodes(_lastXs, _lastYs);
            DrawSlabs2D();
            DrawBeams2D();
            DrawColumns2D();
            DrawDimensions(_lastXs, _lastYs);
        }

        private Point ToScreen(double x, double y)
            => new(_originX + x * _scale, _originY - y * _scale);

        private void FitToCanvas(double totalX, double totalY)
        {
            double w = GridCanvas.ActualWidth;
            double h = GridCanvas.ActualHeight;
            double worldW = totalX + 2 * AxisExtension;
            double worldH = totalY + 2 * AxisExtension;

            _scale = Math.Min((w - 2 * PaddingPx) / worldW, (h - 2 * PaddingPx) / worldH);
            _originX = (w - totalX * _scale) / 2;
            _originY = (h + totalY * _scale) / 2;
        }

        private void DrawAxes(double[] xs, double[] ys)
        {
            double totalX = xs[^1], totalY = ys[^1];
            var axisBrush = Brushes.Red;
            var dash = new DoubleCollection { 12, 4, 2, 4 };

            for (int i = 0; i < xs.Length; i++)
            {
                Point bottom = ToScreen(xs[i], -AxisExtension);
                Point top = ToScreen(xs[i], totalY + AxisExtension);
                AddLine(bottom, top, axisBrush, 1.2, dash);
                AddBubble(new Point(top.X, top.Y - BubbleRadius), (i + 1).ToString());
            }

            for (int j = 0; j < ys.Length; j++)
            {
                Point left = ToScreen(-AxisExtension, ys[j]);
                Point right = ToScreen(totalX + AxisExtension, ys[j]);
                AddLine(left, right, axisBrush, 1.2, dash);
                AddBubble(new Point(left.X - BubbleRadius, left.Y), ((char)('A' + j)).ToString());
            }
        }

        private void DrawIntersectionNodes(double[] xs, double[] ys)
        {
            var nodeBrush = new SolidColorBrush(Color.FromRgb(100, 116, 139));
            foreach (double x in xs)
            {
                foreach (double y in ys)
                {
                    Point c = ToScreen(x, y);
                    var dot = new Ellipse { Width = 5, Height = 5, Fill = nodeBrush };
                    Canvas.SetLeft(dot, c.X - 2.5);
                    Canvas.SetTop(dot, c.Y - 2.5);
                    GridCanvas.Children.Add(dot);
                }
            }
        }

        private void DrawSlabs2D()
        {
            var normalFill = new SolidColorBrush(Color.FromArgb(95, 156, 204, 101));
            var normalStroke = new SolidColorBrush(Color.FromRgb(156, 204, 101));
            var selFill = new SolidColorBrush(Color.FromArgb(135, 250, 204, 21));
            var selStroke = new SolidColorBrush(Color.FromRgb(250, 204, 21));

            foreach (SlabRecord sl in _frame.Slabs)
            {
                if (!IsSlabVisibleIn2D(sl)) continue;
                bool isSel = _selected.Contains(sl);

                var poly = new Polygon
                {
                    Points = new PointCollection(sl.Boundary.Select(q => ToScreen(q.X, q.Y))),
                    Fill = isSel ? selFill : normalFill,
                    Stroke = isSel ? selStroke : normalStroke,
                    StrokeThickness = isSel ? 2.5 : 1.2
                };
                GridCanvas.Children.Add(poly);
            }
        }

        private void DrawBeams2D()
        {
            var beamBrush = new SolidColorBrush(Color.FromRgb(239, 138, 60));
            var beamStroke = new SolidColorBrush(Color.FromRgb(251, 191, 116));
            var selBrush = new SolidColorBrush(Color.FromRgb(250, 204, 21));

            foreach (BeamRecord beam in _frame.Beams)
            {
                if (!IsBeamVisibleIn2D(beam)) continue;
                bool isSel = _selected.Contains(beam);

                Point p1 = ToScreen(beam.X1, beam.Y1);
                Point p2 = ToScreen(beam.X2, beam.Y2);
                double widthPx = Math.Max(4, beam.Width * _scale);

                GridCanvas.Children.Add(new Line
                {
                    X1 = p1.X,
                    Y1 = p1.Y,
                    X2 = p2.X,
                    Y2 = p2.Y,
                    Stroke = isSel ? selBrush : beamStroke,
                    StrokeThickness = widthPx + (isSel ? 4 : 1.5),
                    StrokeStartLineCap = PenLineCap.Flat,
                    StrokeEndLineCap = PenLineCap.Flat
                });

                GridCanvas.Children.Add(new Line
                {
                    X1 = p1.X,
                    Y1 = p1.Y,
                    X2 = p2.X,
                    Y2 = p2.Y,
                    Stroke = beamBrush,
                    StrokeThickness = widthPx,
                    StrokeStartLineCap = PenLineCap.Flat,
                    StrokeEndLineCap = PenLineCap.Flat
                });
            }
        }

        private void DrawColumns2D()
        {
            var colFill = new SolidColorBrush(Color.FromRgb(120, 144, 156));
            var colStroke = new SolidColorBrush(Color.FromRgb(226, 232, 240));
            var selStroke = new SolidColorBrush(Color.FromRgb(250, 204, 21));

            // Vẽ cột chưa chọn trước, cột đang chọn sau để viền highlight luôn nổi bật
            foreach (ColumnRecord col in _frame.Columns.OrderBy(c => _selected.Contains(c)))
            {
                if (!IsColumnVisibleIn2D(col)) continue;
                bool isSel = _selected.Contains(col);

                double wPx = Math.Max(8, col.Width * _scale);
                double dPx = Math.Max(8, col.Depth * _scale);
                Point c = ToScreen(col.X, col.Y);
                var rect = new Rectangle
                {
                    Width = wPx,
                    Height = dPx,
                    Fill = colFill,
                    Stroke = isSel ? selStroke : colStroke,
                    StrokeThickness = isSel ? 2.8 : 1.2
                };
                Canvas.SetLeft(rect, c.X - wPx / 2);
                Canvas.SetTop(rect, c.Y - dPx / 2);
                GridCanvas.Children.Add(rect);
            }
        }

        private void DrawDimensions(double[] xs, double[] ys)
        {
            double totalX = xs[^1];

            for (int i = 0; i < xs.Length - 1; i++)
            {
                Point a = ToScreen(xs[i], -DimOffset);
                Point b = ToScreen(xs[i + 1], -DimOffset);
                AddLine(a, b, Brushes.LimeGreen, 1, null);
                AddTick(a); AddTick(b);
                AddLabel(new Point((a.X + b.X) / 2, a.Y - 10), ToMillimetre(xs[i + 1] - xs[i]), 0);
            }

            for (int j = 0; j < ys.Length - 1; j++)
            {
                Point a = ToScreen(totalX + DimOffset, ys[j]);
                Point b = ToScreen(totalX + DimOffset, ys[j + 1]);
                AddLine(a, b, Brushes.LimeGreen, 1, null);
                AddTick(a); AddTick(b);
                AddLabel(new Point(a.X - 10, (a.Y + b.Y) / 2), ToMillimetre(ys[j + 1] - ys[j]), -90);
            }
        }

        private void AddLine(Point a, Point b, Brush brush, double thickness, DoubleCollection? dash)
        {
            var line = new Line { X1 = a.X, Y1 = a.Y, X2 = b.X, Y2 = b.Y, Stroke = brush, StrokeThickness = thickness };
            if (dash != null) line.StrokeDashArray = dash;
            GridCanvas.Children.Add(line);
        }

        private void AddBubble(Point center, string text)
        {
            var bubble = new Grid { Width = 2 * BubbleRadius, Height = 2 * BubbleRadius };
            bubble.Children.Add(new Ellipse { Stroke = Brushes.Black, StrokeThickness = 1.5, Fill = Brushes.White });
            bubble.Children.Add(new TextBlock
            {
                Text = text,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.Black,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            });
            Canvas.SetLeft(bubble, center.X - BubbleRadius);
            Canvas.SetTop(bubble, center.Y - BubbleRadius);
            GridCanvas.Children.Add(bubble);
        }

        private void AddTick(Point p)
        {
            const double t = 5;
            AddLine(new Point(p.X - t, p.Y + t), new Point(p.X + t, p.Y - t), Brushes.LimeGreen, 1.5, null);
        }

        private void AddLabel(Point p, string text, double angleDeg)
        {
            var tb = new TextBlock { Text = text, Foreground = Brushes.LimeGreen, FontSize = 13 };
            tb.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Size s = tb.DesiredSize;
            tb.RenderTransformOrigin = new Point(0.5, 0.5);
            tb.RenderTransform = new RotateTransform(angleDeg);
            Canvas.SetLeft(tb, p.X - s.Width / 2);
            Canvas.SetTop(tb, p.Y - s.Height / 2);
            GridCanvas.Children.Add(tb);
        }

        // =====================================================================
        // MẶT ĐỨNG 2D (ELEVATION) — CHIẾU LÊN MẶT PHẲNG ĐỨNG QUA MỘT TRỤC LƯỚI
        //   Mặt phẳng y = const : nhìn từ -Y về +Y, trục ngang = X (phải = +X)
        //   Mặt phẳng x = const : nhìn từ +X về -X, trục ngang = Y (phải = +Y)
        //   Cấu kiện nằm trên / cắt qua mặt phẳng: vẽ đậm và chọn được.
        //   Cấu kiện phía sau mặt phẳng: vẽ mờ (chỉ để tham chiếu, không chọn).
        //   Cấu kiện phía trước mặt phẳng: ẩn (như một mặt cắt đứng).
        // =====================================================================

        private const double ElvEps = 1e-3;

        private double ElvH(double x, double y) => _elvPlane!.IsXPlane ? y : x;

        private double ElvS(double x, double y) => _elvPlane!.IsXPlane ? -x : y;

        private double[] ElvGridH() => _elvPlane!.IsXPlane ? _lastYs! : _lastXs!;

        private static Point[] ElvRect(double h0, double h1, double z0, double z1)
            => new[] { new Point(h0, z0), new Point(h1, z0), new Point(h1, z1), new Point(h0, z1) };

        private void FitElevationToCanvas()
        {
            if (_elvPlane == null || _lastXs == null || _lastYs == null || _frame.StoriesZ.Count < 2) return;

            double[] gridH = ElvGridH();
            double w = GridCanvas.ActualWidth;
            double h = GridCanvas.ActualHeight;

            double hSpan = gridH[^1] - gridH[0];
            double zBot = _frame.StoriesZ[0];
            double zTop = _frame.StoriesZ[^1];
            double zSpan = zTop - zBot;

            double worldW = hSpan + 2 * AxisExtension;
            double worldH = zSpan + 2 * AxisExtension;

            // Chừa thêm bên trái cho nhãn cao độ tầng
            _scale = Math.Min((w - 2 * PaddingPx - 40) / worldW, (h - 2 * PaddingPx) / worldH);
            _originX = w / 2 - (gridH[0] + hSpan / 2) * _scale;
            _originY = h / 2 + (zBot + zSpan / 2) * _scale;
        }

        /// <summary>Các đoạn (h0, h1) mà mặt phẳng cắt đi qua bên trong sàn.</summary>
        private List<(double H0, double H1)> SlabCutIntervals(SlabRecord sl, double s0)
        {
            var pts = sl.Boundary.Select(q => (H: ElvH(q.X, q.Y), S: ElvS(q.X, q.Y))).ToList();
            var crossings = new List<double>();
            int n = pts.Count;
            for (int i = 0; i < n; i++)
            {
                var a = pts[i];
                var b = pts[(i + 1) % n];
                if ((a.S > s0 + 1e-6) != (b.S > s0 + 1e-6))
                {
                    double t = (s0 - a.S) / (b.S - a.S);
                    crossings.Add(a.H + t * (b.H - a.H));
                }
            }

            var result = new List<(double, double)>();
            crossings.Sort();
            for (int i = 0; i + 1 < crossings.Count; i += 2)
                if (crossings[i + 1] - crossings[i] > ElvEps)
                    result.Add((crossings[i], crossings[i + 1]));

            // Mặt phẳng trùng cạnh biên của sàn: lấy phần cạnh nằm trên mặt phẳng
            if (result.Count == 0)
            {
                var onPlane = pts.Where(p => Math.Abs(p.S - s0) <= ElvEps).Select(p => p.H).ToList();
                if (onPlane.Count >= 2)
                    result.Add((onPlane.Min(), onPlane.Max()));
            }
            return result;
        }

        /// <summary>Dựng danh sách hình chiếu theo thứ tự vẽ: phần phía sau (mờ) trước, phần trên mặt phẳng sau.</summary>
        private List<ElvItem> BuildElevationItems()
        {
            var all = new List<ElvItem>();
            if (_elvPlane == null) return all;

            double s0 = _elvPlane.Depth;
            bool xPlane = _elvPlane.IsXPlane;

            foreach (SlabRecord sl in _frame.Slabs)
            {
                if (sl.Boundary.Count < 3) continue;

                double minS = double.MaxValue, maxS = double.MinValue;
                double minH = double.MaxValue, maxH = double.MinValue;
                foreach (P2 q in sl.Boundary)
                {
                    double h = ElvH(q.X, q.Y), s = ElvS(q.X, q.Y);
                    minS = Math.Min(minS, s); maxS = Math.Max(maxS, s);
                    minH = Math.Min(minH, h); maxH = Math.Max(maxH, h);
                }

                double zTop = sl.Elevation;
                double zBot = zTop - sl.Thickness;

                if (minS - ElvEps <= s0 && s0 <= maxS + ElvEps)
                {
                    foreach (var (h0, h1) in SlabCutIntervals(sl, s0))
                        all.Add(new ElvItem(sl, ElvKind.Slab, true, ElvRect(h0, h1, zBot, zTop)));
                }
                else if (minS > s0)
                {
                    all.Add(new ElvItem(sl, ElvKind.Slab, false, ElvRect(minH, maxH, zBot, zTop)));
                }
            }

            foreach (BeamRecord b in _frame.Beams)
            {
                double h1 = ElvH(b.X1, b.Y1), h2 = ElvH(b.X2, b.Y2);
                double s1 = ElvS(b.X1, b.Y1), s2 = ElvS(b.X2, b.Y2);

                bool onPlane = Math.Abs(s1 - s0) <= ElvEps && Math.Abs(s2 - s0) <= ElvEps;
                if (!onPlane && Math.Max(s1, s2) <= s0 + ElvEps) continue; // nằm hẳn phía trước

                Point[] poly;
                if (Math.Abs(h1 - h2) < ElvEps)
                {
                    // Dầm vuông góc mặt phẳng: thấy tiết diện (bề rộng theo phương ngang)
                    double hw = b.Width / 2.0;
                    poly = ElvRect(h1 - hw, h1 + hw, Math.Min(b.Z1, b.Z2) - b.Height, Math.Max(b.Z1, b.Z2));
                }
                else
                {
                    // Mặt trên dầm tại Z, mặt dưới thấp hơn Height (khớp FrameExtruder.CreateBeamMesh)
                    poly = new[]
                    {
                        new Point(h1, b.Z1), new Point(h2, b.Z2),
                        new Point(h2, b.Z2 - b.Height), new Point(h1, b.Z1 - b.Height)
                    };
                }
                all.Add(new ElvItem(b, ElvKind.Beam, onPlane, poly));
            }

            foreach (ColumnRecord c in _frame.Columns)
            {
                double h = ElvH(c.X, c.Y);
                double s = ElvS(c.X, c.Y);
                double hHalf = xPlane ? c.Depth / 2.0 : c.Width / 2.0;   // nửa bề rộng theo phương ngang
                double sHalf = xPlane ? c.Width / 2.0 : c.Depth / 2.0;   // nửa bề rộng theo phương sâu

                bool inPlane = Math.Abs(s - s0) <= sHalf + ElvEps;
                if (!inPlane && s - sHalf <= s0) continue;               // nằm hẳn phía trước

                all.Add(new ElvItem(c, ElvKind.Column, inPlane, ElvRect(h - hHalf, h + hHalf, c.ZBottom, c.ZTop)));
            }

            // OrderBy ổn định: mờ trước, đậm sau; trong mỗi nhóm: sàn → dầm → cột
            return all.OrderBy(i => i.InPlane ? 1 : 0).ThenBy(i => (int)i.Kind).ToList();
        }

        private void DrawElevation()
        {
            if (_elvPlane == null || _lastXs == null || _lastYs == null || _frame.StoriesZ.Count < 2) return;

            double[] gridH = ElvGridH();
            GridCanvas.Children.Clear();
            DrawElevationGridAndLevels(gridH);
            DrawElevationElements();
            DrawElevationDimensions(gridH);
            DrawElevationTitle();
        }

        private void DrawElevationGridAndLevels(double[] gridH)
        {
            var axisBrush = Brushes.Red;
            var axisDash = new DoubleCollection { 12, 4, 2, 4 };
            var levelBrush = new SolidColorBrush(Color.FromRgb(100, 116, 139));
            var levelDash = new DoubleCollection { 4, 3 };
            var levelText = new SolidColorBrush(Color.FromRgb(148, 163, 184));

            double h0 = gridH[0], h1 = gridH[^1];
            double zBot = _frame.StoriesZ[0], zTop = _frame.StoriesZ[^1];

            // Đường cao độ các tầng (đường đáy đậm, liền)
            for (int k = 0; k < _frame.StoriesZ.Count; k++)
            {
                double z = _frame.StoriesZ[k];
                Point a = ToScreen(h0 - AxisExtension, z);
                Point b = ToScreen(h1 + AxisExtension, z);
                if (k == 0)
                    AddLine(a, b, levelBrush, 2.5, null);
                else
                    AddLine(a, b, levelBrush, 1, levelDash);

                string name = k == 0 ? "Base" : $"T{k}";
                AddText(new Point(a.X - 6, a.Y), $"{name}  +{z:0.###}", levelText, 12, 1.0, 0.5);
            }

            // Các trục đứng
            for (int i = 0; i < gridH.Length; i++)
            {
                Point bottom = ToScreen(gridH[i], zBot - AxisExtension);
                Point top = ToScreen(gridH[i], zTop + AxisExtension);
                AddLine(bottom, top, axisBrush, 1.2, axisDash);

                // Trục ngang là X → nhãn số; trục ngang là Y → nhãn chữ (đúng quy ước DrawAxes của mặt bằng)
                string label = _elvPlane!.IsXPlane ? ((char)('A' + i)).ToString() : (i + 1).ToString();
                AddBubble(new Point(top.X, top.Y - BubbleRadius), label);
            }
        }

        private (Color Fill, Color Stroke) ElvColors(ElvKind kind, bool inPlane)
        {
            return kind switch
            {
                ElvKind.Slab => inPlane
                    ? (Color.FromRgb(124, 170, 80), Color.FromRgb(156, 204, 101))
                    : (Color.FromArgb(55, 156, 204, 101), Color.FromArgb(110, 156, 204, 101)),
                ElvKind.Beam => inPlane
                    ? (Color.FromRgb(239, 138, 60), Color.FromRgb(251, 191, 116))
                    : (Color.FromArgb(65, 239, 138, 60), Color.FromArgb(120, 251, 191, 116)),
                _ => inPlane
                    ? (Color.FromRgb(120, 144, 156), Color.FromRgb(226, 232, 240))
                    : (Color.FromArgb(70, 120, 144, 156), Color.FromArgb(120, 226, 232, 240)),
            };
        }

        private void DrawElevationElements()
        {
            var selStroke = new SolidColorBrush(Color.FromRgb(250, 204, 21));

            foreach (ElvItem it in BuildElevationItems())
            {
                bool isSel = _selected.Contains(it.Element);
                var (fill, stroke) = ElvColors(it.Kind, it.InPlane);

                var poly = new Polygon
                {
                    Points = new PointCollection(it.Poly.Select(p => ToScreen(p.X, p.Y))),
                    Fill = new SolidColorBrush(fill),
                    Stroke = isSel ? selStroke : new SolidColorBrush(stroke),
                    StrokeThickness = isSel ? 2.6 : (it.InPlane ? 1.2 : 0.8)
                };
                if (!it.InPlane && !isSel)
                    poly.StrokeDashArray = new DoubleCollection { 3, 2 };

                GridCanvas.Children.Add(poly);
            }
        }

        private void DrawElevationDimensions(double[] gridH)
        {
            double zBot = _frame.StoriesZ[0];
            double hMax = gridH[^1];

            for (int i = 0; i < gridH.Length - 1; i++)
            {
                Point a = ToScreen(gridH[i], zBot - DimOffset);
                Point b = ToScreen(gridH[i + 1], zBot - DimOffset);
                AddLine(a, b, Brushes.LimeGreen, 1, null);
                AddTick(a); AddTick(b);
                AddLabel(new Point((a.X + b.X) / 2, a.Y - 10), ToMillimetre(gridH[i + 1] - gridH[i]), 0);
            }

            for (int k = 0; k < _frame.StoriesZ.Count - 1; k++)
            {
                Point a = ToScreen(hMax + DimOffset, _frame.StoriesZ[k]);
                Point b = ToScreen(hMax + DimOffset, _frame.StoriesZ[k + 1]);
                AddLine(a, b, Brushes.LimeGreen, 1, null);
                AddTick(a); AddTick(b);
                AddLabel(new Point(a.X - 10, (a.Y + b.Y) / 2), ToMillimetre(_frame.StoriesZ[k + 1] - _frame.StoriesZ[k]), -90);
            }
        }

        private void DrawElevationTitle()
        {
            string dir = _elvPlane!.IsXPlane ? "nhìn từ +X về -X" : "nhìn từ -Y về +Y";
            string text = $"Elevation {_elvPlane.Label}  |  {dir}  |  nét mờ: cấu kiện phía sau mặt phẳng";
            AddText(new Point(12, Math.Max(20, GridCanvas.ActualHeight - 10)), text,
                    new SolidColorBrush(Color.FromRgb(148, 163, 184)), 12, 0.0, 1.0);
        }

        private void AddText(Point p, string text, Brush brush, double fontSize, double anchorX, double anchorY)
        {
            var tb = new TextBlock { Text = text, Foreground = brush, FontSize = fontSize };
            tb.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Size s = tb.DesiredSize;
            Canvas.SetLeft(tb, p.X - s.Width * anchorX);
            Canvas.SetTop(tb, p.Y - s.Height * anchorY);
            GridCanvas.Children.Add(tb);
        }

        /// <summary>Hộp bao trên màn hình của hình chiếu, nới ra tối thiểu minSize px để dễ click cấu kiện mỏng (sàn).</summary>
        private Rect ElvScreenBounds(ElvItem it, double minSize)
        {
            double l = double.MaxValue, t = double.MaxValue, r = double.MinValue, b = double.MinValue;
            foreach (Point wp in it.Poly)
            {
                Point sp = ToScreen(wp.X, wp.Y);
                l = Math.Min(l, sp.X); r = Math.Max(r, sp.X);
                t = Math.Min(t, sp.Y); b = Math.Max(b, sp.Y);
            }

            if (r - l < minSize) { double d = (minSize - (r - l)) / 2.0; l -= d; r += d; }
            if (b - t < minSize) { double d = (minSize - (b - t)) / 2.0; t -= d; b += d; }
            return new Rect(new Point(l, t), new Point(r, b));
        }

        private IStructuralElement? PickElevationAt(Point mousePx)
        {
            List<ElvItem> items = BuildElevationItems();
            // Duyệt ngược: cột → dầm → sàn (phần vẽ sau nằm trên)
            for (int i = items.Count - 1; i >= 0; i--)
            {
                if (!items[i].InPlane) continue;
                if (ElvScreenBounds(items[i], 8).Contains(mousePx))
                    return items[i].Element;
            }
            return null;
        }

        private List<IStructuralElement> SelectElevationInBox(Point p0, Point p1, bool crossing)
        {
            var result = new List<IStructuralElement>();
            var box = new Rect(p0, p1);

            foreach (ElvItem it in BuildElevationItems())
            {
                if (!it.InPlane) continue;
                Rect rb = ElvScreenBounds(it, 4);
                bool hit = crossing ? rb.IntersectsWith(box) : box.Contains(rb);
                if (hit && !result.Contains(it.Element))
                    result.Add(it.Element);
            }
            return result;
        }

        // =====================================================================
        // LƯỚI TRỤC, CỘT, DẦM & SÀN 3D — HỆ QUY CHIẾU (x, y, z) Z-UP
        // =====================================================================

        private void EnsureScene3D()
        {
            if (_sceneInitialized) return;

            _lightsGroup.Children.Add(new AmbientLight(Color.FromRgb(85, 85, 85)));
            _lightsGroup.Children.Add(new DirectionalLight(Color.FromRgb(215, 215, 215), new Vector3D(-0.6, -0.8, -1.0)));
            _lightsGroup.Children.Add(new DirectionalLight(Color.FromRgb(95, 95, 95), new Vector3D(0.9, 0.5, 0.6)));

            // Thứ tự vẽ: vật đặc trước, vật trong suốt (sàn) sau, preview cuối cùng (theo SceneBuilder.cs)
            Viewport3D.Children.Clear();
            foreach (Model3DGroup g in new[] { _lightsGroup, _gridGroup, _opaqueGroup, _transparentGroup, _previewGroup })
                Viewport3D.Children.Add(new ModelVisual3D { Content = g });

            _sceneInitialized = true;
        }

        public bool TryBuild3DGrid(string spanXText, string spanYText, string storyHeightsText, out string statusMessage)
        {
            if (!TryParseSpans(spanXText, out double[] spanX) ||
                !TryParseSpans(spanYText, out double[] spanY) ||
                !TryParseSpans(storyHeightsText, out double[] storyHeights))
            {
                statusMessage = "Dữ liệu nhịp hoặc chiều cao tầng không hợp lệ.";
                return false;
            }

            _lastXs = Accumulate(spanX);
            _lastYs = Accumulate(spanY);
            _lastZs = Accumulate(storyHeights);

            _frame.GridX.Clear();
            _frame.GridX.AddRange(_lastXs);
            _frame.GridY.Clear();
            _frame.GridY.AddRange(_lastYs);
            _frame.StoriesZ.Clear();
            _frame.StoriesZ.AddRange(_lastZs);

            _frame.ClearElements();
            _selected.Clear();
            _undo.Clear();
            _activeStoryIndex = -1;
            CancelTransientInteraction();

            EnsureScene3D();
            RebuildAll3D();
            FitCamera3D();

            StoryOptionsChanged?.Invoke(_frame.GetStoryOptions());
            NotifySummary();
            NotifySelection();
            UpdateHintText();

            statusMessage = $"3D: {_lastZs.Length - 1} tầng (chưa có cột/dầm/sàn)";
            return true;
        }

        private void RebuildAll3D()
        {
            if (!_sceneInitialized) return;
            RebuildGrid3D();
            RebuildElements3D();
        }

        private void RebuildGrid3D()
        {
            _gridGroup.Children.Clear();
            if (_lastXs == null || _lastYs == null || _lastZs == null) return;

            var matX = new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(239, 68, 68)));
            var matY = new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(34, 197, 94)));
            var matZ = new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(148, 163, 184)));

            const double r = 0.025;
            double minX = -AxisExtension, maxX = _lastXs[^1] + AxisExtension;
            double minY = -AxisExtension, maxY = _lastYs[^1] + AxisExtension;
            double maxZ = _lastZs[^1] + 0.6;

            foreach (double z in _lastZs)
                foreach (double y in _lastYs)
                    _gridGroup.Children.Add(CreateSegment(new Point3D(minX, y, z), new Point3D(maxX, y, z), r, matX));

            foreach (double z in _lastZs)
                foreach (double x in _lastXs)
                    _gridGroup.Children.Add(CreateSegment(new Point3D(x, minY, z), new Point3D(x, maxY, z), r, matY));

            foreach (double x in _lastXs)
                foreach (double y in _lastYs)
                    _gridGroup.Children.Add(CreateSegment(new Point3D(x, y, 0), new Point3D(x, y, maxZ), r, matZ));
        }

        private void RebuildElements3D()
        {
            _opaqueGroup.Children.Clear();
            _transparentGroup.Children.Clear();
            _meshOf3D.Clear();

            foreach (ColumnRecord col in _frame.Columns)
            {
                MeshGeometry3D mesh = FrameExtruder.CreateColumnMesh(col.X, col.Y, col.ZBottom, col.ZTop, col.Width, col.Depth);
                Material mat = _selected.Contains(col) ? ColumnSelectedMaterial : ColumnMaterial;
                _opaqueGroup.Children.Add(new GeometryModel3D(mesh, mat) { BackMaterial = mat });
                _meshOf3D[col] = mesh;
            }

            foreach (BeamRecord beam in _frame.Beams)
            {
                MeshGeometry3D mesh = FrameExtruder.CreateBeamMesh(
                    new Point3D(beam.X1, beam.Y1, beam.Z1),
                    new Point3D(beam.X2, beam.Y2, beam.Z2),
                    beam.Width,
                    beam.Height);
                Material mat = _selected.Contains(beam) ? BeamSelectedMaterial : BeamMaterial;
                _opaqueGroup.Children.Add(new GeometryModel3D(mesh, mat) { BackMaterial = mat });
                _meshOf3D[beam] = mesh;
            }

            foreach (SlabRecord slab in _frame.Slabs)
            {
                try
                {
                    MeshGeometry3D mesh = FrameExtruder.CreateSlabMesh(slab.Boundary, slab.Elevation, slab.Thickness);
                    Material mat = _selected.Contains(slab) ? SlabSelectedMaterial : SlabMaterial;
                    _transparentGroup.Children.Add(new GeometryModel3D(mesh, mat) { BackMaterial = mat });
                    _meshOf3D[slab] = mesh;
                }
                catch (InvalidOperationException)
                {
                    // Bỏ qua nếu đa giác lỗi
                }
            }
        }

        private static GeometryModel3D CreateSegment(Point3D a, Point3D b, double radius, Material mat)
        {
            Vector3D axis = b - a;
            double len = axis.Length;
            if (len < 1e-5) return new GeometryModel3D();
            axis.Normalize();

            Vector3D refVec = Math.Abs(axis.Z) < 0.9 ? new Vector3D(0, 0, 1) : new Vector3D(1, 0, 0);
            Vector3D u = Vector3D.CrossProduct(axis, refVec); u.Normalize();
            Vector3D v = Vector3D.CrossProduct(axis, u);

            Point3D[] p =
            {
                a + u * radius, a + v * radius, a - u * radius, a - v * radius,
                b + u * radius, b + v * radius, b - u * radius, b - v * radius
            };

            int[] tri =
            {
                0,4,1, 1,4,5,
                1,5,2, 2,5,6,
                2,6,3, 3,6,7,
                3,7,0, 0,7,4
            };

            var mesh = new MeshGeometry3D
            {
                Positions = new Point3DCollection(p),
                TriangleIndices = new Int32Collection(tri)
            };
            return new GeometryModel3D(mesh, mat) { BackMaterial = mat };
        }

        // =====================================================================
        // VẼ LỚP PHỦ XEM TRƯỚC (2D & 3D)
        // =====================================================================

        private void RenderColumnSelectionPreview(List<P2> hits)
        {
            OverlayCanvas.Children.Clear();
            _previewGroup.Children.Clear();

            var ringBrush = new SolidColorBrush(Color.FromRgb(56, 189, 248));
            var fillBrush = new SolidColorBrush(Color.FromArgb(90, 56, 189, 248));
            var dupBrush = new SolidColorBrush(Color.FromArgb(110, 239, 68, 68));
            var ranges = GetTargetStoryRanges();

            foreach (P2 pt in hits)
            {
                bool allOccupied = ranges.Count > 0 && ranges.All(r => _frame.HasOverlappingColumn(pt.X, pt.Y, r.ZBottom, r.ZTop));

                if (!_is3DMode)
                {
                    Point c = ToScreen(pt.X, pt.Y);
                    double wPx = Math.Max(10, _columnWidth * _scale + 4);
                    double dPx = Math.Max(10, _columnDepth * _scale + 4);
                    var r = new Rectangle
                    {
                        Width = wPx,
                        Height = dPx,
                        Fill = allOccupied ? dupBrush : fillBrush,
                        Stroke = allOccupied ? Brushes.OrangeRed : ringBrush,
                        StrokeThickness = 1.5
                    };
                    Canvas.SetLeft(r, c.X - wPx / 2);
                    Canvas.SetTop(r, c.Y - dPx / 2);
                    OverlayCanvas.Children.Add(r);
                }
                else
                {
                    double z = _activeStoryIndex >= 0 && _activeStoryIndex < _frame.StoriesZ.Count - 1
                        ? _frame.StoriesZ[_activeStoryIndex + 1]
                        : _frame.StoriesZ[^1];

                    if (Project3D(new Point3D(pt.X, pt.Y, z), out double sx, out double sy))
                    {
                        var dot = new Ellipse
                        {
                            Width = 10,
                            Height = 10,
                            Fill = allOccupied ? dupBrush : fillBrush,
                            Stroke = allOccupied ? Brushes.OrangeRed : ringBrush,
                            StrokeThickness = 1.5
                        };
                        Canvas.SetLeft(dot, sx - 5);
                        Canvas.SetTop(dot, sy - 5);
                        OverlayCanvas.Children.Add(dot);
                    }

                    foreach (var (z0, z1) in ranges)
                    {
                        if (z1 > z0 + 1e-4 && !_frame.HasOverlappingColumn(pt.X, pt.Y, z0, z1))
                        {
                            MeshGeometry3D mesh = FrameExtruder.CreateColumnMesh(pt.X, pt.Y, z0, z1, _columnWidth, _columnDepth);
                            _previewGroup.Children.Add(new GeometryModel3D(mesh, PreviewMaterial) { BackMaterial = PreviewMaterial });
                        }
                    }
                }
            }
        }

        private void RenderBeamPreview()
        {
            OverlayCanvas.Children.Clear();
            _previewGroup.Children.Clear();

            var snapBrush = new SolidColorBrush(Color.FromRgb(56, 189, 248));
            var startBrush = new SolidColorBrush(Color.FromRgb(251, 146, 60));
            double z = GetWorkElevation();

            if (_beamStart is { } startPt)
                DrawOverlayMarker(startPt.X, startPt.Y, z, startBrush, 12);

            if (_hoverGridPoint is { } hoverPt)
                DrawOverlayMarker(hoverPt.X, hoverPt.Y, z, snapBrush, 10);

            if (_beamStart is { } a && _hoverGridPoint is { } b && (b - a).Length > 1e-4)
            {
                var elevations = GetTargetElevations();
                bool blocked = elevations.Count > 0 && elevations.All(ez => _frame.HasOverlappingBeam(a.X, a.Y, ez, b.X, b.Y, ez));

                if (!_is3DMode)
                {
                    Point p1 = ToScreen(a.X, a.Y);
                    Point p2 = ToScreen(b.X, b.Y);
                    OverlayCanvas.Children.Add(new Line
                    {
                        X1 = p1.X,
                        Y1 = p1.Y,
                        X2 = p2.X,
                        Y2 = p2.Y,
                        Stroke = new SolidColorBrush(blocked ? Color.FromArgb(210, 239, 68, 68) : Color.FromArgb(200, 56, 189, 248)),
                        StrokeThickness = Math.Max(4, _beamWidth * _scale),
                        StrokeDashArray = new DoubleCollection { 4, 2 }
                    });
                }
                else
                {
                    foreach (double beamZ in elevations)
                    {
                        if (_frame.HasOverlappingBeam(a.X, a.Y, beamZ, b.X, b.Y, beamZ)) continue;
                        MeshGeometry3D mesh = FrameExtruder.CreateBeamMesh(
                            new Point3D(a.X, a.Y, beamZ),
                            new Point3D(b.X, b.Y, beamZ),
                            _beamWidth,
                            _beamHeight);
                        _previewGroup.Children.Add(new GeometryModel3D(mesh, PreviewMaterial) { BackMaterial = PreviewMaterial });
                    }
                }
            }
        }

        private void RenderSlabPreview()
        {
            OverlayCanvas.Children.Clear();
            _previewGroup.Children.Clear();

            var snapBrush = new SolidColorBrush(Color.FromRgb(56, 189, 248));
            var firstBrush = new SolidColorBrush(Color.FromRgb(251, 146, 60));
            double z = GetWorkElevation();

            var previewPts = _slabPoints.ToList();
            if (_hoverGridPoint is { } hover && (previewPts.Count == 0 || (previewPts[^1] - hover).Length > 1e-4))
                previewPts.Add(hover);

            // Đa giác xem trước khi >= 3 đỉnh
            if (previewPts.Count >= 3)
            {
                bool valid = true;
                try { Geometry2D.Triangulate(previewPts); }
                catch (InvalidOperationException) { valid = false; }

                if (valid)
                {
                    var elevations = GetTargetElevations();
                    bool blocked = elevations.Count > 0 && elevations.All(ez => _frame.HasOverlappingSlab(previewPts, ez));

                    if (!_is3DMode)
                    {
                        OverlayCanvas.Children.Add(new Polygon
                        {
                            Points = new PointCollection(previewPts.Select(q => ToScreen(q.X, q.Y))),
                            Fill = new SolidColorBrush(blocked ? Color.FromArgb(65, 239, 68, 68) : Color.FromArgb(75, 56, 189, 248)),
                            Stroke = new SolidColorBrush(blocked ? Color.FromRgb(239, 68, 68) : Color.FromRgb(56, 189, 248)),
                            StrokeThickness = 1.5,
                            StrokeDashArray = new DoubleCollection { 4, 2 }
                        });
                    }
                    else
                    {
                        foreach (double slabZ in elevations)
                        {
                            if (_frame.HasOverlappingSlab(previewPts, slabZ)) continue;
                            MeshGeometry3D mesh = FrameExtruder.CreateSlabMesh(previewPts, slabZ, _slabThickness);
                            _previewGroup.Children.Add(new GeometryModel3D(mesh, PreviewMaterial) { BackMaterial = PreviewMaterial });
                        }
                    }
                }
            }
            else if (previewPts.Count == 2 && !_is3DMode)
            {
                Point p1 = ToScreen(previewPts[0].X, previewPts[0].Y);
                Point p2 = ToScreen(previewPts[1].X, previewPts[1].Y);
                OverlayCanvas.Children.Add(new Line
                {
                    X1 = p1.X,
                    Y1 = p1.Y,
                    X2 = p2.X,
                    Y2 = p2.Y,
                    Stroke = new SolidColorBrush(Color.FromRgb(56, 189, 248)),
                    StrokeThickness = 2,
                    StrokeDashArray = new DoubleCollection { 4, 2 }
                });
            }

            // Vẽ các đỉnh đã chọn
            for (int i = 0; i < _slabPoints.Count; i++)
                DrawOverlayMarker(_slabPoints[i].X, _slabPoints[i].Y, z, i == 0 ? firstBrush : snapBrush, i == 0 ? 13 : 9);

            if (_hoverGridPoint is { } hp)
                DrawOverlayMarker(hp.X, hp.Y, z, snapBrush, 10);
        }

        private void DrawOverlayMarker(double x, double y, double z, Brush stroke, double size)
        {
            double sx, sy;
            if (!_is3DMode)
            {
                Point p = ToScreen(x, y);
                sx = p.X;
                sy = p.Y;
            }
            else
            {
                if (!Project3D(new Point3D(x, y, z), out sx, out sy))
                    return;
            }

            var ring = new Ellipse
            {
                Width = size,
                Height = size,
                Stroke = stroke,
                StrokeThickness = 2,
                Fill = new SolidColorBrush(Color.FromArgb(55, 255, 255, 255))
            };
            Canvas.SetLeft(ring, sx - size / 2);
            Canvas.SetTop(ring, sy - size / 2);
            OverlayCanvas.Children.Add(ring);
        }

        // =====================================================================
        // THỰC THI LỆNH VẼ CỘT, DẦM & SÀN (CHỐNG TRÙNG / CHỒNG LẤN)
        // =====================================================================

        private List<(double ZBottom, double ZTop)> GetTargetStoryRanges()
        {
            var ranges = new List<(double, double)>();
            if (_frame.StoriesZ.Count < 2) return ranges;

            if (_activeStoryIndex >= 0 && _activeStoryIndex < _frame.StoriesZ.Count - 1)
            {
                ranges.Add((_frame.StoriesZ[_activeStoryIndex], _frame.StoriesZ[_activeStoryIndex + 1]));
            }
            else
            {
                for (int k = 0; k < _frame.StoriesZ.Count - 1; k++)
                {
                    if (_frame.StoriesZ[k + 1] > _frame.StoriesZ[k] + 1e-4)
                        ranges.Add((_frame.StoriesZ[k], _frame.StoriesZ[k + 1]));
                }
            }

            return ranges;
        }

        private List<double> GetTargetElevations()
        {
            var levels = new List<double>();
            if (_frame.StoriesZ.Count < 2) return levels;

            if (_activeStoryIndex >= 0 && _activeStoryIndex < _frame.StoriesZ.Count - 1)
            {
                levels.Add(_frame.StoriesZ[_activeStoryIndex + 1]);
            }
            else
            {
                for (int k = 1; k < _frame.StoriesZ.Count; k++)
                    levels.Add(_frame.StoriesZ[k]);
            }

            return levels;
        }

        private void CommitColumnsInIntersections(List<P2> intersections)
        {
            var ranges = GetTargetStoryRanges();
            if (ranges.Count == 0)
            {
                StatusMessageChanged?.Invoke("Hãy dựng lưới trục với chiều cao tầng trước khi vẽ cột.");
                return;
            }

            var added = new List<ColumnRecord>();
            int skipped = 0;
            foreach (P2 pt in intersections)
            {
                foreach (var (z0, z1) in ranges)
                {
                    ColumnRecord? col = _frame.CreateColumnRecord(pt.X, pt.Y, z0, z1, _columnWidth, _columnDepth, _columnGrade);
                    if (col != null) added.Add(col);
                    else skipped++;
                }
            }

            if (added.Count == 0)
            {
                StatusMessageChanged?.Invoke(
                    intersections.Count == 0
                        ? "Không có giao điểm trục nào trong vùng quét."
                        : "Không thể vẽ trùng: các giao điểm trong vùng quét đã có cột.");
                return;
            }

            var cmds = added.Select(c => (IUndoCommand)new DelegateCommand(
                execute: () => _frame.Columns.Add(c),
                undo: () => _frame.Columns.Remove(c)));
            _undo.Do(new BatchCommand(cmds));

            RefreshScene();
            NotifySummary();

            string skipNote = skipped > 0 ? $" (bỏ qua {skipped} vị trí đã trùng)" : "";
            StatusMessageChanged?.Invoke($"Đã vẽ {added.Count} cột ({added[0].Width * 1000:0}x{added[0].Depth * 1000:0} mm, {added[0].ConcreteGrade}) [{GetActiveStoryLabel()}]{skipNote}.");
        }

        private void CommitBeam(P2 a, P2 b)
        {
            var elevations = GetTargetElevations();
            if (elevations.Count == 0)
            {
                StatusMessageChanged?.Invoke("Hãy dựng lưới trục với chiều cao tầng trước khi vẽ dầm.");
                return;
            }

            var added = new List<BeamRecord>();
            int skipped = 0;
            foreach (double z in elevations)
            {
                BeamRecord? beam = _frame.CreateBeamRecord(a.X, a.Y, z, b.X, b.Y, z, _beamWidth, _beamHeight, _beamGrade);
                if (beam != null) added.Add(beam);
                else skipped++;
            }

            if (added.Count == 0)
            {
                StatusMessageChanged?.Invoke("Không thể vẽ trùng hoặc chồng lấn lên dầm đã có.");
                return;
            }

            var cmds = added.Select(bm => (IUndoCommand)new DelegateCommand(
                execute: () => _frame.Beams.Add(bm),
                undo: () => _frame.Beams.Remove(bm)));
            _undo.Do(new BatchCommand(cmds));

            RefreshScene();
            NotifySummary();

            string skipNote = skipped > 0 ? $" (bỏ qua {skipped} tầng bị trùng)" : "";
            StatusMessageChanged?.Invoke(
                $"Đã vẽ {added.Count} dầm ({added[0].Width * 1000:0}x{added[0].Height * 1000:0} mm, {added[0].ConcreteGrade}) [{GetActiveStoryLabel()}]{skipNote}.");
        }

        private void CommitSlab()
        {
            if (_slabPoints.Count < 3)
            {
                CancelTransientInteraction();
                UpdateHintText();
                StatusMessageChanged?.Invoke("Sàn cần ít nhất 3 đỉnh giao điểm.");
                return;
            }

            var elevations = GetTargetElevations();
            if (elevations.Count == 0)
            {
                CancelTransientInteraction();
                StatusMessageChanged?.Invoke("Hãy dựng lưới trục với chiều cao tầng trước khi vẽ sàn.");
                return;
            }

            try
            {
                Geometry2D.Triangulate(_slabPoints);
            }
            catch (InvalidOperationException ex)
            {
                CancelTransientInteraction();
                UpdateHintText();
                StatusMessageChanged?.Invoke($"Đa giác sàn không hợp lệ: {ex.Message}");
                return;
            }

            var added = new List<SlabRecord>();
            int skipped = 0;
            foreach (double z in elevations)
            {
                SlabRecord? slab = _frame.CreateSlabRecord(_slabPoints, z, _slabThickness, _slabGrade);
                if (slab != null) added.Add(slab);
                else skipped++;
            }

            CancelTransientInteraction();
            UpdateHintText();

            if (added.Count == 0)
            {
                StatusMessageChanged?.Invoke("Không thể vẽ trùng hoặc chồng lấn lên sàn đã có.");
                return;
            }

            var cmds = added.Select(s => (IUndoCommand)new DelegateCommand(
                execute: () => _frame.Slabs.Add(s),
                undo: () => _frame.Slabs.Remove(s)));
            _undo.Do(new BatchCommand(cmds));

            RefreshScene();
            NotifySummary();

            string skipNote = skipped > 0 ? $" (bỏ qua {skipped} tầng bị trùng)" : "";
            StatusMessageChanged?.Invoke(
                $"Đã vẽ {added.Count} sàn (dày {added[0].Thickness * 1000:0} mm, {added[0].ConcreteGrade}) [{GetActiveStoryLabel()}]{skipNote}.");
        }

        // =====================================================================
        // XỬ LÝ CHUỘT & PHÍM TRÊN VIEWPORT (CẢ 2D & 3D)
        // =====================================================================

        private void ViewportHost_MouseDown(object sender, MouseButtonEventArgs e)
        {
            ViewportHost.Focus();
            Point pos = e.GetPosition(ViewportHost);
            _lastMouse = pos;
            _dragStart = pos;

            // Chuột phải hủy chuỗi dầm/sàn, hoặc dùng để xoay/dời camera
            if (e.ChangedButton == MouseButton.Right)
            {
                if (_toolMode == ViewportToolMode.DrawBeam && _beamStart != null)
                {
                    CancelTransientInteraction();
                    UpdateHintText();
                    StatusMessageChanged?.Invoke(GetToolHint());
                    return;
                }
                if (_toolMode == ViewportToolMode.DrawSlab && _slabPoints.Count > 0)
                {
                    CancelTransientInteraction();
                    UpdateHintText();
                    StatusMessageChanged?.Invoke(GetToolHint());
                    return;
                }

                _isNavigating = true;
                ViewportHost.CaptureMouse();
                return;
            }

            if (e.ChangedButton == MouseButton.Middle)
            {
                _isNavigating = true;
                ViewportHost.CaptureMouse();
                return;
            }

            if (e.ChangedButton != MouseButton.Left) return;

            if (_toolMode == ViewportToolMode.Select)
            {
                if (_isPanMode)
                {
                    _isNavigating = true;
                    ViewportHost.CaptureMouse();
                    return;
                }

                _isBoxSelecting = true;
                ViewportHost.CaptureMouse();
                return;
            }

            if (_lastXs == null || _lastYs == null)
            {
                StatusMessageChanged?.Invoke("Hãy chọn New Model → Vẽ lưới trục trước.");
                return;
            }

            if (_toolMode == ViewportToolMode.DrawColumn)
            {
                _isBoxSelecting = true;
                ViewportHost.CaptureMouse();
                return;
            }

            if (_toolMode == ViewportToolMode.DrawBeam)
            {
                if (e.ClickCount == 2)
                {
                    CancelTransientInteraction();
                    UpdateHintText();
                    StatusMessageChanged?.Invoke(GetToolHint());
                    return;
                }

                if (TrySnapIntersection(pos, out P2 pt))
                {
                    if (_beamStart == null)
                    {
                        _beamStart = pt;
                        _hoverGridPoint = pt;
                        RenderBeamPreview();
                        UpdateHintText();
                        StatusMessageChanged?.Invoke(GetToolHint());
                    }
                    else
                    {
                        if ((pt - _beamStart.Value).Length > 1e-4)
                            CommitBeam(_beamStart.Value, pt);
                        _beamStart = pt;
                        _hoverGridPoint = pt;
                        RenderBeamPreview();
                        UpdateHintText();
                    }
                }
                else
                {
                    StatusMessageChanged?.Invoke("Hãy click gần giao điểm lưới trục để bắt điểm vẽ dầm.");
                }
                return;
            }

            if (_toolMode == ViewportToolMode.DrawSlab)
            {
                if (e.ClickCount == 2)
                {
                    CommitSlab();
                    return;
                }

                if (TrySnapIntersection(pos, out P2 pt))
                {
                    // Click lại vào đỉnh đầu khi đã có >= 3 đỉnh để khép đa giác sàn
                    if (_slabPoints.Count >= 3 && (pt - _slabPoints[0]).Length < 1e-4)
                    {
                        CommitSlab();
                        return;
                    }

                    if (_slabPoints.Count == 0 || (pt - _slabPoints[^1]).Length > 1e-4)
                    {
                        _slabPoints.Add(pt);
                        _hoverGridPoint = pt;
                        RenderSlabPreview();
                        UpdateHintText();
                        StatusMessageChanged?.Invoke(GetToolHint());
                    }
                }
                else
                {
                    StatusMessageChanged?.Invoke("Hãy click gần giao điểm lưới trục để thêm đỉnh sàn.");
                }
            }
        }

        private void ViewportHost_MouseMove(object sender, MouseEventArgs e)
        {
            Point pos = e.GetPosition(ViewportHost);
            double dx = pos.X - _lastMouse.X;
            double dy = pos.Y - _lastMouse.Y;
            _lastMouse = pos;

            if (_isNavigating)
            {
                if (!_is3DMode)
                {
                    _originX += dx;
                    _originY += dy;
                    Redraw2DOnly();
                }
                else if (_camera != null)
                {
                    bool pan = _isPanMode || Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
                    if (pan)
                    {
                        double factor = _distance * 0.0015;
                        Vector3D right = Vector3D.CrossProduct(_camera.LookDirection, _camera.UpDirection);
                        if (right.LengthSquared > 1e-6)
                        {
                            right.Normalize();
                            Vector3D camUp = Vector3D.CrossProduct(right, _camera.LookDirection);
                            camUp.Normalize();
                            _target += -right * dx * factor + camUp * dy * factor;
                            UpdateCamera();
                        }
                    }
                    else
                    {
                        _yawDeg -= dx * 0.45;
                        _pitchDeg = Math.Clamp(_pitchDeg + dy * 0.45, -85, 85);
                        UpdateCamera();
                    }
                }
                return;
            }

            if (_isBoxSelecting && e.LeftButton == MouseButtonState.Pressed)
            {
                if (Math.Abs(pos.X - _dragStart.X) > DragThresholdPx ||
                    Math.Abs(pos.Y - _dragStart.Y) > DragThresholdPx)
                {
                    bool crossing = pos.X < _dragStart.X;
                    SelRect.Visibility = Visibility.Visible;
                    SelRect.Stroke = crossing ? Brushes.LimeGreen : new SolidColorBrush(Color.FromRgb(59, 130, 246));
                    SelRect.StrokeDashArray = crossing ? new DoubleCollection { 4, 3 } : null;
                    SelRect.Fill = new SolidColorBrush(crossing
                        ? Color.FromArgb(45, 34, 197, 94)
                        : Color.FromArgb(45, 59, 130, 246));

                    Canvas.SetLeft(SelRect, Math.Min(pos.X, _dragStart.X));
                    Canvas.SetTop(SelRect, Math.Min(pos.Y, _dragStart.Y));
                    SelRect.Width = Math.Abs(pos.X - _dragStart.X);
                    SelRect.Height = Math.Abs(pos.Y - _dragStart.Y);

                    if (_toolMode == ViewportToolMode.DrawColumn)
                    {
                        var hits = FindIntersectionsInRect(_dragStart, pos, crossing);
                        RenderColumnSelectionPreview(hits);
                    }
                }
                return;
            }

            if (_toolMode == ViewportToolMode.DrawBeam)
            {
                _hoverGridPoint = TrySnapIntersection(pos, out P2 pt) ? pt : null;
                RenderBeamPreview();
            }
            else if (_toolMode == ViewportToolMode.DrawSlab)
            {
                _hoverGridPoint = TrySnapIntersection(pos, out P2 pt) ? pt : null;
                RenderSlabPreview();
            }
        }

        private void ViewportHost_MouseUp(object sender, MouseButtonEventArgs e)
        {
            Point pos = e.GetPosition(ViewportHost);

            if (_isBoxSelecting && e.ChangedButton == MouseButton.Left)
            {
                _isBoxSelecting = false;
                ViewportHost.ReleaseMouseCapture();

                bool dragged = SelRect.Visibility == Visibility.Visible;
                SelRect.Visibility = Visibility.Collapsed;
                OverlayCanvas.Children.Clear();
                _previewGroup.Children.Clear();

                if (_toolMode == ViewportToolMode.DrawColumn)
                {
                    if (dragged)
                    {
                        bool crossing = pos.X < _dragStart.X;
                        var hits = FindIntersectionsInRect(_dragStart, pos, crossing);
                        CommitColumnsInIntersections(hits);
                    }
                    else
                    {
                        StatusMessageChanged?.Invoke("Hãy giữ và kéo chuột quét vùng chọn qua các giao điểm để vẽ cột.");
                    }
                }
                else if (_toolMode == ViewportToolMode.Select)
                {
                    bool ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
                    if (!ctrl) _selected.Clear();

                    if (dragged)
                    {
                        bool crossing = pos.X < _dragStart.X;
                        foreach (IStructuralElement el in SelectElementsInBox(_dragStart, pos, crossing))
                            _selected.Add(el);
                    }
                    else
                    {
                        IStructuralElement? hit = PickElementAt(pos);
                        if (hit != null)
                        {
                            if (ctrl && _selected.Contains(hit))
                                _selected.Remove(hit);
                            else
                                _selected.Add(hit);
                        }
                    }

                    RefreshScene();
                    NotifySelection();
                    StatusMessageChanged?.Invoke(
                        _selected.Count == 0
                            ? "Không chọn cấu kiện nào."
                            : $"Đang chọn {_selected.Count} cấu kiện (Del để xóa, sửa tiết diện ở Properties).");
                }
                return;
            }

            if (_isNavigating)
            {
                _isNavigating = false;
                ViewportHost.ReleaseMouseCapture();
            }
        }

        private void ViewportHost_MouseWheel(object sender, MouseWheelEventArgs e)
        {
            Point anchor = e.GetPosition(ViewportHost);
            if (_is3DMode)
            {
                Zoom3D(e.Delta > 0 ? 0.85 : 1.15, anchor);
            }
            else if (_lastXs != null && _lastYs != null)
            {
                ZoomAt2D(e.Delta > 0 ? 1.15 : 0.85, anchor);
            }
        }

        private void ViewportHost_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                if (_beamStart != null || _slabPoints.Count > 0)
                {
                    CancelTransientInteraction();
                    UpdateHintText();
                    StatusMessageChanged?.Invoke(GetToolHint());
                }
                else if (_toolMode != ViewportToolMode.Select)
                {
                    SetToolMode(ViewportToolMode.Select);
                }
                else if (_selected.Count > 0)
                {
                    ClearSelection();
                    StatusMessageChanged?.Invoke("Đã bỏ chọn.");
                }
                e.Handled = true;
            }
            else if (e.Key == Key.Enter)
            {
                if (_toolMode == ViewportToolMode.DrawSlab && _slabPoints.Count > 0)
                {
                    CommitSlab();
                    e.Handled = true;
                }
                else if (_toolMode == ViewportToolMode.DrawBeam && _beamStart != null)
                {
                    CancelTransientInteraction();
                    UpdateHintText();
                    StatusMessageChanged?.Invoke(GetToolHint());
                    e.Handled = true;
                }
            }
            else if (e.Key == Key.Delete && _selected.Count > 0)
            {
                DeleteSelected();
                e.Handled = true;
            }
            else if (_isElevationView && (e.Key == Key.PageUp || e.Key == Key.PageDown))
            {
                int next = CmbElevationPlane.SelectedIndex + (e.Key == Key.PageDown ? 1 : -1);
                if (next >= 0 && next < CmbElevationPlane.Items.Count)
                    CmbElevationPlane.SelectedIndex = next;
                e.Handled = true;
            }
        }

        // =====================================================================
        // HỖ TRỢ ĐỌC DỮ LIỆU
        // =====================================================================

        private static readonly char[] SpacingDelimiters = { ';', ' ', '\t', '\n', '\r' };

        private static bool TryParseSpans(string? text, out double[] spans, double unitScale = 1.0)
        {
            spans = Array.Empty<double>();
            if (string.IsNullOrWhiteSpace(text)) return false;

            string[] tokens = text.Split(SpacingDelimiters, StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length == 0) return false;

            var values = new List<double>(tokens.Length);
            foreach (string raw in tokens)
            {
                // Tách theo dấu phẩy CHỈ khi không phải dạng số thập phân (vd: "6, 4.5" vs "3,6")
                foreach (string item in SplitCommaOutsideDecimals(raw))
                {
                    string t = item.Trim().ToLowerInvariant().Replace('*', 'x');
                    if (string.IsNullOrEmpty(t)) continue;

                    int count = 1;
                    int ix = t.IndexOf('x');
                    if (ix >= 0)
                    {
                        if (ix == 0 || ix == t.Length - 1) return false;
                        if (!int.TryParse(t[..ix], NumberStyles.Integer, CultureInfo.InvariantCulture, out count) || count < 1)
                            return false;
                        t = t[(ix + 1)..];
                    }

                    t = t.Replace(',', '.');
                    if (!double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) || v <= 0)
                        return false;

                    double scaled = v * unitScale;
                    for (int k = 0; k < count; k++)
                        values.Add(scaled);
                }
            }

            spans = values.ToArray();
            return spans.Length > 0;
        }

        private static IEnumerable<string> SplitCommaOutsideDecimals(string token)
        {
            int start = 0;
            for (int i = 0; i < token.Length; i++)
            {
                if (token[i] != ',') continue;

                bool prevIsDigit = i > 0 && char.IsDigit(token[i - 1]);
                bool nextIsDigit = i + 1 < token.Length && char.IsDigit(token[i + 1]);

                // Nếu nằm giữa 2 chữ số (vd: 3,6 hoặc 5x3,6) -> coi là dấu thập phân
                if (prevIsDigit && nextIsDigit)
                    continue;

                yield return token[start..i];
                start = i + 1;
            }

            if (start < token.Length)
                yield return token[start..];
        }

        private static double[] Accumulate(double[] spans)
        {
            var coords = new double[spans.Length + 1];
            for (int i = 0; i < spans.Length; i++)
                coords[i + 1] = coords[i] + spans[i];
            return coords;
        }

        private static string ToMillimetre(double metres)
            => Math.Round(metres * 1000).ToString(CultureInfo.InvariantCulture);
    }
}
