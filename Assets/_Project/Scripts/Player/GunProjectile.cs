using System.Collections.Generic;
using UnityEngine;

public class GunProjectile : MonoBehaviour
{
    [Header("Projectile Settings")]
    public float speed = 18f;
    public float lifetime = 5f;
    [HideInInspector] public bool isSecondarySkill = false;

    private int damage;
    private int maxTargets;
    private int bouncesRemaining;
    private float criticalChance;
    private float criticalMultiplier;
    private float knockback;
    private float bounceChance;
    private float slowOnHit;
    private float slowDuration = 2f;
    private float stunDuration = 0f;
    private bool homingEnabled;
    private float homingDetectionRadius;
    private float homingTurnSpeed;
    private float homingTargetRefreshInterval;
    private float nextHomingTargetScanTime;
    private DummyHealth homingTarget;
    private float elapsedTime;
    private Transform ownerRoot;
    private readonly HashSet<DummyHealth> hitTargets = new HashSet<DummyHealth>();

    public void Initialize(int projectileDamage, float range, int piercing, Transform owner,
        float critChance, float critMultiplier, float projectileKnockback,
        float projectileBounceChance, int projectileBounceCount, float projectileSlowOnHit)
    {
        Initialize(projectileDamage, range, piercing, owner, critChance, critMultiplier,
            projectileKnockback, projectileBounceChance, projectileBounceCount, projectileSlowOnHit,
            false, 0f, 0f, 0f);
    }

    public void Initialize(int projectileDamage, float range, int piercing, Transform owner,
        float critChance, float critMultiplier, float projectileKnockback,
        float projectileBounceChance, int projectileBounceCount, float projectileSlowOnHit,
        bool enableHoming, float detectionRadius, float turnSpeed, float targetRefreshInterval)
    {
        Initialize(projectileDamage, range, piercing, owner, critChance, critMultiplier,
            projectileKnockback, projectileBounceChance, projectileBounceCount, projectileSlowOnHit,
            enableHoming, detectionRadius, turnSpeed, targetRefreshInterval, 0f, 2f);
    }

    public void Initialize(int projectileDamage, float range, int piercing, Transform owner,
        float critChance, float critMultiplier, float projectileKnockback,
        float projectileBounceChance, int projectileBounceCount, float projectileSlowOnHit,
        bool enableHoming, float detectionRadius, float turnSpeed, float targetRefreshInterval,
        float projectileStunDuration, float projectileSlowDuration)
    {
        damage = Mathf.Max(1, projectileDamage);
        lifetime = speed > 0f ? Mathf.Max(0.1f, range / speed) : lifetime;
        maxTargets = Mathf.Max(1, piercing + 1);
        criticalChance = Mathf.Clamp01(critChance / 100f);
        criticalMultiplier = Mathf.Max(1f, critMultiplier);
        knockback = Mathf.Max(0f, projectileKnockback);
        bounceChance = Mathf.Clamp01(projectileBounceChance / 100f);
        bouncesRemaining = Mathf.Max(0, projectileBounceCount);
        slowOnHit = Mathf.Clamp01(projectileSlowOnHit);
        stunDuration = Mathf.Max(0f, projectileStunDuration);
        slowDuration = Mathf.Max(0.1f, projectileSlowDuration);
        homingEnabled = enableHoming;
        homingDetectionRadius = Mathf.Max(0f, detectionRadius);
        homingTurnSpeed = Mathf.Max(0f, turnSpeed);
        homingTargetRefreshInterval = Mathf.Max(0.02f, targetRefreshInterval);
        nextHomingTargetScanTime = Time.time;
        ownerRoot = owner != null ? owner.root : null;
        elapsedTime = 0f;
    }

    private void Update()
    {
        UpdateHoming();
        transform.position += transform.forward * speed * Time.deltaTime;
        elapsedTime += Time.deltaTime;

        if (elapsedTime >= lifetime)
        {
            Destroy(gameObject);
        }
    }

