using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Habilidade Ultimate da Glaive (Bumerangue) — "Salto Dimensional".
///
/// Fluxos suportados:
/// - Fluxo A (Lâmina já arremessada no ar): Teleporta imediatamente até a posição atual da lâmina.
/// - Fluxo B (Lâmina na mão / costas / escudo): Executa um arremesso energizado na direção da mira
///   e teleporta automaticamente ao atingir o alcance máximo ou colidir com obstáculo/parede.
///
/// Segurança:
/// - Valida o destino com NavMesh.SamplePosition; se nenhum ponto válido existir no raio configurado,
///   cancela o teleporte sem consumir a carga da Ultimate.
/// - Executa o deslocamento via agent.Warp() + sincronização de Transform/Rigidbody/PlayerM,
///   contornando a trava do Dash normal e preservando updatePosition=false do NavMeshAgent.
/// - Ao chegar, recupera instantaneamente a Glaive para a mão do jogador e aplica dano + stun
///   uma única vez a cada inimigo ao longo do trajeto.
/// </summary>
public class Ultimate_Glaive : MonoBehaviour
{
    [Header("Salto Dimensional — Combate e Rastro")]
    [Tooltip("Dano aplicado aos inimigos atingidos ao longo do trajeto entre origem e destino.")]
    [SerializeField, Min(1)] private int pathDamage = 200;

    [Tooltip("Duração do efeito de Stun (em segundos) aplicado aos inimigos atingidos no rastro.")]
    [SerializeField, Min(0f)] private float stunDuration = 1.5f;

    [Tooltip("Largura (raio em metros) da cápsula de detecção de inimigos ao longo do trajeto.")]
    [SerializeField, Min(0.2f)] private float trailWidthRadius = 1.5f;

    [Tooltip("Camadas verificadas na detecção de inimigos (padrão: todas as camadas).")]
    [SerializeField] private LayerMask enemyDetectionMask = ~0;

    [Header("Salto Dimensional — Arremesso Energizado (Fluxo B)")]
    [Tooltip("Multiplicador de velocidade da Glaive durante o arremesso energizado da Ultimate.")]
    [SerializeField, Min(0.5f)] private float energizedThrowSpeedMultiplier = 1.3f;

    [Tooltip("Tempo limite de segurança (segundos) caso o arremesso energizado seja interrompido inesperadamente.")]
    [SerializeField, Min(0.5f)] private float energizedThrowTimeout = 2.5f;

    [Header("Salto Dimensional — Validação de NavMesh")]
    [Tooltip("Raio máximo de busca do NavMesh.SamplePosition para validar o destino na área jogável.")]
    [SerializeField, Min(0.25f)] private float navMeshSampleRadius = 3.0f;

    [Tooltip("Breve duração (segundos) de janela pós-teleporte antes de encerrar o estado ativo da Ultimate.")]
    [SerializeField, Min(0f)] private float postTeleportRecoveryDuration = 0.12f;

    [Header("Feedback Visual (VFX Opcionais)")]
    [Tooltip("Prefab opcional de VFX instanciado na posição de origem (saída do jogador).")]
    [SerializeField] private GameObject originVfxPrefab;

    [Tooltip("Prefab opcional de VFX de rastro/feixe entre origem e destino. Se possuir LineRenderer, os pontos são alinhados automaticamente.")]
    [SerializeField] private GameObject trailBeamVfxPrefab;

    [Tooltip("Prefab opcional de VFX instanciado na posição de chegada (impacto do teleporte).")]
    [SerializeField] private GameObject arrivalVfxPrefab;

    [Tooltip("Tempo (segundos) antes de destruir instâncias temporárias dos prefabs de VFX.")]
    [SerializeField, Min(0.2f)] private float vfxLifetime = 2.0f;

    [Tooltip("Se verdadeiro e trailBeamVfxPrefab não estiver atribuído, cria um feixe procedural temporário com LineRenderer.")]
    [SerializeField] private bool useProceduralTrailFallback = true;

