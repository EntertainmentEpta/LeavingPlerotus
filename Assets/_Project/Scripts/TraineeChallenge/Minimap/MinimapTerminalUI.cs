using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LeavingPlerotus.TraineeChallenge.Minimap
{
    /// <summary>
    /// Interface visual do Terminal Cartográfico do Eptinho (estilo dark-glass).
    /// Permite visualizar o custo, testar a compra e desbloquear o Minimapa na cena de Base.
    /// </summary>
    public class MinimapTerminalUI : MonoBehaviour
    {
        public static MinimapTerminalUI Instance { get; private set; }

        [Header("Referência do Upgrade")]
        [Tooltip("Módulo de upgrade do Minimapa. Se vazio, busca automaticamente na cena.")]
        public MinimapUpgradeModule upgradeModule;

        [Header("Configurações de Interface")]
        [Tooltip("Exibe um botão de teste que dá os materiais que faltam e, depois da compra, remove a melhoria do save. " +
                 "Só aparece no Editor e em Development Builds.")]
        public bool showSandboxTestButton = true;

        private GameObject canvasObj;
        private GameObject panelObj;
        private TextMeshProUGUI titleTMP;
        private TextMeshProUGUI descTMP;
        private TextMeshProUGUI costTMP;
        private TextMeshProUGUI statusTMP;
        private Button unlockButton;
        private TextMeshProUGUI unlockButtonTMP;
        private TextMeshProUGUI testButtonTMP;
        private bool isOpen = false;
        private bool previousCursorVisible;
        private CursorLockMode previousCursorLockState;

        public bool IsOpen => isOpen;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        private void Update()
        {
            if (!isOpen) return;

            if (Input.GetKeyDown(KeyCode.Escape))
            {
                Close();
            }
        }

        /// <summary>
        /// Abre o painel do Terminal Cartográfico do Eptinho e atualiza os dados exibidos.
        /// </summary>
        public void Open()
        {
            if (upgradeModule == null)
            {
                upgradeModule = FindFirstObjectByType<MinimapUpgradeModule>();
            }

            if (canvasObj == null)
            {
                BuildUI();
            }

            if (!isOpen)
            {
                previousCursorVisible = Cursor.visible;
                previousCursorLockState = Cursor.lockState;
            }

            isOpen = true;
            canvasObj.SetActive(true);
            RefreshUI();

            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;
        }

        /// <summary>
        /// Fecha o painel do Terminal Cartográfico e devolve o cursor ao estado em que estava.
        /// </summary>
        public void Close()
        {
            if (!isOpen) return;

            isOpen = false;
            Cursor.visible = previousCursorVisible;
            Cursor.lockState = previousCursorLockState;

            if (canvasObj != null)
            {
                canvasObj.SetActive(false);
            }
        }

        /// <summary>
        /// Alterna entre abrir e fechar o Terminal.
        /// </summary>
        public void Toggle()
        {
            if (isOpen) Close();
            else Open();
        }

        private void RefreshUI()
        {
            if (upgradeModule == null)
            {
                upgradeModule = FindFirstObjectByType<MinimapUpgradeModule>();
            }

            if (upgradeModule == null) return;

            bool unlocked = upgradeModule.IsUnlocked;

            if (titleTMP != null) titleTMP.text = upgradeModule.upgradeDisplayName.ToUpper();
            if (descTMP != null) descTMP.text = upgradeModule.upgradeDescription;
            if (costTMP != null) costTMP.text = BuildCostText();
            if (testButtonTMP != null) testButtonTMP.text = unlocked ? "REMOVER MELHORIA (TESTE)" : "DAR MATERIAIS (TESTE)";

            if (unlocked)
            {
                if (statusTMP != null) statusTMP.text = "<color=#3FE08C>● MÓDULO INSTALADO NO TRAJE</color>";
                if (unlockButton != null) unlockButton.interactable = false;
                if (unlockButtonTMP != null) unlockButtonTMP.text = "INSTALADO";
            }
            else
            {
                bool canAfford = upgradeModule.CanPurchase();
                if (statusTMP != null)
                {
                    statusTMP.text = canAfford
                        ? "<color=#A0B8D0>● PRONTO PARA SÍNTESE</color>"
                        : "<color=#FF6464>● MATERIAIS INSUFICIENTES</color>";
                }
                if (unlockButton != null) unlockButton.interactable = canAfford;
                if (unlockButtonTMP != null) unlockButtonTMP.text = canAfford ? "DESBLOQUEAR" : "BLOQUEADO";
            }
        }

        /// <summary>
        /// Lista os materiais no formato "3x Pó de Cristal (1/3)": azul quando já tem o suficiente, vermelho quando falta.
        /// </summary>
        private string BuildCostText()
        {
            if (upgradeModule.ingredients.Count == 0) return "Custo: <color=#40D8FF><b>Gratuito</b></color>";

            StringBuilder text = new StringBuilder("Custo: ");
            for (int i = 0; i < upgradeModule.ingredients.Count; i++)
            {
                CraftingIngredient ingredient = upgradeModule.ingredients[i];
                int available = upgradeModule.GetAvailableAmount(ingredient.itemId);
                ItemData itemData = ItemDatabase.Instance != null ? ItemDatabase.Instance.GetItemData(ingredient.itemId) : null;
                string itemName = itemData != null ? itemData.itemName : ingredient.itemId;
                string color = available >= ingredient.quantity ? "#40D8FF" : "#FF6464";

                if (i > 0) text.Append("  •  ");
                text.Append($"<color={color}><b>{ingredient.quantity}x {itemName}</b> ({available}/{ingredient.quantity})</color>");
            }
            return text.ToString();
        }

        private void OnClickUnlock()
        {
            if (upgradeModule == null) return;

            if (upgradeModule.TryPurchaseUpgrade())
            {
                RefreshUI();
            }
        }

        private void OnClickTestButton()
        {
            if (upgradeModule == null) return;

            if (upgradeModule.IsUnlocked) upgradeModule.RemoveUpgradeForTesting();
            else upgradeModule.GrantMissingMaterialsForTesting();

            RefreshUI();
        }

        private void BuildUI()
        {
            EnsureEventSystem();

            canvasObj = new GameObject("MinimapTerminal_Canvas");
            canvasObj.transform.SetParent(transform, false);

            Canvas canvas = canvasObj.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 140;

            CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            canvasObj.AddComponent<GraphicRaycaster>();

            // Fundo escuro semi-transparente
            GameObject backdrop = CreateRectObject("Backdrop", canvasObj.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            Image backdropImg = backdrop.AddComponent<Image>();
            backdropImg.color = new Color(0.01f, 0.02f, 0.04f, 0.65f);

            // Painel central estilo dark-glass do Eptinho
            panelObj = CreateRectObject("TerminalPanel", canvasObj.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(560f, 380f));
            Image panelBg = panelObj.AddComponent<Image>();
            panelBg.color = new Color(0.045f, 0.055f, 0.088f, 0.96f);

            Outline panelBorder = panelObj.AddComponent<Outline>();
            panelBorder.effectColor = new Color(0.25f, 0.85f, 0.95f, 0.75f);
            panelBorder.effectDistance = new Vector2(2f, -2f);

            // Cabeçalho
            CreateLabel("Header", panelObj.transform, "EPTINHO • TERMINAL DE MELHORIAS", 15f, FontStyles.Bold, new Color(0.25f, 0.85f, 0.95f, 1f), new Vector2(0f, 150f), new Vector2(500f, 30f));
            titleTMP = CreateLabel("Title", panelObj.transform, "MÓDULO CARTOGRÁFICO", 24f, FontStyles.Bold, Color.white, new Vector2(0f, 112f), new Vector2(500f, 36f));
            descTMP = CreateLabel("Description", panelObj.transform, "", 16f, FontStyles.Normal, new Color(0.78f, 0.84f, 0.92f, 1f), new Vector2(0f, 52f), new Vector2(480f, 70f));

            costTMP = CreateLabel("Cost", panelObj.transform, "", 17f, FontStyles.Normal, Color.white, new Vector2(0f, -16f), new Vector2(520f, 46f));
            statusTMP = CreateLabel("Status", panelObj.transform, "", 15f, FontStyles.Bold, Color.white, new Vector2(0f, -58f), new Vector2(480f, 28f));

            // Botão Desbloquear
            unlockButton = CreateActionButton("UnlockButton", panelObj.transform, "DESBLOQUEAR", new Color(0.14f, 0.58f, 0.72f, 1f), new Vector2(0f, -112f), new Vector2(240f, 44f), out unlockButtonTMP);
            unlockButton.onClick.AddListener(OnClickUnlock);

            // Botão Fechar
            Button closeBtn = CreateActionButton("CloseButton", panelObj.transform, "FECHAR (ESC)", new Color(0.18f, 0.22f, 0.30f, 1f), new Vector2(180f, -158f), new Vector2(150f, 32f), out _);
            closeBtn.onClick.AddListener(Close);

            // Botão de teste da Sandbox: nunca aparece em builds de release
            if (showSandboxTestButton && (Application.isEditor || Debug.isDebugBuild))
            {
                Button testButton = CreateActionButton("SandboxTestButton", panelObj.transform, "", new Color(0.28f, 0.24f, 0.12f, 1f), new Vector2(-130f, -158f), new Vector2(240f, 32f), out testButtonTMP);
                testButton.onClick.AddListener(OnClickTestButton);
            }

            canvasObj.SetActive(false);
        }

        private void EnsureEventSystem()
        {
            if (FindFirstObjectByType<EventSystem>() != null) return;
            GameObject es = new GameObject("EventSystem");
            es.AddComponent<EventSystem>();
            es.AddComponent<StandaloneInputModule>();
        }

        private GameObject CreateRectObject(string objName, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 anchoredPos, Vector2 sizeDelta)
        {
            GameObject go = new GameObject(objName);
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = sizeDelta;
            return go;
        }

        private TextMeshProUGUI CreateLabel(string objName, Transform parent, string text, float fontSize, FontStyles style, Color color, Vector2 pos, Vector2 size)
        {
            GameObject go = CreateRectObject(objName, parent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), pos, size);
            TextMeshProUGUI tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.fontStyle = style;
            tmp.color = color;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.textWrappingMode = TextWrappingModes.Normal;
            return tmp;
        }

        private Button CreateActionButton(string objName, Transform parent, string label, Color bgColor, Vector2 pos, Vector2 size, out TextMeshProUGUI labelTMP)
        {
            GameObject btnObj = CreateRectObject(objName, parent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), pos, size);
            Image img = btnObj.AddComponent<Image>();
            img.color = bgColor;

            Button btn = btnObj.AddComponent<Button>();
            btn.targetGraphic = img;

            labelTMP = CreateLabel("Label", btnObj.transform, label, 15f, FontStyles.Bold, Color.white, Vector2.zero, size);
            return btn;
        }
    }
}
