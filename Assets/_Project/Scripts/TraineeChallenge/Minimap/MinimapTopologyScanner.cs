using System;
using System.Collections.Generic;
using UnityEngine;

namespace LeavingPlerotus.TraineeChallenge.Minimap
{
    /// <summary>
    /// Classificação semântica das salas exibida no minimapa.
    /// </summary>
    public enum MinimapRoomType
    {
        Common,
        Merchant,
        Lore
    }

    /// <summary>
    /// Estado de névoa de guerra de um módulo. Fica fora do nó para sobreviver às reconstruções da topologia.
    /// </summary>
    public class MinimapDiscoveryState
    {
        public bool isVisited;
        public bool isDiscovered;
        public bool isLoreCollected; // Página da sala de Lore já foi coletada
    }

    /// <summary>
    /// Nó do grafo reconstruído a partir de um módulo gerado (sala ou corredor) na cena.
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

        public bool IsLoreCollected
        {
            get => discovery != null && discovery.isLoreCollected;
            set { if (discovery != null) discovery.isLoreCollected = value; }
        }
    }

    /// <summary>
    /// Observador passivo que reconstrói a topologia real de salas/corredores da cena
    /// (nunca modifica LevelGenerator, RoomController ou ConnectionPoint) e acompanha a descoberta da névoa de guerra.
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

        [Header("Configurações de Varredura")]
        [Tooltip("Distância XZ máxima (metros) entre dois ConnectionPoints para considerar seus módulos conectados.")]
        [Min(0.2f)]
        public float connectionSnapTolerance = 1.6f;

        [Tooltip("Intervalo (segundos) entre as verificações de novos módulos gerados.")]
        [Min(0.2f)]
        public float dynamicRescanInterval = 0.4f;

        [Tooltip("Ao entrar em uma sala, revela também seus corredores e a sala na outra ponta de cada corredor.")]
        public bool revealThroughCorridors = true;

        [Header("Amostragem do Piso")]
        [Tooltip("Como o piso físico de cada módulo é amostrado para a grade do minimapa.")]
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
        /// Disparado sempre que a topologia é reconstruída.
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

            // Só varre de novo quando o LevelGenerator criou ou removeu módulos.
            int rcCount = FindObjectsByType<RoomController>(FindObjectsSortMode.None).Length;
            int cpCount = FindObjectsByType<ConnectionPoint>(FindObjectsSortMode.None).Length;
            if (rcCount != lastKnownRoomControllerCount || cpCount != lastKnownConnectionPointCount)
            {
                ScanSceneTopology();
            }
        }

        /// <summary>
        /// Lê todas as salas e corredores da cena e reconstrói o grafo de navegação.
        /// Módulos que não se moveram reutilizam a grade de piso em cache, então varrer durante a geração continua barato.
        /// </summary>
        public void ScanSceneTopology()
        {
            nodes.Clear();
            rootToNode.Clear();

            RoomController[] roomControllers = FindObjectsByType<RoomController>(FindObjectsSortMode.None);
            ConnectionPoint[] connectionPoints = FindObjectsByType<ConnectionPoint>(FindObjectsSortMode.None);

            lastKnownRoomControllerCount = roomControllers.Length;
            lastKnownConnectionPointCount = connectionPoints.Length;

            // Garante que os colliders dos módulos movidos pelo AlignRooms neste frame estejam atualizados para as consultas de piso.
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
        /// Atualiza o estado visitado/descoberto a partir da posição do jogador. Retorna true quando algum nó mudou.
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

                    // Vizinho é corredor: revela também a sala do outro lado.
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
                // floorOffset mal configurado nos sockets: amostra a altura inteira e fica com o piso mais baixo.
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
        /// Altura do piso do módulo = média do nível de piso informado pelos seus ConnectionPoints.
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
                // Libera os módulos destruídos (tentativas de geração que falharam, andar anterior).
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
        /// Prefabs de transição não têm RoomController ou recebem um que o LevelGenerator neutraliza,
        /// transformando-o em uma sala segura de Contemplation desativada.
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

            // Contemplation NÃO serve como sinal de Lore: o LevelGenerator atribui essa categoria a todo corredor de transição.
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
        /// O LevelGenerator instancia cada módulo na raiz da cena, então o módulo é o transform mais alto
        /// da hierarquia (ou o filho direto de um LevelGenerator). Em cenas montadas à mão, com várias
        /// salas sob o mesmo container, usa o RoomController / ConnectionPoint pai mais próximo.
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