    private void UpdateHoming()
    {
        if (!homingEnabled || homingDetectionRadius <= 0f || homingTurnSpeed <= 0f) return;

        if (Time.time >= nextHomingTargetScanTime)
        {
            FindNearestHomingTarget();
            nextHomingTargetScanTime = Time.time + homingTargetRefreshInterval;
        }

        if (!IsValidHomingTarget(homingTarget)) return;

        Collider targetCol = homingTarget.GetComponentInChildren<Collider>();
        Vector3 targetPos = targetCol != null ? targetCol.bounds.center : homingTarget.transform.position + Vector3.up * 0.9f;
        Vector3 directionToTarget = targetPos - transform.position;
        if (directionToTarget.sqrMagnitude <= 0.0001f) return;

        Vector3 steeredDirection = Vector3.RotateTowards(
            transform.forward,
            directionToTarget.normalized,
            homingTurnSpeed * Mathf.Deg2Rad * Time.deltaTime,
            0f);
        if (steeredDirection.sqrMagnitude > 0.0001f)
            transform.rotation = Quaternion.LookRotation(steeredDirection, Vector3.up);
    }

    private void FindNearestHomingTarget()
    {
        homingTarget = null;
        float nearestDistanceSquared = homingDetectionRadius * homingDetectionRadius;
        DummyHealth[] candidates = FindObjectsByType<DummyHealth>(FindObjectsSortMode.None);

        foreach (DummyHealth candidate in candidates)
        {
            if (!IsValidHomingTarget(candidate)) continue;

            float distanceSquared = (candidate.transform.position - transform.position).sqrMagnitude;
            if (distanceSquared >= nearestDistanceSquared) continue;

            nearestDistanceSquared = distanceSquared;
            homingTarget = candidate;
        }
    }

    private bool IsValidHomingTarget(DummyHealth candidate)
    {
        if (candidate == null || candidate.CurrentHealth <= 0 || hitTargets.Contains(candidate)) return false;
        return ownerRoot == null || candidate.transform.root != ownerRoot;
    }

    private void OnTriggerEnter(Collider other)
    {
        ProcessHit(other);
    }

    private void OnCollisionEnter(Collision collision)
    {
        ProcessHit(collision.collider);
    }

    private void ProcessHit(Collider other)
    {
        if (other == null) return;
        if (ownerRoot != null && other.transform.root == ownerRoot) return;

        DummyHealth target = other.GetComponent<DummyHealth>() ?? other.GetComponentInParent<DummyHealth>();
        ShardSwarmHealth swarmTarget = target == null ? (other.GetComponent<ShardSwarmHealth>() ?? other.GetComponentInParent<ShardSwarmHealth>()) : null;

        if (target == null && swarmTarget == null) return;
        if (target != null && hitTargets.Contains(target)) return;

        bool isCritical = criticalChance >= 1f || Random.value < criticalChance;
        int hitDamage = isCritical ? Mathf.Max(1, Mathf.RoundToInt(damage * criticalMultiplier)) : damage;

        if (target != null)
        {
            hitTargets.Add(target);
            target.TakeDamage(hitDamage, isCritical, false, true);
            Tier4EffectManager damageT4 = FindFirstObjectByType<Tier4EffectManager>();
            if (damageT4 != null) damageT4.ApplyDamageDealtEffects(hitDamage);
            if (damageT4 != null) damageT4.ApplyAreaDamageEffects(target.gameObject, hitDamage);
            bool isBossOrCasulo = target.GetComponent<BossController>() != null ||
                                  target.GetComponentInParent<BossController>() != null ||
                                  target.GetComponent<CristalCasulo>() != null ||
                                  target.GetComponentInParent<CristalCasulo>() != null;

            ApplyKnockback(target, isBossOrCasulo);
            if (isSecondarySkill && !isBossOrCasulo)
            {
                EnemyKnockbackTrailVFX.AttachTo(target.gameObject, Mathf.Max(0.45f, stunDuration));
            }
            // Proteção de Boss/Casulo: a skill secundária (3.5s CD) não pode stunar o Boss ignorando a barra de Poise
            if (stunDuration > 0f && !isBossOrCasulo) target.ApplyStun(stunDuration);
            if (slowOnHit > 0f && !isBossOrCasulo) target.ApplySlow(slowOnHit, slowDuration);

            // Efeitos T4 on-hit (ex: Poison do Espinho Venenoso T4)
            if (target.CurrentHealth > 0)
            {
                Tier4EffectManager t4 = FindFirstObjectByType<Tier4EffectManager>();
                if (t4 != null) t4.ApplyOnHitEffects(target.gameObject, isCritical);
            }
        }
        else if (swarmTarget != null)
        {
            swarmTarget.TakeDamage(hitDamage);
            Tier4EffectManager t4 = FindFirstObjectByType<Tier4EffectManager>();
            if (t4 != null) t4.ApplyDamageDealtEffects(hitDamage);
            if (t4 != null) t4.ApplyAreaDamageEffects(swarmTarget.gameObject, hitDamage);
            ApplyKnockbackSwarm(swarmTarget);
            if (isSecondarySkill)
            {
                EnemyKnockbackTrailVFX.AttachTo(swarmTarget.gameObject, 0.45f);
            }
            if (t4 != null && swarmTarget.CurrentHealth > 0)
                t4.ApplyOnHitEffects(swarmTarget.gameObject, isCritical);
        }

        if (TryBounce()) return;

        if (hitTargets.Count >= maxTargets)
        {
            Destroy(gameObject);
        }
    }

