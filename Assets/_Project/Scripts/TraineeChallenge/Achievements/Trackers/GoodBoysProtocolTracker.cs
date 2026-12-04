using UnityEngine;

namespace LeavingPlerotus.TraineeChallenge.Achievements
{
    /// <summary>
    /// Good Boy's Protocol: concluir uma meta de diretrizes/missões do Eptinho (meta definida em targetValue da conquista).
    ///
    /// Como detecta (sem alterar o QuestManager):
    ///   Escuta QuestManager.QuestCompletedEvent e QuestManager.StateChanged e usa como fonte da verdade a lista
    ///   PersistentSaveData.completedQuestIds (somente leitura). Assim missões concluídas ANTES deste sistema
    ///   existir também contam, e nunca há contagem dupla.
    ///   Importante: QuestManager.Instance cria um QuestManager se não existir, por isso só o acessamos
    ///   quando QuestManager.HasInstance for verdadeiro.
    /// </summary>
    public class GoodBoysProtocolTracker : AchievementTrackerBase
    {
        private QuestManager boundQuestManager;

        protected override string AchievementId => AchievementIds.GoodBoysProtocol;

        protected override bool AreInstanceSourcesBound() =>
            boundQuestManager != null && QuestManager.HasInstance && QuestManager.Instance == boundQuestManager;

        protected override void TryBindInstanceSources()
        {
            if (!QuestManager.HasInstance) return;

            boundQuestManager = QuestManager.Instance;
            boundQuestManager.QuestCompletedEvent += HandleQuestCompleted;
            boundQuestManager.StateChanged += HandleQuestStateChanged;

            SyncFromSave();
        }

        protected override void UnbindInstanceSources()
        {
            if (boundQuestManager != null)
            {
                boundQuestManager.QuestCompletedEvent -= HandleQuestCompleted;
                boundQuestManager.StateChanged -= HandleQuestStateChanged;
            }
            boundQuestManager = null;
        }

        private void HandleQuestCompleted(QuestData quest)
        {
            SyncFromSave();
        }

        private void HandleQuestStateChanged()
        {
            SyncFromSave();
        }

        /// <summary>
        /// Lê quantas diretrizes já foram concluídas no save ativo e repassa ao serviço (nunca diminui).
        /// </summary>
        private void SyncFromSave()
        {
            if (IsAchievementDone || boundQuestManager == null || !boundQuestManager.IsInitialized) return;

            // Com o QuestManager inicializado o SaveManager já existe; o getter não criará nada novo.
            SaveManager saveManager = SaveManager.instance;
            PersistentSaveData save = saveManager != null ? saveManager.CachedData : null;
            if (save == null || save.completedQuestIds == null) return;

            ReportProgressAtLeast(save.completedQuestIds.Count);
        }
    }
}
