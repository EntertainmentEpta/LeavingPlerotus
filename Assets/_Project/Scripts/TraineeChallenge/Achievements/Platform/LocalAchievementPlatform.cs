using UnityEngine;

namespace LeavingPlerotus.TraineeChallenge.Achievements
{
    /// <summary>
    /// Plataforma padrão: não envia nada para fora, apenas registra no Console.
    /// O progresso real fica no AchievementProgressStore.
    /// </summary>
    public class LocalAchievementPlatform : IAchievementPlatform
    {
        private readonly bool verboseLogs;

        public LocalAchievementPlatform(bool verboseLogs)
        {
            this.verboseLogs = verboseLogs;
        }

        public string PlatformName => "Local";

        public void ReportProgress(string achievementId, int progress, int target)
        {
            if (verboseLogs) Debug.Log($"[Achievements] Progresso {achievementId}: {progress}/{target}");
        }

        public void Unlock(string achievementId)
        {
            if (verboseLogs) Debug.Log($"[Achievements] 🏆 Desbloqueada: {achievementId}");
        }

        public void ResetAll()
        {
            if (verboseLogs) Debug.Log("[Achievements] Progresso local resetado.");
        }
    }
}
