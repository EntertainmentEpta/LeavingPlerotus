using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LeavingPlerotus.TraineeChallenge.Achievements
{
    /// <summary>
    /// Card de conquista desbloqueada (ícone, título e descrição).
    /// Discreto: pequeno, sem bloquear cliques, entra deslizando pela borda e some sozinho.
    /// Usa tempo NÃO escalado, então funciona mesmo durante o bullet time da Esquiva Perfeita ou com o jogo pausado.
    /// </summary>
    [RequireComponent(typeof(CanvasGroup))]
    public class AchievementToastView : MonoBehaviour
    {
        [Header("Referências")]
        [Tooltip("RectTransform do card que será animado.")]
        public RectTransform cardRect;

        [Tooltip("CanvasGroup usado para o fade.")]
        public CanvasGroup canvasGroup;

        [Tooltip("Imagem do ícone da conquista.")]
        public Image iconImage;

        [Tooltip("Faixa lateral colorida com a cor de destaque da conquista.")]
        public Image accentBar;

        [Tooltip("Texto pequeno de cabeçalho (ex.: CONQUISTA DESBLOQUEADA).")]
        public TextMeshProUGUI headerText;

        [Tooltip("Título da conquista.")]
        public TextMeshProUGUI titleText;

        [Tooltip("Descrição da conquista.")]
        public TextMeshProUGUI descriptionText;

        [Header("Texto")]
        [Tooltip("Cabeçalho exibido acima do título.")]
        public string headerLabel = "CONQUISTA DESBLOQUEADA";

        /// <summary>
        /// Preenche o card com os dados da conquista.
        /// </summary>
        public void Bind(AchievementDefinition definition)
        {
            if (definition == null) return;

            if (headerText != null) headerText.text = headerLabel;
            if (titleText != null) titleText.text = definition.title;
            if (descriptionText != null) descriptionText.text = definition.description;
            if (accentBar != null) accentBar.color = definition.accentColor;

            if (iconImage != null)
            {
                iconImage.sprite = definition.icon;
                iconImage.preserveAspect = definition.icon != null;
                // Sem sprite, o ícone vira um selo na cor de destaque.
                iconImage.color = definition.icon != null ? Color.white : definition.accentColor;
            }
        }

        /// <summary>
        /// Anima o card: desliza para dentro, permanece e sai com fade.
        /// </summary>
        /// <param name="slideOffset">Deslocamento inicial (em pixels) a partir do qual o card entra.</param>
        public IEnumerator Play(Vector2 restPosition, Vector2 slideOffset, float slideDuration, float holdDuration, float fadeDuration)
        {
            if (cardRect == null) cardRect = (RectTransform)transform;
            if (canvasGroup == null) canvasGroup = GetComponent<CanvasGroup>();

            Vector2 hiddenPosition = restPosition + slideOffset;

            yield return Animate(slideDuration, t =>
            {
                float eased = 1f - Mathf.Pow(1f - t, 3f); // ease-out cúbico
                cardRect.anchoredPosition = Vector2.LerpUnclamped(hiddenPosition, restPosition, eased);
                canvasGroup.alpha = t;
            });

            cardRect.anchoredPosition = restPosition;
            canvasGroup.alpha = 1f;

            float elapsed = 0f;
            while (elapsed < holdDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }

            yield return Animate(fadeDuration, t => canvasGroup.alpha = 1f - t);
            canvasGroup.alpha = 0f;
        }

        private static IEnumerator Animate(float duration, System.Action<float> step)
        {
            if (duration <= 0f)
            {
                step(1f);
                yield break;
            }

            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                step(Mathf.Clamp01(elapsed / duration));
                yield return null;
            }
        }

        // ─────────────────────────────────────────────────────────────
        // CRIAÇÃO PADRÃO (quando nenhum prefab foi atribuído)
        // ─────────────────────────────────────────────────────────────

        /// <summary>
        /// Monta um card padrão em código (estilo dark-glass do HUD). Também é usado pelo
        /// gerador do Editor para salvar o prefab AchievementToast.
        /// </summary>
        public static AchievementToastView CreateDefault(Transform parent)
        {
            GameObject root = new GameObject("AchievementToast", typeof(RectTransform), typeof(CanvasGroup));
            root.transform.SetParent(parent, false);

            RectTransform rootRect = (RectTransform)root.transform;
            rootRect.sizeDelta = new Vector2(320f, 72f);

            CanvasGroup group = root.GetComponent<CanvasGroup>();
            group.alpha = 0f;
            group.interactable = false;
            group.blocksRaycasts = false;

            Image background = root.AddComponent<Image>();
            background.color = new Color(0.06f, 0.07f, 0.11f, 0.82f);
            background.raycastTarget = false;

            Image accent = CreateImage("AccentBar", root.transform, new Color(0.55f, 0.72f, 0.92f, 1f));
            SetRect(accent.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(0f, 0f), new Vector2(4f, 0f));

            Image icon = CreateImage("Icon", root.transform, Color.white);
            SetRect(icon.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(16f, 0f), new Vector2(44f, 44f));

            TextMeshProUGUI header = CreateText("Header", root.transform, 10f, FontStyles.Bold, new Color(0.65f, 0.75f, 0.9f, 0.85f));
            SetRect(header.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f), new Vector2(72f, -8f), new Vector2(-84f, 14f));
            header.characterSpacing = 6f;

            TextMeshProUGUI title = CreateText("Title", root.transform, 15f, FontStyles.Bold, Color.white);
            SetRect(title.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f), new Vector2(72f, -22f), new Vector2(-84f, 20f));

            TextMeshProUGUI description = CreateText("Description", root.transform, 11f, FontStyles.Normal, new Color(0.82f, 0.85f, 0.9f, 0.9f));
            SetRect(description.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f), new Vector2(72f, -42f), new Vector2(-84f, 26f));
            description.textWrappingMode = TextWrappingModes.Normal;
            description.overflowMode = TextOverflowModes.Ellipsis;

            AchievementToastView view = root.AddComponent<AchievementToastView>();
            view.cardRect = rootRect;
            view.canvasGroup = group;
            view.iconImage = icon;
            view.accentBar = accent;
            view.headerText = header;
            view.titleText = title;
            view.descriptionText = description;
            return view;
        }

        private static Image CreateImage(string objectName, Transform parent, Color color)
        {
            GameObject obj = new GameObject(objectName, typeof(RectTransform));
            obj.transform.SetParent(parent, false);
            Image image = obj.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private static TextMeshProUGUI CreateText(string objectName, Transform parent, float fontSize, FontStyles style, Color color)
        {
            GameObject obj = new GameObject(objectName, typeof(RectTransform));
            obj.transform.SetParent(parent, false);
            TextMeshProUGUI text = obj.AddComponent<TextMeshProUGUI>();
            text.fontSize = fontSize;
            text.fontStyle = style;
            text.color = color;
            text.alignment = TextAlignmentOptions.TopLeft;
            text.raycastTarget = false;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Ellipsis;
            return text;
        }

        private static void SetRect(RectTransform rect, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 position, Vector2 size)
        {
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = pivot;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }
    }
}
