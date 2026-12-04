using System;
using System.Collections.Generic;
using UnityEngine;

namespace LeavingPlerotus.TraineeChallenge.Minimap
{
    /// <summary>
    /// Semantic room classification shown on the minimap.
    /// </summary>
    public enum MinimapRoomType
    {
        Common,
        Merchant,
        Lore
    }

    /// <summary>
    /// Fog-of-war state of a module. Kept outside the node so it survives topology rebuilds.
    /// </summary>
    public class MinimapDiscoveryState
    {
        public bool isVisited;
        public bool isDiscovered;
    }

    /// <summary>
    /// Graph node rebuilt from one generated module (room or corridor) in the scene.
    /// </summary>
    public class MinimapRoomNode
    {
        public int nodeId;
        public GameObject rootObject;
        public RoomController roomController;
        public MinimapRoomType roomType;
        public bool isCorridor;
        public Vector3 worldCenter;
        public MinimapFloorGrid floorGrid;
        public Texture2D fillMask;
        public Texture2D outlineMask;
        public MinimapDiscoveryState discovery;
        public readonly List<int> neighborIds = new List<int>();

        public bool IsVisited
        {
            get => discovery != null && discovery.isVisited;
            set { if (discovery != null) discovery.isVisited = value; }
        }

        public bool IsDiscovered
        {
            get => discovery != null && discovery.isDiscovered;
            set { if (discovery != null) discovery.isDiscovered = value; }
        }
    }

    /// <summary>
    /// Passive observer that rebuilds the real room/corridor topology of the scene
    /// (never modifies LevelGenerator, RoomController or ConnectionPoint) and tracks fog-of-war discovery.
    /// </summary>
    public class MinimapTopologyScanner : MonoBehaviour
    {
        private class ModuleCacheEntry
        {
            public Vector3 position;
            public Quaternion rotation;
            public Vector3 scale;
            public MinimapFloorGrid grid;
            public Texture2D fillMask;
            public Texture2D outlineMask;
            public readonly MinimapDiscoveryState discovery = new MinimapDiscoveryState();
            public bool seenThisScan;
        }

        [Header("Scan Settings")]
        [Tooltip("Max XZ distance (meters) between two ConnectionPoints to treat their modules as connected.")]
        [Min(0.2f)]
        public float connectionSnapTolerance = 1.6f;

        [Tooltip("Interval (seconds) between checks for newly generated modules.")]
        [Min(0.2f)]
        public float dynamicRescanInterval = 0.4f;

        [Tooltip("When entering a room, also reveal its corridors and the room at the other end of each corridor.")]
        public bool revealThroughCorridors = true;

        [Header("Floor Sampling")]
        [Tooltip("How the physical floor of each module is sampled into the minimap grid.")]
        public MinimapFloorRasterizer.Settings floorSampling = MinimapFloorRasterizer.Settings.Default;

        private readonly List<MinimapRoomNode> nodes = new List<MinimapRoomNode>();
        private readonly Dictionary<GameObject, MinimapRoomNode> rootToNode = new Dictionary<GameObject, MinimapRoomNode>();
        private readonly Dictionary<GameObject, ModuleCacheEntry> moduleCache = new Dictionary<GameObject, ModuleCacheEntry>();
        private readonly List<GameObject> staleCacheKeys = new List<GameObject>();

        private float nextRescanTime = 0f;
        private int lastKnownRoomControllerCount = -1;
        private int lastKnownConnectionPointCount = -1;

        public IReadOnlyList<MinimapRoomNode> Nodes => nodes;

        /// <summary>
        /// Raised every time the topology is rebuilt.
        /// </summary>
        public event Action OnTopologyRebuilt;

        private void OnEnable()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += HandleSceneLoaded;
        }

