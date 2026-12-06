using UnityEngine;
using System.Collections;
using System.Collections.Generic;

/// <summary>
/// Hitbox Progressivo e Área de Perigo dos Cristais para o VFX do Stomp (Pisada do Boss).
/// 1. Onda Expansiva (0.0s a 0.6s): O dano cresce e viaja pelo chão acompanhando a erupção visual de cristais (até 11 metros).
/// 2. Zona de Perigo Persistente (0.6s a 2.6s): Os cristais permanecem no chão causando dano a quem pisar neles.
/// </summary>
public class BossStompConeHitbox : MonoBehaviour
{
    [Header("⚔️ Dano do Impacto Inicial (Onda Expansiva)")]
    [Tooltip("Dano causado ao ser atingido pela onda de cristais em expansão.")]
    public int damage = 40;

    [Tooltip("Força de empurrão (knockback) do impacto inicial.")]
    public float knockbackForce = 20.0f;

    [Tooltip("Elevação vertical do knockback.")]
    public float knockbackUpwardRatio = 0.35f;

    [Header("💎 Dano Contínuo dos Cristais no Chão (Lingering Hazard)")]
    [Tooltip("Duração que os cristais permanecem ativos no solo causando dano a quem pisar.")]
    public float hazardDuration = 2.0f;

    [Tooltip("Dano por tick ao permanecer em cima dos cristais.")]
    public int hazardTickDamage = 12;

    [Tooltip("Intervalo entre ticks de dano dos cristais (em segundos).")]
    public float hazardTickInterval = 0.45f;

    [Header("📐 Geometria do Cone")]
    [Tooltip("Alcance máximo frontal da onda de cristais no chão (em metros).")]
    public float maxDistance = 11.5f;

    [Tooltip("Ângulo total de abertura do cone (em graus, ex: 84°).")]
    [Range(20f, 180f)]
    public float coneAngle = 84f;

    [Tooltip("Tempo total de expansão da onda no solo (rápido: 0.22s para dar dano imediato assim que os cristais aparecem!).")]
    public float waveDuration = 0.22f;

    [Tooltip("Largura da faixa da frente de onda ativa (em metros).")]
    public float waveFrontThickness = 3.2f;

    [Header("🎯 Detecção")]
    [Tooltip("LayerMask do Jogador para otimização de colisão.")]
    public LayerMask targetLayers = ~0;

    [Header("Debug")]
    public bool showDebugLogs = true;
    public bool drawGizmos = true;

    private HashSet<GameObject> burstHitTargets = new HashSet<GameObject>();
    private Dictionary<GameObject, float> hazardDamageCooldowns = new Dictionary<GameObject, float>();
    private Coroutine activeWaveRoutine;
    private GameObject bossOwner;
    private BossController cachedBossController;
    private bool hasLockedGeometry = false;
    private Vector3 lockedOriginPos;
    private Vector3 lockedForwardDir;
    public bool IsInInitialBurstWave { get; private set; } = false;
    private static readonly Collider[] sharedOverlapBuf = new Collider[32];

    private void Awake()
    {
        FindBossOwner();
    }

    private void OnEnable()
    {
        FindBossOwner();
        StartWave();
    }

    private void OnDisable()
    {
        if (activeWaveRoutine != null)
        {
            StopCoroutine(activeWaveRoutine);
            activeWaveRoutine = null;
        }
        burstHitTargets.Clear();
        hazardDamageCooldowns.Clear();
    }

    private void FindBossOwner()
    {
        if (bossOwner == null)
        {
            BossController boss = GetComponentInParent<BossController>();
            if (boss != null) bossOwner = boss.gameObject;
            else if (transform.root != null) bossOwner = transform.root.gameObject;
            else bossOwner = gameObject;
        }
    }

    /// <summary>
    /// Inicia a expansão progressiva e a zona de cristais persistente
    /// </summary>
    public void StartWave(GameObject customOwner = null)
    {
        if (customOwner != null) bossOwner = customOwner;
        else FindBossOwner();

        hasLockedGeometry = false;
        if (activeWaveRoutine != null) StopCoroutine(activeWaveRoutine);
        activeWaveRoutine = StartCoroutine(ConeWaveRoutine());
    }