    [Tooltip("Cor do feixe procedural usado quando trailBeamVfxPrefab estiver vazio.")]
    [SerializeField] private Color proceduralTrailColor = new Color(0.20f, 0.90f, 1.0f, 0.95f);

    [Header("Feedback Sonoro (Áudio Opcional)")]
    [Tooltip("AudioClip opcional reproduzido ao realizar o teleporte do Salto Dimensional.")]
    [SerializeField] private AudioClip teleportAudioClip;

    [Tooltip("Volume base do som de teleporte (respeita GlobalAudioManager.SFXVolumeMultiplier).")]
    [SerializeField, Range(0f, 1f)] private float teleportAudioVolume = 0.9f;

    // ── Referências internas (auto-vinculadas) ───────────────────────────────
    private PlayerUltimate ultimateHub;
    private Player_WeaponManager weaponManager;
    private PlayerM playerMovement;
    private NavMeshAgent navAgent;
    private Rigidbody playerRb;
    private AudioSource audioSource;

    // ── Estado de execução ───────────────────────────────────────────────────
    private bool isAwaitingEnergizedThrow;
    private Coroutine energizedTimeoutCoroutine;
    private Coroutine recoveryCoroutine;
    private BoomerangWeapon activeUltimateBoomerang;

    private readonly HashSet<int> hitEnemyIds = new HashSet<int>();

    private void Awake()
    {
        BindPlayerReferences();
    }

    private void OnDisable()
    {
        CancelPendingUltimate(refundCharge: true);
    }

    private void BindPlayerReferences()
    {
        ultimateHub    = GetComponent<PlayerUltimate>()       ?? GetComponentInParent<PlayerUltimate>()       ?? GetComponentInChildren<PlayerUltimate>();
        weaponManager  = GetComponent<Player_WeaponManager>() ?? GetComponentInParent<Player_WeaponManager>() ?? GetComponentInChildren<Player_WeaponManager>();
        playerMovement = GetComponent<PlayerM>()              ?? GetComponentInParent<PlayerM>()              ?? GetComponentInChildren<PlayerM>();
        navAgent       = GetComponent<NavMeshAgent>()         ?? GetComponentInParent<NavMeshAgent>()         ?? GetComponentInChildren<NavMeshAgent>();
        playerRb       = GetComponent<Rigidbody>()            ?? GetComponentInParent<Rigidbody>()            ?? GetComponentInChildren<Rigidbody>();
    }

    private BoomerangWeapon GetEquippedBoomerang()
    {
        if (weaponManager == null)
            BindPlayerReferences();

        if (weaponManager == null || weaponManager.currentWeapon == null)
            return null;

        return weaponManager.currentWeapon.GetComponent<BoomerangWeapon>()
            ?? weaponManager.currentWeapon.GetComponentInChildren<BoomerangWeapon>();
    }

    // =========================================================================
    // ENTRADA PRINCIPAL (CHAMADA PELO PlayerUltimate)
    // =========================================================================

    /// <summary>
    /// Inicia a Ultimate "Salto Dimensional" da Glaive.
    /// Retorna true se a Ultimate foi iniciada ou executada; retorna false se foi cancelada
    /// sem consumir carga (ex.: destino inválido fora do NavMesh ou arma indisponível).
    /// </summary>
    public bool TryExecuteUltimate(PlayerUltimate hub)
    {
        if (hub != null)
            ultimateHub = hub;

        BindPlayerReferences();

        if (isAwaitingEnergizedThrow)
        {
            Debug.LogWarning("[Ultimate_Glaive] Arremesso energizado já está em andamento.");
            return false;
        }

        BoomerangWeapon boomerang = GetEquippedBoomerang();
        if (boomerang == null)
        {
            Debug.LogWarning("[Ultimate_Glaive] BoomerangWeapon (Glaive) não encontrada na arma equipada.");
            return false;
        }

        // FLUXO A: Lâmina já arremessada no ar (indo, no alcance máximo ou retornando)
        if (boomerang.IsInAir)
        {
            return TryExecuteDimensionalJump(boomerang, boomerang.GetCurrentBladeWorldPosition(), wasPendingActive: false);
        }

        // FLUXO B: Lâmina na mão (ou guardada/escudo) -> arremesso energizado na mira e teleporte ao chegar
        StartEnergizedThrowFlow(boomerang);
        return true;
    }

