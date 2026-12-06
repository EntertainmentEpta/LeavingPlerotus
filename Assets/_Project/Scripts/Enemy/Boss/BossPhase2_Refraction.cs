using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Fase 2 — Caçada dos Espelhos (Refração Prismática)
///
///  • Ativa em thresholds de HP na Fase 2 (56% e 43%) ou sob demanda no Sandbox (F8).
///  • Gera 3 Espelhos IDÊNTICOS em triângulo amplo (9.0m) ao redor do jogador — SEM indicação
///    visual entregando qual dos 3 é o verdadeiro!
///  • O Boss real já fica vulnerável durante o preparo: se o jogador adivinhar/acertar ou der
///    Dash Perfeito no ataque da emboscada, QUEBRA A REFRAÇÃO com Poise Break + Stagger!
///  • Ao se materializar, a IA avalia a distância real do player e escolhe o golpe certo:
///    Giro 360°, Swipe, Punch ou Stomp!
/// </summary>
[RequireComponent(typeof(BossController))]
[AddComponentMenu("Boss/BossPhase2_Refraction")]
public class BossPhase2_Refraction : MonoBehaviour
{
    private BossController bossController;
    private DummyHealth health;
    private NavMeshAgent agent;
    private Transform playerTransform;
    private Renderer[] renderers;

    [Header("Caçada dos Espelhos — Configuração")]
    public int maxRefractionUses = 2;
    public float[] refractionThresholds = { 0.56f, 0.43f };
    public int ambushWavesPerUse = 2;

    [Tooltip("Raio fechado do triângulo de espelhos ao redor do jogador (metros) para que TODOS os ataques alcancem quem ficar parado!")]
    public float mirrorRingRadius = 5.4f;

    [Tooltip("Tempo ágil de tensão com os 3 espelhos idênticos antes do real se revelar e golpear.")]
    public float mirrorAnticipationTime = 0.72f;

    [Header("Visual Prismático (Idêntico nos 3 Espelhos!)")]
    public Color unifiedMirrorColor = new Color(0.55f, 0.72f, 1f, 0.68f);

    [Header("Pose Congelada de Prévia nos 3 Espelhos (~30% do Ataque)")]
    [Tooltip("Frame normalizado (0.0 a 0.55) congelado nos 3 hologramas quando o golpe for STOMP (ex: 0.28 = pé erguido no ar!).")]
    [Range(0.05f, 0.55f)] public float stompPreviewNormalizedTime = 0.28f;
    [Tooltip("Frame normalizado congelado nos 3 hologramas quando o golpe for SWIPE.")]
    [Range(0.05f, 0.55f)] public float swipePreviewNormalizedTime = 0.28f;
    [Tooltip("Frame normalizado congelado nos 3 hologramas quando o golpe for PUNCH.")]
    [Range(0.05f, 0.55f)] public float punchPreviewNormalizedTime = 0.34f;
    [Tooltip("Frame normalizado congelado nos 3 hologramas quando o golpe for GIRO 360°.")]
    [Range(0.05f, 0.55f)] public float spin360PreviewNormalizedTime = 0.25f;

    [Header("Debug")]
    public bool showDebugLog = true;

    private int refractionUsesRemaining;
    private int nextThresholdIndex = 0;
    private bool isRefracting = false;
    private bool isPhase2Active = false;
    private bool canBeBrokenByHit = false;
    private bool isAmbushAttacking = false;
    private Coroutine refractionCoroutine;
    private readonly List<GameObject> spawnedMirrorObjects = new List<GameObject>();

    public bool IsRefracting => isRefracting;
    public bool IsAmbushActive => isRefracting && (canBeBrokenByHit || isAmbushAttacking);

    void Awake()
    {
        bossController = GetComponent<BossController>();
        health = GetComponent<DummyHealth>();
        agent = GetComponent<NavMeshAgent>();
    }

    void OnEnable()
    {
        BossEvents.OnPhaseChanged += OnPhaseChanged;
        BossEvents.OnBossFightStarted += OnFightStarted;
        BossEvents.OnBossDefeated += OnBossDefeated;
        if (bossController != null) bossController.OnTookDamage += OnTookDamage;
    }

    void OnDisable()
    {
        BossEvents.OnPhaseChanged -= OnPhaseChanged;
        BossEvents.OnBossFightStarted -= OnFightStarted;
        BossEvents.OnBossDefeated -= OnBossDefeated;
        if (bossController != null) bossController.OnTookDamage -= OnTookDamage;
    }