    /// <summary>
    /// Inicia a onda de cristais usando origem e direção 100% travadas no World Space (alinhadas 1:1 com a telegrafia do Stomp).
    /// </summary>
    public void StartWave(GameObject customOwner, Vector3 fixedOrigin, Vector3 fixedForward, float customMaxDist = -1f, float customConeAngle = -1f)
    {
        if (customOwner != null) bossOwner = customOwner;
        else FindBossOwner();

        if (customMaxDist > 0.5f) maxDistance = customMaxDist;
        if (customConeAngle > 10f) coneAngle = customConeAngle;

        fixedForward.y = 0f;
        lockedOriginPos = fixedOrigin;
        lockedForwardDir = fixedForward.sqrMagnitude > 0.001f ? fixedForward.normalized : Vector3.forward;
        hasLockedGeometry = true;

        if (activeWaveRoutine != null) StopCoroutine(activeWaveRoutine);
        activeWaveRoutine = StartCoroutine(ConeWaveRoutine());
    }

    private Vector3 GetEffectiveForwardDirection()
    {
        if (hasLockedGeometry) return lockedForwardDir;
        // Sempre utiliza o forward do Boss (Owner) para ignorar qualquer rotação local do prefab do VFX!
        Vector3 forwardDir = (bossOwner != null ? bossOwner.transform.forward : transform.forward);
        forwardDir.y = 0f;
        if (forwardDir.sqrMagnitude < 0.001f) forwardDir = Vector3.forward;
        return forwardDir.normalized;
    }

    private Vector3 GetEffectiveOrigin()
    {
        if (hasLockedGeometry) return lockedOriginPos;
        Vector3 origin = (bossOwner != null ? bossOwner.transform.position : transform.position);
        origin.y = transform.position.y;
        return origin;
    }

    private IEnumerator ConeWaveRoutine()
    {
        burstHitTargets.Clear();
        hazardDamageCooldowns.Clear();
        float timer = 0f;
        float totalRoutineDuration = waveDuration + hazardDuration;

        Vector3 origin = GetEffectiveOrigin();
        Vector3 forwardDir = GetEffectiveForwardDirection();

        if (showDebugLogs)
            Debug.Log($"🦶 [STOMP VFX HITBOX] Iniciando onda de cristais em cone: Alcance: {maxDistance}m, Ângulo: {coneAngle}°, Duração: {totalRoutineDuration:F1}s");

        // Origem e Direção congelados no World Space no momento exato do impacto (imune a rotação/movimento do Boss)
        origin = GetEffectiveOrigin();
        forwardDir = GetEffectiveForwardDirection();

        while (timer < totalRoutineDuration)
        {
            timer += Time.deltaTime;

            bool isExpandingWave = (timer <= waveDuration);
            IsInInitialBurstWave = isExpandingWave;
            float currentProgress = isExpandingWave ? Mathf.Clamp01(timer / Mathf.Max(0.05f, waveDuration)) : 1.0f;
            // Começa cobrindo 3.8m já no primeiro frame para dano IMEDIATO em quem estiver em cima do VFX!
            float currentWaveRadius = isExpandingWave
                ? Mathf.Lerp(3.8f, maxDistance, currentProgress)
                : maxDistance;

            // Busca colisores na área coberta sem alocação de array GC por frame!
            float queryRadius = isExpandingWave ? (currentWaveRadius + 1.0f) : (maxDistance + 1.0f);
            int colCount = Physics.OverlapSphereNonAlloc(origin + Vector3.up * 0.9f, queryRadius, sharedOverlapBuf, targetLayers);

            for (int ci = 0; ci < colCount; ci++)
            {
                Collider col = sharedOverlapBuf[ci];
                if (col == null) continue;
                if (!col.CompareTag("Player")) continue;

                PlayerHealth ph = col.GetComponent<PlayerHealth>();
                if (ph == null) ph = col.GetComponentInParent<PlayerHealth>();
                if (ph == null) continue;
                GameObject targetObj = ph.gameObject;

                // Calcula distância e ângulo em relação à frente travada do Boss
                Vector3 toTarget = targetObj.transform.position - origin;
                toTarget.y = 0f;
                float dist = toTarget.magnitude;

                if (dist > maxDistance + 0.25f) continue;

                Vector3 dirToTarget = toTarget.sqrMagnitude > 0.001f ? toTarget.normalized : forwardDir;
                float angle = Vector3.Angle(forwardDir, dirToTarget);

                // Respeita o cone frontal (não acerta atrás/ao lado do Boss só por encostar nele!)
                if (dist > 0.85f && angle > (coneAngle * 0.5f + 2f)) continue;

                // --- 1. FASE DE IMPACTO IMEDIATO DA ONDA EXPANSIVA ---
                if (isExpandingWave && !burstHitTargets.Contains(targetObj))
                {
                    if (dist <= currentWaveRadius + 0.55f)
                    {
                        burstHitTargets.Add(targetObj);
                        hazardDamageCooldowns[targetObj] = Time.time + hazardTickInterval;
                        ApplyBurstDamageAndKnockback(col, origin);
                    }
                }
                // --- 2. FASE DOS CRISTAIS PERSISTENTES NO CHÃO (LINGERING HAZARD) ---
                else if (!isExpandingWave)
                {
                    float nextAllowedTime = 0f;
                    hazardDamageCooldowns.TryGetValue(targetObj, out nextAllowedTime);

                    if (Time.time >= nextAllowedTime)
                    {
                        hazardDamageCooldowns[targetObj] = Time.time + hazardTickInterval;
                        ApplyHazardTickDamage(col);
                    }
                }
            }

            yield return null;
        }

        IsInInitialBurstWave = false;
        activeWaveRoutine = null;
    }

