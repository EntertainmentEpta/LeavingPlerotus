using System.Collections.Generic;
using UnityEngine;

namespace LeavingPlerotus.TraineeChallenge.Achievements
{
    /// <summary>
    /// Apex Infusion: infundir uma parte de monstro rara (Tier 3 = Rare ou Tier 4 = Legendary).
    ///
    /// Como detecta (sem alterar InfusionUI/InfusionManager):
    ///   Adiciona, em tempo de execução, um listener EXTRA no botão "Infundir" (InfusionUI.btnInfundir).
    ///   No frame seguinte ao clique (quando a infusão já foi aplicada), comparamos a lista pública InfusionManager.infusedItems com a fotografia anterior:
    ///   qualquer item novo de tier Rare/Legendary desbloqueia a conquista.
    ///   O listener é removido ao desativar este componente.
    /// </summary>
    public class ApexInfusionTracker : AchievementTrackerBase
    {
        [Header("Regras")]
        [Tooltip("Tier mínimo considerado raro para esta conquista (Rare = T3, Legendary = T4).")]
        public ItemTier minimumTier = ItemTier.Rare;

        private InfusionUI boundUI;
        private UnityEngine.UI.Button boundButton;
        private readonly Dictionary<ItemData, int> infusedSnapshot = new Dictionary<ItemData, int>();

        protected override string AchievementId => AchievementIds.ApexInfusion;

        protected override bool AreInstanceSourcesBound() =>
            boundButton != null && boundUI != null && boundUI.btnInfundir == boundButton;

        protected override void TryBindInstanceSources()
        {
            if (IsAchievementDone) return;

            // Usa FindFirstObjectByType para NÃO acionar a criação automática de InfusionUI.EnsureInstance().
            boundUI = FindFirstObjectByType<InfusionUI>(FindObjectsInactive.Include);
            boundButton = boundUI != null ? boundUI.btnInfundir : null;

            if (boundButton == null)
            {
                boundUI = null;
                return;
            }

            boundButton.onClick.AddListener(HandleInfuseClicked);
            TakeSnapshot(FindInfusionManager());
        }

        protected override void UnbindInstanceSources()
        {
            if (boundButton != null) boundButton.onClick.RemoveListener(HandleInfuseClicked);
            boundButton = null;
            boundUI = null;
        }

        private void HandleInfuseClicked()
        {
            // Confere no frame seguinte: assim a ordem dos listeners do botão não importa.
            if (isActiveAndEnabled) StartCoroutine(CheckInfusionNextFrame());
        }

        private System.Collections.IEnumerator CheckInfusionNextFrame()
        {
            yield return null;

            InfusionManager manager = FindInfusionManager();
            if (manager == null || manager.infusedItems == null) yield break;

            if (!IsAchievementDone && HasNewRareInfusion(manager.infusedItems))
            {
                ReportUnlock();
            }

            TakeSnapshot(manager);
        }

        /// <summary>
        /// Compara a lista atual com a fotografia (como multiconjunto, para suportar o mesmo item infundido 2x).
        /// </summary>
        private bool HasNewRareInfusion(List<ItemData> currentItems)
        {
            Dictionary<ItemData, int> remaining = new Dictionary<ItemData, int>(infusedSnapshot);

            for (int i = 0; i < currentItems.Count; i++)
            {
                ItemData item = currentItems[i];
                if (item == null) continue;

                if (remaining.TryGetValue(item, out int count) && count > 0)
                {
                    remaining[item] = count - 1;
                    continue;
                }

                if (item.tier >= minimumTier) return true;
            }
            return false;
        }

        private void TakeSnapshot(InfusionManager manager)
        {
            infusedSnapshot.Clear();
            if (manager == null || manager.infusedItems == null) return;

            for (int i = 0; i < manager.infusedItems.Count; i++)
            {
                ItemData item = manager.infusedItems[i];
                if (item == null) continue;
                infusedSnapshot.TryGetValue(item, out int count);
                infusedSnapshot[item] = count + 1;
            }
        }

        private static InfusionManager FindInfusionManager()
        {
            return FindFirstObjectByType<InfusionManager>();
        }
    }
}