    /// <summary>
    /// Cancela qualquer fluxo pendente (ex.: troca de cena ou desabilitação do Player).
    /// </summary>
    public void CancelPendingUltimate(bool refundCharge)
    {
        bool wasInRecovery = recoveryCoroutine != null;

        if (energizedTimeoutCoroutine != null)
        {
            StopCoroutine(energizedTimeoutCoroutine);
            energizedTimeoutCoroutine = null;
        }

        if (recoveryCoroutine != null)
        {
            StopCoroutine(recoveryCoroutine);
            recoveryCoroutine = null;
        }

        if (activeUltimateBoomerang != null)
        {
            activeUltimateBoomerang.CancelUltimateEnergizedThrow();
            activeUltimateBoomerang = null;
        }

        if (isAwaitingEnergizedThrow)
        {
            isAwaitingEnergizedThrow = false;
            if (ultimateHub != null)
            {
                ultimateHub.FinishGlaiveUltimate(consumeCharge: !refundCharge);
            }
        }
        else if (wasInRecovery && ultimateHub != null)
        {
            ultimateHub.FinishGlaiveUltimate(consumeCharge: true);
        }
    }

    // =========================================================================
    // FLUXO B — ARREMESSO ENERGIZADO -> TELEPORTE AUTOMÁTICO
    // =========================================================================

    private void StartEnergizedThrowFlow(BoomerangWeapon boomerang)
    {
        isAwaitingEnergizedThrow = true;
        activeUltimateBoomerang = boomerang;

        if (ultimateHub != null)
        {
            ultimateHub.BeginGlaiveUltimatePending();
        }

        Debug.Log("[Ultimate_Glaive] Fluxo B: Executando arremesso energizado da Glaive para Salto Dimensional.");

        if (energizedTimeoutCoroutine != null)
            StopCoroutine(energizedTimeoutCoroutine);
        energizedTimeoutCoroutine = StartCoroutine(EnergizedThrowTimeoutCoroutine());

        boomerang.LaunchUltimateEnergizedThrow(
            onArrivalCallback: arrivalPos => HandleEnergizedThrowArrived(boomerang, arrivalPos),
            onCancelledCallback: () => HandleEnergizedThrowCancelled(),
            speedMultiplier: energizedThrowSpeedMultiplier
        );
    }

    private void HandleEnergizedThrowArrived(BoomerangWeapon boomerang, Vector3 arrivalPos)
    {
        if (!isAwaitingEnergizedThrow) return;

        isAwaitingEnergizedThrow = false;
        activeUltimateBoomerang = null;

        if (energizedTimeoutCoroutine != null)
        {
            StopCoroutine(energizedTimeoutCoroutine);
            energizedTimeoutCoroutine = null;
        }

        bool teleported = TryExecuteDimensionalJump(boomerang, arrivalPos, wasPendingActive: true);
        if (!teleported && boomerang != null)
        {
            // Destino inválido no NavMesh: cancela teleporte sem consumir carga e retorna a lâmina normalmente
            boomerang.SetState(BoomerangState.Returning);
        }
    }

    private void HandleEnergizedThrowCancelled()
    {
        if (!isAwaitingEnergizedThrow) return;

        isAwaitingEnergizedThrow = false;
        activeUltimateBoomerang = null;

        if (energizedTimeoutCoroutine != null)
        {
            StopCoroutine(energizedTimeoutCoroutine);
            energizedTimeoutCoroutine = null;
        }

        Debug.LogWarning("[Ultimate_Glaive] Arremesso energizado interrompido antes da chegada. Carga da Ultimate preservada.");
        if (ultimateHub != null)
        {
            ultimateHub.FinishGlaiveUltimate(consumeCharge: false);
        }
    }

