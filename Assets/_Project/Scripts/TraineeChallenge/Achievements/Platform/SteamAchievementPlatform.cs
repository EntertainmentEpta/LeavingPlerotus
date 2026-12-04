// Só compila quando o Steamworks.NET estiver instalado e o símbolo STEAMWORKS_NET estiver definido
// em Project Settings > Player > Scripting Define Symbols. Até lá, o jogo usa LocalAchievementPlatform.
#if STEAMWORKS_NET
using Steamworks;
using UnityEngine;

namespace LeavingPlerotus.TraineeChallenge.Achievements
{
    /// <summary>
    /// Integração com os Steam Achievements via Steamworks.NET.
    /// Os IDs de AchievementIds devem ser cadastrados com o mesmo "API Name" no painel do Steamworks.
    /// Conquistas com contador usam IndicateAchievementProgress (barra de progresso na Steam).
    /// </summary>
    public class SteamAchievementPlatform : IAchievementPlatform
    {
        public string PlatformName => "Steam";

        public void ReportProgress(string achievementId, int progress, int target)
        {
            if (!SteamManagerIsReady() || target <= 1 || progress >= target) return;
            SteamUserStats.IndicateAchievementProgress(achievementId, (uint)progress, (uint)target);
        }

        public void Unlock(string achievementId)
        {
            if (!SteamManagerIsReady()) return;
            SteamUserStats.SetAchievement(achievementId);
            SteamUserStats.StoreStats();
        }

        public void ResetAll()
        {
            if (!SteamManagerIsReady()) return;
            SteamUserStats.ResetAllStats(true);
            SteamUserStats.StoreStats();
        }

        private static bool SteamManagerIsReady()
        {
            try
            {
                return SteamAPI.IsSteamRunning();
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"[Achievements] Steam indisponível: {e.Message}");
                return false;
            }
        }
    }
}
#endif
