using System.Collections.Generic;
using UnityEngine;

namespace LeavingPlerotus.TraineeChallenge.Achievements
{
    /// <summary>
    /// Banco com todas as conquistas do jogo. É a única referência que o AchievementService precisa.
    /// </summary>
    [CreateAssetMenu(
        fileName = "AchievementDatabase",
        menuName = "Leaving Plerotus/Trainee Challenge/Achievement Database")]
    public class AchievementDatabase : ScriptableObject
    {
        /// <summary>
        /// Nome do asset dentro da pasta Resources do desafio (sem extensão).
        /// </summary>
        public const string ResourceName = "AchievementDatabase";

        [Tooltip("Lista de todas as conquistas registradas.")]
        public List<AchievementDefinition> achievements = new List<AchievementDefinition>();

        /// <summary>
        /// Procura uma conquista pelo ID. Retorna null se não existir.
        /// </summary>
        public AchievementDefinition FindById(string achievementId)
        {
            if (string.IsNullOrEmpty(achievementId)) return null;

            for (int i = 0; i < achievements.Count; i++)
            {
                AchievementDefinition definition = achievements[i];
                if (definition != null && definition.achievementId == achievementId) return definition;
            }
            return null;
        }

        /// <summary>
        /// Carrega o banco configurado no projeto (com os ícones). Funciona em qualquer cena, sem prefab nem referência.
        /// Se o asset não existir, usa o banco padrão em memória.
        /// </summary>
        public static AchievementDatabase LoadOrCreateDefault()
        {
            AchievementDatabase database = Resources.Load<AchievementDatabase>(ResourceName);
            return database != null ? database : CreateDefault();
        }

        /// <summary>
        /// Cria o banco padrão em memória com as 5 conquistas do desafio.
        /// Garante que o sistema funcione mesmo sem nenhum asset configurado no projeto.
        /// </summary>
        public static AchievementDatabase CreateDefault()
        {
            AchievementDatabase database = CreateInstance<AchievementDatabase>();
            database.name = "AchievementDatabase_Runtime";
            database.hideFlags = HideFlags.DontSave;

            database.achievements.Add(AchievementDefinition.CreateRuntime(
                AchievementIds.ReflexProtocol,
                "Reflex Protocol",
                "Execute 3 esquivas perfeitas seguidas em combate sem sofrer dano.",
                AchievementCategory.Combat,
                3,
                new Color(0.35f, 0.85f, 1f, 1f)));

            database.achievements.Add(AchievementDefinition.CreateRuntime(
                AchievementIds.UntouchableExplorer,
                "Untouchable Explorer",
                "Limpe uma sala de combate inteira sem sofrer dano no traje.",
                AchievementCategory.Exploration,
                1,
                new Color(0.55f, 1f, 0.6f, 1f)));

            database.achievements.Add(AchievementDefinition.CreateRuntime(
                AchievementIds.ApexInfusion,
                "Apex Infusion",
                "Infunda uma parte de monstro rara (Tier 3 ou Tier 4) no traje.",
                AchievementCategory.Infusion,
                1,
                new Color(1f, 0.82f, 0.25f, 1f)));

            database.achievements.Add(AchievementDefinition.CreateRuntime(
                AchievementIds.GoodBoysProtocol,
                "Good Boy's Protocol",
                "Conclua 5 diretrizes do Eptinho.",
                AchievementCategory.EptinhoBond,
                5,
                new Color(0.75f, 0.6f, 1f, 1f)));

            database.achievements.Add(AchievementDefinition.CreateRuntime(
                AchievementIds.SuitOverdose,
                "Suit Overdose",
                "Use 10 cápsulas de cura do traje em uma única run.",
                AchievementCategory.Survival,
                10,
                new Color(0.3f, 1f, 0.55f, 1f)));

            return database;
        }
    }
}
