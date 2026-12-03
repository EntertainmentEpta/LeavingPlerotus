using System.Collections.Generic;
using UnityEngine;

namespace LeavingPlerotus.TraineeChallenge.OffScreenIndicator
{
    /// <summary>
    /// Rastreador puramente observador que descobre e mantém uma lista em cache de ameaças ativas na cena,
    /// sem modificar nenhum script de inimigo ou projétil existente e evitando buscas pesadas todo frame.
    /// </summary>
    public class OffScreenThreatTracker : MonoBehaviour
    {
        [Header("Filtros de Ameaças Monitoradas")]
        [Tooltip("Se marcado, monitora inimigos comuns (além de elites e bosses).")]
        public bool trackStandardEnemies = true;

        [Tooltip("Se marcado, monitora monstros Elite (identificados por DummyHealth.isElite ou EliteVariantConfig).")]
        public bool trackEliteEnemies = true;

        [Tooltip("Se marcado, monitora Bosses (identificados pela tag 'Boss').")]
        public bool trackBosses = true;

        [Tooltip("Se marcado, monitora projéteis inimigos (herdeiros de ShieldProjectile que não foram refletidos).")]
        public bool trackProjectiles = true;

        [Tooltip("Se marcado, monitora perigos móveis como caveiras explosivas (HomingHazard).")]
        public bool trackHomingHazards = true;

        [Header("Intervalos de Varredura (Performance)")]
        [Tooltip("Intervalo em segundos entre varreduras por novos inimigos/elites/bosses na cena.")]
        [Min(0.05f)]
        public float enemyScanInterval = 0.30f;

        [Tooltip("Intervalo em segundos entre varreduras por projéteis velozes na cena.")]
        [Min(0.03f)]
        public float projectileScanInterval = 0.10f;

        private readonly List<TrackedThreat> trackedEnemies = new List<TrackedThreat>(32);
        private readonly List<TrackedThreat> trackedProjectiles = new List<TrackedThreat>(32);
        private readonly List<TrackedThreat> combinedThreats = new List<TrackedThreat>(64);
        private readonly HashSet<Transform> seenTransforms = new HashSet<Transform>();

        private float nextEnemyScanTime = 0f;
        private float nextProjectileScanTime = 0f;

        private void OnEnable()
        {
            nextEnemyScanTime = 0f;
            nextProjectileScanTime = 0f;
        }

        private void Update()
        {
            float now = Time.unscaledTime;

            if (now >= nextEnemyScanTime)
            {
                nextEnemyScanTime = now + enemyScanInterval;
                ScanEnemies();
            }

            if (now >= nextProjectileScanTime)
            {
                nextProjectileScanTime = now + projectileScanInterval;
                ScanProjectiles();
            }
        }

        /// <summary>
        /// Retorna a lista atualizada e limpa de todas as ameaças válidas no momento.
        /// Remove entradas destruídas ou inativas sem alocar novas listas.
        /// </summary>
        public List<TrackedThreat> GetActiveThreats()
        {
            combinedThreats.Clear();

            AppendValidThreats(trackedEnemies, combinedThreats);
            AppendValidThreats(trackedProjectiles, combinedThreats);

            return combinedThreats;
        }

        private void AppendValidThreats(List<TrackedThreat> source, List<TrackedThreat> destination)
        {
            for (int i = source.Count - 1; i >= 0; i--)
            {
                TrackedThreat threat = source[i];
                if (!threat.IsValid())
                {
                    source.RemoveAt(i);
                    continue;
                }

                destination.Add(threat);
            }
        }

