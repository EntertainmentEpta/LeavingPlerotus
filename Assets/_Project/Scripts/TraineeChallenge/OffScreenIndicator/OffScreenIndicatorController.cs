using System.Collections.Generic;
using UnityEngine;

namespace LeavingPlerotus.TraineeChallenge.OffScreenIndicator
{
    /// <summary>
    /// Orquestrador principal na camada de UI (Canvas).
    /// Consulta o OffScreenThreatTracker no LateUpdate, projeta as ameaças fora da tela
    /// usando OffScreenIndicatorMath e gerencia um Object Pool de marcadores sem alocação por frame.
    /// </summary>
    public class OffScreenIndicatorController : MonoBehaviour
    {
        private struct PendingIndicator
        {
            public Vector2 anchoredPosition;
            public float angleDegrees;
            public float distance;
            public int priority;
            public ThreatVisualProfile profile;
        }

        public static OffScreenIndicatorController Instance { get; private set; }

        [Header("Persistência entre Cenas")]
        [Tooltip("Mantém o indicador (Canvas, rastreador e marcadores) vivo ao sair da Base para as salas procedurais da run.")]
        public bool persistAcrossScenes = true;

        [Header("Referências Principais")]
        [Tooltip("Rastreador observador de ameaças. Se vazio, será buscado automaticamente neste objeto ou na cena.")]
        public OffScreenThreatTracker threatTracker;

        [Tooltip("Câmera usada para converter posições 3D em coordenadas de tela. Se vazio, usa Camera.main.")]
        public Camera targetCamera;

        [Tooltip("RectTransform do Canvas onde os marcadores serão desenhados. Se vazio, usa o RectTransform deste objeto.")]
        public RectTransform canvasRectTransform;

        [Tooltip("Container filho onde os marcadores do pool serão instanciados (opcional; usa este Transform se vazio).")]
        public Transform markersContainer;

        [Header("Prefab do Marcador")]
        [Tooltip("Prefab da seta indicadora contendo o componente OffScreenIndicatorItem.")]
        public OffScreenIndicatorItem markerPrefab;

        [Header("Configurações de Tela e Pool")]
        [Tooltip("Margem interna (em pixels) entre os marcadores e as 4 bordas da tela.")]
        [Min(0f)]
        public float edgeMarginPixels = 48f;

        [Tooltip("Distância máxima (em metros) para exibir marcadores de ameaças fora da tela.")]
        [Min(5f)]
        public float maxDetectionDistance = 65f;

        [Tooltip("Quantidade máxima de marcadores exibidos simultaneamente na tela (prioriza os mais perigosos/próximos).")]
        [Range(1, 30)]
        public int maxVisibleIndicators = 10;

        [Tooltip("Altura adicional (em metros) somada à posição do alvo para apontar para o centro do corpo em vez dos pés.")]
        public float targetHeightOffset = 0.8f;

        [Header("Perfis Visuais por Categoria")]
        [Tooltip("Configurações visuais (cor, escala, opacidade, pulsação e prioridade) para cada tipo de ameaça.")]
        public List<ThreatVisualProfile> visualProfiles = new List<ThreatVisualProfile>();

        private readonly List<OffScreenIndicatorItem> markerPool = new List<OffScreenIndicatorItem>(16);
        private readonly List<PendingIndicator> pendingList = new List<PendingIndicator>(32);
        private readonly Dictionary<ThreatCategory, ThreatVisualProfile> profileLookup = new Dictionary<ThreatCategory, ThreatVisualProfile>();
        private readonly ThreatVisualProfile fallbackProfile = new ThreatVisualProfile();

        private void Reset()
        {
            EnsureDefaultProfiles();
        }

