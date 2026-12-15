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
    ///   - Um card por vez, no canto superior direito (o mesmo das notificações do Eptinho; vida e escudo ficam
    ///     no inferior esquerdo, essências e ultimate no inferior direito e o minimapa no superior esquerdo).
    ///   - Canvas próprio com sortingOrder abaixo do tracker de missões (150) e do popup do Eptinho (500).
    ///   - Enquanto o popup do Eptinho estiver aberto, o próximo card espera.
    ///   - Se um popup do Eptinho abrir com um card na tela, o card sai na hora e volta para a frente da fila.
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
        public ScreenCorner corner = ScreenCorner.TopRight;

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

        [Tooltip("Tempo máximo esperando o popup do Eptinho fechar antes de exibir o card mesmo assim.")]
        [Min(0f)] public float maxEptinhoWaitSeconds = 12f;

        [Tooltip("Se um popup do Eptinho abrir enquanto um card está na tela, o card sai na hora e volta para a frente da fila.")]
        public bool yieldToEptinhoPopup = true;

        [Tooltip("Segura o card enquanto o traje detectar combate (SuitHealingSystem.IsInCombat).")]
        public bool holdDuringCombat = true;

        [Tooltip("Tempo máximo segurando um card por causa do combate antes de exibi-lo mesmo assim. " +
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
        private PendingToast? resumeToast; // Card interrompido pelo Eptinho, exibido de novo antes do resto da fila
        private AchievementService boundService;
        private RectTransform toastLayer;
        private AchievementToastView toastView;
        private Coroutine processRoutine;
        private bool playFinished;

        private void OnEnable()
        {
            TryBindService();

            // Retoma cards que ficaram na fila se o componente foi desativado no meio da exibição.
            if ((pending.Count > 0 || resumeToast.HasValue) && processRoutine == null)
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

            while (resumeToast.HasValue || pending.Count > 0)
            {
                PendingToast current = resumeToast ?? pending.Peek();
                if (!current.skipHold) yield return WaitUntilScreenIsCalm();

                if (resumeToast.HasValue) resumeToast = null;
                else pending.Dequeue();

                AchievementDefinition next = current.definition;
                if (verboseLogs) Debug.Log($"[Achievements] Exibindo card: {next.title}");

                toastView.gameObject.SetActive(true);
                toastView.Bind(next);

                // Só cede a vez para popups que abrirem depois do card. Se o popup já estava aberto,
                // a espera máxima acabou e o card é mostrado mesmo assim (sem ficar num vai e volta).
                bool canYield = yieldToEptinhoPopup && !current.skipHold && !IsEptinhoPopupVisible();

                playFinished = false;
                Coroutine play = StartCoroutine(RunPlay(toastView.Play(
                    GetRestPosition(), GetSlideOffset(), slideDuration, holdDuration, fadeDuration)));

                bool interrupted = false;
                float nextCheck = 0f;
                while (!playFinished)
                {
                    if (canYield && Time.unscaledTime >= nextCheck)
                    {
                        nextCheck = Time.unscaledTime + holdCheckInterval;
                        if (IsEptinhoPopupVisible())
                        {
                            StopCoroutine(play);
                            interrupted = true;
                            break;
                        }
                    }
                    yield return null;
                }

                toastView.gameObject.SetActive(false);

                if (interrupted)
                {
                    resumeToast = current;
                    if (verboseLogs) Debug.Log($"[Achievements] Card interrompido pelo popup do Eptinho, volta para a fila: {next.title}");
                    continue;
                }

                if (gapBetweenToasts > 0f) yield return new WaitForSecondsRealtime(gapBetweenToasts);
            }

            processRoutine = null;
        }

        private IEnumerator RunPlay(IEnumerator play)
        {
            yield return play;
            playFinished = true;
        }

        /// <summary>
        /// Espera o popup do Eptinho fechar (até maxEptinhoWaitSeconds) e o combate acabar (até maxHoldSeconds).
        /// </summary>
        private IEnumerator WaitUntilScreenIsCalm()
        {
            if (!IsPopupBlocking() && !IsCombatBlocking()) yield break;

            if (verboseLogs) Debug.Log("[Achievements] Card segurado (popup do Eptinho ou combate).");

            float start = Time.unscaledTime;
            WaitForSecondsRealtime wait = new WaitForSecondsRealtime(holdCheckInterval);

            while (true)
            {
                float elapsed = Time.unscaledTime - start;
                bool waitPopup = elapsed < maxEptinhoWaitSeconds && IsPopupBlocking();
                bool waitCombat = elapsed < maxHoldSeconds && IsCombatBlocking();
                if (!waitPopup && !waitCombat) yield break;
                yield return wait;
            }
        }

        private bool IsPopupBlocking()
        {
            return waitForEptinhoPopup && IsEptinhoPopupVisible();
        }

        private bool IsCombatBlocking()
        {
            return holdDuringCombat && SuitHealingSystem.Instance != null && SuitHealingSystem.Instance.IsInCombat;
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
