using UnityEngine;
using UnityEngine.AI;
using System.Collections;

/// <summary>
/// IA da Aranha — Predadora ágil de "bate e recua" (Hit-and-Run):
/// • Persegue usando NavMesh + checagem de bordas/paredes.
/// • Ataca com um dash rápido e rente ao chão (sem pulo alto travando no ar).
/// • Característica principal (Retreat): logo após investir, recua rapidamente rente ao chão
///   mantendo o olhar no player (desviando na diagonal se houver parede atrás).
/// • Elite: 3 dashes rápidos em sequência finalizando com recuo.
/// • Crystal Tuner: mais rápida, menor cooldown e rastro/after-image ciano.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(DummyHealth))]
public class Spider_AI : MonoBehaviour
{
    private Transform playerTransform;
    private DummyHealth health;
    private Rigidbody rb;
    private SpiderDashVFX dashVFX;
    private AudioSource audioSource;

    [Header("Ativação")]
    public float activationDistance = 20f;
    private bool isActivated = false;

    [Header("Movimento")]
    [Tooltip("Velocidade de movimentação em direção ao player.")]
    public float moveSpeed = 4.6f;
    [Tooltip("Velocidade de rotação para olhar o player.")]
    public float rotationSpeed = 10f;

    [Header("Ataque (Pulo Longo e Telegrafado)")]
    [Tooltip("Velocidade horizontal da investida aérea.")]
    public float leapForce = 13.5f;
    [Tooltip("Altura máxima do arco parabólico do pulo no ar (metros).")]
    public float leapArcHeight = 2.1f;
    [Tooltip("Tempo de preparação/mira travada antes de saltar (permite o player ler e desviar).")]
    public float leapWindupDuration = 0.34f;
    [Tooltip("Elevação vertical legada (mantida para compatibilidade de serialização).")]
    public float leapUpForce = 0f;
    [Tooltip("Distância para iniciar o pulo de ataque.")]
    public float leapRange = 7.5f;
    [Tooltip("Cooldown entre ataques.")]
    public float leapCooldown = 2.4f;
    [Tooltip("Dano causado pelo pulo.")]
    public int leapDamage = 12;
    [Tooltip("Raio da hitbox durante o pulo.")]
    public float leapHitRadius = 1.45f;
    [Tooltip("Duração no ar do pulo para frente em segundos.")]
    public float leapDuration = 0.50f;
    [Tooltip("Pausa de recuperação ao pousar antes de voltar a agir.")]
    public float leapLandingDuration = 0.35f;

    [Header("Variação Elite — Pulo Duplo")]
    [Tooltip("Quantidade de pulos consecutivos quando a Aranha é Elite.")]
    public int eliteLeapCount = 2;
    [Tooltip("Intervalo entre cada pulo do Elite.")]
    public float elitePauseBetweenLeaps = 0.30f;

    [Header("Recuo Característico (Retreat)")]
    [Tooltip("Chance de recuar após o ataque.")]
    [Range(0f, 1f)]
    public float retreatChance = 0.55f;
    [Tooltip("Velocidade do recuo rente ao chão.")]
    public float retreatForce = 8.5f;
    [Tooltip("Duração do recuo.")]
    public float retreatDuration = 0.28f;
    [Tooltip("Cooldown mínimo entre recuos.")]
    public float retreatCooldown = 2.0f;

    [Header("Áudio — Movimentação (Passos)")]
    public AudioClip[] walkingSounds;
    [Range(0f, 1f)]
    public float walkingSoundVolume = 0.5f;
    public float stepInterval = 0.16f;
    private float stepTimer = 0f;

    [Header("Áudio — Ataque (Dash / Recuo)")]
    public AudioClip[] dashSounds;
    [Range(0f, 1f)]
    public float dashSoundVolume = 0.8f;

    [Header("Áudio — Dano Recebido (Hit)")]
    public AudioClip[] hitSounds;
    [Range(0f, 1f)]
    public float hitSoundVolume = 0.7f;

    [Header("Áudio — Morte (Die)")]
    public AudioClip[] dieSounds;
    [Range(0f, 1f)]
    public float dieSoundVolume = 0.8f;

