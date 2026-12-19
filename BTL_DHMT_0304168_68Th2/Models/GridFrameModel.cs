using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace BTL_DHMT_0304168_68Th2.Models
{
    public enum ViewportToolMode
    {
        Select,
        DrawColumn,
        DrawBeam,
        DrawSlab
    }

    public readonly record struct P2(double X, double Y)
    {
        public static P2 operator -(P2 a, P2 b) => new(a.X - b.X, a.Y - b.Y);
        public static P2 operator +(P2 a, P2 b) => new(a.X + b.X, a.Y + b.Y);
        public static double Cross(P2 a, P2 b) => a.X * b.Y - a.Y * b.X;
        public static double Dot(P2 a, P2 b) => a.X * b.X + a.Y * b.Y;
        public double Length => Math.Sqrt(X * X + Y * Y);
    }

    /// <summary>Danh sách mác (cấp độ bền) bê tông dùng cho cột, dầm, sàn.</summary>
    public static class ConcreteGrades
    {
        public const string Default = "B25";

        public static readonly IReadOnlyList<string> All = new[]
        {
            "B15", "B20", "B22.5", "B25", "B30", "B35", "B40", "B45", "B50"
        };
    }

    public interface IStructuralElement
    {
        Guid Id { get; }
        string Name { get; set; }
        string TypeName { get; }
        string ConcreteGrade { get; set; }
    }

    public sealed class ColumnRecord : IStructuralElement
    {
        public Guid Id { get; } = Guid.NewGuid();
        public string Name { get; set; }
        public string TypeName => "Cột";
        public double X { get; set; }
        public double Y { get; set; }
        public double ZBottom { get; set; }
        public double ZTop { get; set; }
        public double Width { get; set; }
        public double Depth { get; set; }
        public string ConcreteGrade { get; set; }

        public ColumnRecord(string name, double x, double y, double zBottom, double zTop, double width, double depth, string concreteGrade = ConcreteGrades.Default)
        {
            ConcreteGrade = concreteGrade;
            Name = name;
            X = x;
            Y = y;
            ZBottom = zBottom;
            ZTop = zTop;
            Width = width;
            Depth = depth;
        }
    }

    public sealed class BeamRecord : IStructuralElement
    {
        public Guid Id { get; } = Guid.NewGuid();
        public string Name { get; set; }
        public string TypeName => "Dầm";
        public double X1 { get; set; }
        public double Y1 { get; set; }
        public double Z1 { get; set; }
        public double X2 { get; set; }
        public double Y2 { get; set; }
        public double Z2 { get; set; }
        public double Width { get; set; }
        public double Height { get; set; }
        public string ConcreteGrade { get; set; }

        public BeamRecord(string name, double x1, double y1, double z1, double x2, double y2, double z2, double width, double height, string concreteGrade = ConcreteGrades.Default)
        {
            ConcreteGrade = concreteGrade;
            Name = name;
            X1 = x1;
            Y1 = y1;
            Z1 = z1;
            X2 = x2;
            Y2 = y2;
            Z2 = z2;
            Width = width;
            Height = height;
        }
    }

    public sealed class SlabRecord : IStructuralElement
    {
        public Guid Id { get; } = Guid.NewGuid();
        public string Name { get; set; }
        public string TypeName => "Sàn";
        public List<P2> Boundary { get; }
        public double Elevation { get; set; }
        public double Thickness { get; set; }
        public string ConcreteGrade { get; set; }

        public double Area => Math.Abs(Geometry2D.SignedArea(Boundary));

        public SlabRecord(string name, IEnumerable<P2> boundary, double elevation, double thickness, string concreteGrade = ConcreteGrades.Default)
        {
            ConcreteGrade = concreteGrade;
            Name = name;
            Boundary = boundary.ToList();
            Elevation = elevation;
            Thickness = thickness;
        }
    }

    /// <summary>Tùy chọn tầng làm việc (-1 = tất cả các tầng).</summary>
    public sealed record StoryOption(int Index, string Label, double ZBottom, double ZTop)
    {
        public bool IsAllStories => Index < 0;
        public override string ToString() => Label;
    }

    public interface IUndoCommand
    {
        void Execute();
        void Undo();
    }

    public sealed class BatchCommand : IUndoCommand
    {
        private readonly List<IUndoCommand> _commands;

        public BatchCommand(IEnumerable<IUndoCommand> commands)
        {
            _commands = commands.ToList();
        }

        public int Count => _commands.Count;

        public void Execute()
        {
            foreach (IUndoCommand cmd in _commands)
                cmd.Execute();
        }

        public void Undo()
        {
            for (int i = _commands.Count - 1; i >= 0; i--)
                _commands[i].Undo();
        }
    }

    public sealed class DelegateCommand : IUndoCommand
    {
        private readonly Action _execute;
        private readonly Action _undo;

        public DelegateCommand(Action execute, Action undo)
        {
            _execute = execute;
            _undo = undo;
        }

        public void Execute() => _execute();
        public void Undo() => _undo();
    }

    /// <summary>Ngăn xếp Undo/Redo tham khảo từ MiniProject3D.Core.</summary>
    public sealed class UndoStack
    {
        private readonly Stack<IUndoCommand> _undo = new();
        private readonly Stack<IUndoCommand> _redo = new();

        public bool CanUndo => _undo.Count > 0;
        public bool CanRedo => _redo.Count > 0;

        public void Do(IUndoCommand command)
        {
            command.Execute();
            _undo.Push(command);
            _redo.Clear();
        }

        public bool Undo()
        {
            if (_undo.Count == 0) return false;
            IUndoCommand cmd = _undo.Pop();
            cmd.Undo();
            _redo.Push(cmd);
            return true;
        }

        public bool Redo()
        {
            if (_redo.Count == 0) return false;
            IUndoCommand cmd = _redo.Pop();
            cmd.Execute();
            _undo.Push(cmd);
            return true;
        }

        public void Clear()
        {
            _undo.Clear();
            _redo.Clear();
        }
    }

    /// <summary>
    /// Hình học 2D & thuật toán cắt tai (ear clipping), kiểm tra trùng/chồng lấn,
    /// tham khảo EarClipper.cs trong MiniProject3D.Core (Buoi12_14_MiniProject3D).
    /// </summary>
    public static class Geometry2D
    {
        public static double SignedArea(IReadOnlyList<P2> p)
        {
            double s = 0;
            for (int i = 0; i < p.Count; i++)
                s += P2.Cross(p[i], p[(i + 1) % p.Count]);
            return s / 2.0;
        }

        public static List<(int A, int B, int C)> Triangulate(IReadOnlyList<P2> poly)
        {
            if (poly.Count < 3)
                throw new ArgumentException("Đa giác phải có ít nhất 3 đỉnh.");

            var idx = Enumerable.Range(0, poly.Count).ToList();
            if (SignedArea(poly) < 0)
                idx.Reverse();

            var tris = new List<(int, int, int)>();
            int guard = 0;

            while (idx.Count > 3)
            {
                bool cut = false;
                for (int j = 1; j <= idx.Count; j++)
                {
                    int k = j % idx.Count;
                    int i0 = idx[(k + idx.Count - 1) % idx.Count];
                    int i1 = idx[k];
                    int i2 = idx[(k + 1) % idx.Count];
                    if (P2.Cross(poly[i1] - poly[i0], poly[i2] - poly[i1]) <= 1e-12) continue;
                    if (idx.Any(m => m != i0 && m != i1 && m != i2 && InsideTri(poly[m], poly[i0], poly[i1], poly[i2]))) continue;
                    tris.Add((i0, i1, i2));
                    idx.RemoveAt(k);
                    cut = true;
                    break;
                }

                if (!cut)
                {
                    int k = Enumerable.Range(0, idx.Count).FirstOrDefault(q =>
                        Math.Abs(P2.Cross(
                            poly[idx[q]] - poly[idx[(q + idx.Count - 1) % idx.Count]],
                            poly[idx[(q + 1) % idx.Count]] - poly[idx[q]])) <= 1e-12, -1);
                    if (k < 0 || ++guard > 10000)
                        throw new InvalidOperationException("Đa giác tự cắt hoặc suy biến.");
                    idx.RemoveAt(k);
                }
            }

            if (idx.Count == 3 && Math.Abs(P2.Cross(poly[idx[1]] - poly[idx[0]], poly[idx[2]] - poly[idx[1]])) > 1e-12)
                tris.Add((idx[0], idx[1], idx[2]));

            if (tris.Count == 0)
                throw new InvalidOperationException("Đa giác suy biến (diện tích bằng 0).");

            return tris;
        }

        private static bool InsideTri(P2 q, P2 a, P2 b, P2 c)
            => P2.Cross(b - a, q - a) >= -1e-12 &&
               P2.Cross(c - b, q - b) >= -1e-12 &&
               P2.Cross(a - c, q - c) >= -1e-12;

        public static double DistancePointToSegment(P2 p, P2 a, P2 b)
        {
            P2 ab = b - a;
            double lenSq = P2.Dot(ab, ab);
            if (lenSq < 1e-12) return (p - a).Length;
            double t = Math.Clamp(P2.Dot(p - a, ab) / lenSq, 0.0, 1.0);
            P2 proj = new(a.X + t * ab.X, a.Y + t * ab.Y);
            return (p - proj).Length;
        }

        public static bool PointOnSegment(P2 p, P2 a, P2 b, double eps = 1e-4)
            => DistancePointToSegment(p, a, b) <= eps;

        public static bool PointInPolygon(P2 p, IReadOnlyList<P2> poly)
        {
            bool inside = false;
            int n = poly.Count;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                P2 a = poly[i];
                P2 b = poly[j];
                bool intersect = ((a.Y > p.Y) != (b.Y > p.Y)) &&
                                 (p.X < (b.X - a.X) * (p.Y - a.Y) / (b.Y - a.Y) + a.X);
                if (intersect) inside = !inside;
            }
            return inside;
        }

        public static bool StrictlyInsidePolygon(P2 p, IReadOnlyList<P2> poly, double eps = 1e-4)
        {
            for (int i = 0; i < poly.Count; i++)
            {
                if (PointOnSegment(p, poly[i], poly[(i + 1) % poly.Count], eps))
                    return false;
            }
            return PointInPolygon(p, poly);
        }

        /// <summary>Kiểm tra hai đoạn thẳng có cùng phương và chồng lấn một đoạn dương (&gt; eps) hay không.</summary>
        public static bool SegmentsOverlapCollinear(P2 a1, P2 a2, P2 b1, P2 b2, double eps = 1e-3)
        {
            P2 da = a2 - a1;
            double lenA = da.Length;
            P2 db = b2 - b1;
            double lenB = db.Length;
            if (lenA < eps || lenB < eps) return false;

            // Cùng phương?
            double crossDir = Math.Abs(P2.Cross(da, db)) / (lenA * lenB);
            if (crossDir > 1e-3) return false;

            // Cùng đường thẳng?
            double distLine = Math.Abs(P2.Cross(b1 - a1, da)) / lenA;
            if (distLine > eps) return false;

            // Chiếu lên trục đơn vị của đoạn A
            double ux = da.X / lenA;
            double uy = da.Y / lenA;
            double tb1 = P2.Dot(b1 - a1, new P2(ux, uy));
            double tb2 = P2.Dot(b2 - a1, new P2(ux, uy));
            double loB = Math.Min(tb1, tb2);
            double hiB = Math.Max(tb1, tb2);

            double overlap = Math.Min(lenA, hiB) - Math.Max(0.0, loB);
            return overlap > eps;
        }

        private static bool ProperSegmentsIntersect(P2 a, P2 b, P2 c, P2 d, double eps = 1e-5)
        {
            double o1 = P2.Cross(b - a, c - a);
            double o2 = P2.Cross(b - a, d - a);
            double o3 = P2.Cross(d - c, a - c);
            double o4 = P2.Cross(d - c, b - c);
            return (o1 > eps && o2 < -eps || o1 < -eps && o2 > eps) &&
                   (o3 > eps && o4 < -eps || o3 < -eps && o4 > eps);
        }

        /// <summary>Kiểm tra hai đa giác sàn có chồng lấn phần diện tích trong hay không (chung cạnh vẫn hợp lệ).</summary>
        public static bool PolygonsOverlap2D(IReadOnlyList<P2> a, IReadOnlyList<P2> b, double eps = 1e-3)
        {
            for (int i = 0; i < a.Count; i++)
            {
                P2 a1 = a[i], a2 = a[(i + 1) % a.Count];
                for (int j = 0; j < b.Count; j++)
                {
                    P2 b1 = b[j], b2 = b[(j + 1) % b.Count];
                    if (ProperSegmentsIntersect(a1, a2, b1, b2))
                        return true;
                }
            }

            if (HasSampleStrictlyInside(a, b, eps) || HasSampleStrictlyInside(b, a, eps))
                return true;

            return false;
        }

        private static bool HasSampleStrictlyInside(IReadOnlyList<P2> src, IReadOnlyList<P2> target, double eps)
        {
            for (int i = 0; i < src.Count; i++)
            {
                P2 p = src[i];
                if (StrictlyInsidePolygon(p, target, eps))
                    return true;

                P2 next = src[(i + 1) % src.Count];
                P2 mid = new((p.X + next.X) / 2.0, (p.Y + next.Y) / 2.0);
                if (StrictlyInsidePolygon(mid, target, eps))
                    return true;
            }

            try
            {
                foreach (var (t0, t1, t2) in Triangulate(src))
                {
                    P2 c = new(
                        (src[t0].X + src[t1].X + src[t2].X) / 3.0,
                        (src[t0].Y + src[t1].Y + src[t2].Y) / 3.0);
                    if (StrictlyInsidePolygon(c, target, eps))
                        return true;
                }
            }
            catch (InvalidOperationException)
            {
                // Bỏ qua nếu đa giác không hợp lệ
            }

            return false;
        }

        public static bool SegmentsIntersectRect2D(Point p1, Point p2, double l, double r, double t, double b)
        {
            // Kiểm tra 2 đầu mút hoặc giao cắt với 4 cạnh khung chọn
            if (p1.X >= l && p1.X <= r && p1.Y >= t && p1.Y <= b) return true;
            if (p2.X >= l && p2.X <= r && p2.Y >= t && p2.Y <= b) return true;

            P2 a = new(p1.X, p1.Y), c = new(p2.X, p2.Y);
            P2 tl = new(l, t), tr = new(r, t), br = new(r, b), bl = new(l, b);
            return ProperSegmentsIntersect(a, c, tl, tr) ||
                   ProperSegmentsIntersect(a, c, tr, br) ||
                   ProperSegmentsIntersect(a, c, br, bl) ||
                   ProperSegmentsIntersect(a, c, bl, tl);
        }
    }

    /// <summary>Phép giao tia 3D: hộp bao, tam giác (Möller–Trumbore) và chọn bằng khung (theo Picking.cs).</summary>
    public static class Picking3D
    {
        public static bool HitAabb(Point3D origin, Vector3D dir, Point3D min, Point3D max)
        {
            double t0 = double.NegativeInfinity, t1 = double.PositiveInfinity;
            double[] o = { origin.X, origin.Y, origin.Z };
            double[] d = { dir.X, dir.Y, dir.Z };
            double[] lo = { min.X, min.Y, min.Z };
            double[] hi = { max.X, max.Y, max.Z };

            for (int k = 0; k < 3; k++)
            {
                if (Math.Abs(d[k]) < 1e-12)
                {
                    if (o[k] < lo[k] || o[k] > hi[k]) return false;
                    continue;
                }

                double a = (lo[k] - o[k]) / d[k];
                double b = (hi[k] - o[k]) / d[k];
                t0 = Math.Max(t0, Math.Min(a, b));
                t1 = Math.Min(t1, Math.Max(a, b));
            }

            return t0 <= t1 && t1 > 0;
        }

        public static bool HitTriangle(Point3D origin, Vector3D dir, Point3D a, Point3D b, Point3D c, out double t)
        {
            t = 0;
            Vector3D e1 = b - a;
            Vector3D e2 = c - a;
            Vector3D p = Vector3D.CrossProduct(dir, e2);
            double det = Vector3D.DotProduct(e1, p);
            if (Math.Abs(det) < 1e-12) return false;

            Vector3D s = origin - a;
            double u = Vector3D.DotProduct(s, p) / det;
            if (u < 0 || u > 1) return false;

            Vector3D q = Vector3D.CrossProduct(s, e1);
            double v = Vector3D.DotProduct(dir, q) / det;
            if (v < 0 || u + v > 1) return false;

            t = Vector3D.DotProduct(e2, q) / det;
            return t > 1e-6;
        }

        public static bool HitMesh(Point3D origin, Vector3D dir, MeshGeometry3D mesh, out double tMin)
        {
            tMin = double.MaxValue;
            Rect3D b = mesh.Bounds;
            if (b.IsEmpty) return false;

            var lo = new Point3D(b.X, b.Y, b.Z);
            var hi = new Point3D(b.X + b.SizeX, b.Y + b.SizeY, b.Z + b.SizeZ);
            if (!HitAabb(origin, dir, lo, hi)) return false;

            var pos = mesh.Positions;
            var idx = mesh.TriangleIndices;
            for (int i = 0; i < idx.Count; i += 3)
            {
                if (HitTriangle(origin, dir, pos[idx[i]], pos[idx[i + 1]], pos[idx[i + 2]], out double t) && t < tMin)
                    tMin = t;
            }

            return tMin < double.MaxValue;
        }

        public static bool InSelectionBox3D(
            MeshGeometry3D mesh,
            Func<Point3D, (bool Ok, double X, double Y)> project,
            double l, double r, double t, double b,
            bool crossing)
        {
            Rect3D bounds = mesh.Bounds;
            if (bounds.IsEmpty) return false;

            double minX = double.MaxValue, minY = double.MaxValue;
            double maxX = double.MinValue, maxY = double.MinValue;

            for (int k = 0; k < 8; k++)
            {
                var corner = new Point3D(
                    (k & 1) == 0 ? bounds.X : bounds.X + bounds.SizeX,
                    (k & 2) == 0 ? bounds.Y : bounds.Y + bounds.SizeY,
                    (k & 4) == 0 ? bounds.Z : bounds.Z + bounds.SizeZ);

                var (ok, sx, sy) = project(corner);
                if (!ok) return false;
                minX = Math.Min(minX, sx);
                maxX = Math.Max(maxX, sx);
                minY = Math.Min(minY, sy);
                maxY = Math.Max(maxY, sy);
            }

            return crossing
                ? !(maxX < l || minX > r || maxY < t || minY > b)
                : (minX >= l && maxX <= r && minY >= t && maxY <= b);
        }
    }

    /// <summary>
    /// Sinh lưới tam giác đùn (extrusion) theo hệ trục cục bộ (e1, e2, e3),
    /// dựa theo Extruder.cs trong MiniProject3D.Core (Buoi12_14_MiniProject3D).
    /// </summary>
    public static class FrameExtruder
    {
        public static (Vector3D E1, Vector3D E2, Vector3D E3) LocalAxes(Point3D i, Point3D j)
        {
            Vector3D e1 = j - i;
            if (e1.Length < 1e-6)
                throw new ArgumentException("Hai nút trùng nhau.");
            e1.Normalize();

            if (Math.Abs(e1.Z) > 0.999)
            {
                Vector3D e2v = new(1, 0, 0);
                return (e1, e2v, Vector3D.CrossProduct(e1, e2v));
            }

            Vector3D e3 = Vector3D.CrossProduct(e1, new Vector3D(0, 0, 1));
            e3.Normalize();
            Vector3D e2 = Vector3D.CrossProduct(e3, e1);
            return (e1, e2, e3);
        }

        public static MeshGeometry3D CreateBeamMesh(Point3D i, Point3D j, double width, double height)
        {
            double hw = width / 2.0;
            P2[] outline =
            {
                new(-hw, 0),
                new(hw, 0),
                new(hw, -height),
                new(-hw, -height)
            };

            return SweepProfile(outline, i, j);
        }

        public static MeshGeometry3D CreateColumnMesh(double x, double y, double zBottom, double zTop, double width, double depth)
        {
            double hx = width / 2.0;
            double hy = depth / 2.0;
            P2[] outline =
            {
                new(-hx, -hy),
                new(hx, -hy),
                new(hx, hy),
                new(-hx, hy)
            };

            return SweepProfile(outline, new Point3D(x, y, zBottom), new Point3D(x, y, zTop));
        }

        public static MeshGeometry3D CreateSlabMesh(IReadOnlyList<P2> boundary, double topZ, double thickness)
        {
            var pts = boundary.ToList();
            if (Geometry2D.SignedArea(pts) < 0)
                pts.Reverse();

            return SweepWithAxes(
                pts,
                new Point3D(0, 0, topZ - thickness),
                new Point3D(0, 0, topZ),
                new Vector3D(0, 1, 0),
                new Vector3D(1, 0, 0));
        }

        private static MeshGeometry3D SweepProfile(IReadOnlyList<P2> outline, Point3D i, Point3D j)
        {
            var (_, e2, e3) = LocalAxes(i, j);
            return SweepWithAxes(outline, i, j, e2, e3);
        }

        private static MeshGeometry3D SweepWithAxes(IReadOnlyList<P2> outline, Point3D i, Point3D j, Vector3D e2, Vector3D e3)
        {
            int n = outline.Count;
            var a = new Point3D[n];
            var b = new Point3D[n];
            for (int k = 0; k < n; k++)
            {
                Vector3D offset = e3 * outline[k].X + e2 * outline[k].Y;
                a[k] = i + offset;
                b[k] = j + offset;
            }

            var mesh = new MeshGeometry3D();
            double signedArea = Geometry2D.SignedArea(outline);
            bool ccwFromJ = Vector3D.DotProduct(Vector3D.CrossProduct(e3, e2), j - i) * signedArea > 0;

            for (int k = 0; k < n; k++)
            {
                int m = (k + 1) % n;
                if (ccwFromJ)
                    AddFlatQuad(mesh, a[k], a[m], b[m], b[k]);
                else
                    AddFlatQuad(mesh, a[m], a[k], b[k], b[m]);
            }

            Vector3D axis = j - i;
            if (axis.LengthSquared > 1e-12) axis.Normalize();

            var tris = Geometry2D.Triangulate(outline);
            int baseJ = mesh.Positions.Count;
            foreach (Point3D p in b) { mesh.Positions.Add(p); mesh.Normals.Add(axis); }
            int baseI = mesh.Positions.Count;
            foreach (Point3D p in a) { mesh.Positions.Add(p); mesh.Normals.Add(-axis); }

            bool capUp = ccwFromJ;
            foreach (var (t0, t1, t2) in tris)
            {
                if (capUp)
                {
                    mesh.TriangleIndices.Add(baseJ + t0);
                    mesh.TriangleIndices.Add(baseJ + t1);
                    mesh.TriangleIndices.Add(baseJ + t2);
                    mesh.TriangleIndices.Add(baseI + t0);
                    mesh.TriangleIndices.Add(baseI + t2);
                    mesh.TriangleIndices.Add(baseI + t1);
                }
                else
                {
                    mesh.TriangleIndices.Add(baseJ + t0);
                    mesh.TriangleIndices.Add(baseJ + t2);
                    mesh.TriangleIndices.Add(baseJ + t1);
                    mesh.TriangleIndices.Add(baseI + t0);
                    mesh.TriangleIndices.Add(baseI + t1);
                    mesh.TriangleIndices.Add(baseI + t2);
                }
            }

            mesh.Freeze();
            return mesh;
        }

        private static void AddFlatQuad(MeshGeometry3D mesh, Point3D p0, Point3D p1, Point3D p2, Point3D p3)
        {
            Vector3D n = Vector3D.CrossProduct(p1 - p0, p3 - p0);
            if (n.LengthSquared > 1e-12) n.Normalize();

            int baseIdx = mesh.Positions.Count;
            mesh.Positions.Add(p0);
            mesh.Positions.Add(p1);
            mesh.Positions.Add(p2);
            mesh.Positions.Add(p3);

            mesh.Normals.Add(n);
            mesh.Normals.Add(n);
            mesh.Normals.Add(n);
            mesh.Normals.Add(n);

            mesh.TriangleIndices.Add(baseIdx);
            mesh.TriangleIndices.Add(baseIdx + 1);
            mesh.TriangleIndices.Add(baseIdx + 2);
            mesh.TriangleIndices.Add(baseIdx);
            mesh.TriangleIndices.Add(baseIdx + 2);
            mesh.TriangleIndices.Add(baseIdx + 3);
        }
    }

    public sealed class GridFrameModel
    {
        private const double Eps = 1e-3;
        private int _nextColId = 1;
        private int _nextBeamId = 1;
        private int _nextSlabId = 1;

        public List<double> GridX { get; } = new();
        public List<double> GridY { get; } = new();
        public List<double> StoriesZ { get; } = new() { 0.0 };
        public List<ColumnRecord> Columns { get; } = new();
        public List<BeamRecord> Beams { get; } = new();
        public List<SlabRecord> Slabs { get; } = new();

        public IEnumerable<IStructuralElement> AllElements()
        {
            foreach (var c in Columns) yield return c;
            foreach (var b in Beams) yield return b;
            foreach (var s in Slabs) yield return s;
        }

        public void ClearElements()
        {
            Columns.Clear();
            Beams.Clear();
            Slabs.Clear();
            _nextColId = 1;
            _nextBeamId = 1;
            _nextSlabId = 1;
        }

        public void AddElement(IStructuralElement el)
        {
            switch (el)
            {
                case ColumnRecord c when !Columns.Contains(c): Columns.Add(c); break;
                case BeamRecord b when !Beams.Contains(b): Beams.Add(b); break;
                case SlabRecord s when !Slabs.Contains(s): Slabs.Add(s); break;
            }
        }

        public void RemoveElement(IStructuralElement el)
        {
            switch (el)
            {
                case ColumnRecord c: Columns.Remove(c); break;
                case BeamRecord b: Beams.Remove(b); break;
                case SlabRecord s: Slabs.Remove(s); break;
            }
        }

        public List<StoryOption> GetStoryOptions()
        {
            var options = new List<StoryOption>();
            if (StoriesZ.Count >= 2)
            {
                options.Add(new StoryOption(-1, "Tất cả tầng", StoriesZ[0], StoriesZ[^1]));
                for (int k = 0; k < StoriesZ.Count - 1; k++)
                {
                    double z0 = StoriesZ[k];
                    double z1 = StoriesZ[k + 1];
                    options.Add(new StoryOption(k, $"T{k + 1} ({z0:0.##} → {z1:0.##} m)", z0, z1));
                }
            }
            return options;
        }

        /// <summary>Kiểm tra trùng hoặc chồng lấn theo phương Z của cột tại (x, y).</summary>
        public bool HasOverlappingColumn(double x, double y, double zBottom, double zTop)
            => Columns.Any(c =>
                Math.Abs(c.X - x) < Eps &&
                Math.Abs(c.Y - y) < Eps &&
                Math.Max(zBottom, c.ZBottom) < Math.Min(zTop, c.ZTop) - Eps);

        public ColumnRecord? CreateColumnRecord(double x, double y, double zBottom, double zTop, double width, double depth, string concreteGrade = ConcreteGrades.Default)
        {
            if (zTop <= zBottom + Eps || HasOverlappingColumn(x, y, zBottom, zTop))
                return null;
            return new ColumnRecord($"C{_nextColId++}", x, y, zBottom, zTop, width, depth, concreteGrade);
        }

        /// <summary>Kiểm tra trùng hoặc chồng lấn cùng phương của dầm ở cùng cao độ Z.</summary>
        public bool HasOverlappingBeam(double x1, double y1, double z1, double x2, double y2, double z2)
        {
            var a1 = new P2(x1, y1);
            var a2 = new P2(x2, y2);
            return Beams.Any(b =>
                Math.Abs(b.Z1 - z1) < Eps &&
                Math.Abs(b.Z2 - z2) < Eps &&
                Geometry2D.SegmentsOverlapCollinear(a1, a2, new P2(b.X1, b.Y1), new P2(b.X2, b.Y2), Eps));
        }

        public BeamRecord? CreateBeamRecord(
            double x1, double y1, double z1,
            double x2, double y2, double z2,
            double width, double height, string concreteGrade = ConcreteGrades.Default)
        {
            if (Math.Abs(x1 - x2) < Eps && Math.Abs(y1 - y2) < Eps && Math.Abs(z1 - z2) < Eps)
                return null;
            if (HasOverlappingBeam(x1, y1, z1, x2, y2, z2))
                return null;

            return new BeamRecord($"D{_nextBeamId++}", x1, y1, z1, x2, y2, z2, width, height, concreteGrade);
        }

        /// <summary>Kiểm tra sàn trùng hoặc chồng lấn diện tích trên cùng cao độ.</summary>
        public bool HasOverlappingSlab(IReadOnlyList<P2> boundary, double elevation)
            => Slabs.Any(s =>
                Math.Abs(s.Elevation - elevation) < Eps &&
                Geometry2D.PolygonsOverlap2D(boundary, s.Boundary, Eps));

        public SlabRecord? CreateSlabRecord(IReadOnlyList<P2> boundary, double elevation, double thickness, string concreteGrade = ConcreteGrades.Default)
        {
            if (boundary.Count < 3 || thickness < 0.01)
                return null;

            // Kiểm tra đa giác hợp lệ (không tự cắt, diện tích > 0)
            try
            {
                Geometry2D.Triangulate(boundary);
            }
            catch (InvalidOperationException)
            {
                return null;
            }

            if (HasOverlappingSlab(boundary, elevation))
                return null;

            return new SlabRecord($"S{_nextSlabId++}", boundary, elevation, thickness, concreteGrade);
        }

        public (double MinX, double MaxX, double MinY, double MaxY, double MinZ, double MaxZ) Bounds()
        {
            double minX = GridX.Count > 0 ? GridX[0] : 0;
            double maxX = GridX.Count > 0 ? GridX[^1] : 0;
            double minY = GridY.Count > 0 ? GridY[0] : 0;
            double maxY = GridY.Count > 0 ? GridY[^1] : 0;
            double minZ = StoriesZ.Count > 0 ? StoriesZ[0] : 0;
            double maxZ = StoriesZ.Count > 0 ? StoriesZ[^1] : 0;
            return (minX, maxX, minY, maxY, minZ, maxZ);
        }
    }
}