    private void ApplyBurstDamageAndKnockback(Collider col, Vector3 origin)
    {
        // 1. Dano Burst Inicial (sem ?? em UnityEngine.Object!)
        PlayerHealth ph = col.GetComponent<PlayerHealth>();
        if (ph == null) ph = col.GetComponentInParent<PlayerHealth>();
        bool wasInvuln = (ph != null && ph.isInvulnerable);
        if (ph != null)
        {
            ph.TakeDamage(damage, bossOwner);
            if (showDebugLogs) Debug.Log($"💥 [STOMP CONE] Jogador atingido pela ERUPÇÃO DE CRISTAIS! Dano: {damage}");
        }

        if (wasInvuln) return;

        // 2. Knockback pesado + impacto visceral
        Vector3 pushDir = Vector3.ProjectOnPlane(col.transform.position - origin, Vector3.up);
        if (pushDir.sqrMagnitude < 0.001f) pushDir = GetEffectiveForwardDirection();
        pushDir.Normalize();

        PlayerM pm = col.GetComponent<PlayerM>();
        if (pm == null) pm = col.GetComponentInParent<PlayerM>();
        if (pm != null)
        {
            pm.ApplyExternalKnockback(pushDir * Mathf.Max(22f, knockbackForce * 1.25f), 0.32f);
        }
        else
        {
            Rigidbody rb = col.GetComponent<Rigidbody>();
            if (rb == null) rb = col.GetComponentInParent<Rigidbody>();
            if (rb != null && !rb.isKinematic)
            {
                rb.linearVelocity = Vector3.zero;
                rb.AddForce((pushDir + Vector3.up * knockbackUpwardRatio).normalized * Mathf.Max(20f, knockbackForce * 1.2f), ForceMode.Impulse);
            }
        }

        Vector3 hitFxPos = col.transform.position + Vector3.up * 1.0f;
        VFXManager.Play(VFXType.ImpactFrame, hitFxPos, Quaternion.identity);
        VFXManager.Play(VFXType.ImpactEyeCandy, hitFxPos, Quaternion.identity);
        if (cachedBossController == null)
        {
            cachedBossController = bossOwner != null ? bossOwner.GetComponent<BossController>() : Object.FindFirstObjectByType<BossController>();
        }
        if (cachedBossController != null)
        {
            cachedBossController.TriggerHeavyPlayerHitFeedback(0.46f, 0.40f, 0.055f);
        }
        else
        {
            BossController.TriggerCameraShake(0.46f, 0.40f);
        }
    }

    private void ApplyHazardTickDamage(Collider col)
    {
        PlayerHealth ph = col.GetComponent<PlayerHealth>();
        if (ph == null) ph = col.GetComponentInParent<PlayerHealth>();
        if (ph != null)
        {
            // Passa o próprio objeto de hazard (IsInInitialBurstWave == false) para não dar Esquiva Perfeita ao encostar em cristais residuais
            ph.TakeDamage(hazardTickDamage, gameObject);
            if (showDebugLogs) Debug.Log($"💎 [CRISTAIS NO CHÃO] Jogador pisando nos cristais ativos! Dano contínuo: {hazardTickDamage}");
        }
    }

    private void OnDrawGizmosSelected()
    {
        if (!drawGizmos) return;

        Gizmos.color = new Color(0f, 0.9f, 1f, 0.45f);
        Vector3 origin = GetEffectiveOrigin();
        Vector3 forward = GetEffectiveForwardDirection();

        Quaternion leftRot = Quaternion.Euler(0, -coneAngle * 0.5f, 0);
        Quaternion rightRot = Quaternion.Euler(0, coneAngle * 0.5f, 0);

        Vector3 leftDir = leftRot * forward;
        Vector3 rightDir = rightRot * forward;

        Gizmos.DrawLine(origin, origin + leftDir * maxDistance);
        Gizmos.DrawLine(origin, origin + rightDir * maxDistance);
        Gizmos.DrawWireSphere(origin + forward * maxDistance, 1.0f);
    }
}
