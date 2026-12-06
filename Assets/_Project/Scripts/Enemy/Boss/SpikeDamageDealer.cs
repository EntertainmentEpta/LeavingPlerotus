using UnityEngine;

/// <summary>
/// Controla os espinhos de cristal do Boss:
///  • DANO GARANTIDO NA ERUPÇÃO: checa distância planar XZ direta contra o Player (imune ao spawn
///    3.6m abaixo do chão!) durante os primeiros [eruptionDamageWindow] segundos.
///  • SÓLIDO DEPOIS DA ERUPÇÃO: o bloqueador físico só liga após [solidActivationDelay]s, evitando
///    empurrar o jogador para o lado ANTES do dano registrar!
///  • ZERO DANO POR ENCOSTAR DEPOIS: encostar no cristal já erguido NÃO machuca o jogador,
///    mas continua sendo uma barreira física sólida intransponível.
/// </summary>
public class SpikeDamageDealer : MonoBehaviour
{
    [Header("Configurações de Dano (Apenas na Erupção)")]
    public int damage = 32;
    [Tooltip("Janela (em segundos) em que o espinho emergindo causa dano a quem estiver em cima dele.")]
    public float eruptionDamageWindow = 0.36f;
    [Tooltip("Raio planar XZ no chão considerado 'em cima' do espinho durante a erupção.")]
    public float eruptionHitRadius = 2.25f;

    [Header("Obstáculo Físico Sólido")]
    [Tooltip("Mantém o cristal sólido para o jogador não atravessar por dentro após emergir.")]
    public bool solidPhysicalObstacle = true;
    [Tooltip("Atraso (em segundos) para ativar o colisor sólido DEPOIS que o espinho termina de emergir e aplicar dano.")]
    [Range(0.05f, 0.45f)] public float solidActivationDelay = 0.18f;
    [Tooltip("Raio mínimo (em metros no mundo) do colisor sólido do espinho.")]
    [Range(0.45f, 2.5f)] public float minSolidRadius = 1.15f;
    [Tooltip("Raio máximo (em metros no mundo) do colisor sólido do espinho.")]
    [Range(0.80f, 3.0f)] public float maxSolidRadius = 1.95f;

    private float spawnTime;
    private bool hasDamagedPlayerThisEruption = false;
    private bool hasBuiltSolidBlocker = false;
    private GameObject solidBlockerObj;
    private CapsuleCollider solidBlocker;
    private float cachedWorldSolidRadius = 0.85f;
    private Vector3 cachedWorldXZOffset = Vector3.zero;
    private Transform cachedPlayerTransform;

    private static BossController cachedBossController;
    private static Collider[] cachedBossColliders;
    private static Transform cachedStaticPlayerTransform;

    private static BossController GetCachedBoss()
    {
        if (cachedBossController == null)
        {
            cachedBossController = Object.FindFirstObjectByType<BossController>();
            cachedBossColliders = cachedBossController != null
                ? cachedBossController.GetComponentsInChildren<Collider>(true)
                : null;
        }
        return cachedBossController;
    }

    private static Transform GetCachedPlayer()
    {
        if (cachedStaticPlayerTransform == null)
        {
            GameObject p = GameObject.FindGameObjectWithTag("Player");
            if (p != null) cachedStaticPlayerTransform = p.transform;
        }
        return cachedStaticPlayerTransform;
    }

    void Awake()
    {
        spawnTime = Time.time;

        // Desativa colisores antigos/trigger do prefab para evitar empurrão físico prematuro durante a subida
        Collider[] existingCols = GetComponentsInChildren<Collider>(true);
        foreach (Collider col in existingCols)
        {
            if (col == null) continue;
            col.isTrigger = true;
            col.enabled = false;
        }
    }

    void Start()
    {
        spawnTime = Time.time;
        cachedPlayerTransform = GetCachedPlayer();

        // Aplica dano de erupção IMEDIATAMENTE usando distância planar XZ (apenas se este espinho der dano na erupção)
        if (eruptionDamageWindow > 0.01f && damage > 0)
        {
            CheckEruptionAreaDamage();
        }
    }

