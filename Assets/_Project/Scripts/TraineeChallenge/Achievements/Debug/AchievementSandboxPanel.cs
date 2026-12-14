using UnityEngine;

namespace LeavingPlerotus.TraineeChallenge.Achievements
{
    /// <summary>
    /// Painel de testes das conquistas. No Editor e em Development Builds ele é adicionado automaticamente
    /// pelo AchievementSystemBootstrap (não existe em builds de release).
    ///
    /// O único atalho é F11, que abre e fecha o painel; todas as ações são botões clicáveis.
    /// Com o painel fechado, nada aparece na tela. Com ele aberto, o cursor fica livre para clicar.
    /// Também há entradas de menu de contexto (botão direito no componente) para desbloquear cada conquista.
    /// </summary>
    public class AchievementSandboxPanel : MonoBehaviour
    {
        [Header("Atalho")]
        [Tooltip("Tecla que abre e fecha o painel de testes (F11 não é usada pelo jogo).")]
        public KeyCode togglePanelKey = KeyCode.F11;

        private bool isOpen;
        private bool previousCursorVisible;
        private CursorLockMode previousCursorLockState;
        private string lastAction = "";

        // Input de debug só existe nesta ferramenta de testes; o sistema de conquistas em si não usa Update.
        private void Update()
        {
            if (Input.GetKeyDown(togglePanelKey)) SetOpen(!isOpen);
        }

        private void LateUpdate()
        {
            // O jogo pode travar o cursor de novo durante a partida; sem ele não dá para clicar nos botões.
            if (isOpen) FreeCursor();
        }

        private void OnDisable()
        {
            SetOpen(false);
        }

        private void SetOpen(bool open)
        {
            if (isOpen == open) return;
            isOpen = open;

            if (open)
            {
                previousCursorVisible = Cursor.visible;
                previousCursorLockState = Cursor.lockState;
                FreeCursor();
            }
            else
            {
                Cursor.visible = previousCursorVisible;
                Cursor.lockState = previousCursorLockState;
            }
        }

        private static void FreeCursor()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        [ContextMenu("Sandbox/Esquiva Perfeita real (DashM)")]
        public void TriggerRealPerfectDodge()
        {
            if (DashM.Instance != null)
            {
                DashM.Instance.DebugTriggerPerfectDodge();
                Report("Esquiva perfeita disparada (DashM).");
            }
            else
            {
                Report("DashM não encontrado na cena — entre numa cena com o jogador.", true);
            }
        }

        [ContextMenu("Sandbox/+1 slot de cura (SuitHealingSystem)")]
        public void FillHealingSlot()
        {
            if (SuitHealingSystem.Instance != null)
            {
                SuitHealingSystem.Instance.FillBiomass();
                Report("+1 slot de cura. Use [Q] para gastar a cápsula.");
            }
            else
            {
                Report("SuitHealingSystem não encontrado na cena — entre numa cena com o jogador.", true);
            }
        }

        [ContextMenu("Sandbox/Pré-visualizar todos os cards")]
        public void PreviewAllToasts()
        {
            AchievementToastQueue queue = FindFirstObjectByType<AchievementToastQueue>();
            if (queue == null || !AchievementService.HasInstance)
            {
                Report("Fila de cards ou serviço não encontrado.", true);
                return;
            }

            foreach (AchievementDefinition definition in AchievementService.Instance.Definitions)
            {
                queue.Enqueue(definition, true);
            }
            Report("Pré-visualizando todos os cards.");
        }

        [ContextMenu("Sandbox/Resetar progresso")]
        public void ResetProgress()
        {
            if (!AchievementService.HasInstance) return;
            AchievementService.Instance.ResetAllProgress();
            Report("Progresso de conquistas resetado.");
        }

        [ContextMenu("Sandbox/Desbloquear Reflex Protocol")]
        private void UnlockReflexProtocol() => ForceUnlock(AchievementIds.ReflexProtocol);

        [ContextMenu("Sandbox/Desbloquear Untouchable Explorer")]
        private void UnlockUntouchableExplorer() => ForceUnlock(AchievementIds.UntouchableExplorer);

        [ContextMenu("Sandbox/Desbloquear Apex Infusion")]
        private void UnlockApexInfusion() => ForceUnlock(AchievementIds.ApexInfusion);

        [ContextMenu("Sandbox/Desbloquear Good Boy's Protocol")]
        private void UnlockGoodBoysProtocol() => ForceUnlock(AchievementIds.GoodBoysProtocol);

        [ContextMenu("Sandbox/Desbloquear Suit Overdose")]
        private void UnlockSuitOverdose() => ForceUnlock(AchievementIds.SuitOverdose);

        private static void ForceUnlock(string achievementId)
        {
            if (AchievementService.HasInstance) AchievementService.Instance.Unlock(achievementId);
        }

        private void Report(string message, bool isWarning = false)
        {
            lastAction = message;
            if (isWarning) Debug.LogWarning($"[Achievements Sandbox] {message}");
            else Debug.Log($"[Achievements Sandbox] {message}");
        }

        private void OnGUI()
        {
            if (!isOpen || !AchievementService.HasInstance) return;

            AchievementService service = AchievementService.Instance;
            GUILayout.BeginArea(new Rect(Screen.width - 350f, 10f, 340f, 330f), GUI.skin.box);
            GUILayout.Label($"CONQUISTAS — painel de testes  ({togglePanelKey} fecha)");

            foreach (AchievementDefinition definition in service.Definitions)
            {
                if (definition == null) continue;
                bool unlocked = service.IsUnlocked(definition.achievementId);
                int progress = service.GetProgress(definition.achievementId);

                GUILayout.BeginHorizontal();
                GUILayout.Label($"{(unlocked ? "[X]" : "[ ]")} {definition.title}  {progress}/{definition.targetValue}");
                if (!unlocked && GUILayout.Button("Liberar", GUILayout.Width(64f))) ForceUnlock(definition.achievementId);
                GUILayout.EndHorizontal();
            }

            GUILayout.Space(6f);
            if (GUILayout.Button("Esquiva perfeita real")) TriggerRealPerfectDodge();
            if (GUILayout.Button("+1 slot de cura  (depois aperte Q)")) FillHealingSlot();
            if (GUILayout.Button("Pré-visualizar cards")) PreviewAllToasts();
            if (GUILayout.Button("Resetar progresso")) ResetProgress();

            if (!string.IsNullOrEmpty(lastAction)) GUILayout.Label(lastAction);
            GUILayout.EndArea();
        }
    }
}
