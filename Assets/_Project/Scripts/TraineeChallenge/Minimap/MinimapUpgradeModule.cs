using System;
using UnityEngine;

namespace LeavingPlerotus.TraineeChallenge.Minimap
{
    /// <summary>
    /// Gerencia o desbloqueio e custo do Minimapa como uma melhoria adquirível do robozinho Eptinho.
    /// Opera de forma 100% aditiva e não-invasiva, podendo ler o estado de posse no EquipmentManager
    /// ou funcionar de forma independente na cena Sandbox com opção de debug.
    /// </summary>
    public class MinimapUpgradeModule : MonoBehaviour
    {
        [Header("Identificação da Melhoria (Padrão Eptinho)")]
        [Tooltip("ID único desta melhoria, seguindo a convenção de equipamentos do Eptinho.")]
        public string upgradeId = "equip_minimap_eptinho";

        [Tooltip("Nome de exibição da melhoria no terminal do Eptinho.")]
        public string upgradeDisplayName = "Módulo Cartográfico do Eptinho";

        [TextArea(2, 3)]
        [Tooltip("Descrição técnica da melhoria.")]
        public string upgradeDescription = "Habilita o radar topológico em tempo real no canto superior esquerdo do visor do traje.";

        [Header("Custo de Desbloqueio")]
        [Tooltip("Quantidade de essências/recursos necessária para adquirir a melhoria.")]
        [Min(0)]
        public int essenceCost = 50;

        [Tooltip("Saldo simulado para testes na cena Sandbox quando o SaveManager não estiver presente.")]
        [Min(0)]
        public int sandboxEssenceBalance = 100;

        [Header("Sandbox & Debug")]
        [Tooltip("Se marcado, libera o minimapa imediatamente ao iniciar sem precisar usar o terminal.")]
        public bool debugForceUnlocked = false;

        [Tooltip("Tecla opcional na Sandbox para simular a compra/desbloqueio rápido sem abrir o terminal.")]
        public KeyCode debugPurchaseKey = KeyCode.None;

        [Tooltip("Se verdadeiro, também verifica se o ID já foi adquirido no EquipmentManager oficial do jogo.")]
        public bool syncWithEquipmentManager = true;

        private bool isPurchasedLocally = false;

        /// <summary>
        /// Disparado sempre que o estado de desbloqueio do minimapa muda.
        /// </summary>
        public event Action<bool> OnUpgradeStateChanged;

        /// <summary>
        /// Indica se o minimapa está desbloqueado para uso pelo jogador.
        /// </summary>
        public bool IsUnlocked
        {
            get
            {
                if (debugForceUnlocked || isPurchasedLocally)
                {
                    return true;
                }

                if (syncWithEquipmentManager && EquipmentManager.Instance != null)
                {
                    if (EquipmentManager.Instance.IsOwned(upgradeId))
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        private bool lastBroadcastState = false;

        private void Start()
        {
            lastBroadcastState = IsUnlocked;
            OnUpgradeStateChanged?.Invoke(lastBroadcastState);
        }

        private void Update()
        {
            if (debugPurchaseKey != KeyCode.None && Input.GetKeyDown(debugPurchaseKey))
            {
                if (!IsUnlocked)
                {
                    TryPurchaseUpgrade();
                }
            }

            bool currentState = IsUnlocked;
            if (currentState != lastBroadcastState)
            {
                lastBroadcastState = currentState;
                OnUpgradeStateChanged?.Invoke(currentState);
            }
        }

        /// <summary>
        /// Tenta adquirir a melhoria do minimapa descontando o custo em essências.
        /// Retorna true se o desbloqueio for concluído com sucesso.
        /// </summary>
        public bool TryPurchaseUpgrade()
        {
            if (IsUnlocked)
            {
                return true;
            }

            // Se houver SaveManager na cena, tenta usar os recursos oficiais sem alterar os scripts dele
            if (syncWithEquipmentManager && SaveManager.instance != null)
            {
                int currentEssence = SaveManager.instance.GetBaseResourceCount("essence");
                if (currentEssence >= essenceCost && SaveManager.instance.RemoveResourceFromBase("essence", essenceCost))
                {
                    isPurchasedLocally = true;
                    NotifyStateChanged();
                    Debug.Log($"[MinimapUpgradeModule] '{upgradeDisplayName}' desbloqueado por {essenceCost} essências!");
                    return true;
                }
            }

            // Fallback para testes isolados na Sandbox
            if (sandboxEssenceBalance >= essenceCost)
            {
                sandboxEssenceBalance -= essenceCost;
                isPurchasedLocally = true;
                NotifyStateChanged();
                Debug.Log($"[MinimapUpgradeModule] '{upgradeDisplayName}' desbloqueado na Sandbox! Saldo restante: {sandboxEssenceBalance}");
                return true;
            }

            Debug.LogWarning($"[MinimapUpgradeModule] Recursos insuficientes para '{upgradeDisplayName}'. Custo: {essenceCost}");
            return false;
        }

        /// <summary>
        /// Retorna o saldo atual de essências disponível (oficial do SaveManager ou simulado da Sandbox).
        /// </summary>
        public int GetAvailableEssence()
        {
            if (syncWithEquipmentManager && SaveManager.instance != null)
            {
                return SaveManager.instance.GetBaseResourceCount("essence");
            }
            return sandboxEssenceBalance;
        }

        /// <summary>
        /// Desbloqueia o minimapa diretamente por código ou botão de UI de teste.
        /// </summary>
        public void UnlockForTesting()
        {
            isPurchasedLocally = true;
            NotifyStateChanged();
        }

        private void NotifyStateChanged()
        {
            bool state = IsUnlocked;
            lastBroadcastState = state;
            OnUpgradeStateChanged?.Invoke(state);
        }
    }
}