        private void OnDisable()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= HandleSceneLoaded;
        }

        private void OnDestroy()
        {
            ClearCache();
        }

        private void HandleSceneLoaded(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
        {
            lastKnownRoomControllerCount = -1;
            lastKnownConnectionPointCount = -1;
            nodes.Clear();
            rootToNode.Clear();
            ClearCache();
            nextRescanTime = Time.unscaledTime + 0.15f;
            OnTopologyRebuilt?.Invoke();
        }

        private void Start()
        {
            ScanSceneTopology();
        }

        private void Update()
        {
            if (Time.unscaledTime < nextRescanTime) return;
            nextRescanTime = Time.unscaledTime + dynamicRescanInterval;

            // Rescan only when the LevelGenerator spawned or removed modules.
            int rcCount = FindObjectsByType<RoomController>(FindObjectsSortMode.None).Length;
            int cpCount = FindObjectsByType<ConnectionPoint>(FindObjectsSortMode.None).Length;
            if (rcCount != lastKnownRoomControllerCount || cpCount != lastKnownConnectionPointCount)
            {
                ScanSceneTopology();
            }
        }

        /// <summary>
        /// Reads every room and corridor in the scene and rebuilds the navigation graph.
        /// Modules that did not move reuse their cached floor grid, so rescans during generation stay cheap.
        /// </summary>
        public void ScanSceneTopology()
        {
            nodes.Clear();
            rootToNode.Clear();

            RoomController[] roomControllers = FindObjectsByType<RoomController>(FindObjectsSortMode.None);
            ConnectionPoint[] connectionPoints = FindObjectsByType<ConnectionPoint>(FindObjectsSortMode.None);

            lastKnownRoomControllerCount = roomControllers.Length;
            lastKnownConnectionPointCount = connectionPoints.Length;

            // Make sure colliders of modules moved by AlignRooms this frame are up to date for the floor queries.
            Physics.SyncTransforms();

            foreach (ModuleCacheEntry entry in moduleCache.Values) entry.seenThisScan = false;

            for (int i = 0; i < roomControllers.Length; i++)
            {
                RoomController rc = roomControllers[i];
                if (rc == null || !rc.gameObject.activeInHierarchy) continue;
                TryRegisterModule(FindModuleRoot(rc.transform));
            }

            for (int i = 0; i < connectionPoints.Length; i++)
            {
                ConnectionPoint cp = connectionPoints[i];
                if (cp == null || !cp.gameObject.activeInHierarchy) continue;
                TryRegisterModule(FindModuleRoot(cp.transform));
            }

            PruneStaleCacheEntries();
            BuildAdjacencyGraph(connectionPoints);

            OnTopologyRebuilt?.Invoke();
        }

        /// <summary>
        /// Updates visited/discovered state from the player position. Returns true when any node changed.
        /// </summary>
        public bool UpdateDiscovery(Vector3 playerWorldPos)
        {
            bool changed = false;
            Vector2 playerXZ = new Vector2(playerWorldPos.x, playerWorldPos.z);

            for (int i = 0; i < nodes.Count; i++)
            {
                MinimapRoomNode node = nodes[i];
                if (node.floorGrid == null || !node.floorGrid.ContainsPointXZ(playerXZ)) continue;

                if (!node.IsVisited) { node.IsVisited = true; changed = true; }
                if (!node.IsDiscovered) { node.IsDiscovered = true; changed = true; }

                for (int n = 0; n < node.neighborIds.Count; n++)
                {
                    MinimapRoomNode neighbor = GetNode(node.neighborIds[n]);
                    if (neighbor == null) continue;

                    if (!neighbor.IsDiscovered) { neighbor.IsDiscovered = true; changed = true; }

                    // Corridor neighbor: also reveal the room on the other side.
                    if (!revealThroughCorridors || !neighbor.isCorridor) continue;
                    for (int k = 0; k < neighbor.neighborIds.Count; k++)
                    {
                        MinimapRoomNode beyond = GetNode(neighbor.neighborIds[k]);
                        if (beyond != null && !beyond.IsDiscovered) { beyond.IsDiscovered = true; changed = true; }
                    }
                }
            }

            return changed;
        }

        private MinimapRoomNode GetNode(int nodeId)
        {
            return nodeId >= 0 && nodeId < nodes.Count ? nodes[nodeId] : null;
        }

        private void TryRegisterModule(GameObject rootObj)
        {
            if (rootObj == null || rootToNode.ContainsKey(rootObj)) return;

            RoomController rc = rootObj.GetComponentInChildren<RoomController>(false);
            ConnectionPoint[] moduleCPs = rootObj.GetComponentsInChildren<ConnectionPoint>(false);

            ModuleCacheEntry entry = GetOrBuildCacheEntry(rootObj, rc, moduleCPs);
            entry.seenThisScan = true;
            if (entry.grid == null) return;

            Vector2 centerXZ = entry.grid.ComputeWalkableCenterXZ();

            MinimapRoomNode node = new MinimapRoomNode
            {
                nodeId = nodes.Count,
                rootObject = rootObj,
                roomController = rc,
                isCorridor = IsCorridorModule(rootObj, rc),
                roomType = ClassifyRoomType(rootObj, rc),
                worldCenter = new Vector3(centerXZ.x, entry.grid.floorY, centerXZ.y),
                floorGrid = entry.grid,
                fillMask = entry.fillMask,
                outlineMask = entry.outlineMask,
                discovery = entry.discovery
            };

            nodes.Add(node);
            rootToNode[rootObj] = node;
        }

        private ModuleCacheEntry GetOrBuildCacheEntry(GameObject rootObj, RoomController rc, ConnectionPoint[] moduleCPs)
        {
            Transform rootTr = rootObj.transform;

            if (moduleCache.TryGetValue(rootObj, out ModuleCacheEntry entry) &&
                entry.position == rootTr.position &&
                entry.rotation == rootTr.rotation &&
                entry.scale == rootTr.lossyScale)
            {
                return entry;
            }

            if (entry == null)
            {
                entry = new ModuleCacheEntry();
                bool isStartRoom = rc != null && (rc.roomCategory == RoomController.RoomCategory.SafeRoom);
                entry.discovery.isVisited = isStartRoom;
                entry.discovery.isDiscovered = isStartRoom;
                moduleCache[rootObj] = entry;
            }

            ReleaseTextures(entry);

            bool hasFloorReference = TryGetFloorReferenceY(moduleCPs, out float floorY);
            entry.grid = MinimapFloorRasterizer.Rasterize(rootTr, floorY, hasFloorReference, floorSampling);
            if (entry.grid == null && hasFloorReference)
            {
                // Misconfigured floorOffset on the sockets: sample the full height and keep the lowest floor instead.
                entry.grid = MinimapFloorRasterizer.Rasterize(rootTr, floorY, false, floorSampling);
            }
            entry.position = rootTr.position;
            entry.rotation = rootTr.rotation;
            entry.scale = rootTr.lossyScale;

            if (entry.grid != null)
            {
                entry.fillMask = MinimapFloorTextureBuilder.BuildFillTexture(entry.grid);
                entry.outlineMask = MinimapFloorTextureBuilder.BuildOutlineTexture(entry.grid);
            }

            return entry;
        }

        /// <summary>
        /// Floor height of the module = average floor level reported by its ConnectionPoints.
        /// </summary>
        private static bool TryGetFloorReferenceY(ConnectionPoint[] moduleCPs, out float floorY)
        {
            floorY = 0f;
            if (moduleCPs == null || moduleCPs.Length == 0) return false;

            float sum = 0f;
            for (int i = 0; i < moduleCPs.Length; i++) sum += moduleCPs[i].GetFloorWorldY();
            floorY = sum / moduleCPs.Length;
            return true;
        }

        private void PruneStaleCacheEntries()
        {
            staleCacheKeys.Clear();
            foreach (KeyValuePair<GameObject, ModuleCacheEntry> pair in moduleCache)
            {
                // Destroyed modules (failed generation attempts, previous floor) are released.
                if (pair.Key == null) staleCacheKeys.Add(pair.Key);
            }

            for (int i = 0; i < staleCacheKeys.Count; i++)
            {
                ReleaseTextures(moduleCache[staleCacheKeys[i]]);
                moduleCache.Remove(staleCacheKeys[i]);
            }
        }

        private void ClearCache()
        {
            foreach (ModuleCacheEntry entry in moduleCache.Values) ReleaseTextures(entry);
            moduleCache.Clear();
        }

        private static void ReleaseTextures(ModuleCacheEntry entry)
        {
            if (entry.fillMask != null) Destroy(entry.fillMask);
            if (entry.outlineMask != null) Destroy(entry.outlineMask);
            entry.fillMask = null;
            entry.outlineMask = null;
        }

        /// <summary>
        /// Transition prefabs either have no RoomController or get one sanitized by the LevelGenerator
        /// into a disabled, safe Contemplation room.
        /// </summary>
        private static bool IsCorridorModule(GameObject rootObj, RoomController rc)
        {
            if (rc == null) return true;
            if (rootObj.GetComponentInChildren<AnomalyRoomController>(true) != null) return false;

            bool sanitizedTransition = rc.isSafeRoom &&
                                       rc.roomCategory == RoomController.RoomCategory.Contemplation;
            return sanitizedTransition || rootObj.name.ToLowerInvariant().Contains("transition");
        }

        private static MinimapRoomType ClassifyRoomType(GameObject rootObj, RoomController rc)
        {
            string lowerName = rootObj.name.ToLowerInvariant();

            if ((rc != null && rc.roomCategory == RoomController.RoomCategory.Merchant) ||
                rootObj.GetComponentInChildren<Merchant>(true) != null ||
                lowerName.Contains("merchant") || lowerName.Contains("mercador"))
            {
                return MinimapRoomType.Merchant;
            }

            // Contemplation is NOT used as a lore signal: the LevelGenerator assigns it to every transition corridor.
            if (rootObj.GetComponentInChildren<ScripturePickup>(true) != null ||
                rootObj.GetComponentInChildren<AnomalyRoomController>(true) != null ||
                lowerName.Contains("lore") || lowerName.Contains("anomaly") || lowerName.Contains("anomalia"))
            {
                return MinimapRoomType.Lore;
            }

            return MinimapRoomType.Common;
        }

        private void BuildAdjacencyGraph(ConnectionPoint[] connectionPoints)
        {
            float toleranceSqr = connectionSnapTolerance * connectionSnapTolerance;

            for (int i = 0; i < connectionPoints.Length; i++)
            {
                ConnectionPoint cpA = connectionPoints[i];
                if (cpA == null) continue;

                MinimapRoomNode nodeA = FindOwningNode(cpA.transform);
                if (nodeA == null) continue;

                Vector3 posA = cpA.transform.position;

                for (int j = i + 1; j < connectionPoints.Length; j++)
                {
                    ConnectionPoint cpB = connectionPoints[j];
                    if (cpB == null) continue;

                    MinimapRoomNode nodeB = FindOwningNode(cpB.transform);
                    if (nodeB == null || nodeB == nodeA) continue;

                    Vector3 posB = cpB.transform.position;
                    float dx = posA.x - posB.x;
                    float dz = posA.z - posB.z;
                    if (dx * dx + dz * dz > toleranceSqr) continue;

                    if (!nodeA.neighborIds.Contains(nodeB.nodeId)) nodeA.neighborIds.Add(nodeB.nodeId);
                    if (!nodeB.neighborIds.Contains(nodeA.nodeId)) nodeB.neighborIds.Add(nodeA.nodeId);
                }
            }
        }

        private MinimapRoomNode FindOwningNode(Transform child)
        {
            Transform current = child;
            while (current != null)
            {
                if (rootToNode.TryGetValue(current.gameObject, out MinimapRoomNode node)) return node;
                current = current.parent;
            }
            return null;
        }

        /// <summary>
        /// The LevelGenerator instantiates every module as a scene root, so the module is the top-most
        /// transform (or the child directly under a LevelGenerator). Hand-built scenes that group several
        /// rooms under one container fall back to the closest RoomController / ConnectionPoint parent.
        /// </summary>
        private static GameObject FindModuleRoot(Transform start)
        {
            Transform current = start;
            while (current.parent != null && current.parent.GetComponent<LevelGenerator>() == null)
            {
                current = current.parent;
            }

            if (current.GetComponentsInChildren<RoomController>(false).Length <= 1) return current.gameObject;

            RoomController ownRc = start.GetComponentInParent<RoomController>();
            if (ownRc != null) return ownRc.gameObject;
            return start.parent != null ? start.parent.gameObject : start.gameObject;
        }
    }
}