    void OnDisable()
    {
        DestroySolidBlocker();
    }

    void OnDestroy()
    {
        DestroySolidBlocker();
    }

    private void DestroySolidBlocker()
    {
        if (solidBlockerObj != null)
        {
            Destroy(solidBlockerObj);
            solidBlockerObj = null;
            solidBlocker = null;
        }
    }

    /// <summary>
    /// Constrói um CapsuleCollider físico SÓLIDO independente no World Space (escala 1:1 sem distorção,
    /// sempre vertical com Rigidbody cinemático) medido pelos Bounds reais da malha do cristal já erguido!
    /// </summary>
    public void BuildSolidPhysicalBlocker()
    {
        DestroySolidBlocker();
        hasBuiltSolidBlocker = true;

        // Calcula os Bounds reais no mundo da malha visual do espinho (já na altura final do chão!)
        Bounds combinedBounds = new Bounds(transform.position + Vector3.up * 1.2f, new Vector3(1.6f, 2.8f, 1.6f));
        bool hasRenderer = false;
        Renderer[] rends = GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < rends.Length; i++)
        {
            Renderer r = rends[i];
            if (r == null || r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
            if (!hasRenderer)
            {
                combinedBounds = r.bounds;
                hasRenderer = true;
            }
            else
            {
                combinedBounds.Encapsulate(r.bounds);
            }
        }

        float measuredRadius = hasRenderer
            ? Mathf.Max(combinedBounds.extents.x, combinedBounds.extents.z) * 0.64f
            : 0.85f;
        cachedWorldSolidRadius = Mathf.Clamp(measuredRadius, minSolidRadius, maxSolidRadius);
        float worldHeight = hasRenderer
            ? Mathf.Clamp(combinedBounds.size.y, 2.6f, 6.0f)
            : 3.6f;

        Vector3 worldCenterXZ = hasRenderer
            ? new Vector3(combinedBounds.center.x, transform.position.y, combinedBounds.center.z)
            : transform.position;
        cachedWorldXZOffset = new Vector3(worldCenterXZ.x - transform.position.x, 0f, worldCenterXZ.z - transform.position.z);

        // Se o jogador ainda estiver exatamente dentro do raio sólido (ex.: usou dash/iframe na erupção),
        // empurra suavemente para fora da borda antes de ligar o colisor sólido para não prender o player dentro.
        if (cachedPlayerTransform != null)
        {
            Vector3 diffXZ = new Vector3(
                cachedPlayerTransform.position.x - worldCenterXZ.x,
                0f,
                cachedPlayerTransform.position.z - worldCenterXZ.z);
            float distXZ = diffXZ.magnitude;
            float safeDist = cachedWorldSolidRadius + 0.45f;
            if (distXZ < safeDist)
            {
                Vector3 pushDir = distXZ > 0.01f ? (diffXZ / distXZ) : Vector3.forward;
                cachedPlayerTransform.position += pushDir * (safeDist - distXZ);
            }
        }

        solidBlockerObj = new GameObject("SolidSpikeBlocker");
        solidBlockerObj.layer = 0; // Default — colide fisicamente com o Rigidbody do Player!
        solidBlockerObj.tag = "Untagged";
        solidBlockerObj.transform.position = worldCenterXZ;
        solidBlockerObj.transform.rotation = Quaternion.identity;
        solidBlockerObj.transform.localScale = Vector3.one;

        // Rigidbody cinemático garante colisão sólida contínua com o player (sem atravessar!)
        Rigidbody rb = solidBlockerObj.AddComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.useGravity = false;
        rb.interpolation = RigidbodyInterpolation.Interpolate;

        solidBlocker = solidBlockerObj.AddComponent<CapsuleCollider>();
        solidBlocker.isTrigger = false;
        solidBlocker.direction = 1; // Eixo Y (em pé)
        solidBlocker.radius = cachedWorldSolidRadius;
        solidBlocker.height = Mathf.Max(worldHeight, cachedWorldSolidRadius * 2.2f);
        solidBlocker.center = new Vector3(0f, worldHeight * 0.45f, 0f);

        // Ignora colisão física APENAS com o Boss (cacheado estaticamente — zero spike de FindFirstObjectByType!)
        BossController boss = GetCachedBoss();
        if (boss != null && cachedBossColliders != null)
        {
            for (int i = 0; i < cachedBossColliders.Length; i++)
            {
                Collider bCol = cachedBossColliders[i];
                if (bCol != null && bCol != solidBlocker)
                {
                    Physics.IgnoreCollision(solidBlocker, bCol, true);
                }
            }
        }
    }

