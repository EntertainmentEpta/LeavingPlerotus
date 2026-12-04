using System;
using UnityEngine;

namespace LeavingPlerotus.TraineeChallenge.Minimap
{
    /// <summary>
    /// Read-only sampler that converts the physical floor of a generated module into a <see cref="MinimapFloorGrid"/>.
    ///
    /// Why physics sampling instead of Renderer/Transform bounds:
    ///  - Map prefabs are FBX roots with X = -90 rotation and 2000x scale, so "root local space" maps local Z to world UP
    ///    (this produced the thin rectangles and the wrong yaw on rotated rooms).
    ///  - Renderer bounds include walls, rocks and decoration, not the walkable floor.
    /// The player moves with a Rigidbody, so every walkable surface has a collider: sampling it gives the true floor shape.
    /// Nothing in the scene is modified; only raycasts/overlap queries are performed.
    /// </summary>
    public static class MinimapFloorRasterizer
    {
        [Serializable]
        public struct Settings
        {
            [Tooltip("World size (meters) of one minimap cell.")]
            public float cellSize;

            [Tooltip("Upper bound for cells per axis; cell size grows automatically for huge modules.")]
            public int maxCellsPerAxis;

            [Tooltip("Height above the floor where the downward probe ray starts (stays below ceilings and wall tops).")]
            public float probeHeightAboveFloor;

            [Tooltip("Max vertical distance (meters) between a hit and the module floor level to count as floor.")]
            public float floorTolerance;

            [Tooltip("Minimum hit normal Y to count as a walkable surface (0.6 ~ 53 degrees slope).")]
            public float minFloorNormalY;

            [Tooltip("Rejects cells whose floor is covered by a wall/pillar collider of the same module.")]
            public bool rejectCellsInsideWalls;

            [Tooltip("Height above the floor hit used to probe for walls.")]
            public float wallProbeHeight;

            [Tooltip("Physics layers sampled as floor/walls.")]
            public LayerMask layerMask;

            public static Settings Default => new Settings
            {
                cellSize = 0.5f,
                maxCellsPerAxis = 220,
                probeHeightAboveFloor = 1.6f,
                floorTolerance = 1.25f,
                minFloorNormalY = 0.6f,
                rejectCellsInsideWalls = true,
                wallProbeHeight = 1.0f,
                layerMask = ~0
            };
        }

        private static readonly RaycastHit[] RayHits = new RaycastHit[32];
        private static readonly Collider[] OverlapHits = new Collider[32];

        /// <summary>
        /// Samples the walkable floor of <paramref name="moduleRoot"/>. Returns null when no floor was found.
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

            // Without a ConnectionPoint floor reference, sample the whole vertical span and keep the lowest floor.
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

            // Safety net: a convex/hull collider wrapping the whole room would flag every cell as "wall".
            // In that case the wall test is meaningless, so fall back to the raw floor hits.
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
            return grid.FilledCount > 0 ? grid : null;
        }

        /// <summary>
        /// World AABB of the solid (non-trigger) colliders that belong to the module.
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
        /// Static level geometry only: skips triggers, moving bodies (enemies, pickups) and runtime door barriers.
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
                    score = hit.point.y; // Lowest upward-facing surface wins.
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
