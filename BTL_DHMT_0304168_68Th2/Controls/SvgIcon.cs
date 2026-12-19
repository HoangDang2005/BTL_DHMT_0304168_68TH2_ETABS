using System;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Xml.Linq;

namespace BTL_DHMT_0304168_68Th2.Controls
{
    /// <summary>
    /// Renders an embedded SVG resource as crisp WPF vector geometry while adapting
    /// Figma monochrome strokes/fills to the control's Foreground brush.
    /// </summary>
    public class SvgIcon : FrameworkElement
    {
        public static readonly DependencyProperty SourceProperty =
            DependencyProperty.Register(
                nameof(Source),
                typeof(string),
                typeof(SvgIcon),
                new FrameworkPropertyMetadata(
                    null,
                    FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender,
                    OnVisualPropertyChanged));

        public static readonly DependencyProperty ForegroundProperty =
            Control.ForegroundProperty.AddOwner(
                typeof(SvgIcon),
                new FrameworkPropertyMetadata(
                    Brushes.LightSlateGray,
                    FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender,
                    OnVisualPropertyChanged));

        private DrawingGroup? _drawing;
        private double _svgMinX;
        private double _svgMinY;
        private double _svgWidth = 24;
        private double _svgHeight = 24;

        public string? Source
        {
            get => (string?)GetValue(SourceProperty);
            set => SetValue(SourceProperty, value);
        }

        public Brush Foreground
        {
            get => (Brush)GetValue(ForegroundProperty);
            set => SetValue(ForegroundProperty, value);
        }

