using UnityEngine;

namespace LeavingPlerotus.TraineeChallenge.Minimap
{
    /// <summary>
    /// World-space occupancy grid (XZ plane) describing the real walkable floor of one module (room or corridor).
    /// Built by sampling the physical floor, so it is independent of the prefab root rotation/scale
    /// and keeps the exact shape of L/Z/Y corridors, diagonal rooms and irregular caves.
    /// </summary>
    public class MinimapFloorGrid
    {
        public readonly Vector2 originXZ;   // World XZ of the min corner of cell (0, 0)
        public readonly float cellSize;
        public readonly int width;
        public readonly int height;
        public readonly float floorY;

        private readonly bool[] cells;
        private int filledCount;

        public int FilledCount => filledCount;

        public MinimapFloorGrid(Vector2 originXZ, float cellSize, int width, int height, float floorY)
        {
            this.originXZ = originXZ;
            this.cellSize = cellSize;
            this.width = width;
            this.height = height;
            this.floorY = floorY;
            cells = new bool[width * height];
        }

        public bool IsFilled(int x, int z)
        {
            if (x < 0 || z < 0 || x >= width || z >= height) return false;
            return cells[z * width + x];
        }

        public void SetFilled(int x, int z, bool value)
        {
            if (x < 0 || z < 0 || x >= width || z >= height) return;
            int index = z * width + x;
            if (cells[index] == value) return;
            cells[index] = value;
            filledCount += value ? 1 : -1;
        }

        public Vector2 GetCellCenterXZ(int x, int z)
        {
            return originXZ + new Vector2((x + 0.5f) * cellSize, (z + 0.5f) * cellSize);
        }

        /// <summary>
        /// World-space XZ rectangle covered by the whole grid.
        /// </summary>
        public Rect WorldRectXZ => new Rect(originXZ, new Vector2(width * cellSize, height * cellSize));

        /// <summary>
        /// True if the point lies on (or within <paramref name="toleranceCells"/> cells of) a walkable cell.
        /// </summary>
        public bool ContainsPointXZ(Vector2 pointXZ, int toleranceCells = 1)
        {
            int cx = Mathf.FloorToInt((pointXZ.x - originXZ.x) / cellSize);
            int cz = Mathf.FloorToInt((pointXZ.y - originXZ.y) / cellSize);

            for (int dz = -toleranceCells; dz <= toleranceCells; dz++)
            {
                for (int dx = -toleranceCells; dx <= toleranceCells; dx++)
                {
                    if (IsFilled(cx + dx, cz + dz)) return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Centroid of the walkable area, snapped to the closest walkable cell
        /// (keeps POI icons inside L-shaped or ring-shaped rooms).
        /// </summary>
        public Vector2 ComputeWalkableCenterXZ()
        {
            if (filledCount == 0) return WorldRectXZ.center;

            Vector2 sum = Vector2.zero;
            for (int z = 0; z < height; z++)
            {
                for (int x = 0; x < width; x++)
                {
                    if (cells[z * width + x]) sum += GetCellCenterXZ(x, z);
                }
            }
            Vector2 centroid = sum / filledCount;

            if (ContainsPointXZ(centroid, 0)) return centroid;

            float bestDistSqr = float.MaxValue;
            Vector2 best = centroid;
            for (int z = 0; z < height; z++)
            {
                for (int x = 0; x < width; x++)
                {
                    if (!cells[z * width + x]) continue;
                    Vector2 c = GetCellCenterXZ(x, z);
                    float d = (c - centroid).sqrMagnitude;
                    if (d < bestDistSqr)
                    {
                        bestDistSqr = d;
                        best = c;
                    }
                }
            }
            return best;
        }

        /// <summary>
        /// Removes isolated specks (cells with fewer than <paramref name="minNeighbors"/> filled 8-neighbors)
        /// and fills one-cell holes, cleaning raycast noise from props and pillars.
        /// </summary>
        public void Smooth(int minNeighbors = 2)
        {
            bool[] snapshot = (bool[])cells.Clone();

            for (int z = 0; z < height; z++)
            {
                for (int x = 0; x < width; x++)
                {
                    int neighbors = CountNeighbors(snapshot, x, z);
                    bool filled = snapshot[z * width + x];

                    if (filled && neighbors < minNeighbors) SetFilled(x, z, false);
                    else if (!filled && neighbors >= 7) SetFilled(x, z, true);
                }
            }
        }

        private int CountNeighbors(bool[] source, int x, int z)
        {
            int count = 0;
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dz == 0) continue;
                    int nx = x + dx;
                    int nz = z + dz;
                    if (nx < 0 || nz < 0 || nx >= width || nz >= height) continue;
                    if (source[nz * width + nx]) count++;
                }
            }
            return count;
        }
    }
}