    private IEnumerator EnergizedThrowTimeoutCoroutine()
    {
        yield return new WaitForSeconds(energizedThrowTimeout);

        if (isAwaitingEnergizedThrow)
        {
            Debug.LogWarning("[Ultimate_Glaive] Watchdog do arremesso energizado atingido! Executando teleporte de emergência ou cancelamento seguro.");
            BoomerangWeapon bw = activeUltimateBoomerang != null ? activeUltimateBoomerang : GetEquippedBoomerang();
            if (bw != null && bw.IsInAir)
            {
                bw.CancelUltimateEnergizedThrow();
                HandleEnergizedThrowArrived(bw, bw.GetCurrentBladeWorldPosition());
            }
            else
            {
                HandleEnergizedThrowCancelled();
            }
        }
    }

    // =========================================================================
    // EXECUÇÃO DO TELEPORTE (VALIDAÇÃO NAVMESH + WARP + DANO/STUN + RECUPERAÇÃO)
    // =========================================================================

    private bool TryExecuteDimensionalJump(BoomerangWeapon boomerang, Vector3 rawBladePos, bool wasPendingActive)
    {
        // 1. Validar destino no NavMesh antes de consumir a Ultimate
        if (!TryValidateNavMeshDestination(rawBladePos, out Vector3 validatedEndPos))
        {
            Debug.LogWarning($"[Ultimate_Glaive] Salto Dimensional cancelado: nenhum ponto válido no NavMesh em um raio de {navMeshSampleRadius:F2}m ao redor de {rawBladePos}. Carga NÃO consumida.");
            if (wasPendingActive && ultimateHub != null)
            {
                ultimateHub.FinishGlaiveUltimate(consumeCharge: false);
            }
            return false;
        }

        Vector3 startPos = transform.position;

        // 2. Marca Ultimate como ativa e consome a carga imediatamente (destino já validado no NavMesh)
        if (!wasPendingActive && ultimateHub != null)
        {
            ultimateHub.BeginGlaiveUltimatePending();
        }
        if (ultimateHub != null)
        {
            ultimateHub.ConsumeGlaiveUltimateCharge();
        }

        // 3. Feedback visual na origem e som do teleporte
        SpawnOptionalVfx(originVfxPrefab, startPos, transform.rotation);
        PlayTeleportSfx();

        // 4. Deslocamento via agent.Warp() + sincronização física (contorna propositalmente travas de Dash normal)
        PerformNavMeshWarpTeleport(startPos, validatedEndPos);

        // 5. Recuperação instantânea da Glaive para a mão do jogador
        if (boomerang != null)
        {
            boomerang.RecoverToHandImmediate();
        }

        // 6. Dano e Stun ao longo do trajeto linear (cada inimigo atingido apenas uma vez)
        ApplyPathDamageAndStun(startPos, validatedEndPos);

        // 7. Feedback visual de rastro/feixe e impacto na chegada
        SpawnTrailBeamVfx(startPos, validatedEndPos);
        SpawnOptionalVfx(arrivalVfxPrefab, validatedEndPos, transform.rotation);

        Debug.Log($"[Ultimate_Glaive] Salto Dimensional concluído! {startPos} -> {validatedEndPos} (dist={Vector3.Distance(startPos, validatedEndPos):F2}m).");

        // 8. Finaliza Ultimate consumindo a carga após breve janela de recuperação
        if (recoveryCoroutine != null)
            StopCoroutine(recoveryCoroutine);
        recoveryCoroutine = StartCoroutine(FinishAfterRecoveryCoroutine());

        return true;
    }