    void Start()
    {
        refractionUsesRemaining = maxRefractionUses;
        renderers = CollectPhase2Renderers();

        if (bossController != null)
        {
            bossController.OnTookDamage -= OnTookDamage;
            bossController.OnTookDamage += OnTookDamage;
        }
    }

    private Renderer[] CollectPhase2Renderers()
    {
        Transform root = (bossController != null && bossController.visualPhase2 != null)
            ? bossController.visualPhase2.transform
            : transform;
        Renderer[] found = root.GetComponentsInChildren<Renderer>(true);
        List<Renderer> filtered = new List<Renderer>(found.Length);
        foreach (Renderer r in found)
        {
            if (r == null || r is ParticleSystemRenderer || r is TrailRenderer || r.gameObject == gameObject) continue;
            if (r.gameObject.name.EndsWith("_XRaySilhouette")) continue;
            if (bossController != null && bossController.visualPhase3 != null && r.transform.IsChildOf(bossController.visualPhase3.transform))
                continue;
            filtered.Add(r);
        }
        return filtered.ToArray();
    }

    void Update()
    {
        if (bossController == null) bossController = GetComponent<BossController>();
        if (bossController == null || bossController.IsDead || bossController.IsStunned) return;

        if (isPhase2Active && !isRefracting)
        {
            CheckRefractionThreshold();
        }
    }

    void OnFightStarted()
    {
        GameObject player = GameObject.FindGameObjectWithTag("Player");
        if (player != null) playerTransform = player.transform;
    }

    void OnPhaseChanged(int newPhase)
    {
        if (newPhase == 2)
        {
            isPhase2Active = true;
            nextThresholdIndex = 0;
            refractionUsesRemaining = maxRefractionUses;
            if (isRefracting) CancelRefraction(wasBroken: false);
        }
        else
        {
            isPhase2Active = false;
            if (isRefracting) CancelRefraction(wasBroken: false);
        }
    }

    void OnBossDefeated()
    {
        isPhase2Active = false;
        if (isRefracting) CancelRefraction(wasBroken: false);
    }

    private void CheckRefractionThreshold()
    {
        if (refractionUsesRemaining <= 0) return;
        if (refractionThresholds == null || nextThresholdIndex >= refractionThresholds.Length) return;
        if (health == null || bossController == null || !bossController.CanInitiateAction || bossController.OverrideMovement) return;

        if (bossController.HealthPercent <= refractionThresholds[nextThresholdIndex])
        {
            nextThresholdIndex++;
            refractionUsesRemaining--;
            StartRefractionHunt();
        }
    }

    public void TriggerRefractionForSandbox()
    {
        if (bossController == null) bossController = GetComponent<BossController>();
        if (bossController == null || bossController.IsDead) return;
        isPhase2Active = true;
        if (isRefracting) CancelRefraction(wasBroken: false);
        StartRefractionHunt();
    }

    private void StartRefractionHunt()
    {
        if (isRefracting || bossController == null) return;
        refractionCoroutine = StartCoroutine(MirrorHuntRoutine());
    }

    private void OnTookDamage()
    {
        if (!isRefracting || !canBeBrokenByHit) return;
        if (showDebugLog) Debug.Log("[BossPhase2] 💎 REFRAÇÃO QUEBRADA POR GOLPE NO ESPELHO REAL!");
        BreakRefractionWithStagger();
    }

    public void NotifyAmbushPerfectDodged()
    {
        if (!isRefracting || (!isAmbushAttacking && !canBeBrokenByHit)) return;
        if (showDebugLog) Debug.Log("[BossPhase2] ⚡ REFRAÇÃO QUEBRADA POR DASH PERFEITO NA EMBOSCADA!");
        BreakRefractionWithStagger();
    }

    private void BreakRefractionWithStagger()
    {
        CancelRefraction(wasBroken: true);
        if (bossController != null && !bossController.IsDead)
        {
            VFXManager.Play(VFXType.ImpactFrame, transform.position + Vector3.up * 1.4f, Quaternion.identity);
            VFXManager.Play(VFXType.ImpactEyeCandy, transform.position + Vector3.up * 1.4f, Quaternion.identity);
            bossController.TriggerPoiseBreak(2.6f);
        }
    }

