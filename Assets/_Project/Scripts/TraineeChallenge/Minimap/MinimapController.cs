using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace LeavingPlerotus.TraineeChallenge.Minimap
{
    /// <summary>
    /// Orquestrador principal do Minimapa Dinâmico no canto superior esquerdo.
    /// Controla visibilidade pelo MinimapUpgradeModule, deslocamento inverso do mapa (Offset = -PlayerPos * Scale),
    /// atualização de Névoa de Guerra e Radar Clamping nas bordas para Pontos de Interesse distantes.
    /// </summary>
    public class MinimapController : MonoBehaviour
    {
        private class ClampedPoiMarker
        {
            public GameObject root;
            public RectTransform rootRect;
            public Image iconImage;
            public RectTransform arrowPivot;
            public Image arrowImage;
        }

        public static MinimapController Instance { get; private set; }

        [Header("Persistência entre Cenas")]
        [Tooltip("Mantém o Minimapa e o estado do upgrade ativos ao sair da Base para as fases da run.")]
        public bool persistAcrossScenes = true;

        [Header("Módulos Observadores e Upgrade")]
        [Tooltip("Módulo de desbloqueio do Eptinho que controla se o minimapa está ativo.")]
        public MinimapUpgradeModule upgradeModule;

        [Tooltip("Scanner passivo que reconstrói a topologia de salas e corredores da cena.")]
        public MinimapTopologyScanner topologyScanner;

        [Header("Referência do Jogador")]
        [Tooltip("Transform do astronauta. Se vazio, será localizado automaticamente pela tag 'Player' ou componente PlayerM.")]
        public Transform playerTransform;

        [Header("Hierarquia do Visor (Canto Superior Esquerdo)")]
        [Tooltip("Painel raiz do minimapa (ocultado enquanto a melhoria do Eptinho estiver bloqueada).")]
        public GameObject minimapPanelRoot;

        [Tooltip("RectTransform do visor com RectMask2D que recorta o mapa.")]
        public RectTransform viewportRect;

        [Tooltip("Container pai de todas as salas e corredores; desloca-se inversamente ao jogador.")]
        public RectTransform mapContentContainer;

        [Tooltip("Container filho para desenhar os corredores abaixo das salas.")]
        public Transform corridorsLayer;

        [Tooltip("Container filho para desenhar as salas principais acima dos corredores.")]
        public Transform roomsLayer;

        [Tooltip("Ícone central do astronauta (permanece fixo no centro do visor).")]
        public RectTransform playerCenterIcon;

        [Tooltip("Camada dentro do visor onde ficam os ícones presos na borda (Radar Clamping).")]
        public Transform clampedBorderIconsLayer;

        [Header("Escala e Margens")]
        [Tooltip("Fator de conversão de metros do mundo 3D para pixels na UI do minimapa.")]
        [Min(1f)]
        public float pixelsPerMeter = 4.5f;

        [Tooltip("Margem interna (em pixels) da borda do visor onde os ícones distantes ficam presos (Radar Clamping).")]
        [Min(4f)]
        public float borderClampPadding = 32f;

        [Tooltip("Tamanho (px) do ícone de Mercador/Lore quando preso na borda do minimapa.")]
        [Min(8f)]
        public float clampedIconSize = 28f;

        [Tooltip("Tamanho (px) da seta que acompanha o ícone preso na borda.")]
        [Min(4f)]
        public float clampedArrowSize = 16f;

        [Header("Salas de Lore")]
        [Tooltip("Esconde o ícone de livro da sala de Lore depois que a página dela for coletada (a sala continua azul).")]
        public bool hideLoreIconAfterCollect = true;

        [Tooltip("Se marcado, rotaciona o ícone central do jogador de acordo com a direção que ele está olhando.")]
        public bool rotatePlayerIcon = true;

        [Header("Sprites dos Ícones")]
        [Tooltip("Ícone exibido nas salas de Mercador e no Radar Clamping correspondente.")]
        public Sprite merchantIconSprite;

        [Tooltip("Ícone de livro/caderno exibido nas salas de Lore e no Radar Clamping correspondente.")]
        public Sprite loreIconSprite;

        [Tooltip("Sprite da pequena seta que acompanha os ícones presos na borda do minimapa.")]
        public Sprite clampArrowSprite;

        private readonly List<MinimapNodeView> nodeViews = new List<MinimapNodeView>();
        private readonly List<ClampedPoiMarker> clampedMarkerPool = new List<ClampedPoiMarker>();
        private float nextPlayerLookupTime = 0f;
        private Transform outlinesLayer;

        private void Awake()
        {
            if (persistAcrossScenes)
            {
                if (Instance != null && Instance != this)
                {
                    Destroy(gameObject);
                    return;
                }
                Instance = this;
                DontDestroyOnLoad(gameObject);
            }

            if (upgradeModule == null)
                upgradeModule = GetComponent<MinimapUpgradeModule>() ?? FindFirstObjectByType<MinimapUpgradeModule>();

            if (topologyScanner == null)
                topologyScanner = GetComponent<MinimapTopologyScanner>() ?? FindFirstObjectByType<MinimapTopologyScanner>();
        }

        private void OnEnable()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += HandleSceneLoaded;

            // Eventos estáticos do LoreManager: só escutamos, sem acessar LoreManager.Instance (que auto-cria o objeto).
            LoreManager.OnScriptureDiscovered += HandleScriptureCollected;
            LoreManager.OnResearcherBookDiscovered += HandleResearcherBookCollected;

            if (upgradeModule != null)
                upgradeModule.OnUpgradeStateChanged += HandleUpgradeStateChanged;

            if (topologyScanner != null)
                topologyScanner.OnTopologyRebuilt += RebuildMapViews;
        }

        private void OnDisable()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= HandleSceneLoaded;

            LoreManager.OnScriptureDiscovered -= HandleScriptureCollected;
            LoreManager.OnResearcherBookDiscovered -= HandleResearcherBookCollected;

            if (upgradeModule != null)
                upgradeModule.OnUpgradeStateChanged -= HandleUpgradeStateChanged;

            if (topologyScanner != null)
                topologyScanner.OnTopologyRebuilt -= RebuildMapViews;
        }

        private void HandleSceneLoaded(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
        {
            playerTransform = null;
            nextPlayerLookupTime = 0f;
            HideClampedMarkersFrom(0);
        }

        private void Start()
        {
            bool unlocked = upgradeModule == null || upgradeModule.IsUnlocked;
            HandleUpgradeStateChanged(unlocked);
            RebuildMapViews();
        }

        private void LateUpdate()
        {
            bool unlocked = upgradeModule == null || upgradeModule.IsUnlocked;
            if (!unlocked) return;

            if (playerTransform == null && Time.unscaledTime >= nextPlayerLookupTime)
            {
                nextPlayerLookupTime = Time.unscaledTime + 0.5f;
                TryFindPlayerTransform();
            }

            if (playerTransform == null) return;

            Vector3 playerPos = playerTransform.position;
            Vector2 playerXZ = new Vector2(playerPos.x, playerPos.z);

            // Deslocamento inverso do mapa: Offset = -PlayerPos * Scale
            if (mapContentContainer != null)
            {
                mapContentContainer.anchoredPosition = -playerXZ * pixelsPerMeter;
            }

            // Rotaciona o ícone central do astronauta conforme sua orientação no plano XZ
            if (playerCenterIcon != null && rotatePlayerIcon)
            {
                playerCenterIcon.localRotation = Quaternion.Euler(0f, 0f, -playerTransform.eulerAngles.y);
            }

            // Atualiza descoberta de salas e Névoa de Guerra
            if (topologyScanner != null && topologyScanner.UpdateDiscovery(playerPos))
            {
                RefreshAllNodeViews();
            }

            // Atualiza Radar Clamping nas bordas para Pontos de Interesse descobertos (Mercador e Lore)
            UpdateClampedBorderIcons(playerXZ);
        }

        /// <summary>
        /// Reconstrói os elementos visuais de todas as salas e corredores a partir do scanner topológico.
        /// </summary>
        public void RebuildMapViews()
        {
            ClearNodeViews();

            if (topologyScanner == null) return;

            IReadOnlyList<MinimapRoomNode> nodes = topologyScanner.Nodes;
            for (int i = 0; i < nodes.Count; i++)
            {
                MinimapRoomNode node = nodes[i];
                Transform parentLayer = node.isCorridor
                    ? (corridorsLayer != null ? corridorsLayer : mapContentContainer)
                    : (roomsLayer != null ? roomsLayer : mapContentContainer);

                if (parentLayer == null) continue;

                GameObject viewObj = new GameObject($"MapNode_{node.nodeId}_{node.roomType}");
                viewObj.transform.SetParent(parentLayer, false);

                RectTransform rect = viewObj.AddComponent<RectTransform>();
                rect.anchorMin = new Vector2(0.5f, 0.5f);
                rect.anchorMax = new Vector2(0.5f, 0.5f);
                rect.pivot = new Vector2(0.5f, 0.5f);
                rect.anchoredPosition = Vector2.zero;
                rect.sizeDelta = Vector2.zero;

                MinimapNodeView view = viewObj.AddComponent<MinimapNodeView>();
                view.Initialize(node, pixelsPerMeter, merchantIconSprite, loreIconSprite, GetOrCreateOutlinesLayer());
                nodeViews.Add(view);
            }
        }

        /// <summary>
        /// Camada criada em runtime e desenhada abaixo de todos os corredores/salas, para o contorno nunca cortar a junção das portas.
        /// </summary>
        private Transform GetOrCreateOutlinesLayer()
        {
            if (outlinesLayer != null) return outlinesLayer;
            if (mapContentContainer == null) return null;

            GameObject layerObj = new GameObject("OutlinesLayer", typeof(RectTransform));
            RectTransform layerRect = layerObj.GetComponent<RectTransform>();
            layerRect.SetParent(mapContentContainer, false);
            layerRect.anchorMin = new Vector2(0.5f, 0.5f);
            layerRect.anchorMax = new Vector2(0.5f, 0.5f);
            layerRect.pivot = new Vector2(0.5f, 0.5f);
            layerRect.anchoredPosition = Vector2.zero;
            layerRect.sizeDelta = Vector2.zero;
            layerRect.SetAsFirstSibling();

            outlinesLayer = layerRect;
            return outlinesLayer;
        }

        private void RefreshAllNodeViews()
        {
            for (int i = 0; i < nodeViews.Count; i++)
            {
                if (nodeViews[i] != null)
                {
                    nodeViews[i].RefreshVisualState();
                }
            }
        }

        private void UpdateClampedBorderIcons(Vector2 playerXZ)
        {
            if (topologyScanner == null || viewportRect == null || clampedBorderIconsLayer == null)
            {
                HideClampedMarkersFrom(0);
                return;
            }

            Rect vpRect = viewportRect.rect;
            Vector2 halfSize = new Vector2(
                (vpRect.width * 0.5f) - borderClampPadding,
                (vpRect.height * 0.5f) - borderClampPadding);

            IReadOnlyList<MinimapRoomNode> nodes = topologyScanner.Nodes;
            int activeClampedCount = 0;

            for (int i = 0; i < nodes.Count; i++)
            {
                MinimapRoomNode node = nodes[i];
                if (!node.IsDiscovered) continue;
                if (node.roomType != MinimapRoomType.Merchant && node.roomType != MinimapRoomType.Lore) continue;
                if (node.roomType == MinimapRoomType.Lore && hideLoreIconAfterCollect && node.IsLoreCollected) continue;

                Vector2 poiXZ = new Vector2(node.worldCenter.x, node.worldCenter.z);
                Vector2 relativePixels = (poiXZ - playerXZ) * pixelsPerMeter;

                if (MinimapRadarClamping.TryClampToViewportBorder(
                    relativePixels,
                    halfSize,
                    out Vector2 clampedPos,
                    out float angleDeg))
                {
                    ClampedPoiMarker marker = GetOrCreateClampedMarker(activeClampedCount);
                    activeClampedCount++;

                    if (!marker.root.activeSelf) marker.root.SetActive(true);
                    marker.rootRect.anchoredPosition = clampedPos;

                    if (marker.iconImage != null)
                    {
                        marker.iconImage.sprite = node.roomType == MinimapRoomType.Merchant
                            ? merchantIconSprite
                            : loreIconSprite;
                        // Ícones desenhados já são coloridos: sem tinta para não escurecer a arte.
                        // A seta continua colorida (vermelho = Mercador, azul = Lore).
                        marker.iconImage.color = Color.white;
                    }

                    if (marker.arrowPivot != null)
                    {
                        marker.arrowPivot.localRotation = Quaternion.Euler(0f, 0f, angleDeg);
                    }

                    if (marker.arrowImage != null)
                    {
                        marker.arrowImage.color = node.roomType == MinimapRoomType.Merchant
                            ? new Color(1f, 0.25f, 0.28f, 1f)
                            : new Color(0.25f, 0.65f, 1f, 1f);
                    }
                }
            }

            HideClampedMarkersFrom(activeClampedCount);
        }

        private ClampedPoiMarker GetOrCreateClampedMarker(int index)
        {
            while (clampedMarkerPool.Count <= index)
            {
                GameObject root = new GameObject($"ClampedPOI_{clampedMarkerPool.Count + 1}");
                root.transform.SetParent(clampedBorderIconsLayer, false);

                RectTransform rootRect = root.AddComponent<RectTransform>();
                rootRect.anchorMin = new Vector2(0.5f, 0.5f);
                rootRect.anchorMax = new Vector2(0.5f, 0.5f);
                rootRect.pivot = new Vector2(0.5f, 0.5f);
                rootRect.sizeDelta = new Vector2(clampedIconSize, clampedIconSize);

                // Pivô da seta direcional apontando para o ponto fora do visor
                GameObject arrowPivotObj = new GameObject("ArrowPivot");
                arrowPivotObj.transform.SetParent(root.transform, false);
                RectTransform arrowPivotRect = arrowPivotObj.AddComponent<RectTransform>();
                arrowPivotRect.anchorMin = new Vector2(0.5f, 0.5f);
                arrowPivotRect.anchorMax = new Vector2(0.5f, 0.5f);
                // Pivô um pouco maior que o ícone: a seta fica logo além da borda do ícone
                float pivotSize = clampedIconSize + 8f;
                arrowPivotRect.sizeDelta = new Vector2(pivotSize, pivotSize);

                GameObject arrowObj = new GameObject("ArrowTip");
                arrowObj.transform.SetParent(arrowPivotObj.transform, false);
                RectTransform arrowRect = arrowObj.AddComponent<RectTransform>();
                arrowRect.anchorMin = new Vector2(0.5f, 1f);
                arrowRect.anchorMax = new Vector2(0.5f, 1f);
                arrowRect.pivot = new Vector2(0.5f, 0.5f);
                arrowRect.anchoredPosition = new Vector2(0f, 2f);
                arrowRect.sizeDelta = new Vector2(clampedArrowSize, clampedArrowSize);

                Image arrowImg = arrowObj.AddComponent<Image>();
                arrowImg.sprite = clampArrowSprite;
                arrowImg.raycastTarget = false;
                arrowImg.preserveAspect = true;

                // Ícone do Ponto de Interesse (mantido reto para leitura clara)
                GameObject iconObj = new GameObject("Icon");
                iconObj.transform.SetParent(root.transform, false);
                RectTransform iconRect = iconObj.AddComponent<RectTransform>();
                iconRect.anchorMin = Vector2.zero;
                iconRect.anchorMax = Vector2.one;
                iconRect.offsetMin = Vector2.zero;
                iconRect.offsetMax = Vector2.zero;

                Image iconImg = iconObj.AddComponent<Image>();
                iconImg.raycastTarget = false;
                iconImg.preserveAspect = true;

                root.SetActive(false);

                clampedMarkerPool.Add(new ClampedPoiMarker
                {
                    root = root,
                    rootRect = rootRect,
                    iconImage = iconImg,
                    arrowPivot = arrowPivotRect,
                    arrowImage = arrowImg
                });
            }

            return clampedMarkerPool[index];
        }

        private void HideClampedMarkersFrom(int startIndex)
        {
            for (int i = startIndex; i < clampedMarkerPool.Count; i++)
            {
                if (clampedMarkerPool[i].root != null && clampedMarkerPool[i].root.activeSelf)
                {
                    clampedMarkerPool[i].root.SetActive(false);
                }
            }
        }

        private void ClearNodeViews()
        {
            for (int i = 0; i < nodeViews.Count; i++)
            {
                if (nodeViews[i] != null)
                {
                    Destroy(nodeViews[i].gameObject);
                }
            }
            nodeViews.Clear();
        }

        private void HandleScriptureCollected(LoreScriptureData data)
        {
            MarkLoreRoomUnderPlayerCollected();
        }

        private void HandleResearcherBookCollected()
        {
            MarkLoreRoomUnderPlayerCollected();
        }

        /// <summary>
        /// A página é coletada dentro da sala, então a sala de Lore onde o jogador está é a sala da página.
        /// O estado fica no MinimapDiscoveryState, que sobrevive a reconstruções da topologia.
        /// </summary>
        private void MarkLoreRoomUnderPlayerCollected()
        {
            if (!hideLoreIconAfterCollect || topologyScanner == null || playerTransform == null) return;

            Vector3 playerPos = playerTransform.position;
            Vector2 playerXZ = new Vector2(playerPos.x, playerPos.z);
            bool changed = false;

            IReadOnlyList<MinimapRoomNode> nodes = topologyScanner.Nodes;
            for (int i = 0; i < nodes.Count; i++)
            {
                MinimapRoomNode node = nodes[i];
                if (node.roomType != MinimapRoomType.Lore || node.IsLoreCollected) continue;
                if (node.floorGrid == null || !node.floorGrid.ContainsPointXZ(playerXZ, 2)) continue;

                node.IsLoreCollected = true;
                changed = true;
            }

            if (changed) RefreshAllNodeViews();
        }

        private void HandleUpgradeStateChanged(bool isUnlocked)
        {
            if (minimapPanelRoot != null)
            {
                minimapPanelRoot.SetActive(isUnlocked);
            }
        }

        private void TryFindPlayerTransform()
        {
            GameObject tagged = GameObject.FindGameObjectWithTag("Player");
            if (tagged != null)
            {
                playerTransform = tagged.transform;
                return;
            }

            PlayerM playerMovement = FindFirstObjectByType<PlayerM>();
            if (playerMovement != null)
            {
                playerTransform = playerMovement.transform;
            }
        }
    }
}
