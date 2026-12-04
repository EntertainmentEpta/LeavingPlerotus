using UnityEngine;

namespace LeavingPlerotus.TraineeChallenge.Achievements
{
    /// <summary>
    /// Liga o sistema de conquistas automaticamente em qualquer cena, sem editar cenas nem prefabs do jogo.
    ///
    /// - Se a cena já tiver um AchievementService (ex.: prefab da Sandbox), não faz nada.
    /// - Caso contrário, cria um único objeto persistente com o serviço, os 5 Trackers e a fila de cards.
    /// - Se a pasta TraineeChallenge for removida/desativada, este código deixa de existir e o jogo segue normal.
    /// </summary>
    public static class AchievementSystemBootstrap
    {
        public const string RootObjectName = "TraineeAchievementSystem";

        /// <summary>
        /// Chave do PlayerPrefs que desliga a criação automática (1 = desligado). Útil para depurar o jogo sem o sistema.
        /// </summary>
        public const string DisableAutoBootstrapKey = "TraineeAchievements_DisableAutoBootstrap";

        /// <summary>
        /// Chave do PlayerPrefs que desliga o painel de testes automático no Editor (1 = desligado).
        /// </summary>
        public const string DisableSandboxPanelKey = "TraineeAchievements_DisableSandboxPanel";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoBootstrap()
        {
            if (PlayerPrefs.GetInt(DisableAutoBootstrapKey, 0) == 1) return;

            AchievementService service = Object.FindFirstObjectByType<AchievementService>(FindObjectsInactive.Include);
            GameObject root = service != null ? service.gameObject : CreateSystem(null);

            EnsureSandboxPanel(root);
        }

        /// <summary>
        /// No Editor e em Development Builds, garante o painel de testes (atalhos F6/F7/F10/F11 e botões).
        /// Em builds de release o painel nunca é criado.
        /// </summary>
        private static void EnsureSandboxPanel(GameObject root)
        {
            if (!Application.isEditor && !Debug.isDebugBuild) return;
            if (PlayerPrefs.GetInt(DisableSandboxPanelKey, 0) == 1) return;
            if (Object.FindFirstObjectByType<AchievementSandboxPanel>(FindObjectsInactive.Include) != null) return;

            root.AddComponent<AchievementSandboxPanel>();
        }

        /// <summary>
        /// Monta o sistema completo. Também usado pelo gerador do Editor para salvar o prefab.
        /// </summary>
        public static GameObject CreateSystem(AchievementDatabase database)
        {
            GameObject root = new GameObject(RootObjectName);

            // O serviço precisa existir antes dos Trackers e da fila.
            AchievementService service = root.AddComponent<AchievementService>();
            if (database != null) service.database = database;

            root.AddComponent<ReflexProtocolTracker>();
            root.AddComponent<UntouchableExplorerTracker>();
            root.AddComponent<ApexInfusionTracker>();
            root.AddComponent<GoodBoysProtocolTracker>();
            root.AddComponent<SuitOverdoseTracker>();
            root.AddComponent<AchievementToastQueue>();

            return root;
        }
    }
}
