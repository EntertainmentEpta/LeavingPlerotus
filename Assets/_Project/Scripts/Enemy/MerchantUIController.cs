using UnityEngine;
using UnityEngine.UI;
using TMPro;
using System.Collections;
using System.Collections.Generic;

/// <summary>
/// =================================================================================
/// CONTROLADOR DA INTERFACE DO MERCADOR E SISTEMA DO TARÔ PROIBIDO
/// =================================================================================
/// Desenvolvido por: Vicenzo (Branch: VicenzoWS)
/// 
/// Funcionalidades Principais Implementadas:
/// 1. Pool Expandido de 8 Pactos de Sangue com Seleção Aleatória de 3 Cartas por visita.
/// 2. Animação Procedural 3D de Revelação de Carta (Rotação de 0° a 90° e 90° a 0° no eixo Y com Lerp Suave).
/// 3. Troca Dinâmica do Texto da Carta no Ponto Cego da Animação (90° de Rotação).
/// 4. Efeito de Zoom (1.85x Scale) e Camera Shake (Tremor da Câmera) ao Confirmar o Pacto.
/// 5. Notificação Automática com o Sprite do Eptinho Medo (eptinhomedo) ao Realizar o Pacto.
/// 6. Suporte Completo à Confirmação/Cancelamento e Encerramento Dinâmico com a Tecla ESC.
/// =================================================================================
/// </summary>
public class MerchantUIController : MonoBehaviour
{
    [Header("Referências da UI Geral")]
    public GameObject interactionPrompt; 
    public GameObject rootPanel; // Fundo escuro / Canvas Principal
    
    [Header("Menu Principal de Seleção")]
    public GameObject mainMenuPanel; // Contém as opções do pacto
    public Button btnPactoDeSangue; // Abre as cartas de Tarô
    public Button btnCambioSangue;
    public Button btnRemocao; // Abre a lista de remoção
    public Button btnComprarArtefato;

    [Header("Painel: O Tarô Proibido")]
    public GameObject tarotCardsPanel; 
    public Button[] tarotButtons; 
    public TextMeshProUGUI[] tarotNames;
    public TextMeshProUGUI[] tarotDescriptions;
    public TextMeshProUGUI[] tarotCosts;

    public TextMeshProUGUI txtCambioCost;
    public TextMeshProUGUI txtRemocaoCost;
    public TextMeshProUGUI txtArtefatoCost;

    [Header("Painel: Cirurgia de Remoção")]
    public GameObject removalListPanel;
    public Transform removalListContent; 
    public GameObject removalItemButtonPrefab; 
    [Tooltip("Taxa fixa de Essência cobrada na Cirurgia de Remoção.")]
    public int surgeryCost = 150; 
    
    [Header("Geral")]
    public Button closeButton;

    [Header("🔊 Sons do Mercador")]
    [Tooltip("Som tocado ao passar o mouse sobre uma carta do pacto.")]
    [SerializeField] private AudioClip cardHoverClip;
    [Range(0.0f, 1.0f)]
    [SerializeField] private float cardHoverVolume = 0.7f;

    [Tooltip("Som de downgrade tocado ao aceitar o Pacto de Sangue.")]
    [SerializeField] private AudioClip pactAcceptClip;
    [Range(0.0f, 1.0f)]
    [SerializeField] private float pactAcceptVolume = 1.0f;
    private AudioSource audioSource;

    [Header("Câmera do Pacto (Ajustes em Tempo Real)")]
    public bool enablePactCamera = true;
    public Vector3 cameraOffset = new Vector3(0f, 0.35f, 2.2f);
    public float cameraLookAtHeight = 2.0f;
    public float cameraFOV = 52f;

    [HideInInspector]
    public PlayerHealth playerHealth;
    private InfusionManager infusionManager;
    private PlayerEssence playerEssence;
    private PlayerInventory playerInventory;

    private bool hasMadePact = false;
    public bool HasMadePactInRun
    {
        get
        {
            if (RunManager.instance != null && RunManager.instance.hasCompletedPactThisRun) return true;
            if (playerHealth != null && playerHealth.hasPactCorrupted) return true;
            return hasMadePact;
        }
        private set
        {
            hasMadePact = value;
            if (RunManager.instance != null && value)
            {
                RunManager.instance.hasCompletedPactThisRun = true;
            }
        }
    }

    // Estado de Animação e Revelação da Carta 3D
    private bool isRevealingPactCard = false;
    private int pendingPactIndex = -1;
    private int pendingHealthCost = 0;
    private Vector2[] originalCardPositions = new Vector2[3];
    private Vector3[] originalCardScales = new Vector3[3];
    private int lastDialogueRoomNumber = -999;

    public void ResetPactState()
    {
        HasMadePactInRun = false;
        hasMadePact = false;
        if (RunManager.instance != null)
        {
            RunManager.instance.hasCompletedPactThisRun = false;
            RunManager.instance.hasSpawnedMerchantThisRun = false;
        }
        isRevealingPactCard = false;
        pendingPactIndex = -1;
    }

    private void OnPactCompleted()
    {
        HasMadePactInRun = true;
        hasMadePact = true;
        if (RunManager.instance != null)
        {
            RunManager.instance.hasCompletedPactThisRun = true;
            RunManager.instance.hasSpawnedMerchantThisRun = true;
        }

        if (QuestManager.Instance != null)
        {
            QuestManager.Instance.AdvanceQuest(QuestType.Interact, "merchant_pact", 1);
            QuestManager.Instance.AdvanceQuest(QuestType.Interact, "merchant_interact", 1);
        }

        if (playerHealth != null)
        {
            playerHealth.SetPactCorrupted(true);
        }

        if (merchantTransform != null)
        {
            Merchant m = merchantTransform.GetComponent<Merchant>() ?? merchantTransform.GetComponentInParent<Merchant>();
            if (m != null)
            {
                m.VanishAfterPact();
            }
            else
            {
                merchantTransform.gameObject.SetActive(false);
            }
        }

        ClosePanel();
    }

    private Camera pactCamera; 
    private GameObject pactCameraObj;
    private Camera cachedMainCamera;
    private bool isDynamicPactCamera = false;
    private Transform merchantTransform;

    [System.Serializable]
    public class PactData
    {
        public string name;
        public string description;
        public float healthCostPercent;
    }

