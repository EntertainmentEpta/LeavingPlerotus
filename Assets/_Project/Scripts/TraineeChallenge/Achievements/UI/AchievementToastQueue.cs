using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace LeavingPlerotus.TraineeChallenge.Achievements
{
    /// <summary>
    /// Fila de exibição dos cards de conquista.
    ///
    /// Regras de discrição (para nunca disputar atenção com as Missões do Eptinho):
    ///   - Um card por vez, num canto livre do HUD (padrão: inferior esquerdo; o popup do Eptinho fica no
    ///     superior direito, o tracker de missões na lateral direita e o minimapa no superior esquerdo).
    ///   - Canvas próprio com sortingOrder abaixo do tracker de missões (150) e do popup do Eptinho (500).
    ///   - Enquanto o popup do Eptinho estiver aberto, o próximo card espera.
    ///   - Opcionalmente segura os cards durante o combate e os mostra quando a sala fica calma.
    /// A fila só "acorda" quando há card pendente; parada, ela não roda nada.
    /// </summary>
    public class AchievementToastQueue : MonoBehaviour
    {
        public enum ScreenCorner
        {
            BottomLeft,
            BottomRight,
            TopLeft,
            TopRight
        }

        [Header("Card")]
        [Tooltip("Prefab do card. Se vazio, um card padrão é montado em código.")]
        public AchievementToastView toastPrefab;

        [Header("Posicionamento")]
        [Tooltip("Canto da tela onde o card aparece.")]
        public ScreenCorner corner = ScreenCorner.BottomLeft;

        [Tooltip("Distância (px, referência 1920x1080) da borda da tela.")]
        public Vector2 screenMargin = new Vector2(24f, 140f);

        [Tooltip("Distância (px) que o card percorre ao deslizar para dentro.")]
        [Min(0f)]
        public float slideDistance = 60f;

        [Tooltip("Ordem de desenho do Canvas próprio (abaixo do tracker de missões = 150).")]
        public int canvasSortingOrder = 140;

        [Header("Tempo (segundos, tempo real)")]
        [Min(0f)] public float slideDuration = 0.35f;
        [Min(0.5f)] public float holdDuration = 3.5f;
        [Min(0f)] public float fadeDuration = 0.5f;

        [Tooltip("Pausa entre um card e o próximo da fila.")]
        [Min(0f)] public float gapBetweenToasts = 0.25f;

        [Header("Convivência com o Eptinho e o Combate")]
        [Tooltip("Segura o card enquanto o popup do Eptinho estiver visível.")]
        public bool waitForEptinhoPopup = true;

        [Tooltip("Segura o card enquanto o traje detectar combate (SuitHealingSystem.IsInCombat).")]
        public bool holdDuringCombat = true;

        [Tooltip("Tempo máximo segurando um card antes de exibi-lo mesmo assim. " +
                 "Curto de propósito: a detecção de combate do traje considera inimigos num raio de 25 m e pode demorar a liberar.")]
        [Min(0f)] public float maxHoldSeconds = 4f;

        [Header("Debug")]
        [Tooltip("Mostra no Console quando um card entra na fila, é segurado e é exibido.")]
        public bool verboseLogs = true;

        [Tooltip("Intervalo entre as checagens enquanto um card está sendo segurado.")]
        [Min(0.05f)] public float holdCheckInterval = 0.25f;

        private struct PendingToast
        {
            public AchievementDefinition definition;
            public bool skipHold;
        }

        private readonly Queue<PendingToast> pending = new Queue<PendingToast>();
        private AchievementService boundService;
        private RectTransform toastLayer;
        private AchievementToastView toastView;
        private Coroutine processRoutine;

        private void OnEnable()
        {
            TryBindService();

            // Retoma cards que ficaram na fila se o componente foi desativado no meio da exibição.
            if (pending.Count > 0 && processRoutine == null)
            {
                processRoutine = StartCoroutine(ProcessQueue());
            }
        }

        private void Start()
        {
            // O serviço pode ter sido criado depois deste componente.
            TryBindService();
        }

        private void OnDisable()
        {
            if (boundService != null) boundService.OnAchievementUnlocked -= Enqueue;
            boundService = null;
            processRoutine = null;
        }

        /// <summary>
        /// Adiciona um card à fila (assinatura usada pelo evento OnAchievementUnlocked).
        /// </summary>
        public void Enqueue(AchievementDefinition definition)
        {
            Enqueue(definition, false);
        }

        /// <summary>
        /// Adiciona um card à fila.
        /// </summary>
        /// <param name="skipHold">Se true, ignora as esperas de popup/combate (usado na pré-visualização da Sandbox).</param>
        public void Enqueue(AchievementDefinition definition, bool skipHold)
        {
            if (definition == null) return;

            pending.Enqueue(new PendingToast { definition = definition, skipHold = skipHold });
            if (verboseLogs) Debug.Log($"[Achievements] Card na fila: {definition.title} (pendentes: {pending.Count})");
            if (processRoutine == null && isActiveAndEnabled)
            {
                processRoutine = StartCoroutine(ProcessQueue());
            }
        }

        private void TryBindService()
        {
            if (boundService != null || !AchievementService.HasInstance) return;

            boundService = AchievementService.Instance;
            boundService.OnAchievementUnlocked += Enqueue;
        }

        private IEnumerator ProcessQueue()
        {
            EnsureToastView();

            while (pending.Count > 0)
            {
                if (!pending.Peek().skipHold) yield return WaitUntilScreenIsCalm();

                AchievementDefinition next = pending.Dequeue().definition;
                if (verboseLogs) Debug.Log($"[Achievements] Exibindo card: {next.title}");

                toastView.gameObject.SetActive(true);
                toastView.Bind(next);

                Vector2 restPosition = GetRestPosition();
                Vector2 slideOffset = GetSlideOffset();
                yield return toastView.Play(restPosition, slideOffset, slideDuration, holdDuration, fadeDuration);

                toastView.gameObject.SetActive(false);
                if (gapBetweenToasts > 0f) yield return new WaitForSecondsRealtime(gapBetweenToasts);
            }

            processRoutine = null;
        }

        /// <summary>
        /// Espera (com limite) o popup do Eptinho fechar e/ou o combate acabar.
        /// </summary>
        private IEnumerator WaitUntilScreenIsCalm()
        {
            if (!ShouldHoldToast()) yield break;

            if (verboseLogs) Debug.Log($"[Achievements] Card segurado (popup do Eptinho ou combate), no máximo {maxHoldSeconds:0.#}s.");

            float deadline = Time.unscaledTime + maxHoldSeconds;
            WaitForSecondsRealtime wait = new WaitForSecondsRealtime(holdCheckInterval);

            while (Time.unscaledTime < deadline && ShouldHoldToast())
            {
                yield return wait;
            }
        }

        private bool ShouldHoldToast()
        {
            if (waitForEptinhoPopup && IsEptinhoPopupVisible()) return true;
            if (holdDuringCombat && SuitHealingSystem.Instance != null && SuitHealingSystem.Instance.IsInCombat) return true;
            return false;
        }

        /// <summary>
        /// Usa FindFirstObjectByType de propósito: o getter EptinhoPopupController.instancia criaria um popup novo.
        /// </summary>
        private static bool IsEptinhoPopupVisible()
        {
            EptinhoPopupController popup = FindFirstObjectByType<EptinhoPopupController>();
            return popup != null && popup.popupUI != null && popup.popupUI.activeInHierarchy;
        }

        private void EnsureToastView()
        {
            if (toastView != null) return;

            EnsureToastLayer();
            toastView = toastPrefab != null
                ? Instantiate(toastPrefab, toastLayer, false)
                : AchievementToastView.CreateDefault(toastLayer);

            RectTransform rect = (RectTransform)toastView.transform;
            Vector2 anchor = GetCornerAnchor();
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = anchor;
            toastView.gameObject.SetActive(false);
        }

        /// <summary>
        /// Cria um Canvas overlay próprio, para não depender nem alterar nenhum Canvas do jogo.
        /// </summary>
        private void EnsureToastLayer()
        {
            if (toastLayer != null) return;

            GameObject canvasObj = new GameObject("AchievementToastCanvas", typeof(RectTransform));
            canvasObj.transform.SetParent(transform, false);

            Canvas canvas = canvasObj.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.overrideSorting = true;
            canvas.sortingOrder = canvasSortingOrder;

            CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            // Sem GraphicRaycaster: o card nunca intercepta cliques.
            toastLayer = (RectTransform)canvasObj.transform;
        }

        private Vector2 GetCornerAnchor()
        {
            switch (corner)
            {
                case ScreenCorner.BottomRight: return new Vector2(1f, 0f);
                case ScreenCorner.TopLeft:     return new Vector2(0f, 1f);
                case ScreenCorner.TopRight:    return new Vector2(1f, 1f);
                default:                       return new Vector2(0f, 0f);
            }
        }

        private Vector2 GetRestPosition()
        {
            Vector2 anchor = GetCornerAnchor();
            float x = anchor.x < 0.5f ? screenMargin.x : -screenMargin.x;
            float y = anchor.y < 0.5f ? screenMargin.y : -screenMargin.y;
            return new Vector2(x, y);
        }

        /// <summary>
        /// O card entra pela borda lateral mais próxima.
        /// </summary>
        private Vector2 GetSlideOffset()
        {
            return GetCornerAnchor().x < 0.5f ? new Vector2(-slideDistance, 0f) : new Vector2(slideDistance, 0f);
        }
    }
}
