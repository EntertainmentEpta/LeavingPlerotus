using UnityEngine;
using UnityEngine.SceneManagement;

namespace LeavingPlerotus.TraineeChallenge.Achievements
{
    /// <summary>
    /// Suit Overdose / Emergency Reserves: usar N cápsulas de cura do traje em UMA única run.
    ///
    /// Como detecta o uso de uma cápsula (sem alterar o SuitHealingSystem):
    ///   Ao apertar [Q], o SuitHealingSystem tira exatamente 1 slot e dispara OnHealingStateChanged
    ///   SEM mudar a Biomassa. Já os resets (morte/respawn/debug) zeram os slots junto com a Biomassa.
    ///   Então: "slots caíram exatamente 1 e a Biomassa ficou igual" = 1 cápsula usada.
    ///
    /// Como detecta o limite da run:
    ///   - Ao carregar uma cena sem LevelGenerator (Base/Menu), a run acabou: contador zera.
    ///   - Se a seed da run (RunManager.MasterSeed) mudar entre usos, é uma run nova: contador zera.
    ///   O contador da run é temporário; só a conquista desbloqueada é salva.
    /// </summary>
    public class SuitOverdoseTracker : AchievementTrackerBase
    {
        private SuitHealingSystem boundHealing;
        private int lastStoredSlots = -1;
        private float lastBiomass = -1f;

        private int capsulesUsedThisRun;
        private int trackedRunSeed;
        private bool hasTrackedRunSeed;

        protected override string AchievementId => AchievementIds.SuitOverdose;

        /// <summary>Cápsulas usadas na run atual (exibido no Inspector/Sandbox para depuração).</summary>
        public int CapsulesUsedThisRun => capsulesUsedThisRun;

        protected override bool AreInstanceSourcesBound() =>
            boundHealing != null && boundHealing == SuitHealingSystem.Instance;

        protected override void TryBindInstanceSources()
        {
            boundHealing = SuitHealingSystem.Instance;
            if (boundHealing == null) return;

            boundHealing.OnHealingStateChanged += HandleHealingStateChanged;
            lastStoredSlots = boundHealing.StoredSlots;
            lastBiomass = boundHealing.CurrentBiomass;
        }

        protected override void UnbindInstanceSources()
        {
            if (boundHealing != null) boundHealing.OnHealingStateChanged -= HandleHealingStateChanged;
            boundHealing = null;
            lastStoredSlots = -1;
            lastBiomass = -1f;
        }

        protected override void OnSceneChanged(Scene scene)
        {
            // Cena sem gerador de níveis = Base/Menu: a run terminou (morte, extração ou vitória).
            if (FindFirstObjectByType<LevelGenerator>() == null)
            {
                ResetRunCounter();
            }
        }

        private void HandleHealingStateChanged(int storedSlots, int maxSlots, float biomass)
        {
            bool isCapsuleUse = lastStoredSlots >= 0 &&
                                storedSlots == lastStoredSlots - 1 &&
                                Mathf.Approximately(biomass, lastBiomass);

            lastStoredSlots = storedSlots;
            lastBiomass = biomass;

            if (!isCapsuleUse || IsAchievementDone) return;

            CheckRunIdentity();
            capsulesUsedThisRun++;
            ReportProgressAtLeast(capsulesUsedThisRun);
        }

        /// <summary>
        /// Zera o contador se a seed da run mudou desde o último uso registrado.
        /// </summary>
        private void CheckRunIdentity()
        {
            if (RunManager.instance == null) return;

            int seed = RunManager.instance.MasterSeed;
            if (hasTrackedRunSeed && seed != trackedRunSeed)
            {
                capsulesUsedThisRun = 0;
            }

            trackedRunSeed = seed;
            hasTrackedRunSeed = true;
        }

        private void ResetRunCounter()
        {
            capsulesUsedThisRun = 0;
            hasTrackedRunSeed = false;
        }
    }
}
