using System;
using UnityEngine;

namespace LeavingPlerotus.TraineeChallenge.Minimap
{
    /// <summary>
    /// Amostrador somente leitura que converte o piso físico de um módulo gerado em um <see cref="MinimapFloorGrid"/>.
    ///
    /// Por que amostrar a física em vez de usar os bounds de Renderer/Transform:
    ///  - Os prefabs do mapa são raízes FBX com rotação X = -90 e escala 2000x, então no "espaço local da raiz" o Z local aponta para CIMA
    ///    (era isso que gerava os retângulos finos e o yaw errado nas salas rotacionadas).
    ///  - Os bounds do Renderer incluem paredes, rochas e decoração, e não só o piso caminhável.
    /// O jogador se move com Rigidbody, então toda superfície caminhável tem collider: amostrá-lo dá o formato real do piso.
    /// Nada na cena é modificado; só são feitas consultas de raycast/overlap.
    /// </summary>
    public static class MinimapFloorRasterizer
    {
        [Serializable]
        public struct Settings
        {
            [Tooltip("Tamanho no mundo (metros) de uma célula do minimapa.")]
            public float cellSize;

            [Tooltip("Limite de células por eixo; em módulos enormes o tamanho da célula cresce automaticamente.")]
            public int maxCellsPerAxis;

            [Tooltip("Altura acima do piso de onde parte o raio para baixo (fica abaixo do teto e do topo das paredes).")]
            public float probeHeightAboveFloor;

            [Tooltip("Distância vertical máxima (metros) entre o ponto atingido e o nível do piso do módulo para contar como piso.")]
            public float floorTolerance;

            [Tooltip("Valor mínimo do Y da normal para contar como superfície caminhável (0.6 ~ inclinação de 53 graus).")]
            public float minFloorNormalY;

            [Tooltip("Descarta células cujo piso está coberto por um collider de parede/pilar do mesmo módulo.")]
            public bool rejectCellsInsideWalls;

            [Tooltip("Altura acima do ponto de piso usada para procurar paredes.")]
            public float wallProbeHeight;

            [Tooltip("Camadas de física amostradas como piso/paredes.")]
            public LayerMask layerMask;

            [Tooltip("Mantém no minimapa os pedaços de chão soltos (sobras do mesh fora das paredes). Desmarcado = esses pedaços são apagados.")]
            public bool keepDetachedFloorIslands;

            [Tooltip("Área mínima (m²) para um pedaço de chão solto continuar no minimapa. A maior área da sala e as que encostam numa porta sempre ficam. 0 = usa 3 m².")]
            public float minIslandArea;

            public static Settings Default => new Settings
            {
                cellSize = 0.5f,
                maxCellsPerAxis = 220,
                probeHeightAboveFloor = 1.6f,
                floorTolerance = 1.25f,
                minFloorNormalY = 0.6f,
                rejectCellsInsideWalls = true,
                wallProbeHeight = 1.0f,
                layerMask = ~0,
                keepDetachedFloorIslands = false,
                minIslandArea = DefaultMinIslandArea
            };
        }

        private const float DefaultMinIslandArea = 3f;
        private const float DoorAnchorRadius = 1.5f;

        private static readonly RaycastHit[] RayHits = new RaycastHit[32];
        private static readonly Collider[] OverlapHits = new Collider[32];

        /// <summary>
        /// Amostra o piso caminhável de <paramref name="moduleRoot"/>. Retorna null quando nenhum piso é encontrado.
        /// </summary>
        public static MinimapFloorGrid Rasterize(Transform moduleRoot, float floorY, bool hasFloorReference, Settings settings)
        {
            if (moduleRoot == null) return null;
            if (!TryComputeColliderBounds(moduleRoot, out Bounds bounds)) return null;

            float cellSize = Mathf.Max(0.1f, settings.cellSize);
            int maxCells = Mathf.Max(16, settings.maxCellsPerAxis);
            float largestSide = Mathf.Max(bounds.size.x, bounds.size.z);
            if (largestSide / cellSize > maxCells) cellSize = largestSide / maxCells;

            int width = Mathf.Max(1, Mathf.CeilToInt(bounds.size.x / cellSize));
            int height = Mathf.Max(1, Mathf.CeilToInt(bounds.size.z / cellSize));
            Vector2 origin = new Vector2(bounds.min.x, bounds.min.z);

            // Sem a referência de piso de um ConnectionPoint, amostra toda a extensão vertical e fica com o piso mais baixo.
            float referenceY = hasFloorReference ? floorY : bounds.min.y;
            float rayStartY = hasFloorReference ? floorY + settings.probeHeightAboveFloor : bounds.max.y + 0.5f;
            float rayLength = hasFloorReference
                ? settings.probeHeightAboveFloor + settings.floorTolerance
                : bounds.size.y + 1f;

            MinimapFloorGrid grid = new MinimapFloorGrid(origin, cellSize, width, height, referenceY);
            bool[] floorHitCells = new bool[width * height];
            int floorHitCount = 0;

            for (int z = 0; z < height; z++)
            {
                for (int x = 0; x < width; x++)
                {
                    Vector2 cellXZ = grid.GetCellCenterXZ(x, z);
                    Vector3 rayOrigin = new Vector3(cellXZ.x, rayStartY, cellXZ.y);

                    if (!TryFindOwnedFloorHit(moduleRoot, rayOrigin, rayLength, referenceY, hasFloorReference, settings, out Vector3 floorPoint))
                        continue;

                    floorHitCells[z * width + x] = true;
                    floorHitCount++;

                    if (settings.rejectCellsInsideWalls &&
                        IsBlockedByOwnedWall(moduleRoot, floorPoint, cellSize, settings))
                        continue;

                    grid.SetFilled(x, z, true);
                }
            }

            if (floorHitCount == 0) return null;

            // Rede de segurança: um collider convexo envolvendo a sala inteira marcaria todas as células como "parede".
            // Nesse caso o teste de parede não significa nada, então voltamos a usar os pontos de piso brutos.
            if (grid.FilledCount < floorHitCount * 0.1f)
            {
                for (int z = 0; z < height; z++)
                {
                    for (int x = 0; x < width; x++)
                    {
                        if (floorHitCells[z * width + x]) grid.SetFilled(x, z, true);
                    }
                }
            }

            grid.Smooth();

            if (!settings.keepDetachedFloorIslands)
                RemoveDetachedIslands(moduleRoot, grid, settings);

            return grid.FilledCount > 0 ? grid : null;
        }

