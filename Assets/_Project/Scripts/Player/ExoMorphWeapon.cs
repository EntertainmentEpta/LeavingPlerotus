using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Controlador principal do exoesqueleto EXO-MORPH.
/// Acoplado às costas do jogador com 4 braços articulados focados em estocadas frontais estreitas e perfurantes.
/// </summary>
public class ExoMorphWeapon : MonoBehaviour
{
    public enum ExoArmId
    {
        UpperRight,
        UpperLeft,
        LowerRight,
        LowerLeft
    }

    [Header("Encaixe nas Costas")]
    [Tooltip("Posição local da mochila em relação ao osso das costas (mixamorig:Spine2).")]
    public Vector3 backMountPosition = new Vector3(0f, 0.08f, -0.24f);

    [Tooltip("Rotação local adicional da mochila quando acoplada nas costas.")]
    public Vector3 backMountRotation = Vector3.zero;

    [Tooltip("Escala global desejada para o exoesqueleto quando equipado no jogador.")]
    public Vector3 equippedWorldScale = Vector3.one;

    [Header("Referências Visuais dos Braços")]
    [Tooltip("Transform do núcleo central da mochila nas costas.")]
    public Transform backpackCore;

    [Tooltip("Pivô do braço articulado superior direito.")]
    public Transform upperRightPivot;

    [Tooltip("Pivô do braço articulado superior esquerdo.")]
    public Transform upperLeftPivot;

    [Tooltip("Pivô do braço articulado inferior direito.")]
    public Transform lowerRightPivot;

    [Tooltip("Pivô do braço articulado inferior esquerdo.")]
    public Transform lowerLeftPivot;

    [Header("Controles")]
    [Tooltip("Tecla alternativa ao Botão Esquerdo do Mouse para executar o combo frontal.")]
    public KeyCode primaryAttackKey = KeyCode.Q;

    [Header("Combo Frontal (3 Golpes)")]
    [Tooltip("Dano base de cada golpe do combo (Índice 0 = Sup. Direito, 1 = Sup. Esquerdo, 2 = Duplo Inferior).")]
    public int[] comboDamages = new int[] { 32, 36, 55 };

    [Tooltip("Tempo máximo sem atacar antes do combo voltar para o primeiro golpe.")]
    public float comboResetTime = 1.15f;

    [Tooltip("Janela de buffer (em segundos) que armazena o próximo clique antes do golpe atual terminar.")]
    public float inputBufferWindow = 0.22f;

    [Tooltip("Alcance frontal (metros) das estocadas leves (golpes 1 e 2).")]
    public float lightThrustRange = 2.8f;

    [Tooltip("Alcance frontal (metros) da cravada dupla final (golpe 3).")]
    public float finisherThrustRange = 3.2f;

    [Tooltip("Largura estreita (metros) da área perfurante dos ataques.")]
    public float pierceWidth = 0.75f;

    [Tooltip("Altura (metros) da área de detecção de acerto à frente do jogador.")]
    public float pierceHeight = 1.4f;

    [Tooltip("Distância visual (metros) que os braços avançam à frente durante a estocada.")]
    public float thrustExtensionDistance = 1.15f;

    [Tooltip("Duração total (em segundos) de cada estocada leve (golpes 1 e 2).")]
    public float lightStepDuration = 0.19f;

    [Tooltip("Duração total (em segundos) da cravada dupla final (golpe 3).")]
    public float finisherStepDuration = 0.28f;

    [Tooltip("Força do empurrão (knockback) aplicada nos golpes 1 e 2.")]
    public float lightKnockback = 2.5f;

    [Tooltip("Força do empurrão (knockback) aplicada na cravada dupla final (golpe 3).")]
    public float finisherKnockback = 5.5f;

    [Header("Skill Única - Cravada Hidráulica (Botão Direito)")]
    [Tooltip("Dano base causado pela Cravada Hidráulica.")]
    public int hydraulicDamage = 95;