    /// <summary>
    /// Valida a posição da lâmina no NavMesh usando NavMesh.SamplePosition.
    /// Projeta a posição aérea da lâmina para o piso abaixo antes de consultar a malha,
    /// garantindo precisão horizontal e evitando teleporte para dentro de paredes, cristais ou fora do mapa.
    /// </summary>
    private bool TryValidateNavMeshDestination(Vector3 bladeWorldPos, out Vector3 validNavMeshPos)
    {
        validNavMeshPos = Vector3.zero;

        // A lâmina voa ~1.1m acima do piso; projeta para a altura do piso abaixo para não desperdiçar o raio na vertical
        Vector3 groundProbe = new Vector3(bladeWorldPos.x, transform.position.y, bladeWorldPos.z);

        int floorMask = ~LayerMask.GetMask("Player", "Enemy", "Weapon", "Item", "Ignore Raycast");
        if (Physics.Raycast(bladeWorldPos + Vector3.up * 0.5f, Vector3.down, out RaycastHit floorHit, 6.0f, floorMask, QueryTriggerInteraction.Ignore))
        {
            if (floorHit.normal.y >= 0.45f)
            {
                groundProbe = floorHit.point;
            }
        }

        if (NavMesh.SamplePosition(groundProbe, out NavMeshHit hit, navMeshSampleRadius, NavMesh.AllAreas))
        {
            validNavMeshPos = hit.position;
            return true;
        }

        // Fallback direto na coordenada da lâmina (cobre plataformas elevadas ou rampas íngremes)
        if (NavMesh.SamplePosition(bladeWorldPos, out hit, navMeshSampleRadius, NavMesh.AllAreas))
        {
            validNavMeshPos = hit.position;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Executa o teleporte atômico usando NavMeshAgent.Warp() e sincroniza Transform, Rigidbody e PlayerM.
    /// Preserva o invariante do projeto: nunca desativa agent.enabled e mantém updatePosition=false.
    /// </summary>
    private void PerformNavMeshWarpTeleport(Vector3 startPos, Vector3 destinationPos)
    {
        // Limpa eventual bloqueio de ação de carregamento/escudo no PlayerM (ignora trava do dash normal)
        if (playerMovement != null)
        {
            playerMovement.SetPlasmaFiring(false);
        }

        // Orienta o jogador na direção do salto
        Vector3 jumpDir = destinationPos - startPos;
        jumpDir.y = 0f;
        if (jumpDir.sqrMagnitude > 0.001f)
        {
            transform.rotation = Quaternion.LookRotation(jumpDir.normalized, Vector3.up);
        }

        // 1. Warp atômico no NavMeshAgent mantendo invariante de segurança do projeto
        if (navAgent != null && navAgent.enabled)
        {
            navAgent.updatePosition = false;
            navAgent.updateRotation = false;
            if (navAgent.isOnNavMesh)
            {
                navAgent.ResetPath();
                navAgent.velocity = Vector3.zero;
            }
            navAgent.Warp(destinationPos);
            navAgent.updatePosition = false;
            navAgent.updateRotation = false;
        }

        // 2. Sincroniza Transform, Rigidbody e estado de segurança anti-void do PlayerM
        if (playerMovement != null)
        {
            playerMovement.ResetSafePositionForTeleport(destinationPos);
        }
        else
        {
            transform.position = destinationPos;
            if (playerRb != null)
            {
                if (!playerRb.isKinematic)
                {
                    playerRb.linearVelocity = Vector3.zero;
                    playerRb.angularVelocity = Vector3.zero;
                }
                playerRb.position = destinationPos;
            }
            Physics.SyncTransforms();
        }
    }

    private IEnumerator FinishAfterRecoveryCoroutine()
    {
        if (postTeleportRecoveryDuration > 0f)
        {
            yield return new WaitForSeconds(postTeleportRecoveryDuration);
        }

        recoveryCoroutine = null;
        if (ultimateHub != null)
        {
            ultimateHub.FinishGlaiveUltimate(consumeCharge: true);
        }
    }

    // =========================================================================
    // DANO E STUN AO LONGO DO TRAJETO
    // =========================================================================

    private void ApplyPathDamageAndStun(Vector3 startPos, Vector3 endPos)
    {
        hitEnemyIds.Clear();

        Vector3 capsuleBottomStart = startPos + Vector3.up * 0.35f;
        Vector3 capsuleTopStart    = startPos + Vector3.up * 1.85f;
        Vector3 travelVec          = endPos - startPos;
        float travelDist           = travelVec.magnitude;

        // 1. Detecta inimigos já sobrepostos à posição inicial (cobre também teleporte de curtíssima distância)
        Collider[] startOverlaps = Physics.OverlapCapsule(
            capsuleBottomStart,
            capsuleTopStart,
            trailWidthRadius,
            enemyDetectionMask,
            QueryTriggerInteraction.Collide
        );

        for (int i = 0; i < startOverlaps.Length; i++)
        {
            TryHitEnemyCollider(startOverlaps[i]);
        }

        // 2. Varre o trajeto linear completo entre startPos e endPos com CapsuleCastAll
        if (travelDist > 0.01f)
        {
            Vector3 travelDir = travelVec / travelDist;
            RaycastHit[] pathHits = Physics.CapsuleCastAll(
                capsuleBottomStart,
                capsuleTopStart,
                trailWidthRadius,
                travelDir,
                travelDist,
                enemyDetectionMask,
                QueryTriggerInteraction.Collide
            );

            for (int i = 0; i < pathHits.Length; i++)
            {
                TryHitEnemyCollider(pathHits[i].collider);
            }
        }
    }

    private void TryHitEnemyCollider(Collider col)
    {
        if (col == null) return;
        if (col.gameObject == gameObject || col.transform.IsChildOf(transform.root) || col.CompareTag("Player"))
            return;

        // Inimigos padrão e Bosses (DummyHealth delega ApplyStun automaticamente para BossController)
        DummyHealth dummy = col.GetComponent<DummyHealth>() ?? col.GetComponentInParent<DummyHealth>();
        if (dummy != null)
        {
            int id = dummy.GetInstanceID();
            if (!hitEnemyIds.Add(id)) return;

            dummy.TakeDamage(pathDamage, isCritical: false, isPoison: false, isProjectile: false);

            if (stunDuration > 0f && dummy != null && dummy.gameObject != null && dummy.CurrentHealth > 0)
            {
                dummy.ApplyStun(stunDuration);
                ShowEnemyStunIcon(dummy.gameObject, stunDuration);
            }
            return;
        }

        // Enxame de Cristais (ShardSwarmHealth)
        ShardSwarmHealth swarm = col.GetComponent<ShardSwarmHealth>() ?? col.GetComponentInParent<ShardSwarmHealth>();
        if (swarm != null)
        {
            int id = swarm.GetInstanceID();
            if (!hitEnemyIds.Add(id)) return;

            swarm.TakeDamage(pathDamage, isCritical: false, isPoison: false);

            if (stunDuration > 0f && swarm != null && swarm.gameObject != null && swarm.CurrentHealth > 0)
            {
                swarm.ApplyStun(stunDuration);
                ShowEnemyStunIcon(swarm.gameObject, stunDuration);
            }
        }
    }

    private static void ShowEnemyStunIcon(GameObject enemyObj, float duration)
    {
        if (enemyObj == null || duration <= 0f) return;
        StunVFX stunVfx = enemyObj.GetComponent<StunVFX>() ?? enemyObj.AddComponent<StunVFX>();
        stunVfx.ShowStun(duration);
    }

    // =========================================================================
    // FEEDBACK VISUAL (VFX) E SONORO (SFX) — PROTEGIDOS CONTRA NULL
    // =========================================================================

    private void SpawnOptionalVfx(GameObject prefab, Vector3 position, Quaternion rotation)
    {
        if (prefab == null) return;

        GameObject instance = Instantiate(prefab, position, rotation);
        if (instance != null)
        {
            Destroy(instance, vfxLifetime);
        }
    }

    private void SpawnTrailBeamVfx(Vector3 startPos, Vector3 endPos)
    {
        Vector3 elevatedStart = startPos + Vector3.up * 1.0f;
        Vector3 elevatedEnd   = endPos + Vector3.up * 1.0f;
        Vector3 delta         = elevatedEnd - elevatedStart;
        Quaternion beamRot    = delta.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(delta.normalized, Vector3.up) : transform.rotation;

        if (trailBeamVfxPrefab != null)
        {
            Vector3 midPoint = (elevatedStart + elevatedEnd) * 0.5f;
            GameObject beamInstance = Instantiate(trailBeamVfxPrefab, midPoint, beamRot);
            if (beamInstance != null)
            {
                LineRenderer[] renderers = beamInstance.GetComponentsInChildren<LineRenderer>(true);
                for (int i = 0; i < renderers.Length; i++)
                {
                    LineRenderer lr = renderers[i];
                    if (lr == null) continue;

                    lr.useWorldSpace = true;
                    int count = Mathf.Max(2, lr.positionCount);
                    lr.positionCount = count;
                    for (int p = 0; p < count; p++)
                    {
                        float t = (float)p / (count - 1);
                        lr.SetPosition(p, Vector3.Lerp(elevatedStart, elevatedEnd, t));
                    }
                }

                Destroy(beamInstance, vfxLifetime);
            }
            return;
        }

        if (useProceduralTrailFallback && delta.sqrMagnitude > 0.01f)
        {
            StartCoroutine(SpawnProceduralDimensionalBeamCoroutine(elevatedStart, elevatedEnd));
        }
    }

    private IEnumerator SpawnProceduralDimensionalBeamCoroutine(Vector3 startPoint, Vector3 endPoint)
    {
        GameObject beamObj = new GameObject("DimensionalJump_TrailFallback");
        LineRenderer lr = beamObj.AddComponent<LineRenderer>();
        lr.useWorldSpace = true;
        lr.positionCount = 2;
        lr.SetPosition(0, startPoint);
        lr.SetPosition(1, endPoint);
        lr.numCapVertices = 4;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;

        float initialWidth = Mathf.Clamp(trailWidthRadius * 0.35f, 0.2f, 0.85f);
        lr.startWidth = initialWidth;
        lr.endWidth = initialWidth * 0.65f;

        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
            ?? Shader.Find("Universal Render Pipeline/Unlit")
            ?? Shader.Find("Sprites/Default");

        Material mat = null;
        if (shader != null)
        {
            mat = new Material(shader);
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 2f);
            if (mat.HasProperty("_SrcBlend")) mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.One);
            if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 0);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", proceduralTrailColor);
            mat.color = proceduralTrailColor;
            mat.renderQueue = 3000;
            lr.material = mat;
        }

