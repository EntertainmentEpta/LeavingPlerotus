using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using TMPro;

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
    [Tooltip("Posição local na coluna do personagem (mixamorig:Spine2).")]
    public Vector3 backMountPosition = new Vector3(0f, 0.08f, -0.22f);
    [Tooltip("Rotação local quando acoplado nas costas.")]
    public Vector3 backMountRotation = Vector3.zero;
    [Tooltip("Escala global desejada quando equipado no jogador.")]
    public Vector3 equippedWorldScale = Vector3.one;

    [Header("Referências Visuais (Opcionais - Auto-vinculadas)")]
    public Transform backpackCore;
    public Transform upperRightPivot;
    public Transform upperLeftPivot;
    public Transform lowerRightPivot;
    public Transform lowerLeftPivot;

    [Header("Controles")]
    public KeyCode primaryAttackKey = KeyCode.Q;
    public KeyCode interactKey = KeyCode.F;

    [Header("Combo Frontal (3 Golpes)")]
    public int[] comboDamages = new int[] { 10, 12, 100 };
    public float comboResetTime = 1.15f;
    public float inputBufferWindow = 0.22f;
    [Tooltip("Alcance frontal das estocadas leves (1 e 2).")]
    public float lightThrustRange = 2.8f;
    [Tooltip("Alcance frontal da cravada dupla final (golpe 3).")]
    public float finisherThrustRange = 3.2f;
    [Tooltip("Largura estreita da hitbox perfurante.")]
    public float pierceWidth = 0.75f;
    public float pierceHeight = 1.4f;
    public float thrustExtensionDistance = 1.15f;
    public float lightStepDuration = 0.19f;
    public float finisherStepDuration = 0.28f;
    public float lightKnockback = 2.5f;
    public float finisherKnockback = 5.5f;

    [Header("Skill Única - Cravada Hidráulica (Botão Direito)")]
    public int hydraulicDamage = 95;
    public float hydraulicRange = 4.2f;
    public float hydraulicWidth = 0.9f;
    public float hydraulicChargeDuration = 0.24f;
    public float hydraulicThrustDuration = 0.22f;
    public float hydraulicRecoveryDuration = 0.20f;
    public float hydraulicCooldown = 3.5f;
    public float hydraulicKnockback = 11.0f;
    public float hydraulicExtensionDistance = 1.65f;

    [Header("Amostra no Chão (Pickup de Teste)")]
    public float pickupRadius = 2.5f;
    public float idleFloatAmplitude = 0.06f;
    public float idleFloatSpeed = 2.2f;

    [Header("VFX / Cores")]
    public Color normalTipColor = new Color(0.2f, 0.95f, 1.0f, 1.0f);
    public Color chargeTipColor = new Color(1.0f, 0.55f, 0.1f, 1.0f);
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

    // Poses base locais dos 4 braços
    private readonly Dictionary<ExoArmId, Vector3> armRestPositions = new Dictionary<ExoArmId, Vector3>();
    private readonly Dictionary<ExoArmId, Quaternion> armRestRotations = new Dictionary<ExoArmId, Quaternion>();
    private readonly Dictionary<ExoArmId, Vector3> armTargetOffsets = new Dictionary<ExoArmId, Vector3>();
    private readonly Dictionary<ExoArmId, Quaternion> armTargetRotations = new Dictionary<ExoArmId, Quaternion>();
    private readonly List<Renderer> tipRenderers = new List<Renderer>();
    private MaterialPropertyBlock tipPropBlock;

    // Pickup no chão
    private Vector3 groundStartPos;
    private GameObject pickupPromptRoot;
    private TextMeshProUGUI pickupPromptText;
    private bool isPlayerNearPickup = false;

    public bool IsEquipped => isEquipped;
    public Transform PlayerTransform => playerTransform;

    private void Awake()
    {
        weaponOffset = GetComponent<WeaponOffset>();
        tipPropBlock = new MaterialPropertyBlock();
        groundStartPos = transform.position;

        EnsureProceduralVisuals();
        CacheRestPoses();
    }

    private void Start()
    {
        // Verifica se já nasceu acoplado a um jogador
        Player_WeaponManager parentWM = GetComponentInParent<Player_WeaponManager>();
        if (parentWM != null)
        {
            EquipOnPlayer();
        }
        else
        {
            BuildPickupPrompt();
        }
    }

    private void Update()
    {
        if (!isEquipped)
        {
            UpdateGroundSample();
            return;
        }

        if (hydraulicCooldownRemaining > 0f)
        {
            hydraulicCooldownRemaining = Mathf.Max(0f, hydraulicCooldownRemaining - Time.deltaTime);
        }

        if (isExternalControlActive) return;
        if (AimSettings.IsGameplayUIOpen()) return;

        // Reseta combo se expirou
        if (!isAttacking && comboStep > 0 && Time.time - lastComboTime > comboResetTime)
        {
            comboStep = 0;
        }

        // Input da Skill Única (Botão Direito)
        if (Input.GetMouseButtonDown(1) && !isAttacking && hydraulicCooldownRemaining <= 0f)
        {
            StartCoroutine(ExecuteHydraulicThrustRoutine());
            return;
        }

        // Input do Ataque Base (Botão Esquerdo ou tecla Q)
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
    // Equipamento e Encaixe
    // ========================================================================

    /// <summary>
    /// Vincula o exoesqueleto ao jogador e acopla nas costas.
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

        if (pickupPromptRoot != null)
        {
            Destroy(pickupPromptRoot);
            pickupPromptRoot = null;
        }

        // Desativa colisores físicos do próprio modelo para não interferir na movimentação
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

        // Mantém a orientação frontal alinhada ao jogador para que os 4 braços projetem os golpes para a frente
        if (playerTransform != null)
        {
            Quaternion targetWorldRot = playerTransform.rotation * Quaternion.Euler(backMountRotation);
            transform.rotation = targetWorldRot;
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
                comboDamages[0],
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
                comboDamages[1],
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
                comboDamages[2],
                finisherThrustRange,
                finisherKnockback,
                finisherStepDuration,
                thrustExtensionDistance * 1.25f));
            comboStep = 0;
        }

        lastComboTime = Time.time;
        isAttacking = false;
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

        // Pequeno recuo preparatório
        foreach (ExoArmId arm in activeArms)
        {
            armTargetOffsets[arm] = new Vector3(0f, 0f, -0.18f);
        }
        yield return new WaitForSeconds(windupTime);

        // Avanço frontal reto
        foreach (ExoArmId arm in activeArms)
        {
            Vector3 convergeX = GetInwardOffsetForArm(arm, 0.18f);
            armTargetOffsets[arm] = convergeX + new Vector3(0f, 0f, extension);
        }

        // Aplica dano frontal estreito e perfurante
        PerformNarrowPierceHit(range, pierceWidth, pierceHeight, baseDamage, knockback, false);
        yield return new WaitForSeconds(strikeTime);

        // Retorno à pose base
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

        // Fase 1: Alinha os 4 braços à frente e recua acumulando pressão
        SetTipEmissionColor(chargeTipColor);

        armTargetOffsets[ExoArmId.UpperRight] = new Vector3(-0.22f, -0.08f, -0.25f);
        armTargetOffsets[ExoArmId.UpperLeft]  = new Vector3(0.22f, -0.08f, -0.25f);
        armTargetOffsets[ExoArmId.LowerRight] = new Vector3(-0.22f, 0.08f, -0.25f);
        armTargetOffsets[ExoArmId.LowerLeft]  = new Vector3(0.22f, 0.08f, -0.25f);

        yield return new WaitForSeconds(hydraulicChargeDuration);

        // Fase 2: Disparo concentrado direcional
        armTargetOffsets[ExoArmId.UpperRight] = new Vector3(-0.22f, -0.08f, hydraulicExtensionDistance);
        armTargetOffsets[ExoArmId.UpperLeft]  = new Vector3(0.22f, -0.08f, hydraulicExtensionDistance);
        armTargetOffsets[ExoArmId.LowerRight] = new Vector3(-0.22f, 0.08f, hydraulicExtensionDistance);
        armTargetOffsets[ExoArmId.LowerLeft]  = new Vector3(0.22f, 0.08f, hydraulicExtensionDistance);

        PerformNarrowPierceHit(hydraulicRange, hydraulicWidth, pierceHeight, hydraulicDamage, hydraulicKnockback, true);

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
        float knockbackForce,
        bool isHeavySkill)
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

            // Reações especiais de NPCs/escudos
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
        armTargetOffsets[ExoArmId.UpperRight] = new Vector3(-0.34f * inwardFactor, -0.18f * inwardFactor, forwardOffset);
        armTargetOffsets[ExoArmId.UpperLeft]  = new Vector3(0.34f * inwardFactor, -0.18f * inwardFactor, forwardOffset);
        armTargetOffsets[ExoArmId.LowerRight] = new Vector3(-0.28f * inwardFactor, 0.18f * inwardFactor, forwardOffset);
        armTargetOffsets[ExoArmId.LowerLeft]  = new Vector3(0.28f * inwardFactor, 0.18f * inwardFactor, forwardOffset);

        SetTipEmissionColor(Color.Lerp(normalTipColor, chargeTipColor, inwardFactor));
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
    /// Retorna a posição no mundo do ponto central entre os 4 braços convergidos.
    /// </summary>
    public Vector3 GetConvergenceWorldOrigin(float forwardDistance = 1.15f)
    {
        if (playerTransform != null)
        {
            Vector3 fwd = playerTransform.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.001f) fwd = transform.forward;
            return playerTransform.position + Vector3.up * 1.05f + fwd.normalized * forwardDistance;
        }
        return transform.position + transform.forward * forwardDistance;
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
        armRestRotations[id] = pivot.localRotation;
        armTargetOffsets[id] = Vector3.zero;
        armTargetRotations[id] = pivot.localRotation;
    }

    // ========================================================================
    // Construção Visual Modular (Primitivas MVP)
    // ========================================================================

    private void EnsureProceduralVisuals()
    {
        // Tenta localizar pivôs já existentes no prefab
        if (backpackCore == null) backpackCore = transform.Find("BackpackCore");
        if (upperRightPivot == null) upperRightPivot = transform.Find("UpperRightArm");
        if (upperLeftPivot == null) upperLeftPivot = transform.Find("UpperLeftArm");
        if (lowerRightPivot == null) lowerRightPivot = transform.Find("LowerRightArm");
        if (lowerLeftPivot == null) lowerLeftPivot = transform.Find("LowerLeftArm");

        if (backpackCore != null && upperRightPivot != null && upperLeftPivot != null &&
            lowerRightPivot != null && lowerLeftPivot != null)
        {
            CollectTipRenderers();
            return;
        }

        Material frameMat = CreateSimpleMaterial(new Color(0.18f, 0.20f, 0.24f, 1f), false);
        Material jointMat = CreateSimpleMaterial(new Color(0.32f, 0.36f, 0.42f, 1f), false);
        Material tipMat   = CreateSimpleMaterial(normalTipColor, true);

        if (backpackCore == null)
        {
            GameObject core = GameObject.CreatePrimitive(PrimitiveType.Cube);
            core.name = "BackpackCore";
            core.transform.SetParent(transform, false);
            core.transform.localPosition = Vector3.zero;
            core.transform.localScale = new Vector3(0.38f, 0.48f, 0.22f);
            core.GetComponent<Renderer>().sharedMaterial = frameMat;
            DestroyImmediateSafe(core.GetComponent<Collider>());
            backpackCore = core.transform;
        }

        if (upperRightPivot == null)
            upperRightPivot = CreateArmHierarchy("UpperRightArm", new Vector3(0.36f, 0.28f, 0.12f), frameMat, jointMat, tipMat);
        if (upperLeftPivot == null)
            upperLeftPivot = CreateArmHierarchy("UpperLeftArm", new Vector3(-0.36f, 0.28f, 0.12f), frameMat, jointMat, tipMat);
        if (lowerRightPivot == null)
            lowerRightPivot = CreateArmHierarchy("LowerRightArm", new Vector3(0.30f, -0.14f, 0.10f), frameMat, jointMat, tipMat);
        if (lowerLeftPivot == null)
            lowerLeftPivot = CreateArmHierarchy("LowerLeftArm", new Vector3(-0.30f, -0.14f, 0.10f), frameMat, jointMat, tipMat);

        CollectTipRenderers();
    }

    private Transform CreateArmHierarchy(string armName, Vector3 localOrigin, Material frameMat, Material jointMat, Material tipMat)
    {
        GameObject pivot = new GameObject(armName);
        pivot.transform.SetParent(transform, false);
        pivot.transform.localPosition = localOrigin;

        // Articulação do ombro
        GameObject shoulder = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        shoulder.name = "ShoulderJoint";
        shoulder.transform.SetParent(pivot.transform, false);
        shoulder.transform.localScale = new Vector3(0.13f, 0.13f, 0.13f);
        shoulder.GetComponent<Renderer>().sharedMaterial = jointMat;
        DestroyImmediateSafe(shoulder.GetComponent<Collider>());

        // Haste hidráulica
        GameObject shaft = GameObject.CreatePrimitive(PrimitiveType.Cube);
        shaft.name = "HydraulicShaft";
        shaft.transform.SetParent(pivot.transform, false);
        shaft.transform.localPosition = new Vector3(0f, 0f, 0.34f);
        shaft.transform.localScale = new Vector3(0.08f, 0.08f, 0.62f);
        shaft.GetComponent<Renderer>().sharedMaterial = frameMat;
        DestroyImmediateSafe(shaft.GetComponent<Collider>());

        // Ponteira perfurante
        GameObject tip = GameObject.CreatePrimitive(PrimitiveType.Cube);
        tip.name = "PierceTip";
        tip.transform.SetParent(pivot.transform, false);
        tip.transform.localPosition = new Vector3(0f, 0f, 0.78f);
        tip.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
        tip.transform.localScale = new Vector3(0.07f, 0.07f, 0.34f);
        tip.GetComponent<Renderer>().sharedMaterial = tipMat;
        DestroyImmediateSafe(tip.GetComponent<Collider>());

        return pivot.transform;
    }

    private void CollectTipRenderers()
    {
        tipRenderers.Clear();
        foreach (Transform t in new Transform[] { upperRightPivot, upperLeftPivot, lowerRightPivot, lowerLeftPivot })
        {
            if (t == null) continue;
            Transform tip = t.Find("PierceTip");
            if (tip != null && tip.TryGetComponent<Renderer>(out Renderer rend))
            {
                tipRenderers.Add(rend);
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

    private Material CreateSimpleMaterial(Color color, bool emissive)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material mat = new Material(shader);
        mat.SetColor("_BaseColor", color);
        mat.color = color;
        if (emissive)
        {
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", color * 1.8f);
        }
        return mat;
    }

    private void DestroyImmediateSafe(Object obj)
    {
        if (obj == null) return;
        if (Application.isPlaying) Destroy(obj);
        else DestroyImmediate(obj);
    }

    // ========================================================================
    // Amostra no Chão (Pickup para Cena de Teste)
    // ========================================================================

    private void UpdateGroundSample()
    {
        // Flutuação suave no chão
        float floatY = Mathf.Sin(Time.time * idleFloatSpeed) * idleFloatAmplitude;
        transform.position = groundStartPos + new Vector3(0f, floatY, 0f);
        transform.Rotate(Vector3.up, 35f * Time.deltaTime, Space.World);

        if (weaponManager == null)
        {
            weaponManager = FindFirstObjectByType<Player_WeaponManager>();
        }

        if (weaponManager == null) return;

        float dist = Vector3.Distance(weaponManager.transform.position, transform.position);
        isPlayerNearPickup = dist <= pickupRadius;

        if (pickupPromptRoot != null)
        {
            pickupPromptRoot.SetActive(isPlayerNearPickup);
            if (isPlayerNearPickup && Camera.main != null)
            {
                pickupPromptRoot.transform.position = transform.position + Vector3.up * 1.15f;
                pickupPromptRoot.transform.forward = Camera.main.transform.forward;
            }
        }

        if (isPlayerNearPickup && Input.GetKeyDown(GetInteractKey()))
        {
            weaponManager.EquipWeapon(gameObject);
        }
    }

    private KeyCode GetInteractKey()
    {
        string savedKey = PlayerPrefs.GetString("KeyInteract", "F");
        if (System.Enum.TryParse(savedKey, out KeyCode parsed))
            return parsed;
        return interactKey;
    }

    private void BuildPickupPrompt()
    {
        if (pickupPromptRoot != null) return;

        pickupPromptRoot = new GameObject("ExoMorph_PickupPrompt");
        pickupPromptRoot.transform.SetParent(transform, false);

        Canvas canvas = pickupPromptRoot.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = 120;

        RectTransform rect = pickupPromptRoot.GetComponent<RectTransform>();
        rect.sizeDelta = new Vector2(600f, 100f);
        rect.localScale = Vector3.one * 0.008f;

        GameObject textObj = new GameObject("PromptText");
        textObj.transform.SetParent(pickupPromptRoot.transform, false);
        RectTransform textRect = textObj.AddComponent<RectTransform>();
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.sizeDelta = Vector2.zero;

        pickupPromptText = textObj.AddComponent<TextMeshProUGUI>();
        pickupPromptText.alignment = TextAlignmentOptions.Center;
        pickupPromptText.fontSize = 36f;
        pickupPromptText.text = $"[ {GetInteractKey()} ] Equipar EXO-MORPH";
        pickupPromptText.color = new Color(0.25f, 0.95f, 1.0f, 1.0f);

        pickupPromptRoot.SetActive(false);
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