    [Tooltip("Alcance frontal (metros) da perfuração da Cravada Hidráulica.")]
    public float hydraulicRange = 4.2f;

    [Tooltip("Largura (metros) da hitbox perfurante da Cravada Hidráulica.")]
    public float hydraulicWidth = 0.9f;

    [Tooltip("Tempo (em segundos) acumulando pressão antes do disparo.")]
    public float hydraulicChargeDuration = 0.24f;

    [Tooltip("Tempo (em segundos) que os braços permanecem estendidos à frente após o disparo.")]
    public float hydraulicThrustDuration = 0.22f;

    [Tooltip("Tempo (em segundos) de retorno dos braços à posição normal após o disparo.")]
    public float hydraulicRecoveryDuration = 0.20f;

    [Tooltip("Tempo de recarga (cooldown em segundos) da Cravada Hidráulica.")]
    public float hydraulicCooldown = 3.5f;

    [Tooltip("Força do empurrão frontal (knockback) causada pela Cravada Hidráulica.")]
    public float hydraulicKnockback = 11.0f;

    [Tooltip("Distância visual (metros) que os 4 braços avançam à frente na Cravada Hidráulica.")]
    public float hydraulicExtensionDistance = 1.70f;

    [Header("VFX e Cores das Ponteiras")]
    [Tooltip("Cor emissiva padrão das ponteiras perfurantes.")]
    public Color normalTipColor = new Color(0.2f, 0.95f, 1.0f, 1.0f);

    [Tooltip("Cor emissiva das ponteiras durante carregamento da Skill ou Ultimate.")]
    public Color chargeTipColor = new Color(1.0f, 0.55f, 0.1f, 1.0f);

    [Tooltip("Prefab opcional de VFX instanciado no ponto de impacto ao acertar um inimigo.")]
    public GameObject hitImpactPrefab;

    // Estado interno
    private bool isEquipped = false;
    private bool isAttacking = false;
    private bool isExternalControlActive = false;
    private int comboStep = 0;
    private float lastComboTime = -999f;
    private float lastBufferedAttackTime = -999f;
    private float hydraulicCooldownRemaining = 0f;

    // Referências do jogador
    private Transform playerTransform;
    private Transform backSpineAnchor;
    private Player_WeaponManager weaponManager;
    private PlayerAttributesOffensive playerAttributes;
    private PlayerHealth playerHealth;
    private Tier4EffectManager tier4Manager;
    private WeaponOffset weaponOffset;

    // Controle de poses dos 4 braços
    private readonly Dictionary<ExoArmId, Vector3> armRestPositions = new Dictionary<ExoArmId, Vector3>();
    private readonly Dictionary<ExoArmId, Vector3> armTargetOffsets = new Dictionary<ExoArmId, Vector3>();
    private readonly List<Transform> tipTransforms = new List<Transform>();
    private readonly List<Renderer> tipRenderers = new List<Renderer>();
    private MaterialPropertyBlock tipPropBlock;

    public bool IsEquipped => isEquipped;
    public Transform PlayerTransform => playerTransform;

    private void Awake()
    {
        weaponOffset = GetComponent<WeaponOffset>();
        tipPropBlock = new MaterialPropertyBlock();

        BindVisualReferences();
        CacheRestPoses();
    }

    private void Start()
    {
        // Se já estiver acoplado na hierarquia do jogador ao iniciar, ativa automaticamente
        Player_WeaponManager parentWM = GetComponentInParent<Player_WeaponManager>();
        if (parentWM != null)
        {
            EquipOnPlayer();
        }
    }