    // Pool de 8 Maldições do Tarô Proibido
    private PactData[] pactPool = new PactData[]
    {
        new PactData {
            name = "A GANÂNCIA",
            description = "<color=#00ff99>✦ Sorte Extrema: Aumenta muito a chance de drop de itens (Tiers 1 a 4) e +100% Essência.</color>\n<color=#ff4455>✖ Você sofre 50% a mais de dano.</color>",
            healthCostPercent = 0.20f
        },
        new PactData {
            name = "O FRENESI",
            description = "<color=#00ff99>✦ Vel. Movimento +20% e Ataque +40%.</color>\n<color=#ff4455>✖ Armadura reduzida a ZERO (Sem Regen).</color>",
            healthCostPercent = 0.25f
        },
        new PactData {
            name = "O PARASITA",
            description = "<color=#00ff99>✦ Vampirismo (+Vida ao matar inimigos).</color>\n<color=#ff4455>✖ Dano de Necrose contínua após 5s sem matar.</color>",
            healthCostPercent = 0.30f
        },
        new PactData {
            name = "O ESPECTRO",
            description = "<color=#00ff99>✦ Chance de Esquiva (Dodge) +50%.</color>\n<color=#ff4455>✖ Seu Dano causado é reduzido em 30%.</color>",
            healthCostPercent = 0.15f
        },
        new PactData {
            name = "O SACRIFÍCIO",
            description = "<color=#00ff99>✦ Dano Base massivamente aumentado em +150%.</color>\n<color=#ff4455>✖ Bloqueia totalmente qualquer tipo de cura.</color>",
            healthCostPercent = 0.50f
        },
        new PactData {
            name = "SANGUE CRÍTICO",
            description = "<color=#00ff99>✦ 100% Chance de Crítico & +50% Dano Crítico.</color>\n<color=#ff4455>✖ Cada ataque seu consome 2 de Vida.</color>",
            healthCostPercent = 0.25f
        },
        new PactData {
            name = "O TITÃ DE CRISTAL",
            description = "<color=#00ff99>✦ +100% de Vida Máxima e Imunidade a Knockback.</color>\n<color=#ff4455>✖ Velocidade de Movimento reduzida em 35%.</color>",
            healthCostPercent = 0.30f
        },
        new PactData {
            name = "O COLAPSO TEMPORAL",
            description = "<color=#00ff99>✦ Recarga de Habilidades reduzida em 60%.</color>\n<color=#ff4455>✖ Inimigos causam +25% de dano e correm +20%.</color>",
            healthCostPercent = 0.20f
        },
        new PactData {
            name = "A SINFONIA DO CAOS",
            description = "<color=#00ff99>✦ Fartura Caótica: +20% na chance geral de drops de itens e +100% Essência.</color>\n<color=#ff4455>✖ Hostilidade Titânica: Inimigos têm +30% de chance de nascer Elite e +25% de renascer como Elite ao morrer.</color>",
            healthCostPercent = 0.25f
        }
    };

    private int[] currentDisplayedPactIndices = new int[3];

    public static bool HasInstance => _instance != null && _instance.gameObject != null;

    private static MerchantUIController _instance;
    public static MerchantUIController Instance
    {
        get
        {
            if (_instance == null || _instance.gameObject == null)
            {
                // 1. Prioridade Máxima: Busca na hierarquia da cena atual (mesmo inativo)
                _instance = FindFirstObjectByType<MerchantUIController>(FindObjectsInactive.Include);

                // 2. Se a cena não tiver o canvas na hierarquia, instancia o prefab oficial de Resources
                if (_instance == null)
                {
                    GameObject prefab = Resources.Load<GameObject>("MerchantCanvas");
                    if (prefab != null)
                    {
                        GameObject go = Instantiate(prefab);
                        go.name = "MerchantCanvas";
                        _instance = go.GetComponent<MerchantUIController>();
                        if (_instance == null) _instance = go.AddComponent<MerchantUIController>();
                        Debug.Log("🧙 [MerchantUIController] Canvas oficial do Mercador instanciado automaticamente a partir de Resources!");
                    }
                    else
                    {
                        Debug.LogError("🚨 [MerchantUIController] ERRO: Prefab oficial 'MerchantCanvas' não encontrado na pasta Resources!");
                    }
                }
            }
            return _instance;
        }
        private set { _instance = value; }
    }

    void Awake()
    {
        if (_instance == null || _instance.gameObject == null)
        {
            _instance = this;
        }
        if (closeButton != null) closeButton.onClick.AddListener(OnCloseButtonClicked);
        
        if (btnPactoDeSangue != null) btnPactoDeSangue.onClick.AddListener(ShowTarotCards);
        if (btnCambioSangue != null) btnCambioSangue.onClick.AddListener(OnCambioSangueClicked);
        if (btnRemocao != null) btnRemocao.onClick.AddListener(ShowRemovalList);
        if (btnComprarArtefato != null) btnComprarArtefato.onClick.AddListener(OnComprarArtefatoClicked);

        EnsurePanelReferences();

        // AudioSource para SFX do Mercador (cria automaticamente se não existir)
        audioSource = GetComponent<AudioSource>();
        if (audioSource == null) audioSource = GetComponentInChildren<AudioSource>(true);
        if (audioSource == null) audioSource = gameObject.AddComponent<AudioSource>();

        if (interactionPrompt != null) interactionPrompt.SetActive(false);
        if (rootPanel != null) rootPanel.SetActive(false);
        if (mainMenuPanel != null) mainMenuPanel.SetActive(false);
        if (removalListPanel != null) removalListPanel.SetActive(false);
        if (tarotCardsPanel != null) tarotCardsPanel.SetActive(false);
        
        SetupRightSideText();
        SetupSurgeryLayout();
        SkinTraineeCards();
    }

    /// <summary>[Desafio Trainee] Lado direito: artes das cartas Cirurgia / Blood Exchange / Artefato.
    /// O lado esquerdo (Pacto de Sangue) NÃO é alterado, conforme o desafio.</summary>
    private void SkinTraineeCards()
    {
        SkinCard(btnRemocao, "Mercador/Cirurgia", txtRemocaoCost);
        SkinCard(btnCambioSangue, "Mercador/BloodExchange", txtCambioCost);
        SkinCard(btnComprarArtefato, "Mercador/Artefato", txtArtefatoCost);
        if (removalListPanel != null)
        {
            var img = removalListPanel.GetComponent<Image>();
            if (img != null) TraineeUI.Skin(img, "Infusao/InventarioBancada", true, 22f);
            TraineeUI.Ensure<UIPopIn>(removalListPanel);
        }
    }

    private static void SkinCard(Button b, string key, TextMeshProUGUI keepText)
    {
        if (b == null) return;
        var img = b.targetGraphic as Image ?? b.GetComponent<Image>();
        if (!TraineeUI.Skin(img, key)) return;
        img.type = Image.Type.Simple;
        // O título já está na arte: esconde rótulos duplicados, mantendo o custo
        foreach (var t in b.GetComponentsInChildren<TextMeshProUGUI>(true))
            if (t != keepText) t.enabled = false;
        if (keepText != null && keepText.transform.IsChildOf(b.transform))
        {
            var rt = keepText.rectTransform;
            rt.anchorMin = new Vector2(0f, 0f); rt.anchorMax = new Vector2(1f, 0.32f);
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            keepText.alignment = TextAlignmentOptions.Center;
            keepText.enableAutoSizing = true; keepText.fontSizeMin = 10; keepText.fontSizeMax = 22;
        }
    }

    void OnDestroy()
    {
        if (_instance == this)
        {
            _instance = null;
        }
    }