    // ── Estados ─────────────────────────────────────────────────────
    private bool isWindingUpLeap = false;
    private bool isLeaping = false;
    private bool isRetreating = false;
    private float leapTimer = 0f;
    private float retreatTimer = 0f;
    private bool hasHitThisLeap = false;
    private bool isBuffed = false;

    private float originalMoveSpeed;
    private float originalLeapCooldown;

    private NavMeshPath navPath;
    private float navPathTimer = 0f;
    private int navCornerIndex = 0;

    private Coroutine activeAttackRoutine;

    public bool IsWindingUpLeap => isWindingUpLeap;
    public bool IsLeaping => isLeaping;
    public bool IsRetreating => isRetreating;
    private bool IsElite => health != null && health.isElite;

    // ─────────────────────────────────────────────────────────────────
    void Start()
    {
        rb = GetComponent<Rigidbody>();
        audioSource = GetComponent<AudioSource>();
        health = GetComponent<DummyHealth>();
        navPath = new NavMeshPath();

        rb.freezeRotation = true;

        if (GetComponent<NavMeshBoundaryConstraint>() == null)
            gameObject.AddComponent<NavMeshBoundaryConstraint>();

        originalMoveSpeed = moveSpeed;
        originalLeapCooldown = leapCooldown;

        dashVFX = GetComponent<SpiderDashVFX>();
        if (dashVFX == null)
            dashVFX = gameObject.AddComponent<SpiderDashVFX>();

        GameObject player = GameObject.FindGameObjectWithTag("Player");
        if (player != null)
            playerTransform = player.transform;

        if (health != null)
        {
            health.onDamageTaken += (damage, attacker) =>
            {
                ActivateSpider();
                PlayHitSound();
            };

            if (dieSounds != null && dieSounds.Length > 0)
                health.onDeath += PlayDieSound;

            health.onDeath += CleanupOnDeath;
        }
    }

    private void OnDisable() => CleanupActiveAttack();
    private void CleanupOnDeath() => CleanupActiveAttack();

    private void CleanupActiveAttack()
    {
        if (activeAttackRoutine != null)
        {
            StopCoroutine(activeAttackRoutine);
            activeAttackRoutine = null;
        }
        isWindingUpLeap = false;
        isLeaping = false;
        isRetreating = false;
        if (dashVFX != null) dashVFX.ForceClearTrail();
        if (rb != null) rb.linearVelocity = new Vector3(0f, rb.linearVelocity.y, 0f);
    }

    private bool IsDead() => health != null && health.CurrentHealth <= 0;

    public void ActivateSpider()
    {
        if (isActivated) return;
        isActivated = true;

        EnemyIdentity id = GetComponent<EnemyIdentity>() ?? GetComponentInChildren<EnemyIdentity>() ?? GetComponentInParent<EnemyIdentity>();
        if (id != null && BestiarioManager.instancia != null)
            BestiarioManager.instancia.Registrar(id);
    }

    private void PlayHitSound()
    {
        if (hitSounds == null || hitSounds.Length == 0) return;
        AudioClip clip = hitSounds[Random.Range(0, hitSounds.Length)];
        if (clip != null)
            PlayClipAtPointWithPitch(clip, transform.position, Random.Range(0.9f, 1.1f), hitSoundVolume);
    }

    private void PlayDieSound()
    {
        if (dieSounds == null || dieSounds.Length == 0) return;
        AudioClip clip = dieSounds[Random.Range(0, dieSounds.Length)];
        if (clip != null)
            PlayClipAtPointWithPitch(clip, transform.position, Random.Range(0.9f, 1.1f), dieSoundVolume);
    }

    // ─────────────────────────────────────────────────────────────────
    void Update()
    {
        if (IsDead()) return;

        if (playerTransform == null)
        {
            GameObject p = GameObject.FindGameObjectWithTag("Player");
            if (p != null) playerTransform = p.transform;
            else return;
        }

        if (leapTimer > 0f) leapTimer -= Time.deltaTime;
        if (retreatTimer > 0f) retreatTimer -= Time.deltaTime;

        if (!isActivated)
        {
            float distToPlayer = GetHorizontalDistance(transform.position, playerTransform.position);
            if (distToPlayer <= activationDistance)
                ActivateSpider();
            return;
        }

        if (isWindingUpLeap || isLeaping || isRetreating) return;

        UpdateNavPath();
        HandleRotation();
        HandleAttackTrigger();
    }