    private void Update()
    {
        if (!isEquipped) return;

        if (hydraulicCooldownRemaining > 0f)
        {
            hydraulicCooldownRemaining = Mathf.Max(0f, hydraulicCooldownRemaining - Time.deltaTime);
        }

        if (isExternalControlActive) return;
        if (AimSettings.IsGameplayUIOpen()) return;

        // Reseta o combo caso tenha passado do tempo limite
        if (!isAttacking && comboStep > 0 && Time.time - lastComboTime > comboResetTime)
        {
            comboStep = 0;
        }

        // Skill Única: Cravada Hidráulica (Botão Direito)
        if (Input.GetMouseButtonDown(1) && !isAttacking && hydraulicCooldownRemaining <= 0f)
        {
            StartCoroutine(ExecuteHydraulicThrustRoutine());
            return;
        }

        // Ataque Base: Combo de 3 estocadas frontais (Botão Esquerdo ou Q)
        if (Input.GetMouseButtonDown(0) || Input.GetKeyDown(primaryAttackKey))
        {
            lastBufferedAttackTime = Time.time;
        }

        if (!isAttacking && Time.time - lastBufferedAttackTime <= inputBufferWindow)
        {
            lastBufferedAttackTime = -999f;
            StartCoroutine(ExecuteComboStepRoutine());
        }
    }

    private void LateUpdate()
    {
        if (!isEquipped) return;

        SnapToBackAnchor();
        UpdateArmsVisualInterpolation();
    }

    // ========================================================================
    // Equipamento e Encaixe nas Costas
    // ========================================================================

    /// <summary>
    /// Vincula o exoesqueleto ao jogador e acopla a mochila nas costas.
    /// </summary>
    public void EquipOnPlayer()
    {
        weaponManager = GetComponentInParent<Player_WeaponManager>() ?? FindFirstObjectByType<Player_WeaponManager>();
        if (weaponManager == null) return;

        playerTransform = weaponManager.transform;
        playerAttributes = playerTransform.GetComponent<PlayerAttributesOffensive>() ?? playerTransform.GetComponentInChildren<PlayerAttributesOffensive>();
        playerHealth = playerTransform.GetComponent<PlayerHealth>() ?? playerTransform.GetComponentInChildren<PlayerHealth>();
        tier4Manager = playerTransform.GetComponent<Tier4EffectManager>() ?? playerTransform.GetComponentInChildren<Tier4EffectManager>();

        backSpineAnchor = FindChildRecursive(playerTransform, "mixamorig:Spine2")
                       ?? FindChildRecursive(playerTransform, "Spine2")
                       ?? playerTransform;

        if (weaponOffset != null)
        {
            weaponOffset.weaponType = WeaponType.ExoMorph;
            weaponOffset.isStowedOnBack = true;
            weaponOffset.disableEditorLiveHandSnap = true;
        }

        // Desativa colisores do modelo para não interferir na física do jogador
        foreach (Collider col in GetComponentsInChildren<Collider>(true))
        {
            col.enabled = false;
        }

        isEquipped = true;
        isAttacking = false;
        isExternalControlActive = false;
        comboStep = 0;

        SnapToBackAnchor();
        RestoreArmsToIdle();
    }

    private void SnapToBackAnchor()
    {
        if (backSpineAnchor == null)
        {
            if (playerTransform == null) return;
            backSpineAnchor = playerTransform;
        }

        if (transform.parent != backSpineAnchor)
        {
            transform.SetParent(backSpineAnchor, false);
        }

        transform.localPosition = backMountPosition;

        // Mantém a orientação alinhada à frente do jogador para os braços atacarem reto para a frente
        if (playerTransform != null)
        {
            transform.rotation = playerTransform.rotation * Quaternion.Euler(backMountRotation);
        }
        else
        {
            transform.localEulerAngles = backMountRotation;
        }

        ApplyCompensatedScale(backSpineAnchor, equippedWorldScale);
    }