    /// <summary>
    /// Formata proceduralmente a UI da Cirurgia (sem depender do Prefab):
    /// Content com GridLayoutGroup (células 80x80) + ContentSizeFitter vertical (scroll correto)
    /// e janela do Scroll View com tamanho amplo e legível. Idempotente (seguro chamar várias vezes).
    /// </summary>
    private void SetupSurgeryLayout()
    {
        EnsurePanelReferences();
        if (removalListContent == null) return;

        RectTransform contentRt = removalListContent as RectTransform;
        if (contentRt == null) return;

        // Remove LayoutGroups conflitantes (ex: VerticalLayoutGroup do Prefab). LayoutGroup não permite duplicatas.
        LayoutGroup[] existingGroups = removalListContent.GetComponents<LayoutGroup>();
        foreach (LayoutGroup lg in existingGroups)
        {
            if (lg != null && !(lg is GridLayoutGroup))
                DestroyImmediate(lg);
        }

        // Content ancorado no topo e esticado na horizontal, para crescer para baixo
        contentRt.anchorMin = new Vector2(0f, 1f);
        contentRt.anchorMax = new Vector2(1f, 1f);
        contentRt.pivot = new Vector2(0.5f, 1f);
        contentRt.anchoredPosition = Vector2.zero;

        GridLayoutGroup grid = removalListContent.GetComponent<GridLayoutGroup>();
        if (grid == null) grid = removalListContent.gameObject.AddComponent<GridLayoutGroup>();
        if (grid != null)
        {
            grid.cellSize = new Vector2(80f, 80f);
            grid.spacing = new Vector2(15f, 15f);
            grid.childAlignment = TextAnchor.UpperLeft;
            grid.startCorner = GridLayoutGroup.Corner.UpperLeft;
            grid.startAxis = GridLayoutGroup.Axis.Horizontal;
            grid.constraint = GridLayoutGroup.Constraint.Flexible;
            grid.padding = new RectOffset(15, 15, 15, 15);
        }

        ContentSizeFitter fitter = removalListContent.GetComponent<ContentSizeFitter>();
        if (fitter == null) fitter = removalListContent.gameObject.AddComponent<ContentSizeFitter>();
        if (fitter != null)
        {
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.MinSize;
        }

        // Janela "mãe" (Scroll View): tamanho amplo e centralizado.
        // Usa-se o RectTransform do ScrollRect (e não o painel RemovalList, que é full-screen com âncoras esticadas).
        ScrollRect scrollRect = removalListPanel != null
            ? removalListPanel.GetComponentInChildren<ScrollRect>(true)
            : removalListContent.GetComponentInParent<ScrollRect>(true);
        if (scrollRect != null)
        {
            RectTransform windowRt = scrollRect.GetComponent<RectTransform>();
            if (windowRt != null)
            {
                windowRt.anchorMin = new Vector2(0.5f, 0.5f);
                windowRt.anchorMax = new Vector2(0.5f, 0.5f);
                windowRt.pivot = new Vector2(0.5f, 0.5f);
                windowRt.anchoredPosition = Vector2.zero;
                windowRt.sizeDelta = new Vector2(500f, 400f);
            }

            scrollRect.horizontal = false;
            scrollRect.vertical = true;
            scrollRect.movementType = ScrollRect.MovementType.Clamped;
            scrollRect.scrollSensitivity = 25f;
            if (scrollRect.content != contentRt) scrollRect.content = contentRt;
        }
    }

    private void EnsurePanelReferences()
    {
        if (rootPanel == null)
        {
            Transform canvasChild = transform.Find("Canvas");
            if (canvasChild != null) rootPanel = canvasChild.gameObject;
            
            if (rootPanel == null)
            {
                foreach (Transform t in transform)
                {
                    if (t.name.ToLower().Contains("panel") || t.name.ToLower().Contains("canvas") || t.name.ToLower().Contains("root"))
                    {
                        rootPanel = t.gameObject;
                        break;
                    }
                }
            }
            if (rootPanel == null && transform.childCount > 0) rootPanel = transform.GetChild(0).gameObject;
        }

        Transform searchRoot = (rootPanel != null) ? rootPanel.transform : transform;

        if (mainMenuPanel == null)
        {
            foreach (Transform t in searchRoot.GetComponentsInChildren<Transform>(true))
            {
                if (t.name.ToLower().Contains("mainmenu") || t.name.ToLower().Contains("menu") || t.name.ToLower().Contains("principal"))
                {
                    mainMenuPanel = t.gameObject;
                    break;
                }
            }
        }

        if (tarotCardsPanel == null)
        {
            foreach (Transform t in searchRoot.GetComponentsInChildren<Transform>(true))
            {
                if (t.name.ToLower().Contains("tarot") || t.name.ToLower().Contains("pacto") || t.name.ToLower().Contains("card"))
                {
                    tarotCardsPanel = t.gameObject;
                    break;
                }
            }
        }

        if (removalListPanel == null)
        {
            foreach (Transform t in searchRoot.GetComponentsInChildren<Transform>(true))
            {
                if (t.name.ToLower().Contains("removal") || t.name.ToLower().Contains("remocao") || t.name.ToLower().Contains("cirurgia"))
                {
                    removalListPanel = t.gameObject;
                    break;
                }
            }
        }

        if (removalListContent == null && removalListPanel != null)
        {
            ScrollRect sr = removalListPanel.GetComponentInChildren<ScrollRect>(true);
            if (sr != null && sr.content != null)
            {
                removalListContent = sr.content;
            }
            else
            {
                foreach (Transform t in removalListPanel.GetComponentsInChildren<Transform>(true))
                {
                    if (t.name.Equals("Content", System.StringComparison.OrdinalIgnoreCase))
                    {
                        removalListContent = t;
                        break;
                    }
                }
            }
        }
    }

    public void ConnectPlayer(PlayerHealth player)
    {
        playerHealth = player;
        if (player != null)
        {
            infusionManager = player.GetComponent<InfusionManager>();
            playerEssence = player.GetComponent<PlayerEssence>();
            playerInventory = player.GetComponent<PlayerInventory>();
        }
    }

    public void ShowTarotCards()
    {
        if (HasMadePactInRun)
        {
            EptinhoPopupController.instancia?.MostrarPopupAviso("Você já fez um Pacto de Sangue nesta run!");
            return;
        }

        if (mainMenuPanel != null) mainMenuPanel.SetActive(false);
        if (tarotCardsPanel != null) tarotCardsPanel.SetActive(true);

        GenerateRandom3Pacts();
    }

    private void GenerateRandom3Pacts()
    {
        List<int> pool = new List<int>();
        for (int i = 0; i < pactPool.Length; i++) pool.Add(i);

        for (int i = 0; i < 3; i++)
        {
            int r = Random.Range(0, pool.Count);
            currentDisplayedPactIndices[i] = pool[r];
            pool.RemoveAt(r);
        }

        SetupTarotButtons();
    }