        private void Awake()
        {
            if (persistAcrossScenes)
            {
                // Ao voltar para a Base, a cena traz um novo indicador: mantém o que já está persistente.
                if (Instance != null && Instance != this)
                {
                    Destroy(transform.root.gameObject);
                    return;
                }

                Instance = this;
                DontDestroyOnLoad(transform.root.gameObject);
            }

            if (threatTracker == null)
            {
                threatTracker = GetComponent<OffScreenThreatTracker>() ?? FindFirstObjectByType<OffScreenThreatTracker>();
            }

            if (canvasRectTransform == null)
            {
                canvasRectTransform = GetComponent<RectTransform>();
                if (canvasRectTransform == null)
                {
                    Canvas parentCanvas = GetComponentInParent<Canvas>();
                    if (parentCanvas != null) canvasRectTransform = parentCanvas.GetComponent<RectTransform>();
                }
            }

            if (markersContainer == null)
            {
                markersContainer = transform;
            }

            if (visualProfiles == null || visualProfiles.Count == 0)
            {
                EnsureDefaultProfiles();
            }

            RebuildProfileLookup();
            PrewarmPool();
        }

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
            if (Instance == this) Instance = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            // Necessário porque o projeto usa "Enter Play Mode" sem Domain Reload.
            Instance = null;
        }