    private void ApplyCompensatedScale(Transform parentAnchor, Vector3 desiredWorldScale)
    {
        Vector3 pLossy = parentAnchor.lossyScale;
        float sx = Mathf.Abs(pLossy.x) > 0.0001f ? desiredWorldScale.x / pLossy.x : desiredWorldScale.x;
        float sy = Mathf.Abs(pLossy.y) > 0.0001f ? desiredWorldScale.y / pLossy.y : desiredWorldScale.y;
        float sz = Mathf.Abs(pLossy.z) > 0.0001f ? desiredWorldScale.z / pLossy.z : desiredWorldScale.z;
        transform.localScale = new Vector3(sx, sy, sz);
    }

    // ========================================================================
    // Ataque Base: Combo de 3 Golpes Frontais
    // ========================================================================

    private IEnumerator ExecuteComboStepRoutine()
    {
        isAttacking = true;
        comboStep = (comboStep % 3) + 1;
        lastComboTime = Time.time;

        if (comboStep == 1)
        {
            // Golpe 1: Braço superior direito
            yield return StartCoroutine(PerformSingleThrust(
                new ExoArmId[] { ExoArmId.UpperRight },
                GetComboDamage(0),
                lightThrustRange,
                lightKnockback,
                lightStepDuration,
                thrustExtensionDistance));
        }
        else if (comboStep == 2)
        {
            // Golpe 2: Braço superior esquerdo
            yield return StartCoroutine(PerformSingleThrust(
                new ExoArmId[] { ExoArmId.UpperLeft },
                GetComboDamage(1),
                lightThrustRange,
                lightKnockback,
                lightStepDuration,
                thrustExtensionDistance));
        }
        else
        {
            // Golpe 3: Os dois braços inferiores juntos
            yield return StartCoroutine(PerformSingleThrust(
                new ExoArmId[] { ExoArmId.LowerRight, ExoArmId.LowerLeft },
                GetComboDamage(2),
                finisherThrustRange,
                finisherKnockback,
                finisherStepDuration,
                thrustExtensionDistance * 1.25f));
            comboStep = 0;
        }

        lastComboTime = Time.time;
        isAttacking = false;
    }

    private int GetComboDamage(int index)
    {
        if (comboDamages == null || comboDamages.Length == 0) return 30;
        return comboDamages[Mathf.Clamp(index, 0, comboDamages.Length - 1)];
    }

    private IEnumerator PerformSingleThrust(
        ExoArmId[] activeArms,
        int baseDamage,
        float range,
        float knockback,
        float duration,
        float extension)
    {
        float windupTime = duration * 0.25f;
        float strikeTime = duration * 0.30f;
        float recoverTime = duration * 0.45f;

        // Pequeno recuo preparatório mantendo afastamento lateral
        foreach (ExoArmId arm in activeArms)
        {
            armTargetOffsets[arm] = new Vector3(0f, 0f, -0.18f);
        }
        yield return new WaitForSeconds(windupTime);

        // Avanço frontal reto (convergindo suavemente apenas na frente do corpo)
        foreach (ExoArmId arm in activeArms)
        {
            Vector3 convergeOffset = GetInwardOffsetForArm(arm, 0.16f);
            armTargetOffsets[arm] = convergeOffset + new Vector3(0f, 0f, extension);
        }

        PerformNarrowPierceHit(range, pierceWidth, pierceHeight, baseDamage, knockback);
        yield return new WaitForSeconds(strikeTime);

        // Retorno à pose de repouso
        foreach (ExoArmId arm in activeArms)
        {
            armTargetOffsets[arm] = Vector3.zero;
        }
        yield return new WaitForSeconds(recoverTime);
    }

    // ========================================================================
    // Skill Única: Cravada Hidráulica (Botão Direito)
    // ========================================================================

