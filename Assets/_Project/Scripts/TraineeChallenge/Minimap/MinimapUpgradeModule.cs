using System;
using System.Collections.Generic;
using UnityEngine;

namespace LeavingPlerotus.TraineeChallenge.Minimap
{
    /// <summary>
    /// Gerencia o desbloqueio do Minimapa como uma melhoria adquirível do robozinho Eptinho.
    ///
    /// Replica a lógica de dados das melhorias oficiais sem alterar nenhum script delas:
    ///   monta em memória uma CraftingRecipe + EquipmentData e entrega ao CraftingManager.Craft(), que
    ///   confere e consome os materiais, registra a melhoria no save e grava em disco.
    /// A posse é lida do EquipmentManager, então vale por slot de save e continua após fechar o jogo.
    /// </summary>
    public class MinimapUpgradeModule : MonoBehaviour
    {
        [Header("Identificação da Melhoria (Padrão Eptinho)")]
        [Tooltip("ID único desta melhoria, seguindo a convenção de equipamentos do Eptinho. É o valor gravado no save.")]
        public string upgradeId = "equip_minimap_eptinho";

        [Tooltip("Nome de exibição da melhoria no terminal do Eptinho.")]
        public string upgradeDisplayName = "Módulo Cartográfico do Eptinho";

        [TextArea(2, 3)]
        [Tooltip("Descrição técnica da melhoria.")]
        public string upgradeDescription = "Habilita o radar topológico em tempo real no canto superior esquerdo do visor do traje.";

        [Header("Custo de Desbloqueio")]
        [Tooltip("Materiais necessários, no mesmo formato das receitas oficiais. O itemId precisa existir no ItemDatabase.")]
        public List<CraftingIngredient> ingredients = new List<CraftingIngredient>
        {
            // Mesmo custo do Detector de Barreiras, a melhoria oficial de HUD mais parecida com esta.
            new CraftingIngredient { itemId = "po_de_cristal", quantity = 3 },
            new CraftingIngredient { itemId = "lithos", quantity = 2 }
        };

        [Header("Sandbox & Debug")]
        [Tooltip("Se marcado, libera o minimapa imediatamente ao iniciar sem precisar usar o terminal.")]
        public bool debugForceUnlocked = false;

        [Tooltip("Tecla opcional na Sandbox para comprar sem abrir o terminal (os materiais são cobrados normalmente).")]
        public KeyCode debugPurchaseKey = KeyCode.None;

        private CraftingRecipe runtimeRecipe;
        private EquipmentData runtimeEquipment;
        private bool lastBroadcastState = false;

        /// <summary>
        /// Disparado sempre que o estado de desbloqueio do minimapa muda.
        /// </summary>
        public event Action<bool> OnUpgradeStateChanged;

        /// <summary>
        /// Indica se o minimapa está desbloqueado para uso pelo jogador.
        /// </summary>
        public bool IsUnlocked =>
            debugForceUnlocked ||
            (EquipmentManager.Instance != null && EquipmentManager.Instance.IsOwned(upgradeId));

        private void Start()
        {
            NotifyStateChanged();
        }

        private void Update()
        {
            if (debugPurchaseKey != KeyCode.None && Input.GetKeyDown(debugPurchaseKey))
            {
                TryPurchaseUpgrade();
            }

            // Cobre mudanças feitas fora deste script (troca de slot, reset de progresso, etc.).
            if (IsUnlocked != lastBroadcastState) NotifyStateChanged();
        }

        private void OnDestroy()
        {
            if (runtimeRecipe != null) Destroy(runtimeRecipe);
            if (runtimeEquipment != null) Destroy(runtimeEquipment);
        }

        /// <summary>
        /// True se o jogador tem todos os materiais (inventário da run + Bolsa Sintética).
        /// </summary>
        public bool CanPurchase()
        {
            return !IsUnlocked && CraftingManager.Instance != null && CraftingManager.Instance.CanCraft(GetRecipe());
        }

        /// <summary>
        /// Tenta adquirir a melhoria pelo sistema oficial de crafting.
        /// Retorna true se o minimapa terminar desbloqueado.
        /// </summary>
        public bool TryPurchaseUpgrade()
        {
            if (IsUnlocked) return true;

            if (CraftingManager.Instance == null)
            {
                Debug.LogWarning("[MinimapUpgradeModule] CraftingManager não encontrado na cena; compra indisponível.");
                return false;
            }

            if (!CraftingManager.Instance.Craft(GetRecipe())) return false;

            NotifyStateChanged();
            return IsUnlocked;
        }

        /// <summary>
        /// Quantidade disponível de um material (inventário da run + Bolsa Sintética).
        /// </summary>
        public int GetAvailableAmount(string itemId)
        {
            return CraftingManager.Instance != null ? CraftingManager.Instance.GetAvailableAmount(itemId) : 0;
        }

        /// <summary>
        /// [Teste] Adiciona à Bolsa Sintética só os materiais que faltam para a compra.
        /// </summary>
        public void GrantMissingMaterialsForTesting()
        {
            if (SaveManager.instance == null) return;

            foreach (CraftingIngredient ingredient in ingredients)
            {
                int missing = ingredient.quantity - GetAvailableAmount(ingredient.itemId);
                if (missing > 0) SaveManager.instance.AddResourceToBase(ingredient.itemId, missing);
            }
        }

        /// <summary>
        /// [Teste] Remove a melhoria do save ativo, para poder testar a compra de novo.
        /// </summary>
        public void RemoveUpgradeForTesting()
        {
            if (SaveManager.instance == null) return;

            SaveManager.instance.CachedData.craftedEquipmentIds.RemoveAll(id => id == upgradeId);
            SaveManager.instance.SavePersistentData();
            NotifyStateChanged();
        }

        private CraftingRecipe GetRecipe()
        {
            if (runtimeRecipe != null) return runtimeRecipe;

            runtimeEquipment = ScriptableObject.CreateInstance<EquipmentData>();
            runtimeEquipment.equipmentId = upgradeId;
            runtimeEquipment.equipmentName = upgradeDisplayName;
            runtimeEquipment.description = upgradeDescription;
            runtimeEquipment.maxStack = 1;
            // Melhoria de Base vale só por possuir: nunca é equipada, então effectType/effectValue não são aplicados.
            runtimeEquipment.isBaseUpgrade = true;

            runtimeRecipe = ScriptableObject.CreateInstance<CraftingRecipe>();
            runtimeRecipe.recipeId = "recipe_minimap_eptinho";
            runtimeRecipe.recipeName = upgradeDisplayName;
            runtimeRecipe.description = upgradeDescription;
            runtimeRecipe.ingredients = ingredients;
            runtimeRecipe.resultType = CraftingResultType.Equipment;
            runtimeRecipe.resultEquipment = runtimeEquipment;
            return runtimeRecipe;
        }

        private void NotifyStateChanged()
        {
            lastBroadcastState = IsUnlocked;
            OnUpgradeStateChanged?.Invoke(lastBroadcastState);
        }
    }
}
