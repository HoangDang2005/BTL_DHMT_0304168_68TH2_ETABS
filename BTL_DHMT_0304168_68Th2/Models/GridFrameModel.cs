using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace BTL_DHMT_0304168_68Th2.Models
{
    public sealed record ColumnRecord(string Name, double X, double Y, double ZBottom, double ZTop, double Size);

    public sealed class GridFrameModel
    {
        public List<double> GridX { get; } = new();
        public List<double> GridY { get; } = new();
        public List<double> StoriesZ { get; } = new() { 0.0 };
        public List<ColumnRecord> Columns { get; } = new();

        public void BuildColumnsFromGrid(double columnSize = 0.4)
        {
            Columns.Clear();
            if (GridX.Count == 0 || GridY.Count == 0 || StoriesZ.Count < 2) return;

            int index = 1;
            for (int k = 0; k < StoriesZ.Count - 1; k++)
            {
                double z0 = StoriesZ[k];
                double z1 = StoriesZ[k + 1];
                if (z1 <= z0) continue;

                foreach (double x in GridX)
                    foreach (double y in GridY)
                    {
                        Columns.Add(new ColumnRecord($"C{index++}", x, y, z0, z1, columnSize));
                    }
            }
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