    private IEnumerator ExecuteHydraulicThrustRoutine()
    {
        isAttacking = true;
        hydraulicCooldownRemaining = hydraulicCooldown;

        // Fase 1: Alinha e recua mantendo os braços por fora do tronco para acumular pressão
        SetTipEmissionColor(chargeTipColor);

        armTargetOffsets[ExoArmId.UpperRight] = new Vector3(0.06f, -0.05f, -0.22f);
        armTargetOffsets[ExoArmId.UpperLeft]  = new Vector3(-0.06f, -0.05f, -0.22f);
        armTargetOffsets[ExoArmId.LowerRight] = new Vector3(0.08f, 0.05f, -0.22f);
        armTargetOffsets[ExoArmId.LowerLeft]  = new Vector3(-0.08f, 0.05f, -0.22f);

        yield return new WaitForSeconds(hydraulicChargeDuration);

        // Fase 2: Disparo concentrado bem à frente do corpo (sem atravessar o personagem)
        armTargetOffsets[ExoArmId.UpperRight] = new Vector3(-0.18f, -0.10f, hydraulicExtensionDistance);
        armTargetOffsets[ExoArmId.UpperLeft]  = new Vector3(0.18f, -0.10f, hydraulicExtensionDistance);
        armTargetOffsets[ExoArmId.LowerRight] = new Vector3(-0.18f, 0.10f, hydraulicExtensionDistance);
        armTargetOffsets[ExoArmId.LowerLeft]  = new Vector3(0.18f, 0.10f, hydraulicExtensionDistance);

        PerformNarrowPierceHit(hydraulicRange, hydraulicWidth, pierceHeight, hydraulicDamage, hydraulicKnockback);

        yield return new WaitForSeconds(hydraulicThrustDuration);

        // Fase 3: Retorno à posição normal
        SetTipEmissionColor(normalTipColor);
        RestoreArmsToIdle();

        yield return new WaitForSeconds(hydraulicRecoveryDuration);
        isAttacking = false;
    }

    // ========================================================================
    // Detecção de Acerto Frontal Estreita e Perfurante
    // ========================================================================

    private void PerformNarrowPierceHit(
        float range,
        float width,
        float height,
        int baseDamage,
        float knockbackForce)
    {
        if (playerTransform == null) return;

        Vector3 forward = playerTransform.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.001f) forward = transform.forward;
        forward.Normalize();

        Vector3 origin = playerTransform.position + Vector3.up * 0.9f;
        Vector3 boxCenter = origin + forward * (range * 0.5f);
        Vector3 halfExtents = new Vector3(width * 0.5f, height * 0.5f, range * 0.5f);
        Quaternion orientation = Quaternion.LookRotation(forward, Vector3.up);

        Collider[] hits = Physics.OverlapBox(boxCenter, halfExtents, orientation, ~0, QueryTriggerInteraction.Collide);
        HashSet<GameObject> hitTargets = new HashSet<GameObject>();