        /// <summary>
        /// Ao trocar de cena, a câmera antiga foi destruída: força buscar a Camera.main da nova cena
        /// e esconde marcadores que apontavam para ameaças da cena anterior.
        /// </summary>
        private void HandleSceneLoaded(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
        {
            if (mode != UnityEngine.SceneManagement.LoadSceneMode.Single) return;

            targetCamera = null;
            HideAllMarkers();
        }

        private void LateUpdate()
        {
            if (targetCamera == null)
            {
                targetCamera = Camera.main;
            }

            if (targetCamera == null || threatTracker == null || canvasRectTransform == null || markerPrefab == null)
            {
                HideAllMarkers();
                return;
            }

            List<TrackedThreat> activeThreats = threatTracker.GetActiveThreats();
            pendingList.Clear();

            for (int i = 0; i < activeThreats.Count; i++)
            {
                TrackedThreat threat = activeThreats[i];
                if (threat.targetTransform == null) continue;

                // Projéteis já nascem na altura do disparo; inimigos recebem offset vertical para o tronco
                float yOffset = (threat.category == ThreatCategory.EnemyProjectile || threat.category == ThreatCategory.HomingHazard)
                    ? 0f
                    : targetHeightOffset;

                Vector3 worldPos = threat.targetTransform.position + Vector3.up * yOffset;

                if (!OffScreenIndicatorMath.TryComputeIndicator(
                    targetCamera,
                    worldPos,
                    canvasRectTransform,
                    edgeMarginPixels,
                    out Vector2 anchoredPos,
                    out float angleDeg,
                    out float distance))
                {
                    continue;
                }

                if (distance > maxDetectionDistance)
                {
                    continue;
                }

                ThreatVisualProfile profile = GetProfile(threat.category);
                pendingList.Add(new PendingIndicator
                {
                    anchoredPosition = anchoredPos,
                    angleDegrees = angleDeg,
                    distance = distance,
                    priority = profile.priority,
                    profile = profile
                });
            }

            // Ordena por maior prioridade e, em empate, pela menor distância até a câmera
            pendingList.Sort(ComparePendingIndicators);

            int activeCount = Mathf.Min(pendingList.Count, maxVisibleIndicators);
            EnsurePoolCapacity(activeCount);

            for (int i = 0; i < activeCount; i++)
            {
                PendingIndicator data = pendingList[i];
                OffScreenIndicatorItem item = markerPool[i];
                if (!item.gameObject.activeSelf)
                {
                    item.gameObject.SetActive(true);
                }

                item.UpdateVisualState(data.anchoredPosition, data.angleDegrees, data.distance, data.profile);
            }

            // Desativa os marcadores excedentes no pool
            for (int i = activeCount; i < markerPool.Count; i++)
            {
                if (markerPool[i].gameObject.activeSelf)
                {
                    markerPool[i].gameObject.SetActive(false);
                }
            }
        }

        private static int ComparePendingIndicators(PendingIndicator a, PendingIndicator b)
        {
            int priorityCompare = b.priority.CompareTo(a.priority);
            if (priorityCompare != 0)
            {
                return priorityCompare;
            }

            return a.distance.CompareTo(b.distance);
        }

        private ThreatVisualProfile GetProfile(ThreatCategory category)
        {
            if (profileLookup.TryGetValue(category, out ThreatVisualProfile profile))
            {
                return profile;
            }
            return fallbackProfile;
        }

        private void RebuildProfileLookup()
        {
            profileLookup.Clear();
            for (int i = 0; i < visualProfiles.Count; i++)
            {
                ThreatVisualProfile profile = visualProfiles[i];
                if (profile != null && !profileLookup.ContainsKey(profile.category))
                {
                    profileLookup.Add(profile.category, profile);
                }
            }
        }

        private void PrewarmPool()
        {
            if (markerPrefab == null) return;
            EnsurePoolCapacity(maxVisibleIndicators);
            HideAllMarkers();
        }

        private void EnsurePoolCapacity(int requiredCount)
        {
            while (markerPool.Count < requiredCount)
            {
                OffScreenIndicatorItem instance = Instantiate(markerPrefab, markersContainer);
                instance.gameObject.name = $"OffScreenMarker_{markerPool.Count + 1}";
                instance.gameObject.SetActive(false);
                markerPool.Add(instance);
            }
        }

        private void HideAllMarkers()
        {
            for (int i = 0; i < markerPool.Count; i++)
            {
                if (markerPool[i] != null && markerPool[i].gameObject.activeSelf)
                {
                    markerPool[i].gameObject.SetActive(false);
                }
            }
        }

        /// <summary>
        /// Popula valores padrão equilibrados para todas as categorias caso ainda não tenham sido configurados no Inspector.
        /// </summary>
        public void EnsureDefaultProfiles()
        {
            visualProfiles = new List<ThreatVisualProfile>
            {
                new ThreatVisualProfile
                {
                    category = ThreatCategory.EnemyProjectile,
                    indicatorColor = new Color(1.0f, 0.22f, 0.22f, 1.0f),
                    priority = 100,
                    alertDistance = 20f,
                    minScale = 0.85f,
                    maxScale = 1.45f,
                    minAlpha = 0.65f,
                    maxAlpha = 1.0f,
                    pulseSpeed = 7.5f,
                    pulseAmplitude = 0.20f
                },
                new ThreatVisualProfile
                {
                    category = ThreatCategory.HomingHazard,
                    indicatorColor = new Color(1.0f, 0.42f, 0.12f, 1.0f),
                    priority = 90,
                    alertDistance = 22f,
                    minScale = 0.85f,
                    maxScale = 1.40f,
                    minAlpha = 0.60f,
                    maxAlpha = 1.0f,
                    pulseSpeed = 6.5f,
                    pulseAmplitude = 0.18f
                },
                new ThreatVisualProfile
                {
                    category = ThreatCategory.Boss,
                    indicatorColor = new Color(0.88f, 0.18f, 0.95f, 1.0f),
                    priority = 80,
                    alertDistance = 35f,
                    minScale = 1.0f,
                    maxScale = 1.50f,
                    minAlpha = 0.70f,
                    maxAlpha = 1.0f,
                    pulseSpeed = 4.0f,
                    pulseAmplitude = 0.14f
                },
                new ThreatVisualProfile
                {
                    category = ThreatCategory.EliteEnemy,
                    indicatorColor = new Color(1.0f, 0.75f, 0.15f, 1.0f),
                    priority = 60,
                    alertDistance = 28f,
                    minScale = 0.85f,
                    maxScale = 1.35f,
                    minAlpha = 0.55f,
                    maxAlpha = 1.0f,
                    pulseSpeed = 5.0f,
                    pulseAmplitude = 0.15f
                },
                new ThreatVisualProfile
                {
                    category = ThreatCategory.StandardEnemy,
                    indicatorColor = new Color(1.0f, 0.92f, 0.65f, 0.9f),
                    priority = 20,
                    alertDistance = 22f,
                    minScale = 0.65f,
                    maxScale = 1.05f,
                    minAlpha = 0.35f,
                    maxAlpha = 0.85f,
                    pulseSpeed = 3.0f,
                    pulseAmplitude = 0.08f
                }
            };
        }
    }
}
