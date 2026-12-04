using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LeavingPlerotus.TraineeChallenge.Achievements
{
    /// <summary>
    /// Reflex Protocol: N esquivas perfeitas seguidas, sem sofrer dano entre elas.
    ///
    /// Como detecta (sem alterar o DashM):
    ///   O DashM.TriggerPerfectDodge() concede Biomassa ao traje (SuitHealingSystem.AddBiomass),
    ///   o que dispara SuitHealingSystem.OnHealingStateChanged. Logo em seguida ele inicia a rotina de
    ///   bullet time, que deixa DashM.IsPerfectDodgeInvulnerable = true.
    ///   Ao receber o evento, este Tracker espera 1 frame e confere esse estado público.
    ///   Para não contar duas vezes a mesma esquiva (ex.: abates durante o bullet time também dão Biomassa),
    ///   a janela atual fica "consumida" até a invulnerabilidade da esquiva acabar.
    /// </summary>
    public class ReflexProtocolTracker : AchievementTrackerBase
    {
        [Header("Regras")]
        [Tooltip("Tempo máximo (segundos, tempo real) monitorando o fim da janela de invulnerabilidade de uma esquiva.")]
        [Min(0.5f)]
        public float maxDodgeWindowSeconds = 3f;

        private SuitHealingSystem boundHealing;
        private bool isCheckPending;
        private bool isCurrentWindowCounted;
        private int currentStreak;

        protected override string AchievementId => AchievementIds.ReflexProtocol;

        protected override void SubscribeStaticSources()
        {
            PlayerHealth.OnPlayerDamaged += HandlePlayerDamaged;
        }

        protected override void UnsubscribeStaticSources()
        {
            PlayerHealth.OnPlayerDamaged -= HandlePlayerDamaged;
        }

        protected override bool AreInstanceSourcesBound() =>
            boundHealing != null && boundHealing == SuitHealingSystem.Instance;

        protected override void TryBindInstanceSources()
        {
            boundHealing = SuitHealingSystem.Instance;
            if (boundHealing != null) boundHealing.OnHealingStateChanged += HandleHealingStateChanged;
        }

        protected override void UnbindInstanceSources()
        {
            if (boundHealing != null) boundHealing.OnHealingStateChanged -= HandleHealingStateChanged;
            boundHealing = null;
        }

        protected override void OnSceneChanged(Scene scene)
        {
            currentStreak = 0;
            isCheckPending = false;
            isCurrentWindowCounted = false;
        }

        private void HandlePlayerDamaged(int damage, GameObject attacker)
        {
            // Sofrer dano quebra a sequência.
            currentStreak = 0;
        }

        private void HandleHealingStateChanged(int storedSlots, int maxSlots, float biomass)
        {
            if (IsAchievementDone || isCheckPending || isCurrentWindowCounted) return;
            if (DashM.Instance == null || !isActiveAndEnabled) return;

            StartCoroutine(ConfirmPerfectDodgeNextFrame());
        }

        private IEnumerator ConfirmPerfectDodgeNextFrame()
        {
            isCheckPending = true;
            yield return null;
            isCheckPending = false;

            DashM dash = DashM.Instance;
            if (dash == null || !dash.IsPerfectDodgeInvulnerable) yield break;

            isCurrentWindowCounted = true;
            currentStreak++;
            ReportProgressAtLeast(currentStreak);

            yield return WaitForDodgeWindowToEnd(dash);
            isCurrentWindowCounted = false;
        }

        /// <summary>
        /// Acompanha (por no máximo alguns segundos) o fim da invulnerabilidade da esquiva já contada.
        /// </summary>
        private IEnumerator WaitForDodgeWindowToEnd(DashM dash)
        {
            float deadline = Time.unscaledTime + maxDodgeWindowSeconds;
            while (dash != null && dash.IsPerfectDodgeInvulnerable && Time.unscaledTime < deadline)
            {
                yield return null;
            }
        }
    }
}