    void LateUpdate()
    {
        if (solidBlockerObj != null)
        {
            solidBlockerObj.transform.position = transform.position + cachedWorldXZOffset;
            solidBlockerObj.transform.rotation = Quaternion.identity;
        }
    }

    void Update()
    {
        float age = Time.time - spawnTime;

        // 1. Dano garantido durante a janela de erupção (ANTES e durante a subida do cristal!)
        if (!hasDamagedPlayerThisEruption && damage > 0 && eruptionDamageWindow > 0.01f && age <= eruptionDamageWindow)
        {
            CheckEruptionAreaDamage();
        }

        // 2. Só ativa o obstáculo físico sólido APÓS o espinho emergir do subsolo (nunca empurra antes de dar dano!)
        if (solidPhysicalObstacle && !hasBuiltSolidBlocker && age >= solidActivationDelay)
        {
            BuildSolidPhysicalBlocker();
        }
    }

    private void CheckEruptionAreaDamage()
    {
        if (hasDamagedPlayerThisEruption || damage <= 0 || eruptionDamageWindow <= 0.01f) return;

        if (cachedPlayerTransform == null)
        {
            cachedPlayerTransform = GetCachedPlayer();
        }
        if (cachedPlayerTransform == null) return;

        // Checagem planar XZ direta: funciona perfeitamente mesmo quando o espinho nasce a -3.6m abaixo do piso!
        float dx = cachedPlayerTransform.position.x - transform.position.x;
        float dz = cachedPlayerTransform.position.z - transform.position.z;
        float planarDist = Mathf.Sqrt(dx * dx + dz * dz);
        if (planarDist > eruptionHitRadius) return;

        PlayerHealth ph = cachedPlayerTransform.GetComponent<PlayerHealth>();
        if (ph == null) ph = cachedPlayerTransform.GetComponentInParent<PlayerHealth>();
        if (ph == null) return;

        hasDamagedPlayerThisEruption = true;
        bool wasInvuln = ph.isInvulnerable;
        BossController boss = GetCachedBoss();
        ph.TakeDamage(damage, boss != null ? boss.gameObject : gameObject);

        // Respeita i-frames / Perfect Dash (não empurra nem aplica hitstop se o player esquivou!)
        if (wasInvuln) return;

        // Feedback visceral de impacto (partículas + shake + empurrão forte para fora do cristal!)
        VFXManager.Play(VFXType.ImpactEyeCandy, cachedPlayerTransform.position + Vector3.up * 1.1f, Quaternion.identity);
        if (boss != null)
        {
            boss.TriggerHeavyPlayerHitFeedback(0.28f, 0.24f, 0.045f);
        }
        else
        {
            BossController.TriggerCameraShake(0.28f, 0.24f);
        }

        Vector3 pushDir = new Vector3(dx, 0f, dz);
        if (pushDir.sqrMagnitude < 0.001f) pushDir = Vector3.forward;
        pushDir.Normalize();

        PlayerM pm = ph.GetComponent<PlayerM>();
        if (pm == null) pm = ph.GetComponentInParent<PlayerM>();
        if (pm != null)
        {
            pm.ApplyExternalKnockback(pushDir * 16.5f, 0.24f);
        }
    }
}