        const float fadeDuration = 0.35f;
        float elapsed = 0f;
        while (elapsed < fadeDuration && beamObj != null)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / fadeDuration);
            float alpha = (1f - t) * proceduralTrailColor.a;

            Color c = proceduralTrailColor;
            c.a = alpha;
            lr.startColor = c;
            lr.endColor = c;
            lr.startWidth = Mathf.Lerp(initialWidth, 0.02f, t);
            lr.endWidth = Mathf.Lerp(initialWidth * 0.65f, 0.01f, t);
            yield return null;
        }

        if (beamObj != null) Destroy(beamObj);
        if (mat != null) Destroy(mat);
    }

    private void PlayTeleportSfx()
    {
        if (teleportAudioClip == null) return;

        if (audioSource == null)
        {
            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.loop = false;
            audioSource.spatialBlend = 0f;
            if (GlobalAudioManager.Instance != null && GlobalAudioManager.Instance.sfxGroup != null)
            {
                audioSource.outputAudioMixerGroup = GlobalAudioManager.Instance.sfxGroup;
            }
        }

        float effectiveVolume = Mathf.Clamp01(teleportAudioVolume * GlobalAudioManager.SFXVolumeMultiplier);
        if (effectiveVolume <= 0.001f) return;

        audioSource.PlayOneShot(teleportAudioClip, effectiveVolume);
    }
}
