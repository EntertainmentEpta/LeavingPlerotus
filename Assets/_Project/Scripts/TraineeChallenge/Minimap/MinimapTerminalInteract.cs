using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LeavingPlerotus.TraineeChallenge.Minimap
{
    /// <summary>
    /// Ponto de interação física no cenário da Base para abrir o Terminal Cartográfico do Eptinho.
    /// Detecta proximidade do jogador, exibe o prompt [ F ] e abre o MinimapTerminalUI.
    /// </summary>
    public class MinimapTerminalInteract : MonoBehaviour
    {
        [Header("Interação")]
        [Tooltip("Distância máxima (metros) em que o jogador pode interagir com o terminal.")]
        [Min(0.5f)]
        public float interactionRadius = 2.8f;

        [Tooltip("Texto exibido no prompt flutuante ao se aproximar do terminal.")]
        public string actionText = "Terminal Cartográfico";

        [Tooltip("Altura (metros) acima do terminal onde o prompt flutuante aparece.")]
        public float promptHeightOffset = 1.6f;

        [Tooltip("Tecla padrão caso não exista KeyInteract salva nas preferências.")]
        public KeyCode fallbackInteractKey = KeyCode.F;

        [Header("Referência de UI")]
        [Tooltip("Componente da interface do terminal. Se vazio, será criado automaticamente neste objeto.")]
        public MinimapTerminalUI terminalUI;

        private Transform playerTransform;
        private GameObject promptRoot;
        private TextMeshProUGUI promptTMP;
        private CanvasGroup promptGroup;
        private bool isPlayerNear = false;

        private void Awake()
        {
            if (terminalUI == null)
            {
                terminalUI = GetComponent<MinimapTerminalUI>() ?? FindFirstObjectByType<MinimapTerminalUI>();
                if (terminalUI == null)
                {
                    terminalUI = gameObject.AddComponent<MinimapTerminalUI>();
                }
            }

            BuildFloatingPrompt();
        }

        private void Update()
        {
            if (playerTransform == null)
            {
                GameObject tagged = GameObject.FindGameObjectWithTag("Player");
                if (tagged != null) playerTransform = tagged.transform;
                else
                {
                    PlayerM pm = FindFirstObjectByType<PlayerM>();
                    if (pm != null) playerTransform = pm.transform;
                }
            }

            if (playerTransform == null) return;

            float dist = Vector3.Distance(playerTransform.position, transform.position);
            bool terminalOpen = terminalUI != null && terminalUI.IsOpen;
            isPlayerNear = dist <= interactionRadius && !terminalOpen;

            if (promptGroup != null)
            {
                float targetAlpha = isPlayerNear ? 1f : 0f;
                promptGroup.alpha = Mathf.MoveTowards(promptGroup.alpha, targetAlpha, Time.unscaledDeltaTime * 7f);

                if (promptRoot != null && Camera.main != null && promptGroup.alpha > 0.01f)
                {
                    promptRoot.transform.forward = Camera.main.transform.forward;
                }
            }

            if (isPlayerNear && Input.GetKeyDown(GetInteractKey()))
            {
                if (promptTMP != null) promptTMP.text = $"[ {GetInteractKey()} ] {actionText}";
                terminalUI?.Open();
            }
        }

        private KeyCode GetInteractKey()
        {
            string saved = PlayerPrefs.GetString("KeyInteract", fallbackInteractKey.ToString());
            if (System.Enum.TryParse(saved, out KeyCode parsed))
            {
                return parsed;
            }
            return fallbackInteractKey;
        }

        private void BuildFloatingPrompt()
        {
            promptRoot = new GameObject("Terminal_FloatingPrompt");
            promptRoot.transform.SetParent(transform, false);
            promptRoot.transform.localPosition = new Vector3(0f, promptHeightOffset, 0f);

            Canvas canvas = promptRoot.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 110;

            RectTransform rect = promptRoot.GetComponent<RectTransform>();
            rect.sizeDelta = new Vector2(620f, 100f);
            rect.localScale = Vector3.one * 0.007f;

            promptGroup = promptRoot.AddComponent<CanvasGroup>();
            promptGroup.alpha = 0f;

            GameObject bgObj = new GameObject("Background");
            bgObj.transform.SetParent(promptRoot.transform, false);
            RectTransform bgRect = bgObj.AddComponent<RectTransform>();
            bgRect.anchorMin = Vector2.zero;
            bgRect.anchorMax = Vector2.one;
            bgRect.sizeDelta = Vector2.zero;
            Image bgImg = bgObj.AddComponent<Image>();
            bgImg.color = new Color(0.05f, 0.07f, 0.11f, 0.75f);
            bgImg.raycastTarget = false;

            GameObject txtObj = new GameObject("Text");
            txtObj.transform.SetParent(promptRoot.transform, false);
            RectTransform txtRect = txtObj.AddComponent<RectTransform>();
            txtRect.anchorMin = Vector2.zero;
            txtRect.anchorMax = Vector2.one;
            txtRect.sizeDelta = Vector2.zero;

            promptTMP = txtObj.AddComponent<TextMeshProUGUI>();
            promptTMP.text = $"[ {GetInteractKey()} ] {actionText}";
            promptTMP.fontSize = 36f;
            promptTMP.alignment = TextAlignmentOptions.Center;
            promptTMP.color = new Color(0.25f, 0.92f, 1.0f, 1.0f);
        }
    }
}
