namespace LeavingPlerotus.TraineeChallenge.Achievements
{
    /// <summary>
    /// IDs fixos das conquistas. São os mesmos "API Names" que serão cadastrados no painel do Steamworks,
    /// por isso nunca devem ser renomeados depois de publicados.
    /// </summary>
    public static class AchievementIds
    {
        /// <summary>Sequência de esquivas perfeitas em combate.</summary>
        public const string ReflexProtocol = "ACH_REFLEX_PROTOCOL";

        /// <summary>Limpar uma sala de combate inteira sem sofrer dano.</summary>
        public const string UntouchableExplorer = "ACH_UNTOUCHABLE_EXPLORER";

        /// <summary>Infundir uma parte de monstro rara (Tier 3 ou Tier 4).</summary>
        public const string ApexInfusion = "ACH_APEX_INFUSION";

        /// <summary>Concluir uma meta de diretrizes/missões do Eptinho.</summary>
        public const string GoodBoysProtocol = "ACH_GOOD_BOYS_PROTOCOL";

        /// <summary>Usar várias cápsulas de cura do traje em uma única run.</summary>
        public const string SuitOverdose = "ACH_SUIT_OVERDOSE";
    }
}