    void FixedUpdate()
    {
        if (IsDead())
        {
            if (rb != null) rb.linearVelocity = new Vector3(0f, rb.linearVelocity.y, 0f);
            return;
        }

        if (!isActivated || isWindingUpLeap || isLeaping || isRetreating) return;

        HandleMovement();
        HandleWalkingSound();
    }

    void HandleRotation()
    {
        Vector3 dir = ComputeChaseDirection();
        if (dir.sqrMagnitude > 0.001f)
        {
            Quaternion targetRotation = Quaternion.LookRotation(dir);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, rotationSpeed * Time.deltaTime);
        }
    }

    private void UpdateNavPath()
    {
        navPathTimer -= Time.deltaTime;
        if (navPathTimer > 0f) return;
        navPathTimer = 0.22f;

        if (navPath == null) navPath = new NavMeshPath();

        if (NavMesh.SamplePosition(transform.position, out NavMeshHit startHit, 3.5f, NavMesh.AllAreas) &&
            NavMesh.SamplePosition(playerTransform.position, out NavMeshHit targetHit, 3.5f, NavMesh.AllAreas))
        {
            if (NavMesh.CalculatePath(startHit.position, targetHit.position, NavMesh.AllAreas, navPath) &&
                navPath.corners != null && navPath.corners.Length > 1)
            {
                navCornerIndex = 1;
                return;
            }
        }

        navPath.ClearCorners();
        navCornerIndex = 0;
    }

    private Vector3 ComputeChaseDirection()
    {
        if (navPath != null && navPath.corners != null && navPath.corners.Length > 1)
        {
            while (navCornerIndex < navPath.corners.Length - 1)
            {
                Vector3 toCorner = navPath.corners[navCornerIndex] - transform.position;
                toCorner.y = 0f;
                if (toCorner.magnitude < 0.7f) navCornerIndex++;
                else break;
            }

            if (navCornerIndex < navPath.corners.Length)
            {
                Vector3 dir = navPath.corners[navCornerIndex] - transform.position;
                dir.y = 0f;
                if (dir.sqrMagnitude > 0.01f)
                    return dir.normalized;
            }
        }

        return GetDirectionToPlayerFlat();
    }

    void HandleMovement()
    {
        float distToPlayer = GetHorizontalDistance(transform.position, playerTransform.position);

        if (distToPlayer > leapRange * 0.90f)
        {
            Vector3 direction = ComputeChaseDirection();
            rb.linearVelocity = ComputeGroundAlignedVelocity(direction, moveSpeed, maxUpwardSpeed: 2.2f);
        }
        else
        {
            rb.linearVelocity = new Vector3(0f, rb.linearVelocity.y, 0f);
        }
    }

    void HandleAttackTrigger()
    {
        float distToPlayer = GetHorizontalDistance(transform.position, playerTransform.position);
        if (distToPlayer <= leapRange && leapTimer <= 0f)
        {
            activeAttackRoutine = StartCoroutine(PerformDashAttackSequence());
        }
    }

    // ── Ataque: Dash rápido rente ao chão (1x normal, 3x Elite) → Recuo característico ─
    IEnumerator PerformDashAttackSequence() =>
        DummyHealth.PauseAttackWhileStunned(this, PerformDashAttackSequenceSteps());

    private IEnumerator PerformDashAttackSequenceSteps()
    {
        int totalDashes = IsElite ? Mathf.Max(2, eliteLeapCount) : 1;
        leapTimer = leapCooldown;
        bool anyHit = false;

        for (int dashIdx = 0; dashIdx < totalDashes; dashIdx++)
        {
            if (IsDead() || playerTransform == null) { CleanupActiveAttack(); yield break; }

            // ── 1. PREPARAÇÃO / LOCK-ON TELEGRÁFICO (agacha, mira no player e trava a direção) ──
            isWindingUpLeap = true;
            rb.linearVelocity = new Vector3(0f, Mathf.Min(rb.linearVelocity.y, 0f), 0f);

            Vector3 dashDir = GetDirectionToPlayerFlat();
            float windupDur = Mathf.Max(0.15f, dashIdx == 0 ? leapWindupDuration : leapWindupDuration * 0.72f);
            float trackCutoff = windupDur * 0.65f;
            float windupElapsed = 0f;

            while (windupElapsed < windupDur)
            {
                if (IsDead() || playerTransform == null) { CleanupActiveAttack(); yield break; }

                // Acompanha o player nos primeiros 65% do windup e depois TRAVA a direção para permitir esquiva justa
                if (windupElapsed < trackCutoff)
                {
                    dashDir = GetDirectionToPlayerFlat();
                }

                if (dashDir.sqrMagnitude > 0.001f)
                {
                    transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dashDir), Time.deltaTime * 16f);
                }

                rb.linearVelocity = new Vector3(0f, Mathf.Min(rb.linearVelocity.y, 0f), 0f);
                windupElapsed += Time.deltaTime;
                yield return null;
            }

            isWindingUpLeap = false;
            if (dashDir.sqrMagnitude < 0.001f) dashDir = transform.forward;
            transform.rotation = Quaternion.LookRotation(dashDir);

            // ── 2. INVESTIDA AÉREA LONGA EM ARCO PARABÓLICO (LEAP) ──
            isLeaping = true;
            hasHitThisLeap = false;

            if (dashVFX != null)
            {
                dashVFX.StartDashEffect();
                dashVFX.SpawnAfterImage();
            }

            PlayDashSound();

            float dur = Mathf.Max(0.32f, leapDuration);
            float horizSpeed = leapForce;
            float arcH = Mathf.Max(0.8f, leapArcHeight);
            float launchY = transform.position.y;
            int ghostCount = (dashVFX != null) ? Mathf.Clamp(dashVFX.afterImageCount, 2, 4) : 3;
            float ghostInterval = dur / (ghostCount + 1);
            float nextGhostTime = ghostInterval;
            int obstacleMask = (1 << 0) | (1 << 3);
            bool hasNav = NavMesh.SamplePosition(transform.position, out _, 3.5f, NavMesh.AllAreas);
            bool hitWallMidAir = false;

            float elapsed = 0f;
            while (elapsed < dur)
            {
                if (IsDead()) { CleanupActiveAttack(); yield break; }

                float dt = Time.fixedDeltaTime;
                float t = Mathf.Clamp01(elapsed / dur);

                // Checa parede real e chão seguro à frente antes de avançar horizontalmente
                Vector3 ahead = transform.position + dashDir * 0.95f;
                bool wallAhead = HasRealWallAhead(dashDir, 0.95f, obstacleMask);
                bool safeGround = HasSafeGroundAhead(ahead, hasNav, 2.2f);

                if (wallAhead || !safeGround)
                {
                    hitWallMidAir = true;
                }

                // Velocidade horizontal comprometida para frente (desacelera suavemente no pouso)
                float speedCurve = hitWallMidAir ? 0f : Mathf.Lerp(1.12f, 0.72f, t);
                // Arco parabólico real no eixo Y: sobe na primeira metade, plana no topo e desce na segunda metade
                float verticalVel = (4f * arcH / dur) * (1f - 2f * t);

                rb.linearVelocity = new Vector3(
                    dashDir.x * horizSpeed * speedCurve,
                    verticalVel,
                    dashDir.z * horizSpeed * speedCurve
                );

                // Verifica impacto no player durante a investida
                if (!hasHitThisLeap)
                {
                    Vector3 hitCenter = new Vector3(transform.position.x, Mathf.Min(transform.position.y, launchY + 1.0f), transform.position.z);
                    Collider[] hits = Physics.OverlapSphere(hitCenter, leapHitRadius);
                    for (int i = 0; i < hits.Length; i++)
                    {
                        Collider hit = hits[i];
                        if (!hit.CompareTag("Player")) continue;

                        PlayerHealth playerHealth = hit.GetComponent<PlayerHealth>() ?? hit.GetComponentInParent<PlayerHealth>();
                        if (playerHealth != null)
                        {
                            int dmg = IsElite ? Mathf.RoundToInt(leapDamage * 1.15f) : leapDamage;
                            playerHealth.TakeMeleeDamage(dmg, gameObject);
                            hasHitThisLeap = true;
                            anyHit = true;
                            break;
                        }
                    }
                }

                if (dashVFX != null && elapsed >= nextGhostTime)
                {
                    dashVFX.SpawnAfterImage();
                    nextGhostTime += ghostInterval;
                }

                elapsed += dt;
                yield return new WaitForFixedUpdate();
            }

            if (dashVFX != null) dashVFX.StopDashEffect();
            rb.linearVelocity = new Vector3(0f, Mathf.Min(rb.linearVelocity.y, -2.5f), 0f);
            isLeaping = false;

            // ── 3. RECUPERAÇÃO NO POUSO ──
            if (dashIdx < totalDashes - 1)
            {
                float pElapsed = 0f;
                float pause = Mathf.Max(0.20f, elitePauseBetweenLeaps);
                while (pElapsed < pause)
                {
                    if (IsDead() || playerTransform == null) { CleanupActiveAttack(); yield break; }
                    Vector3 aim = GetDirectionToPlayerFlat();
                    if (aim.sqrMagnitude > 0.001f)
                        transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(aim), Time.deltaTime * 12f);
                    rb.linearVelocity = new Vector3(0f, rb.linearVelocity.y, 0f);
                    pElapsed += Time.deltaTime;
                    yield return null;
                }
            }
            else if (leapLandingDuration > 0.01f)
            {
                yield return new WaitForSeconds(leapLandingDuration);
            }
        }

        // ── RECUO CARACTERÍSTICO (Retreat mais calmo e previsível) ─
        bool shouldRetreat = !IsDead() && retreatTimer <= 0f && (anyHit || Random.value < retreatChance);
        if (shouldRetreat)
        {
            yield return StartCoroutine(PerformRetreatRoutine());
        }

        activeAttackRoutine = null;
    }

    IEnumerator PerformRetreatRoutine()
    {
        isRetreating = true;
        retreatTimer = retreatCooldown;

        // Tenta recuar direto para trás; se houver parede/borda, desvia na diagonal mantendo distância do player
        Vector3 awayDir = -GetDirectionToPlayerFlat();
        Vector3 chosenDir = PickSafeRetreatDirection(awayDir);

        if (chosenDir.sqrMagnitude < 0.01f)
        {
            isRetreating = false;
            yield break;
        }

        if (dashVFX != null)
        {
            dashVFX.StartDashEffect();
            dashVFX.SpawnAfterImage();
        }

        PlayDashSound(pitchBoost: 1.18f);

        float dur = Mathf.Max(0.16f, retreatDuration);
        float elapsed = 0f;
        int obstacleMask = (1 << 0) | (1 << 3);
        bool hasNav = NavMesh.SamplePosition(transform.position, out _, 3f, NavMesh.AllAreas);
        float nextGhost = dur * 0.45f;

        while (elapsed < dur)
        {
            if (IsDead()) { CleanupActiveAttack(); yield break; }

            Vector3 ahead = transform.position + chosenDir * 0.9f;
            bool wallAhead = HasRealWallAhead(chosenDir, 0.8f, obstacleMask);
            bool safeGround = HasSafeGroundAhead(ahead, hasNav, 1.8f);

            if (wallAhead || !safeGround)
                break;

            // Deslize rápido de recuo acompanhando o relevo do chão com desaceleração natural no final
            float speedCurve = Mathf.Lerp(1.2f, 0.45f, elapsed / dur);
            rb.linearVelocity = ComputeGroundAlignedVelocity(chosenDir, retreatForce * speedCurve, maxUpwardSpeed: 2.8f);

            // Mantém o olhar/presas travados no player enquanto recua de costas!
            Vector3 facePlayer = GetDirectionToPlayerFlat();
            if (facePlayer.sqrMagnitude > 0.001f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(facePlayer), Time.deltaTime * 16f);

            if (dashVFX != null && elapsed >= nextGhost)
            {
                dashVFX.SpawnAfterImage();
                nextGhost = dur + 1f;
            }

            elapsed += Time.deltaTime;
            yield return null;
        }

        if (dashVFX != null) dashVFX.StopDashEffect();
        rb.linearVelocity = new Vector3(0f, Mathf.Min(rb.linearVelocity.y, 0f), 0f);
        yield return new WaitForSeconds(0.12f);

        isRetreating = false;
    }

    private Vector3 PickSafeRetreatDirection(Vector3 straightBack)
    {
        int obstacleMask = (1 << 0) | (1 << 3);
        bool hasNav = NavMesh.SamplePosition(transform.position, out _, 3f, NavMesh.AllAreas);
        float sideSign = Random.value > 0.5f ? 1f : -1f;

        float[] testAngles = { 0f, 38f * sideSign, -38f * sideSign, 72f * sideSign, -72f * sideSign };
        foreach (float angle in testAngles)
        {
            Vector3 dir = Quaternion.Euler(0f, angle, 0f) * straightBack;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.001f) continue;
            dir.Normalize();

            bool wallBlocked = HasRealWallAhead(dir, 2.2f, obstacleMask);
            Vector3 probe = transform.position + dir * 2.0f;
            bool safeGround = HasSafeGroundAhead(probe, hasNav, 1.8f);

            if (!wallBlocked && safeGround)
                return dir;
        }

        return Vector3.zero;
    }

    private bool IsOwnOrActorCollider(Collider col)
    {
        if (col == null || col.isTrigger) return true;
        if (col.transform.IsChildOf(transform) || transform.IsChildOf(col.transform)) return true;
        if (col.CompareTag("Player") || col.GetComponentInParent<PlayerHealth>() != null) return true;
        if (col.GetComponentInParent<DummyHealth>() != null || col.GetComponentInParent<ShardSwarmHealth>() != null) return true;
        return false;
    }

    private bool HasRealWallAhead(Vector3 flatDir, float distance, int obstacleMask)
    {
        Vector3 origin = transform.position + Vector3.up * 0.75f;
        RaycastHit[] hits = Physics.SphereCastAll(origin, 0.30f, flatDir, distance, obstacleMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < hits.Length; i++)
        {
            RaycastHit hit = hits[i];
            if (IsOwnOrActorCollider(hit.collider)) continue;
            // Superfícies de piso ou rampas suaves não são paredes
            if (hit.normal.y > 0.45f) continue;
            return true;
        }
        return false;
    }

    private bool HasSafeGroundAhead(Vector3 probePos, bool hasNav, float navTolerance)
    {
        bool floorAhead = false;
        RaycastHit[] floorHits = Physics.RaycastAll(probePos + Vector3.up * 3.0f, Vector3.down, 12f, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < floorHits.Length; i++)
        {
            RaycastHit hit = floorHits[i];
            if (IsOwnOrActorCollider(hit.collider)) continue;
            if (hit.normal.y > 0.30f)
            {
                floorAhead = true;
                break;
            }
        }

        if (!floorAhead) return false;
        if (!hasNav) return true;
        return NavMesh.SamplePosition(probePos, out _, navTolerance, NavMesh.AllAreas);
    }

    private Vector3 ComputeGroundAlignedVelocity(Vector3 flatDir, float horizontalSpeed, float maxUpwardSpeed)
    {
        Vector3 desiredVel = new Vector3(flatDir.x * horizontalSpeed, rb.linearVelocity.y, flatDir.z * horizontalSpeed);

        RaycastHit[] groundHits = Physics.RaycastAll(transform.position + Vector3.up * 0.6f, Vector3.down, 2.2f, ~0, QueryTriggerInteraction.Ignore);
        float bestDist = float.MaxValue;
        Vector3 groundNormal = Vector3.up;
        bool foundGround = false;

        for (int i = 0; i < groundHits.Length; i++)
        {
            RaycastHit hit = groundHits[i];
            if (IsOwnOrActorCollider(hit.collider)) continue;
            if (hit.normal.y > 0.45f && hit.distance < bestDist)
            {
                bestDist = hit.distance;
                groundNormal = hit.normal;
                foundGround = true;
            }
        }

        if (foundGround)
        {
            Vector3 slopeDir = Vector3.ProjectOnPlane(flatDir, groundNormal);
            if (slopeDir.sqrMagnitude > 0.0001f)
            {
                slopeDir.Normalize();
                Vector3 projected = slopeDir * horizontalSpeed;
                float clampedY = Mathf.Clamp(projected.y, Mathf.Min(rb.linearVelocity.y, -0.5f), maxUpwardSpeed);
                desiredVel = new Vector3(projected.x, clampedY, projected.z);
            }
        }

        return desiredVel;
    }

    // ── Crystal Tuner Buff ──────────────────────────────────────────
    public void SetBuff(bool active)
    {
        if (active && !isBuffed)
        {
            isBuffed = true;
            moveSpeed = originalMoveSpeed * 1.20f;
            leapCooldown = originalLeapCooldown * 0.75f;
            if (dashVFX != null) dashVFX.SetBuffTint(true);
        }
        else if (!active && isBuffed)
        {
            isBuffed = false;
            moveSpeed = originalMoveSpeed;
            leapCooldown = originalLeapCooldown;
            if (dashVFX != null) dashVFX.SetBuffTint(false);
        }
    }

    // ── Auxiliares ──────────────────────────────────────────────────
    private Vector3 GetDirectionToPlayerFlat()
    {
        if (playerTransform == null) return transform.forward;
        Vector3 dir = playerTransform.position - transform.position;
        dir.y = 0f;
        return dir.sqrMagnitude > 0.001f ? dir.normalized : transform.forward;
    }

    private static float GetHorizontalDistance(Vector3 a, Vector3 b)
    {
        float dx = a.x - b.x;
        float dz = a.z - b.z;
        return Mathf.Sqrt(dx * dx + dz * dz);
    }

    private void HandleWalkingSound()
    {
        if (rb == null) return;
        Vector3 flatVelocity = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z);
        if (flatVelocity.magnitude > 0.2f)
        {
            stepTimer -= Time.fixedDeltaTime;
            if (stepTimer <= 0f)
            {
                PlayWalkingSound();
                stepTimer = stepInterval;
            }
        }
        else
        {
            stepTimer = 0f;
        }
    }

    private void PlayWalkingSound()
    {
        if (walkingSounds == null || walkingSounds.Length == 0) return;
        AudioClip clip = walkingSounds[Random.Range(0, walkingSounds.Length)];
        if (clip != null)
            PlayClipAtPointWithPitch(clip, transform.position, Random.Range(0.9f, 1.1f), walkingSoundVolume);
    }

    private void PlayDashSound(float pitchBoost = 1f)
    {
        if (dashSounds == null || dashSounds.Length == 0) return;
        AudioClip clip = dashSounds[Random.Range(0, dashSounds.Length)];
        if (clip != null)
            PlayClipAtPointWithPitch(clip, transform.position, Random.Range(0.92f, 1.08f) * pitchBoost, dashSoundVolume);
    }

    private void PlayClipAtPointWithPitch(AudioClip clip, Vector3 position, float pitch, float volume)
    {
        if (clip == null) return;
        float effectiveVolume = volume * GlobalAudioManager.SFXVolumeMultiplier;
        if (effectiveVolume <= 0.001f) return;

        if (audioSource != null)
        {
            audioSource.pitch = pitch;
            if (audioSource.outputAudioMixerGroup == null && GlobalAudioManager.Instance != null && GlobalAudioManager.Instance.sfxGroup != null)
                audioSource.outputAudioMixerGroup = GlobalAudioManager.Instance.sfxGroup;
            audioSource.PlayOneShot(clip, effectiveVolume);
        }
        else
        {
            AudioSource.PlayClipAtPoint(clip, position, effectiveVolume);
        }
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, activationDistance);

        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, leapRange);

        Gizmos.color = Color.magenta;
        Gizmos.DrawWireSphere(transform.position, leapHitRadius);
    }
}