    public void CancelRefraction(bool wasBroken = false)
    {
        if (refractionCoroutine != null)
        {
            StopCoroutine(refractionCoroutine);
            refractionCoroutine = null;
        }

        CleanupMirrorObjects();

        isRefracting = false;
        canBeBrokenByHit = false;
        isAmbushAttacking = false;

        if (health != null && (bossController == null || !bossController.IsDead)) health.isInvulnerable = false;
        SetRenderersVisibility(true);

        if (bossController != null)
        {
            bossController.RestoreAnimatorSpeedAfterMirrorPreview();
            bossController.SetRefraction(false);
            bossController.EndExternalRefractionAmbush(wasBroken);
        }

        if (agent != null && agent.enabled)
        {
            if (NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 6.0f, NavMesh.AllAreas))
            {
                agent.Warp(hit.position);
            }
            agent.updatePosition = true;
            agent.updateRotation = true;
        }
    }

    private IEnumerator MirrorHuntRoutine()
    {
        isRefracting = true;
        canBeBrokenByHit = false;
        isAmbushAttacking = false;

        if (playerTransform == null && bossController != null)
            playerTransform = bossController.playerTransform;
        if (playerTransform == null)
        {
            GameObject p = GameObject.FindGameObjectWithTag("Player");
            if (p != null) playerTransform = p.transform;
        }

        bossController.BeginExternalRefractionAmbush();
        bossController.SetRefraction(true);

        int waves = Mathf.Max(1, ambushWavesPerUse);

        for (int wave = 0; wave < waves; wave++)
        {
            if (!isRefracting || bossController.IsDead || bossController.IsStunned || !isPhase2Active)
                yield break;

            // 1. Flash Prismático rápido de desaparecimento (0.42s)
            if (health != null) health.isInvulnerable = true;
            canBeBrokenByHit = false;
            isAmbushAttacking = false;

            VFXManager.Play(VFXType.ImpactFrame, transform.position + Vector3.up * 1.3f, Quaternion.identity);
            bossController.PlayRefractionSound();
            SetRenderersVisibility(false);

            if (agent != null && agent.enabled && agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.velocity = Vector3.zero;
            }

            yield return new WaitForSeconds(0.28f);
            if (!isRefracting || bossController.IsDead || bossController.IsStunned) yield break;

            // 2. Triângulo agressivo (5.4m) ao redor do player no NavMesh — ficar parado é punido!
            Vector3 center = playerTransform != null ? playerTransform.position : transform.position;
            Vector3[] slots = ComputeMirrorTriangleSlots(center, mirrorRingRadius);
            int realIndex = Random.Range(0, slots.Length);
            Vector3 realPos = slots[realIndex];

            Vector3 dirToPlayer = Vector3.ProjectOnPlane(center - realPos, Vector3.up);
            if (dirToPlayer.sqrMagnitude < 0.001f) dirToPlayer = transform.forward;
            dirToPlayer.Normalize();
            Quaternion realRot = Quaternion.LookRotation(dirToPlayer, Vector3.up);

            if (agent != null && agent.enabled)
                agent.Warp(realPos);
            else
                transform.position = realPos;
            transform.rotation = realRot;

            if (health != null) health.isInvulnerable = false;
            canBeBrokenByHit = true;

            // 3. Pré-escolhe o ataque da emboscada e CONGELA o esqueleto em ~30% da animação
            //    para que TODOS OS 3 ESPELHOS mostrem a pose do golpe (ex: pé erguido no Stomp!)
            //    sem revelar qual dos 3 é o real!
            float plannedDist = Vector3.Distance(
                new Vector3(realPos.x, 0f, realPos.z),
                new Vector3(center.x, 0f, center.z));
            string plannedAttack = bossController.SelectMirrorAmbushAttackByDistance(plannedDist);
            float previewNorm = GetPreviewNormalizedTime(plannedAttack);
            bossController.PrepareMirrorPreviewPose(plannedAttack, previewNorm);

            CleanupMirrorObjects();
            for (int i = 0; i < slots.Length; i++)
            {
                Vector3 look = Vector3.ProjectOnPlane(center - slots[i], Vector3.up);
                Quaternion rot = look.sqrMagnitude > 0.001f ? Quaternion.LookRotation(look.normalized, Vector3.up) : Quaternion.identity;

                GameObject holo = bossController.SpawnMirrorHuntHologram(
                    slots[i],
                    rot,
                    mirrorAnticipationTime + 0.06f,
                    unifiedMirrorColor,
                    0.66f,
                    isDecoy: true
                );
                if (holo != null) spawnedMirrorObjects.Add(holo);
            }

            float elapsed = 0f;
            while (elapsed < mirrorAnticipationTime)
            {
                if (!isRefracting || bossController.IsDead || bossController.IsStunned)
                {
                    bossController.RestoreAnimatorSpeedAfterMirrorPreview();
                    CleanupMirrorObjects();
                    yield break;
                }

                elapsed += Time.deltaTime;
                if (playerTransform != null)
                {
                    Vector3 aim = Vector3.ProjectOnPlane(playerTransform.position - transform.position, Vector3.up);
                    if (aim.sqrMagnitude > 0.01f)
                        transform.rotation = Quaternion.LookRotation(aim.normalized, Vector3.up);
                }
                yield return null;
            }

            // 4. REVELAÇÃO & CONTINUAÇÃO DIRETA DA POSE (~30% -> IMPACTO RÁPIDO E LEGÍVEL!)
            CleanupMirrorObjects();
            SetRenderersVisibility(true);
            canBeBrokenByHit = false;
            isAmbushAttacking = true;

            VFXManager.Play(VFXType.WWExplosionVariant1, transform.position + Vector3.up * 0.6f, Quaternion.identity, 0.55f);

            // Continua exatamente da pose congelada dos espelhos (ex: pé já no ar pisa direto no chão!)
            yield return StartCoroutine(bossController.ExecutePreselectedMirrorAmbushAttack(plannedAttack, previewNorm));

            isAmbushAttacking = false;
            if (!isRefracting || bossController.IsDead || bossController.IsStunned) yield break;

            if (wave < waves - 1)
            {
                yield return new WaitForSeconds(0.34f);
            }
        }

        if (isRefracting)
        {
            if (showDebugLog) Debug.Log("[BossPhase2] Caçada dos Espelhos concluída!");
            CancelRefraction(wasBroken: false);
        }
    }

    private float GetPreviewNormalizedTime(string attackKey)
    {
        if (attackKey == "bossStomp") return Mathf.Clamp(stompPreviewNormalizedTime, 0.05f, 0.55f);
        if (attackKey == "bossSwipe") return Mathf.Clamp(swipePreviewNormalizedTime, 0.05f, 0.55f);
        if (attackKey == "bossPunch") return Mathf.Clamp(punchPreviewNormalizedTime, 0.05f, 0.55f);
        if (attackKey == "bossSpin360") return Mathf.Clamp(spin360PreviewNormalizedTime, 0.05f, 0.55f);
        return 0.28f;
    }

    private Vector3[] ComputeMirrorTriangleSlots(Vector3 center, float radius)
    {
        Vector3[] pts = new Vector3[3];
        float baseAng = Random.Range(0f, 360f) * Mathf.Deg2Rad;
        for (int i = 0; i < 3; i++)
        {
            float ang = baseAng + i * (Mathf.PI * 2f / 3f);
            Vector3 candidate = center + new Vector3(Mathf.Cos(ang) * radius, 0f, Mathf.Sin(ang) * radius);
            if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, 5.5f, NavMesh.AllAreas))
            {
                pts[i] = hit.position;
            }
            else
            {
                pts[i] = new Vector3(candidate.x, transform.position.y, candidate.z);
            }
        }
        return pts;
    }

    private void CleanupMirrorObjects()
    {
        for (int i = 0; i < spawnedMirrorObjects.Count; i++)
        {
            if (spawnedMirrorObjects[i] != null) Destroy(spawnedMirrorObjects[i]);
        }
        spawnedMirrorObjects.Clear();
    }

    public void SetTemporaryVisibility(bool tempVisible)
    {
        SetRenderersVisibility(tempVisible);
    }

    private void SetRenderersVisibility(bool visible)
    {
        if (renderers == null || renderers.Length == 0)
            renderers = CollectPhase2Renderers();

        foreach (Renderer rend in renderers)
        {
            if (rend == null || rend is ParticleSystemRenderer || rend is TrailRenderer) continue;
            if (rend.gameObject == gameObject) continue;
            if (rend is SkinnedMeshRenderer skinned) skinned.updateWhenOffscreen = true;
            rend.enabled = visible;
        }
    }
}
