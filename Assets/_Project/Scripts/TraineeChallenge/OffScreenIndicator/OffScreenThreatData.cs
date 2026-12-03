using System;
using UnityEngine;

namespace LeavingPlerotus.TraineeChallenge.OffScreenIndicator
{
    /// <summary>
    /// Categorias de ameaças monitoradas pelo indicador fora da tela.
    /// </summary>
    public enum ThreatCategory
    {
        StandardEnemy = 0,
        EliteEnemy = 1,
        Boss = 2,
        EnemyProjectile = 3,
        HomingHazard = 4
    }

    /// <summary>
    /// Configuração visual e comportamental por categoria de ameaça.
    /// Permite ajustar cores, escalas, opacidade, pulsação e prioridade diretamente no Inspector.
    /// </summary>
    [Serializable]
    public class ThreatVisualProfile
    {
        [Tooltip("Categoria de ameaça à qual este perfil visual se aplica.")]
        public ThreatCategory category = ThreatCategory.EliteEnemy;

        [Tooltip("Cor principal da seta indicadora na borda da tela.")]
        public Color indicatorColor = new Color(1f, 0.55f, 0.1f, 1f);

        [Tooltip("Ícone opcional exibido dentro ou junto ao marcador para diferenciar a categoria.")]
        public Sprite categoryBadgeSprite;

        [Tooltip("Prioridade de exibição quando houver mais ameaças do que o limite máximo na tela (maior = mais importante).")]
        public int priority = 10;

        [Tooltip("Distância máxima (metros) em que a ameaça começa a ganhar escala/opacidade de proximidade.")]
        [Min(1f)]
        public float alertDistance = 25f;

        [Tooltip("Escala do marcador quando a ameaça está longe.")]
        [Min(0.2f)]
        public float minScale = 0.75f;

        [Tooltip("Escala máxima do marcador quando a ameaça está muito próxima da câmera.")]
        [Min(0.2f)]
        public float maxScale = 1.35f;

        [Tooltip("Opacidade mínima (0 a 1) quando a ameaça está distante.")]
        [Range(0f, 1f)]
        public float minAlpha = 0.45f;

        [Tooltip("Opacidade máxima (0 a 1) quando a ameaça está próxima.")]
        [Range(0f, 1f)]
        public float maxAlpha = 1.0f;

        [Tooltip("Velocidade base de pulsação (em ciclos por segundo) quando a ameaça está dentro da distância de alerta.")]
        [Min(0f)]
        public float pulseSpeed = 4.5f;

        [Tooltip("Amplitude da pulsação de escala aplicada em situações de perigo próximo.")]
        [Range(0f, 0.5f)]
        public float pulseAmplitude = 0.14f;
    }

    /// <summary>
    /// Representa uma ameaça ativa rastreada em tempo real sem modificar seus scripts originais.
    /// </summary>
    public struct TrackedThreat
    {
        public Transform targetTransform;
        public ThreatCategory category;
        public DummyHealth dummyHealth;
        public ShardSwarmHealth swarmHealth;
        public ShieldProjectile shieldProjectile;
        public HomingHazard homingHazard;

        /// <summary>
        /// Verifica se o alvo ainda é válido, está ativo na cena e continua hostil.
        /// </summary>
        public bool IsValid()
        {
            if (targetTransform == null || !targetTransform.gameObject.activeInHierarchy)
            {
                return false;
            }

            if (dummyHealth != null && dummyHealth.CurrentHealth <= 0)
            {
                return false;
            }

            if (swarmHealth != null && swarmHealth.CurrentHealth <= 0)
            {
                return false;
            }

            if (shieldProjectile != null && shieldProjectile.IsFriendly)
            {
                return false;
            }

            if (homingHazard != null && !homingHazard.isActiveAndEnabled)
            {
                return false;
            }

            return true;
        }
    }
}
