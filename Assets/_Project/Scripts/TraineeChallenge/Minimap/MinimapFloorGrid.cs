using UnityEngine;

namespace LeavingPlerotus.TraineeChallenge.Minimap
{
    /// <summary>
    /// Grade de ocupação em espaço de mundo (plano XZ) que descreve o piso realmente caminhável de um módulo (sala ou corredor).
    /// É montada amostrando o piso físico, então não depende da rotação/escala da raiz do prefab
    /// e mantém o formato exato de corredores em L/Z/Y, salas na diagonal e cavernas irregulares.
    /// </summary>
    public class MinimapFloorGrid
    {
        public readonly Vector2 originXZ;   // Posição XZ no mundo do canto mínimo da célula (0, 0)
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
        /// Retângulo XZ, em espaço de mundo, coberto pela grade inteira.
        /// </summary>
        public Rect WorldRectXZ => new Rect(originXZ, new Vector2(width * cellSize, height * cellSize));

        /// <summary>
        /// Verdadeiro se o ponto está sobre uma célula caminhável (ou a até <paramref name="toleranceCells"/> células de uma).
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
        /// Centroide da área caminhável, ajustado para a célula caminhável mais próxima
        /// (mantém os ícones dentro de salas em formato de L ou de anel).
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
        /// Remove pontos isolados (células com menos de <paramref name="minNeighbors"/> vizinhas preenchidas, entre as 8 ao redor)
        /// e preenche buracos de uma célula, limpando o ruído que objetos e pilares causam nos raycasts.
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

        /// <summary>
        /// Separa o piso em "ilhas" (grupos de células que se tocam, inclusive na diagonal) e apaga as ilhas pequenas e soltas,
        /// como sobras do mesh de chão fora das paredes. Sempre mantém a maior ilha, as ilhas com pelo menos
        /// <paramref name="minIslandCells"/> células e as que encostam numa porta (<paramref name="anchorsXZ"/>), para que
        /// corredores e passagens nunca sumam. Retorna quantas células foram apagadas.
        /// </summary>
        public int RemoveSmallIslands(int minIslandCells, Vector2[] anchorsXZ, float anchorRadius)
        {
            if (filledCount == 0 || minIslandCells <= 1) return 0;

            int total = width * height;
            int[] label = new int[total];       // 0 = sem ilha; 1..n = índice da ilha
            int[] stack = new int[total];
            var sizes = new System.Collections.Generic.List<int> { 0 };

            for (int start = 0; start < total; start++)
            {
                if (!cells[start] || label[start] != 0) continue;

                int id = sizes.Count;
                int size = 0;
                int top = 0;
                stack[top++] = start;
                label[start] = id;

                while (top > 0)
                {
                    int idx = stack[--top];
                    size++;
                    int cx = idx % width;
                    int cz = idx / width;

                    for (int dz = -1; dz <= 1; dz++)
                    {
                        int nz = cz + dz;
                        if (nz < 0 || nz >= height) continue;
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int nx = cx + dx;
                            if (nx < 0 || nx >= width) continue;
                            int n = nz * width + nx;
                            if (!cells[n] || label[n] != 0) continue;
                            label[n] = id;
                            stack[top++] = n;
                        }
                    }
                }

                sizes.Add(size);
            }

            int islandCount = sizes.Count - 1;
            if (islandCount <= 1) return 0;

            bool[] keep = new bool[sizes.Count];
            int largest = 1;
            for (int i = 1; i < sizes.Count; i++)
            {
                if (sizes[i] > sizes[largest]) largest = i;
                if (sizes[i] >= minIslandCells) keep[i] = true;
            }
            keep[largest] = true;

            // Ilhas que encostam numa porta ficam: são a ligação da sala com o resto do mapa.
            if (anchorsXZ != null && anchorsXZ.Length > 0)
            {
                int radiusCells = Mathf.Max(1, Mathf.CeilToInt(anchorRadius / cellSize));
                for (int a = 0; a < anchorsXZ.Length; a++)
                {
                    int ax = Mathf.FloorToInt((anchorsXZ[a].x - originXZ.x) / cellSize);
                    int az = Mathf.FloorToInt((anchorsXZ[a].y - originXZ.y) / cellSize);
                    for (int z = az - radiusCells; z <= az + radiusCells; z++)
                    {
                        if (z < 0 || z >= height) continue;
                        for (int x = ax - radiusCells; x <= ax + radiusCells; x++)
                        {
                            if (x < 0 || x >= width) continue;
                            int id = label[z * width + x];
                            if (id != 0) keep[id] = true;
                        }
                    }
                }
            }

            int removed = 0;
            for (int i = 0; i < total; i++)
            {
                int id = label[i];
                if (id == 0 || keep[id]) continue;
                cells[i] = false;
                filledCount--;
                removed++;
            }
            return removed;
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
