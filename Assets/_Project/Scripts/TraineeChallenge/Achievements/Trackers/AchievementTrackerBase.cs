using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LeavingPlerotus.TraineeChallenge.Achievements
{
    /// <summary>
    /// Base dos rastreadores de conquistas. Cada Tracker observa UMA conquista e apenas:
    ///   1. se inscreve em eventos já existentes do jogo;
    ///   2. reporta progresso ao AchievementService.
    /// Nunca altera estado de gameplay e nunca usa Update.
    ///
    /// Alguns eventos do jogo são de instância (ex.: QuestManager, SuitHealingSystem) e essas instâncias
    /// podem ser recriadas ao trocar de cena. Por isso existe um "laço de vínculo": enquanto o Tracker NÃO
    /// estiver vinculado, ele tenta se vincular em intervalos curtos; depois de vinculado, só confere
    /// (a cada 'bindingCheckInterval') se a fonte ainda existe. Custo desprezível e fora do Update.
    /// </summary>
    public abstract class AchievementTrackerBase : MonoBehaviour
    {
        [Header("Vínculo com o Jogo")]
        [Tooltip("Intervalo (segundos, tempo real) para tentar se vincular às fontes de eventos do jogo.")]
        [Min(0.1f)]
        public float bindingCheckInterval = 1f;

        private Coroutine bindingLoop;

        /// <summary>ID da conquista rastreada (deve existir em AchievementIds).</summary>
        protected abstract string AchievementId { get; }

        /// <summary>True quando a conquista já foi desbloqueada (o Tracker pode ignorar eventos).</summary>
        protected bool IsAchievementDone =>
            AchievementService.HasInstance && AchievementService.Instance.IsUnlocked(AchievementId);

        protected virtual void OnEnable()
        {
            SceneManager.sceneLoaded += HandleSceneLoaded;
            SubscribeStaticSources();
            bindingLoop = StartCoroutine(BindingLoop());
        }

        protected virtual void OnDisable()
        {
            SceneManager.sceneLoaded -= HandleSceneLoaded;
            UnsubscribeStaticSources();
            UnbindInstanceSources();

            if (bindingLoop != null)
            {
                StopCoroutine(bindingLoop);
                bindingLoop = null;
            }
        }

        /// <summary>Inscreve-se em eventos estáticos do jogo (sempre disponíveis).</summary>
        protected virtual void SubscribeStaticSources() { }

        /// <summary>Remove a inscrição dos eventos estáticos.</summary>
        protected virtual void UnsubscribeStaticSources() { }

        /// <summary>True se todas as fontes de instância necessárias estão vinculadas e vivas.</summary>
        protected virtual bool AreInstanceSourcesBound() => true;

        /// <summary>Tenta se inscrever em eventos de instância (QuestManager, SuitHealingSystem, etc.).</summary>
        protected virtual void TryBindInstanceSources() { }

        /// <summary>Remove a inscrição dos eventos de instância.</summary>
        protected virtual void UnbindInstanceSources() { }

        /// <summary>Chamado após cada carregamento de cena (útil para zerar estados temporários).</summary>
        protected virtual void OnSceneChanged(Scene scene) { }

        protected void ReportProgress(int amount = 1)
        {
            if (AchievementService.HasInstance) AchievementService.Instance.AddProgress(AchievementId, amount);
        }

        protected void ReportProgressAtLeast(int value)
        {
            if (AchievementService.HasInstance) AchievementService.Instance.SetProgressAtLeast(AchievementId, value);
        }

        protected void ReportUnlock()
        {
            if (AchievementService.HasInstance) AchievementService.Instance.Unlock(AchievementId);
        }

        private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            OnSceneChanged(scene);

            // Instâncias da cena anterior podem ter sido destruídas: força um novo vínculo.
            UnbindInstanceSources();
            TryBindInstanceSources();
        }

        private IEnumerator BindingLoop()
        {
            WaitForSecondsRealtime wait = new WaitForSecondsRealtime(bindingCheckInterval);
            while (true)
            {
                if (!AreInstanceSourcesBound())
                {
                    UnbindInstanceSources();
                    TryBindInstanceSources();
                }
                yield return wait;
            }
        }
    }
}
