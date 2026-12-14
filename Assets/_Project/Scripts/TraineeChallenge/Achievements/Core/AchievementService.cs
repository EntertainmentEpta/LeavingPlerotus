using System;
using System.Collections.Generic;
using UnityEngine;

namespace LeavingPlerotus.TraineeChallenge.Achievements
{
    /// <summary>
    /// Núcleo do sistema de Conquistas Globais (meta-progressão de conta).
    ///
    /// - Não conhece nenhum sistema do jogo: só recebe progresso dos Trackers e avisa a UI por eventos C#.
    /// - Não usa Update: todo o fluxo é dirigido por eventos.
    /// - Desbloqueio idempotente: cada conquista é anunciada apenas uma vez por conta.
    /// - Separado das Missões do Eptinho: não interfere no QuestManager nem no HUD de missões.
    /// </summary>
    [DefaultExecutionOrder(-200)]
    public class AchievementService : MonoBehaviour
    {
        public static AchievementService Instance { get; private set; }
        public static bool HasInstance => Instance != null;

        [Header("Dados")]
        [Tooltip("Banco de conquistas. Se vazio, carrega o AchievementDatabase da pasta Resources do desafio (com os ícones).")]
        public AchievementDatabase database;

        [Header("Persistência")]
        [Tooltip("Nome do arquivo JSON salvo em Application.persistentDataPath.")]
        public string saveFileName = AchievementProgressStore.DefaultFileName;

        [Header("Debug")]
        [Tooltip("Mostra no Console cada progresso e desbloqueio.")]
        public bool verboseLogs = true;

        /// <summary>Disparado uma única vez quando uma conquista é desbloqueada.</summary>
        public event Action<AchievementDefinition> OnAchievementUnlocked;

        /// <summary>Disparado quando o contador de uma conquista muda (definição, progresso atual).</summary>
        public event Action<AchievementDefinition, int> OnProgressChanged;

        private AchievementProgressStore store;
        private IAchievementPlatform platform;

        public IReadOnlyList<AchievementDefinition> Definitions =>
            database != null ? database.achievements : (IReadOnlyList<AchievementDefinition>)Array.Empty<AchievementDefinition>();

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            if (transform.parent == null) DontDestroyOnLoad(gameObject);

            if (database == null) database = AchievementDatabase.LoadOrCreateDefault();

            store = new AchievementProgressStore(saveFileName);
            store.Load();
            platform = CreatePlatform();
            SyncUnlockedToPlatform();

            if (verboseLogs)
            {
                Debug.Log($"[Achievements] Serviço iniciado ({platform.PlatformName}) com {database.achievements.Count} conquistas. Save: {store.FilePath}");
            }
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            Instance = null;
        }

        // ─────────────────────────────────────────────────────────────
        // API PÚBLICA (usada pelos Trackers)
        // ─────────────────────────────────────────────────────────────

        /// <summary>
        /// Soma progresso ao contador da conquista e desbloqueia ao atingir a meta.
        /// </summary>
        public void AddProgress(string achievementId, int amount = 1)
        {
            if (amount <= 0) return;
            if (!TryGetOpenAchievement(achievementId, out AchievementDefinition definition, out AchievementProgressEntry entry)) return;

            ApplyProgress(definition, entry, entry.progress + amount);
        }

        /// <summary>
        /// Garante que o progresso seja pelo menos 'value' (útil para contadores que já existem no save do jogo).
        /// Nunca diminui o progresso salvo.
        /// </summary>
        public void SetProgressAtLeast(string achievementId, int value)
        {
            if (!TryGetOpenAchievement(achievementId, out AchievementDefinition definition, out AchievementProgressEntry entry)) return;
            if (value <= entry.progress) return;

            ApplyProgress(definition, entry, value);
        }

        /// <summary>
        /// Desbloqueia imediatamente, independente do contador.
        /// </summary>
        public void Unlock(string achievementId)
        {
            if (!TryGetOpenAchievement(achievementId, out AchievementDefinition definition, out AchievementProgressEntry entry)) return;

            ApplyProgress(definition, entry, definition.targetValue);
        }

        public bool IsUnlocked(string achievementId)
        {
            return store != null && !string.IsNullOrEmpty(achievementId) && store.GetOrCreate(achievementId).isUnlocked;
        }

        public int GetProgress(string achievementId)
        {
            return store != null && !string.IsNullOrEmpty(achievementId) ? store.GetOrCreate(achievementId).progress : 0;
        }

        public AchievementDefinition GetDefinition(string achievementId)
        {
            return database != null ? database.FindById(achievementId) : null;
        }

        /// <summary>
        /// Apaga todo o progresso (Sandbox/debug). Não é chamado em nenhum fluxo do jogo.
        /// </summary>
        [ContextMenu("Debug/Resetar todas as conquistas")]
        public void ResetAllProgress()
        {
            store?.ResetAll();
            platform?.ResetAll();
        }

        // ─────────────────────────────────────────────────────────────
        // INTERNO
        // ─────────────────────────────────────────────────────────────

        private bool TryGetOpenAchievement(
            string achievementId,
            out AchievementDefinition definition,
            out AchievementProgressEntry entry)
        {
            entry = null;
            definition = GetDefinition(achievementId);

            if (definition == null)
            {
                if (verboseLogs) Debug.LogWarning($"[Achievements] Conquista '{achievementId}' não existe no banco.");
                return false;
            }

            entry = store.GetOrCreate(achievementId);
            return !entry.isUnlocked;
        }

        private void ApplyProgress(AchievementDefinition definition, AchievementProgressEntry entry, int newProgress)
        {
            int target = Mathf.Max(1, definition.targetValue);
            entry.progress = Mathf.Clamp(newProgress, 0, target);

            bool reachedTarget = entry.progress >= target;
            if (reachedTarget)
            {
                entry.isUnlocked = true;
                entry.unlockedAtUtc = DateTime.UtcNow.ToString("o");
            }

            store.Save();

            platform.ReportProgress(definition.achievementId, entry.progress, target);
            OnProgressChanged?.Invoke(definition, entry.progress);

            if (!reachedTarget) return;

            platform.Unlock(definition.achievementId);
            OnAchievementUnlocked?.Invoke(definition);
        }

        /// <summary>
        /// Reenvia para a plataforma as conquistas já desbloqueadas localmente
        /// (ex.: conquistadas offline antes da Steam estar disponível).
        /// </summary>
        private void SyncUnlockedToPlatform()
        {
            // A plataforma local já lê o mesmo JSON; reenviar só faz sentido para plataformas externas.
            if (platform is LocalAchievementPlatform) return;

            for (int i = 0; i < database.achievements.Count; i++)
            {
                AchievementDefinition definition = database.achievements[i];
                if (definition != null && store.GetOrCreate(definition.achievementId).isUnlocked)
                {
                    platform.Unlock(definition.achievementId);
                }
            }
        }

        private IAchievementPlatform CreatePlatform()
        {
#if STEAMWORKS_NET
            return new SteamAchievementPlatform();
#else
            return new LocalAchievementPlatform(verboseLogs);
#endif
        }
    }
}
