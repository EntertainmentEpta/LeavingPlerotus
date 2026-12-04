using UnityEngine;

namespace LeavingPlerotus.TraineeChallenge.Achievements
{
    /// <summary>
    /// Painel de testes das conquistas. No Editor e em Development Builds ele é adicionado automaticamente
    /// pelo AchievementSystemBootstrap (não existe em builds de release).
    ///
    /// Atalhos (escolhidos para NÃO colidir com F1-F5, F8, F9 e F12, que já são usados pelo jogo):
    ///   F6          → Esquiva Perfeita real via DashM.DebugTriggerPerfectDodge() (aperte 3x, com ~2s entre elas)
    ///   F7          → +1 slot de cura via SuitHealingSystem.FillBiomass() (depois use [Q] para gastar a cápsula)
    ///   F10         → Pré-visualiza a fila com todos os cards (não salva progresso)
    ///   F11         → Abre/fecha o painel com progresso e botões clicáveis
    ///   Shift + F10 → Reseta todo o progresso de conquistas
    /// Também há entradas de menu de contexto (botão direito no componente) para desbloquear cada conquista.
    /// </summary>
    public class AchievementSandboxPanel : MonoBehaviour
    {
        [Header("Atalhos")]
        public KeyCode perfectDodgeKey = KeyCode.F6;
        public KeyCode fillHealingSlotKey = KeyCode.F7;
        public KeyCode previewToastsKey = KeyCode.F10;
        public KeyCode toggleOverlayKey = KeyCode.F11;

        [Tooltip("Reset exige Shift + esta tecla, para evitar apagar o progresso sem querer.")]
        public KeyCode resetProgressKey = KeyCode.F10;

        [Header("Overlay")]
        [Tooltip("Exibe o painel com a lista de conquistas, progresso e botões de teste.")]
        public bool showOverlay = false;

        private string lastAction = "";

        // Input de debug só existe nesta ferramenta de testes; o sistema de conquistas em si não usa Update.
        private void Update()
        {
            bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);

            if (shift && Input.GetKeyDown(resetProgressKey))
            {
                ResetProgress();
                return;
            }

            if (Input.GetKeyDown(perfectDodgeKey)) TriggerRealPerfectDodge();
            if (Input.GetKeyDown(fillHealingSlotKey)) FillHealingSlot();
            if (Input.GetKeyDown(previewToastsKey)) PreviewAllToasts();
            if (Input.GetKeyDown(toggleOverlayKey)) showOverlay = !showOverlay;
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
            if (!AchievementService.HasInstance) return;

            if (!showOverlay)
            {
                // Aba mínima para lembrar que o painel existe, sem poluir a tela.
                if (GUI.Button(new Rect(Screen.width - 150f, Screen.height - 34f, 140f, 24f), "Conquistas [F11]"))
                {
                    showOverlay = true;
                }
                return;
            }

            AchievementService service = AchievementService.Instance;
            GUILayout.BeginArea(new Rect(Screen.width - 350f, 10f, 340f, 330f), GUI.skin.box);
            GUILayout.Label("CONQUISTAS — painel de testes  (F11 fecha)");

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
            if (GUILayout.Button("Esquiva perfeita real  [F6]")) TriggerRealPerfectDodge();
            if (GUILayout.Button("+1 slot de cura  [F7]  (depois aperte Q)")) FillHealingSlot();
            if (GUILayout.Button("Pré-visualizar cards  [F10]")) PreviewAllToasts();
            if (GUILayout.Button("Resetar progresso  [Shift+F10]")) ResetProgress();

            if (!string.IsNullOrEmpty(lastAction)) GUILayout.Label(lastAction);
            GUILayout.EndArea();
        }
    }
}
