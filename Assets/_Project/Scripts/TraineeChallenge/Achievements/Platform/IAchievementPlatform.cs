namespace LeavingPlerotus.TraineeChallenge.Achievements
{
    /// <summary>
    /// Ponte para plataformas externas de conquistas (Steam, etc.).
    /// O AchievementService só conversa com esta interface, então trocar de plataforma não exige mudar o núcleo.
    /// </summary>
    public interface IAchievementPlatform
    {
        /// <summary>Nome legível da plataforma (para logs).</summary>
        string PlatformName { get; }

        /// <summary>Informa o progresso de uma conquista com contador (ex.: 3/10).</summary>
        void ReportProgress(string achievementId, int progress, int target);

        /// <summary>Marca a conquista como desbloqueada na plataforma.</summary>
        void Unlock(string achievementId);

        /// <summary>Limpa as conquistas na plataforma (apenas debug/Sandbox).</summary>
        void ResetAll();
    }
}
