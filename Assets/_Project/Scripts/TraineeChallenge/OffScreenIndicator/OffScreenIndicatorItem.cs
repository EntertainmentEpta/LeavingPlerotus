using UnityEngine;
using UnityEngine.UI;

namespace LeavingPlerotus.TraineeChallenge.OffScreenIndicator
{
    /// <summary>
    /// Controla um marcador individual na borda da UI.
    /// Atualiza posição ancorada, rotação direcional e feedback dinâmico (escala, opacidade e pulsação por proximidade).
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    [RequireComponent(typeof(CanvasGroup))]
    public class OffScreenIndicatorItem : MonoBehaviour
    {
        [Header("Referências Internas do Prefab")]
        [Tooltip("Transform que gira para apontar na direção exata da ameaça.")]
        public RectTransform arrowPivot;

        [Tooltip("Imagem principal da seta/triângulo indicativo.")]
        public Image arrowImage;

        [Tooltip("Imagem opcional de distintivo central (mantida sem rotação para indicar Elite, Boss ou Projétil).")]
        public Image categoryBadgeImage;

        private RectTransform rectTransform;
        private CanvasGroup canvasGroup;

        private void Awake()
        {
            rectTransform = GetComponent<RectTransform>();
            canvasGroup = GetComponent<CanvasGroup>();
        }

        /// <summary>
        /// Atualiza posição, ângulo, cor, escala e opacidade do marcador com base na proximidade da ameaça.
        /// </summary>
        public void UpdateVisualState(
            Vector2 anchoredPosition,
            float angleDegrees,
            float distanceToCamera,
            ThreatVisualProfile profile)
        {
            if (rectTransform == null) rectTransform = GetComponent<RectTransform>();
            if (canvasGroup == null) canvasGroup = GetComponent<CanvasGroup>();

            rectTransform.anchoredPosition = anchoredPosition;

            if (arrowPivot != null)
            {
                arrowPivot.localRotation = Quaternion.Euler(0f, 0f, angleDegrees);
            }

            if (profile == null) return;

            // Fator de proximidade normalizado: 0 = distante (>= alertDistance), 1 = colado na câmera
            float proximity01 = 1f - Mathf.Clamp01(distanceToCamera / Mathf.Max(1f, profile.alertDistance));

            // Pulsação que acelera conforme a ameaça se aproxima
            float dynamicPulseSpeed = profile.pulseSpeed * Mathf.Lerp(0.6f, 2.0f, proximity01);
            float pulseWave = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * dynamicPulseSpeed * Mathf.PI);

            // Escala cresce com a proximidade e pulsa em perigo imediato
            float baseScale = Mathf.Lerp(profile.minScale, profile.maxScale, proximity01);
            float pulseScaleBoost = 1f + (pulseWave * profile.pulseAmplitude * proximity01);
            rectTransform.localScale = Vector3.one * (baseScale * pulseScaleBoost);

            // Opacidade sobe conforme o perigo se aproxima
            float targetAlpha = Mathf.Lerp(profile.minAlpha, profile.maxAlpha, proximity01);
            canvasGroup.alpha = targetAlpha;

            if (arrowImage != null)
            {
                arrowImage.color = profile.indicatorColor;
            }

            if (categoryBadgeImage != null)
            {
                bool hasBadge = profile.categoryBadgeSprite != null;
                categoryBadgeImage.enabled = hasBadge;
                if (hasBadge)
                {
                    categoryBadgeImage.sprite = profile.categoryBadgeSprite;
                    categoryBadgeImage.color = profile.indicatorColor;
                }
            }
        }
    }
}