    private void ApplyKnockback(DummyHealth target, bool isBossOrCasulo = false)
    {
        if (knockback <= 0f || target == null) return;
        // Respeita imunidade total a knockback (Bosses, Casulo e estruturas imóveis com knockbackResistance >= 0.99)
        if (isBossOrCasulo || target.knockbackResistance >= 0.99f) return;

        // Garante que inimigos pesados comuns (ex: Bismutado com 0.95 de resistência) ainda sintam pelo menos 40% do empurrão
        float effectiveKnockback = knockback * Mathf.Max(0.40f, 1f - target.knockbackResistance);
        if (effectiveKnockback <= 0.001f) return;

        Vector3 direction = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;

        Rigidbody targetRigidbody = target.GetComponent<Rigidbody>() ?? target.GetComponentInParent<Rigidbody>();
        if (targetRigidbody != null && !targetRigidbody.isKinematic)
        {
            // Zera a velocidade prévia para o inimigo não anular o knockback com seu próprio avanço
            targetRigidbody.linearVelocity = new Vector3(0f, targetRigidbody.linearVelocity.y, 0f);
            targetRigidbody.AddForce(direction * (9f * effectiveKnockback), ForceMode.Impulse);
        }

        UnityEngine.AI.NavMeshAgent navAgent = target.GetComponent<UnityEngine.AI.NavMeshAgent>() ?? target.GetComponentInParent<UnityEngine.AI.NavMeshAgent>();
        if (navAgent != null && navAgent.isActiveAndEnabled && navAgent.isOnNavMesh)
        {
            navAgent.velocity = direction * (10f * effectiveKnockback);
        }
    }

    private void ApplyKnockbackSwarm(ShardSwarmHealth target)
    {
        if (knockback <= 0f || target == null) return;

        Vector3 direction = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
        Rigidbody targetRigidbody = target.GetComponent<Rigidbody>() ?? target.GetComponentInParent<Rigidbody>();
        if (targetRigidbody != null && !targetRigidbody.isKinematic)
        {
            targetRigidbody.linearVelocity = new Vector3(0f, targetRigidbody.linearVelocity.y, 0f);
            targetRigidbody.AddForce(direction * (9f * knockback), ForceMode.Impulse);
        }
    }

    private bool TryBounce()
    {
        if (bouncesRemaining <= 0 || Random.value >= bounceChance) return false;

        DummyHealth nearestTarget = null;
        float nearestDistance = float.PositiveInfinity;
        DummyHealth[] targets = FindObjectsByType<DummyHealth>(FindObjectsSortMode.None);
        foreach (DummyHealth candidate in targets)
        {
            if (candidate == null || candidate.CurrentHealth <= 0 || hitTargets.Contains(candidate)) continue;
            if (ownerRoot != null && candidate.transform.root == ownerRoot) continue;

            float distance = (candidate.transform.position - transform.position).sqrMagnitude;
            if (distance >= nearestDistance) continue;

            nearestDistance = distance;
            nearestTarget = candidate;
        }

        if (nearestTarget == null) return false;

        Vector3 directionToTarget = nearestTarget.transform.position - transform.position;
        if (directionToTarget.sqrMagnitude <= 0f) return false;

        bouncesRemaining--;
        transform.forward = directionToTarget.normalized;
        return true;
    }
}