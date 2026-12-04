using UnityEngine;

namespace LeavingPlerotus.TraineeChallenge.Achievements
{
    /// <summary>
    /// Categoria temática da conquista (usada futuramente para agrupar a aba do Menu Principal).
    /// </summary>
    public enum AchievementCategory
    {
        Combat,
        Exploration,
        Infusion,
        EptinhoBond,
        Survival
    }

    /// <summary>
    /// Dados de uma conquista permanente de conta (meta-progressão).
    /// Não contém lógica de rastreamento: quem reporta progresso são os Trackers, de forma desacoplada.
    /// </summary>
    [CreateAssetMenu(
        fileName = "Achievement_New",
        menuName = "Leaving Plerotus/Trainee Challenge/Achievement Definition")]
    public class AchievementDefinition : ScriptableObject
    {
        [Header("Identificação")]
        [Tooltip("ID único e permanente (mesmo 'API Name' do Steamworks). Ex.: ACH_REFLEX_PROTOCOL.")]
        public string achievementId;

        [Tooltip("Título exibido no card de desbloqueio e na futura aba do Menu Principal.")]
        public string title;

        [TextArea(2, 4)]
        [Tooltip("Descrição curta do objetivo exibida no card.")]
        public string description;

        [Header("Visual")]
        [Tooltip("Ícone exibido no card de desbloqueio. Se vazio, o card usa um ícone genérico.")]
        public Sprite icon;

        [Tooltip("Cor de destaque da borda/ícone do card.")]
        public Color accentColor = new Color(0.55f, 0.72f, 0.92f, 1f);

        [Header("Regras")]
        [Tooltip("Categoria temática da conquista.")]
        public AchievementCategory category = AchievementCategory.Combat;

        [Tooltip("Valor necessário para desbloquear (1 = conquista instantânea; >1 = conquista com contador).")]
        [Min(1)]
        public int targetValue = 1;

        [Tooltip("Se marcado, a conquista fica oculta na lista até ser desbloqueada.")]
        public bool isHidden = false;

        /// <summary>
        /// Cria uma definição em memória (usada quando nenhum banco de dados foi configurado no Inspector).
        /// </summary>
        public static AchievementDefinition CreateRuntime(
            string id,
            string title,
            string description,
            AchievementCategory category,
            int targetValue,
            Color accentColor)
        {
            AchievementDefinition definition = CreateInstance<AchievementDefinition>();
            definition.name = id;
            definition.achievementId = id;
            definition.title = title;
            definition.description = description;
            definition.category = category;
            definition.targetValue = Mathf.Max(1, targetValue);
            definition.accentColor = accentColor;
            definition.hideFlags = HideFlags.DontSave;
            return definition;
        }
    }
}