    void SetupTarotButtons()
    {
        if (tarotCardsPanel != null)
        {
            Button[] foundButtons = tarotCardsPanel.GetComponentsInChildren<Button>(true);
            if (foundButtons != null && foundButtons.Length > 0)
            {
                tarotButtons = foundButtons;
            }
        }

        if (tarotButtons == null || tarotButtons.Length == 0) return;

        isRevealingPactCard = false;
        pendingPactIndex = -1;

        // Ativa EXATAMENTE 3 cartões no painel e oculta os demais (ex: se havia 4 no prefab)
        for (int i = 0; i < tarotButtons.Length; i++)
        {
            if (tarotButtons[i] != null)
            {
                tarotButtons[i].gameObject.SetActive(i < 3);
                tarotButtons[i].interactable = true;
            }
        }

        for (int i = 0; i < 3; i++)
        {
            if (i >= tarotButtons.Length) break;
            Button btn = tarotButtons[i];
            if (btn == null) continue;

            RectTransform btnRect = btn.GetComponent<RectTransform>();
            if (btnRect != null)
            {
                btnRect.localEulerAngles = Vector3.zero;
                btnRect.localScale = Vector3.one;
            }

            MerchantCardHover hover = btn.GetComponent<MerchantCardHover>();
            if (hover != null)
            {
                hover.enabled = true;
                hover.ResetToNormal();
            }

            int pactIndex = currentDisplayedPactIndices[i];
            PactData pact = pactPool[pactIndex];

            TextMeshProUGUI nameTxt = null;
            TextMeshProUGUI descTxt = null;
            TextMeshProUGUI costTxt = null;

            // Busca os elementos de texto do cartão
            TextMeshProUGUI[] childTexts = btn.GetComponentsInChildren<TextMeshProUGUI>(true);
            foreach (var t in childTexts)
            {
                string objName = t.gameObject.name.ToLower();
                if (nameTxt == null && (objName.Contains("name") || objName.Contains("nome") || objName.Contains("title") || objName.Contains("titulo")))
                    nameTxt = t;
                else if (descTxt == null && (objName.Contains("desc") || objName.Contains("info") || objName.Contains("text")))
                    descTxt = t;
                else if (costTxt == null && (objName.Contains("cost") || objName.Contains("custo") || objName.Contains("price") || objName.Contains("vida")))
                    costTxt = t;
            }

            if (childTexts.Length > 0 && nameTxt == null) nameTxt = childTexts[0];
            if (childTexts.Length > 1 && descTxt == null) descTxt = (childTexts[1] != nameTxt) ? childTexts[1] : (childTexts.Length > 2 ? childTexts[2] : null);
            if (childTexts.Length > 2 && costTxt == null) costTxt = (childTexts[2] != nameTxt && childTexts[2] != descTxt) ? childTexts[2] : null;

            // Apenas o TÍTULO ACIMA da carta; NENHUMA informação dentro da carta em si!
            if (nameTxt != null)
            {
                nameTxt.gameObject.SetActive(true);
                nameTxt.text = $"<color=#ffd700><b>✦ {pact.name.ToUpper()} ✦</b></color>";
            }
            
            // Oculta textos internos da carta para manter a arte interna totalmente limpa
            if (descTxt != null) descTxt.gameObject.SetActive(false);
            if (costTxt != null) costTxt.gameObject.SetActive(false);

            ApplyCardTextVerticalLayout(nameTxt, descTxt, costTxt);

            int cardSlot = i;
            btn.onClick.RemoveAllListeners();
            btn.onClick.AddListener(() => OnTarotCardClicked(cardSlot));

            if (btn.GetComponent<MerchantCardHover>() == null)
                btn.gameObject.AddComponent<MerchantCardHover>();

            // Injeta o som de hover configurado no MerchantUIController para cada carta
            MerchantCardHover hoverComp = btn.GetComponent<MerchantCardHover>();
            if (hoverComp != null && cardHoverClip != null)
                hoverComp.SetHoverAudio(cardHoverClip, cardHoverVolume, audioSource);
        }
    }

    private void ApplyCardTextVerticalLayout(TextMeshProUGUI nameTxt, TextMeshProUGUI descTxt, TextMeshProUGUI costTxt)
    {
        if (nameTxt != null)
        {
            RectTransform rt = nameTxt.rectTransform;
            // Posiciona o título ACIMA da borda superior da carta (anchor Y > 1.0)
            rt.anchorMin = new Vector2(-0.2f, 1.05f);
            rt.anchorMax = new Vector2(1.2f, 1.30f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            rt.pivot = new Vector2(0.5f, 0.5f);
            nameTxt.alignment = TextAlignmentOptions.Center;
            nameTxt.enableWordWrapping = false;
            nameTxt.overflowMode = TextOverflowModes.Overflow;
            nameTxt.enableAutoSizing = true;
            nameTxt.fontSizeMin = 18;
            nameTxt.fontSizeMax = 28;
        }

        // Garante que descTxt e costTxt permaneçam ocultos dentro da carta
        if (descTxt != null) descTxt.gameObject.SetActive(false);
        if (costTxt != null) costTxt.gameObject.SetActive(false);
    }
    

    void SetupRightSideText()
    {
        if (txtCambioCost != null) txtCambioCost.text = "<color=#ff3344>-15% Vida Máxima</color>\n<color=#ffcc00>+300 Essências</color>";
        if (txtRemocaoCost != null) txtRemocaoCost.text = $"<color=#88ccff>Remove 1 Infusão</color>\n<color=#ffcc00>-{surgeryCost} Essências</color>";
        if (txtArtefatoCost != null) txtArtefatoCost.text = "<color=#ffaa00>Artefato Tier Alto</color>\n<color=#ffcc00>-600 Essências</color>";
    }

    private void AddHoverEffectToButtons()
    {
        Button[] allButtons = GetComponentsInChildren<Button>(true);
        foreach (Button b in allButtons)
        {
            if (b != null && b.GetComponent<MerchantCardHover>() == null)
            {
                b.gameObject.AddComponent<MerchantCardHover>();
            }
        }
    }

    void Update()
    {
        if (IsUiOpen())
        {
            // Garante cursor visível e livre enquanto qualquer menu do Mercador estiver aberto!
            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;

            if (enablePactCamera && merchantTransform != null)
            {
                SetupPactCamera();
            }

            // Tecla ESC para sair ou confirmar carta revelada
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                OnCloseButtonClicked();
            }
        }
    }

    private void OnCloseButtonClicked()
    {
        if (isRevealingPactCard)
        {
            ConfirmRevealedPactAndClose();
        }
        else if (removalListPanel != null && removalListPanel.activeSelf)
        {
            removalListPanel.SetActive(false);
            if (mainMenuPanel != null) mainMenuPanel.SetActive(true);
            else ClosePanel();
        }
        else
        {
            ClosePanel();
        }
    }

    private void ConfirmRevealedPactAndClose()
    {
        if (!isRevealingPactCard) return;

        isRevealingPactCard = false;
        if (pendingPactIndex >= 0)
        {
            // SFX de downgrade ao aceitar o pacto
            if (pactAcceptClip != null)
            {
                GameObject tempAudio = new GameObject("TempPactAudio");
                AudioSource aSource = tempAudio.AddComponent<AudioSource>();
                aSource.clip = pactAcceptClip;
                aSource.volume = pactAcceptVolume;
                aSource.spatialBlend = 0f; // Som 2D
                aSource.Play();
                Destroy(tempAudio, pactAcceptClip.length + 0.1f);
            }

            ApplyTarotEffect(pendingPactIndex, pendingHealthCost);
            OnPactCompleted();
        }
        else
        {
            ClosePanel();
        }
    }

    public void ShowPrompt(bool show)
    {
        if (interactionPrompt != null && !hasMadePact)
            interactionPrompt.SetActive(show);
    }

    public bool IsUiOpen()
    {
        if (!gameObject.activeInHierarchy) return false;
        if (rootPanel != null && !rootPanel.activeInHierarchy) return false;
        return (rootPanel != null && rootPanel.activeSelf) || (mainMenuPanel != null && mainMenuPanel.activeSelf) || (tarotCardsPanel != null && tarotCardsPanel.activeSelf);
    }