        private static void OnVisualPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is SvgIcon icon)
            {
                icon.RebuildDrawing();
            }
        }

        private void RebuildDrawing()
        {
            _drawing = null;
            if (string.IsNullOrWhiteSpace(Source))
            {
                return;
            }

            try
            {
                string relativePath = Source.TrimStart('/').Replace('\\', '/');
                Uri uri = new($"pack://application:,,,/{relativePath}", UriKind.Absolute);
                var streamInfo = Application.GetResourceStream(uri);
                if (streamInfo == null)
                {
                    return;
                }

                using Stream stream = streamInfo.Stream;
                XDocument doc = XDocument.Load(stream);
                XElement? root = doc.Root;
                if (root == null)
                {
                    return;
                }

                ParseDimensions(root);

                DrawingGroup group = new();
                Brush activeBrush = Foreground ?? Brushes.LightSlateGray;
                ParseChildren(root, group, activeBrush);
                group.Freeze();
                _drawing = group;
            }
            catch
            {
                _drawing = null;
            }
        }

        private void ParseDimensions(XElement root)
        {
            _svgMinX = 0;
            _svgMinY = 0;
            double width = ParseDouble(root.Attribute("width")?.Value, 24);
            double height = ParseDouble(root.Attribute("height")?.Value, 24);

            string? viewBox = root.Attribute("viewBox")?.Value;
            if (!string.IsNullOrWhiteSpace(viewBox))
            {
                string[] parts = viewBox.Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length == 4)
                {
                    _svgMinX = ParseDouble(parts[0], 0);
                    _svgMinY = ParseDouble(parts[1], 0);
                    double vbW = ParseDouble(parts[2], width);
                    double vbH = ParseDouble(parts[3], height);
                    if (vbW > 0 && vbH > 0)
                    {
                        width = vbW;
                        height = vbH;
                    }
                }
            }

            _svgWidth = Math.Max(1, width);
            _svgHeight = Math.Max(1, height);
        }

        private static void ParseChildren(XElement parent, DrawingGroup target, Brush activeBrush)
        {
            foreach (XElement child in parent.Elements())
            {
                string name = child.Name.LocalName;
                if (name == "g")
                {
                    DrawingGroup subGroup = new();
                    ParseChildren(child, subGroup, activeBrush);
                    target.Children.Add(subGroup);
                }
                else if (name == "path")
                {
                    string? data = child.Attribute("d")?.Value;
                    if (string.IsNullOrWhiteSpace(data))
                    {
                        continue;
                    }

                    Geometry geometry = Geometry.Parse(data);
                    string? fillRule = child.Attribute("fill-rule")?.Value ?? child.Attribute("clip-rule")?.Value;
                    if (string.Equals(fillRule, "evenodd", StringComparison.OrdinalIgnoreCase) &&
                        geometry is StreamGeometry sg)
                    {
                        PathGeometry pg = PathGeometry.CreateFromGeometry(sg);
                        pg.FillRule = FillRule.EvenOdd;
                        geometry = pg;
                    }
                    else if (geometry is StreamGeometry)
                    {
                        PathGeometry pg = PathGeometry.CreateFromGeometry(geometry);
                        pg.FillRule = FillRule.Nonzero;
                        geometry = pg;
                    }

                    string? fillAttr = child.Attribute("fill")?.Value;
                    Brush? fillBrush = ResolveBrush(fillAttr, activeBrush);

                    string? strokeAttr = child.Attribute("stroke")?.Value;
                    Pen? pen = null;
                    Brush? strokeBrush = ResolveBrush(strokeAttr, activeBrush);
                    if (strokeBrush != null)
                    {
                        double strokeWidth = ParseDouble(child.Attribute("stroke-width")?.Value, 1.0);
                        pen = new Pen(strokeBrush, strokeWidth)
                        {
                            StartLineCap = ParseLineCap(child.Attribute("stroke-linecap")?.Value),
                            EndLineCap = ParseLineCap(child.Attribute("stroke-linecap")?.Value),
                            LineJoin = ParseLineJoin(child.Attribute("stroke-linejoin")?.Value)
                        };
                    }

                    if (fillBrush != null || pen != null)
                    {
                        target.Children.Add(new GeometryDrawing(fillBrush, pen, geometry));
                    }
                }
            }
        }

        private static Brush? ResolveBrush(string? colorValue, Brush activeBrush)
        {
            if (string.IsNullOrWhiteSpace(colorValue) ||
                string.Equals(colorValue, "none", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            if (string.Equals(colorValue, "#94A3B8", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(colorValue, "#F8FAFC", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(colorValue, "currentColor", StringComparison.OrdinalIgnoreCase))
            {
                return activeBrush;
            }

            try
            {
                if (ColorConverter.ConvertFromString(colorValue) is Color parsed)
                {
                    return new SolidColorBrush(parsed);
                }
            }
            catch
            {
                // Ignore invalid color string
            }

            return activeBrush;
        }

        private static PenLineCap ParseLineCap(string? value) => value?.ToLowerInvariant() switch
        {
            "round" => PenLineCap.Round,
            "square" => PenLineCap.Square,
            _ => PenLineCap.Flat
        };

        private static PenLineJoin ParseLineJoin(string? value) => value?.ToLowerInvariant() switch
        {
            "round" => PenLineJoin.Round,
            "bevel" => PenLineJoin.Bevel,
            _ => PenLineJoin.Miter
        };

        private static double ParseDouble(string? raw, double fallback)
        {
            if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double result))
            {
                return result;
            }
            return fallback;
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            if (_drawing == null && !string.IsNullOrWhiteSpace(Source))
            {
                RebuildDrawing();
            }

            double desiredW = double.IsNaN(Width) ? _svgWidth : Width;
            double desiredH = double.IsNaN(Height) ? _svgHeight : Height;
            return new Size(
                Math.Min(desiredW, availableSize.Width),
                Math.Min(desiredH, availableSize.Height));
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            if (_drawing == null)
            {
                RebuildDrawing();
            }

            if (_drawing == null)
            {
                return;
            }

            double scale = Math.Min(RenderSize.Width / _svgWidth, RenderSize.Height / _svgHeight);
            if (scale <= 0 || double.IsNaN(scale) || double.IsInfinity(scale))
            {
                return;
            }

            double offsetX = (RenderSize.Width - (_svgWidth * scale)) / 2.0;
            double offsetY = (RenderSize.Height - (_svgHeight * scale)) / 2.0;

            drawingContext.PushTransform(new TranslateTransform(offsetX, offsetY));
            drawingContext.PushTransform(new ScaleTransform(scale, scale));
            if (_svgMinX != 0 || _svgMinY != 0)
            {
                drawingContext.PushTransform(new TranslateTransform(-_svgMinX, -_svgMinY));
            }
            drawingContext.DrawDrawing(_drawing);
            if (_svgMinX != 0 || _svgMinY != 0)
            {
                drawingContext.Pop();
            }
            drawingContext.Pop();
            drawingContext.Pop();
        }
    }
}
