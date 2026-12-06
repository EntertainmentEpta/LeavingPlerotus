using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Controlador principal do exoesqueleto EXO-MORPH.
/// Acoplado às costas do jogador com 4 braços articulados multi-eixo focados em estocadas frontais estreitas e perfurantes.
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

    private enum ArmMotionState
    {
        Idle,
        Windup,
        Thrust,
        HydraulicCharge,
        HydraulicThrust,
        Convergence
    }

    private class ArticulatedArmRig
    {
        public ExoArmId id;
        public Transform root;
        public Transform shoulderAxis;
        public Transform elbowAxis;
        public Transform forearmSlide;
        public Transform pistonBridge;
        public Transform wristAxis;
        public Transform pierceTip;
        public Transform jawUpper;
        public Transform jawLower;
        public float sideSign;
        public bool isUpper;
        public bool isPincer;
        public float idlePhase;

        public ArmMotionState state = ArmMotionState.Idle;
        public float thrustExtension = 0f;
        public float convergenceFactor = 0f;
        public float convergenceForward = 0f;

        public Vector3 currentShoulderEuler;
        public Vector3 currentElbowEuler;
        public Vector3 currentWristEuler;
        public float currentSlideZ;
        public float currentJawAngle;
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
    [Tooltip("Tecla alternativa opcional ao Botão Esquerdo do Mouse para executar o combo frontal (None por padrão para não conflitar com Cura em Q).")]
    public KeyCode primaryAttackKey = KeyCode.None;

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
    public Color normalTipColor = new Color(0.80f, 0.82f, 1.0f, 1.0f);

    [Tooltip("Cor emissiva das ponteiras durante carregamento da Skill ou Ultimate.")]
    public Color chargeTipColor = new Color(1.0f, 0.62f, 0.12f, 1.0f);

    [Tooltip("Prefab opcional de VFX instanciado no ponto de impacto ao acertar um inimigo.")]
    public GameObject hitImpactPrefab;

    // Cache estático de recursos procedurais (zero leaks de Material/Mesh)
    private static Material s_FallbackFrameMat;
    private static Material s_FallbackJointMat;
    private static Material s_FallbackTipMat;
    private static Material s_StrutAlloyMat;
    private static Material s_AmberCoreMat;
    private static Material s_PistonChromeMat;
    private static Mesh s_SpearBladeMesh;

    // Estado interno
    private bool isEquipped = false;
    private bool isAttacking = false;
    private bool isExternalControlActive = false;
    private int comboStep = 0;
    private float lastComboTime = -999f;
    private float lastBufferedAttackTime = -999f;
    private float hydraulicCooldownRemaining = 0f;
    private float readyPulseTimer = 0f;

    // Referências do jogador
    private Transform playerTransform;
    private Transform backSpineAnchor;
    private Player_WeaponManager weaponManager;
    private PlayerAttributesOffensive playerAttributes;
    private PlayerHealth playerHealth;
    private DashM dashRef;
    private Tier4EffectManager tier4Manager;
    private WeaponOffset weaponOffset;

    // Controle de poses articuladas dos 4 braços
    private readonly Dictionary<ExoArmId, ArticulatedArmRig> armRigs = new Dictionary<ExoArmId, ArticulatedArmRig>();
    private readonly List<Transform> tipTransforms = new List<Transform>();
    private readonly List<Renderer> tipRenderers = new List<Renderer>();
    private MaterialPropertyBlock tipPropBlock;

    public bool IsEquipped => isEquipped;
    public Transform PlayerTransform => playerTransform;
    public float HydraulicCooldownRemaining => hydraulicCooldownRemaining;
    public float HydraulicCooldownNormalized => hydraulicCooldown > 0.001f ? Mathf.Clamp01(hydraulicCooldownRemaining / hydraulicCooldown) : 0f;

    private void Awake()
    {
        weaponOffset = GetComponent<WeaponOffset>();
        tipPropBlock = new MaterialPropertyBlock();

        BuildArticulatedPrototypeVisuals(transform, isDisplayReplica: false);
        BindVisualReferences();
        InitializeArticulatedRigs();
    }

    private void Start()
    {
        Player_WeaponManager parentWM = GetComponentInParent<Player_WeaponManager>();
        if (parentWM != null)
        {
            EquipOnPlayer();
        }
    }

    private void OnDisable()
    {
        StopAllCoroutines();
        isAttacking = false;
        isExternalControlActive = false;
        lastBufferedAttackTime = -999f;
        RestoreArmsToIdle();
        if (tipRenderers.Count > 0)
        {
            SetTipEmissionColor(normalTipColor, 0.45f);
        }
    }

    private void Update()
    {
        if (!isEquipped) return;

        if (hydraulicCooldownRemaining > 0f)
        {
            float prev = hydraulicCooldownRemaining;
            hydraulicCooldownRemaining = Mathf.Max(0f, hydraulicCooldownRemaining - Time.deltaTime);
            if (prev > 0f && hydraulicCooldownRemaining <= 0f)
            {
                readyPulseTimer = 0.28f;
            }
        }

        if (readyPulseTimer > 0f && !isAttacking && !isExternalControlActive)
        {
            readyPulseTimer = Mathf.Max(0f, readyPulseTimer - Time.deltaTime);
            float pulse = Mathf.Sin((readyPulseTimer / 0.28f) * Mathf.PI);
            SetTipEmissionColor(Color.Lerp(normalTipColor, chargeTipColor, pulse * 0.65f), 0.45f + pulse * 1.4f);
            if (readyPulseTimer <= 0f)
            {
                SetTipEmissionColor(normalTipColor, 0.45f);
            }
        }

        if (isExternalControlActive) return;
        if (AimSettings.IsGameplayUIOpen()) return;
        if (playerHealth != null && (playerHealth.isDead || playerHealth.isStunned)) return;
        if (dashRef != null && dashRef.isDashing) return;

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

        // Ataque Base: Combo de 3 estocadas frontais (Botão Esquerdo ou tecla opcional)
        bool altKeyPressed = primaryAttackKey != KeyCode.None && Input.GetKeyDown(primaryAttackKey);
        if (Input.GetMouseButtonDown(0) || altKeyPressed)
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
        dashRef = playerTransform.GetComponent<DashM>() ?? playerTransform.GetComponentInChildren<DashM>();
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
        SetTipEmissionColor(normalTipColor, 0.45f);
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

    /// <summary>
    /// Orienta o jogador na direção do cursor do mouse quando o modo de mira por mouse está ativo.
    /// </summary>
    public void OrientPlayerTowardsAim()
    {
        if (playerTransform == null || !AimSettings.IsMouseAim) return;

        Camera cam = Camera.main;
        if (cam == null) return;

        Ray ray = cam.ScreenPointToRay(Input.mousePosition);
        Plane groundPlane = new Plane(Vector3.up, new Vector3(0f, playerTransform.position.y + 0.9f, 0f));
        if (!groundPlane.Raycast(ray, out float enter)) return;

        Vector3 dir = ray.GetPoint(enter) - playerTransform.position;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.01f) return;

        playerTransform.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
        SnapToBackAnchor();
    }

    // ========================================================================
    // Ataque Base: Combo de 3 Golpes Frontais
    // ========================================================================

    private float GetAttackSpeedMultiplier()
    {
        if (playerAttributes == null) return 1f;
        return Mathf.Clamp(playerAttributes.attackSpeedMelee, 0.55f, 3.0f);
    }

    private IEnumerator ExecuteComboStepRoutine()
    {
        isAttacking = true;
        OrientPlayerTowardsAim();

        comboStep = (comboStep % 3) + 1;
        lastComboTime = Time.time;

        float speedMult = GetAttackSpeedMultiplier();

        if (comboStep == 1)
        {
            yield return StartCoroutine(PerformSingleThrust(
                new ExoArmId[] { ExoArmId.UpperRight },
                GetComboDamage(0),
                lightThrustRange,
                lightKnockback,
                lightStepDuration / speedMult,
                thrustExtensionDistance));
        }
        else if (comboStep == 2)
        {
            yield return StartCoroutine(PerformSingleThrust(
                new ExoArmId[] { ExoArmId.UpperLeft },
                GetComboDamage(1),
                lightThrustRange,
                lightKnockback,
                lightStepDuration / speedMult,
                thrustExtensionDistance));
        }
        else
        {
            yield return StartCoroutine(PerformSingleThrust(
                new ExoArmId[] { ExoArmId.LowerRight, ExoArmId.LowerLeft },
                GetComboDamage(2),
                finisherThrustRange,
                finisherKnockback,
                finisherStepDuration / speedMult,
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

        // Fase 1: Recuo articulado (cotovelo encolhe preparando o bote)
        foreach (ExoArmId arm in activeArms)
        {
            SetArmMotion(arm, ArmMotionState.Windup, 0f);
        }
        yield return new WaitForSeconds(windupTime);

        // Fase 2: Extensão hidráulica reta à frente
        OrientPlayerTowardsAim();
        float visualSlide = Mathf.Clamp(extension * 0.50f, 0.38f, 0.85f);
        foreach (ExoArmId arm in activeArms)
        {
            SetArmMotion(arm, ArmMotionState.Thrust, visualSlide);
        }

        PerformNarrowPierceHit(range, pierceWidth, pierceHeight, baseDamage, knockback);
        yield return new WaitForSeconds(strikeTime);

        // Fase 3: Retorno à pose de aranha em repouso
        foreach (ExoArmId arm in activeArms)
        {
            SetArmMotion(arm, ArmMotionState.Idle, 0f);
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
        OrientPlayerTowardsAim();

        // Fase 1: Alinha e recua os 4 braços acumulando pressão hidráulica
        SetTipEmissionColor(chargeTipColor, 2.2f);
        foreach (ExoArmId id in armRigs.Keys)
        {
            SetArmMotion(id, ArmMotionState.HydraulicCharge, 0f);
        }

        float chargeElapsed = 0f;
        while (chargeElapsed < hydraulicChargeDuration)
        {
            chargeElapsed += Time.deltaTime;
            OrientPlayerTowardsAim();
            yield return null;
        }

        // Fase 2: Disparo concentrado com os 4 braços estendidos em lança frontal
        OrientPlayerTowardsAim();
        float visualSlide = Mathf.Clamp(hydraulicExtensionDistance * 0.62f, 0.72f, 1.15f);
        foreach (ExoArmId id in armRigs.Keys)
        {
            SetArmMotion(id, ArmMotionState.HydraulicThrust, visualSlide);
        }

        PerformNarrowPierceHit(hydraulicRange, hydraulicWidth, pierceHeight, hydraulicDamage, hydraulicKnockback);
        yield return new WaitForSeconds(hydraulicThrustDuration);

        // Fase 3: Retorno à posição normal
        SetTipEmissionColor(normalTipColor, 0.45f);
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

            // Aplica knockback frontal direto (protegendo Bosses e alvos imunes)
            if (knockbackForce > 0f)
            {
                bool isBossTarget = col.GetComponentInParent<BossController>() != null ||
                                    col.GetComponentInParent<CristalCasulo>() != null;
                float resist = enemy != null ? enemy.knockbackResistance : 0f;

                if (!isBossTarget && resist < 0.99f)
                {
                    Rigidbody enemyRb = col.GetComponent<Rigidbody>() ?? col.GetComponentInParent<Rigidbody>();
                    if (enemyRb != null && !enemyRb.isKinematic)
                    {
                        float effectiveForce = Mathf.Max(0f, knockbackForce * (1f - resist));
                        if (effectiveForce > 0.01f)
                        {
                            enemyRb.AddForce(forward * effectiveForce, ForceMode.Impulse);
                        }
                    }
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
    // Controle Externo (Ultimate) e Cinemática Articulada dos 4 Braços
    // ========================================================================

    public void SetExternalControl(bool active)
    {
        isExternalControlActive = active;
        if (!active)
        {
            SetTipEmissionColor(normalTipColor, 0.45f);
            RestoreArmsToIdle();
        }
    }

    public void SetArmsConvergencePose(float forwardOffset, float inwardFactor)
    {
        float clampedInward = Mathf.Clamp01(inwardFactor);
        foreach (ArticulatedArmRig rig in armRigs.Values)
        {
            rig.state = ArmMotionState.Convergence;
            rig.convergenceFactor = clampedInward;
            rig.convergenceForward = forwardOffset;
        }

        SetTipEmissionColor(Color.Lerp(normalTipColor, chargeTipColor, clampedInward), Mathf.Lerp(0.55f, 2.6f, clampedInward));
    }

    public void RestoreArmsToIdle()
    {
        foreach (ArticulatedArmRig rig in armRigs.Values)
        {
            rig.state = ArmMotionState.Idle;
            rig.thrustExtension = 0f;
            rig.convergenceFactor = 0f;
            rig.convergenceForward = 0f;
        }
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
                sum += tip.position + tip.forward * 0.22f;
                count++;
            }

            if (count > 0)
            {
                return sum / count;
            }
        }

        return (playerTransform != null ? playerTransform.position : transform.position) + Vector3.up * 1.05f + forward * 1.6f;
    }

    private void SetArmMotion(ExoArmId id, ArmMotionState state, float extension)
    {
        if (armRigs.TryGetValue(id, out ArticulatedArmRig rig))
        {
            rig.state = state;
            rig.thrustExtension = extension;
        }
    }

    private void UpdateArmsVisualInterpolation()
    {
        float dt = Time.deltaTime;
        float time = Time.time;

        foreach (ArticulatedArmRig rig in armRigs.Values)
        {
            float sx = rig.sideSign;
            GetIdleAngles(rig.isUpper, sx, out Vector3 idleShoulder, out Vector3 idleElbow, out Vector3 idleWrist, out float idleJaw);

            // Respiração mecânica sutil em repouso
            float breath = Mathf.Sin(time * 2.2f + rig.idlePhase);
            idleShoulder += new Vector3(breath * 2.6f, sx * breath * 1.8f, 0f);
            idleElbow += new Vector3(-breath * 3.2f, 0f, 0f);

            Vector3 targetShoulder = idleShoulder;
            Vector3 targetElbow = idleElbow;
            Vector3 targetWrist = idleWrist;
            float targetSlide = 0f;
            float targetJaw = idleJaw;
            float lerpSpeed = 16f;

            switch (rig.state)
            {
                case ArmMotionState.Windup:
                    targetShoulder = rig.isUpper
                        ? new Vector3(-56f, sx * 70f, 0f)
                        : new Vector3(24f, sx * 80f, 0f);
                    targetElbow = rig.isUpper
                        ? new Vector3(84f, -sx * 24f, 0f)
                        : new Vector3(32f, -sx * 42f, 0f);
                    targetWrist = new Vector3(0f, -sx * 16f, 0f);
                    targetSlide = -0.05f;
                    targetJaw = 26f;
                    lerpSpeed = 28f;
                    break;

                case ArmMotionState.Thrust:
                    targetShoulder = rig.isUpper
                        ? new Vector3(-4f, sx * 24f, 0f)
                        : new Vector3(4f, sx * 25f, 0f);
                    targetElbow = rig.isUpper
                        ? new Vector3(5f, -sx * 26f, 0f)
                        : new Vector3(-4f, -sx * 27f, 0f);
                    targetWrist = Vector3.zero;
                    targetSlide = rig.thrustExtension;
                    targetJaw = 4f; // Pinça fecha em ponta perfurante no impacto
                    lerpSpeed = 38f;
                    break;

                case ArmMotionState.HydraulicCharge:
                    float jitter = Mathf.Sin(time * 58f + rig.idlePhase) * 2.2f;
                    targetShoulder = rig.isUpper
                        ? new Vector3(-34f + jitter, sx * 60f, 0f)
                        : new Vector3(18f - jitter, sx * 64f, 0f);
                    targetElbow = rig.isUpper
                        ? new Vector3(68f, -sx * 48f, 0f)
                        : new Vector3(6f, -sx * 52f, 0f);
                    targetWrist = new Vector3(rig.isUpper ? -20f : -12f, -sx * 10f, 0f);
                    targetSlide = -0.04f;
                    targetJaw = 30f;
                    lerpSpeed = 24f;
                    break;

                case ArmMotionState.HydraulicThrust:
                    targetShoulder = rig.isUpper
                        ? new Vector3(-2f, sx * 20f, 0f)
                        : new Vector3(2f, sx * 21f, 0f);
                    targetElbow = rig.isUpper
                        ? new Vector3(4f, -sx * 23f, 0f)
                        : new Vector3(-3f, -sx * 24f, 0f);
                    targetWrist = Vector3.zero;
                    targetSlide = rig.thrustExtension;
                    targetJaw = 2f;
                    lerpSpeed = 42f;
                    break;

                case ArmMotionState.Convergence:
                    float f = rig.convergenceFactor;
                    Vector3 convShoulder = rig.isUpper
                        ? new Vector3(-8f, sx * 36f, 0f)
                        : new Vector3(8f, sx * 36f, 0f);
                    Vector3 convElbow = rig.isUpper
                        ? new Vector3(14f, -sx * 54f, 0f)
                        : new Vector3(-14f, -sx * 54f, 0f);
                    Vector3 convWrist = rig.isUpper
                        ? new Vector3(-4f, sx * 16f, 0f)
                        : new Vector3(4f, sx * 16f, 0f);

                    targetShoulder = Vector3.Lerp(idleShoulder, convShoulder, f);
                    targetElbow = Vector3.Lerp(idleElbow, convElbow, f);
                    targetWrist = Vector3.Lerp(idleWrist, convWrist, f);
                    targetSlide = Mathf.Lerp(0f, Mathf.Clamp(rig.convergenceForward * 0.45f, 0.25f, 0.55f), f);
                    targetJaw = Mathf.Lerp(idleJaw, 28f, f);
                    lerpSpeed = 20f;
                    break;
            }

            float alpha = 1f - Mathf.Exp(-lerpSpeed * dt);
            rig.currentShoulderEuler = Vector3.Lerp(rig.currentShoulderEuler, targetShoulder, alpha);
            rig.currentElbowEuler = Vector3.Lerp(rig.currentElbowEuler, targetElbow, alpha);
            rig.currentWristEuler = Vector3.Lerp(rig.currentWristEuler, targetWrist, alpha);
            rig.currentSlideZ = Mathf.Lerp(rig.currentSlideZ, targetSlide, alpha);
            rig.currentJawAngle = Mathf.Lerp(rig.currentJawAngle, targetJaw, alpha);

            ApplyRigPose(rig);
        }
    }

    private static void GetIdleAngles(bool isUpper, float sx, out Vector3 shoulder, out Vector3 elbow, out Vector3 wrist, out float jawAngle)
    {
        if (isUpper)
        {
            shoulder = new Vector3(-48f, sx * 60f, 0f);
            elbow = new Vector3(56f, -sx * 26f, 0f);
            wrist = new Vector3(14f, -sx * 16f, 0f);
            jawAngle = 18f;
        }
        else
        {
            shoulder = new Vector3(16f, sx * 72f, 0f);
            elbow = new Vector3(14f, -sx * 36f, 0f);
            wrist = new Vector3(-10f, -sx * 18f, 0f);
            jawAngle = 18f;
        }
    }

    private static void ApplyRigPose(ArticulatedArmRig rig)
    {
        if (rig.shoulderAxis != null)
            rig.shoulderAxis.localRotation = Quaternion.Euler(rig.currentShoulderEuler);
        if (rig.elbowAxis != null)
            rig.elbowAxis.localRotation = Quaternion.Euler(rig.currentElbowEuler);
        if (rig.forearmSlide != null)
            rig.forearmSlide.localPosition = new Vector3(0f, 0f, rig.currentSlideZ);
        if (rig.pistonBridge != null)
        {
            float bridgeLen = Mathf.Max(0.08f, rig.currentSlideZ + 0.14f);
            rig.pistonBridge.localPosition = new Vector3(0f, 0f, bridgeLen * 0.5f);
            rig.pistonBridge.localScale = new Vector3(0.032f, bridgeLen * 0.5f, 0.032f);
        }
        if (rig.wristAxis != null)
            rig.wristAxis.localRotation = Quaternion.Euler(rig.currentWristEuler);
        if (rig.jawUpper != null)
            rig.jawUpper.localRotation = Quaternion.Euler(-rig.currentJawAngle, 0f, 0f);
        if (rig.jawLower != null)
            rig.jawLower.localRotation = Quaternion.Euler(rig.currentJawAngle, 0f, 0f);
    }

    // ========================================================================
    // Vinculação Visual & Construção Procedural Articulada (Protótipo v2)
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
            Transform tip = FindChildRecursive(arm, "PierceTip");
            if (tip != null)
            {
                tipTransforms.Add(tip);
                foreach (Renderer rend in tip.GetComponentsInChildren<Renderer>(true))
                {
                    if (rend != null && rend.enabled && rend.gameObject.name.Contains("TipGlow"))
                    {
                        tipRenderers.Add(rend);
                    }
                }
            }
        }
    }

    private void InitializeArticulatedRigs()
    {
        armRigs.Clear();
        RegisterArticulatedRig(ExoArmId.UpperRight, upperRightPivot, 1f, true, true, 0.0f);
        RegisterArticulatedRig(ExoArmId.UpperLeft, upperLeftPivot, -1f, true, false, 1.57f);
        RegisterArticulatedRig(ExoArmId.LowerRight, lowerRightPivot, 1f, false, false, 3.14f);
        RegisterArticulatedRig(ExoArmId.LowerLeft, lowerLeftPivot, -1f, false, true, 4.71f);
    }

    private void RegisterArticulatedRig(ExoArmId id, Transform armRoot, float sideSign, bool isUpper, bool isPincer, float phase)
    {
        if (armRoot == null) return;

        ArticulatedArmRig rig = new ArticulatedArmRig
        {
            id = id,
            root = armRoot,
            shoulderAxis = armRoot.Find("ShoulderAxis"),
            sideSign = sideSign,
            isUpper = isUpper,
            isPincer = isPincer,
            idlePhase = phase
        };

        if (rig.shoulderAxis != null)
        {
            rig.elbowAxis = rig.shoulderAxis.Find("ElbowAxis");
            if (rig.elbowAxis != null)
            {
                rig.forearmSlide = rig.elbowAxis.Find("ForearmSlide");
                rig.pistonBridge = rig.elbowAxis.Find("PistonBridge");
                if (rig.forearmSlide != null)
                {
                    rig.wristAxis = rig.forearmSlide.Find("WristAxis");
                    if (rig.wristAxis != null)
                    {
                        rig.pierceTip = rig.wristAxis.Find("PierceTip");
                        if (rig.pierceTip != null)
                        {
                            rig.jawUpper = rig.pierceTip.Find("JawUpperPivot");
                            rig.jawLower = rig.pierceTip.Find("JawLowerPivot");
                        }
                    }
                }
            }
        }

        GetIdleAngles(isUpper, sideSign, out rig.currentShoulderEuler, out rig.currentElbowEuler, out rig.currentWristEuler, out rig.currentJawAngle);
        rig.currentSlideZ = 0f;
        ApplyRigPose(rig);

        armRigs[id] = rig;
    }

    /// <summary>
    /// Constrói a silhueta articulada multi-eixo do EXO-MORPH (mochila chanfrada com núcleo âmbar + 4 braços com
    /// ombro, antebraço, cotovelo com eixo/LED âmbar, pistão hidráulico, punho rotativo e pinças/lanças alternadas).
    /// Também chamado pelo WeaponRack para a réplica do expositor no Lobby.
    /// </summary>
    public static void BuildArticulatedPrototypeVisuals(Transform root, bool isDisplayReplica = false)
    {
        if (root == null) return;
        if (root.Find("ExoBackpackAssembly") != null)
        {
            if (isDisplayReplica)
            {
                ApplyShowcasePose(root);
            }
            return;
        }

        Transform bpCore = root.Find("BackpackCore");
        Transform ur = root.Find("UpperRightArm");
        Transform ul = root.Find("UpperLeftArm");
        Transform lr = root.Find("LowerRightArm");
        Transform ll = root.Find("LowerLeftArm");

        Material frameMat = ExtractMaterial(bpCore) ?? GetOrCreateFallbackMat(ref s_FallbackFrameMat, "ExoFrame_Static", new Color(0.34f, 0.32f, 0.54f), 0.35f, 0.62f, Color.black);
        Material jointMat = ExtractMaterial(ur != null ? ur.Find("ShoulderJoint") : null) ?? GetOrCreateFallbackMat(ref s_FallbackJointMat, "ExoJoint_Static", new Color(0.16f, 0.15f, 0.25f), 0.55f, 0.52f, Color.black);
        Material tipMat = ExtractMaterial(ur != null ? ur.Find("PierceTip") : null) ?? GetOrCreateFallbackMat(ref s_FallbackTipMat, "ExoTip_Static", new Color(0.80f, 0.78f, 0.96f), 0.72f, 0.78f, new Color(0.28f, 0.48f, 0.72f));

        Material strutMat = GetOrCreateFallbackMat(ref s_StrutAlloyMat, "ExoStrutAlloy_Static", new Color(0.64f, 0.60f, 0.76f), 0.48f, 0.64f, Color.black);
        Material amberMat = GetOrCreateFallbackMat(ref s_AmberCoreMat, "ExoAmberCore_Static", new Color(1.0f, 0.74f, 0.14f), 0.1f, 0.85f, new Color(2.6f, 1.50f, 0.18f));
        Material pistonMat = GetOrCreateFallbackMat(ref s_PistonChromeMat, "ExoPistonChrome_Static", new Color(0.82f, 0.81f, 0.90f), 0.85f, 0.82f, Color.black);

        // Desativa apenas o cubo legado da mochila preservando o Transform serializado
        if (bpCore != null && bpCore.TryGetComponent<Renderer>(out Renderer bpRend))
        {
            bpRend.enabled = false;
        }

        // 1. Mochila dorsal chanfrada + núcleo de energia âmbar + arreios + 4 soquetes
        GameObject bpAssembly = new GameObject("ExoBackpackAssembly");
        bpAssembly.transform.SetParent(root, false);
        bpAssembly.transform.localPosition = Vector3.zero;
        bpAssembly.transform.localRotation = Quaternion.identity;
        bpAssembly.transform.localScale = Vector3.one;
        Transform bpTr = bpAssembly.transform;

        // Corpo principal blindado com chanfros superior/inferior/laterais
        CreatePart(PrimitiveType.Cube, "MainShell", bpTr, new Vector3(0f, 0.02f, -0.01f), Vector3.zero, new Vector3(0.32f, 0.36f, 0.13f), frameMat);
        CreatePart(PrimitiveType.Cube, "BackPlate", bpTr, new Vector3(0f, 0.02f, -0.075f), Vector3.zero, new Vector3(0.24f, 0.28f, 0.04f), frameMat);
        CreatePart(PrimitiveType.Cube, "UpperCowl", bpTr, new Vector3(0f, 0.21f, 0.00f), new Vector3(-24f, 0f, 0f), new Vector3(0.26f, 0.11f, 0.13f), frameMat);
        CreatePart(PrimitiveType.Cube, "LowerGuard", bpTr, new Vector3(0f, -0.17f, 0.00f), new Vector3(22f, 0f, 0f), new Vector3(0.24f, 0.10f, 0.12f), frameMat);
        CreatePart(PrimitiveType.Cube, "SideFlankR", bpTr, new Vector3(0.165f, 0.02f, -0.005f), new Vector3(0f, 0f, -10f), new Vector3(0.06f, 0.28f, 0.12f), jointMat);
        CreatePart(PrimitiveType.Cube, "SideFlankL", bpTr, new Vector3(-0.165f, 0.02f, -0.005f), new Vector3(0f, 0f, 10f), new Vector3(0.06f, 0.28f, 0.12f), jointMat);

        // Moldura escura e Núcleo de Energia Âmbar (visível atrás e na frente para o WeaponRack)
        CreatePart(PrimitiveType.Cube, "CoreBezelBack", bpTr, new Vector3(0f, 0.02f, -0.095f), Vector3.zero, new Vector3(0.14f, 0.20f, 0.035f), jointMat);
        CreatePart(PrimitiveType.Capsule, "CoreAmberBack", bpTr, new Vector3(0f, 0.02f, -0.112f), Vector3.zero, new Vector3(0.052f, 0.062f, 0.035f), amberMat);
        CreatePart(PrimitiveType.Cube, "CoreBezelFront", bpTr, new Vector3(0f, 0.03f, 0.065f), Vector3.zero, new Vector3(0.12f, 0.16f, 0.03f), jointMat);
        CreatePart(PrimitiveType.Capsule, "CoreAmberFront", bpTr, new Vector3(0f, 0.03f, 0.078f), Vector3.zero, new Vector3(0.044f, 0.052f, 0.028f), amberMat);

        // Alças de ombro e trava frontal do colete
        CreatePart(PrimitiveType.Cube, "StrapR", bpTr, new Vector3(0.105f, 0.04f, 0.068f), Vector3.zero, new Vector3(0.048f, 0.32f, 0.032f), jointMat);
        CreatePart(PrimitiveType.Cube, "StrapL", bpTr, new Vector3(-0.105f, 0.04f, 0.068f), Vector3.zero, new Vector3(0.048f, 0.32f, 0.032f), jointMat);
        CreatePart(PrimitiveType.Cube, "ShoulderArchR", bpTr, new Vector3(0.105f, 0.205f, 0.088f), new Vector3(14f, 0f, 0f), new Vector3(0.048f, 0.035f, 0.085f), jointMat);
        CreatePart(PrimitiveType.Cube, "ShoulderArchL", bpTr, new Vector3(-0.105f, 0.205f, 0.088f), new Vector3(14f, 0f, 0f), new Vector3(0.048f, 0.035f, 0.085f), jointMat);
        CreatePart(PrimitiveType.Cube, "ChestLatch", bpTr, new Vector3(0f, 0.05f, 0.074f), Vector3.zero, new Vector3(0.24f, 0.042f, 0.026f), frameMat);

        // 4 Soquetes dorsais de acoplamento dos braços
        CreateDorsalSocket(bpTr, "SocketUR", new Vector3(0.175f, 0.145f, -0.015f), new Vector3(-35f, 55f, 0f), jointMat, amberMat);
        CreateDorsalSocket(bpTr, "SocketUL", new Vector3(-0.175f, 0.145f, -0.015f), new Vector3(-35f, -55f, 0f), jointMat, amberMat);
        CreateDorsalSocket(bpTr, "SocketLR", new Vector3(0.165f, -0.105f, -0.015f), new Vector3(15f, 65f, 0f), jointMat, amberMat);
        CreateDorsalSocket(bpTr, "SocketLL", new Vector3(-0.165f, -0.105f, -0.015f), new Vector3(15f, -65f, 0f), jointMat, amberMat);

        // 2. Reconstrói os 4 braços com articulação multi-eixo conectada aos soquetes dorsais
        // Alternância diagonal fiel à concept art: Sup. Dir. e Inf. Esq. = Pinça dupla; Sup. Esq. e Inf. Dir. = Lança facetada
        BuildSingleArticulatedArm(ur, new Vector3(0.19f, 0.155f, -0.01f), 1f, true, true, frameMat, jointMat, strutMat, amberMat, pistonMat, tipMat, isDisplayReplica);
        BuildSingleArticulatedArm(ul, new Vector3(-0.19f, 0.155f, -0.01f), -1f, true, false, frameMat, jointMat, strutMat, amberMat, pistonMat, tipMat, isDisplayReplica);
        BuildSingleArticulatedArm(lr, new Vector3(0.18f, -0.11f, -0.01f), 1f, false, false, frameMat, jointMat, strutMat, amberMat, pistonMat, tipMat, isDisplayReplica);
        BuildSingleArticulatedArm(ll, new Vector3(-0.18f, -0.11f, -0.01f), -1f, false, true, frameMat, jointMat, strutMat, amberMat, pistonMat, tipMat, isDisplayReplica);

        if (isDisplayReplica)
        {
            ApplyShowcasePose(root);
        }
    }

    private static void ApplyShowcasePose(Transform root)
    {
        ApplyArmShowcasePose(root.Find("UpperRightArm"), 1f, true);
        ApplyArmShowcasePose(root.Find("UpperLeftArm"), -1f, true);
        ApplyArmShowcasePose(root.Find("LowerRightArm"), 1f, false);
        ApplyArmShowcasePose(root.Find("LowerLeftArm"), -1f, false);
    }

    private static void ApplyArmShowcasePose(Transform armRoot, float sx, bool isUpper)
    {
        if (armRoot == null) return;
        Transform shoulder = armRoot.Find("ShoulderAxis");
        if (shoulder == null) return;
        Transform elbow = shoulder.Find("ElbowAxis");
        Transform forearmSlide = elbow != null ? elbow.Find("ForearmSlide") : null;
        Transform wrist = forearmSlide != null ? forearmSlide.Find("WristAxis") : null;

        GetIdleAngles(isUpper, sx, out Vector3 idleShoulder, out Vector3 idleElbow, out Vector3 idleWrist, out _);
        idleShoulder.y *= 0.78f;
        idleElbow.y *= 0.88f;

        shoulder.localRotation = Quaternion.Euler(idleShoulder);
        if (elbow != null) elbow.localRotation = Quaternion.Euler(idleElbow);
        if (wrist != null) wrist.localRotation = Quaternion.Euler(idleWrist);
    }

    private static void BuildSingleArticulatedArm(
        Transform armRoot,
        Vector3 socketPos,
        float sx,
        bool isUpper,
        bool isPincer,
        Material frameMat,
        Material jointMat,
        Material strutMat,
        Material amberMat,
        Material pistonMat,
        Material tipMat,
        bool isDisplayReplica)
    {
        if (armRoot == null) return;

        // Oculta os 3 blocos legados do prefab original (preserva referências sem gerar colisores)
        for (int i = 0; i < armRoot.childCount; i++)
        {
            Transform child = armRoot.GetChild(i);
            if (child.name == "PierceTip") child.name = "LegacyPierceTip";
            foreach (Renderer r in child.GetComponentsInChildren<Renderer>(true))
            {
                r.enabled = false;
            }
            foreach (Collider c in child.GetComponentsInChildren<Collider>(true))
            {
                c.enabled = false;
            }
        }

        armRoot.localPosition = socketPos;
        armRoot.localRotation = Quaternion.identity;
        armRoot.localScale = Vector3.one;

        // EIXO 1: Ombro (rotaciona em pitch/yaw a partir do soquete dorsal)
        Transform shoulderAxis = CreateEmpty("ShoulderAxis", armRoot, Vector3.zero, Vector3.zero);
        CreatePart(PrimitiveType.Sphere, "ShoulderBall", shoulderAxis, Vector3.zero, Vector3.zero, Vector3.one * 0.11f, jointMat);
        CreatePart(PrimitiveType.Cylinder, "ShoulderCollar", shoulderAxis, new Vector3(0f, 0f, 0.055f), new Vector3(90f, 0f, 0f), new Vector3(0.095f, 0.036f, 0.095f), frameMat);
        CreatePart(PrimitiveType.Cube, "ShoulderLed", shoulderAxis, new Vector3(sx * 0.044f, 0.025f, 0.06f), Vector3.zero, new Vector3(0.02f, 0.022f, 0.052f), amberMat);

        // Segmento Superior (braço metálico + placa blindada + cilindro hidráulico paralelo)
        CreatePart(PrimitiveType.Cylinder, "UpperStrut", shoulderAxis, new Vector3(0f, 0f, 0.195f), new Vector3(90f, 0f, 0f), new Vector3(0.058f, 0.145f, 0.058f), strutMat);
        CreatePart(PrimitiveType.Cube, "UpperArmor", shoulderAxis, new Vector3(0f, 0.022f, 0.195f), Vector3.zero, new Vector3(0.072f, 0.042f, 0.155f), frameMat);
        CreatePart(PrimitiveType.Cylinder, "UpperPiston", shoulderAxis, new Vector3(0f, -0.038f, 0.195f), new Vector3(90f, 0f, 0f), new Vector3(0.024f, 0.125f, 0.024f), pistonMat);
        CreatePart(PrimitiveType.Cylinder, "UpperMidRing", shoulderAxis, new Vector3(0f, 0f, 0.195f), new Vector3(90f, 0f, 0f), new Vector3(0.074f, 0.016f, 0.074f), jointMat);

        // EIXO 2: Cotovelo articulado (pino transversal visível + carcaça blindada + LED âmbar)
        Transform elbowAxis = CreateEmpty("ElbowAxis", shoulderAxis, new Vector3(0f, 0f, 0.34f), Vector3.zero);
        CreatePart(PrimitiveType.Cube, "ElbowHousing", elbowAxis, new Vector3(0f, 0f, 0.01f), Vector3.zero, new Vector3(0.088f, 0.088f, 0.105f), frameMat);
        CreatePart(PrimitiveType.Cylinder, "ElbowHingePin", elbowAxis, Vector3.zero, new Vector3(0f, 0f, 90f), new Vector3(0.058f, 0.058f, 0.058f), jointMat);
        CreatePart(PrimitiveType.Cube, "ElbowAmberLed", elbowAxis, new Vector3(sx * 0.046f, 0.022f, 0.016f), Vector3.zero, new Vector3(0.02f, 0.024f, 0.062f), amberMat);

        // Haste telescópica cromada que conecta o cotovelo ao antebraço durante as estocadas
        GameObject bridgeGO = CreatePart(PrimitiveType.Cylinder, "PistonBridge", elbowAxis, new Vector3(0f, 0f, 0.07f), new Vector3(90f, 0f, 0f), new Vector3(0.032f, 0.07f, 0.032f), pistonMat);

        // Antebraço deslizante (extensão hidráulica)
        Transform forearmSlide = CreateEmpty("ForearmSlide", elbowAxis, Vector3.zero, Vector3.zero);
        CreatePart(PrimitiveType.Cylinder, "ForearmStrut", forearmSlide, new Vector3(0f, 0f, 0.18f), new Vector3(90f, 0f, 0f), new Vector3(0.052f, 0.145f, 0.052f), strutMat);
        CreatePart(PrimitiveType.Cube, "ForearmGauntlet", forearmSlide, new Vector3(0f, 0.008f, 0.21f), Vector3.zero, new Vector3(0.078f, 0.068f, 0.165f), frameMat);
        CreatePart(PrimitiveType.Cylinder, "ForearmRingA", forearmSlide, new Vector3(0f, 0f, 0.12f), new Vector3(90f, 0f, 0f), new Vector3(0.072f, 0.016f, 0.072f), jointMat);
        CreatePart(PrimitiveType.Cube, "ForearmAmberLed", forearmSlide, new Vector3(sx * 0.041f, 0.02f, 0.21f), Vector3.zero, new Vector3(0.018f, 0.02f, 0.058f), amberMat);

        // EIXO 3: Punho rotativo
        Transform wristAxis = CreateEmpty("WristAxis", forearmSlide, new Vector3(0f, 0f, 0.34f), Vector3.zero);
        CreatePart(PrimitiveType.Sphere, "WristJoint", wristAxis, Vector3.zero, Vector3.zero, Vector3.one * 0.082f, jointMat);
        CreatePart(PrimitiveType.Cylinder, "WristCollar", wristAxis, new Vector3(0f, 0f, 0.042f), new Vector3(90f, 0f, 0f), new Vector3(0.09f, 0.032f, 0.09f), frameMat);
        CreatePart(PrimitiveType.Cylinder, "WristFlange", wristAxis, new Vector3(0f, 0f, 0.078f), new Vector3(90f, 0f, 0f), new Vector3(0.074f, 0.018f, 0.074f), jointMat);

        // EIXO 4: Ponteira (PierceTip) — Pinça Dupla Articulada OU Lança Facetada
        Transform pierceTip = CreateEmpty("PierceTip", wristAxis, new Vector3(0f, 0f, 0.092f), Vector3.zero);

        Transform jawUpper = null;
        Transform jawLower = null;

        if (isPincer)
        {
            // Núcleo central emissor entre as garras
            CreateCustomMeshPart("TipGlow_ClawCore", pierceTip, GetSpearBladeMesh(), new Vector3(0f, 0f, 0.01f), Vector3.zero, new Vector3(0.044f, 0.044f, 0.11f), tipMat);

            // Mandíbula Superior articulada (forma de garra angulada da concept art)
            jawUpper = CreateEmpty("JawUpperPivot", pierceTip, new Vector3(0f, 0.028f, 0.005f), Vector3.zero);
            CreatePart(PrimitiveType.Cube, "JawUpperBase", jawUpper, new Vector3(0f, 0.022f, 0.055f), new Vector3(-24f, 0f, 0f), new Vector3(0.034f, 0.026f, 0.115f), tipMat);
            CreateCustomMeshPart("TipGlow_JawUpperBlade", jawUpper, GetSpearBladeMesh(), new Vector3(0f, 0.044f, 0.095f), new Vector3(26f, 0f, 0f), new Vector3(0.042f, 0.028f, 0.155f), tipMat);

            // Mandíbula Inferior espelhada
            jawLower = CreateEmpty("JawLowerPivot", pierceTip, new Vector3(0f, -0.028f, 0.005f), Vector3.zero);
            CreatePart(PrimitiveType.Cube, "JawLowerBase", jawLower, new Vector3(0f, -0.022f, 0.055f), new Vector3(24f, 0f, 0f), new Vector3(0.034f, 0.026f, 0.115f), tipMat);
            CreateCustomMeshPart("TipGlow_JawLowerBlade", jawLower, GetSpearBladeMesh(), new Vector3(0f, -0.044f, 0.095f), new Vector3(-26f, 0f, 0f), new Vector3(0.042f, 0.028f, 0.155f), tipMat);
        }
        else
        {
            // Lança/Broca facetada pontiaguda com aletas estabilizadoras
            CreatePart(PrimitiveType.Cylinder, "SpearSocket", pierceTip, new Vector3(0f, 0f, 0.015f), new Vector3(90f, 0f, 0f), new Vector3(0.068f, 0.022f, 0.068f), jointMat);
            CreateCustomMeshPart("TipGlow_SpearBlade", pierceTip, GetSpearBladeMesh(), new Vector3(0f, 0f, 0.025f), Vector3.zero, new Vector3(0.092f, 0.092f, 0.27f), tipMat);
            CreatePart(PrimitiveType.Cube, "SpearFinR", pierceTip, new Vector3(0.036f, 0f, 0.055f), new Vector3(0f, -12f, 0f), new Vector3(0.016f, 0.042f, 0.085f), frameMat);
            CreatePart(PrimitiveType.Cube, "SpearFinL", pierceTip, new Vector3(-0.036f, 0f, 0.055f), new Vector3(0f, 12f, 0f), new Vector3(0.016f, 0.042f, 0.085f), frameMat);
        }

        // Aplica imediatamente a pose de aranha em repouso (usada tanto no Lobby quanto no frame 0 equipado)
        GetIdleAngles(isUpper, sx, out Vector3 idleShoulder, out Vector3 idleElbow, out Vector3 idleWrist, out float idleJaw);

        // No expositor (WeaponRack), comprime um pouco a abertura lateral para caber com folga entre os slots
        if (isDisplayReplica)
        {
            idleShoulder.y *= 0.82f;
            idleElbow.y *= 0.90f;
        }

        shoulderAxis.localRotation = Quaternion.Euler(idleShoulder);
        elbowAxis.localRotation = Quaternion.Euler(idleElbow);
        wristAxis.localRotation = Quaternion.Euler(idleWrist);
        if (bridgeGO != null) bridgeGO.transform.localScale = new Vector3(0.032f, 0.07f, 0.032f);
        if (jawUpper != null) jawUpper.localRotation = Quaternion.Euler(-idleJaw, 0f, 0f);
        if (jawLower != null) jawLower.localRotation = Quaternion.Euler(idleJaw, 0f, 0f);
    }

    private static void CreateDorsalSocket(Transform parent, string name, Vector3 pos, Vector3 euler, Material jointMat, Material amberMat)
    {
        Transform sock = CreateEmpty(name, parent, pos, euler);
        CreatePart(PrimitiveType.Cylinder, "Ring", sock, Vector3.zero, new Vector3(90f, 0f, 0f), new Vector3(0.095f, 0.035f, 0.095f), jointMat);
        CreatePart(PrimitiveType.Cube, "Led", sock, new Vector3(0f, 0.045f, 0f), Vector3.zero, new Vector3(0.022f, 0.018f, 0.04f), amberMat);
    }

    private static Transform CreateEmpty(string name, Transform parent, Vector3 localPos, Vector3 localEuler)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = Quaternion.Euler(localEuler);
        go.transform.localScale = Vector3.one;
        return go.transform;
    }

    private static GameObject CreatePart(
        PrimitiveType type,
        string name,
        Transform parent,
        Vector3 localPos,
        Vector3 localEuler,
        Vector3 localScale,
        Material mat)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = Quaternion.Euler(localEuler);
        go.transform.localScale = localScale;

        Collider col = go.GetComponent<Collider>();
        if (col != null)
        {
            if (Application.isPlaying) Destroy(col);
            else DestroyImmediate(col);
        }

        if (mat != null && go.TryGetComponent<Renderer>(out Renderer r))
        {
            r.sharedMaterial = mat;
        }

        return go;
    }

    private static GameObject CreateCustomMeshPart(
        string name,
        Transform parent,
        Mesh mesh,
        Vector3 localPos,
        Vector3 localEuler,
        Vector3 localScale,
        Material mat)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = Quaternion.Euler(localEuler);
        go.transform.localScale = localScale;

        MeshFilter mf = go.AddComponent<MeshFilter>();
        mf.sharedMesh = mesh;

        MeshRenderer mr = go.AddComponent<MeshRenderer>();
        if (mat != null) mr.sharedMaterial = mat;

        return go;
    }

    private static Material ExtractMaterial(Transform t)
    {
        if (t == null) return null;
        Renderer r = t.GetComponent<Renderer>();
        return r != null ? r.sharedMaterial : null;
    }

    private static Material GetOrCreateFallbackMat(ref Material cache, string matName, Color baseColor, float metallic, float smoothness, Color emission)
    {
        if (cache != null) return cache;

        Shader shader = Shader.Find("Universal Render Pipeline/Lit")
                     ?? Shader.Find("Universal Render Pipeline/Simple Lit")
                     ?? Shader.Find("Standard");
        if (shader == null) return null;

        cache = new Material(shader) { name = matName };
        if (cache.HasProperty("_BaseColor")) cache.SetColor("_BaseColor", baseColor);
        if (cache.HasProperty("_Color")) cache.SetColor("_Color", baseColor);
        if (cache.HasProperty("_Metallic")) cache.SetFloat("_Metallic", metallic);
        if (cache.HasProperty("_Smoothness")) cache.SetFloat("_Smoothness", smoothness);

        if (emission.maxColorComponent > 0.01f && cache.HasProperty("_EmissionColor"))
        {
            cache.EnableKeyword("_EMISSION");
            cache.SetColor("_EmissionColor", emission);
        }

        return cache;
    }

    /// <summary>
    /// Gera (e faz cache estático) uma lâmina perfurante facetada em formato de lança/diamante apontando em +Z.
    /// </summary>
    private static Mesh GetSpearBladeMesh()
    {
        if (s_SpearBladeMesh != null) return s_SpearBladeMesh;

        Vector3 b0 = new Vector3(0f, 0.34f, 0f);
        Vector3 b1 = new Vector3(0.34f, 0f, 0f);
        Vector3 b2 = new Vector3(0f, -0.34f, 0f);
        Vector3 b3 = new Vector3(-0.34f, 0f, 0f);

        Vector3 m0 = new Vector3(0f, 0.56f, 0.24f);
        Vector3 m1 = new Vector3(0.56f, 0f, 0.24f);
        Vector3 m2 = new Vector3(0f, -0.56f, 0.24f);
        Vector3 m3 = new Vector3(-0.56f, 0f, 0.24f);

        Vector3 tip = new Vector3(0f, 0f, 1.0f);
        Vector3 tail = new Vector3(0f, 0f, 0f);

        List<Vector3> verts = new List<Vector3>(60);
        List<int> tris = new List<int>(60);

        void AddTri(Vector3 a, Vector3 b, Vector3 c)
        {
            int idx = verts.Count;
            verts.Add(a);
            verts.Add(b);
            verts.Add(c);
            tris.Add(idx);
            tris.Add(idx + 1);
            tris.Add(idx + 2);
        }

        // 4 faces frontais afiadas até a ponta (+Z)
        AddTri(m0, m1, tip);
        AddTri(m1, m2, tip);
        AddTri(m2, m3, tip);
        AddTri(m3, m0, tip);

        // 4 chanfros traseiros da base até o meio
        AddTri(b0, b1, m1); AddTri(b0, m1, m0);
        AddTri(b1, b2, m2); AddTri(b1, m2, m1);
        AddTri(b2, b3, m3); AddTri(b2, m3, m2);
        AddTri(b3, b0, m0); AddTri(b3, m0, m3);

        // Tampa traseira
        AddTri(tail, b1, b0);
        AddTri(tail, b2, b1);
        AddTri(tail, b3, b2);
        AddTri(tail, b0, b3);

        s_SpearBladeMesh = new Mesh { name = "ExoMorph_SpearBlade_Static" };
        s_SpearBladeMesh.SetVertices(verts);
        s_SpearBladeMesh.SetTriangles(tris, 0);
        s_SpearBladeMesh.RecalculateNormals();
        s_SpearBladeMesh.RecalculateBounds();
        return s_SpearBladeMesh;
    }

    private void SetTipEmissionColor(Color color, float emissionIntensity = 1.6f)
    {
        if (tipPropBlock == null) tipPropBlock = new MaterialPropertyBlock();

        foreach (Renderer rend in tipRenderers)
        {
            if (rend == null) continue;
            rend.GetPropertyBlock(tipPropBlock);
            tipPropBlock.SetColor("_BaseColor", color);
            tipPropBlock.SetColor("_Color", color);
            tipPropBlock.SetColor("_EmissionColor", color * emissionIntensity);
            rend.SetPropertyBlock(tipPropBlock);
        }
    }

    private static Transform FindChildRecursive(Transform root, string exactName)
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