    public void OpenPanel(Transform merchantPos = null)
    {
        merchantTransform = merchantPos;

        gameObject.SetActive(true);

        if (QuestManager.Instance != null)
        {
            QuestManager.Instance.AdvanceQuest(QuestType.Interact, "merchant_interact", 1);
        }

        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;

        if (playerHealth == null)
        {
            PlayerHealth p = Object.FindFirstObjectByType<PlayerHealth>();
            if (p != null) ConnectPlayer(p);
        }

        EnsurePanelReferences();

        Canvas c = GetComponent<Canvas>();
        if (c == null) c = GetComponentInChildren<Canvas>(true);
        if (c != null)
        {
            c.enabled = true;
            c.sortingOrder = 999;
        }

        if (rootPanel != null) rootPanel.SetActive(true);
        if (mainMenuPanel != null) mainMenuPanel.SetActive(true);
        if (tarotCardsPanel != null) tarotCardsPanel.SetActive(false);
        if (removalListPanel != null) removalListPanel.SetActive(false);

        if (btnPactoDeSangue != null)
        {
            btnPactoDeSangue.interactable = !HasMadePactInRun;
        }

        AddHoverEffectToButtons();

        if (enablePactCamera)
        {
            SetupPactCamera();
        }

        Time.timeScale = 0f;
        ShowPrompt(false);

        // Dispara o diálogo progressivo dos 20 encontros com o Mercador e a revelação do segredo (1x por sala)
        int currentRoom = (RunManager.instance != null) ? RunManager.instance.currentRoomNumber : -1;
        if (lastDialogueRoomNumber != currentRoom || currentRoom == -1)
        {
            lastDialogueRoomNumber = currentRoom;
            MerchantEncounterDialogueSystem.CheckAndTriggerEncounterDialogue();
        }

        Debug.Log("[MERCHANT UI] Painel do Pacto de Sangue aberto com sucesso.");
    }

    private void SetupPactCamera()
    {
        if (!enablePactCamera) return;

        if (cachedMainCamera == null)
        {
            cachedMainCamera = Camera.main;
        }

        pactCamera = null;
        if (merchantTransform != null)
        {
            pactCamera = merchantTransform.GetComponentInChildren<Camera>(true);
        }

        if (pactCamera == null)
        {
            GameObject camObj = GameObject.Find("MerchantCamera");
            if (camObj != null) pactCamera = camObj.GetComponent<Camera>();
        }

        if (pactCamera == null)
        {
            Camera[] allCams = Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (Camera c in allCams)
            {
                if (c.gameObject != null && c.gameObject.name.ToLower().Contains("merchant"))
                {
                    pactCamera = c;
                    break;
                }
            }
        }

        if (pactCamera == null)
        {
            Debug.LogWarning("[MerchantUIController] MerchantCamera não foi encontrada no prefab ou cena.");
            return;
        }

        pactCameraObj = pactCamera.gameObject;

        if (cachedMainCamera != null && cachedMainCamera != pactCamera)
        {
            cachedMainCamera.enabled = false;
        }

        pactCamera.depth = 100;
        pactCameraObj.SetActive(true);
        pactCamera.enabled = true;

        Canvas cComp = GetComponent<Canvas>();
        if (cComp == null) cComp = GetComponentInChildren<Canvas>(true);
        if (cComp != null && cComp.renderMode == RenderMode.ScreenSpaceCamera)
        {
            cComp.worldCamera = pactCamera;
        }
    }

    // ============================================
    // SERVIÇO 1: O Tarô Proibido & Animação 3D de Virada (Card Flip)
    // ============================================
    public void OnTarotCardClicked(int cardSlot)
    {
        if (isRevealingPactCard)
        {
            ConfirmRevealedPactAndClose();
            return;
        }
        if (HasMadePactInRun)
        {
            EptinhoPopupController.instancia?.MostrarPopupAviso("Você já fez um Pacto de Sangue nesta run!");
            return;
        }
        if (playerHealth == null) return;
        if (cardSlot < 0 || cardSlot >= currentDisplayedPactIndices.Length) return;

        int pactIndex = currentDisplayedPactIndices[cardSlot];
        PactData pact = pactPool[pactIndex];

        float percentCost = pact.healthCostPercent;
        int healthCost = Mathf.RoundToInt(playerHealth.maxHealth * percentCost);

        if (playerHealth.currentHealth - healthCost >= 1)
        {
            // Inicia a Animação Cinemática de Virada de Carta 3D e Camera Shake!
            StartCoroutine(AnimateCardFlipSequence(cardSlot, pactIndex, healthCost));
        }
        else
        {
            Debug.LogWarning("[Mercador] Sangue insuficiente para este sacrifício!");
        }
    }

    /// <summary>
    /// Coroutine da Animação 3D:
    /// 1. Dispara um tremor rápido e sutil na Câmera 3D.
    /// 2. Esconde os outros 2 cartões.
    /// 3. Destaca e move o cartão escolhido para o centro da tela, aumentando a escala (1.85x).
    /// 4. Gira a carta 3D no eixo Y (0° ➔ 90°). No ponto cego de 90°, revela o verso com a maldição completa!
    /// 5. Termina a virada 3D (90° ➔ 0°) e dispara a fala assustada do Eptinho: "O que você fez?!"
    /// </summary>
    private IEnumerator AnimateCardFlipSequence(int cardSlot, int pactIndex, int healthCost)
    {
        isRevealingPactCard = true;
        pendingPactIndex = pactIndex;
        pendingHealthCost = healthCost;

        PactData pact = pactPool[pactIndex];

        // Desativa a interatividade dos botões para evitar duplo clique
        foreach (Button b in tarotButtons)
        {
            if (b != null) b.interactable = false;
        }

        // 1. CAMERA SHAKE RÁPIDO E SUTIL (Impacto seco sem tremer demais)
        StartCoroutine(CameraShakeRoutine(0.15f, 0.06f));

        // 2. Oculta os outros 2 cartões
        for (int i = 0; i < tarotButtons.Length; i++)
        {
            if (i < 3 && i != cardSlot && tarotButtons[i] != null)
            {
                tarotButtons[i].gameObject.SetActive(false);
            }
        }

        Button chosenBtn = tarotButtons[cardSlot];
        chosenBtn.transform.SetAsLastSibling(); // Coloca no topo da hierarquia visual
        
        // Desativa o MerchantCardHover para que a animação não dispute a posição no Update()
        MerchantCardHover hoverScript = chosenBtn.GetComponent<MerchantCardHover>();
        if (hoverScript != null) hoverScript.enabled = false;

        LayoutElement le = chosenBtn.GetComponent<LayoutElement>();
        if (le == null) le = chosenBtn.gameObject.AddComponent<LayoutElement>();
        le.ignoreLayout = true; // Libera do LayoutGroup para poder crescer livremente no centro

        RectTransform cardRect = chosenBtn.GetComponent<RectTransform>();

        Vector2 startPos = cardRect.anchoredPosition;
        Vector3 startScale = cardRect.localScale;
        Vector2 startSize = cardRect.sizeDelta;

        Vector2 centerPos = Vector2.zero;
        Vector3 targetScale = new Vector3(1.85f, 1.85f, 1.85f);
        Vector2 targetSize = new Vector2(340f, 520f);

        float duration = 0.25f;
        float elapsed = 0f;

        // FASE 1: Move para o centro da tela, expande o tamanho e gira 3D até 90° (perfil da carta)
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float smoothT = t * t * (3f - 2f * t);

            cardRect.anchoredPosition = Vector2.Lerp(startPos, centerPos, smoothT);
            cardRect.localScale = Vector3.Lerp(startScale, targetScale, smoothT);
            cardRect.sizeDelta = Vector2.Lerp(startSize, targetSize, smoothT);

            float rotY = Mathf.Lerp(0f, 90f, smoothT);
            cardRect.localEulerAngles = new Vector3(0f, rotY, 0f);

            yield return null;
        }

        // FASE 2: PONTO MÉDIO DA VIRADA (90° = Carta de Perfil / Invisível)
        // Revela o verso da carta com o texto da maldição!
        TextMeshProUGUI nameTxt = null;
        TextMeshProUGUI descTxt = null;
        TextMeshProUGUI costTxt = null;

