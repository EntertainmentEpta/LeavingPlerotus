using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Controlador principal do exoesqueleto EXO-MORPH.
/// Acoplado às costas do jogador com 4 braços articulados multi-eixo, extensão telescópica sincronizada às hitboxes,
/// sistema de Pressão Térmica (Sobrepressão + Superaquecimento) e Skill Cravada com Expurgo Térmico & Marca de Ruptura.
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
        Retracted,
        Overheated,
        Brace,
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
        public Transform upperSlide;
        public Transform upperPistonBridge;
        public Transform elbowAxis;
        public Transform forearmSlide;
        public Transform pistonBridge;
        public Transform wristAxis;
        public Transform pierceTip;
        public Transform jawUpper;
        public Transform jawLower;
        public Transform thrustFlash;
        public Renderer thrustFlashRenderer;

        public float sideSign;
        public bool isUpper;
        public bool isPincer;
        public float idlePhase;

        public ArmMotionState state = ArmMotionState.Idle;
        public float upperExtension = 0f;
        public float forearmExtension = 0f;
        public float strikeElapsed = 0f;
        public float strikeDuration = 0.1f;
        public float convergenceFactor = 0f;
        public float convergenceForward = 0f;

        public Vector3 currentShoulderEuler;
        public Vector3 currentElbowEuler;
        public Vector3 currentWristEuler;
        public float currentUpperSlideZ;
        public float currentForearmSlideZ;
        public float currentJawAngle;
        public float currentArmScale = 1f;
        public float wristSpinAngle;
        public float flashAlpha;
    }

    private class ThermalMarkEntry
    {
        public GameObject target;
        public float expireTime;
        public GameObject ringObject;
        public LineRenderer ringLine;
    }

    // Comprimento geométrico base do braço totalmente reto sem extensão telescópica:
    // Upper (0.44) + Forearm (0.44) + Wrist (0.10) + Tip (0.35) = 1.33m
    private const float BaseStraightArmLength = 1.33f;
    private const float UpperSegmentLength = 0.44f;
    private const float ForearmSegmentLength = 0.44f;

    [Header("Encaixe nas Costas")]
    [Tooltip("Offset em METROS REAIS a partir do osso das costas (X = direita, Y = cima, Z = frente/trás). Independente da escala do rig Mixamo.")]
    public Vector3 backMountPosition = new Vector3(0f, 0f, -0.26f);

    [Tooltip("Rotação adicional (graus) da mochila quando acoplada nas costas.")]
    public Vector3 backMountRotation = new Vector3(3.5f, 0f, 0f);

    [Tooltip("Se marcado, acompanha levemente a altura/inclinação da coluna ativa; a direção frontal segue sempre o jogador.")]
    public bool followSpinePosition = true;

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

    [Header("Combo Frontal (3 Golpes — Balanceado)")]
    [Tooltip("Dano base de cada golpe do combo (Índice 0 = Sup. Direito, 1 = Sup. Esquerdo, 2 = Duplo Inferior).")]
    public int[] comboDamages = new int[] { 22, 26, 42 };

    [Tooltip("Tempo máximo sem atacar antes do combo voltar para o primeiro golpe.")]
    public float comboResetTime = 1.15f;

    [Tooltip("Janela de buffer (em segundos) que armazena o próximo clique antes do golpe atual terminar.")]
    public float inputBufferWindow = 0.22f;

    [Tooltip("Alcance frontal (metros) das estocadas leves (golpes 1 e 2).")]
    public float lightThrustRange = 2.6f;

    [Tooltip("Alcance frontal (metros) da cravada dupla final (golpe 3).")]
    public float finisherThrustRange = 3.0f;

    [Tooltip("Largura estreita (metros) da área perfurante dos ataques (exige mira frontal precisa).")]
    public float pierceWidth = 0.62f;

    [Tooltip("Altura (metros) da área de detecção de acerto à frente do jogador.")]
    public float pierceHeight = 1.4f;

    [Tooltip("Multiplicador visual de referência da extensão dos braços.")]
    public float thrustExtensionDistance = 1.15f;

    [Tooltip("Duração total (em segundos) de cada estocada leve (golpes 1 e 2).")]
    public float lightStepDuration = 0.28f;

    [Tooltip("Duração total (em segundos) da cravada dupla final (golpe 3).")]
    public float finisherStepDuration = 0.42f;

    [Tooltip("Breve pausa de recuperação (em segundos) após finalizar o 3º golpe do combo.")]
    public float postFinisherPause = 0.14f;

    [Tooltip("Multiplicador de velocidade de movimento durante as estocadas do combo (drawback de peso).")]
    [Range(0.2f, 1.0f)] public float comboMoveSpeedMultiplier = 0.72f;

    [Tooltip("Força do empurrão (knockback) aplicada nos golpes 1 e 2.")]
    public float lightKnockback = 2.2f;

    [Tooltip("Força do empurrão (knockback) aplicada na cravada dupla final (golpe 3).")]
    public float finisherKnockback = 5.0f;

    [Header("Skill Única - Cravada Hidráulica & Expurgo Térmico (Botão Direito)")]
    [Tooltip("Dano base causado pela Cravada Hidráulica (zona fria).")]
    public int hydraulicDamage = 52;

    [Tooltip("Dano bônus da onda de choque de Expurgo Térmico quando disparada em Sobrepressão (60%-99%).")]
    public int thermalVentBonusDamage = 32;

    [Tooltip("Alcance frontal (metros) da Cravada Hidráulica (zona fria).")]
    public float hydraulicRange = 3.8f;

    [Tooltip("Alcance extra (metros) da Cravada Hidráulica quando disparada em Sobrepressão (60%-99%).")]
    public float overpressureExtraRange = 0.70f;

    [Tooltip("Largura (metros) da hitbox perfurante da Cravada Hidráulica.")]
    public float hydraulicWidth = 0.75f;

    [Tooltip("Tempo (em segundos) acumulando pressão antes do disparo.")]
    public float hydraulicChargeDuration = 0.26f;

    [Tooltip("Tempo (em segundos) que os braços permanecem estendidos à frente após o disparo.")]
    public float hydraulicThrustDuration = 0.24f;

    [Tooltip("Tempo (em segundos) de retorno dos braços à posição normal após o disparo.")]
    public float hydraulicRecoveryDuration = 0.22f;

    [Tooltip("Tempo de recarga (cooldown em segundos) da Cravada Hidráulica.")]
    public float hydraulicCooldown = 4.5f;

    [Tooltip("Redução de cooldown (segundos) na Cravada quando o Expurgo Térmico (Sobrepressão) acerta inimigos.")]
    public float thermalVentCooldownRefund = 1.5f;

    [Tooltip("Redução de cooldown na Ultimate (segundos) quando o Expurgo Térmico acerta inimigos.")]
    public float thermalVentUltCooldownBonus = 2.5f;

    [Tooltip("Força do empurrão frontal (knockback) causada pela Cravada Hidráulica.")]
    public float hydraulicKnockback = 9.5f;

    [Tooltip("Referência extra de extensão da Cravada Hidráulica.")]
    public float hydraulicExtensionDistance = 1.65f;

    [Tooltip("Distância (metros) do pequeno passo hidráulico à frente ao disparar a Cravada.")]
    public float hydraulicMicroLungeDistance = 0.38f;

    [Tooltip("Força com que inimigos comuns atingidos pela Cravada são alinhados ao eixo central (espeto magnético).")]
    public float skewerCenterAlignFactor = 0.70f;

    [Tooltip("Duração (segundos) da Marca de Ruptura Térmica aplicada nos alvos atingidos pela Cravada.")]
    public float thermalMarkDuration = 3.5f;

    [Tooltip("Bônus de dano (+20% = 0.20) causado em alvos com Marca de Ruptura Térmica.")]
    public float thermalMarkBonusDamage = 0.20f;

    [Header("Gimmick - Pressão Térmica (0-100%) & Superaquecimento")]
    [Tooltip("Limiar (%) em que o EXO-MORPH entra na Zona de Sobrepressão (+20% dano no combo e libera Expurgo no BD).")]
    [Range(40f, 80f)] public float overpressureThreshold = 60f;

    [Tooltip("Multiplicador de dano do combo base enquanto estiver na Zona de Sobrepressão (60%-99%).")]
    public float overpressureComboDamageMult = 1.20f;

    [Tooltip("Pressão gerada por estocada leve (golpes 1 e 2) mesmo sem acertar alvo.")]
    public float lightSwingHeatCost = 12f;

    [Tooltip("Pressão adicional gerada ao acertar inimigo numa estocada leve.")]
    public float lightHitExtraHeat = 8f;

    [Tooltip("Pressão gerada pelo finalizador duplo (golpe 3) mesmo sem acertar alvo.")]
    public float finisherSwingHeatCost = 18f;

    [Tooltip("Pressão adicional gerada ao acertar inimigo no golpe 3.")]
    public float finisherHitExtraHeat = 10f;

    [Tooltip("Tempo sem atacar (segundos) antes da pressão começar a esfriar passivamente.")]
    public float heatCoolingDelay = 1.25f;

    [Tooltip("Taxa de resfriamento passivo (% por segundo) fora de combate.")]
    public float passiveCoolingRate = 24f;

    [Tooltip("Duração da punição de Superaquecimento (segundos) ao atingir 100% — trava LMB e RMB enquanto drena o calor.")]
    public float overheatLockoutDuration = 3.4f;

    [Header("VFX e Cores das Ponteiras")]
    [Tooltip("Cor emissiva padrão das ponteiras perfurantes.")]
    public Color normalTipColor = new Color(0.80f, 0.82f, 1.0f, 1.0f);

    [Tooltip("Cor emissiva das ponteiras na Zona de Sobrepressão / Carga.")]
    public Color chargeTipColor = new Color(1.0f, 0.62f, 0.12f, 1.0f);

    [Tooltip("Cor de alerta crítico no Superaquecimento.")]
    public Color overheatTipColor = new Color(1.0f, 0.18f, 0.08f, 1.0f);

    [Tooltip("Cor do rastro de energia perfurante disparado durante as estocadas.")]
    public Color thrustFlashColor = new Color(0.30f, 0.92f, 1.0f, 0.72f);

    [Tooltip("Prefab opcional de VFX instanciado no ponto de impacto ao acertar um inimigo.")]
    public GameObject hitImpactPrefab;

    [Header("Áudio do Combate (SFX EXO-MORPH)")]
    [Tooltip("Sons dos 3 golpes do combo frontal (0 = Sup. Dir., 1 = Sup. Esq., 2 = Duplo Inf.). Auto-carregados de Resources/SoundFX/ExoMorph se vazios.")]
    public AudioClip[] comboSwingSfx;

    [Tooltip("Pool de sons de impacto ao acertar inimigos (Dano 1..4). Auto-carregados de Resources/SoundFX/ExoMorph se vazios.")]
    public AudioClip[] hitImpactSfx;

    [Tooltip("Som da Cravada Hidráulica de 4 braços (Botão Direito).")]
    public AudioClip skillQuadSfx;

    [Tooltip("Som do Expurgo Térmico / escape de vapor quando o Botão Direito dispara em Sobrepressão (>=60%).")]
    public AudioClip thermalVentSfx;

    [Tooltip("Som de aquecimento e resfriamento durante o Superaquecimento (100% -> 0%).")]
    public AudioClip overheatSfx;

    [Tooltip("Som de recolher/abrir as garras na tecla G (efeito interno de capacete).")]
    public AudioClip retractSfx;

    [Range(0f, 1.2f)] public float comboSfxVolume = 0.82f;
    [Range(0f, 1.2f)] public float hitSfxVolume = 0.78f;
    [Range(0f, 1.2f)] public float skillSfxVolume = 0.92f;
    [Range(0f, 1.2f)] public float thermalVentSfxVolume = 0.85f;
    [Range(0f, 1.2f)] public float overheatSfxVolume = 0.82f;
    [Range(0f, 1.2f)] public float retractSfxVolume = 0.80f;

    [Header("Áudio da Ultimate (Crystal Watcher SFX)")]
    [Tooltip("Som de carregamento da Ultimate (CrystalWatcher/charging.mp3).")]
    public AudioClip ultChargeSfx;

    [Tooltip("Som do disparo/feixe da Ultimate (CrystalWatcher/attackLoop.mp3).")]
    public AudioClip ultBeamSfx;

    [Tooltip("Som de impacto perfurante da Ultimate (CrystalWatcher/damageHit.mp3).")]
    public AudioClip ultImpactSfx;

    // Cache estático de recursos procedurais (zero leaks de Material/Mesh)
    private static Material s_FallbackFrameMat;
    private static Material s_FallbackJointMat;
    private static Material s_FallbackTipMat;
    private static Material s_StrutAlloyMat;
    private static Material s_AmberCoreMat;
    private static Material s_PistonChromeMat;
    private static Material s_ThrustFlashMat;
    private static Material s_RingLineMat;
    private static Mesh s_SpearBladeMesh;

    // Estado interno
    private bool isEquipped = false;
    private bool isRetracted = false;
    private bool isAttacking = false;
    private bool isExternalControlActive = false;
    private int comboStep = 0;
    private float lastComboTime = -999f;
    private float lastBufferedAttackTime = -999f;
    private float hydraulicCooldownRemaining = 0f;
    private float readyPulseTimer = 0f;

    // Sistema de Pressão Térmica (0..100) + Superaquecimento
    private float currentHeat = 0f;
    private float lastHeatGainTime = -999f;
    private bool isOverheated = false;
    private float overheatRemaining = 0f;
    private float nextSteamPuffTime = 0f;

    // Marcas de Ruptura Térmica ativas nos inimigos
    private readonly Dictionary<int, ThermalMarkEntry> thermalMarks = new Dictionary<int, ThermalMarkEntry>();
    private readonly List<int> expiredMarkKeys = new List<int>();

    // Medidor diegético na mochila (3 células luminosas) + HUD limpa no rodapé central
    private readonly List<Renderer> pressureNodeRenderers = new List<Renderer>();
    private MaterialPropertyBlock pressureNodePropBlock;
    private readonly List<GameObject> activeTempVfx = new List<GameObject>();

    private Canvas thermalHudCanvas;
    private GameObject thermalHudPanel;
    private Image heatFillImage;
    private Image heatSweetSpotOverlay;
    private TextMeshProUGUI heatStatusText;
    private Image rmbFillImage;
    private TextMeshProUGUI rmbStatusText;

    // Dinâmica de coice da mochila e movimento do jogador
    private Transform backpackAssembly;
    private float backpackRecoilPitch = 0f;
    private float backpackRecoilTarget = 0f;
    private float backpackRecoilZ = 0f;
    private float backpackRecoilZTarget = 0f;
    private Vector3 lastPlayerWorldPos;
    private float lastPlayerYaw;
    private float smoothedMoveSpeed01 = 0f;
    private float smoothedTurnRate = 0f;
    private float strideCyclePhase = 0f;

    // Referências do jogador
    private Transform playerTransform;
    private Transform backSpineAnchor;
    private Player_WeaponManager weaponManager;
    private PlayerAttributesOffensive playerAttributes;
    private PlayerHealth playerHealth;
    private PlayerM playerMovement;
    private PlayerUltimate playerUltimate;
    private Rigidbody playerRb;
    private DashM dashRef;
    private Tier4EffectManager tier4Manager;
    private WeaponOffset weaponOffset;

    // Fontes de áudio do combate (roteadas ao GlobalAudioManager)
    private AudioSource swingSfxSource;
    private AudioSource hitSfxSource;
    private AudioSource overheatSfxSource;
    private int lastHitClipIndex = -1;

    // Controle de poses articuladas dos 4 braços
    private readonly Dictionary<ExoArmId, ArticulatedArmRig> armRigs = new Dictionary<ExoArmId, ArticulatedArmRig>();
    private readonly List<Transform> tipTransforms = new List<Transform>();
    private readonly List<Renderer> tipRenderers = new List<Renderer>();
    private MaterialPropertyBlock tipPropBlock;
    private MaterialPropertyBlock flashPropBlock;

    public bool IsEquipped => isEquipped;
    public bool IsRetracted => isRetracted;
    public bool IsOverheated => isOverheated;
    public bool IsInOverpressure => !isOverheated && currentHeat >= overpressureThreshold;
    public float CurrentHeatPercent => currentHeat;
    public Transform PlayerTransform => playerTransform;
    public IReadOnlyList<Transform> TipTransforms => tipTransforms;
    public float HydraulicCooldownRemaining => hydraulicCooldownRemaining;
    public float HydraulicCooldownNormalized => hydraulicCooldown > 0.001f ? Mathf.Clamp01(hydraulicCooldownRemaining / hydraulicCooldown) : 0f;

    private void Awake()
    {
        weaponOffset = GetComponent<WeaponOffset>();
        tipPropBlock = new MaterialPropertyBlock();
        flashPropBlock = new MaterialPropertyBlock();
        pressureNodePropBlock = new MaterialPropertyBlock();

        BuildArticulatedPrototypeVisuals(transform, isDisplayReplica: false);
        BindVisualReferences();
        InitializeArticulatedRigs();
        ResolveCombatAudioClips();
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
        backpackRecoilPitch = 0f;
        backpackRecoilTarget = 0f;
        backpackRecoilZ = 0f;
        backpackRecoilZTarget = 0f;
        ReleaseMovementBrake();
        StopOverheatSfx();
        CleanupTempVfxAndMarks();
        if (thermalHudCanvas != null) thermalHudCanvas.gameObject.SetActive(false);
        RestoreArmsToIdle();
        if (tipRenderers.Count > 0)
        {
            SetTipEmissionColor(normalTipColor, 0.45f);
        }
    }

    private void OnDestroy()
    {
        ReleaseMovementBrake();
        CleanupTempVfxAndMarks();
        if (thermalHudCanvas != null)
        {
            Destroy(thermalHudCanvas.gameObject);
            thermalHudCanvas = null;
        }
    }

    private void CleanupTempVfxAndMarks()
    {
        for (int i = 0; i < activeTempVfx.Count; i++)
        {
            if (activeTempVfx[i] != null) Destroy(activeTempVfx[i]);
        }
        activeTempVfx.Clear();

        foreach (ThermalMarkEntry entry in thermalMarks.Values)
        {
            if (entry != null && entry.ringObject != null) Destroy(entry.ringObject);
        }
        thermalMarks.Clear();
    }

    private void Update()
    {
        if (!isEquipped) return;

        float dt = Time.deltaTime;

        // Cooldown do Botão Direito
        if (hydraulicCooldownRemaining > 0f)
        {
            float prev = hydraulicCooldownRemaining;
            hydraulicCooldownRemaining = Mathf.Max(0f, hydraulicCooldownRemaining - dt);
            if (prev > 0f && hydraulicCooldownRemaining <= 0f)
            {
                readyPulseTimer = 0.28f;
            }
        }

        // Atualiza Marcas de Ruptura Térmica nos inimigos
        UpdateThermalMarks();

        // Atualiza Pressão Térmica e estado de Superaquecimento
        UpdateThermalPressureSystem(dt);

        // Atualiza HUD limpa de Pressão Térmica & BD
        UpdateThermalHUD();

        if (isExternalControlActive) return;
        if (isRetracted) return;
        if (AimSettings.IsGameplayUIOpen()) return;
        if (playerHealth != null && (playerHealth.isDead || playerHealth.isStunned)) return;
        if (dashRef != null && dashRef.isDashing) return;

        // Bloqueia ataques durante a punição de Superaquecimento (100% -> 0%)
        if (isOverheated)
        {
            lastBufferedAttackTime = -999f;
            return;
        }

        if (!isAttacking && comboStep > 0 && Time.time - lastComboTime > comboResetTime)
        {
            comboStep = 0;
        }

        // Skill Única: Cravada Hidráulica & Expurgo Térmico (Botão Direito)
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

        UpdatePlayerMovementTracker();
        SnapToBackAnchor();
        UpdateArmsVisualInterpolation();
    }

    // ========================================================================
    // Sistema de Pressão Térmica (0-100%) + Superaquecimento
    // ========================================================================

    private void UpdateThermalPressureSystem(float dt)
    {
        if (isOverheated)
        {
            overheatRemaining = Mathf.Max(0f, overheatRemaining - dt);
            currentHeat = overheatLockoutDuration > 0.01f
                ? (overheatRemaining / overheatLockoutDuration) * 100f
                : 0f;

            // Jatos periódicos de vapor vermelho-laranja escapando da mochila enquanto resfria
            if (Time.time >= nextSteamPuffTime && !isExternalControlActive)
            {
                nextSteamPuffTime = Time.time + 0.24f;
                StartCoroutine(SpawnOverheatSteamPuffRoutine());
            }

            UpdateOverheatSfxVolume();

            // Ponteiras e nós dorsais piscando em vermelho crítico
            if (!isExternalControlActive)
            {
                float alarm = 0.5f + 0.5f * Mathf.Sin(Time.time * 18f);
                SetTipEmissionColor(Color.Lerp(overheatTipColor * 0.45f, overheatTipColor, alarm), 1.4f + alarm * 1.8f);
            }

            if (overheatRemaining <= 0f)
            {
                isOverheated = false;
                currentHeat = 0f;
                StopOverheatSfx();
                if (!isRetracted && !isExternalControlActive)
                {
                    RestoreArmsToIdle();
                    readyPulseTimer = 0.25f;
                }
                ApplyIdlePressureTipGlow();
            }

            UpdatePressureGaugeVisuals();
            return;
        }

        // Resfriamento passivo após pausa nos ataques
        if (currentHeat > 0f && !isAttacking && !isExternalControlActive && Time.time - lastHeatGainTime >= heatCoolingDelay)
        {
            currentHeat = Mathf.Max(0f, currentHeat - passiveCoolingRate * dt);
            UpdatePressureGaugeVisuals();
            if (readyPulseTimer <= 0f) ApplyIdlePressureTipGlow();
        }

        // Feedback visual na Zona de Sobrepressão (60%-99%) ou pulso de pronto
        if (readyPulseTimer > 0f && !isAttacking && !isExternalControlActive)
        {
            readyPulseTimer = Mathf.Max(0f, readyPulseTimer - dt);
            float pulse = Mathf.Sin((readyPulseTimer / 0.28f) * Mathf.PI);
            SetTipEmissionColor(Color.Lerp(GetPressureIdleTipColor(), chargeTipColor, pulse * 0.65f), 0.55f + pulse * 1.4f);
            if (readyPulseTimer <= 0f) ApplyIdlePressureTipGlow();
        }
        else if (IsInOverpressure && !isAttacking && !isExternalControlActive && !isRetracted)
        {
            float overPulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 9.5f);
            Color hotCol = currentHeat >= 85f
                ? Color.Lerp(chargeTipColor, overheatTipColor, 0.55f * overPulse)
                : chargeTipColor;
            SetTipEmissionColor(hotCol, 1.35f + overPulse * 1.35f);
        }
    }

    private void AddThermalHeat(float amount)
    {
        if (isOverheated || amount <= 0f) return;

        currentHeat = Mathf.Clamp(currentHeat + amount, 0f, 100f);
        lastHeatGainTime = Time.time;
        UpdatePressureGaugeVisuals();

        if (currentHeat >= 100f)
        {
            TriggerOverheatLockout();
        }
    }

    private void TriggerOverheatLockout()
    {
        isOverheated = true;
        overheatRemaining = overheatLockoutDuration;
        currentHeat = 100f;
        comboStep = 0;
        lastBufferedAttackTime = -999f;
        nextSteamPuffTime = Time.time;

        foreach (ArticulatedArmRig rig in armRigs.Values)
        {
            rig.state = ArmMotionState.Overheated;
            rig.upperExtension = 0f;
            rig.forearmExtension = 0f;
        }

        StartOverheatSfx();
        StartCoroutine(SpawnOverheatSteamPuffRoutine());
        UpdatePressureGaugeVisuals();
        Debug.Log("[ExoMorphWeapon] SUPERAQUECIMENTO (100%)! Armas travadas por " + overheatLockoutDuration.ToString("F1") + "s para resfriamento.");
    }

    /// <summary>
    /// Chamado pela Ultimate (Canhão de Convergência): verifica se foi disparada em Sobrepressão (+15% bônus)
    /// e eleva o medidor visual para 100% durante a canalização.
    /// </summary>
    public bool ConsumeHeatForUltimate()
    {
        bool wasInOverpressure = IsInOverpressure;
        isOverheated = false;
        overheatRemaining = 0f;
        StopOverheatSfx();
        currentHeat = 100f;
        UpdatePressureGaugeVisuals();
        return wasInOverpressure;
    }

    /// <summary>
    /// Força o estado de Superaquecimento (100% -> 0%) ao final da Ultimate devido à sobrecarga do Canhão de Convergência.
    /// </summary>
    public void ForceOverheatAfterUltimate()
    {
        TriggerOverheatLockout();
    }

    /// <summary>
    /// Retorna o multiplicador de dano extra (1.20x) caso o inimigo esteja afetado pela Marca de Ruptura Térmica da Cravada.
    /// </summary>
    public float GetThermalMarkDamageMultiplier(GameObject target)
    {
        if (target == null) return 1f;
        if (thermalMarks.TryGetValue(target.GetInstanceID(), out ThermalMarkEntry entry) && entry != null && Time.time < entry.expireTime)
        {
            return 1f + thermalMarkBonusDamage;
        }
        return 1f;
    }

    private void ApplyThermalMark(GameObject target)
    {
        if (target == null) return;
        int id = target.GetInstanceID();
        float expire = Time.time + thermalMarkDuration;

        if (thermalMarks.TryGetValue(id, out ThermalMarkEntry existing) && existing != null)
        {
            existing.expireTime = expire;
            return;
        }

        GameObject ringGO = new GameObject("ExoMorph_ThermalMarkRing");
        LineRenderer lr = ringGO.AddComponent<LineRenderer>();
        lr.positionCount = 24;
        lr.loop = true;
        lr.useWorldSpace = true;
        lr.startWidth = 0.055f;
        lr.endWidth = 0.055f;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        lr.sharedMaterial = GetOrCreateRingLineMat();
        Color markCol = new Color(1.0f, 0.45f, 0.12f, 0.92f);
        lr.startColor = markCol;
        lr.endColor = markCol;

        thermalMarks[id] = new ThermalMarkEntry
        {
            target = target,
            expireTime = expire,
            ringObject = ringGO,
            ringLine = lr
        };
    }

    private void UpdateThermalMarks()
    {
        if (thermalMarks.Count == 0) return;

        expiredMarkKeys.Clear();
        float t = Time.time;

        foreach (KeyValuePair<int, ThermalMarkEntry> kvp in thermalMarks)
        {
            ThermalMarkEntry entry = kvp.Value;
            if (entry == null || entry.target == null || !entry.target.activeInHierarchy || t >= entry.expireTime)
            {
                expiredMarkKeys.Add(kvp.Key);
                continue;
            }

            if (entry.ringLine != null)
            {
                Vector3 center = entry.target.transform.position + Vector3.up * 0.16f;
                float radius = 0.62f + Mathf.Sin(t * 7f) * 0.05f;
                int count = entry.ringLine.positionCount;
                for (int i = 0; i < count; i++)
                {
                    float a = (i / (float)count) * Mathf.PI * 2f + t * 3.5f;
                    entry.ringLine.SetPosition(i, center + new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius));
                }

                float remaining = entry.expireTime - t;
                float alpha = remaining < 0.5f ? Mathf.Clamp01(remaining / 0.5f) : 0.92f;
                Color c = Color.Lerp(chargeTipColor, overheatTipColor, 0.35f + 0.35f * Mathf.Sin(t * 10f));
                c.a = alpha;
                entry.ringLine.startColor = c;
                entry.ringLine.endColor = c;
            }
        }

        for (int i = 0; i < expiredMarkKeys.Count; i++)
        {
            int key = expiredMarkKeys[i];
            if (thermalMarks.TryGetValue(key, out ThermalMarkEntry e) && e != null && e.ringObject != null)
            {
                Destroy(e.ringObject);
            }
            thermalMarks.Remove(key);
        }
    }

    // ========================================================================
    // HUD Limpa de Pressão Térmica & Cooldown do BD (Rodapé Central)
    // ========================================================================

    private void EnsureThermalHUD()
    {
        if (thermalHudCanvas != null) return;

        GameObject canvasGO = new GameObject("ExoMorph_ThermalHUD");
        DontDestroyOnLoad(canvasGO);
        thermalHudCanvas = canvasGO.AddComponent<Canvas>();
        thermalHudCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        thermalHudCanvas.sortingOrder = 20;

        CanvasScaler scaler = canvasGO.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        // Painel compacto no rodapé central (290x56 px)
        thermalHudPanel = new GameObject("ThermalPanel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        thermalHudPanel.transform.SetParent(canvasGO.transform, false);
        RectTransform panelRt = thermalHudPanel.GetComponent<RectTransform>();
        panelRt.anchorMin = new Vector2(0.5f, 0f);
        panelRt.anchorMax = new Vector2(0.5f, 0f);
        panelRt.pivot = new Vector2(0.5f, 0f);
        panelRt.anchoredPosition = new Vector2(0f, 34f);
        panelRt.sizeDelta = new Vector2(296f, 58f);
        Image panelBg = thermalHudPanel.GetComponent<Image>();
        panelBg.color = new Color(0.05f, 0.06f, 0.11f, 0.86f);
        panelBg.raycastTarget = false;

        // Trilha superior: Barra de Pressão Térmica (0% -> 100%)
        GameObject trackGO = new GameObject("HeatTrack", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        trackGO.transform.SetParent(thermalHudPanel.transform, false);
        RectTransform trackRt = trackGO.GetComponent<RectTransform>();
        trackRt.anchorMin = new Vector2(0f, 1f);
        trackRt.anchorMax = new Vector2(1f, 1f);
        trackRt.pivot = new Vector2(0.5f, 1f);
        trackRt.offsetMin = new Vector2(6f, -30f);
        trackRt.offsetMax = new Vector2(-6f, -6f);
        Image trackBg = trackGO.GetComponent<Image>();
        trackBg.color = new Color(0.11f, 0.13f, 0.20f, 0.95f);
        trackBg.raycastTarget = false;

        // Destaque sutil da Zona de Sobrepressão (60% -> 100%) dentro da trilha
        GameObject zoneGO = new GameObject("OverpressureZone", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        zoneGO.transform.SetParent(trackGO.transform, false);
        RectTransform zoneRt = zoneGO.GetComponent<RectTransform>();
        zoneRt.anchorMin = new Vector2(overpressureThreshold / 100f, 0f);
        zoneRt.anchorMax = new Vector2(1f, 1f);
        zoneRt.offsetMin = Vector2.zero;
        zoneRt.offsetMax = Vector2.zero;
        heatSweetSpotOverlay = zoneGO.GetComponent<Image>();
        heatSweetSpotOverlay.color = new Color(1.0f, 0.62f, 0.10f, 0.18f);
        heatSweetSpotOverlay.raycastTarget = false;

        // Preenchimento vivo da Pressão Térmica
        GameObject fillGO = new GameObject("HeatFill", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        fillGO.transform.SetParent(trackGO.transform, false);
        RectTransform fillRt = fillGO.GetComponent<RectTransform>();
        fillRt.anchorMin = Vector2.zero;
        fillRt.anchorMax = new Vector2(0f, 1f);
        fillRt.offsetMin = new Vector2(2f, 2f);
        fillRt.offsetMax = new Vector2(-2f, -2f);
        heatFillImage = fillGO.GetComponent<Image>();
        heatFillImage.color = new Color(0.16f, 0.86f, 1.0f, 0.95f);
        heatFillImage.raycastTarget = false;

        // Linha vertical dourada marcando exatamente o início da Sobrepressão (60%)
        GameObject tickGO = new GameObject("ThresholdTick", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        tickGO.transform.SetParent(trackGO.transform, false);
        RectTransform tickRt = tickGO.GetComponent<RectTransform>();
        float normThresh = overpressureThreshold / 100f;
        tickRt.anchorMin = new Vector2(normThresh, 0f);
        tickRt.anchorMax = new Vector2(normThresh, 1f);
        tickRt.sizeDelta = new Vector2(3f, 2f);
        tickRt.anchoredPosition = Vector2.zero;
        Image tickImg = tickGO.GetComponent<Image>();
        tickImg.color = new Color(1.0f, 0.85f, 0.25f, 0.95f);
        tickImg.raycastTarget = false;

        // Texto de status da Pressão
        GameObject heatLblGO = new GameObject("HeatLabel", typeof(RectTransform));
        heatLblGO.transform.SetParent(trackGO.transform, false);
        RectTransform heatLblRt = heatLblGO.GetComponent<RectTransform>();
        heatLblRt.anchorMin = Vector2.zero;
        heatLblRt.anchorMax = Vector2.one;
        heatLblRt.offsetMin = Vector2.zero;
        heatLblRt.offsetMax = Vector2.zero;
        heatStatusText = heatLblGO.AddComponent<TextMeshProUGUI>();
        heatStatusText.fontSize = 13f;
        heatStatusText.fontStyle = FontStyles.Bold;
        heatStatusText.alignment = TextAlignmentOptions.Center;
        heatStatusText.color = Color.white;
        heatStatusText.raycastTarget = false;
        heatStatusText.textWrappingMode = TextWrappingModes.NoWrap;
        TMP_FontAsset hudFont = Resources.Load<TMP_FontAsset>("Fonts & Materials/Oswald Bold SDF");
        if (hudFont != null) heatStatusText.font = hudFont;

        // Trilha inferior: Status da Skill Botão Direito (Cravada / Expurgo Térmico)
        GameObject rmbTrackGO = new GameObject("RmbTrack", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        rmbTrackGO.transform.SetParent(thermalHudPanel.transform, false);
        RectTransform rmbTrackRt = rmbTrackGO.GetComponent<RectTransform>();
        rmbTrackRt.anchorMin = new Vector2(0f, 0f);
        rmbTrackRt.anchorMax = new Vector2(1f, 0f);
        rmbTrackRt.pivot = new Vector2(0.5f, 0f);
        rmbTrackRt.offsetMin = new Vector2(6f, 6f);
        rmbTrackRt.offsetMax = new Vector2(-6f, 24f);
        Image rmbBg = rmbTrackGO.GetComponent<Image>();
        rmbBg.color = new Color(0.09f, 0.11f, 0.16f, 0.95f);
        rmbBg.raycastTarget = false;

        GameObject rmbFillGO = new GameObject("RmbFill", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        rmbFillGO.transform.SetParent(rmbTrackGO.transform, false);
        RectTransform rmbFillRt = rmbFillGO.GetComponent<RectTransform>();
        rmbFillRt.anchorMin = Vector2.zero;
        rmbFillRt.anchorMax = Vector2.one;
        rmbFillRt.offsetMin = new Vector2(2f, 2f);
        rmbFillRt.offsetMax = new Vector2(-2f, -2f);
        rmbFillImage = rmbFillGO.GetComponent<Image>();
        rmbFillImage.color = new Color(0.16f, 0.82f, 0.96f, 0.85f);
        rmbFillImage.raycastTarget = false;

        GameObject rmbLblGO = new GameObject("RmbLabel", typeof(RectTransform));
        rmbLblGO.transform.SetParent(rmbTrackGO.transform, false);
        RectTransform rmbLblRt = rmbLblGO.GetComponent<RectTransform>();
        rmbLblRt.anchorMin = Vector2.zero;
        rmbLblRt.anchorMax = Vector2.one;
        rmbLblRt.offsetMin = Vector2.zero;
        rmbLblRt.offsetMax = Vector2.zero;
        rmbStatusText = rmbLblGO.AddComponent<TextMeshProUGUI>();
        rmbStatusText.fontSize = 11.5f;
        rmbStatusText.fontStyle = FontStyles.Bold;
        rmbStatusText.alignment = TextAlignmentOptions.Center;
        rmbStatusText.color = Color.white;
        rmbStatusText.raycastTarget = false;
        rmbStatusText.textWrappingMode = TextWrappingModes.NoWrap;
        if (hudFont != null) rmbStatusText.font = hudFont;
    }

    private void UpdateThermalHUD()
    {
        EnsureThermalHUD();
        if (thermalHudCanvas == null) return;

        bool shouldShow = isEquipped && !isRetracted && !AimSettings.IsGameplayUIOpen()
                       && (playerHealth == null || !playerHealth.isDead);
        if (thermalHudCanvas.gameObject.activeSelf != shouldShow)
            thermalHudCanvas.gameObject.SetActive(shouldShow);
        if (!shouldShow) return;

        float heat01 = Mathf.Clamp01(currentHeat / 100f);
        if (heatFillImage != null)
        {
            heatFillImage.rectTransform.anchorMax = new Vector2(heat01, 1f);
            if (isOverheated)
            {
                float blink = 0.5f + 0.5f * Mathf.Sin(Time.time * 18f);
                heatFillImage.color = Color.Lerp(new Color(0.85f, 0.14f, 0.08f, 0.95f), new Color(1.0f, 0.42f, 0.12f, 0.98f), blink);
            }
            else if (IsInOverpressure)
            {
                float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 9f);
                heatFillImage.color = Color.Lerp(new Color(1.0f, 0.62f, 0.10f, 0.95f), new Color(1.0f, 0.84f, 0.25f, 0.98f), pulse);
            }
            else
            {
                heatFillImage.color = new Color(0.16f, 0.86f, 1.0f, 0.92f);
            }
        }

        if (heatStatusText != null)
        {
            if (isOverheated)
                heatStatusText.text = $"SUPERAQUECIDO ({overheatRemaining:F1}s)";
            else if (IsInOverpressure)
                heatStatusText.text = $"SOBREPRESSÃO {Mathf.RoundToInt(currentHeat)}% (+20% DANO)";
            else
                heatStatusText.text = $"PRESSÃO TÉRMICA {Mathf.RoundToInt(currentHeat)}%";
        }

        bool onCd = hydraulicCooldownRemaining > 0.01f;
        if (rmbFillImage != null)
        {
            float fill01 = onCd ? (1f - HydraulicCooldownNormalized) : 1f;
            rmbFillImage.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(fill01), 1f);

            if (isOverheated)
                rmbFillImage.color = new Color(0.50f, 0.14f, 0.12f, 0.78f);
            else if (onCd)
                rmbFillImage.color = new Color(0.32f, 0.36f, 0.46f, 0.82f);
            else if (IsInOverpressure)
                rmbFillImage.color = new Color(1.0f, 0.60f, 0.10f, 0.96f);
            else
                rmbFillImage.color = new Color(0.14f, 0.72f, 0.90f, 0.86f);
        }

        if (rmbStatusText != null)
        {
            if (isOverheated)
                rmbStatusText.text = "BD: BLOQUEADO (RESFRIANDO)";
            else if (onCd)
                rmbStatusText.text = $"BD: CRAVADA {hydraulicCooldownRemaining:F1}s";
            else if (IsInOverpressure)
                rmbStatusText.text = "BD: EXPURGO TÉRMICO PRONTO!";
            else
                rmbStatusText.text = "BD: CRAVADA + MARCA TÉRMICA";
        }
    }

    // ========================================================================
    // Equipamento e Encaixe nas Costas
    // ========================================================================

    public void EquipOnPlayer()
    {
        weaponManager = GetComponentInParent<Player_WeaponManager>() ?? FindFirstObjectByType<Player_WeaponManager>();
        if (weaponManager == null) return;

        playerTransform = weaponManager.transform;
        lastPlayerWorldPos = playerTransform.position;
        lastPlayerYaw = playerTransform.eulerAngles.y;
        smoothedMoveSpeed01 = 0f;
        smoothedTurnRate = 0f;

        playerAttributes = playerTransform.GetComponent<PlayerAttributesOffensive>() ?? playerTransform.GetComponentInChildren<PlayerAttributesOffensive>();
        playerHealth = playerTransform.GetComponent<PlayerHealth>() ?? playerTransform.GetComponentInChildren<PlayerHealth>();
        playerMovement = playerTransform.GetComponent<PlayerM>() ?? playerTransform.GetComponentInChildren<PlayerM>();
        playerUltimate = playerTransform.GetComponent<PlayerUltimate>() ?? playerTransform.GetComponentInChildren<PlayerUltimate>();
        playerRb = playerTransform.GetComponent<Rigidbody>();
        dashRef = playerTransform.GetComponent<DashM>() ?? playerTransform.GetComponentInChildren<DashM>();
        tier4Manager = playerTransform.GetComponent<Tier4EffectManager>() ?? playerTransform.GetComponentInChildren<Tier4EffectManager>();

        backSpineAnchor = FindActiveSpineAnchor(playerTransform);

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
        isRetracted = false;
        isAttacking = false;
        isExternalControlActive = false;
        comboStep = 0;
        currentHeat = 0f;
        isOverheated = false;
        overheatRemaining = 0f;

        ResolveCombatAudioClips();
        EnsureCombatAudioSources();
        EnsureThermalHUD();
        SnapToBackAnchor();
        RestoreArmsToIdle();
        UpdatePressureGaugeVisuals();
        ApplyIdlePressureTipGlow();
    }

    public void SetRetracted(bool retracted, bool immediate = false)
    {
        if (isRetracted == retracted && !immediate) return;

        isRetracted = retracted;
        lastBufferedAttackTime = -999f;

        if (!immediate && isEquipped)
        {
            PlayRetractSfx(retracted);
        }

        if (retracted)
        {
            StopAllCoroutines();
            ReleaseMovementBrake();
            isAttacking = false;
            isExternalControlActive = false;
            comboStep = 0;
            backpackRecoilTarget = 0f;
            backpackRecoilZTarget = 0f;

            foreach (ArticulatedArmRig rig in armRigs.Values)
            {
                rig.state = ArmMotionState.Retracted;
                rig.upperExtension = 0f;
                rig.forearmExtension = 0f;
                rig.convergenceFactor = 0f;
                rig.convergenceForward = 0f;

                if (immediate)
                {
                    GetRetractedAngles(rig.isUpper, rig.sideSign, out rig.currentShoulderEuler, out rig.currentElbowEuler, out rig.currentWristEuler);
                    rig.currentUpperSlideZ = -0.10f;
                    rig.currentForearmSlideZ = -0.10f;
                    rig.currentJawAngle = 0f;
                    rig.currentArmScale = 0.62f;
                    rig.wristSpinAngle = 0f;
                    rig.flashAlpha = 0f;
                    ApplyRigPose(rig, thrustFlashColor);
                }
            }

            SetTipEmissionColor(normalTipColor * 0.55f, 0.12f);
        }
        else
        {
            if (isOverheated)
            {
                foreach (ArticulatedArmRig rig in armRigs.Values) rig.state = ArmMotionState.Overheated;
            }
            else
            {
                RestoreArmsToIdle();
                readyPulseTimer = immediate ? 0f : 0.24f;
            }

            if (immediate)
            {
                foreach (ArticulatedArmRig rig in armRigs.Values)
                {
                    GetIdleAngles(rig.isUpper, rig.sideSign, out rig.currentShoulderEuler, out rig.currentElbowEuler, out rig.currentWristEuler, out rig.currentJawAngle);
                    rig.currentUpperSlideZ = 0f;
                    rig.currentForearmSlideZ = 0f;
                    rig.currentArmScale = 1f;
                    rig.wristSpinAngle = 0f;
                    rig.flashAlpha = 0f;
                    ApplyRigPose(rig, thrustFlashColor);
                }
            }

            ApplyIdlePressureTipGlow();
        }
    }

    private void ApplyMovementBrake(float speedMult)
    {
        if (playerMovement != null)
        {
            playerMovement.SetPlasmaFiring(true, speedMult);
        }
    }

    private void ReleaseMovementBrake()
    {
        if (playerMovement != null)
        {
            playerMovement.SetPlasmaFiring(false);
        }
    }

    private void UpdatePlayerMovementTracker()
    {
        if (playerTransform == null || Time.deltaTime <= 0.0001f) return;

        float dt = Time.deltaTime;
        Vector3 delta = playerTransform.position - lastPlayerWorldPos;
        delta.y = 0f;
        float speed = delta.magnitude / dt;
        lastPlayerWorldPos = playerTransform.position;

        float targetNorm = Mathf.Clamp01(speed / 5.5f);
        smoothedMoveSpeed01 = Mathf.Lerp(smoothedMoveSpeed01, targetNorm, 1f - Mathf.Exp(-9f * dt));

        if (smoothedMoveSpeed01 > 0.02f)
        {
            strideCyclePhase += dt * Mathf.Lerp(5.5f, 11.5f, smoothedMoveSpeed01);
        }

        float currentYaw = playerTransform.eulerAngles.y;
        float deltaYaw = Mathf.DeltaAngle(lastPlayerYaw, currentYaw);
        lastPlayerYaw = currentYaw;
        float turnNorm = Mathf.Clamp((deltaYaw / dt) / 260f, -1f, 1f);
        smoothedTurnRate = Mathf.Lerp(smoothedTurnRate, turnNorm, 1f - Mathf.Exp(-10f * dt));
    }

    private Transform FindActiveSpineAnchor(Transform root)
    {
        if (root == null) return null;

        Animator[] animators = root.GetComponentsInChildren<Animator>(false);
        for (int i = 0; i < animators.Length; i++)
        {
            Animator anim = animators[i];
            if (anim == null || !anim.gameObject.activeInHierarchy || !anim.isHuman) continue;
            Transform bone = anim.GetBoneTransform(HumanBodyBones.UpperChest)
                          ?? anim.GetBoneTransform(HumanBodyBones.Chest)
                          ?? anim.GetBoneTransform(HumanBodyBones.Spine);
            if (bone != null && bone.gameObject.activeInHierarchy)
            {
                return bone;
            }
        }

        return FindActiveChildRecursive(root, "mixamorig:Spine2")
            ?? FindActiveChildRecursive(root, "Spine2")
            ?? FindActiveChildRecursive(root, "mixamorig:Spine1")
            ?? root;
    }

    private void SnapToBackAnchor()
    {
        if (playerTransform == null) return;

        if (backSpineAnchor == null || !backSpineAnchor.gameObject.activeInHierarchy)
        {
            backSpineAnchor = FindActiveSpineAnchor(playerTransform);
        }

        if (transform.parent != playerTransform)
        {
            transform.SetParent(playerTransform, true);
        }

        Quaternion mountRot = playerTransform.rotation * Quaternion.Euler(backMountRotation);
        Vector3 anchorWorldPos = (followSpinePosition && backSpineAnchor != null && backSpineAnchor != playerTransform)
            ? backSpineAnchor.position
            : playerTransform.position + Vector3.up * 1.25f;

        transform.position = anchorWorldPos + (mountRot * backMountPosition);
        transform.rotation = mountRot;

        ApplyCompensatedScale(playerTransform, equippedWorldScale);
    }

    private void ApplyCompensatedScale(Transform parentAnchor, Vector3 desiredWorldScale)
    {
        Vector3 pLossy = parentAnchor.lossyScale;
        float sx = Mathf.Abs(pLossy.x) > 0.0001f ? desiredWorldScale.x / pLossy.x : desiredWorldScale.x;
        float sy = Mathf.Abs(pLossy.y) > 0.0001f ? desiredWorldScale.y / pLossy.y : desiredWorldScale.y;
        float sz = Mathf.Abs(pLossy.z) > 0.0001f ? desiredWorldScale.z / pLossy.z : desiredWorldScale.z;
        transform.localScale = new Vector3(sx, sy, sz);
    }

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
    // Ataque Base: Combo de 3 Golpes Frontais Estreitos
    // ========================================================================

    private float GetAttackSpeedMultiplier()
    {
        if (playerAttributes == null) return 1f;
        return Mathf.Clamp(playerAttributes.attackSpeedMelee, 0.55f, 3.0f);
    }

    private void ComputeTelescopicExtensionsForRange(float targetHitboxRange, out float upperExt, out float forearmExt)
    {
        float backOffset = Mathf.Abs(backMountPosition.z);
        float totalRequiredExtension = Mathf.Max(0.45f, (targetHitboxRange + backOffset) - BaseStraightArmLength);
        upperExt = totalRequiredExtension * 0.38f;
        forearmExt = totalRequiredExtension * 0.62f;
    }

    private IEnumerator ExecuteComboStepRoutine()
    {
        isAttacking = true;
        OrientPlayerTowardsAim();

        comboStep = (comboStep % 3) + 1;
        lastComboTime = Time.time;

        float speedMult = GetAttackSpeedMultiplier();
        float pressureDmgMult = IsInOverpressure ? overpressureComboDamageMult : 1f;

        if (comboStep == 1)
        {
            yield return StartCoroutine(PerformSingleThrust(
                new ExoArmId[] { ExoArmId.UpperRight },
                Mathf.RoundToInt(GetComboDamage(0) * pressureDmgMult),
                lightThrustRange,
                lightKnockback,
                lightStepDuration / speedMult,
                recoilPitch: 8f,
                swingHeat: lightSwingHeatCost,
                hitBonusHeat: lightHitExtraHeat,
                comboIndex: 0));
        }
        else if (comboStep == 2)
        {
            yield return StartCoroutine(PerformSingleThrust(
                new ExoArmId[] { ExoArmId.UpperLeft },
                Mathf.RoundToInt(GetComboDamage(1) * pressureDmgMult),
                lightThrustRange,
                lightKnockback,
                lightStepDuration / speedMult,
                recoilPitch: 8f,
                swingHeat: lightSwingHeatCost,
                hitBonusHeat: lightHitExtraHeat,
                comboIndex: 1));
        }
        else
        {
            yield return StartCoroutine(PerformSingleThrust(
                new ExoArmId[] { ExoArmId.LowerRight, ExoArmId.LowerLeft },
                Mathf.RoundToInt(GetComboDamage(2) * pressureDmgMult),
                finisherThrustRange,
                finisherKnockback,
                finisherStepDuration / speedMult,
                recoilPitch: 13f,
                swingHeat: finisherSwingHeatCost,
                hitBonusHeat: finisherHitExtraHeat,
                comboIndex: 2));
            comboStep = 0;

            if (postFinisherPause > 0.01f && !isOverheated)
            {
                yield return new WaitForSeconds(postFinisherPause / speedMult);
            }
        }

        ReleaseMovementBrake();
        lastComboTime = Time.time;
        isAttacking = false;
    }

    private int GetComboDamage(int index)
    {
        if (comboDamages == null || comboDamages.Length == 0) return 22;
        return comboDamages[Mathf.Clamp(index, 0, comboDamages.Length - 1)];
    }

    private IEnumerator PerformSingleThrust(
        ExoArmId[] activeArms,
        int baseDamage,
        float range,
        float knockback,
        float duration,
        float recoilPitch,
        float swingHeat,
        float hitBonusHeat,
        int comboIndex)
    {
        float windupTime = duration * 0.26f;
        float strikeTime = duration * 0.36f;
        float recoverTime = duration * 0.38f;

        HashSet<ExoArmId> activeSet = new HashSet<ExoArmId>(activeArms);
        bool inOverpressure = IsInOverpressure;
        Color activeFlash = inOverpressure ? chargeTipColor : thrustFlashColor;

        // Fase 1: Antecipação — braço(s) ativo(s) recuam e freio tático de movimento entra em ação
        backpackRecoilTarget = -recoilPitch * 0.65f;
        backpackRecoilZTarget = -0.04f;
        foreach (ExoArmId id in armRigs.Keys)
        {
            if (activeSet.Contains(id))
                SetArmMotion(id, ArmMotionState.Windup, 0f, 0f, windupTime);
            else
                SetArmMotion(id, ArmMotionState.Brace, 0f, 0f, windupTime);
        }
        SetTipEmissionColor(Color.Lerp(normalTipColor, activeFlash, 0.75f), inOverpressure ? 2.2f : 1.5f);

        float tWind = 0f;
        while (tWind < windupTime)
        {
            tWind += Time.deltaTime;
            ApplyMovementBrake(comboMoveSpeedMultiplier);
            yield return null;
        }

        // Fase 2: Disparo telescópico até o alcance exato da hitbox
        OrientPlayerTowardsAim();
        ComputeTelescopicExtensionsForRange(range, out float upperExt, out float forearmExt);

        backpackRecoilTarget = recoilPitch;
        backpackRecoilZTarget = 0.06f;
        foreach (ExoArmId arm in activeArms)
        {
            SetArmMotion(arm, ArmMotionState.Thrust, upperExt, forearmExt, strikeTime);
        }
        SetTipEmissionColor(activeFlash, inOverpressure ? 3.0f : 2.3f);
        PlayComboSwingSfx(comboIndex, inOverpressure);

        int hitCount = PerformNarrowPierceHit(range, pierceWidth, pierceHeight, baseDamage, knockback, alignToCenter: false, applyOverpressureSlow: false, applyThermalMark: false, heavyImpact: comboIndex >= 2);
        AddThermalHeat(swingHeat + (hitCount > 0 ? hitBonusHeat : 0f));

        float tStrike = 0f;
        while (tStrike < strikeTime)
        {
            tStrike += Time.deltaTime;
            ApplyMovementBrake(comboMoveSpeedMultiplier);
            yield return null;
        }

        // Fase 3: Retração fluida (se superaqueceu nesse golpe, já assume a pose Overheated!)
        ReleaseMovementBrake();
        backpackRecoilTarget = 0f;
        backpackRecoilZTarget = 0f;
        if (!isOverheated)
        {
            ApplyIdlePressureTipGlow();
            RestoreArmsToIdle();
        }
        yield return new WaitForSeconds(recoverTime);
    }

    private Color GetPressureIdleTipColor()
    {
        if (isOverheated) return overheatTipColor;
        if (currentHeat <= 1f) return normalTipColor;
        float ratio = Mathf.Clamp01(currentHeat / overpressureThreshold);
        return Color.Lerp(normalTipColor, chargeTipColor, ratio * 0.90f);
    }

    private void ApplyIdlePressureTipGlow()
    {
        if (isRetracted)
        {
            SetTipEmissionColor(normalTipColor * 0.55f, 0.12f);
            return;
        }
        if (isOverheated)
        {
            SetTipEmissionColor(overheatTipColor, 2.2f);
            return;
        }
        float ratio = Mathf.Clamp01(currentHeat / 100f);
        SetTipEmissionColor(GetPressureIdleTipColor(), Mathf.Lerp(0.45f, 1.75f, ratio));
    }

    private void UpdatePressureGaugeVisuals()
    {
        if (pressureNodeRenderers.Count == 0) return;
        if (pressureNodePropBlock == null) pressureNodePropBlock = new MaterialPropertyBlock();

        // Os 3 nós dorsais representam 30%, 60% (Sobrepressão!) e 85%+ (Crítico)
        float[] thresholds = new float[] { 25f, overpressureThreshold, 85f };
        for (int i = 0; i < pressureNodeRenderers.Count; i++)
        {
            Renderer r = pressureNodeRenderers[i];
            if (r == null) continue;

            bool lit = isOverheated || currentHeat >= thresholds[Mathf.Min(i, thresholds.Length - 1)];
            Color baseCol;
            Color emCol;

            if (isOverheated)
            {
                baseCol = overheatTipColor;
                emCol = overheatTipColor * 3.2f;
            }
            else if (lit && IsInOverpressure)
            {
                baseCol = new Color(1.0f, 0.65f, 0.10f, 1f);
                emCol = new Color(3.2f, 1.75f, 0.22f, 1f);
            }
            else if (lit)
            {
                baseCol = new Color(0.22f, 0.92f, 1.0f, 1f);
                emCol = new Color(0.55f, 2.2f, 2.5f, 1f);
            }
            else
            {
                baseCol = new Color(0.12f, 0.12f, 0.18f, 1f);
                emCol = Color.black;
            }

            r.GetPropertyBlock(pressureNodePropBlock);
            pressureNodePropBlock.SetColor("_BaseColor", baseCol);
            pressureNodePropBlock.SetColor("_Color", baseCol);
            pressureNodePropBlock.SetColor("_EmissionColor", emCol);
            r.SetPropertyBlock(pressureNodePropBlock);
        }
    }

    // ========================================================================
    // Skill Única: Cravada Hidráulica & Expurgo Térmico (Botão Direito)
    // ========================================================================

    private IEnumerator ExecuteHydraulicThrustRoutine()
    {
        isAttacking = true;

        // Válvula de escape ativa: consome toda a Pressão Térmica acumulada (esfria para 0% evitando Superaquecimento!)
        bool isOverpressured = IsInOverpressure;
        currentHeat = 0f;
        UpdatePressureGaugeVisuals();

        hydraulicCooldownRemaining = hydraulicCooldown;
        OrientPlayerTowardsAim();

        float effectiveRange = isOverpressured ? (hydraulicRange + overpressureExtraRange) : hydraulicRange;
        float chargeTime = isOverpressured ? hydraulicChargeDuration * 1.12f : hydraulicChargeDuration;

        // Fase 1: Pressurização firme (reduz velocidade para plantar os pés antes da cravada)
        backpackRecoilTarget = isOverpressured ? -15f : -12f;
        backpackRecoilZTarget = -0.07f;
        SetTipEmissionColor(chargeTipColor, isOverpressured ? 3.2f : 2.4f);
        foreach (ExoArmId id in armRigs.Keys)
        {
            SetArmMotion(id, ArmMotionState.HydraulicCharge, 0f, 0f, chargeTime);
        }

        float chargeElapsed = 0f;
        while (chargeElapsed < chargeTime)
        {
            chargeElapsed += Time.deltaTime;
            OrientPlayerTowardsAim();
            ApplyMovementBrake(0.45f);
            yield return null;
        }

        // Fase 2: Micro-avanço hidráulico + Espeto Magnético + Marca de Ruptura Térmica
        OrientPlayerTowardsAim();
        PerformSafeMicroLunge(hydraulicMicroLungeDistance);
        ComputeTelescopicExtensionsForRange(effectiveRange, out float upperExt, out float forearmExt);

        backpackRecoilTarget = isOverpressured ? 19f : 16f;
        backpackRecoilZTarget = 0.09f;
        foreach (ExoArmId id in armRigs.Keys)
        {
            SetArmMotion(id, ArmMotionState.HydraulicThrust, upperExt, forearmExt, hydraulicThrustDuration);
        }
        SetTipEmissionColor(Color.Lerp(chargeTipColor, Color.white, isOverpressured ? 0.65f : 0.40f), isOverpressured ? 3.8f : 2.8f);
        PlaySkillQuadSfx(isOverpressured);

        float firstKnockback = isOverpressured ? hydraulicKnockback * 0.35f : hydraulicKnockback;
        int hitCount = PerformNarrowPierceHit(effectiveRange, hydraulicWidth, pierceHeight, hydraulicDamage, firstKnockback, alignToCenter: true, applyOverpressureSlow: isOverpressured, applyThermalMark: true, heavyImpact: true);

        if (isOverpressured)
        {
            // Expurgo Térmico: libera onda de choque de vapor pressurizado ao longo dos 4.5m!
            yield return new WaitForSeconds(0.15f);

            PlayThermalVentSfx();

            Vector3 fwd = playerTransform != null ? playerTransform.forward : transform.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
            fwd.Normalize();
            Vector3 detOrigin = (playerTransform != null ? playerTransform.position : transform.position) + Vector3.up * 0.95f;
            StartCoroutine(SpawnOverpressureShockwaveVfx(detOrigin, fwd, effectiveRange));

            int detHits = PerformNarrowPierceHit(effectiveRange + 0.30f, hydraulicWidth * 1.30f, pierceHeight, thermalVentBonusDamage, hydraulicKnockback * 1.05f, alignToCenter: false, applyOverpressureSlow: true, applyThermalMark: true, heavyImpact: true);

            if (hitCount > 0 || detHits > 0)
            {
                hydraulicCooldownRemaining = Mathf.Max(0.5f, hydraulicCooldownRemaining - thermalVentCooldownRefund);
                if (playerUltimate != null)
                {
                    playerUltimate.ReduceCooldown(thermalVentUltCooldownBonus);
                }
            }

            yield return new WaitForSeconds(Mathf.Max(0.05f, hydraulicThrustDuration - 0.15f));
        }
        else
        {
            yield return new WaitForSeconds(hydraulicThrustDuration);
        }

        // Fase 3: Retorno limpo (calor já zerado pelo Expurgo!)
        ReleaseMovementBrake();
        backpackRecoilTarget = 0f;
        backpackRecoilZTarget = 0f;
        ApplyIdlePressureTipGlow();
        RestoreArmsToIdle();

        yield return new WaitForSeconds(hydraulicRecoveryDuration);
        isAttacking = false;
    }

    private void PerformSafeMicroLunge(float maxDistance)
    {
        if (playerTransform == null || maxDistance <= 0.01f) return;

        Vector3 forward = playerTransform.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.001f) return;
        forward.Normalize();

        Vector3 origin = playerTransform.position + Vector3.up * 0.8f;
        float safeDist = maxDistance;
        if (Physics.SphereCast(origin, 0.35f, forward, out RaycastHit hit, maxDistance + 0.25f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (!hit.transform.IsChildOf(playerTransform))
            {
                safeDist = Mathf.Max(0f, hit.distance - 0.25f);
            }
        }

        if (safeDist > 0.02f)
        {
            Vector3 targetPos = playerTransform.position + forward * safeDist;
            if (playerRb != null && !playerRb.isKinematic)
                playerRb.MovePosition(targetPos);
            else
                playerTransform.position = targetPos;
        }
    }

    private IEnumerator SpawnOverpressureShockwaveVfx(Vector3 origin, Vector3 forward, float range)
    {
        GameObject root = new GameObject("ExoMorph_ThermalVentBurst");
        activeTempVfx.Add(root);

        Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
        if (right.sqrMagnitude < 0.001f) right = Vector3.right;
        Vector3 up = Vector3.up;

        Material ringMat = GetOrCreateRingLineMat();
        LineRenderer[] rings = new LineRenderer[4];
        for (int i = 0; i < rings.Length; i++)
        {
            GameObject rObj = new GameObject($"ThermalVentRing_{i}");
            rObj.transform.SetParent(root.transform, false);
            LineRenderer lr = rObj.AddComponent<LineRenderer>();
            lr.positionCount = 24;
            lr.loop = true;
            lr.useWorldSpace = true;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.sharedMaterial = ringMat;
            rings[i] = lr;
        }

        float dur = 0.30f;
        float elapsed = 0f;
        while (elapsed < dur)
        {
            elapsed += Time.deltaTime;
            float u = Mathf.Clamp01(elapsed / dur);

            for (int r = 0; r < rings.Length; r++)
            {
                LineRenderer lr = rings[r];
                if (lr == null) continue;

                float frac = (r + 1f) / rings.Length;
                float dist = Mathf.Lerp(0.4f + r * 0.55f, range * frac, u);
                Vector3 center = origin + forward * dist;
                float radius = Mathf.Lerp(0.16f, 0.88f, 1f - Mathf.Pow(1f - u, 2f));

                for (int k = 0; k < lr.positionCount; k++)
                {
                    float a = (k / (float)lr.positionCount) * Mathf.PI * 2f;
                    lr.SetPosition(k, center + (right * Mathf.Cos(a) + up * Mathf.Sin(a)) * radius);
                }

                lr.startWidth = lr.endWidth = Mathf.Lerp(0.11f, 0.015f, u);
                Color col = Color.Lerp(chargeTipColor, thrustFlashColor, u * 0.45f);
                col.a = (1f - u) * 0.94f;
                lr.startColor = col;
                lr.endColor = col;
            }

            yield return null;
        }

        activeTempVfx.Remove(root);
        if (root != null) Destroy(root);
    }

    private IEnumerator SpawnOverheatSteamPuffRoutine()
    {
        if (backpackAssembly == null) yield break;

        GameObject puff = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        puff.name = "ExoMorph_OverheatSteam";
        activeTempVfx.Add(puff);

        Collider col = puff.GetComponent<Collider>();
        if (col != null) Destroy(col);

        Vector3 startPos = backpackAssembly.position + Vector3.up * 0.14f + Random.insideUnitSphere * 0.10f;
        Vector3 driftVel = Vector3.up * 1.45f - transform.forward * 0.85f + transform.right * Random.Range(-0.55f, 0.55f);
        puff.transform.position = startPos;
        puff.transform.localScale = Vector3.one * 0.10f;

        MeshRenderer mr = puff.GetComponent<MeshRenderer>();
        if (mr != null)
        {
            mr.sharedMaterial = GetOrCreateThrustFlashMat();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        MaterialPropertyBlock mpb = new MaterialPropertyBlock();
        float dur = 0.42f;
        float elapsed = 0f;
        while (elapsed < dur && puff != null)
        {
            elapsed += Time.deltaTime;
            float u = Mathf.Clamp01(elapsed / dur);
            puff.transform.position = startPos + driftVel * elapsed;
            puff.transform.localScale = Vector3.one * Mathf.Lerp(0.10f, 0.34f, u);
            if (mr != null)
            {
                Color c = Color.Lerp(overheatTipColor, new Color(0.85f, 0.65f, 0.55f, 1f), u);
                c.a = (1f - u) * 0.60f;
                mr.GetPropertyBlock(mpb);
                mpb.SetColor("_BaseColor", c);
                mpb.SetColor("_Color", c);
                mr.SetPropertyBlock(mpb);
            }
            yield return null;
        }

        activeTempVfx.Remove(puff);
        if (puff != null) Destroy(puff);
    }

    // ========================================================================
    // Detecção de Acerto Frontal Estreita e Perfurante
    // ========================================================================

    private int PerformNarrowPierceHit(
        float range,
        float width,
        float height,
        int baseDamage,
        float knockbackForce,
        bool alignToCenter = false,
        bool applyOverpressureSlow = false,
        bool applyThermalMark = false,
        bool heavyImpact = false)
    {
        if (playerTransform == null) return 0;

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
        int enemiesHitCount = 0;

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
            enemiesHitCount++;

            // Aplica multiplicador de dano bônus caso o alvo já esteja com Marca de Ruptura Térmica
            float markMult = GetThermalMarkDamageMultiplier(targetGO);
            int finalDamage = CalculateFinalDamage(Mathf.RoundToInt(baseDamage * markMult), out bool isCritical);

            if (enemy != null)
            {
                enemy.TakeDamage(finalDamage, isCritical);
                NotifyTier4Effects(enemy.gameObject, finalDamage, isCritical, enemy.CurrentHealth > 0);
                if (applyOverpressureSlow)
                {
                    enemy.ApplySlow(0.35f, 2.5f);
                }
                else if (playerAttributes != null && playerAttributes.slowOnHit > 0f)
                {
                    enemy.ApplySlow(playerAttributes.slowOnHit, 3.0f);
                }
            }
            else if (swarm != null)
            {
                swarm.TakeDamage(finalDamage, isCritical);
                NotifyTier4Effects(swarm.gameObject, finalDamage, isCritical, swarm.CurrentHealth > 0);
                if (applyOverpressureSlow)
                {
                    swarm.ApplySlow(0.35f, 2.5f);
                }
                else if (playerAttributes != null && playerAttributes.slowOnHit > 0f)
                {
                    swarm.ApplySlow(playerAttributes.slowOnHit, 3.0f);
                }
            }

            if (applyThermalMark && ((enemy != null && enemy.CurrentHealth > 0) || (swarm != null && swarm.CurrentHealth > 0)))
            {
                ApplyThermalMark(targetGO);
            }

            // Alinhamento ao corredor central (Espeto Magnético) + knockback (protegendo Bosses e alvos imunes)
            bool isBossTarget = col.GetComponentInParent<BossController>() != null ||
                                col.GetComponentInParent<CristalCasulo>() != null;
            float resist = enemy != null ? enemy.knockbackResistance : 0f;

            if (!isBossTarget && resist < 0.99f)
            {
                Rigidbody enemyRb = col.GetComponent<Rigidbody>() ?? col.GetComponentInParent<Rigidbody>();
                if (enemyRb != null && !enemyRb.isKinematic)
                {
                    Vector3 pushDir = forward;
                    if (alignToCenter && skewerCenterAlignFactor > 0.01f)
                    {
                        Vector3 toEnemy = targetGO.transform.position - playerTransform.position;
                        toEnemy.y = 0f;
                        float along = Vector3.Dot(toEnemy, forward);
                        Vector3 lateralOffset = toEnemy - (forward * along);
                        pushDir = (forward - lateralOffset * skewerCenterAlignFactor).normalized;
                    }

                    if (knockbackForce > 0f)
                    {
                        float effectiveForce = Mathf.Max(0f, knockbackForce * (1f - resist));
                        if (effectiveForce > 0.01f)
                        {
                            enemyRb.AddForce(pushDir * effectiveForce, ForceMode.Impulse);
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

        if (enemiesHitCount > 0)
        {
            PlayHitImpactSfx(heavyImpact);
        }

        return enemiesHitCount;
    }

    // ========================================================================
    // Áudio do Combate (GlobalAudioManager)
    // ========================================================================

    private void ResolveCombatAudioClips()
    {
        if (comboSwingSfx == null || comboSwingSfx.Length < 3)
        {
            AudioClip[] existing = comboSwingSfx;
            comboSwingSfx = new AudioClip[3];
            if (existing != null)
            {
                for (int i = 0; i < Mathf.Min(existing.Length, 3); i++) comboSwingSfx[i] = existing[i];
            }
        }
        if (comboSwingSfx[0] == null) comboSwingSfx[0] = Resources.Load<AudioClip>("SoundFX/ExoMorph/ExoMorph_Combo_01");
        if (comboSwingSfx[1] == null) comboSwingSfx[1] = Resources.Load<AudioClip>("SoundFX/ExoMorph/ExoMorph_Combo_02");
        if (comboSwingSfx[2] == null) comboSwingSfx[2] = Resources.Load<AudioClip>("SoundFX/ExoMorph/ExoMorph_Combo_03");

        if (hitImpactSfx == null || hitImpactSfx.Length < 4)
        {
            AudioClip[] existing = hitImpactSfx;
            hitImpactSfx = new AudioClip[4];
            if (existing != null)
            {
                for (int i = 0; i < Mathf.Min(existing.Length, 4); i++) hitImpactSfx[i] = existing[i];
            }
        }
        if (hitImpactSfx[0] == null) hitImpactSfx[0] = Resources.Load<AudioClip>("SoundFX/ExoMorph/ExoMorph_Hit_01");
        if (hitImpactSfx[1] == null) hitImpactSfx[1] = Resources.Load<AudioClip>("SoundFX/ExoMorph/ExoMorph_Hit_02");
        if (hitImpactSfx[2] == null) hitImpactSfx[2] = Resources.Load<AudioClip>("SoundFX/ExoMorph/ExoMorph_Hit_03");
        if (hitImpactSfx[3] == null) hitImpactSfx[3] = Resources.Load<AudioClip>("SoundFX/ExoMorph/ExoMorph_Hit_04");

        if (skillQuadSfx == null) skillQuadSfx = Resources.Load<AudioClip>("SoundFX/ExoMorph/ExoMorph_Skill_Quad");
        if (thermalVentSfx == null) thermalVentSfx = Resources.Load<AudioClip>("SoundFX/ExoMorph/ExoMorph_ThermalVent");
        if (overheatSfx == null) overheatSfx = Resources.Load<AudioClip>("SoundFX/ExoMorph/ExoMorph_Overheat");
        if (retractSfx == null) retractSfx = Resources.Load<AudioClip>("SoundFX/ExoMorph/ExoMorph_Retract");
    }

    private void EnsureCombatAudioSources()
    {
        if (swingSfxSource == null) swingSfxSource = CreateCombatAudioSource();
        if (hitSfxSource == null) hitSfxSource = CreateCombatAudioSource();
        if (overheatSfxSource == null) overheatSfxSource = CreateCombatAudioSource();

        if (GlobalAudioManager.Instance != null && GlobalAudioManager.Instance.sfxGroup != null)
        {
            var group = GlobalAudioManager.Instance.sfxGroup;
            swingSfxSource.outputAudioMixerGroup = group;
            hitSfxSource.outputAudioMixerGroup = group;
            overheatSfxSource.outputAudioMixerGroup = group;
        }
    }

    private AudioSource CreateCombatAudioSource()
    {
        AudioSource src = gameObject.AddComponent<AudioSource>();
        src.playOnAwake = false;
        src.spatialBlend = 0f;
        src.loop = false;
        if (GlobalAudioManager.Instance != null && GlobalAudioManager.Instance.sfxGroup != null)
        {
            src.outputAudioMixerGroup = GlobalAudioManager.Instance.sfxGroup;
        }
        return src;
    }

    private void PlayComboSwingSfx(int comboIndex, bool inOverpressure)
    {
        ResolveCombatAudioClips();
        EnsureCombatAudioSources();
        if (comboSwingSfx == null || comboSwingSfx.Length == 0) return;

        int idx = Mathf.Clamp(comboIndex, 0, comboSwingSfx.Length - 1);
        AudioClip clip = comboSwingSfx[idx];
        if (clip == null) return;

        float vol = Mathf.Clamp01(comboSfxVolume * GlobalAudioManager.SFXVolumeMultiplier);
        if (vol <= 0.001f) return;

        float basePitch = idx == 0 ? 1.00f : (idx == 1 ? 1.04f : 0.94f);
        swingSfxSource.pitch = basePitch + (inOverpressure ? 0.05f : 0f) + Random.Range(-0.03f, 0.03f);
        swingSfxSource.PlayOneShot(clip, vol);
    }

    private void PlayHitImpactSfx(bool heavyImpact)
    {
        ResolveCombatAudioClips();
        EnsureCombatAudioSources();
        if (hitImpactSfx == null || hitImpactSfx.Length == 0) return;

        int chosenIndex = -1;
        if (heavyImpact && hitImpactSfx.Length >= 4 && hitImpactSfx[3] != null && Random.value < 0.65f)
        {
            chosenIndex = 3;
        }
        else
        {
            int attempts = 4;
            while (attempts-- > 0)
            {
                int candidate = Random.Range(0, hitImpactSfx.Length);
                if (hitImpactSfx[candidate] != null && (hitImpactSfx.Length == 1 || candidate != lastHitClipIndex))
                {
                    chosenIndex = candidate;
                    break;
                }
            }
            if (chosenIndex < 0)
            {
                for (int i = 0; i < hitImpactSfx.Length; i++)
                {
                    if (hitImpactSfx[i] != null) { chosenIndex = i; break; }
                }
            }
        }

        if (chosenIndex < 0) return;
        lastHitClipIndex = chosenIndex;

        float vol = Mathf.Clamp01(hitSfxVolume * (heavyImpact ? 1.08f : 1.0f) * GlobalAudioManager.SFXVolumeMultiplier);
        if (vol <= 0.001f) return;

        hitSfxSource.pitch = (heavyImpact ? 0.92f : 1.00f) + Random.Range(-0.06f, 0.06f);
        hitSfxSource.PlayOneShot(hitImpactSfx[chosenIndex], vol);
    }

    private void PlaySkillQuadSfx(bool isOverpressured)
    {
        ResolveCombatAudioClips();
        EnsureCombatAudioSources();
        if (skillQuadSfx == null) return;

        float vol = Mathf.Clamp01(skillSfxVolume * (isOverpressured ? 1.08f : 1.0f) * GlobalAudioManager.SFXVolumeMultiplier);
        if (vol <= 0.001f) return;

        swingSfxSource.pitch = isOverpressured ? 1.04f : 0.98f;
        swingSfxSource.PlayOneShot(skillQuadSfx, vol);
    }

    private void PlayThermalVentSfx()
    {
        ResolveCombatAudioClips();
        EnsureCombatAudioSources();
        if (thermalVentSfx == null) return;

        float vol = Mathf.Clamp01(thermalVentSfxVolume * GlobalAudioManager.SFXVolumeMultiplier);
        if (vol <= 0.001f) return;

        overheatSfxSource.Stop();
        overheatSfxSource.clip = thermalVentSfx;
        overheatSfxSource.loop = false;
        overheatSfxSource.pitch = 1.05f;
        overheatSfxSource.volume = vol;
        overheatSfxSource.Play();
    }

    private void StartOverheatSfx()
    {
        ResolveCombatAudioClips();
        EnsureCombatAudioSources();
        if (overheatSfx == null) return;

        float vol = Mathf.Clamp01(overheatSfxVolume * GlobalAudioManager.SFXVolumeMultiplier);
        if (vol <= 0.001f) return;

        overheatSfxSource.Stop();
        overheatSfxSource.clip = overheatSfx;
        overheatSfxSource.loop = false;
        overheatSfxSource.pitch = 1.0f;
        overheatSfxSource.volume = vol;
        overheatSfxSource.Play();
    }

    private void UpdateOverheatSfxVolume()
    {
        if (overheatSfxSource == null || !overheatSfxSource.isPlaying) return;

        float fade = overheatRemaining < 0.35f ? Mathf.Clamp01(overheatRemaining / 0.35f) : 1f;
        overheatSfxSource.volume = Mathf.Clamp01(overheatSfxVolume * GlobalAudioManager.SFXVolumeMultiplier) * fade;
    }

    private void StopOverheatSfx()
    {
        if (overheatSfxSource != null && overheatSfxSource.isPlaying)
        {
            overheatSfxSource.Stop();
        }
    }

    private void PlayRetractSfx(bool retracted)
    {
        ResolveCombatAudioClips();
        EnsureCombatAudioSources();
        if (retractSfx == null) return;

        float vol = Mathf.Clamp01(retractSfxVolume * GlobalAudioManager.SFXVolumeMultiplier);
        if (vol <= 0.001f) return;

        swingSfxSource.pitch = retracted ? 0.94f : 1.12f;
        swingSfxSource.PlayOneShot(retractSfx, vol);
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
    // Controle Externo (Ultimate) e Cinemática Articulada Dinâmica
    // ========================================================================

    public void SetExternalControl(bool active)
    {
        if (active && isRetracted)
        {
            isRetracted = false;
        }
        isExternalControlActive = active;
        if (!active)
        {
            backpackRecoilTarget = 0f;
            backpackRecoilZTarget = 0f;
            if (isRetracted)
            {
                SetRetracted(true, immediate: false);
            }
            else
            {
                ApplyIdlePressureTipGlow();
                RestoreArmsToIdle();
            }
        }
    }

    public void SetArmsConvergencePose(float forwardOffset, float inwardFactor)
    {
        float clampedInward = Mathf.Clamp01(inwardFactor);
        backpackRecoilTarget = Mathf.Lerp(0f, -8f, clampedInward);
        foreach (ArticulatedArmRig rig in armRigs.Values)
        {
            rig.state = ArmMotionState.Convergence;
            rig.convergenceFactor = clampedInward;
            rig.convergenceForward = forwardOffset;
        }

        SetTipEmissionColor(Color.Lerp(normalTipColor, chargeTipColor, clampedInward), Mathf.Lerp(0.55f, 2.8f, clampedInward));
    }

    public void RestoreArmsToIdle()
    {
        foreach (ArticulatedArmRig rig in armRigs.Values)
        {
            rig.state = isOverheated ? ArmMotionState.Overheated : ArmMotionState.Idle;
            rig.upperExtension = 0f;
            rig.forearmExtension = 0f;
            rig.convergenceFactor = 0f;
            rig.convergenceForward = 0f;
        }
    }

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
                sum += tip.position + tip.forward * 0.28f;
                count++;
            }

            if (count > 0)
            {
                return sum / count;
            }
        }

        return (playerTransform != null ? playerTransform.position : transform.position) + Vector3.up * 1.05f + forward * 1.8f;
    }

    private void SetArmMotion(ExoArmId id, ArmMotionState state, float upperExt, float forearmExt, float duration)
    {
        if (armRigs.TryGetValue(id, out ArticulatedArmRig rig))
        {
            rig.state = state;
            rig.upperExtension = upperExt;
            rig.forearmExtension = forearmExt;
            rig.strikeElapsed = 0f;
            rig.strikeDuration = Mathf.Max(0.05f, duration);
        }
    }

    private void UpdateArmsVisualInterpolation()
    {
        float dt = Time.deltaTime;
        float time = Time.time;

        float recoilAlpha = 1f - Mathf.Exp(-22f * dt);
        backpackRecoilPitch = Mathf.Lerp(backpackRecoilPitch, backpackRecoilTarget, recoilAlpha);
        backpackRecoilZ = Mathf.Lerp(backpackRecoilZ, backpackRecoilZTarget, recoilAlpha);
        if (backpackAssembly != null)
        {
            float activeMotionScale = isRetracted ? 0.35f : 1f;
            float walkBobY = Mathf.Abs(Mathf.Sin(strideCyclePhase)) * 0.032f * smoothedMoveSpeed01 * activeMotionScale;
            float walkRollZ = (Mathf.Sin(strideCyclePhase) * 4.5f * smoothedMoveSpeed01 - smoothedTurnRate * 5.0f) * activeMotionScale;
            float walkPitchX = (5.0f * smoothedMoveSpeed01 + Mathf.Sin(time * 2.1f) * 1.4f) * activeMotionScale;
            float overheatShake = isOverheated ? Mathf.Sin(time * 52f) * 2.2f : 0f;

            backpackAssembly.localRotation = Quaternion.Euler(backpackRecoilPitch + walkPitchX, -smoothedTurnRate * 4.0f * activeMotionScale + overheatShake, walkRollZ);
            backpackAssembly.localPosition = new Vector3(0f, walkBobY, backpackRecoilZ);
        }

        foreach (ArticulatedArmRig rig in armRigs.Values)
        {
            float sx = rig.sideSign;
            GetIdleAngles(rig.isUpper, sx, out Vector3 idleShoulder, out Vector3 idleElbow, out Vector3 idleWrist, out float idleJaw);

            float breath = Mathf.Sin(time * 2.2f + rig.idlePhase);
            float microFloat = Mathf.Sin(time * 3.7f + rig.idlePhase * 1.7f);
            float scanYaw = Mathf.Sin(time * 1.45f + rig.idlePhase * 1.25f) * 7.5f * (1f - smoothedMoveSpeed01 * 0.65f);

            float diagSign = ((rig.isUpper && sx > 0f) || (!rig.isUpper && sx < 0f)) ? 1f : -1f;
            float strideShoulder = Mathf.Sin(strideCyclePhase) * diagSign * smoothedMoveSpeed01;
            float strideElbow    = Mathf.Sin(strideCyclePhase - 0.55f) * diagSign * smoothedMoveSpeed01;
            float strideWrist    = Mathf.Sin(strideCyclePhase - 1.10f) * diagSign * smoothedMoveSpeed01;
            float verticalBounce = Mathf.Cos(strideCyclePhase * 2f) * smoothedMoveSpeed01;

            float runTrail = smoothedMoveSpeed01 * 18f;
            float turnLagYaw = -smoothedTurnRate * 16f;
            float turnLagElbow = -smoothedTurnRate * 10f;

            idleShoulder += new Vector3(
                breath * 3.8f + strideShoulder * 11.5f + verticalBounce * 4.0f + (rig.isUpper ? -runTrail * 0.45f : runTrail * 0.35f),
                sx * (breath * 3.0f + runTrail) + strideShoulder * 7.5f + turnLagYaw,
                sx * (microFloat * 2.5f + strideShoulder * 4.5f));

            idleElbow += new Vector3(
                -breath * 4.8f + microFloat * 2.6f - strideElbow * 14.0f - verticalBounce * 4.5f,
                -sx * runTrail * 0.40f + turnLagElbow,
                0f);

            idleWrist += new Vector3(
                microFloat * 4.5f + strideWrist * 9.5f,
                scanYaw - strideWrist * 5.0f,
                0f);

            idleJaw += Mathf.Sin(time * 2.9f + rig.idlePhase) * 4.5f + Mathf.Max(0f, Mathf.Sin(time * 1.3f + rig.idlePhase * 2f) - 0.65f) * 16f;

            Vector3 targetShoulder = idleShoulder;
            Vector3 targetElbow = idleElbow;
            Vector3 targetWrist = idleWrist;
            float targetUpperSlide = 0f;
            float targetForearmSlide = 0f;
            float targetJaw = idleJaw;
            float targetArmScale = 1f;
            float targetFlash = 0f;
            Color flashColor = IsInOverpressure ? chargeTipColor : thrustFlashColor;
            float lerpSpeed = 16f;
            float slideSpeed = 18f;

            switch (rig.state)
            {
                case ArmMotionState.Retracted:
                    GetRetractedAngles(rig.isUpper, sx, out targetShoulder, out targetElbow, out targetWrist);
                    targetUpperSlide = -0.10f;
                    targetForearmSlide = -0.10f;
                    targetJaw = 0f;
                    targetArmScale = 0.62f;
                    lerpSpeed = 12f;
                    slideSpeed = 12f;
                    break;

                case ArmMotionState.Overheated:
                {
                    // Braços tombados para baixo tremendo com vapor escapando — sinalização visual inequívoca de Superaquecimento
                    float shudder = Mathf.Sin(time * 42f + rig.idlePhase * 2.1f) * 3.5f;
                    targetShoulder = rig.isUpper
                        ? new Vector3(14f + shudder, sx * 68f, -sx * 16f)
                        : new Vector3(44f - shudder, sx * 74f, sx * 12f);
                    targetElbow = new Vector3(48f + shudder, -sx * 18f, 0f);
                    targetWrist = new Vector3(28f, 0f, 0f);
                    targetUpperSlide = -0.04f;
                    targetForearmSlide = -0.04f;
                    targetJaw = 32f; // Pinças abertas sem pressão
                    lerpSpeed = 10f;
                    slideSpeed = 12f;
                    break;
                }

                case ArmMotionState.Brace:
                    targetShoulder = rig.isUpper
                        ? new Vector3(-56f, sx * 76f, 0f)
                        : new Vector3(24f, sx * 84f, 0f);
                    targetElbow = rig.isUpper
                        ? new Vector3(68f, -sx * 18f, 0f)
                        : new Vector3(18f, -sx * 24f, 0f);
                    targetWrist = new Vector3(6f, -sx * 12f, 0f);
                    targetJaw = 22f;
                    lerpSpeed = 20f;
                    break;

                case ArmMotionState.Windup:
                    targetShoulder = rig.isUpper
                        ? new Vector3(-64f, sx * 78f, 0f)
                        : new Vector3(28f, sx * 88f, 0f);
                    targetElbow = rig.isUpper
                        ? new Vector3(98f, -sx * 26f, 0f)
                        : new Vector3(42f, -sx * 46f, 0f);
                    targetWrist = new Vector3(-12f, -sx * 18f, 0f);
                    targetUpperSlide = -0.05f;
                    targetForearmSlide = -0.06f;
                    targetJaw = 34f;
                    lerpSpeed = 34f;
                    slideSpeed = 32f;
                    break;

                case ArmMotionState.Thrust:
                {
                    rig.strikeElapsed += dt;
                    float u = Mathf.Clamp01(rig.strikeElapsed / rig.strikeDuration);
                    float overshoot = u < 0.38f
                        ? Mathf.Lerp(0.85f, 1.07f, u / 0.38f)
                        : Mathf.Lerp(1.07f, 0.96f, (u - 0.38f) / 0.62f);

                    targetShoulder = rig.isUpper
                        ? new Vector3(-4f, sx * 20f, 0f)
                        : new Vector3(4f, sx * 21f, 0f);
                    targetElbow = rig.isUpper
                        ? new Vector3(7f, -sx * 28f, 0f)
                        : new Vector3(-6f, -sx * 29f, 0f);
                    targetWrist = new Vector3(0f, sx * 4f, 0f);
                    targetUpperSlide = rig.upperExtension * overshoot;
                    targetForearmSlide = rig.forearmExtension * overshoot;
                    targetJaw = 1.5f;
                    targetFlash = Mathf.Clamp01(1f - u * 1.15f);
                    lerpSpeed = 52f;
                    slideSpeed = 58f;

                    if (!rig.isPincer)
                    {
                        rig.wristSpinAngle += 1080f * dt;
                    }
                    break;
                }

                case ArmMotionState.HydraulicCharge:
                {
                    float jitter = Mathf.Sin(time * 68f + rig.idlePhase) * 2.8f;
                    targetShoulder = rig.isUpper
                        ? new Vector3(-42f + jitter, sx * 68f, 0f)
                        : new Vector3(22f - jitter, sx * 72f, 0f);
                    targetElbow = rig.isUpper
                        ? new Vector3(84f, -sx * 48f, 0f)
                        : new Vector3(16f, -sx * 54f, 0f);
                    targetWrist = new Vector3(rig.isUpper ? -24f : -14f, -sx * 12f, 0f);
                    targetUpperSlide = -0.05f;
                    targetForearmSlide = -0.06f;
                    targetJaw = 36f;
                    lerpSpeed = 26f;
                    slideSpeed = 28f;
                    break;
                }

                case ArmMotionState.HydraulicThrust:
                {
                    rig.strikeElapsed += dt;
                    float u = Mathf.Clamp01(rig.strikeElapsed / rig.strikeDuration);
                    float overshoot = u < 0.32f
                        ? Mathf.Lerp(0.90f, 1.08f, u / 0.32f)
                        : Mathf.Lerp(1.08f, 0.98f, (u - 0.32f) / 0.68f);

                    targetShoulder = rig.isUpper
                        ? new Vector3(-2f, sx * 16f, 0f)
                        : new Vector3(2f, sx * 17f, 0f);
                    targetElbow = rig.isUpper
                        ? new Vector3(4.5f, -sx * 23f, 0f)
                        : new Vector3(-4.0f, -sx * 24f, 0f);
                    targetWrist = new Vector3(0f, sx * 4f, 0f);
                    targetUpperSlide = rig.upperExtension * overshoot;
                    targetForearmSlide = rig.forearmExtension * overshoot;
                    targetJaw = 0.5f;
                    targetFlash = Mathf.Clamp01(1.1f - u);
                    flashColor = Color.Lerp(chargeTipColor, Color.white, 0.35f);
                    lerpSpeed = 58f;
                    slideSpeed = 64f;

                    if (!rig.isPincer)
                    {
                        rig.wristSpinAngle += 1440f * dt;
                    }
                    break;
                }

                case ArmMotionState.Convergence:
                {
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
                    targetUpperSlide = Mathf.Lerp(0f, 0.16f, f);
                    targetForearmSlide = Mathf.Lerp(0f, Mathf.Clamp(rig.convergenceForward * 0.38f, 0.22f, 0.45f), f);
                    targetJaw = Mathf.Lerp(idleJaw, 32f, f);
                    lerpSpeed = 20f;
                    slideSpeed = 20f;
                    break;
                }
            }

            if (rig.state != ArmMotionState.Thrust && rig.state != ArmMotionState.HydraulicThrust)
            {
                rig.wristSpinAngle = Mathf.LerpAngle(rig.wristSpinAngle, 0f, 1f - Mathf.Exp(-12f * dt));
            }

            float rotAlpha = 1f - Mathf.Exp(-lerpSpeed * dt);
            float posAlpha = 1f - Mathf.Exp(-slideSpeed * dt);

            rig.currentShoulderEuler = Vector3.Lerp(rig.currentShoulderEuler, targetShoulder, rotAlpha);
            rig.currentElbowEuler = Vector3.Lerp(rig.currentElbowEuler, targetElbow, rotAlpha);
            rig.currentWristEuler = Vector3.Lerp(rig.currentWristEuler, targetWrist, rotAlpha);
            rig.currentUpperSlideZ = Mathf.Lerp(rig.currentUpperSlideZ, targetUpperSlide, posAlpha);
            rig.currentForearmSlideZ = Mathf.Lerp(rig.currentForearmSlideZ, targetForearmSlide, posAlpha);
            rig.currentJawAngle = Mathf.Lerp(rig.currentJawAngle, targetJaw, rotAlpha);
            rig.currentArmScale = Mathf.Lerp(rig.currentArmScale, targetArmScale, rotAlpha);
            rig.flashAlpha = Mathf.Lerp(rig.flashAlpha, targetFlash, 1f - Mathf.Exp(-28f * dt));

            ApplyRigPose(rig, flashColor);
        }
    }

    private static void GetRetractedAngles(bool isUpper, float sx, out Vector3 shoulder, out Vector3 elbow, out Vector3 wrist)
    {
        if (isUpper)
        {
            shoulder = new Vector3(52f, sx * 150f, 0f);
            elbow = new Vector3(-145f, -sx * 12f, 0f);
            wrist = new Vector3(22f, 0f, 0f);
        }
        else
        {
            shoulder = new Vector3(-52f, sx * 150f, 0f);
            elbow = new Vector3(145f, -sx * 12f, 0f);
            wrist = new Vector3(-22f, 0f, 0f);
        }
    }

    private static void GetIdleAngles(bool isUpper, float sx, out Vector3 shoulder, out Vector3 elbow, out Vector3 wrist, out float jawAngle)
    {
        if (isUpper)
        {
            shoulder = new Vector3(-60f, sx * 54f, -sx * 10f);
            elbow = new Vector3(84f, -sx * 36f, 0f);
            wrist = new Vector3(12f, -sx * 16f, 0f);
            jawAngle = 21f;
        }
        else
        {
            shoulder = new Vector3(24f, sx * 64f, sx * 10f);
            elbow = new Vector3(-18f, -sx * 48f, 0f);
            wrist = new Vector3(8f, -sx * 12f, 0f);
            jawAngle = 21f;
        }
    }

    private void ApplyRigPose(ArticulatedArmRig rig, Color flashColor)
    {
        if (rig.shoulderAxis != null)
        {
            rig.shoulderAxis.localRotation = Quaternion.Euler(rig.currentShoulderEuler);
            rig.shoulderAxis.localScale = Vector3.one * rig.currentArmScale;
        }

        if (rig.upperSlide != null)
            rig.upperSlide.localPosition = new Vector3(0f, 0f, rig.currentUpperSlideZ);

        if (rig.upperPistonBridge != null)
        {
            float upperLen = Mathf.Max(0.10f, rig.currentUpperSlideZ + 0.16f);
            rig.upperPistonBridge.localPosition = new Vector3(0f, 0f, upperLen * 0.5f);
            rig.upperPistonBridge.localScale = new Vector3(0.038f, upperLen * 0.5f, 0.038f);
        }

        if (rig.elbowAxis != null)
            rig.elbowAxis.localRotation = Quaternion.Euler(rig.currentElbowEuler);

        if (rig.forearmSlide != null)
            rig.forearmSlide.localPosition = new Vector3(0f, 0f, rig.currentForearmSlideZ);

        if (rig.pistonBridge != null)
        {
            float bridgeLen = Mathf.Max(0.10f, rig.currentForearmSlideZ + 0.16f);
            rig.pistonBridge.localPosition = new Vector3(0f, 0f, bridgeLen * 0.5f);
            rig.pistonBridge.localScale = new Vector3(0.035f, bridgeLen * 0.5f, 0.035f);
        }

        if (rig.wristAxis != null)
        {
            Vector3 wEuler = rig.currentWristEuler;
            wEuler.z += rig.wristSpinAngle;
            rig.wristAxis.localRotation = Quaternion.Euler(wEuler);
        }

        if (rig.jawUpper != null)
            rig.jawUpper.localRotation = Quaternion.Euler(-rig.currentJawAngle, 0f, 0f);
        if (rig.jawLower != null)
            rig.jawLower.localRotation = Quaternion.Euler(rig.currentJawAngle, 0f, 0f);

        if (rig.thrustFlash != null && rig.thrustFlashRenderer != null)
        {
            bool showFlash = rig.flashAlpha > 0.03f;
            if (rig.thrustFlash.gameObject.activeSelf != showFlash)
                rig.thrustFlash.gameObject.SetActive(showFlash);

            if (showFlash)
            {
                float streakLen = 0.65f + (rig.currentForearmSlideZ + rig.currentUpperSlideZ) * 0.48f;
                float streakWidth = Mathf.Lerp(0.04f, 0.14f, rig.flashAlpha);
                rig.thrustFlash.localPosition = new Vector3(0f, 0f, 0.30f - streakLen * 0.55f);
                rig.thrustFlash.localScale = new Vector3(streakWidth, streakWidth, streakLen);

                Color c = flashColor;
                c.a = rig.flashAlpha * 0.72f;
                if (flashPropBlock == null) flashPropBlock = new MaterialPropertyBlock();
                rig.thrustFlashRenderer.GetPropertyBlock(flashPropBlock);
                flashPropBlock.SetColor("_BaseColor", c);
                flashPropBlock.SetColor("_Color", c);
                rig.thrustFlashRenderer.SetPropertyBlock(flashPropBlock);
            }
        }
    }

    // ========================================================================
    // Vinculação Visual & Construção Procedural Articulada
    // ========================================================================

    private void BindVisualReferences()
    {
        if (backpackCore == null) backpackCore = transform.Find("BackpackCore");
        backpackAssembly = transform.Find("ExoBackpackAssembly");
        if (upperRightPivot == null) upperRightPivot = transform.Find("UpperRightArm");
        if (upperLeftPivot == null) upperLeftPivot = transform.Find("UpperLeftArm");
        if (lowerRightPivot == null) lowerRightPivot = transform.Find("LowerRightArm");
        if (lowerLeftPivot == null) lowerLeftPivot = transform.Find("LowerLeftArm");

        tipTransforms.Clear();
        tipRenderers.Clear();
        pressureNodeRenderers.Clear();

        if (backpackAssembly != null)
        {
            for (int i = 1; i <= 3; i++)
            {
                Transform node = backpackAssembly.Find($"PressureNode_{i}");
                if (node != null && node.TryGetComponent<Renderer>(out Renderer nr))
                {
                    pressureNodeRenderers.Add(nr);
                }
            }
        }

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
            rig.upperPistonBridge = rig.shoulderAxis.Find("UpperPistonBridge");
            rig.upperSlide = rig.shoulderAxis.Find("UpperSlide");
            if (rig.upperSlide != null)
            {
                rig.elbowAxis = rig.upperSlide.Find("ElbowAxis");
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
                                rig.thrustFlash = rig.pierceTip.Find("ThrustLanceFlash");
                                if (rig.thrustFlash != null)
                                {
                                    rig.thrustFlashRenderer = rig.thrustFlash.GetComponent<Renderer>();
                                }
                            }
                        }
                    }
                }
            }
        }

        GetIdleAngles(isUpper, sideSign, out rig.currentShoulderEuler, out rig.currentElbowEuler, out rig.currentWristEuler, out rig.currentJawAngle);
        rig.currentUpperSlideZ = 0f;
        rig.currentForearmSlideZ = 0f;
        rig.flashAlpha = 0f;
        ApplyRigPose(rig, thrustFlashColor);

        armRigs[id] = rig;
    }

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
        Material flashMat = GetOrCreateThrustFlashMat();

        if (bpCore != null && bpCore.TryGetComponent<Renderer>(out Renderer bpRend))
        {
            bpRend.enabled = false;
        }

        GameObject bpAssembly = new GameObject("ExoBackpackAssembly");
        bpAssembly.transform.SetParent(root, false);
        bpAssembly.transform.localPosition = Vector3.zero;
        bpAssembly.transform.localRotation = Quaternion.identity;
        bpAssembly.transform.localScale = Vector3.one;
        Transform bpTr = bpAssembly.transform;

        CreatePart(PrimitiveType.Cube, "MainShell", bpTr, new Vector3(0f, 0.02f, -0.01f), Vector3.zero, new Vector3(0.35f, 0.39f, 0.15f), frameMat);
        CreatePart(PrimitiveType.Cube, "BackPlate", bpTr, new Vector3(0f, 0.02f, -0.085f), Vector3.zero, new Vector3(0.26f, 0.30f, 0.045f), frameMat);
        CreatePart(PrimitiveType.Cube, "UpperCowl", bpTr, new Vector3(0f, 0.225f, 0.00f), new Vector3(-24f, 0f, 0f), new Vector3(0.28f, 0.12f, 0.145f), frameMat);
        CreatePart(PrimitiveType.Cube, "LowerGuard", bpTr, new Vector3(0f, -0.185f, 0.00f), new Vector3(22f, 0f, 0f), new Vector3(0.26f, 0.11f, 0.135f), frameMat);
        CreatePart(PrimitiveType.Cube, "SideFlankR", bpTr, new Vector3(0.18f, 0.02f, -0.005f), new Vector3(0f, 0f, -10f), new Vector3(0.065f, 0.30f, 0.135f), jointMat);
        CreatePart(PrimitiveType.Cube, "SideFlankL", bpTr, new Vector3(-0.18f, 0.02f, -0.005f), new Vector3(0f, 0f, 10f), new Vector3(0.065f, 0.30f, 0.135f), jointMat);

        CreatePart(PrimitiveType.Cube, "CoreBezelBack", bpTr, new Vector3(0f, 0.02f, -0.105f), Vector3.zero, new Vector3(0.155f, 0.22f, 0.04f), jointMat);
        CreatePart(PrimitiveType.Capsule, "CoreAmberBack", bpTr, new Vector3(0f, 0.02f, -0.125f), Vector3.zero, new Vector3(0.058f, 0.068f, 0.04f), amberMat);
        CreatePart(PrimitiveType.Cube, "PressureNode_1", bpTr, new Vector3(-0.055f, 0.155f, -0.102f), Vector3.zero, new Vector3(0.036f, 0.022f, 0.028f), tipMat);
        CreatePart(PrimitiveType.Cube, "PressureNode_2", bpTr, new Vector3(0.000f, 0.155f, -0.105f), Vector3.zero, new Vector3(0.036f, 0.022f, 0.028f), tipMat);
        CreatePart(PrimitiveType.Cube, "PressureNode_3", bpTr, new Vector3(0.055f, 0.155f, -0.102f), Vector3.zero, new Vector3(0.036f, 0.022f, 0.028f), tipMat);
        CreatePart(PrimitiveType.Cube, "CoreBezelFront", bpTr, new Vector3(0f, 0.03f, 0.072f), Vector3.zero, new Vector3(0.13f, 0.17f, 0.032f), jointMat);
        CreatePart(PrimitiveType.Capsule, "CoreAmberFront", bpTr, new Vector3(0f, 0.03f, 0.088f), Vector3.zero, new Vector3(0.048f, 0.056f, 0.032f), amberMat);

        CreatePart(PrimitiveType.Cube, "StrapR", bpTr, new Vector3(0.115f, 0.04f, 0.078f), Vector3.zero, new Vector3(0.052f, 0.34f, 0.035f), jointMat);
        CreatePart(PrimitiveType.Cube, "StrapL", bpTr, new Vector3(-0.115f, 0.04f, 0.078f), Vector3.zero, new Vector3(0.052f, 0.34f, 0.035f), jointMat);
        CreatePart(PrimitiveType.Cube, "ShoulderArchR", bpTr, new Vector3(0.115f, 0.22f, 0.098f), new Vector3(14f, 0f, 0f), new Vector3(0.052f, 0.038f, 0.092f), jointMat);
        CreatePart(PrimitiveType.Cube, "ShoulderArchL", bpTr, new Vector3(-0.115f, 0.22f, 0.098f), new Vector3(14f, 0f, 0f), new Vector3(0.052f, 0.038f, 0.092f), jointMat);
        CreatePart(PrimitiveType.Cube, "ChestLatch", bpTr, new Vector3(0f, 0.05f, 0.084f), Vector3.zero, new Vector3(0.26f, 0.046f, 0.028f), frameMat);

        CreateDorsalSocket(bpTr, "SocketUR", new Vector3(0.19f, 0.16f, -0.015f), new Vector3(-35f, 55f, 0f), jointMat, amberMat);
        CreateDorsalSocket(bpTr, "SocketUL", new Vector3(-0.19f, 0.16f, -0.015f), new Vector3(-35f, -55f, 0f), jointMat, amberMat);
        CreateDorsalSocket(bpTr, "SocketLR", new Vector3(0.18f, -0.115f, -0.015f), new Vector3(15f, 65f, 0f), jointMat, amberMat);
        CreateDorsalSocket(bpTr, "SocketLL", new Vector3(-0.18f, -0.115f, -0.015f), new Vector3(15f, -65f, 0f), jointMat, amberMat);

        BuildSingleArticulatedArm(ur, new Vector3(0.205f, 0.165f, -0.01f), 1f, true, true, frameMat, jointMat, strutMat, amberMat, pistonMat, tipMat, flashMat, isDisplayReplica);
        BuildSingleArticulatedArm(ul, new Vector3(-0.205f, 0.165f, -0.01f), -1f, true, false, frameMat, jointMat, strutMat, amberMat, pistonMat, tipMat, flashMat, isDisplayReplica);
        BuildSingleArticulatedArm(lr, new Vector3(0.195f, -0.12f, -0.01f), 1f, false, false, frameMat, jointMat, strutMat, amberMat, pistonMat, tipMat, flashMat, isDisplayReplica);
        BuildSingleArticulatedArm(ll, new Vector3(-0.195f, -0.12f, -0.01f), -1f, false, true, frameMat, jointMat, strutMat, amberMat, pistonMat, tipMat, flashMat, isDisplayReplica);

        if (isDisplayReplica)
        {
            ApplyShowcasePose(root);
        }
    }

    public static void ApplyShowcasePose(Transform root)
    {
        if (root == null) return;
        ApplyArmShowcasePose(root.Find("UpperRightArm"), 1f, true);
        ApplyArmShowcasePose(root.Find("UpperLeftArm"), -1f, true);
        ApplyArmShowcasePose(root.Find("LowerRightArm"), 1f, false);
        ApplyArmShowcasePose(root.Find("LowerLeftArm"), -1f, false);
    }

    public static void ApplyNeutralRigPose(Transform root)
    {
        if (root == null) return;
        foreach (string armName in new string[] { "UpperRightArm", "UpperLeftArm", "LowerRightArm", "LowerLeftArm" })
        {
            Transform armRoot = root.Find(armName);
            if (armRoot == null) continue;
            Transform shoulder = armRoot.Find("ShoulderAxis");
            if (shoulder == null) continue;
            shoulder.localRotation = Quaternion.identity;

            Transform upperSlide = shoulder.Find("UpperSlide");
            if (upperSlide != null) upperSlide.localPosition = Vector3.zero;

            Transform elbow = upperSlide != null ? upperSlide.Find("ElbowAxis") : null;
            if (elbow != null)
            {
                elbow.localRotation = Quaternion.identity;
                Transform forearmSlide = elbow.Find("ForearmSlide");
                if (forearmSlide != null)
                {
                    forearmSlide.localPosition = Vector3.zero;
                    Transform wrist = forearmSlide.Find("WristAxis");
                    if (wrist != null)
                    {
                        wrist.localRotation = Quaternion.identity;
                        Transform tip = wrist.Find("PierceTip");
                        if (tip != null)
                        {
                            Transform jU = tip.Find("JawUpperPivot");
                            Transform jL = tip.Find("JawLowerPivot");
                            if (jU != null) jU.localRotation = Quaternion.Euler(-18f, 0f, 0f);
                            if (jL != null) jL.localRotation = Quaternion.Euler(18f, 0f, 0f);
                        }
                    }
                }
            }
        }
    }

    private static void ApplyArmShowcasePose(Transform armRoot, float sx, bool isUpper)
    {
        if (armRoot == null) return;
        Transform shoulder = armRoot.Find("ShoulderAxis");
        if (shoulder == null) return;
        Transform upperSlide = shoulder.Find("UpperSlide");
        Transform elbow = upperSlide != null ? upperSlide.Find("ElbowAxis") : null;
        Transform forearmSlide = elbow != null ? elbow.Find("ForearmSlide") : null;
        Transform wrist = forearmSlide != null ? forearmSlide.Find("WristAxis") : null;

        GetIdleAngles(isUpper, sx, out Vector3 idleShoulder, out Vector3 idleElbow, out Vector3 idleWrist, out _);
        idleShoulder.y *= 0.68f;
        idleElbow.y *= 0.85f;
        if (isUpper) idleElbow.x += 8f;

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
        Material flashMat,
        bool isDisplayReplica)
    {
        if (armRoot == null) return;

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

        Transform shoulderAxis = CreateEmpty("ShoulderAxis", armRoot, Vector3.zero, Vector3.zero);
        CreatePart(PrimitiveType.Sphere, "ShoulderBall", shoulderAxis, Vector3.zero, Vector3.zero, Vector3.one * 0.125f, jointMat);
        CreatePart(PrimitiveType.Cylinder, "ShoulderCollar", shoulderAxis, new Vector3(0f, 0f, 0.062f), new Vector3(90f, 0f, 0f), new Vector3(0.11f, 0.042f, 0.11f), frameMat);
        CreatePart(PrimitiveType.Cube, "ShoulderLed", shoulderAxis, new Vector3(sx * 0.052f, 0.028f, 0.068f), Vector3.zero, new Vector3(0.024f, 0.026f, 0.062f), amberMat);

        CreatePart(PrimitiveType.Cylinder, "UpperPistonBridge", shoulderAxis, new Vector3(0f, 0f, 0.08f), new Vector3(90f, 0f, 0f), new Vector3(0.038f, 0.08f, 0.038f), pistonMat);

        Transform upperSlide = CreateEmpty("UpperSlide", shoulderAxis, Vector3.zero, Vector3.zero);
        CreatePart(PrimitiveType.Cylinder, "UpperStrut", upperSlide, new Vector3(0f, 0f, UpperSegmentLength * 0.52f), new Vector3(90f, 0f, 0f), new Vector3(0.068f, UpperSegmentLength * 0.44f, 0.068f), strutMat);
        CreatePart(PrimitiveType.Cube, "UpperArmor", upperSlide, new Vector3(0f, 0.026f, UpperSegmentLength * 0.54f), Vector3.zero, new Vector3(0.088f, 0.052f, 0.22f), frameMat);
        CreatePart(PrimitiveType.Cylinder, "UpperPiston", upperSlide, new Vector3(0f, -0.044f, UpperSegmentLength * 0.54f), new Vector3(90f, 0f, 0f), new Vector3(0.028f, 0.165f, 0.028f), pistonMat);
        CreatePart(PrimitiveType.Cylinder, "UpperMidRing", upperSlide, new Vector3(0f, 0f, UpperSegmentLength * 0.54f), new Vector3(90f, 0f, 0f), new Vector3(0.088f, 0.02f, 0.088f), jointMat);

        Transform elbowAxis = CreateEmpty("ElbowAxis", upperSlide, new Vector3(0f, 0f, UpperSegmentLength), Vector3.zero);
        CreatePart(PrimitiveType.Cube, "ElbowHousing", elbowAxis, new Vector3(0f, 0f, 0.012f), Vector3.zero, new Vector3(0.105f, 0.105f, 0.125f), frameMat);
        CreatePart(PrimitiveType.Cylinder, "ElbowHingePin", elbowAxis, Vector3.zero, new Vector3(0f, 0f, 90f), new Vector3(0.068f, 0.068f, 0.068f), jointMat);
        CreatePart(PrimitiveType.Cube, "ElbowAmberLed", elbowAxis, new Vector3(sx * 0.055f, 0.026f, 0.018f), Vector3.zero, new Vector3(0.024f, 0.028f, 0.075f), amberMat);

        CreatePart(PrimitiveType.Cylinder, "PistonBridge", elbowAxis, new Vector3(0f, 0f, 0.08f), new Vector3(90f, 0f, 0f), new Vector3(0.035f, 0.08f, 0.035f), pistonMat);

        Transform forearmSlide = CreateEmpty("ForearmSlide", elbowAxis, Vector3.zero, Vector3.zero);
        CreatePart(PrimitiveType.Cylinder, "ForearmStrut", forearmSlide, new Vector3(0f, 0f, ForearmSegmentLength * 0.50f), new Vector3(90f, 0f, 0f), new Vector3(0.062f, ForearmSegmentLength * 0.44f, 0.062f), strutMat);
        CreatePart(PrimitiveType.Cube, "ForearmGauntlet", forearmSlide, new Vector3(0f, 0.01f, ForearmSegmentLength * 0.58f), Vector3.zero, new Vector3(0.094f, 0.082f, 0.22f), frameMat);
        CreatePart(PrimitiveType.Cylinder, "ForearmRingA", forearmSlide, new Vector3(0f, 0f, ForearmSegmentLength * 0.34f), new Vector3(90f, 0f, 0f), new Vector3(0.086f, 0.02f, 0.086f), jointMat);
        CreatePart(PrimitiveType.Cube, "ForearmAmberLed", forearmSlide, new Vector3(sx * 0.049f, 0.024f, ForearmSegmentLength * 0.58f), Vector3.zero, new Vector3(0.022f, 0.024f, 0.072f), amberMat);

        Transform wristAxis = CreateEmpty("WristAxis", forearmSlide, new Vector3(0f, 0f, ForearmSegmentLength), Vector3.zero);
        CreatePart(PrimitiveType.Sphere, "WristJoint", wristAxis, Vector3.zero, Vector3.zero, Vector3.one * 0.095f, jointMat);
        CreatePart(PrimitiveType.Cylinder, "WristCollar", wristAxis, new Vector3(0f, 0f, 0.048f), new Vector3(90f, 0f, 0f), new Vector3(0.105f, 0.036f, 0.105f), frameMat);
        CreatePart(PrimitiveType.Cylinder, "WristFlange", wristAxis, new Vector3(0f, 0f, 0.088f), new Vector3(90f, 0f, 0f), new Vector3(0.086f, 0.022f, 0.086f), jointMat);

        Transform pierceTip = CreateEmpty("PierceTip", wristAxis, new Vector3(0f, 0f, 0.105f), Vector3.zero);

        Transform jawUpper = null;
        Transform jawLower = null;

        if (isPincer)
        {
            CreateCustomMeshPart("TipGlow_ClawCore", pierceTip, GetSpearBladeMesh(), new Vector3(0f, 0f, 0.01f), Vector3.zero, new Vector3(0.056f, 0.056f, 0.15f), tipMat);

            jawUpper = CreateEmpty("JawUpperPivot", pierceTip, new Vector3(0f, 0.034f, 0.008f), Vector3.zero);
            CreatePart(PrimitiveType.Cube, "JawUpperBase", jawUpper, new Vector3(0f, 0.026f, 0.072f), new Vector3(-24f, 0f, 0f), new Vector3(0.042f, 0.032f, 0.145f), tipMat);
            CreateCustomMeshPart("TipGlow_JawUpperBlade", jawUpper, GetSpearBladeMesh(), new Vector3(0f, 0.054f, 0.125f), new Vector3(26f, 0f, 0f), new Vector3(0.052f, 0.036f, 0.205f), tipMat);

            jawLower = CreateEmpty("JawLowerPivot", pierceTip, new Vector3(0f, -0.034f, 0.008f), Vector3.zero);
            CreatePart(PrimitiveType.Cube, "JawLowerBase", jawLower, new Vector3(0f, -0.026f, 0.072f), new Vector3(24f, 0f, 0f), new Vector3(0.042f, 0.032f, 0.145f), tipMat);
            CreateCustomMeshPart("TipGlow_JawLowerBlade", jawLower, GetSpearBladeMesh(), new Vector3(0f, -0.054f, 0.125f), new Vector3(-26f, 0f, 0f), new Vector3(0.052f, 0.036f, 0.205f), tipMat);
        }
        else
        {
            CreatePart(PrimitiveType.Cylinder, "SpearSocket", pierceTip, new Vector3(0f, 0f, 0.018f), new Vector3(90f, 0f, 0f), new Vector3(0.082f, 0.026f, 0.082f), jointMat);
            CreateCustomMeshPart("TipGlow_SpearBlade", pierceTip, GetSpearBladeMesh(), new Vector3(0f, 0f, 0.03f), Vector3.zero, new Vector3(0.115f, 0.115f, 0.35f), tipMat);
            CreatePart(PrimitiveType.Cube, "SpearFinR", pierceTip, new Vector3(0.045f, 0f, 0.07f), new Vector3(0f, -12f, 0f), new Vector3(0.02f, 0.054f, 0.11f), frameMat);
            CreatePart(PrimitiveType.Cube, "SpearFinL", pierceTip, new Vector3(-0.045f, 0f, 0.07f), new Vector3(0f, 12f, 0f), new Vector3(0.02f, 0.054f, 0.11f), frameMat);
        }

        if (!isDisplayReplica && flashMat != null)
        {
            GameObject flashGO = CreateCustomMeshPart("ThrustLanceFlash", pierceTip, GetSpearBladeMesh(), new Vector3(0f, 0f, 0.05f), Vector3.zero, new Vector3(0.10f, 0.10f, 0.85f), flashMat);
            if (flashGO.TryGetComponent<MeshRenderer>(out MeshRenderer flashMr))
            {
                flashMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                flashMr.receiveShadows = false;
            }
            flashGO.SetActive(false);
        }

        GetIdleAngles(isUpper, sx, out Vector3 idleShoulder, out Vector3 idleElbow, out Vector3 idleWrist, out float idleJaw);
        shoulderAxis.localRotation = Quaternion.Euler(idleShoulder);
        elbowAxis.localRotation = Quaternion.Euler(idleElbow);
        wristAxis.localRotation = Quaternion.Euler(idleWrist);
        if (jawUpper != null) jawUpper.localRotation = Quaternion.Euler(-idleJaw, 0f, 0f);
        if (jawLower != null) jawLower.localRotation = Quaternion.Euler(idleJaw, 0f, 0f);
    }

    private static void CreateDorsalSocket(Transform parent, string name, Vector3 pos, Vector3 euler, Material jointMat, Material amberMat)
    {
        Transform sock = CreateEmpty(name, parent, pos, euler);
        CreatePart(PrimitiveType.Cylinder, "Ring", sock, Vector3.zero, new Vector3(90f, 0f, 0f), new Vector3(0.108f, 0.04f, 0.108f), jointMat);
        CreatePart(PrimitiveType.Cube, "Led", sock, new Vector3(0f, 0.05f, 0f), Vector3.zero, new Vector3(0.025f, 0.02f, 0.046f), amberMat);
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

    private static Material GetOrCreateThrustFlashMat()
    {
        if (s_ThrustFlashMat != null) return s_ThrustFlashMat;
        s_ThrustFlashMat = AimSettings.CreateGroundIndicatorMaterial(new Color(0.30f, 0.92f, 1.0f, 0.72f), "ExoMorph_ThrustFlash_Static", useVertexColors: false);
        return s_ThrustFlashMat;
    }

    private static Material GetOrCreateRingLineMat()
    {
        if (s_RingLineMat != null) return s_RingLineMat;
        s_RingLineMat = AimSettings.CreateGroundIndicatorMaterial(Color.white, "ExoMorph_RingLine_Static", useVertexColors: true);
        return s_RingLineMat;
    }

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

        AddTri(m0, m1, tip);
        AddTri(m1, m2, tip);
        AddTri(m2, m3, tip);
        AddTri(m3, m0, tip);

        AddTri(b0, b1, m1); AddTri(b0, m1, m0);
        AddTri(b1, b2, m2); AddTri(b1, m2, m1);
        AddTri(b2, b3, m3); AddTri(b2, m3, m2);
        AddTri(b3, b0, m0); AddTri(b3, m0, m3);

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

    private static Transform FindActiveChildRecursive(Transform root, string exactName)
    {
        if (root == null || !root.gameObject.activeInHierarchy) return null;
        if (root.name == exactName) return root;
        for (int i = 0; i < root.childCount; i++)
        {
            Transform child = root.GetChild(i);
            if (!child.gameObject.activeInHierarchy) continue;
            Transform found = FindActiveChildRecursive(child, exactName);
            if (found != null) return found;
        }
        return null;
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