        /// <summary>
        /// Apaga do minimapa os pedaços de chão pequenos e soltos. O chão do jogo não é alterado; só o desenho do mapa.
        /// </summary>
        private static void RemoveDetachedIslands(Transform moduleRoot, MinimapFloorGrid grid, Settings settings)
        {
            float minArea = settings.minIslandArea > 0f ? settings.minIslandArea : DefaultMinIslandArea;
            int minCells = Mathf.CeilToInt(minArea / (grid.cellSize * grid.cellSize));

            ConnectionPoint[] doors = moduleRoot.GetComponentsInChildren<ConnectionPoint>(false);
            Vector2[] anchors = new Vector2[doors.Length];
            for (int i = 0; i < doors.Length; i++)
            {
                Vector3 p = doors[i].transform.position;
                anchors[i] = new Vector2(p.x, p.z);
            }

            grid.RemoveSmallIslands(minCells, anchors, DoorAnchorRadius);
        }

        /// <summary>
        /// AABB no mundo dos colliders sólidos (sem triggers) que pertencem ao módulo.
        /// </summary>
        public static bool TryComputeColliderBounds(Transform moduleRoot, out Bounds bounds)
        {
            bounds = default;
            bool hasBounds = false;

            Collider[] colliders = moduleRoot.GetComponentsInChildren<Collider>(false);
            for (int i = 0; i < colliders.Length; i++)
            {
                Collider col = colliders[i];
                if (!IsGeometryCollider(col)) continue;

                if (!hasBounds)
                {
                    bounds = col.bounds;
                    hasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(col.bounds);
                }
            }

            return hasBounds && bounds.size.x > 0.01f && bounds.size.z > 0.01f;
        }

        /// <summary>
        /// Somente geometria estática do cenário: ignora triggers, corpos móveis (inimigos, coletáveis) e barreiras de porta criadas em runtime.
        /// </summary>
        public static bool IsGeometryCollider(Collider col)
        {
            if (col == null || !col.enabled || col.isTrigger) return false;
            if (col.attachedRigidbody != null && !col.attachedRigidbody.isKinematic) return false;
            if (col.GetComponent<ConnectionPoint>() != null) return false;

            string lower = col.gameObject.name.ToLowerInvariant();
            if (lower.Contains("barrier") || lower.Contains("barreira") || lower.Contains("door") || lower.Contains("porta"))
                return false;

            return true;
        }

        private static bool TryFindOwnedFloorHit(
            Transform moduleRoot,
            Vector3 rayOrigin,
            float rayLength,
            float referenceY,
            bool hasFloorReference,
            Settings settings,
            out Vector3 floorPoint)
        {
            floorPoint = default;
            int count = Physics.RaycastNonAlloc(
                rayOrigin, Vector3.down, RayHits, rayLength, settings.layerMask, QueryTriggerInteraction.Ignore);

            bool found = false;
            float bestScore = float.MaxValue;

            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = RayHits[i];
                if (hit.normal.y < settings.minFloorNormalY) continue;
                if (!IsGeometryCollider(hit.collider)) continue;
                if (!hit.collider.transform.IsChildOf(moduleRoot)) continue;

                float score;
                if (hasFloorReference)
                {
                    score = Mathf.Abs(hit.point.y - referenceY);
                    if (score > settings.floorTolerance) continue;
                }
                else
                {
                    score = hit.point.y; // Vence a superfície mais baixa voltada para cima.
                }

                if (score < bestScore)
                {
                    bestScore = score;
                    floorPoint = hit.point;
                    found = true;
                }
            }

            return found;
        }

        private static bool IsBlockedByOwnedWall(Transform moduleRoot, Vector3 floorPoint, float cellSize, Settings settings)
        {
            Vector3 probeCenter = floorPoint + Vector3.up * settings.wallProbeHeight;
            float radius = Mathf.Min(cellSize * 0.35f, settings.wallProbeHeight * 0.6f);

            int count = Physics.OverlapSphereNonAlloc(
                probeCenter, radius, OverlapHits, settings.layerMask, QueryTriggerInteraction.Ignore);

            for (int i = 0; i < count; i++)
            {
                Collider col = OverlapHits[i];
                if (!IsGeometryCollider(col)) continue;
                if (col.transform.IsChildOf(moduleRoot)) return true;
            }
            return false;
        }
    }
}