        TextMeshProUGUI[] childTexts = chosenBtn.GetComponentsInChildren<TextMeshProUGUI>(true);
        foreach (var txt in childTexts)
        {
            string objName = txt.gameObject.name.ToLower();
            if (nameTxt == null && (objName.Contains("name") || objName.Contains("nome") || objName.Contains("title"))) nameTxt = txt;
            else if (descTxt == null && (objName.Contains("desc") || objName.Contains("info") || objName.Contains("text"))) descTxt = txt;
            else if (costTxt == null && (objName.Contains("cost") || objName.Contains("custo") || objName.Contains("price"))) costTxt = txt;
        }
        if (childTexts.Length > 0 && nameTxt == null) nameTxt = childTexts[0];
        if (childTexts.Length > 1 && descTxt == null) descTxt = (childTexts[1] != nameTxt) ? childTexts[1] : (childTexts.Length > 2 ? childTexts[2] : null);
        if (childTexts.Length > 2 && costTxt == null) costTxt = (childTexts[2] != nameTxt && childTexts[2] != descTxt) ? childTexts[2] : null;

        if (nameTxt != null)
        {
            nameTxt.gameObject.SetActive(true);
            nameTxt.text = $"<color=#ffcc00><b>✦ {pact.name} ✦</b></color>";
            RectTransform nRt = nameTxt.rectTransform;
            nRt.anchorMin = new Vector2(0.05f, 0.78f);
            nRt.anchorMax = new Vector2(0.95f, 0.95f);
            nRt.offsetMin = Vector2.zero;
            nRt.offsetMax = Vector2.zero;
            nRt.pivot = new Vector2(0.5f, 0.5f);
            nameTxt.alignment = TextAlignmentOptions.Center;
            nameTxt.enableWordWrapping = true;
            nameTxt.enableAutoSizing = true;
            nameTxt.fontSizeMin = 18;
            nameTxt.fontSizeMax = 28;
        }

        if (descTxt != null)
        {
            descTxt.gameObject.SetActive(true);
            descTxt.text = pact.description; // REVELA O VERSO COM O SEGREDO COMPLETO!
            RectTransform dRt = descTxt.rectTransform;
            dRt.anchorMin = new Vector2(0.08f, 0.30f);
            dRt.anchorMax = new Vector2(0.92f, 0.76f);
            dRt.offsetMin = Vector2.zero;
            dRt.offsetMax = Vector2.zero;
            dRt.pivot = new Vector2(0.5f, 0.5f);
            descTxt.alignment = TextAlignmentOptions.Center;
            descTxt.enableWordWrapping = true;
            descTxt.overflowMode = TextOverflowModes.Ellipsis;
            descTxt.enableAutoSizing = true;
            descTxt.fontSizeMin = 14;
            descTxt.fontSizeMax = 20;
        }

        if (costTxt != null)
        {
            costTxt.gameObject.SetActive(true);
            costTxt.text = $"<color=#ff2233><b>-{pact.healthCostPercent * 100}% VIDA MÁXIMA</b></color>\n\n<size=75%><color=#ffdd00><b>[ CLIQUE NA CARTA PARA CONCLUIR ]</b></color></size>";
            RectTransform cRt = costTxt.rectTransform;
            cRt.anchorMin = new Vector2(0.05f, 0.05f);
            cRt.anchorMax = new Vector2(0.95f, 0.28f);
            cRt.offsetMin = Vector2.zero;
            cRt.offsetMax = Vector2.zero;
            cRt.pivot = new Vector2(0.5f, 0.5f);
            costTxt.alignment = TextAlignmentOptions.Center;
            costTxt.enableWordWrapping = true;
            costTxt.enableAutoSizing = true;
            costTxt.fontSizeMin = 14;
            costTxt.fontSizeMax = 22;
        }

        // FASE 3: Gira de 90° até 0°, desdobrando a face traseira no centro!
        elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float smoothT = t * t * (3f - 2f * t);

            float rotY = Mathf.Lerp(90f, 0f, smoothT);
            cardRect.localEulerAngles = new Vector3(0f, rotY, 0f);