        private void ScanEnemies()
        {
            trackedEnemies.Clear();
            seenTransforms.Clear();

            if (!trackStandardEnemies && !trackEliteEnemies && !trackBosses)
            {
                return;
            }

            // 1. Varre inimigos baseados em DummyHealth (inclui comuns, elites e bosses)
            DummyHealth[] dummyEnemies = FindObjectsByType<DummyHealth>(FindObjectsSortMode.None);
            for (int i = 0; i < dummyEnemies.Length; i++)
            {
                DummyHealth dh = dummyEnemies[i];
                if (dh == null || !dh.gameObject.activeInHierarchy || dh.CurrentHealth <= 0)
                {
                    continue;
                }

                // Ignora HomingHazards aqui porque eles são tratados na lista de perigos/projéteis
                if (dh.GetComponent<HomingHazard>() != null)
                {
                    continue;
                }

                ThreatCategory category = ClassifyDummyEnemy(dh);
                if (!ShouldTrackCategory(category))
                {
                    continue;
                }

                if (seenTransforms.Add(dh.transform))
                {
                    trackedEnemies.Add(new TrackedThreat
                    {
                        targetTransform = dh.transform,
                        category = category,
                        dummyHealth = dh
                    });
                }
            }

            // 2. Varre enxames (ShardSwarmHealth)
            ShardSwarmHealth[] swarmEnemies = FindObjectsByType<ShardSwarmHealth>(FindObjectsSortMode.None);
            for (int i = 0; i < swarmEnemies.Length; i++)
            {
                ShardSwarmHealth swarm = swarmEnemies[i];
                if (swarm == null || !swarm.gameObject.activeInHierarchy || swarm.CurrentHealth <= 0)
                {
                    continue;
                }

                bool isBoss = swarm.CompareTag("Boss");
                bool isElite = swarm.GetComponent<EliteVariantConfig>() != null;
                ThreatCategory category = isBoss
                    ? ThreatCategory.Boss
                    : (isElite ? ThreatCategory.EliteEnemy : ThreatCategory.StandardEnemy);

                if (!ShouldTrackCategory(category))
                {
                    continue;
                }

                if (seenTransforms.Add(swarm.transform))
                {
                    trackedEnemies.Add(new TrackedThreat
                    {
                        targetTransform = swarm.transform,
                        category = category,
                        swarmHealth = swarm
                    });
                }
            }
        }

        private void ScanProjectiles()
        {
            trackedProjectiles.Clear();

            if (trackProjectiles)
            {
                ShieldProjectile[] projectiles = FindObjectsByType<ShieldProjectile>(FindObjectsSortMode.None);
                for (int i = 0; i < projectiles.Length; i++)
                {
                    ShieldProjectile proj = projectiles[i];
                    if (proj == null || !proj.gameObject.activeInHierarchy || proj.IsFriendly)
                    {
                        continue;
                    }

                    trackedProjectiles.Add(new TrackedThreat
                    {
                        targetTransform = proj.transform,
                        category = ThreatCategory.EnemyProjectile,
                        shieldProjectile = proj
                    });
                }
            }

            if (trackHomingHazards)
            {
                HomingHazard[] hazards = FindObjectsByType<HomingHazard>(FindObjectsSortMode.None);
                for (int i = 0; i < hazards.Length; i++)
                {
                    HomingHazard hazard = hazards[i];
                    if (hazard == null || !hazard.isActiveAndEnabled)
                    {
                        continue;
                    }

                    DummyHealth hazardHealth = hazard.GetComponent<DummyHealth>();
                    if (hazardHealth != null && hazardHealth.CurrentHealth <= 0)
                    {
                        continue;
                    }

                    trackedProjectiles.Add(new TrackedThreat
                    {
                        targetTransform = hazard.transform,
                        category = ThreatCategory.HomingHazard,
                        dummyHealth = hazardHealth,
                        homingHazard = hazard
                    });
                }
            }
        }

        private ThreatCategory ClassifyDummyEnemy(DummyHealth enemy)
        {
            if (enemy.CompareTag("Boss"))
            {
                return ThreatCategory.Boss;
            }

            if (enemy.isElite || enemy.GetComponent<EliteVariantConfig>() != null)
            {
                return ThreatCategory.EliteEnemy;
            }

            return ThreatCategory.StandardEnemy;
        }

        private bool ShouldTrackCategory(ThreatCategory category)
        {
            switch (category)
            {
                case ThreatCategory.StandardEnemy: return trackStandardEnemies;
                case ThreatCategory.EliteEnemy: return trackEliteEnemies;
                case ThreatCategory.Boss: return trackBosses;
                case ThreatCategory.EnemyProjectile: return trackProjectiles;
                case ThreatCategory.HomingHazard: return trackHomingHazards;
                default: return false;
            }
        }
    }
}