        foreach (Collider col in hits)
        {
            if (col == null || col.transform.IsChildOf(playerTransform)) continue;

            MerchantVFX merchant = col.GetComponent<MerchantVFX>() ?? col.GetComponentInParent<MerchantVFX>();
            if (merchant != null && !hitTargets.Contains(merchant.gameObject))
            {
                hitTargets.Add(merchant.gameObject);
                merchant.TriggerMerchantHitReaction(col.ClosestPoint(origin));
            }

            InvulnerableShieldNPC shield = col.GetComponent<InvulnerableShieldNPC>() ?? col.GetComponentInParent<InvulnerableShieldNPC>();
            if (shield != null && !hitTargets.Contains(shield.gameObject))
            {
                hitTargets.Add(shield.gameObject);
                shield.TriggerShield(col.ClosestPoint(origin));
            }

            DummyHealth enemy = col.GetComponent<DummyHealth>() ?? col.GetComponentInParent<DummyHealth>();
            ShardSwarmHealth swarm = col.GetComponent<ShardSwarmHealth>() ?? col.GetComponentInParent<ShardSwarmHealth>();

            if (enemy == null && swarm == null) continue;

            GameObject targetGO = enemy != null ? enemy.gameObject : swarm.gameObject;
            if (hitTargets.Contains(targetGO)) continue;
            hitTargets.Add(targetGO);

            int finalDamage = CalculateFinalDamage(baseDamage, out bool isCritical);

            if (enemy != null)
            {
                enemy.TakeDamage(finalDamage, isCritical);
                NotifyTier4Effects(enemy.gameObject, finalDamage, isCritical, enemy.CurrentHealth > 0);
                if (playerAttributes != null && playerAttributes.slowOnHit > 0f)
                {
                    enemy.ApplySlow(playerAttributes.slowOnHit, 3.0f);
                }
            }
            else if (swarm != null)
            {
                swarm.TakeDamage(finalDamage, isCritical);
                NotifyTier4Effects(swarm.gameObject, finalDamage, isCritical, swarm.CurrentHealth > 0);
                if (playerAttributes != null && playerAttributes.slowOnHit > 0f)
                {
                    swarm.ApplySlow(playerAttributes.slowOnHit, 3.0f);
                }
            }

            // Aplica knockback frontal direto
            if (knockbackForce > 0f)
            {
                Rigidbody enemyRb = col.GetComponent<Rigidbody>() ?? col.GetComponentInParent<Rigidbody>();
                if (enemyRb != null && !enemyRb.isKinematic)
                {
                    float resist = enemy != null ? enemy.knockbackResistance : 0f;
                    float effectiveForce = Mathf.Max(0f, knockbackForce * (1f - resist));
                    enemyRb.AddForce(forward * effectiveForce, ForceMode.Impulse);
                }
            }

            if (hitImpactPrefab != null)
            {
                Vector3 contact = col.ClosestPoint(origin + forward * (range * 0.5f));
                Instantiate(hitImpactPrefab, contact, Quaternion.LookRotation(-forward));
            }
        }
    }

    private int CalculateFinalDamage(int baseDamage, out bool isCritical)
    {
        float dmg = baseDamage;
        isCritical = false;

        if (playerAttributes != null)
            dmg *= playerAttributes.baseDamageMultiplier;

        if (playerHealth != null)
            dmg *= playerHealth.damageMultiplier;

        DashM dashRef = playerTransform != null
            ? (playerTransform.GetComponent<DashM>() ?? playerTransform.GetComponentInChildren<DashM>())
            : null;
        bool guaranteedCrit = dashRef != null && dashRef.ConsumeGuaranteedCrit();

        if (guaranteedCrit || (playerAttributes != null && Random.Range(0f, 100f) < playerAttributes.critChance))
        {
            float critMult = playerAttributes != null ? playerAttributes.critMultiplier : 1.5f;
            dmg *= critMult;
            isCritical = true;
        }

        return Mathf.Max(1, Mathf.RoundToInt(dmg));
    }

    private void NotifyTier4Effects(GameObject target, int finalDamage, bool isCritical, bool survived)
    {
        if (tier4Manager == null && playerTransform != null)
        {
            tier4Manager = playerTransform.GetComponent<Tier4EffectManager>()
                        ?? playerTransform.GetComponentInParent<Tier4EffectManager>()
                        ?? FindFirstObjectByType<Tier4EffectManager>();
        }

        if (tier4Manager == null) return;

        tier4Manager.ApplyDamageDealtEffects(finalDamage);
        tier4Manager.ApplyAreaDamageEffects(target, finalDamage);
        if (survived)
        {
            tier4Manager.ApplyOnHitEffects(target, isCritical);
        }
    }

    // ========================================================================
    // Controle Externo (Ultimate) e Interpolação dos 4 Braços
    // ========================================================================

    /// <summary>
    /// Permite que a Ultimate assuma o posicionamento dos braços temporariamente.
    /// </summary>
    public void SetExternalControl(bool active)
    {
        isExternalControlActive = active;
        if (!active)
        {
            SetTipEmissionColor(normalTipColor);
            RestoreArmsToIdle();
        }
    }

    /// <summary>
    /// Converge os 4 braços para um ponto focal à frente durante a Ultimate.
    /// </summary>
    public void SetArmsConvergencePose(float forwardOffset, float inwardFactor)
    {
        // Calcula deslocamento lateral baseado na posição de repouso de cada braço para convergir sem atravessar o centro do tronco
        armTargetOffsets[ExoArmId.UpperRight] = new Vector3(-GetConvergenceX(ExoArmId.UpperRight, 0.14f) * inwardFactor, -0.18f * inwardFactor, forwardOffset);
        armTargetOffsets[ExoArmId.UpperLeft]  = new Vector3(-GetConvergenceX(ExoArmId.UpperLeft, -0.14f) * inwardFactor, -0.18f * inwardFactor, forwardOffset);
        armTargetOffsets[ExoArmId.LowerRight] = new Vector3(-GetConvergenceX(ExoArmId.LowerRight, 0.14f) * inwardFactor, 0.18f * inwardFactor, forwardOffset);
        armTargetOffsets[ExoArmId.LowerLeft]  = new Vector3(-GetConvergenceX(ExoArmId.LowerLeft, -0.14f) * inwardFactor, 0.18f * inwardFactor, forwardOffset);

        SetTipEmissionColor(Color.Lerp(normalTipColor, chargeTipColor, inwardFactor));
    }

    private float GetConvergenceX(ExoArmId id, float targetX)
    {
        if (armRestPositions.TryGetValue(id, out Vector3 rest))
        {
            return rest.x - targetX;
        }
        return 0f;
    }

    /// <summary>
    /// Retorna os 4 braços para a posição de repouso.
    /// </summary>
    public void RestoreArmsToIdle()
    {
        armTargetOffsets[ExoArmId.UpperRight] = Vector3.zero;
        armTargetOffsets[ExoArmId.UpperLeft]  = Vector3.zero;
        armTargetOffsets[ExoArmId.LowerRight] = Vector3.zero;
        armTargetOffsets[ExoArmId.LowerLeft]  = Vector3.zero;
    }

    /// <summary>
    /// Retorna a posição exata no mundo da ponta convergente dos 4 braços (para origem da esfera e do laser da Ultimate).
    /// </summary>
    public Vector3 GetConvergenceTipWorldPosition()
    {
        Vector3 forward = playerTransform != null ? playerTransform.forward : transform.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.001f) forward = Vector3.forward;
        forward.Normalize();

        if (tipTransforms.Count > 0)
        {
            Vector3 sum = Vector3.zero;
            int count = 0;
            foreach (Transform tip in tipTransforms)
            {
                if (tip == null) continue;
                // Soma o centro da ponteira + metade do comprimento dela na direção frontal para sair exatamente da ponta
                sum += tip.position + forward * (tip.lossyScale.z * 0.5f);
                count++;
            }

            if (count > 0)
            {
                return sum / count;
            }
        }

        return (playerTransform != null ? playerTransform.position : transform.position) + Vector3.up * 1.05f + forward * 1.8f;
    }

    private Vector3 GetInwardOffsetForArm(ExoArmId arm, float amount)
    {
        switch (arm)
        {
            case ExoArmId.UpperRight: return new Vector3(-amount, -amount * 0.35f, 0f);
            case ExoArmId.UpperLeft:  return new Vector3(amount, -amount * 0.35f, 0f);
            case ExoArmId.LowerRight: return new Vector3(-amount, amount * 0.35f, 0f);
            case ExoArmId.LowerLeft:  return new Vector3(amount, amount * 0.35f, 0f);
            default: return Vector3.zero;
        }
    }

    private void UpdateArmsVisualInterpolation()
    {
        float speed = isExternalControlActive ? 18f : 26f;
        UpdateSingleArmPose(ExoArmId.UpperRight, upperRightPivot, speed);
        UpdateSingleArmPose(ExoArmId.UpperLeft, upperLeftPivot, speed);
        UpdateSingleArmPose(ExoArmId.LowerRight, lowerRightPivot, speed);
        UpdateSingleArmPose(ExoArmId.LowerLeft, lowerLeftPivot, speed);
    }

    private void UpdateSingleArmPose(ExoArmId id, Transform pivot, float speed)
    {
        if (pivot == null) return;
        if (!armRestPositions.TryGetValue(id, out Vector3 restPos)) return;

        Vector3 offset = armTargetOffsets.ContainsKey(id) ? armTargetOffsets[id] : Vector3.zero;
        Vector3 desiredPos = restPos + offset;
        pivot.localPosition = Vector3.Lerp(pivot.localPosition, desiredPos, Time.deltaTime * speed);
    }

    private void CacheRestPoses()
    {
        RegisterArmRest(ExoArmId.UpperRight, upperRightPivot);
        RegisterArmRest(ExoArmId.UpperLeft, upperLeftPivot);
        RegisterArmRest(ExoArmId.LowerRight, lowerRightPivot);
        RegisterArmRest(ExoArmId.LowerLeft, lowerLeftPivot);
    }

    private void RegisterArmRest(ExoArmId id, Transform pivot)
    {
        if (pivot == null) return;
        armRestPositions[id] = pivot.localPosition;
        armTargetOffsets[id] = Vector3.zero;
    }

    // ========================================================================
    // Vinculação Visual
    // ========================================================================

    private void BindVisualReferences()
    {
        if (backpackCore == null) backpackCore = transform.Find("BackpackCore");
        if (upperRightPivot == null) upperRightPivot = transform.Find("UpperRightArm");
        if (upperLeftPivot == null) upperLeftPivot = transform.Find("UpperLeftArm");
        if (lowerRightPivot == null) lowerRightPivot = transform.Find("LowerRightArm");
        if (lowerLeftPivot == null) lowerLeftPivot = transform.Find("LowerLeftArm");

        tipTransforms.Clear();
        tipRenderers.Clear();

        foreach (Transform arm in new Transform[] { upperRightPivot, upperLeftPivot, lowerRightPivot, lowerLeftPivot })
        {
            if (arm == null) continue;
            Transform tip = arm.Find("PierceTip");
            if (tip != null)
            {
                tipTransforms.Add(tip);
                if (tip.TryGetComponent<Renderer>(out Renderer rend))
                {
                    tipRenderers.Add(rend);
                }
            }
        }
    }

    private void SetTipEmissionColor(Color color)
    {
        if (tipPropBlock == null) tipPropBlock = new MaterialPropertyBlock();

        foreach (Renderer rend in tipRenderers)
        {
            if (rend == null) continue;
            rend.GetPropertyBlock(tipPropBlock);
            tipPropBlock.SetColor("_BaseColor", color);
            tipPropBlock.SetColor("_Color", color);
            tipPropBlock.SetColor("_EmissionColor", color * 2.2f);
            rend.SetPropertyBlock(tipPropBlock);
        }
    }

    private Transform FindChildRecursive(Transform root, string exactName)
    {
        if (root == null) return null;
        if (root.name == exactName) return root;
        for (int i = 0; i < root.childCount; i++)
        {
            Transform found = FindChildRecursive(root.GetChild(i), exactName);
            if (found != null) return found;
        }
        return null;
    }

    private void OnDrawGizmosSelected()
    {
        Transform refTransform = playerTransform != null ? playerTransform : transform;
        Vector3 fwd = refTransform.forward;
        fwd.y = 0f;
        if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
        fwd.Normalize();

        Vector3 origin = refTransform.position + Vector3.up * 0.9f;
        Gizmos.color = new Color(0f, 0.9f, 1f, 0.45f);
        Gizmos.matrix = Matrix4x4.TRS(origin + fwd * (lightThrustRange * 0.5f), Quaternion.LookRotation(fwd, Vector3.up), Vector3.one);
        Gizmos.DrawWireCube(Vector3.zero, new Vector3(pierceWidth, pierceHeight, lightThrustRange));
    }
}
