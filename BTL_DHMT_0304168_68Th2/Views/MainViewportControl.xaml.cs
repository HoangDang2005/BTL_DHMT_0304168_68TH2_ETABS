using System;
using System.Globalization;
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
        private const double ColumnSize = 0.4;    // kích thước tiết diện cột (m)
        private const double DimOffset = 1.2;

        private double[]? _lastXs;
        private double[]? _lastYs;
        private double[]? _lastZs;

        // =====================================================================
        // MÔ HÌNH KHUNG & CÁC LỚP HIỂN THỊ 3D (Z-UP GIỐNG BÀI MẪU)
        // =====================================================================
        private readonly GridFrameModel _frame = new();
        private readonly Model3DGroup _lightsGroup = new();
        private readonly Model3DGroup _gridGroup = new();
        private readonly Model3DGroup _columnsGroup = new();
        private bool _sceneInitialized;

        private PerspectiveCamera? _camera;
        private Point3D _target = new Point3D(0, 0, 0);
        private double _yawDeg = -35;   // góc xoay quanh trục Z (độ)
        private double _pitchDeg = 25;  // góc ngẩng/cúi từ mặt phẳng XY (độ)
        private double _distance = 35;  // khoảng cách từ camera tới _target
        private Point _lastMouse;
        private bool _isDragging;
        private bool _isPanMode;
        private bool _is3DMode;

        public MainViewportControl()
        {
            InitializeComponent();
        }

        public void SetViewMode(bool is3D)
        {
            _is3DMode = is3D;
            GridCanvas.Visibility = is3D ? Visibility.Collapsed : Visibility.Visible;
            Viewport3D.Visibility = is3D ? Visibility.Visible : Visibility.Collapsed;

            if (!is3D && _lastXs != null && _lastYs != null)
                Redraw();
        }

        public void SetPanMode(bool isPan) => _isPanMode = isPan;

        public void Zoom(bool zoomIn)
        {
            if (_is3DMode)
            {
                Zoom3D(zoomIn ? 0.85 : 1.15);
                return;
            }

            if (_lastXs == null || _lastYs == null) return;
            double factor = zoomIn ? 1.15 : 0.85;
            _scale = Math.Clamp(_scale * factor, 8, 200);
            Redraw2DOnly();
        }

        private void Zoom3D(double factor)
        {
            _distance = Math.Clamp(_distance * factor, 4.0, 250.0);
            UpdateCamera();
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
            _camera.UpDirection = new Vector3D(0, 0, 1); // Z-up
        }

        // =====================================================================
        // LƯỚI TRỤC 2D (MẶT PHẲNG XY)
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

            SetViewMode(false);
            Redraw();
            statusMessage = $"2D: {_lastXs.Length} trục X, {_lastYs.Length} trục Y (1 m = {_scale:F1} px)";
            return true;
        }

        private void GridCanvas_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (!_is3DMode && _lastXs != null && _lastYs != null)
                Redraw();
        }

        private void Redraw()
        {
            if (_lastXs == null || _lastYs == null) return;
            if (GridCanvas.ActualWidth < 2 * PaddingPx + 50 || GridCanvas.ActualHeight < 2 * PaddingPx + 50)
                return;

            FitToCanvas(_lastXs[^1], _lastYs[^1]);
            Redraw2DOnly();
        }

        private void Redraw2DOnly()
        {
            if (_lastXs == null || _lastYs == null) return;

            GridCanvas.Children.Clear();
            DrawAxes(_lastXs, _lastYs);
            DrawColumns(_lastXs, _lastYs);
            DrawDimensions(_lastXs, _lastYs);
        }

        private Point ToScreen(double x, double y)
            => new Point(_originX + x * _scale, _originY - y * _scale);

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

        private void DrawColumns(double[] xs, double[] ys)
        {
            double sizePx = ColumnSize * _scale;
            foreach (double x in xs)
            {
                foreach (double y in ys)
                {
                    Point c = ToScreen(x, y);
                    var col = new Rectangle
                    {
                        Width = sizePx,
                        Height = sizePx,
                        Fill = Brushes.DimGray,
                        Stroke = Brushes.LightGray,
                        StrokeThickness = 1
                    };
                    Canvas.SetLeft(col, c.X - sizePx / 2);
                    Canvas.SetTop(col, c.Y - sizePx / 2);
                    GridCanvas.Children.Add(col);
                }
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
            var line = new Line
            {
                X1 = a.X,
                Y1 = a.Y,
                X2 = b.X,
                Y2 = b.Y,
                Stroke = brush,
                StrokeThickness = thickness
            };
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
        // LƯỚI TRỤC & CỘT 3D — HỆ QUY CHIẾU (x, y, z) Z-UP
        // =====================================================================

        private void EnsureScene3D()
        {
            if (_sceneInitialized) return;

            _lightsGroup.Children.Add(new AmbientLight(Color.FromRgb(85, 85, 85)));
            _lightsGroup.Children.Add(new DirectionalLight(Color.FromRgb(215, 215, 215), new Vector3D(-0.6, -0.8, -1.0)));
            _lightsGroup.Children.Add(new DirectionalLight(Color.FromRgb(95, 95, 95), new Vector3D(0.9, 0.5, 0.6)));

            var root = new Model3DGroup();
            root.Children.Add(_lightsGroup);
            root.Children.Add(_gridGroup);
            root.Children.Add(_columnsGroup);

            Viewport3D.Children.Clear();
            Viewport3D.Children.Add(new ModelVisual3D { Content = root });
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
            _frame.BuildColumnsFromGrid(ColumnSize);

            EnsureScene3D();
            RebuildGrid3D();
            RebuildColumns3D();

            var (minX, maxX, minY, maxY, minZ, maxZ) = _frame.Bounds();
            _target = new Point3D((minX + maxX) / 2.0, (minY + maxY) / 2.0, (minZ + maxZ) / 2.0);
            double spanMax = Math.Max(maxX - minX, Math.Max(maxY - minY, maxZ - minZ));
            _distance = spanMax * 2.0 + 8.0;
            _yawDeg = -35;
            _pitchDeg = 25;

            _camera = new PerspectiveCamera
            {
                FieldOfView = 55,
                NearPlaneDistance = 0.05,
                FarPlaneDistance = Math.Max(1000, _distance * 20)
            };
            UpdateCamera();
            Viewport3D.Camera = _camera;

            statusMessage = $"3D: {_frame.Columns.Count} cột, {_lastZs.Length - 1} tầng (đã dựng sẵn)";
            return true;
        }

        private void RebuildGrid3D()
        {
            _gridGroup.Children.Clear();
            if (_lastXs == null || _lastYs == null || _lastZs == null) return;

            var matX = new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(239, 68, 68)));   // X: đỏ
            var matY = new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(34, 197, 94)));   // Y: xanh lá
            var matZ = new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(148, 163, 184))); // Z: xám nhạt

            const double r = 0.03;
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

        private void RebuildColumns3D()
        {
            _columnsGroup.Children.Clear();
            var colMat = new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(120, 144, 156)));

            foreach (ColumnRecord col in _frame.Columns)
            {
                _columnsGroup.Children.Add(
                    CreateBox3D(col.X, col.Y, col.ZBottom, col.ZTop, col.Size, col.Size, colMat));
            }
        }

        private static GeometryModel3D CreateBox3D(
            double x, double y, double zBottom, double zTop,
            double sizeX, double sizeY, Material mat)
        {
            double hx = sizeX / 2.0;
            double hy = sizeY / 2.0;

            Point3D[] p =
            {
                new(x - hx, y - hy, zBottom), new(x + hx, y - hy, zBottom),
                new(x + hx, y + hy, zBottom), new(x - hx, y + hy, zBottom),
                new(x - hx, y - hy, zTop),    new(x + hx, y - hy, zTop),
                new(x + hx, y + hy, zTop),    new(x - hx, y + hy, zTop)
            };

            int[] tri =
            {
                0, 1, 2, 0, 2, 3,
                4, 6, 5, 4, 7, 6,
                0, 4, 5, 0, 5, 1,
                1, 5, 6, 1, 6, 2,
                2, 6, 7, 2, 7, 3,
                3, 7, 4, 3, 4, 0
            };

            var mesh = new MeshGeometry3D
            {
                Positions = new Point3DCollection(p),
                TriangleIndices = new Int32Collection(tri)
            };

            return new GeometryModel3D(mesh, mat) { BackMaterial = mat };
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
        // CHUỘT 3D (XOAY QUANH Z-UP, PAN, ZOOM)
        // =====================================================================

        private void Viewport3D_MouseDown(object sender, MouseButtonEventArgs e)
        {
            _isDragging = true;
            _lastMouse = e.GetPosition(Viewport3D);
            Viewport3D.CaptureMouse();
        }

        private void Viewport3D_MouseMove(object sender, MouseEventArgs e)
        {
            if (!_isDragging || _camera == null) return;

            Point pos = e.GetPosition(Viewport3D);
            double dx = pos.X - _lastMouse.X;
            double dy = pos.Y - _lastMouse.Y;
            _lastMouse = pos;

            if (_isPanMode || e.MiddleButton == MouseButtonState.Pressed)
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
            else if (e.LeftButton == MouseButtonState.Pressed)
            {
                _yawDeg -= dx * 0.45;
                _pitchDeg = Math.Clamp(_pitchDeg + dy * 0.45, -85, 85);
                UpdateCamera();
            }
        }

        private void Viewport3D_MouseUp(object sender, MouseButtonEventArgs e)
        {
            _isDragging = false;
            Viewport3D.ReleaseMouseCapture();
        }

        private void Viewport3D_MouseWheel(object sender, MouseWheelEventArgs e)
            => Zoom3D(e.Delta > 0 ? 0.85 : 1.15);

        private static bool TryParseSpans(string text, out double[] spans)
        {
            spans = Array.Empty<double>();
            string[] parts = text.Split(new[] { ' ', ';', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) return false;

            var values = new double[parts.Length];
            for (int i = 0; i < parts.Length; i++)
            {
                string s = parts[i].Replace(',', '.');
                if (!double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out values[i]) || values[i] <= 0)
                    return false;
            }
            spans = values;
            return true;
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