            yield return null;
        }

        cardRect.localEulerAngles = Vector3.zero;
        chosenBtn.interactable = true;
        chosenBtn.onClick.RemoveAllListeners();
        chosenBtn.onClick.AddListener(ConfirmRevealedPactAndClose);

        // Dispara o Popup do Eptinho com a nova expressão 'eptinhomedo'!
        if (EptinhoPopupController.instancia != null)
        {
            EptinhoPopupController.instancia.MostrarPopupPactoMedo("O que você fez?!");
        }

        Debug.Log($"🎴 [CARTA REVELADA] {pact.name} virada e revelada no centro da tela!");
    }

    /// <summary>
    /// Coroutine de Camera Shake suave e rápido 3D durante o aceite da carta.
    /// </summary>
    private IEnumerator CameraShakeRoutine(float duration, float magnitude)
    {
        Camera targetCam = (pactCamera != null && pactCamera.enabled) ? pactCamera : Camera.main;
        if (targetCam == null) yield break;

        Vector3 originalPos = targetCam.transform.localPosition;
        float elapsed = 0.0f;

        while (elapsed < duration)
        {
            float x = Random.Range(-1f, 1f) * magnitude;
            float y = Random.Range(-1f, 1f) * magnitude;

            targetCam.transform.localPosition = originalPos + new Vector3(x, y, 0);
            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }

        targetCam.transform.localPosition = originalPos;
    }

    private void ApplyTarotEffect(int index, int healthCost)
    {
        playerHealth.TakeSacrificeDamage(healthCost);

        switch(index)
        {
            case 0: // A GANÂNCIA
                playerHealth.hasGreedPact = true;
                playerHealth.hasDoubleLoot = true; // Dobro de essência
                playerHealth.damageTakenMultiplier += 0.5f;
                break;

            case 1: // O FRENESI
                playerHealth.SetArmorToZero();

                PlayerM moveScript = playerHealth.playerMovement ?? playerHealth.GetComponent<PlayerM>();
                if (moveScript != null)
                {
                    moveScript.walkSpeed *= 1.20f;
                    moveScript.sprintSpeed *= 1.20f;
                }
                PlayerAttributesDefensive defStats = playerHealth.GetComponent<PlayerAttributesDefensive>() ?? playerHealth.GetComponentInChildren<PlayerAttributesDefensive>();
                if (defStats != null) defStats.speedMultiplier *= 1.20f;

                PrimaryAttackKnife attackScript = playerHealth.playerAttack ?? playerHealth.GetComponent<PrimaryAttackKnife>();
                if (attackScript != null)
                {
                    attackScript.attackAnimationSpeed *= 1.40f;
                    attackScript.defaultAttackSpeed *= 1.40f;
                }
                PlayerAttributesOffensive offStats = playerHealth.GetComponent<PlayerAttributesOffensive>() ?? playerHealth.GetComponentInChildren<PlayerAttributesOffensive>();
                if (offStats != null) offStats.attackSpeedMelee *= 1.40f;
                break;

            case 2: // O PARASITA
                playerHealth.hasVampirism = true;
                playerHealth.hasNecrosis = true;
                break;

            case 3: // O ESPECTRO
                playerHealth.ModifyAttribute("dodgechance", 50f, false);
                playerHealth.damageMultiplier -= 0.30f;
                break;

            case 4: // O SACRIFÍCIO
                playerHealth.damageMultiplier += 1.50f;
                playerHealth.canHeal = false;
                break;

            case 5: // SANGUE CRÍTICO
                playerHealth.ModifyAttribute("critchance", 100f, false);
                playerHealth.ModifyAttribute("critdamage", 50f, false);
                playerHealth.hasSelfDamageOnAttack = true;
                break;

            case 6: // O TITÃ DE CRISTAL
                playerHealth.ModifyAttribute("maxhealth", playerHealth.maxHealth, false); // +100% Vida Máxima
                playerHealth.isKnockbackImmune = true;
                PlayerM moveScript2 = playerHealth.playerMovement ?? playerHealth.GetComponent<PlayerM>();
                if (moveScript2 != null)
                {
                    moveScript2.walkSpeed *= 0.65f;
                    moveScript2.sprintSpeed *= 0.65f;
                }
                break;

            case 7: // O COLAPSO TEMPORAL
                playerHealth.abilityCooldownMultiplier *= 0.40f; // -60% Cooldown
                playerHealth.enemiesBuffed = true;
                break;

            case 8: // A SINFONIA DO CAOS
                playerHealth.hasDoubleLoot = true;
                playerHealth.hasChaosSymphony = true;
                break;
        }
    }

    // ============================================
    // SERVIÇO 2: Câmbio de Sangue por Essência
    // ============================================
    public void OnCambioSangueClicked()
    {
        if (playerHealth == null || playerEssence == null) return;

        int healthCost = Mathf.RoundToInt(playerHealth.maxHealth * 0.15f);
        if (playerHealth.currentHealth - healthCost >= 1)
        {
            playerHealth.TakeSacrificeDamage(healthCost);
            playerEssence.AddEssence(300);
            OnPactCompleted();
        }
    }

    // ============================================
    // SERVIÇO 3: Cirurgia de Remoção de Infusão
    // ============================================
    public void ShowRemovalList()
    {
        if (mainMenuPanel != null) mainMenuPanel.SetActive(false);
        if (tarotCardsPanel != null) tarotCardsPanel.SetActive(false);
        if (removalListPanel != null) removalListPanel.SetActive(true);

        PopulateSurgeryList();
    }

    public void ShowSurgeryList() => ShowRemovalList();
    public void PopulateRemovalList() => PopulateSurgeryList();

    /// <summary>
    /// Popula a lista visual na aba Surgery do Mercador (Scroll View):
    /// 1. Limpa os filhos do Content do Scroll View da Surgery.
    /// 2. Obtém a lista de infusões ativas da arma (via InfusionManager).
    /// 3. Instancia dinamicamente um botão/ícone para cada item infundido.
    /// 4. Exibe o sprite do item e, se stacks >= 2, cria um texto (TextMeshProUGUI) no canto inferior com "x" + stacks.
    /// 5. Adiciona o componente Button e o listener: button.onClick.AddListener(() => RequestSurgery(infusionItem));
    /// </summary>
    public void PopulateSurgeryList()
    {
        EnsurePanelReferences();

        if (removalListContent == null)
        {
            Debug.LogWarning("[MERCADOR] Content do Scroll View da Surgery não foi encontrado.");
            return;
        }

        // 1. Limpa os filhos do Content do Scroll View da Surgery
        for (int i = removalListContent.childCount - 1; i >= 0; i--)
        {
            Transform child = removalListContent.GetChild(i);
            child.SetParent(null);
            Destroy(child.gameObject);
        }

        // Garante referências do Player
        if (infusionManager == null)
        {
            if (playerHealth != null)
                infusionManager = playerHealth.GetComponent<InfusionManager>() ?? playerHealth.GetComponentInChildren<InfusionManager>();
            if (infusionManager == null)
                infusionManager = FindFirstObjectByType<InfusionManager>();
        }

        if (playerEssence == null)
        {
            if (playerHealth != null)
                playerEssence = playerHealth.GetComponent<PlayerEssence>() ?? playerHealth.GetComponentInChildren<PlayerEssence>();
            if (playerEssence == null)
                playerEssence = FindFirstObjectByType<PlayerEssence>();
        }

        if (infusionManager == null)
        {
            Debug.LogWarning("[MERCADOR] InfusionManager não encontrado para popular a lista da Surgery.");
            return;
        }

        // 2. Obtém a lista de infusões ativas da arma (via InfusionManager)
        List<InfusedItem> activeInfusions = infusionManager.GetActiveInfusions();
        if (activeInfusions == null || activeInfusions.Count == 0)
        {
            Debug.Log("[MERCADOR] Nenhuma infusão ativa para Cirurgia de Remoção.");
            return;
        }

        // Garante o layout em grade (idempotente) antes de instanciar os ícones
        SetupSurgeryLayout();

        // 3. Para cada item infundido, instancia dinamicamente um botão/ícone no Scroll View
        foreach (InfusedItem infusion in activeInfusions)
        {
            if (infusion.data == null) continue;

            GameObject iconObj = null;
            if (removalItemButtonPrefab != null)
            {
                iconObj = Instantiate(removalItemButtonPrefab, removalListContent);
            }
            else
            {
                iconObj = new GameObject("SurgeryItem_" + infusion.data.itemId);
                iconObj.transform.SetParent(removalListContent, false);
                iconObj.layer = removalListContent.gameObject.layer;
            }

            if (iconObj == null) continue;

            // Instantiate em Canvas pode alterar a escala; o GridLayoutGroup controla o tamanho (80x80)
            iconObj.transform.localScale = Vector3.one;
            iconObj.name = $"SurgeryItem_{infusion.data.itemId}";

            if (iconObj.GetComponent<RectTransform>() == null) iconObj.AddComponent<RectTransform>();

            // Mostre o sprite do item
            Image iconImg = null;
            Transform iconChild = iconObj.transform.Find("Icon");
            if (iconChild != null) iconImg = iconChild.GetComponent<Image>();
            if (iconImg == null) iconImg = iconObj.GetComponent<Image>();
            if (iconImg == null) iconImg = iconObj.AddComponent<Image>();

            if (iconImg != null)
            {
                if (infusion.data.icon != null)
                {
                    iconImg.sprite = infusion.data.icon;
                    iconImg.preserveAspect = true;
                }
                iconImg.color = Color.white;
            }

            // [Desafio Trainee] Cartão da cirurgia com slot ilustrado por raridade
            Sprite traineeSlot = TraineeUI.Get(TraineeUI.TierSlot(infusion.data.tier));
            if (traineeSlot != null && iconImg != null)
            {
                if (iconImg.gameObject == iconObj)
                {
                    Transform ic = iconObj.transform.Find("TraineeIcon");
                    Image icImg;
                    if (ic == null)
                    {
                        var go = new GameObject("TraineeIcon", typeof(RectTransform), typeof(Image));
                        var rt = (RectTransform)go.transform;
                        rt.SetParent(iconObj.transform, false);
                        rt.SetAsFirstSibling();
                        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
                        rt.offsetMin = new Vector2(10f, 10f); rt.offsetMax = new Vector2(-10f, -10f);
                        icImg = go.GetComponent<Image>();
                        icImg.raycastTarget = false;
                    }
                    else icImg = ic.GetComponent<Image>();
                    icImg.sprite = infusion.data.icon;
                    icImg.preserveAspect = true;
                    icImg.enabled = infusion.data.icon != null;
                    iconImg.sprite = traineeSlot;
                    iconImg.preserveAspect = false;
                }
                else
                {
                    var bgImg = iconObj.GetComponent<Image>() ?? iconObj.AddComponent<Image>();
                    bgImg.sprite = traineeSlot;
                    bgImg.color = Color.white;
                }
                TraineeUI.Ensure<UIHoverAnim>(iconObj);
            }

            // Outline elegante colorido pelo tier
            Outline outline = iconObj.GetComponent<Outline>();
            if (outline == null) outline = iconObj.AddComponent<Outline>();
            Color tierColor = infusion.data.GetTierColor();
            outline.effectColor = new Color(tierColor.r, tierColor.g, tierColor.b, 0.85f);
            outline.effectDistance = new Vector2(2f, -2f);

            // Se stacks >= 2, crie um texto (TextMeshProUGUI) no canto inferior do ícone mostrando "x" + stacks
            TextMeshProUGUI badgeText = iconObj.GetComponentInChildren<TextMeshProUGUI>(true);
            if (infusion.stacks >= 2)
            {
                if (badgeText == null)
                {
                    GameObject badgeObj = new GameObject("StackBadge");
                    badgeObj.transform.SetParent(iconObj.transform, false);
                    badgeObj.layer = iconObj.layer;
                    badgeText = badgeObj.AddComponent<TextMeshProUGUI>();
                }

                RectTransform badgeRt = badgeText.rectTransform;
                badgeRt.anchorMin = new Vector2(1f, 0f); // Canto inferior direito
                badgeRt.anchorMax = new Vector2(1f, 0f);
                badgeRt.pivot = new Vector2(1f, 0f);
                badgeRt.anchoredPosition = new Vector2(-6f, 4f);
                badgeRt.sizeDelta = new Vector2(40f, 22f);

                badgeText.text = "x" + infusion.stacks;
                badgeText.fontSize = 16f;
                badgeText.fontStyle = FontStyles.Bold;
                badgeText.color = new Color(1f, 0.92f, 0f, 1f); // Amarelo vibrante
                badgeText.alignment = TextAlignmentOptions.BottomRight;
                badgeText.raycastTarget = false;
                badgeText.outlineWidth = 0.25f;
                badgeText.outlineColor = new Color32(0, 0, 0, 240);
                badgeText.gameObject.SetActive(true);
                badgeText.transform.SetAsLastSibling();
            }
            else
            {
                if (badgeText != null)
                {
                    badgeText.text = "";
                    badgeText.gameObject.SetActive(false);
                }
            }

            // Adicione o componente Button a esse ícone e um listener: button.onClick.AddListener(() => RequestSurgery(infusionItem));
            Button button = iconObj.GetComponent<Button>();
            if (button == null)
            {
                button = iconObj.AddComponent<Button>();
            }
            button.onClick.RemoveAllListeners();
            InfusedItem infusionItem = infusion;
            button.onClick.AddListener(() => RequestSurgery(infusionItem));
        }

        // Atualiza o tamanho do Content imediatamente (scroll correto com a nova quantidade de itens)
        RectTransform contentRect = removalListContent as RectTransform;
        if (contentRect != null) LayoutRebuilder.ForceRebuildLayoutImmediate(contentRect);
    }

    /// <summary>
    /// Executa a Cirurgia de Remoção:
    /// 1. Validação: Verifique se o jogador possui o custo da cirurgia (uma taxa fixa de Essência). Se não tiver, cancele.
    /// 2. Cobrança: Deduza a taxa da cirurgia do jogador.
    /// 3. Remoção sem Reembolso: Remova o item/buff do arsenal da arma sem devolver Essência original da infusão.
    /// 4. Recálculo da Inflação: Subtraia o "peso" desse item removido da equação global de inflação do jogo.
    /// 5. Atualização: Chame o PopulateSurgeryList() novamente para a UI atualizar na mesma hora, fazendo o botão sumir.
    /// </summary>
    public void RequestSurgery(InfusedItem item)
    {
        if (item.data == null) return;

        if (infusionManager == null && playerHealth != null)
            infusionManager = playerHealth.GetComponent<InfusionManager>() ?? playerHealth.GetComponentInChildren<InfusionManager>();
        if (infusionManager == null)
            infusionManager = FindFirstObjectByType<InfusionManager>();

        if (playerEssence == null && playerHealth != null)
            playerEssence = playerHealth.GetComponent<PlayerEssence>() ?? playerHealth.GetComponentInChildren<PlayerEssence>();
        if (playerEssence == null)
            playerEssence = FindFirstObjectByType<PlayerEssence>();

        if (infusionManager == null || playerEssence == null)
        {
            Debug.LogWarning("[MERCADOR] InfusionManager ou PlayerEssence não encontrados para realizar cirurgia.");
            return;
        }

        // Validação: Verifique se o jogador possui o custo da cirurgia
        if (playerEssence.GetEssence() < surgeryCost)
        {
            Debug.LogWarning($"[MERCADOR] Cancelado! Essência insuficiente para cirurgia. Custo: {surgeryCost}, Possui: {playerEssence.GetEssence()}");
            return;
        }

        // Cobrança, Remoção sem Reembolso e Recálculo da Inflação via InfusionManager
        infusionManager.surgeryEssenceCost = surgeryCost;
        bool success = infusionManager.RequestSurgery(item);
        if (!success)
        {
            Debug.LogWarning("[MERCADOR] Falha ao processar a cirurgia no InfusionManager.");
            return;
        }

        Debug.Log($"[MERCADOR] Cirurgia concluída para {item.data.itemName}! Atualizando painel.");

        // Atualização: Chame o PopulateSurgeryList() novamente para a UI atualizar na mesma hora
        PopulateSurgeryList();
    }

    public void OnRemoveInfusionClicked(ItemData inf)
    {
        if (inf == null) return;
        RequestSurgery(new InfusedItem { data = inf, stacks = 1 });
    }

    // ============================================
    // SERVIÇO 4: Comprar Artefato Tier Alto
    // ============================================
    public void OnComprarArtefatoClicked()
    {
        if (playerEssence == null || playerInventory == null) return;

        if (playerEssence.currentEssence >= 600)
        {
            playerEssence.SpendEssence(600);
            Debug.Log("[Mercador] Artefato High Tier Adquirido!");
            OnPactCompleted();
        }
        else
        {
            Debug.LogWarning("[Mercador] Essência insuficiente para o Artefato!");
        }
    }

    public void ClosePanel()
    {
        if (isDynamicPactCamera && pactCameraObj != null)
        {
            Destroy(pactCameraObj);
            pactCameraObj = null;
        }
        else if (pactCameraObj != null)
        {
            pactCameraObj.SetActive(false);
        }

        if (cachedMainCamera != null)
        {
            cachedMainCamera.enabled = true;
        }

        Time.timeScale = 1f;

        if (mainMenuPanel != null) mainMenuPanel.SetActive(false);
        if (tarotCardsPanel != null) tarotCardsPanel.SetActive(false);
        if (removalListPanel != null) removalListPanel.SetActive(false);
        if (rootPanel != null) rootPanel.SetActive(false);
        gameObject.SetActive(false);

        ShowPrompt(false);

        // Só trava e esconde o cursor se o inventário não estiver aberto
        bool isInventoryOpen = InventoryUI.Instance != null && InventoryUI.Instance.IsOpen();
        if (!isInventoryOpen)
        {
            Cursor.visible = false;
            Cursor.lockState = CursorLockMode.Locked;
        }
    }
}