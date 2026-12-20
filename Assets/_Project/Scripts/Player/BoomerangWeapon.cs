using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Máquina de Estados do Bumerangue.
/// </summary>
public enum BoomerangState
{
    Stowed,         // Preso nas costas do astronauta (guardado)
    Charging,       // Na mão do astronauta carregando a força do arremesso
    Throw,          // Arremessado no ar em alta rotação (ida / ricochetes)
    Returning,      // Voltando para o jogador (DynamicHoming) com clones translúcidos
    SpinningShield  // Escudo giratório defensivo ao redor/frente do corpo do player (Parry 0.2s)
}

/// <summary>
/// Controlador principal do Bumerangue (Opção B - Boomerang).
///
/// 🔹 Arte / Animações / VFX:
///    - Encaixe visual nas costas (Stowed / WeaponRack), na mão direita do astronauta e girando em alta rotação no ar.
///    - Integração com as animações Astronaut_tirandodascostas_boomerang, Astronaut_guardando_boomerang e Astronaut_defense.
///    - Efeito de Escudo Giratório Defensivo (BoomerangShieldVFX) ao redor/frente do corpo do player.
///    - Variante 1: Cristal Desacoplante Elétrico (BoomerangElectricCrystalVFX — estilo Istar com LineRenderer).
///    - Variante 2: Clones Translúcidos na Volta & Ecos de Ricochete (BoomerangEchoVFX — estilo SharpBlur).
///
/// 🔹 Física / Combate (Estrutura de Estados e Hooks):
///    - Máquina de Estados completa (Stowed, Charging, Throw, Returning, SpinningShield).
///    - Propriedades e métodos marcados na região PHYSICS_AND_COMBAT_HOOKS para plugar a física vetorial
///      definitiva, cálculo de quiques (2 a 6) e janela de Parry de 0.2s.
/// </summary>
public class BoomerangWeapon : MonoBehaviour
{
    [Header("Estado Atual da Máquina de Estados")]
    [SerializeField] private BoomerangState currentState = BoomerangState.Charging;
    public BoomerangState CurrentState => currentState;

    public event Action<BoomerangState, BoomerangState> OnStateChanged;

    [Header("Encaixe Visual: Mão Direita vs Costas")]
    [Tooltip("Posição local quando empunhado na mão direita.")]
    public Vector3 handMountPosition = new Vector3(0.02f, 0.02f, 0.03f);

    [Tooltip("Rotação local quando empunhado na mão direita.")]
    public Vector3 handMountRotation = new Vector3(0f, 0f, 90f);

    [Tooltip("Posição local quando preso nas costas do astronauta (mixamorig:Spine2).")]
    public Vector3 backMountPosition = new Vector3(0f, -0.08f, -0.20f);

    [Tooltip("Rotação local quando preso nas costas do astronauta.")]
    public Vector3 backMountRotation = new Vector3(0f, 0f, 45f);

    [Tooltip("Escala global do modelo visual do bumerangue.")]
    public Vector3 equippedWorldScale = new Vector3(0.55f, 0.55f, 0.55f);

    [Header("Variantes e Efeitos Tier 4 (Ativados por Tier4EffectManager ou Teste no Inspector)")]
    [Tooltip("Tier 4: Pontas de cristal se desacoplam no ar soltando feixes de eletricidade (estilo Istar).")]
    public bool enableElectricCrystalVariant = false;

    [Tooltip("Tier 4: Gera clones translúcidos na volta (Returning).")]
    public bool enableTranslucentClonesOnReturn = false;

    [Tooltip("Tier 4: Spawna um eco fantasma autônomo a cada ricochete.")]
    public bool enableBounceEchoSpawning = false;

    [Tooltip("Tier 4 (Evasion): Escudo giratório aplica paralisia elétrica ao contato.")]
    public bool enableShieldMeleeParalysis = false;

    [Header("Sinergias Especiais da Glaive (Ativadas por Infusão ou Teste no Inspector)")]
    [Tooltip("Sinergia 1: Flying Kite (Alvo Único, Arremesso Instantâneo sem Carga, Super Velocidade na ida e volta, Kiting ADC +50% MoveSpeed e AtkSpeed ao recuperar).")]
    public bool forceFlyingKiteSynergy = false;

    [Tooltip("Sinergia 2: Lazy Farmer (Ceifador de Hordas: 15 Ricochetes, dano escala de 25% no 1º alvo até 350% a partir do 8º alvo).")]
    public bool forceLazyFarmerSynergy = false;

    [Tooltip("Sinergia 3: Yoyo Glaive (Lâmina Centrífuga Anti-Boss: 8 Ricochetes, 150% de dano no primeiro alvo decaindo a cada quique até 10%).")]
    public bool forceYoyoGlaiveSynergy = false;

    [Header("Parâmetros de Física / Máquina de Estados")]
    [Tooltip("Se verdadeiro, ativa os controles e física base para testar todas as animações e VFX imediatamente.")]
    public bool useBuiltInStateAndPhysics = true;

    [Tooltip("Tempo máximo segurando o botão de ataque após armar para atingir 100% de força.")]
    public float maxChargeTime = 0.85f;

    [Tooltip("Velocidade mínima de arremesso (sem carga).")]
    public float minThrowSpeed = 14f;

    [Tooltip("Velocidade máxima de arremesso (carga máxima).")]
    public float maxThrowSpeed = 26f;

    [Tooltip("Distância mínima de arremesso antes de começar a voltar.")]
    public float minThrowDistance = 5.5f;

    [Tooltip("Distância máxima de arremesso com carga total.")]
    public float maxThrowDistance = 13.5f;

    [Tooltip("Velocidade base de retorno (DynamicHoming) para a mão do player.")]
    public float returnHomingSpeed = 22f;

    [Tooltip("Aceleração extra na volta para alcançar o jogador mesmo se ele der Dash.")]
    public float returnHomingAcceleration = 28f;

    [Tooltip("Quantidade base mínima de quiques (sem carga).")]
    public int minBounces = 0;

    [Tooltip("Quantidade base máxima de quiques (carga máxima).")]
    public int maxBounces = 1;

    [Header("Escudo Giratório & Parry")]
    [Tooltip("Janela de Parry nos primeiros segundos do estado SpinningShield (reflete projéteis / atordoa golpes melee reais).")]
    public float parryWindowDuration = 0.16f;

    [Tooltip("Duração máxima (segundos) que o escudo pode ficar ativo continuamente.")]
    public float shieldMaxDuration = 1.15f;

    [Tooltip("Cooldown normal (segundos) após desligar o escudo.")]
    public float shieldCooldown = 2.0f;

    [Tooltip("Cooldown reduzido (segundos) quando o jogador acerta um Parry perfeito.")]
    public float parrySuccessCooldown = 0.50f;

    [Tooltip("Cooldown maior (segundos) quando o escudo quebra bloqueando ataques fora da janela de Parry.")]
    public float shieldGuardBreakCooldown = 2.6f;

    [Tooltip("Penalidade de duração (segundos) consumida do escudo a cada projétil bloqueado fora da janela de Parry.")]
    public float shieldBlockTimePenalty = 0.55f;

    [Tooltip("Multiplicador de velocidade de movimento enquanto segura o escudo.")]
    [Range(0f, 1f)]
    public float shieldMoveSpeedMultiplier = 0.55f;

    [Tooltip("Trava totalmente o movimento do player durante o escudo giratório?")]
    public bool lockPlayerMovementDuringShield = false;

    private Vector3 shieldDirection;
    private const float ChainSeekRadius = 7f;
    private Collider chainTarget;

    [Tooltip("Tecla alternativa (além do Botão Direito do Mouse) para ativar o Escudo Giratório.")]
    public KeyCode shieldAlternateKey = KeyCode.None;

    [Header("Cursor")]
    [Tooltip("Mantém o cursor do mouse sempre visível e destravado enquanto a Glaive estiver equipada.")]
    public bool alwaysShowCursorWhenEquipped = true;

    [Header("Antecipação e Timing de Arremesso")]
    [Tooltip("Nome do estado de ataque/arremesso no Animator (para sincronizar o ponto de soltura).")]
    public string attackStateName = "Attack1";

    [Tooltip("Se verdadeiro, soltar antes de a Glaive estar armada cancela o ataque (estilo arco).")]
    public bool requireDrawReadyEvent = true;

    [Tooltip("Momento normalizado (0..1) do evento ThrowBoomerang (fallback caso o evento seja pulado em transições).")]
    [Range(0.1f, 0.9f)]
    public float releaseNormalizedTime = 0.352f;

    [Tooltip("Ponto normalizado (0..1) onde a antecipação segura a pose armada antes do evento ThrowBoomerang.")]
    [Range(0.1f, 0.85f)]
    public float holdAtApexNormalizedTime = 0.30f;

    [Tooltip("Tempo máximo (segundos) que o jogador pode segurar o carregamento antes do arremesso automático.")]
    public float maxHoldDuration = 1.5f;

    [Tooltip("Velocidade inicial antes de BoomerangDrawReady (1.0 garante que um clique rápido solte antes do evento e cancele).")]
    public float initialAnticipationSpeed = 1.0f;

    [Tooltip("Velocidade após soltar logo depois de BoomerangDrawReady para concluir rapidamente até ThrowBoomerang.")]
    public float quickTapAnticipationSpeed = 2.85f;

    [Tooltip("Velocidade mínima da antecipação enquanto o jogador segura para carregar o arremesso.")]
    public float chargeHoldAnticipationSpeed = 0.25f;

    [Tooltip("Velocidade após soltar um ataque carregado para cruzar o evento ThrowBoomerang e concluir a animação.")]
    public float throwFollowThroughSpeed = 1.65f;

    [Tooltip("Janela após BoomerangDrawReady em que a soltura ainda usa velocidade acelerada de tirinho rápido.")]
    public float quickReleaseAfterCommitWindow = 0.28f;

    [Header("Indicador de Alcance no Chão")]
    [Tooltip("Cor do indicador translúcido no chão mostrando direção e alcance do arremesso.")]
    public Color aimIndicatorColor = new Color(0.05f, 0.75f, 1f, 0.22f);
    [Min(0.1f)] public float aimIndicatorWidth = 0.9f;
    [Min(0f)] public float aimIndicatorGroundOffset = 0.04f;
    [Tooltip("Se verdadeiro, mostra o indicador no chão apenas enquanto estiver segurando/carregando o arremesso (como a Pistola).")]
    public bool showAimIndicatorOnlyWhileAttacking = true;

    // ─── Referências Internas da Hierarquia do Modelo (boomerang.fbx) ─────────
    [Header("Referências da Hierarquia do Modelo (Auto-Bind)")]
    public Transform visualPivot;
    public Transform modelRoot;
    public Transform anelCentral;
    public Transform baseLaminaSuperior;
    public Transform baseLaminaInferior;
    public Transform piramideSuperior;
    public Transform piramideBrancaSuperior;
    public Transform piramideInferior;
    public Transform piramideBrancaInferior;

    // ─── Módulos de VFX ───────────────────────────────────────────────────────
    [Header("Módulos de VFX (Auto-Configurados)")]
    public BoomerangAirSpinVFX airSpinVFX;
    public BoomerangElectricCrystalVFX electricCrystalVFX;
    public BoomerangEchoVFX echoVFX;
    public BoomerangShieldVFX shieldVFX;

    // ─── SFX do Bumerangue ────────────────────────────────────────────────────
    [Header("SFX do Bumerangue")]
    public AudioClip sfxArmando;
    public AudioClip sfxGuardando;
    public AudioClip sfxSegurandoParaLancar;
    public AudioClip sfxJogando;
    public AudioClip sfxGirandoCurto;
    public AudioClip sfxGirandoMedio;
    public AudioClip sfxGirandoLongo;
    public AudioClip sfxVoltandoParaMao;
    public AudioClip sfxRefletirInicio;
    public AudioClip sfxRefletirGiroLoop;
    public AudioClip[] sfxRefletiuVariacoes;
    [Range(0f, 1.5f)] public float sfxMasterVolume = 0.85f;

    // ─── Referências do Player ────────────────────────────────────────────────
    private AudioSource sfxOneShotSource;
    private AudioSource sfxLoopSource;
    private float currentLoopBaseVolume = 0.8f;
    private int lastReflectSfxIndex = -1;
    private Player_WeaponManager weaponManager;
    private PlayerM playerMovement;
    private PlayerAttributesOffensive offensiveStats;
    private Tier4EffectManager tier4EffectManager;
    private Animator playerAnimator;
    private Transform rightHandAnchor;
    private Transform backSpineAnchor;
    private WeaponOffset weaponOffset;
    private ItemFloat itemFloat;

    // ─── Variáveis de Execução da Máquina de Estados ─────────────────────────
    private float currentChargeTime;
    private float currentCharge01;
    private float chargeSpinAngle;
    private Vector3 flightVelocity;
    private Vector3 throwOriginPos;
    private float targetFlightDistance;
    private float travelledDistance;
    private float currentReturnSpeed;
    private int bouncesRemaining;
    private int piercingRemaining;
    private float stateElapsedTime;
    private bool isDrawnInHand;
    private bool isWindupThrowPending;
    private bool hasCommittedDraw;
    private float drawCommitTime;
    private float fullChargeReachedAt = -1f;
    private bool isPerfectChargeThrow;
    private bool isReleaseRequested;
    private bool isQuickTapRelease;
    private bool animEventReleaseSignaled;
    private bool passedEventWhileHolding;
    private float releaseWaitElapsed;
    private float shieldNextAllowedTime = -999f;
    private float shieldTimeConsumed = 0f;
    private bool shieldScoredParry = false;
    private bool shieldGuardBroken = false;
    private bool requireShieldReleaseBeforeReactivate = false;
    private bool aimCursorOverrideActive;
    private GameObject aimIndicatorObject;
    private Transform aimIndicatorTransform;
    private Mesh aimIndicatorMesh;
    private Material aimIndicatorMaterial;
    private Vector3 cachedIndicatorOrigin;
    private Vector3 cachedIndicatorDirection;
    private readonly List<Vector3> indicatorVertices = new List<Vector3>();
    private readonly List<Color> indicatorColors = new List<Color>();
    private readonly List<int> indicatorTriangles = new List<int>();
    private float cachedIndicatorRange = -1f;
    private float cachedIndicatorWidth = -1f;
    private float cachedIndicatorCharge = -1f;

    private bool IsElectricCrystalActive => enableElectricCrystalVariant || (tier4EffectManager != null && tier4EffectManager.HasEffect(Tier4EffectType.Boomerang_ElectricCrystal));
    private bool IsTranslucentClonesActive => enableTranslucentClonesOnReturn || (tier4EffectManager != null && tier4EffectManager.HasEffect(Tier4EffectType.Boomerang_TranslucentClones));
    private bool IsBounceEchoActive => enableBounceEchoSpawning || (tier4EffectManager != null && tier4EffectManager.HasEffect(Tier4EffectType.Boomerang_BounceEcho));
    private bool IsShieldParalysisActive => enableShieldMeleeParalysis || (tier4EffectManager != null && tier4EffectManager.HasEffect(Tier4EffectType.Boomerang_ShieldParalysis));

    public bool IsFlyingKiteActive => forceFlyingKiteSynergy || HasSynergyEquipped("combo_flying_kite");
    public bool IsLazyFarmerActive => forceLazyFarmerSynergy || HasSynergyEquipped("combo_lazy_farmer");
    public bool IsYoyoGlaiveActive => forceYoyoGlaiveSynergy || HasSynergyEquipped("combo_yoyo_glaive");

    private int currentThrowBounceIndex = 0;
    private float kiteAttackSpeedBoostTimer = 0f;

    public bool HasSynergyEquipped(string recipeId)
    {
        if (string.IsNullOrEmpty(recipeId)) return false;
        InfusionManager im = GetComponentInParent<InfusionManager>() ?? GetComponentInChildren<InfusionManager>();
        if (im == null && weaponManager != null) im = weaponManager.GetComponentInParent<InfusionManager>();
        if (im == null) im = FindFirstObjectByType<InfusionManager>();
        return im != null && im.HasActiveSynergy(recipeId);
    }

    private readonly HashSet<int> hitTargetsThisPhase = new HashSet<int>();
    private int hitCasuloThisThrowId = -1;
    private readonly Dictionary<int, float> hitCooldowns = new Dictionary<int, float>();
    public bool HoldingUltimateTip { get; set; }
    private bool isUltimateEnergizedThrow;
    private Action<Vector3> onUltimateThrowArrived;
    private Action onUltimateThrowCancelled;

    // Propriedades públicas da Máquina de Estados / Física
    public float ChargeNormalized => Mathf.Clamp01(currentCharge01);
    public bool IsInParryWindow => currentState == BoomerangState.SpinningShield && stateElapsedTime <= parryWindowDuration;
    public bool IsShieldOnCooldown => Time.time < shieldNextAllowedTime;
    public bool IsInAir => currentState == BoomerangState.Throw || currentState == BoomerangState.Returning;
    public bool IsUltimateEnergizedThrowActive => isUltimateEnergizedThrow;
    public int BouncesRemaining { get => bouncesRemaining; set => bouncesRemaining = value; }
    public Vector3 FlightVelocity { get => flightVelocity; set => flightVelocity = value; }
    public float StateElapsedTime => stateElapsedTime;
    public Vector3 GetCurrentBladeWorldPosition() => transform.position;

    private const string ThrowAnimationLayer = "Base Layer";
    private const string FootworkLayer = "Glaive Footwork";
    private static readonly int FootworkX = Animator.StringToHash("FootworkX");
    private static readonly int FootworkZ = Animator.StringToHash("FootworkZ");
    private const float DrawReadyClipTime = 0.16666667f;
    private const float DrawReadyNormalizedTime = 0.135f;
    private static readonly int AnimTriggerDraw = Animator.StringToHash("DrawWeapon");
    private static readonly int AnimTriggerHolster = Animator.StringToHash("HolsterWeapon");
    private static readonly int AnimBoolIsDefending = Animator.StringToHash("IsDefending");
    private static readonly int AnimBoolIsReloading = Animator.StringToHash("IsReloading");
    private static readonly int AnimBoolIsCharging = Animator.StringToHash("IsCharging");
    private static readonly int AnimFloatAttackSpeed = Animator.StringToHash("AttackSpeed");
    private static readonly int AnimFloatLocomotionSpeed = Animator.StringToHash("LocomotionSpeed");

    private void Awake()
    {
        weaponOffset = GetComponent<WeaponOffset>();
        itemFloat = GetComponent<ItemFloat>();

        BindAndNormalizeModelHierarchy();
        InitializeVFXModules();
    }

    private void Start()
    {
        if (IsInLobbyRack())
            return;

        TryBindPlayerReferences();

        if (IsEquippedByPlayer())
        {
            // Começa empunhado na mão por padrão (salvo se o WeaponManager já tiver mandado guardar nas costas)
            if (weaponManager == null || weaponManager.isWeaponDrawn)
            {
                EquipInHandImmediate();
            }
            else
            {
                currentState = BoomerangState.Stowed;
                isDrawnInHand = false;
                AttachToBackImmediate();
            }
        }
    }

    /// <summary>
    /// Localiza automaticamente as partes do boomerang.fbx (anel_central, base_lamina_superior/inferior,
    /// piramide_superior/inferior) e corrige o offset Y=150 nativo do Blockbench dentro de um VisualPivot.
    /// </summary>
    public void BindAndNormalizeModelHierarchy()
    {
        if (visualPivot == null || !visualPivot.IsChildOf(transform))
        {
            Transform existingPivot = transform.Find("VisualPivot");
            if (existingPivot != null)
            {
                visualPivot = existingPivot;
            }
        }

        if (modelRoot == null || !modelRoot.IsChildOf(transform))
        {
            modelRoot = FindChildRecursive(transform, "boomerang");
        }

        // Caso o prefab tenha sido criado sem o modelo filho, tenta carregar de Resources
        if (modelRoot == null)
        {
            GameObject fallbackModel = Resources.Load<GameObject>("BoomerangModel");
            if (fallbackModel != null)
            {
                GameObject inst = Instantiate(fallbackModel, transform);
                inst.name = "boomerang";
                modelRoot = inst.transform;
            }
        }

        if (visualPivot == null)
        {
            GameObject pivotGO = new GameObject("VisualPivot");
            pivotGO.transform.SetParent(transform, false);
            pivotGO.transform.localPosition = Vector3.zero;
            pivotGO.transform.localRotation = Quaternion.identity;
            pivotGO.transform.localScale = Vector3.one;
            visualPivot = pivotGO.transform;

            if (modelRoot != null && modelRoot.parent != visualPivot)
            {
                modelRoot.SetParent(visualPivot, false);
            }
        }

        // O boomerang.fbx exportado do Blockbench possui Lcl Translation = (0, 150, 0) no nó "boomerang".
        // Zeramos a posição local dele dentro do VisualPivot para centralizar o giro exatamente no anel_central!
        if (modelRoot != null)
        {
            if (modelRoot.parent != visualPivot)
            {
                modelRoot.SetParent(visualPivot, false);
            }
            modelRoot.localPosition = Vector3.zero;
            modelRoot.localRotation = Quaternion.identity;
        }

        Transform searchRoot = (modelRoot != null && modelRoot.IsChildOf(transform)) ? modelRoot : transform;
        anelCentral = FindChildRecursive(searchRoot, "anel_central");
        baseLaminaSuperior = FindChildRecursive(searchRoot, "base_lamina_superior");
        baseLaminaInferior = FindChildRecursive(searchRoot, "base_lamina_inferior");
        piramideSuperior = FindChildRecursive(searchRoot, "piramide_superior");
        piramideBrancaSuperior = FindChildRecursive(searchRoot, "piramide_branca_superior");
        piramideInferior = FindChildRecursive(searchRoot, "piramide_inferior");
        piramideBrancaInferior = FindChildRecursive(searchRoot, "piramide_branca_inferior");
    }

    private void InitializeVFXModules()
    {
        if (airSpinVFX == null)
            airSpinVFX = GetComponent<BoomerangAirSpinVFX>() ?? gameObject.AddComponent<BoomerangAirSpinVFX>();

        if (electricCrystalVFX == null)
            electricCrystalVFX = GetComponent<BoomerangElectricCrystalVFX>() ?? gameObject.AddComponent<BoomerangElectricCrystalVFX>();

        if (echoVFX == null)
            echoVFX = GetComponent<BoomerangEchoVFX>() ?? gameObject.AddComponent<BoomerangEchoVFX>();

        if (shieldVFX == null)
            shieldVFX = GetComponent<BoomerangShieldVFX>() ?? gameObject.AddComponent<BoomerangShieldVFX>();

        Transform spinTarget = (visualPivot != null && visualPivot.IsChildOf(transform)) ? visualPivot : ((modelRoot != null && modelRoot.IsChildOf(transform)) ? modelRoot : transform);
        Transform upperTip = (piramideSuperior != null && piramideSuperior.IsChildOf(transform)) ? piramideSuperior : transform;
        Transform lowerTip = (piramideInferior != null && piramideInferior.IsChildOf(transform)) ? piramideInferior : transform;

        airSpinVFX.Initialize(spinTarget, upperTip, lowerTip);
        electricCrystalVFX.Initialize(piramideSuperior, piramideInferior, baseLaminaSuperior, baseLaminaInferior);
        echoVFX.Initialize(spinTarget);
        shieldVFX.Initialize(spinTarget);
        shieldVFX.enableMeleeParalysisUpgrade = IsShieldParalysisActive;
    }

    private void TryBindPlayerReferences()
    {
        if (weaponManager == null)
        {
            weaponManager = GetComponentInParent<Player_WeaponManager>();
            if (weaponManager == null)
            {
                GameObject playerGO = GameObject.FindGameObjectWithTag("Player");
                if (playerGO != null)
                    weaponManager = playerGO.GetComponent<Player_WeaponManager>() ?? playerGO.GetComponentInChildren<Player_WeaponManager>();
            }
        }

        if (weaponManager != null)
        {
            playerMovement = weaponManager.GetComponent<PlayerM>() ?? weaponManager.GetComponentInParent<PlayerM>();
            offensiveStats = weaponManager.GetComponent<PlayerAttributesOffensive>() ?? weaponManager.GetComponentInParent<PlayerAttributesOffensive>() ?? PlayerAttributesOffensive.Instance;
            tier4EffectManager = weaponManager.GetComponentInChildren<Tier4EffectManager>() ?? weaponManager.GetComponentInParent<Tier4EffectManager>();
            rightHandAnchor = weaponManager.rightHand;
            playerAnimator = weaponManager.playerAnimator;

            if (backSpineAnchor == null)
            {
                Transform searchRoot = weaponManager.transform;
                backSpineAnchor = FindChildRecursive(searchRoot, "mixamorig:Spine2")
                               ?? FindChildRecursive(searchRoot, "mixamorig:Spine1")
                               ?? FindChildRecursive(searchRoot, "Spine2");
            }
        }
    }

    private bool IsInLobbyRack()
    {
        return GetComponentInParent<WeaponRack>() != null;
    }

    private bool IsEquippedByPlayer()
    {
        if (IsInLobbyRack() || weaponManager == null) return false;
        if (weaponManager.currentWeapon != null)
            return weaponManager.currentWeapon == gameObject;
        return transform.parent != null && (transform.parent.name.Contains("RightHand") || transform.parent.name.Contains("Spine"));
    }

    private void OnDisable()
    {
        if (isUltimateEnergizedThrow)
        {
            Action cancelCb = onUltimateThrowCancelled;
            isUltimateEnergizedThrow = false;
            onUltimateThrowArrived = null;
            onUltimateThrowCancelled = null;
            cancelCb?.Invoke();
        }
        if (currentState == BoomerangState.SpinningShield)
            SetState(BoomerangState.Charging);
        if (isWindupThrowPending) CancelAttackAnticipation();
        else StopThrowAnimation();
        SetFootworkWeight(0f, 1f);
        StopLoopSfx();
        ClearThrowMovementLock();
        RestoreAimCursor();
        if (aimIndicatorObject != null) aimIndicatorObject.SetActive(false);
    }

    private void OnDestroy()
    {
        if (aimIndicatorMesh != null) Destroy(aimIndicatorMesh);
        if (aimIndicatorMaterial != null) Destroy(aimIndicatorMaterial);
        if (aimIndicatorObject != null) Destroy(aimIndicatorObject);
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (hasFocus && !IsInLobbyRack() && IsEquippedByPlayer())
        {
            UpdateAimCursor();
        }
    }

    private void UpdateAimCursor()
    {
        if (AimSettings.IsGameplayUIOpen())
            return;

        if (alwaysShowCursorWhenEquipped || AimSettings.IsMouseAim)
        {
            aimCursorOverrideActive = true;
            AimSettings.ShowAimCursor();
        }
        else
        {
            RestoreAimCursor();
        }
    }

    private void RestoreAimCursor()
    {
        if (!aimCursorOverrideActive) return;

        AimSettings.HideAimCursorIfNoUI();
        aimCursorOverrideActive = false;
    }

    private void Update()
    {
        if (IsInLobbyRack())
            return;

        TryBindPlayerReferences();
        if (!IsEquippedByPlayer())
        {
            if (isWindupThrowPending)
                CancelAttackAnticipation();
            else
                ClearThrowMovementLock();
            StopLoopSfx();
            RestoreAimCursor();
            if (aimIndicatorObject != null) aimIndicatorObject.SetActive(false);
            return;
        }

        if (HoldingUltimateTip) return;
        UpdateAimCursor();
        UpdateLoopSfxVolume();

        if (itemFloat != null && itemFloat.enabled)
            itemFloat.enabled = false;

        float dt = Time.deltaTime;
        stateElapsedTime += dt;

        if (kiteAttackSpeedBoostTimer > 0f)
        {
            kiteAttackSpeedBoostTimer -= dt;
        }

        // Sincroniza flag de upgrade Tier 4 no módulo de escudo
        if (shieldVFX != null)
            shieldVFX.enableMeleeParalysisUpgrade = IsShieldParalysisActive;

        // Atalhos rápidos no Editor para testar variantes em tempo real (Ctrl + 1 / 2 / 3)
#if UNITY_EDITOR
        if (Input.GetKey(KeyCode.LeftControl))
        {
            if (Input.GetKeyDown(KeyCode.Alpha1))
            {
                enableElectricCrystalVariant = !enableElectricCrystalVariant;
                Debug.Log($"[BoomerangWeapon] Variante 1 (Cristal Desacoplante Elétrico): {enableElectricCrystalVariant}");
            }
            if (Input.GetKeyDown(KeyCode.Alpha2))
            {
                enableTranslucentClonesOnReturn = !enableTranslucentClonesOnReturn;
                Debug.Log($"[BoomerangWeapon] Variante 2 (Clones Translúcidos na Volta): {enableTranslucentClonesOnReturn}");
            }
            if (Input.GetKeyDown(KeyCode.Alpha3))
            {
                enableShieldMeleeParalysis = !enableShieldMeleeParalysis;
                Debug.Log($"[BoomerangWeapon] Upgrade Melee (Escudo Paralisia): {enableShieldMeleeParalysis}");
            }
        }
#endif

        if (useBuiltInStateAndPhysics)
        {
            HandleBuiltInInputs(dt);
        }

        UpdateCurrentStateVisualsAndLogic(dt);
        UpdateFootwork(dt);
        EnforceMovementAndAnimatorInvariants();
        UpdateGroundAimIndicator();

        if (echoVFX != null)
        {
            echoVFX.UpdateEchoes(dt);
        }
    }

    // =========================================================================
    // MÁQUINA DE ESTADOS — TRANSIÇÕES E VISUAIS
    // =========================================================================

    /// <summary>
    /// Muda o estado do Bumerangue na Máquina de Estados e configura automaticamente
    /// todos os encaixes visuais (Costas, Mão, Ar, Escudo), animações e VFX.
    /// Pode ser chamado diretamente pela lógica de física ou combate.
    /// </summary>
    public void SetState(BoomerangState newState)
    {
        if (currentState == newState && stateElapsedTime > 0.01f)
            return;

        BoomerangState previousState = currentState;
        ExitStateVisuals(previousState, newState);

        currentState = newState;
        stateElapsedTime = 0f;

        EnterStateVisuals(newState, previousState);
        OnStateChanged?.Invoke(previousState, newState);
    }

    private void ExitStateVisuals(BoomerangState exitingState, BoomerangState nextState)
    {
        switch (exitingState)
        {
            case BoomerangState.SpinningShield:
                StopLoopSfx();
                if (shieldVFX != null) shieldVFX.SetShieldActive(false);
                SetAnimatorBoolSafe(AnimBoolIsDefending, false);
                SetAnimatorBoolSafe(AnimBoolIsReloading, false);
                ClearThrowMovementLock();

                float appliedCooldown = shieldGuardBroken
                    ? shieldGuardBreakCooldown
                    : (shieldScoredParry ? parrySuccessCooldown : shieldCooldown);
                shieldNextAllowedTime = Time.time + Mathf.Max(0.1f, appliedCooldown);
                shieldTimeConsumed = 0f;
                shieldScoredParry = false;
                shieldGuardBroken = false;
                break;

            case BoomerangState.Charging:
                StopLoopSfx();
                SetAnimatorBoolSafe(AnimBoolIsCharging, false);
                if (nextState != BoomerangState.Throw && isWindupThrowPending)
                    CancelAttackAnticipation();
                else
                    ResetAttackAnticipation();
                ClearThrowMovementLock();
                if (airSpinVFX != null)
                    airSpinVFX.ResetChargeVisual();
                chargeSpinAngle = 0f;
                break;

            case BoomerangState.Throw:
            case BoomerangState.Returning:
                StopLoopSfx();
                if (airSpinVFX != null) airSpinVFX.SetAirSpinActive(false);
                if (echoVFX != null) echoVFX.SetEchoEmission(false, false);
                break;
        }
    }

    private void EnterStateVisuals(BoomerangState enteringState, BoomerangState previousState)
    {
        switch (enteringState)
        {
            case BoomerangState.Stowed:
                // Preso nas costas do astronauta (animação Astronaut_guardando_boomerang)
                ClearThrowMovementLock();
                if (IsInAttackAnimationState()) StopThrowAnimation();
                StopLoopSfx();
                isDrawnInHand = false;
                if (electricCrystalVFX != null) electricCrystalVFX.SnapCoupledImmediate();
                if (airSpinVFX != null) airSpinVFX.SetAirSpinActive(false);
                if (shieldVFX != null) shieldVFX.SetShieldActive(false);
                if (echoVFX != null) echoVFX.SetEchoEmission(false, false);

                if (previousState != BoomerangState.Stowed)
                {
                    TriggerPlayerAnimation(AnimTriggerHolster);
                    PlayOneShotSfx(sfxGuardando, 0.9f);
                }
                AttachToBackImmediate();
                break;

            case BoomerangState.Charging:
                // Na mão direita do astronauta carregando o arremesso
                StopLoopSfx();
                if (!isDrawnInHand || previousState == BoomerangState.Stowed)
                {
                    if (!isWindupThrowPending)
                        TriggerPlayerAnimation(AnimTriggerDraw);
                    if (previousState == BoomerangState.Stowed)
                    {
                        PlayOneShotSfx(sfxArmando, 0.9f);
                    }
                }
                isDrawnInHand = true;
                AttachToHandImmediate();
                if (electricCrystalVFX != null) electricCrystalVFX.SnapCoupledImmediate();
                if (airSpinVFX != null) airSpinVFX.SetAirSpinActive(false);
                if (shieldVFX != null) shieldVFX.SetShieldActive(false);
                SetAnimatorBoolSafe(AnimBoolIsCharging, isWindupThrowPending);
                break;

            case BoomerangState.Throw:
                // Arremessos iniciados por script também podem tocar a animação de soltura.
                hitTargetsThisPhase.Clear();
                chainTarget = null;
                hitCooldowns.Clear();
                hitCasuloThisThrowId = -1;
                ClearThrowMovementLock();
                SetAnimatorFloatSafe(AnimFloatAttackSpeed, throwFollowThroughSpeed * GetAttackSpeedMultiplier());
                if (!IsInAttackAnimationState())
                    PlayThrowAnimation();

                DetachIntoWorldSpace();
                StartLoopSfx(GetSpinClipForCharge(currentCharge01), 0.78f, true);

                float areaMult = GetPlayerAreaMultiplier();
                if (airSpinVFX != null)
                {
                    airSpinVFX.SetRadiusMultiplier(IsElectricCrystalActive ? areaMult * 1.4f : areaMult);
                    airSpinVFX.SetAirSpinActive(!isUltimateEnergizedThrow);
                }

                if (electricCrystalVFX != null)
                {
                    electricCrystalVFX.SetDecoupledState(!isUltimateEnergizedThrow && IsElectricCrystalActive, areaMult);
                }

                if (echoVFX != null)
                {
                    echoVFX.SetEchoEmission(!isUltimateEnergizedThrow && IsTranslucentClonesActive, false);
                }
                break;

            case BoomerangState.Returning:
                chainTarget = null;
                // Voltando para o jogador com DynamicHoming e Clones Translúcidos na Volta
                hitTargetsThisPhase.Clear();
                hitCooldowns.Clear();
                DetachIntoWorldSpace();
                StartLoopSfx(sfxVoltandoParaMao, 0.88f, true);

                if (airSpinVFX != null)
                    airSpinVFX.SetAirSpinActive(true);

                if (echoVFX != null)
                    echoVFX.SetEchoEmission(IsTranslucentClonesActive, true);

                currentReturnSpeed = Mathf.Min(Mathf.Max(returnHomingSpeed, flightVelocity.magnitude) * Mathf.Lerp(1f, GetAttackSpeedMultiplier(), 0.4f), 28f);

                // Inverte imediatamente qualquer velocidade residual para frente ao atingir a distância limite,
                // evitando ultrapassar a ponta da marcação no chão antes de iniciar o retorno
                if (weaponManager != null)
                {
                    Vector3 toPlayerAtTurn = (weaponManager.transform.position + Vector3.up * 1.1f) - transform.position;
                    toPlayerAtTurn.y = 0f;
                    if (toPlayerAtTurn.sqrMagnitude > 0.001f)
                    {
                        Vector3 backDir = toPlayerAtTurn.normalized;
                        if (Vector3.Dot(flightVelocity, backDir) <= 0.1f)
                        {
                            Vector3 sideDir = Vector3.Cross(Vector3.up, backDir).normalized;
                            flightVelocity = (backDir * 0.94f + sideDir * 0.34f).normalized * currentReturnSpeed;
                        }
                    }
                }
                break;

            case BoomerangState.SpinningShield:
                // Escudo Giratório Defensivo ao redor do corpo do player (Astronaut_defense)
                ClearThrowMovementLock();
                if (IsInAttackAnimationState()) StopThrowAnimation();
                if (weaponManager != null) weaponManager.ReadyGlaiveForAction();
                isDrawnInHand = true;
                DetachIntoWorldSpace();
                PlayOneShotSfx(sfxRefletirInicio, 0.95f);
                StartLoopSfx(sfxRefletirGiroLoop != null ? sfxRefletirGiroLoop : sfxRefletirInicio, 0.78f, true);

                if (electricCrystalVFX != null)
                    electricCrystalVFX.SnapCoupledImmediate();

                if (airSpinVFX != null)
                    airSpinVFX.SetAirSpinActive(false);

                if (echoVFX != null)
                    echoVFX.SetEchoEmission(false, false);

                if (shieldVFX != null)
                    shieldVFX.SetShieldActive(true, true);

                hitTargetsThisPhase.Clear();
                shieldTimeConsumed = 0f;
                shieldScoredParry = false;
                shieldGuardBroken = false;

                SetAnimatorBoolSafe(AnimBoolIsDefending, true);
                SetAnimatorBoolSafe(AnimBoolIsReloading, true);

                UpdateShieldAim();
                break;
        }
    }

    // =========================================================================
    // ENCAIXES VISUAIS: MÃO DIREITA, COSTAS E MUNDO
    // =========================================================================

    /// <summary>
    /// Coloca a Glaive já pronta na mão do astronauta (estado Charging), evitando iniciar guardada nas costas.
    /// </summary>
    public void EquipInHandImmediate()
    {
        currentState = BoomerangState.Charging;
        stateElapsedTime = 0f;
        isDrawnInHand = true;
        isWindupThrowPending = false;
        hasCommittedDraw = false;
        isReleaseRequested = false;
        isQuickTapRelease = false;
        animEventReleaseSignaled = false;
        passedEventWhileHolding = false;
        currentChargeTime = 0f;
        currentCharge01 = 0f;
        TryBindPlayerReferences();
        ClearThrowMovementLock();
        AttachToHandImmediate();
        SetAnimatorBoolSafe(AnimBoolIsCharging, false);
        SetAnimatorBoolSafe(AnimBoolIsDefending, false);
        SetAnimatorBoolSafe(AnimBoolIsReloading, false);
        SetAnimatorFloatSafe(AnimFloatAttackSpeed, 1f);
    }

    /// <summary>
    /// Prende o bumerangue visualmente na mão direita do astronauta (mixamorig:RightHand / Hand_Hitbx).
    /// </summary>
    public void AttachToHandImmediate()
    {
        TryBindPlayerReferences();
        if (weaponOffset != null)
        {
            weaponOffset.isStowedOnBack = false;
            weaponOffset.disableEditorLiveHandSnap = false;
        }

        SnapToHandPose();

        if (visualPivot != null)
        {
            chargeSpinAngle = 0f;
            visualPivot.localPosition = Vector3.zero;
            visualPivot.localRotation = Quaternion.identity;
        }
    }

    private void SnapToHandPose()
    {
        if (rightHandAnchor == null) return;
        if (transform.parent != rightHandAnchor)
            transform.SetParent(rightHandAnchor, false);

        transform.localPosition = weaponOffset != null ? weaponOffset.equipPosition : handMountPosition;
        transform.localEulerAngles = weaponOffset != null ? weaponOffset.equipRotation : handMountRotation;
        ApplyCompensatedScale(rightHandAnchor, equippedWorldScale);
    }

    /// <summary>
    /// Prende o bumerangue visualmente nas costas do astronauta (mixamorig:Spine2).
    /// </summary>
    public void AttachToBackImmediate()
    {
        TryBindPlayerReferences();
        if (weaponOffset != null)
        {
            weaponOffset.isStowedOnBack = true;
            weaponOffset.disableEditorLiveHandSnap = false;
        }

        SnapToBackPose();

        if (visualPivot != null)
        {
            chargeSpinAngle = 0f;
            visualPivot.localPosition = Vector3.zero;
            visualPivot.localRotation = Quaternion.identity;
        }
    }

    private void SnapToBackPose()
    {
        Transform targetBack = backSpineAnchor != null ? backSpineAnchor : rightHandAnchor;
        if (targetBack == null) return;
        if (transform.parent != targetBack)
            transform.SetParent(targetBack, false);

        transform.localPosition = weaponOffset != null ? weaponOffset.stowedBackPosition : backMountPosition;
        transform.localEulerAngles = weaponOffset != null ? weaponOffset.stowedBackRotation : backMountRotation;
        ApplyCompensatedScale(targetBack, equippedWorldScale);
    }

    private void ApplyCompensatedScale(Transform parentAnchor, Vector3 desiredWorldScale)
    {
        Vector3 pLossy = parentAnchor.lossyScale;
        float sx = Mathf.Abs(pLossy.x) > 0.0001f ? desiredWorldScale.x / pLossy.x : desiredWorldScale.x;
        float sy = Mathf.Abs(pLossy.y) > 0.0001f ? desiredWorldScale.y / pLossy.y : desiredWorldScale.y;
        float sz = Mathf.Abs(pLossy.z) > 0.0001f ? desiredWorldScale.z / pLossy.z : desiredWorldScale.z;
        transform.localScale = new Vector3(sx, sy, sz);
    }

    private void LateUpdate()
    {
        if (IsInLobbyRack() || !IsEquippedByPlayer()) return;

        UpdateAimCursor();

        // Garante que a Glaive permaneça 100% colada na mão (ou nas costas) após o Animator atualizar os ossos
        if (currentState == BoomerangState.Charging)
        {
            SnapToHandPose();
            if (isWindupThrowPending && rightHandAnchor && visualPivot && weaponManager)
            {
                // Keep the entire spin in a plane tangent to the outside of the torso.
                Transform body = weaponManager.transform;
                Vector3 normal = (body.right + body.forward * 0.6f + Vector3.up * 0.12f).normalized;
                Vector3 chest = body.position + Vector3.up * 1.18f;
                float clearance = Vector3.Dot(rightHandAnchor.position - chest, normal);
                transform.position = rightHandAnchor.position + normal * Mathf.Max(0f, 0.45f - clearance);
                transform.rotation = Quaternion.LookRotation(normal, Vector3.up);
            }
        }
        else if (currentState == BoomerangState.Stowed)
        {
            SnapToBackPose();
        }
    }

    /// <summary>
    /// Desacopla o bumerangue do esqueleto do player para voar livremente no mundo ou girar como escudo.
    /// </summary>
    public void DetachIntoWorldSpace()
    {
        if (weaponOffset != null)
        {
            weaponOffset.disableEditorLiveHandSnap = true;
        }

        Vector3 worldPos = transform.position;
        if (weaponManager != null && Vector3.Distance(worldPos, weaponManager.transform.position) > 4f && currentState != BoomerangState.Returning)
        {
            worldPos = weaponManager.transform.position + Vector3.up * 1.1f + weaponManager.transform.forward * 0.6f;
        }

        Vector3 flyDir = flightVelocity.sqrMagnitude > 0.001f ? flightVelocity.normalized : (weaponManager != null ? weaponManager.transform.forward : transform.forward);
        flyDir.y = 0f;
        if (flyDir.sqrMagnitude < 0.001f) flyDir = Vector3.forward;

        transform.SetParent(null, true);
        transform.position = worldPos;
        transform.rotation = OutboundRotation(flyDir);
        transform.localScale = equippedWorldScale;
    }

    // =========================================================================
    // ATUALIZAÇÃO POR FRAME DOS VISUAIS E PROTÓTIPO DE FÍSICA
    // =========================================================================

    private void UpdateCurrentStateVisualsAndLogic(float dt)
    {
        switch (currentState)
        {
            case BoomerangState.Stowed:
                // Mantém encaixado nas costas
                break;

            case BoomerangState.Charging:
                // Na mão carregando o arremesso: giro acelerado da lâmina, inclinação e brilho progressivo
                bool isActivelyCharging = isWindupThrowPending;

                if (isActivelyCharging)
                {
                    // Acelera o giro de 360°/s (início) até 1800°/s (carga total)
                    float spinSpeed = Mathf.Lerp(360f, 1800f, currentCharge01);
                    chargeSpinAngle = (chargeSpinAngle + spinSpeed * dt) % 360f;

                    if (airSpinVFX != null)
                        airSpinVFX.UpdateChargeVisual(currentCharge01, dt);
                }
                else
                {
                    // Em repouso na mão (idle), desacelera suavemente para a orientação padrão
                    chargeSpinAngle = Mathf.MoveTowardsAngle(chargeSpinAngle, 0f, 720f * dt);
                    if (airSpinVFX != null)
                        airSpinVFX.ResetChargeVisual();
                }

                if (visualPivot != null)
                {
                    visualPivot.localRotation = Quaternion.AngleAxis(chargeSpinAngle, Vector3.forward);
                }

                if (useBuiltInStateAndPhysics)
                    OnChargingUpdate(dt);
                break;

            case BoomerangState.Throw:
                if (!isUltimateEnergizedThrow && airSpinVFX != null)
                    airSpinVFX.UpdateAirSpin(dt, 1f + currentCharge01 * 0.35f);

                if (electricCrystalVFX != null)
                    electricCrystalVFX.UpdateElectricCrystals(dt);

                if (useBuiltInStateAndPhysics)
                    OnThrowPhysicsUpdate(dt);
                break;

            case BoomerangState.Returning:
                if (airSpinVFX != null)
                    airSpinVFX.UpdateAirSpin(dt, 1.2f);

                if (electricCrystalVFX != null)
                {
                    // Quando está quase chegando na mão do player, começa a reacoplar os cristais suavemente
                    Transform playerTr = weaponManager != null ? weaponManager.transform : null;
                    if (playerTr != null && Vector3.Distance(transform.position, playerTr.position + Vector3.up * 1.1f) < 2.2f)
                    {
                        electricCrystalVFX.SetDecoupledState(false, GetPlayerAreaMultiplier());
                    }
                    electricCrystalVFX.UpdateElectricCrystals(dt);
                }

                if (useBuiltInStateAndPhysics)
                    OnReturningPhysicsUpdate(dt);
                break;

            case BoomerangState.SpinningShield:
                Transform playerTransform = weaponManager != null ? weaponManager.transform : transform;
                UpdateShieldAim();
                if (shieldVFX != null)
                {
                    shieldVFX.UpdateShield(playerTransform, dt, IsInParryWindow);
                }

                if (useBuiltInStateAndPhysics)
                    OnSpinningShieldUpdate(dt);
                break;
        }
    }

    // =========================================================================
    // #region PHYSICS_AND_COMBAT_HOOKS
    // (Métodos expansíveis para física vetorial customizada ou desativar useBuiltInStateAndPhysics)
    // =========================================================================

    private void HandleBuiltInInputs(float dt)
    {
        if (isUltimateEnergizedThrow)
            return;

        if (AimSettings.IsGameplayUIOpen())
        {
            if (currentState == BoomerangState.SpinningShield)
                SetState(BoomerangState.Charging);
            if (isWindupThrowPending)
            {
                CancelAttackAnticipation();
            }
            return;
        }

        // Quando o bumerangue está guardado nas costas / não empunhado na mão, ignora cliques e não trava mira
        if (weaponManager != null && !weaponManager.isWeaponDrawn)
        {
            if (isWindupThrowPending)
            {
                CancelAttackAnticipation();
            }
            else if (playerMovement != null && playerMovement.IsPlasmaActionLocked)
            {
                playerMovement.SetPlasmaFiring(false);
            }
            return;
        }

        // Se o jogador der Dash no meio do carregamento ou do escudo, libera imediatamente para não prender velocidade/animação
        if (DashM.Instance != null && DashM.Instance.isDashing)
        {
            if (currentState == BoomerangState.SpinningShield)
            {
                currentChargeTime = 0f;
                currentCharge01 = 0f;
                SetState(BoomerangState.Charging);
                return;
            }
            if (isWindupThrowPending)
            {
                if (!isReleaseRequested)
                {
                    CancelAttackAnticipation();
                }
                else
                {
                    float launchCharge = currentCharge01;
                    isWindupThrowPending = false;
                    hasCommittedDraw = false;
                    isReleaseRequested = false;
                    animEventReleaseSignaled = false;
                    passedEventWhileHolding = false;
                    SetAnimatorBoolSafe(AnimBoolIsCharging, false);
                    ClearThrowMovementLock();
                    SetAnimatorFloatSafe(AnimFloatAttackSpeed, 1f);
                    LaunchThrow(launchCharge);
                }
                return;
            }
        }

        // Tecla G: Alterna entre Stowed (preso nas costas) e empunhado na mão
        if (Input.GetKeyDown(KeyCode.G) && (currentState == BoomerangState.Stowed || (currentState == BoomerangState.Charging && currentChargeTime <= 0.01f)))
        {
            if (currentState == BoomerangState.Stowed)
            {
                currentChargeTime = 0f;
                currentCharge01 = 0f;
                SetState(BoomerangState.Charging);
            }
            else
            {
                SetState(BoomerangState.Stowed);
            }
            return;
        }

        // Botão Direito do Mouse ou Tecla R: Escudo Giratório Defensivo (SpinningShield)
        bool shieldHeld = Input.GetMouseButton(1) || (shieldAlternateKey != KeyCode.None && shieldAlternateKey != KeyCode.R && Input.GetKey(shieldAlternateKey));
        if (!shieldHeld)
        {
            requireShieldReleaseBeforeReactivate = false;
        }

        if (currentState == BoomerangState.SpinningShield)
        {
            bool shieldExpired = (stateElapsedTime + shieldTimeConsumed) >= Mathf.Max(0.25f, shieldMaxDuration);
            if (!shieldHeld || shieldExpired)
            {
                if (shieldExpired) requireShieldReleaseBeforeReactivate = true;
                currentChargeTime = 0f;
                currentCharge01 = 0f;
                SetState(BoomerangState.Charging);
            }
            return;
        }

        bool shieldPressed = Input.GetMouseButtonDown(1) || (shieldAlternateKey != KeyCode.None && shieldAlternateKey != KeyCode.R && Input.GetKeyDown(shieldAlternateKey));
        if ((shieldPressed || shieldHeld) && !Input.GetMouseButton(0) && !isWindupThrowPending && !requireShieldReleaseBeforeReactivate && !IsShieldOnCooldown &&
            (currentState == BoomerangState.Stowed || currentState == BoomerangState.Charging))
        {
            SetState(BoomerangState.SpinningShield);
            return;
        }

        // Botão Esquerdo do Mouse: Inicia antecipação do ataque imediatamente ao clicar;
        // velocidade da antecipação desacelera se segurar para carregar, e solta a Glaive no timing exato ao largar.
        if (currentState == BoomerangState.Stowed || currentState == BoomerangState.Charging)
        {
            if (Input.GetMouseButtonDown(0) && !isWindupThrowPending)
            {
                BeginAttackAnticipation();
            }

            if (isWindupThrowPending && currentState == BoomerangState.Charging)
            {
                UpdateAttackAnticipationAndRelease(dt);
            }
        }
        else if (currentState == BoomerangState.Throw && Input.GetMouseButtonDown(0) && stateElapsedTime > 0.15f)
        {
            // Permite puxar o bumerangue de volta mais cedo clicando novamente
            SetState(BoomerangState.Returning);
        }
    }

    /// <summary>
    /// Chamado via Animation Event BoomerangDrawReady no início da puxada para confirmar o arremesso.
    /// Soltar o clique antes desse ponto cancela a animação sem jogar o bumerangue (comportamento estilo arco).
    /// </summary>
    public void AnimEvent_BoomerangDrawReady()
    {
        if (isWindupThrowPending)
            CommitDraw(currentChargeTime);
    }

    /// <summary>
    /// Chamado via Animation Event ThrowBoomerang no clipe de arremesso no frame exato em que a Glaive deixa a mão.
    /// </summary>
    public void AnimEvent_BoomerangReleasePoint()
    {
        if (!isWindupThrowPending) return;

        // Se chegou direto no ponto de arremesso com o botão ainda pressionado, considera também já armado
        CommitDraw(currentChargeTime);

        if (isReleaseRequested)
        {
            animEventReleaseSignaled = true;
        }
        else
        {
            // Se o evento disparar antes da soltura (ex: ajuste no clipe), segura até o player soltar ou atingir o limite
            passedEventWhileHolding = true;
        }
    }

    private void BeginAttackAnticipation()
    {
        if (weaponManager != null) weaponManager.ReadyGlaiveForAction();
        ResetAttackAnticipation();

        if (IsFlyingKiteActive)
        {
            // Flying Kite: Clicou sai instantâneo sem necessidade de segurar para carregar (estilo ADC kiting)
            currentCharge01 = 1f;
            currentChargeTime = maxChargeTime;
            hasCommittedDraw = true;
            drawCommitTime = 0f;
            isPerfectChargeThrow = true;
            isWindupThrowPending = false;

            if (currentState != BoomerangState.Charging)
            {
                SetState(BoomerangState.Charging);
            }
            else
            {
                SnapToHandPose();
            }

            float atkSpeed = GetAttackSpeedMultiplier();
            SetAnimatorFloatSafe(AnimFloatAttackSpeed, throwFollowThroughSpeed * atkSpeed);
            PlayThrowAnimation();
            LaunchThrow(1.0f);
            return;
        }
        currentChargeTime = 0f;
        currentCharge01 = 0f;
        isWindupThrowPending = true;
        hasCommittedDraw = !requireDrawReadyEvent;
        fullChargeReachedAt = -1f;
        isPerfectChargeThrow = false;

        if (currentState != BoomerangState.Charging)
        {
            SetState(BoomerangState.Charging);
        }
        else
        {
            SnapToHandPose();
        }
        SetAnimatorBoolSafe(AnimBoolIsCharging, true);
        SetAnimatorBoolSafe(AnimBoolIsDefending, false);
        if (playerMovement != null)
        {
            Vector3 aimDir = GetMouseAimDirection();
            RotatePlayerTowardsDirection(aimDir);
            playerMovement.SetBoomerangAim(aimDir, 1f);
        }

        SetAnimatorFloatSafe(AnimFloatAttackSpeed, GetInitialAnticipationSpeed());
        PlayThrowAnimation();
        StartLoopSfx(sfxSegurandoParaLancar, 0.85f, false);
    }

    private void CommitDraw(float commitTime)
    {
        if (hasCommittedDraw) return;
        hasCommittedDraw = true;
        drawCommitTime = commitTime;
    }

    private void UpdateAttackAnticipationAndRelease(float dt)
    {
        bool buttonHeld = Input.GetMouseButton(0);
        if (!isReleaseRequested)
        {
            // A entrada de jogo confirma a carga mesmo se uma transição ou o Animator pular o evento.
            if (!hasCommittedDraw)
            {
                float drawReadyDeadline = DrawReadyClipTime / GetInitialAnticipationSpeed() + 0.05f;
                if (GetAttackStateNormalizedTime() >= DrawReadyNormalizedTime)
                    CommitDraw(currentChargeTime);
                else if (currentChargeTime >= drawReadyDeadline)
                    CommitDraw(drawReadyDeadline);
            }

            if (buttonHeld)
            {
                currentChargeTime += dt;
                float atkMult = GetAttackSpeedMultiplier();
                float effectiveChargeDuration = Mathf.Max(0.12f, maxChargeTime / atkMult);

                // A carga real começa em 0 exatamente no evento BoomerangDrawReady e cresce de forma determinística
                if (hasCommittedDraw)
                {
                    float heldSinceCommit = currentChargeTime - drawCommitTime;
                    currentCharge01 = Mathf.Clamp01(heldSinceCommit / effectiveChargeDuration);
                    if (currentCharge01 >= 0.999f && fullChargeReachedAt < 0f)
                        fullChargeReachedAt = drawCommitTime + effectiveChargeDuration;

                    float effectiveMaxHold = Mathf.Max(drawCommitTime + effectiveChargeDuration + 0.15f,
                        maxHoldDuration / Mathf.Lerp(1f, atkMult, 0.5f));
                    if (currentChargeTime >= effectiveMaxHold)
                    {
                        isPerfectChargeThrow = false;
                        TriggerReleaseSequence(isQuickTap: false);
                    }
                }

                if (!isReleaseRequested)
                    SetAnimatorFloatSafe(AnimFloatAttackSpeed, ComputeHoldAnticipationSpeed());
            }

            if (!buttonHeld)
            {
                if (!hasCommittedDraw)
                {
                    CancelAttackAnticipation();
                    return;
                }

                // Timing perfeito: soltou dentro de 0.30s após atingir carga total (antes do limite automático)
                isPerfectChargeThrow = fullChargeReachedAt >= 0f && (currentChargeTime - fullChargeReachedAt) <= 0.30f;

                float heldAfterCommit = Mathf.Max(0f, currentChargeTime - drawCommitTime);
                bool isFastPostCommit = heldAfterCommit <= quickReleaseAfterCommitWindow;
                TriggerReleaseSequence(isFastPostCommit);
            }
        }

        if (playerMovement != null)
            playerMovement.SetBoomerangAim(GetMouseAimDirection(), 1f);
        if (!isReleaseRequested) return;

        releaseWaitElapsed += dt;
        float attackNorm = GetAttackStateNormalizedTime();
        bool reachedReleaseFallback = attackNorm >= releaseNormalizedTime;
        bool failsafeExpired = releaseWaitElapsed >= (isQuickTapRelease ? 0.28f : 0.30f);

        if (animEventReleaseSignaled || passedEventWhileHolding || reachedReleaseFallback || failsafeExpired)
        {
            float launchCharge = currentCharge01;
            ResetAttackAnticipation();
            SetAnimatorBoolSafe(AnimBoolIsCharging, false);
            ClearThrowMovementLock();
            SetAnimatorFloatSafe(AnimFloatAttackSpeed, throwFollowThroughSpeed * GetAttackSpeedMultiplier());
            LaunchThrow(launchCharge);
        }
    }

    private void ResetAttackAnticipation()
    {
        isWindupThrowPending = false;
        hasCommittedDraw = false;
        drawCommitTime = 0f;
        isReleaseRequested = false;
        isQuickTapRelease = false;
        animEventReleaseSignaled = false;
        passedEventWhileHolding = false;
        releaseWaitElapsed = 0f;
    }

    private void CancelAttackAnticipation()
    {
        ResetAttackAnticipation();
        ClearThrowMovementLock();
        StopLoopSfx();
        currentChargeTime = 0f;
        currentCharge01 = 0f;
        chargeSpinAngle = 0f;

        if (airSpinVFX != null)
        {
            airSpinVFX.ResetChargeVisual();
        }

        if (visualPivot != null)
        {
            visualPivot.localRotation = Quaternion.identity;
        }

        SetAnimatorBoolSafe(AnimBoolIsCharging, false);
        SetAnimatorFloatSafe(AnimFloatAttackSpeed, 1f);
        StopThrowAnimation();
    }

    private float GetInitialAnticipationSpeed()
    {
        return Mathf.Max(0.05f, initialAnticipationSpeed * Mathf.Lerp(1f, GetAttackSpeedMultiplier(), 0.55f));
    }

    private float ComputeHoldAnticipationSpeed()
    {
        // Enquanto ainda não atingiu BoomerangDrawReady, mantém velocidade consistente para o mínimo de segurada estilo arco
        if (!hasCommittedDraw)
        {
            return GetInitialAnticipationSpeed();
        }

        // Após armar em BoomerangDrawReady, desacelera matematicamente enquanto continua segurando
        float timeSinceCommit = Mathf.Max(0f, currentChargeTime - drawCommitTime);
        float slowBlend = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(timeSinceCommit / 0.18f));
        float baseSpeed = Mathf.Lerp(GetInitialAnticipationSpeed(), chargeHoldAnticipationSpeed, slowBlend);

        // Keep the original arm motion alive even near the release pose.
        if (GetAttackStateNormalizedTime() >= holdAtApexNormalizedTime)
            return Mathf.Max(0.08f, baseSpeed * 0.45f);

        return baseSpeed;
    }

    private void TriggerReleaseSequence(bool isQuickTap)
    {
        isReleaseRequested = true;
        isQuickTapRelease = isQuickTap;
        releaseWaitElapsed = 0f;

        float postReleaseSpeed = isQuickTap ? quickTapAnticipationSpeed : throwFollowThroughSpeed;
        SetAnimatorFloatSafe(AnimFloatAttackSpeed, postReleaseSpeed);
    }

    private bool IsInAttackAnimationState()
    {
        return TryGetThrowAnimationState(out _);
    }

    private float GetAttackStateNormalizedTime()
    {
        return TryGetThrowAnimationState(out AnimatorStateInfo state) ? state.normalizedTime : 0f;
    }

    private int GetThrowAnimationLayer()
    {
        return playerAnimator != null && playerAnimator.isActiveAndEnabled
            && playerAnimator.GetLayerIndex(FootworkLayer) >= 0 ? 0
            : -1;
    }

    private bool TryGetThrowAnimationState(out AnimatorStateInfo state)
    {
        state = default;
        int layer = GetThrowAnimationLayer();
        if (layer < 0) return false;
        int attackHash = Animator.StringToHash(ThrowAnimationLayer + "." + attackStateName);
        state = playerAnimator.IsInTransition(layer)
            ? playerAnimator.GetNextAnimatorStateInfo(layer)
            : playerAnimator.GetCurrentAnimatorStateInfo(layer);
        return state.fullPathHash == attackHash;
    }

    private void PlayThrowAnimation()
    {
        int layer = GetThrowAnimationLayer();
        int attackHash = Animator.StringToHash(ThrowAnimationLayer + "." + attackStateName);
        if (layer >= 0 && playerAnimator.HasState(layer, attackHash))
            playerAnimator.CrossFadeInFixedTime(attackHash, 0.06f, layer, 0f);
    }

    private void StopThrowAnimation()
    {
        int layer = GetThrowAnimationLayer();
        if (layer < 0 || !IsInAttackAnimationState()) return;
        bool moving = playerMovement != null && playerMovement.MoveDirection.sqrMagnitude > 0.01f;
        playerAnimator.CrossFadeInFixedTime(moving ? "Running" : "Idle Default State", 0.1f, layer);
    }

    private void UpdateFootwork(float dt)
    {
        bool action = currentState == BoomerangState.SpinningShield || isWindupThrowPending || IsInAttackAnimationState();
        bool moving = playerMovement != null && playerMovement.MoveDirection.sqrMagnitude > 0.01f;
        if (action && moving && GetFootworkLayer() >= 0)
        {
            Vector3 local = weaponManager.transform.InverseTransformDirection(playerMovement.MoveDirection);
            playerAnimator.SetFloat(FootworkX, local.x, 0.06f, dt);
            playerAnimator.SetFloat(FootworkZ, local.z, 0.06f, dt);
        }
        SetFootworkWeight(action && moving ? 1f : 0f, dt * 12f);
    }

    private int GetFootworkLayer()
    {
        return playerAnimator != null && playerAnimator.isActiveAndEnabled ? playerAnimator.GetLayerIndex(FootworkLayer) : -1;
    }

    private void SetFootworkWeight(float target, float maxStep)
    {
        int layer = GetFootworkLayer();
        if (layer >= 0)
            playerAnimator.SetLayerWeight(layer, Mathf.MoveTowards(playerAnimator.GetLayerWeight(layer), target, maxStep));
    }

    private void SetAnimatorFloatSafe(int floatHash, float value)
    {
        if (playerAnimator == null || !playerAnimator.isActiveAndEnabled) return;
        foreach (AnimatorControllerParameter p in playerAnimator.parameters)
        {
            if (p.type == AnimatorControllerParameterType.Float && p.nameHash == floatHash)
            {
                playerAnimator.SetFloat(floatHash, value);
                return;
            }
        }
    }

    private void UpdateShieldAim()
    {
        shieldDirection = GetMouseAimDirection();
        RotatePlayerTowardsDirection(shieldDirection);
        float moveMult = lockPlayerMovementDuringShield ? 0f : shieldMoveSpeedMultiplier;
        if (playerMovement != null)
            playerMovement.SetBoomerangAim(shieldDirection, moveMult);
        SetAnimatorFloatSafe(AnimFloatLocomotionSpeed, moveMult);
    }

    private void ClearThrowMovementLock()
    {
        if (playerMovement != null)
            playerMovement.ClearBoomerangAim();
        SetAnimatorFloatSafe(AnimFloatLocomotionSpeed, 1f);
    }

    /// <summary>
    /// Failsafe por frame: impede que isWindupThrowPending órfão, mira travada ou AttackSpeed=0
    /// fiquem presos após lançar, cancelar, dar Dash ou capturar o bumerangue.
    /// </summary>
    private void EnforceMovementAndAnimatorInvariants()
    {
        if (isWindupThrowPending && !isReleaseRequested && !Input.GetMouseButton(0))
        {
            if (currentState != BoomerangState.Charging || !hasCommittedDraw)
            {
                CancelAttackAnticipation();
            }
            else
            {
                TriggerReleaseSequence(isQuickTap: false);
            }
        }

        if (currentState != BoomerangState.SpinningShield)
        {
            SetAnimatorBoolSafe(AnimBoolIsDefending, false);
            SetAnimatorBoolSafe(AnimBoolIsReloading, false);
        }

        bool isHoldingCharge = currentState == BoomerangState.Charging && isWindupThrowPending;
        bool isShielding = currentState == BoomerangState.SpinningShield;
        if (!isHoldingCharge && !isShielding)
        {
            ClearThrowMovementLock();
            SetAnimatorBoolSafe(AnimBoolIsCharging, false);
            if (currentState != BoomerangState.Throw && !IsInAttackAnimationState())
            {
                SetAnimatorFloatSafe(AnimFloatAttackSpeed, 1f);
            }
        }
    }

    protected virtual void OnChargingUpdate(float dt)
    {
        // Hook para lógica extra durante o carregamento
    }

    /// <summary>
    /// Inicia o arremesso vetorial com base no nível de carga (0..1).
    /// </summary>
    public virtual void LaunchThrow(float charge01)
    {
        ClearThrowMovementLock();
        StopLoopSfx();

        currentThrowBounceIndex = 0;
        chargeSpinAngle = 0f;
        currentCharge01 = Mathf.Clamp01(charge01);
        PlayOneShotSfx(sfxJogando, 1.0f, Mathf.Lerp(0.96f, 1.08f, currentCharge01));
        Vector3 aimDir = GetMouseAimDirection();
        RotatePlayerTowardsDirection(aimDir);

        float atkMult = GetAttackSpeedMultiplier();
        float launchSpeed = Mathf.Lerp(minThrowSpeed, maxThrowSpeed, currentCharge01) * Mathf.Lerp(1f, atkMult, 0.4f);
        targetFlightDistance = GetEffectiveThrowDistance(currentCharge01);

        int bonusBounces = offensiveStats != null ? Mathf.Max(0, offensiveStats.bounceCount) : 0;
        bouncesRemaining = Mathf.RoundToInt(Mathf.Lerp(minBounces, maxBounces, currentCharge01)) + bonusBounces;
        piercingRemaining = offensiveStats != null ? Mathf.Max(0, offensiveStats.piercing) : 0;

        // Modificadores das Sinergias Especiais da Glaive
        if (IsFlyingKiteActive)
        {
            bouncesRemaining = 0;
            launchSpeed *= 2.0f;
            targetFlightDistance = Mathf.Max(targetFlightDistance, 14f);
        }
        else if (IsLazyFarmerActive)
        {
            bouncesRemaining = 15;
        }
        else if (IsYoyoGlaiveActive)
        {
            bouncesRemaining = 8;
        }

        Transform originTr = weaponManager != null ? weaponManager.transform : transform;
        throwOriginPos = originTr.position + Vector3.up * 1.1f;
        const float launchOffset = 0.65f;
        transform.position = throwOriginPos + aimDir * launchOffset;
        transform.rotation = Quaternion.LookRotation(aimDir, Vector3.up) * Quaternion.Euler(-90f, 0f, 0f);

        // Começa contando a distância a partir do jogador (launchOffset) para coincidir 100% com a ponta do indicador no chão
        travelledDistance = launchOffset;
        flightVelocity = aimDir * launchSpeed;

        SetState(BoomerangState.Throw);

        // Multishot: spawna lâminas-eco espectrais em leque quando multiShotChance ativar
        SpawnMultishotSpectralClones(throwOriginPos + aimDir * launchOffset, aimDir, launchSpeed, targetFlightDistance, atkMult);
    }

    /// <summary>
    /// Executa um arremesso energizado pela Ultimate "Salto Dimensional" (Fluxo B).
    /// Lança a Glaive na direção da mira e dispara o callback assim que atingir o alcance máximo
    /// ou colidir com um obstáculo/parede sólida.
    /// </summary>
    public void LaunchUltimateEnergizedThrow(Action<Vector3> onArrivalCallback, Action onCancelledCallback = null, float speedMultiplier = 1.3f)
    {
        TryBindPlayerReferences();

        if (!gameObject.activeSelf)
            gameObject.SetActive(true);

        if (weaponManager != null)
            weaponManager.isWeaponDrawn = true;

        isDrawnInHand = true;
        ResetAttackAnticipation();
        ClearThrowMovementLock();
        StopLoopSfx();

        chargeSpinAngle = 0f;
        currentChargeTime = maxChargeTime;
        currentCharge01 = 1f;
        isPerfectChargeThrow = false;

        PlayOneShotSfx(sfxJogando, 1.0f, 1.12f);

        Vector3 aimDir = GetMouseAimDirection();
        aimDir.y = 0f;
        if (aimDir.sqrMagnitude < 0.001f)
            aimDir = weaponManager != null ? weaponManager.transform.forward : transform.forward;
        aimDir.Normalize();
        RotatePlayerTowardsDirection(aimDir);

        float atkMult = GetAttackSpeedMultiplier();
        float safeSpeedMult = Mathf.Max(0.5f, speedMultiplier);
        float launchSpeed = maxThrowSpeed * safeSpeedMult * Mathf.Lerp(1f, atkMult, 0.4f);
        targetFlightDistance = GetEffectiveThrowDistance(1f);

        // Durante o arremesso energizado da Ultimate, não quica em paredes: para e teleporta ao contato ou alcance máximo
        bouncesRemaining = 0;
        piercingRemaining = 999;

        Transform originTr = weaponManager != null ? weaponManager.transform : transform;
        throwOriginPos = originTr.position + Vector3.up * 1.1f;
        const float launchOffset = 0.65f;
        float safeLaunchOffset = launchOffset;

        // Evita spawnar a lâmina dentro/atrás de uma parede imediatamente à frente do jogador
        RaycastHit[] spawnHits = Physics.SphereCastAll(throwOriginPos, 0.24f, aimDir, launchOffset, ~0, QueryTriggerInteraction.Ignore);
        System.Array.Sort(spawnHits, (a, b) => a.distance.CompareTo(b.distance));
        for (int i = 0; i < spawnHits.Length; i++)
        {
            Collider col = spawnHits[i].collider;
            if (col == null || col.transform.IsChildOf(transform) || IsPlayerCollider(col)) continue;
            if (col.GetComponentInParent<DummyHealth>() != null || col.GetComponentInParent<ShardSwarmHealth>() != null || col.CompareTag("Enemy")) continue;
            if (spawnHits[i].normal.y > 0.65f) continue;

            safeLaunchOffset = Mathf.Max(0.1f, spawnHits[i].distance - 0.05f);
            break;
        }

        transform.position = throwOriginPos + aimDir * safeLaunchOffset;
        if (visualPivot) visualPivot.localRotation = Quaternion.identity;

        travelledDistance = safeLaunchOffset;
        flightVelocity = aimDir * launchSpeed;

        isUltimateEnergizedThrow = true;
        onUltimateThrowArrived = onArrivalCallback;
        onUltimateThrowCancelled = onCancelledCallback;

        SetState(BoomerangState.Throw);
    }

    /// <summary>
    /// Cancela o rastreamento de arremesso energizado da Ultimate sem disparar callbacks adicionais.
    /// </summary>
    public void CancelUltimateEnergizedThrow()
    {
        isUltimateEnergizedThrow = false;
        onUltimateThrowArrived = null;
        onUltimateThrowCancelled = null;
    }

    /// <summary>
    /// Retorna a Glaive instantaneamente para a mão do jogador, resetando o estado de arma arremessada.
    /// Usado ao concluir o teleporte do Salto Dimensional para que o jogador não fique desarmado.
    /// </summary>
    public void RecoverToHandImmediate()
    {
        TryBindPlayerReferences();

        isUltimateEnergizedThrow = false;
        onUltimateThrowArrived = null;
        onUltimateThrowCancelled = null;

        ResetAttackAnticipation();

        currentChargeTime = 0f;
        currentCharge01 = 0f;
        chargeSpinAngle = 0f;
        isPerfectChargeThrow = false;
        flightVelocity = Vector3.zero;
        travelledDistance = 0f;
        bouncesRemaining = 0;
        piercingRemaining = 0;
        hitTargetsThisPhase.Clear();
        hitCooldowns.Clear();

        ClearThrowMovementLock();
        StopLoopSfx();

        if (airSpinVFX != null)
        {
            airSpinVFX.SetAirSpinActive(false);
            airSpinVFX.ResetChargeVisual();
        }
        if (echoVFX != null)
            echoVFX.SetEchoEmission(false, false);
        if (electricCrystalVFX != null)
            electricCrystalVFX.SnapCoupledImmediate();
        if (shieldVFX != null)
            shieldVFX.SetShieldActive(false);

        if (weaponManager != null)
            weaponManager.isWeaponDrawn = true;

        isDrawnInHand = true;
        SetAnimatorFloatSafe(AnimFloatAttackSpeed, 1f);
        SetState(BoomerangState.Charging);
        AttachToHandImmediate();
    }

    private void CompleteUltimateEnergizedThrow(Vector3 arrivalWorldPos)
    {
        Action<Vector3> arrivalCb = onUltimateThrowArrived;
        isUltimateEnergizedThrow = false;
        onUltimateThrowArrived = null;
        onUltimateThrowCancelled = null;
        arrivalCb?.Invoke(arrivalWorldPos);
    }

    private void SpawnMultishotSpectralClones(Vector3 spawnPos, Vector3 aimDir, float speed, float range, float atkMult)
    {
        if (echoVFX == null || offensiveStats == null || offensiveStats.multiShotChance <= 0f) return;

        float chance = Mathf.Max(0f, offensiveStats.multiShotChance);
        int extraCount = Mathf.FloorToInt(chance / 100f);
        float remainder = (chance % 100f) / 100f;
        if (UnityEngine.Random.value < remainder) extraCount++;
        extraCount = Mathf.Clamp(extraCount, 0, 4);
        if (extraCount <= 0) return;

        float spreadAngle = offensiveStats.spread > 0.5f ? offensiveStats.spread : 14f;
        Transform ownerRoot = weaponManager != null ? weaponManager.transform.root : transform.root;

        for (int i = 0; i < extraCount; i++)
        {
            int pairIndex = (i / 2) + 1;
            float sign = (i % 2 == 0) ? 1f : -1f;
            float angle = sign * spreadAngle * pairIndex;
            Vector3 cloneDir = Quaternion.Euler(0f, angle, 0f) * aimDir;
            echoVFX.SpawnSpectralMultishotClone(
                spawnPos,
                cloneDir,
                speed * Mathf.Lerp(0.95f, 1.05f, atkMult - 1f),
                range,
                offensiveStats.piercing,
                ownerRoot,
                (hitEnemy, hitPt, dir) => ApplyBoomerangDamageToEnemy(hitEnemy, hitPt, dir, 0.55f));
        }
    }

    private Quaternion OutboundRotation(Vector3 direction)
    {
        // The detached upper blade points along the model's positive Y axis.
        float pitch = isUltimateEnergizedThrow ? 90f : -90f;
        return Quaternion.LookRotation(direction, Vector3.up) * Quaternion.Euler(pitch, 0f, 0f);
    }

    protected virtual void OnThrowPhysicsUpdate(float dt)
    {
        if (chainTarget != null && chainTarget.enabled && chainTarget.gameObject.activeInHierarchy)
        {
            Vector3 toTarget = ChainAimPoint(chainTarget, transform.position) - transform.position;
            if (toTarget.sqrMagnitude > 0.0001f)
                flightVelocity = Vector3.RotateTowards(flightVelocity, toTarget.normalized * flightVelocity.magnitude,
                    5f * dt, 0f);
        }
        float stepDist = flightVelocity.magnitude * dt;
        float remainingDist = Mathf.Max(0f, targetFlightDistance - travelledDistance);
        float clampedStepDist = Mathf.Min(stepDist, remainingDist);
        Vector3 dir = flightVelocity.sqrMagnitude > 0.001f ? flightVelocity.normalized : transform.forward;
        float hitRadius = (electricCrystalVFX != null && IsElectricCrystalActive)
            ? electricCrystalVFX.GetExpandedHitRadius(0.6f)
            : 0.6f;

        // Detecção de colisão / piercing / ricochete em paredes e inimigos
        const float castRadius = 0.28f;
        RaycastHit[] contacts = Physics.SphereCastAll(transform.position, castRadius, dir, clampedStepDist, ~0, QueryTriggerInteraction.Ignore);
        System.Array.Sort(contacts, (a, b) => a.distance.CompareTo(b.distance));
        float enemySweepDistance = clampedStepDist;
        RaycastHit wall = default;
        foreach (var hit in contacts)
        {
            Collider collider = hit.collider;
            if (collider.transform.IsChildOf(transform) || IsPlayerCollider(collider) || Vector3.Dot(hit.normal, dir) >= -0.001f)
                continue;
            if (collider.GetComponentInParent<DummyHealth>() != null) continue;
            if (isUltimateEnergizedThrow && (collider.GetComponentInParent<ShardSwarmHealth>() != null
                || collider.CompareTag("Enemy") || hit.normal.y > 0.65f)) continue;
            wall = hit;
            enemySweepDistance = hit.distance;
            break;
        }

        if (HitOutboundEnemies(dir, enemySweepDistance, hitRadius)) return;

        if (wall.collider != null)
        {
            if (isUltimateEnergizedThrow)
            {
                transform.position += dir * Mathf.Max(0f, wall.distance - 0.05f);
                CompleteUltimateEnergizedThrow(transform.position);
            }
            else if (wall.distance > 0.001f && TryConsumeOrRollBounce())
            {
                Vector3 normal = Vector3.ProjectOnPlane(wall.normal, Vector3.up);
                transform.position += dir * Mathf.Max(0f, wall.distance - 0.015f);
                RegisterBounce(normal.sqrMagnitude > 0.001f ? normal.normalized : -dir, wall.point);
            }
            else
            {
                SetState(BoomerangState.Returning);
            }
            return;
        }

        transform.position += dir * clampedStepDist;
        travelledDistance += clampedStepDist;

        if (flightVelocity.sqrMagnitude > 0.001f)
        {
            Vector3 flyDir = flightVelocity.normalized;
            flyDir.y = 0f;
            if (flyDir.sqrMagnitude > 0.001f)
            {
                transform.rotation = OutboundRotation(flyDir);
            }
        }

        if (travelledDistance >= targetFlightDistance - 0.01f)
        {
            if (isUltimateEnergizedThrow)
            {
                CompleteUltimateEnergizedThrow(transform.position);
                return;
            }
            SetState(BoomerangState.Returning);
        }
    }

    private bool HitOutboundEnemies(Vector3 direction, float distance, float radius)
    {
        var hits = Physics.SphereCastAll(transform.position, radius, direction, distance, ~0,
            isUltimateEnergizedThrow ? QueryTriggerInteraction.Collide : QueryTriggerInteraction.Ignore);
        Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        foreach (var hit in hits)
        {
            var enemy = hit.collider.GetComponentInParent<DummyHealth>();
            if (enemy == null && isUltimateEnergizedThrow)
            {
                var swarm = hit.collider.GetComponentInParent<ShardSwarmHealth>();
                if (swarm && swarm.CurrentHealth > 0 && !ChainPathBlocked(transform.position, hit.point)
                    && hitTargetsThisPhase.Add(swarm.GetInstanceID()))
                {
                    float multiplier = offensiveStats ? offensiveStats.baseDamageMultiplier : 1f;
                    swarm.TakeDamage(Mathf.Max(1, Mathf.RoundToInt(24f * multiplier)), false, false);
                }
            }
            if (enemy == null || enemy.CurrentHealth <= 0 || hitTargetsThisPhase.Contains(enemy.GetInstanceID())) continue;
            Vector3 center = transform.position + direction * hit.distance;
            Vector3 point = hit.collider.ClosestPoint(center);
            if (ChainPathBlocked(transform.position, point)) continue;

            // Casulo de cristal sólido (Boss Fase 1): aplica 1 único hit e retorna imediatamente sem multi-hit!
            bool isCasulo = enemy.GetComponent<CristalCasulo>() != null || enemy.GetComponentInParent<CristalCasulo>() != null;
            if (isCasulo && !isUltimateEnergizedThrow)
            {
                int casuloId = enemy.GetInstanceID();
                if (hitCasuloThisThrowId != casuloId)
                {
                    ApplyBoomerangDamageToEnemy(enemy, point, direction);
                    hitCasuloThisThrowId = casuloId;
                }
                transform.position = center;
                bouncesRemaining = 0;
                PlayReflectVariationSfx(0.85f);
                SetState(BoomerangState.Returning);
                return true;
            }

            ApplyBoomerangDamageToEnemy(enemy, point, direction);
            if (isUltimateEnergizedThrow) continue;
            if (piercingRemaining > 0)
            {
                piercingRemaining--;
                continue;
            }
            transform.position = center;
            if (TryConsumeOrRollBounce())
            {
                Vector3 normal = Vector3.ProjectOnPlane(hit.normal, Vector3.up);
                RegisterBounce(normal.sqrMagnitude > 0.001f ? normal.normalized : -direction, point, enemy);
            }
            else SetState(BoomerangState.Returning);
            return true;
        }
        return false;
    }

    private bool TryConsumeOrRollBounce()
    {
        // Flying Kite: Projétil de alvo único, zero ricochetes
        if (IsFlyingKiteActive) return false;

        if (bouncesRemaining > 0)
        {
            bouncesRemaining--;
            return true;
        }

        if (offensiveStats != null && offensiveStats.bounceChance > 0f)
        {
            if (UnityEngine.Random.value < Mathf.Clamp01(offensiveStats.bounceChance / 100f))
            {
                return true;
            }
        }

        return false;
    }

    protected virtual void OnReturningPhysicsUpdate(float dt)
    {
        Transform playerTr = weaponManager != null ? weaponManager.transform : null;
        if (playerTr == null)
        {
            CatchBoomerang();
            return;
        }

        Vector3 targetPos = playerTr.position + Vector3.up * 1.1f;
        Vector3 toPlayer = targetPos - transform.position;
        float distToPlayer = toPlayer.magnitude;

        // Failsafe 1: Captura por proximidade direta (1.4m)
        if (distToPlayer <= 1.4f)
        {
            CatchBoomerang();
            return;
        }

        // Failsafe 2: Failsafe de tempo de retorno (evita loop orbital infinito)
        if (stateElapsedTime > 3.2f)
        {
            CatchBoomerang();
            return;
        }

        // Failsafe 3: Detecção de overshoot (passou pelo jogador a curta distância)
        if (distToPlayer < 3.0f && Vector3.Dot(flightVelocity, toPlayer) < 0f)
        {
            CatchBoomerang();
            return;
        }

        // Limita a velocidade de retorno máxima para 26m/s para NÃO abrir a curva orbital (45m/s no Flying Kite)
        float maxReturnSpeed = IsFlyingKiteActive ? 45f : Mathf.Max(returnHomingSpeed, 26f);
        float accel = IsFlyingKiteActive ? (returnHomingAcceleration * 2.8f) : returnHomingAcceleration;
        currentReturnSpeed = Mathf.Min(currentReturnSpeed + accel * dt, maxReturnSpeed);

        // Curva firme via RotateTowards (nunca colapsa nem avança para frente quando oposto)
        float turnRate = Mathf.Lerp(38f, 16f, Mathf.Clamp01(distToPlayer / 10f));
        if (IsFlyingKiteActive) turnRate *= 2.2f;
        Vector3 desiredDir = toPlayer.normalized;
        Vector3 curDir = flightVelocity.sqrMagnitude > 0.001f ? flightVelocity.normalized : desiredDir;
        flightVelocity = Vector3.RotateTowards(curDir, desiredDir, turnRate * dt, 0f).normalized * currentReturnSpeed;

        Vector3 step = flightVelocity * dt;
        if (step.magnitude >= distToPlayer)
        {
            CatchBoomerang();
            return;
        }

        transform.position += step;

        if (flightVelocity.sqrMagnitude > 0.001f)
        {
            Vector3 flyDir = flightVelocity.normalized;
            flyDir.y = 0f;
            if (flyDir.sqrMagnitude > 0.001f)
            {
                transform.rotation = Quaternion.LookRotation(flyDir.normalized, Vector3.up) * Quaternion.Euler(-90f, 0f, 0f);
            }
        }

        float hitRadius = (electricCrystalVFX != null && IsElectricCrystalActive)
            ? electricCrystalVFX.GetExpandedHitRadius(0.6f)
            : 0.6f;
        CheckSpinningDiscEnemies(hitRadius);
    }

    private void CatchBoomerang()
    {
        isWindupThrowPending = false;
        hasCommittedDraw = false;
        isReleaseRequested = false;
        animEventReleaseSignaled = false;
        passedEventWhileHolding = false;
        ClearThrowMovementLock();
        SetAnimatorBoolSafe(AnimBoolIsCharging, false);
        SetAnimatorFloatSafe(AnimFloatAttackSpeed, 1f);
        StopLoopSfx();
        currentChargeTime = 0f;
        currentCharge01 = 0f;
        chargeSpinAngle = 0f;
        isPerfectChargeThrow = false;
        currentThrowBounceIndex = 0;

        // Flying Kite: Ao recuperar a Glaive, ganha +50% MoveSpeed e +50% AttackSpeed por 0.5s para kiting fluído
        if (IsFlyingKiteActive)
        {
            kiteAttackSpeedBoostTimer = 0.50f;
            if (playerMovement != null)
            {
                playerMovement.ApplyTemporarySpeedBoost(1.50f, 0.50f);
            }
        }

        SetState(BoomerangState.Charging);
    }

    protected virtual void OnSpinningShieldUpdate(float dt)
    {
        if (weaponManager == null) return;
        Vector3 shieldCenter = transform.position;
        float shieldHitRadius = shieldVFX != null ? shieldVFX.shieldRadius : 0.85f;

        Collider[] cols = Physics.OverlapSphere(shieldCenter, shieldHitRadius);
        for (int i = 0; i < cols.Length; i++)
        {
            Collider c = cols[i];
            if (c == null || IsPlayerCollider(c)) continue;

            ShieldProjectile projectile = c.GetComponentInParent<ShieldProjectile>();
            if (projectile != null)
            {
                InterceptProjectile(projectile);
                continue;
            }
        }
    }

    /// <summary>
    /// Registra um ricochete na parede ou inimigo, calcula o próximo vetor (com mira inteligente em cadeia para outros inimigos)
    /// e spawna o Eco Fantasma (Tier 4).
    /// </summary>
    public virtual void RegisterBounce(Vector3 surfaceNormal, Vector3 bouncePoint, DummyHealth hitEnemy = null)
    {
        PlayReflectVariationSfx(0.95f);
        currentThrowBounceIndex++;
        float speed = Mathf.Max(flightVelocity.magnitude, minThrowSpeed);

        // 1. Procura o próximo inimigo para ricochete encadeado inteligente (Smart Chain Bounce)
        chainTarget = hitEnemy != null ? FindNextBounceTarget(transform.position, hitEnemy) : null;

        Vector3 newDir;
        if (chainTarget != null)
        {
            Vector3 toTarget = ChainAimPoint(chainTarget, transform.position) - transform.position;
            newDir = toTarget.normalized;
            targetFlightDistance = toTarget.magnitude + 1.5f;
        }
        else
        {
            // Bateu em parede ou sem próximo inimigo: reflexão física
            Vector3 inDir = flightVelocity.sqrMagnitude > 0.001f ? flightVelocity.normalized : transform.forward;
            Vector3 reflected = Vector3.Reflect(inDir, surfaceNormal.normalized);
            reflected.y = 0f;
            if (reflected.sqrMagnitude < 0.001f) reflected = -inDir;
            newDir = reflected.normalized;

            // Se bateu no único inimigo e não há mais ninguém no raio, encerra quiques restantes e volta
            if (hitEnemy != null)
            {
                bouncesRemaining = 0;
            }
            targetFlightDistance = GetEffectiveThrowDistance(currentCharge01);
        }

        // Reseta a distância percorrida para o novo trecho
        travelledDistance = 0f;
        flightVelocity = newDir * speed;

        // The sphere center is already positioned just before the contact.
        if (newDir.sqrMagnitude > 0.001f)
        {
            transform.rotation = Quaternion.LookRotation(newDir.normalized, Vector3.up) * Quaternion.Euler(-90f, 0f, 0f);
        }

        // Spawna Eco Translúcido de Ricochete (Tier 4)
        if (echoVFX != null && IsBounceEchoActive)
        {
            Vector3 echoDir = Quaternion.Euler(0f, UnityEngine.Random.Range(-32f, 32f), 0f) * newDir;
            echoVFX.SpawnBounceEchoClone(transform.position, echoDir, speed * 0.9f,
                onHit: (enemy, point, direction) => ApplyBoomerangDamageToEnemy(enemy, point, direction, 0.55f));
        }
    }

    private static Vector3 ChainAimPoint(Collider target, Vector3 origin)
    {
        Bounds bounds = target.bounds;
        Vector3 point = bounds.center;
        point.y = Mathf.Clamp(origin.y, bounds.min.y, bounds.max.y);
        return point;
    }

    private Collider FindNextBounceTarget(Vector3 origin, DummyHealth previous)
    {
        Collider nearest = null;
        float bestDistance = ChainSeekRadius * ChainSeekRadius;
        foreach (var candidate in Physics.OverlapSphere(origin, ChainSeekRadius, ~0, QueryTriggerInteraction.Ignore))
        {
            var enemy = candidate.GetComponentInParent<DummyHealth>();
            if (enemy == null || enemy == previous || enemy.CurrentHealth <= 0 || hitTargetsThisPhase.Contains(enemy.GetInstanceID()))
                continue;
            Vector3 point = ChainAimPoint(candidate, origin);
            float distance = (point - origin).sqrMagnitude;
            if (distance < 0.0001f || distance > bestDistance || ChainPathBlocked(origin, point)) continue;
            nearest = candidate;
            bestDistance = distance;
        }
        return nearest;
    }

    private bool ChainPathBlocked(Vector3 origin, Vector3 end)
    {
        Vector3 segment = end - origin;
        if (segment.sqrMagnitude < 0.0001f) return false;
        foreach (var hit in Physics.RaycastAll(origin, segment.normalized, segment.magnitude, ~0, QueryTriggerInteraction.Ignore))
        {
            Collider c = hit.collider;
            if (!c.transform.IsChildOf(transform) && !IsPlayerCollider(c) && c.GetComponentInParent<DummyHealth>() == null)
                return true;
        }
        return false;
    }

    /// <summary>
    /// Chamado quando o Escudo Giratório reflete um projétil na janela de Parry de 0.2s.
    /// </summary>
    public virtual void ReflectProjectileOnParry(GameObject projectileObj, Vector3 contactPoint)
    {
        var projectile = projectileObj != null ? projectileObj.GetComponentInParent<ShieldProjectile>() : null;
        if (projectile != null && weaponManager != null && projectile.Reflect(weaponManager.gameObject))
        {
            shieldScoredParry = true;
            PlayReflectVariationSfx(1.0f);
            shieldVFX?.TriggerParrySuccessVFX(contactPoint);
        }
    }

    /// <summary>
    /// Chamado por PlayerHealth.TakeDamage quando um inimigo melee atinge o jogador diretamente com o escudo ativo
    /// (fallback para atacantes que não chamam TakeMeleeDamage, como ataques do Boss).
    /// </summary>
    public bool TryHandleMeleeBlockOrParry(DummyHealth enemy)
    {
        if (enemy == null) return false;
        return BlockMeleeImpact(enemy.gameObject);
    }

    public bool CoversDirection(Vector3 sourcePosition)
    {
        if (currentState != BoomerangState.SpinningShield || weaponManager == null) return false;
        Vector3 toSource = Vector3.ProjectOnPlane(sourcePosition - weaponManager.transform.position, Vector3.up);
        // A frontal arc of 120 degrees, centred on the cursor.
        return toSource.sqrMagnitude > 0.0001f && Vector3.Dot(shieldDirection, toSource.normalized) >= 0.5f;
    }

    public bool BlockMeleeImpact(GameObject attacker)
    {
        if (attacker == null || !CoversDirection(attacker.transform.position)) return false;

        DummyHealth enemy = attacker.GetComponentInParent<DummyHealth>();
        if (weaponManager != null && enemy != null)
        {
            Vector3 push = Vector3.ProjectOnPlane(enemy.transform.position - weaponManager.transform.position, Vector3.up).normalized;
            var agent = enemy.GetComponent<UnityEngine.AI.NavMeshAgent>();
            if (agent != null && agent.isActiveAndEnabled && agent.isOnNavMesh)
                agent.Move(push * 0.55f * Mathf.Clamp01(1f - enemy.knockbackResistance));
            else
                ApplyBoomerangKnockback(enemy, push, 1f);
        }

        if (IsInParryWindow)
        {
            shieldScoredParry = true;
            shieldVFX?.TriggerParrySuccessVFX(transform.position, attacker);
            PlayReflectVariationSfx(1f);
            return true;
        }

        if (IsShieldParalysisActive && shieldVFX != null)
        {
            // The Tier 4 upgrade triggers on a blocked strike, never on proximity.
            shieldVFX.TriggerShieldMeleeParalysis(attacker);
        }

        // Bloqueio normal fora da janela de Parry: absorve o golpe e quebra a guarda para evitar tancar infinitamente
        PlayReflectVariationSfx(0.75f);
        shieldVFX?.TriggerGuardBreakVFX();
        shieldGuardBroken = true;
        requireShieldReleaseBeforeReactivate = true;
        currentChargeTime = 0f;
        currentCharge01 = 0f;
        SetState(BoomerangState.Charging);
        return true;
    }

    public static BoomerangWeapon ActiveShieldOn(PlayerHealth player)
    {
        if (player == null) return null;
        var manager = player.GetComponentInParent<Player_WeaponManager>() ?? player.GetComponentInChildren<Player_WeaponManager>();
        var shield = manager != null && manager.currentWeapon != null
            ? manager.currentWeapon.GetComponentInChildren<BoomerangWeapon>() : null;
        return shield != null && shield.isActiveAndEnabled && shield.CurrentState == BoomerangState.SpinningShield ? shield : null;
    }

    public void InterceptProjectile(ShieldProjectile projectile)
    {
        if (projectile == null || projectile.IsFriendly || !projectile.gameObject.activeInHierarchy) return;
        Vector3 source = projectile.transform.position;
        if (weaponManager != null && Vector3.ProjectOnPlane(source - weaponManager.transform.position, Vector3.up).sqrMagnitude < 0.01f
            && projectile.owner != null)
            source = projectile.owner.transform.position;
        if (!CoversDirection(source)) return;
        if (IsInParryWindow)
            ReflectProjectileOnParry(projectile.gameObject, projectile.transform.position);
        else
        {
            projectile.gameObject.SetActive(false);
            Destroy(projectile.gameObject);
            NotifyExternalProjectileIntercept(projectile.transform.position, isParry: false);
        }
    }

    /// <summary>
    /// Permite que projéteis especiais (como os espinhos do ShardSwarm) acionem o mesmo fluxo de
    /// Parry (VFX, hit-stop, SFX, cooldown curto) ou bloqueio/quebra de guarda do escudo.
    /// </summary>
    public void NotifyExternalProjectileIntercept(Vector3 contactPoint, bool isParry)
    {
        if (currentState != BoomerangState.SpinningShield) return;

        if (isParry)
        {
            shieldScoredParry = true;
            PlayReflectVariationSfx(1.0f);
            shieldVFX?.TriggerParrySuccessVFX(contactPoint);
            return;
        }

        PlayReflectVariationSfx(0.75f);
        shieldTimeConsumed += Mathf.Max(0f, shieldBlockTimePenalty);
        if ((stateElapsedTime + shieldTimeConsumed) >= Mathf.Max(0.25f, shieldMaxDuration))
        {
            shieldVFX?.TriggerGuardBreakVFX();
            shieldGuardBroken = true;
            requireShieldReleaseBeforeReactivate = true;
            currentChargeTime = 0f;
            currentCharge01 = 0f;
            SetState(BoomerangState.Charging);
        }
    }

    // =========================================================================
    // AUXILIARES INTERNOS
    // =========================================================================

    private void CheckSpinningDiscEnemies(float radius)
    {
        Vector3 moveDir = flightVelocity.sqrMagnitude > 0.001f ? flightVelocity.normalized : transform.forward;
        Collider[] hits = Physics.OverlapSphere(transform.position, radius);
        for (int i = 0; i < hits.Length; i++)
        {
            Collider c = hits[i];
            if (c == null || IsPlayerCollider(c)) continue;

            RochaGeocinese orb = c.GetComponent<RochaGeocinese>();
            if (orb == null) orb = c.GetComponentInParent<RochaGeocinese>();
            if (orb != null)
            {
                orb.AcionarOrbe();
                if (currentState == BoomerangState.Throw)
                {
                    bouncesRemaining = 0;
                    SetState(BoomerangState.Returning);
                    return;
                }
                continue;
            }

            DummyHealth enemy = c.GetComponentInParent<DummyHealth>();
            if (enemy != null)
            {
                bool isCasulo = enemy.GetComponent<CristalCasulo>() != null || enemy.GetComponentInParent<CristalCasulo>() != null;
                if (isCasulo)
                {
                    int casuloId = enemy.GetInstanceID();
                    if (hitCasuloThisThrowId == casuloId) continue;

                    ApplyBoomerangDamageToEnemy(enemy, enemy.transform.position, moveDir, 1f);
                    hitCasuloThisThrowId = casuloId;

                    if (currentState == BoomerangState.Throw)
                    {
                        bouncesRemaining = 0;
                        PlayReflectVariationSfx(0.85f);
                        SetState(BoomerangState.Returning);
                        return;
                    }
                    continue;
                }

                ApplyBoomerangDamageToEnemy(enemy, enemy.transform.position, moveDir, 1f);
            }
        }
    }

    // A variante Flying Kite já lança com carga perfeita automática e cadência alta.
    private float DirectBossMultiplier(DummyHealth enemy, float damageScale)
    {
        if (currentState != BoomerangState.Throw || isUltimateEnergizedThrow || damageScale < 1f ||
            currentThrowBounceIndex != 0 || hitTargetsThisPhase.Count != 0) return 1f;
        if (!enemy.TryGetComponent<BossController>(out _) && !enemy.TryGetComponent<CristalCasulo>(out _))
            return 1f;

        if (IsFlyingKiteActive) return 1.35f;
        return Mathf.Lerp(1.6f, 2.15f, currentCharge01) + (isPerfectChargeThrow ? 0.45f : 0f);
    }

    private void ApplyBoomerangDamageToEnemy(DummyHealth enemy, Vector3 hitPoint, Vector3 hitDirection, float damageScale = 1f)
    {
        if (enemy == null) return;
        int id = enemy.GetInstanceID();
        if (id == hitCasuloThisThrowId) return;
        float bossMultiplier = DirectBossMultiplier(enemy, damageScale);
        if (damageScale >= 0.99f)
        {
            if (hitCooldowns.TryGetValue(id, out float cd) && Time.time < cd) return;
            hitCooldowns[id] = Time.time + 0.28f;
            hitTargetsThisPhase.Add(id);
        }

        float baseDmg = 15f * (offensiveStats != null ? offensiveStats.baseDamageMultiplier : 1f);
        float chargeMult = Mathf.Lerp(0.85f, 1.6f, currentCharge01);

        // Sinergias de Crítico: critChance + Timing Perfeito (+25%) + Retorno pelas costas (+15%)
        float critChance01 = offensiveStats != null ? Mathf.Clamp01(offensiveStats.critChance / 100f) : 0.05f;
        if (isPerfectChargeThrow) critChance01 += 0.25f;
        if (currentState == BoomerangState.Returning) critChance01 += 0.15f;
        critChance01 = Mathf.Clamp01(critChance01);

        bool isCritical = UnityEngine.Random.value < critChance01;
        float critMult = isCritical && offensiveStats != null ? Mathf.Max(1f, offensiveStats.critMultiplier) : (isCritical ? 1.5f : 1f);

        // Multiplicador de dano conforme a Sinergia da Glaive ativa
        float synergyDamageScale = 1.0f;
        if (IsFlyingKiteActive)
        {
            // Flying Kite: Alvo único e sem ricochete -> +40% de dano base
            synergyDamageScale *= 1.40f;
        }
        else if (IsLazyFarmerActive)
        {
            // Lazy Farmer: 1º alvo 25% (1/4 do dano), a partir do 8º 350% de dano (interpolação linear do 1º ao 8º)
            float farmerProgress = Mathf.Clamp01((float)currentThrowBounceIndex / 7f);
            synergyDamageScale *= Mathf.Lerp(0.25f, 3.50f, farmerProgress);
        }
        else if (IsYoyoGlaiveActive)
        {
            // Yoyo Glaive: 1º alvo 150%, decaindo a cada quique (125%, 100%, 80%, 60%, 40%, 20%, 10%)
            float yoyoMult = currentThrowBounceIndex switch
            {
                0 => 1.50f,
                1 => 1.25f,
                2 => 1.00f,
                3 => 0.80f,
                4 => 0.60f,
                5 => 0.40f,
                6 => 0.20f,
                _ => 0.10f
            };
            synergyDamageScale *= yoyoMult;
        }

        // O bônus é exclusivo do alvo direto. Efeitos em área e de item usam o dano original.
        float rawDamage = baseDmg * chargeMult * critMult * damageScale * synergyDamageScale;
        int effectDamage = Mathf.Max(1, Mathf.RoundToInt(rawDamage));
        int directDamage = Mathf.Max(1, Mathf.RoundToInt(rawDamage * bossMultiplier));
        enemy.TakeDamage(directDamage, isCritical, false, true);

        // Slow on Hit e Knockback dos atributos do jogador
        if (offensiveStats != null)
        {
            if (offensiveStats.slowOnHit > 0f)
            {
                enemy.ApplySlow(Mathf.Clamp01(offensiveStats.slowOnHit), 2f);
            }

            if (offensiveStats.knockback > 0f)
            {
                ApplyBoomerangKnockback(enemy, hitDirection, offensiveStats.knockback);
            }
        }

        // Efeitos Tier 4 genéricos ao causar dano/acerto (Veneno, Sangramento, Sentinela, Bismutado, etc.)
        if (tier4EffectManager != null)
        {
            tier4EffectManager.ApplyDamageDealtEffects(effectDamage);
            tier4EffectManager.ApplyAreaDamageEffects(enemy.gameObject, effectDamage);
            if (enemy.CurrentHealth > 0)
            {
                tier4EffectManager.ApplyOnHitEffects(enemy.gameObject, isCritical);
            }
        }

        if (IsElectricCrystalActive && electricCrystalVFX != null)
        {
            electricCrystalVFX.TriggerElectricCrystalHit(enemy.gameObject, hitPoint);
        }
    }

    private void ApplyBoomerangKnockback(DummyHealth target, Vector3 direction, float knockbackStrength)
    {
        if (target == null || knockbackStrength <= 0f) return;
        Rigidbody targetRb = target.GetComponent<Rigidbody>() ?? target.GetComponentInParent<Rigidbody>();
        if (targetRb == null || targetRb.isKinematic) return;

        float effective = knockbackStrength * Mathf.Clamp01(1f - target.knockbackResistance);
        if (effective <= 0.001f) return;

        Vector3 pushDir = Vector3.ProjectOnPlane(direction, Vector3.up);
        if (pushDir.sqrMagnitude < 0.001f) pushDir = target.transform.position - transform.position;
        pushDir.y = 0f;
        if (pushDir.sqrMagnitude < 0.001f) return;

        targetRb.AddForce(pushDir.normalized * (4.5f * effective), ForceMode.Impulse);
    }

    private bool IsPlayerCollider(Collider c)
    {
        if (c == null) return false;
        if (weaponManager != null && c.transform.IsChildOf(weaponManager.transform)) return true;
        return c.CompareTag("Player");
    }

    private float GetAttackSpeedMultiplier()
    {
        float speed = 1f;
        if (offensiveStats != null && offensiveStats.attackSpeedMelee > 0.05f)
            speed = Mathf.Clamp(offensiveStats.attackSpeedMelee, 0.5f, 2.0f);

        if (kiteAttackSpeedBoostTimer > 0f)
            speed *= 1.50f;

        return speed;
    }

    private float GetProjectileRangeMultiplier()
    {
        // Base padrão em PlayerAttributesOffensive é 10.0f
        if (offensiveStats != null && offensiveStats.weaponRangeProjectile > 0.1f)
            return Mathf.Clamp(offensiveStats.weaponRangeProjectile / 10f, 0.5f, 3.0f);
        return 1f;
    }

    private float GetEffectiveThrowDistance(float charge01)
    {
        float baseDist = Mathf.Lerp(minThrowDistance, maxThrowDistance, Mathf.Clamp01(charge01));
        return baseDist * GetProjectileRangeMultiplier();
    }

    private float GetPlayerAreaMultiplier()
    {
        // Glaive não depende de weaponRangeMelee; escala padrão de área
        return 1f;
    }

    private void CreateGroundAimIndicator()
    {
        if (aimIndicatorObject != null) return;
        aimIndicatorMaterial = AimSettings.CreateGroundIndicatorMaterial(aimIndicatorColor, "BoomerangAimRangeMaterial", useVertexColors: true);
        if (aimIndicatorMaterial == null) return;

        aimIndicatorObject = new GameObject("BoomerangAimRange");
        DontDestroyOnLoad(aimIndicatorObject);
        aimIndicatorTransform = aimIndicatorObject.transform;
        MeshFilter meshFilter = aimIndicatorObject.AddComponent<MeshFilter>();
        MeshRenderer meshRenderer = aimIndicatorObject.AddComponent<MeshRenderer>();
        aimIndicatorMesh = new Mesh { name = "BoomerangAimRangeMesh" };
        aimIndicatorMesh.MarkDynamic();
        meshFilter.sharedMesh = aimIndicatorMesh;

        meshRenderer.sharedMaterial = aimIndicatorMaterial;
        meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
        meshRenderer.receiveShadows = false;
        meshRenderer.sortingOrder = 10;
        aimIndicatorObject.SetActive(false);
    }

    private void UpdateGroundAimIndicator()
    {
        bool shouldShow = IsEquippedByPlayer()
            && !AimSettings.IsGameplayUIOpen()
            && currentState == BoomerangState.Charging
            && (!showAimIndicatorOnlyWhileAttacking || isWindupThrowPending);

        if (aimIndicatorObject == null)
        {
            if (!shouldShow) return;
            CreateGroundAimIndicator();
        }
        if (aimIndicatorObject == null) return;

        if (aimIndicatorObject.activeSelf != shouldShow)
            aimIndicatorObject.SetActive(shouldShow);
        if (!shouldShow) return;

        Transform playerTr = weaponManager != null ? weaponManager.transform : transform;
        Vector3 aimDir = GetMouseAimDirection();
        aimDir.y = 0f;
        if (aimDir.sqrMagnitude < 0.0001f) aimDir = playerTr.forward;
        aimDir.Normalize();

        Vector3 origin = playerTr.position;
        origin.y += aimIndicatorGroundOffset;
        aimIndicatorTransform.position = origin;
        aimIndicatorTransform.rotation = Quaternion.LookRotation(aimDir, Vector3.up);

        float charge = isWindupThrowPending ? currentCharge01 : 0f;
        float range = GetEffectiveThrowDistance(charge);
        if (!Mathf.Approximately(range, cachedIndicatorRange)
            || !Mathf.Approximately(aimIndicatorWidth, cachedIndicatorWidth)
            || Mathf.Abs(charge - cachedIndicatorCharge) > 0.005f
            || (origin - cachedIndicatorOrigin).sqrMagnitude > 0.0001f
            || Vector3.Dot(cachedIndicatorDirection, aimDir) < 0.99999f)
        {
            BuildGroundAimIndicatorMesh(range, aimIndicatorWidth, charge);
            cachedIndicatorOrigin = origin;
            cachedIndicatorDirection = aimDir;
            cachedIndicatorRange = range;
            cachedIndicatorWidth = aimIndicatorWidth;
            cachedIndicatorCharge = charge;
        }
    }

    private void BuildGroundAimIndicatorMesh(float range, float width, float charge01)
    {
        float safeRange = Mathf.Max(0.8f, range);
        float halfW = Mathf.Max(0.15f, width * 0.5f);
        float railW = Mathf.Min(halfW * 0.25f, 0.075f);
        float innerW = Mathf.Max(0.04f, halfW - railW);
        float tipLen = Mathf.Clamp(safeRange * 0.14f, 0.45f, 0.95f);
        float bodyEnd = Mathf.Max(0.2f, safeRange - tipLen);
        float pulseZ = Mathf.Lerp(0.15f, bodyEnd, charge01);

        // Paleta dinâmica: azul cristalino -> ciano luminoso -> dourado-turquesa ao atingir 100%
        Color baseTint = Color.Lerp(new Color(0.06f, 0.72f, 0.96f, 1f), new Color(0.20f, 0.95f, 1.0f, 1f), charge01);
        Color tipTint = charge01 >= 0.98f
            ? new Color(1.0f, 0.94f, 0.48f, 1f)
            : Color.Lerp(new Color(0.28f, 0.95f, 1.0f, 1f), new Color(0.70f, 1.0f, 0.96f, 1f), charge01);

        Color bodyStart = new Color(baseTint.r, baseTint.g, baseTint.b, 0.04f);
        Color bodyMid = new Color(baseTint.r, baseTint.g, baseTint.b, Mathf.Lerp(0.16f, 0.28f, charge01));
        Color bodyEndCol = new Color(tipTint.r, tipTint.g, tipTint.b, Mathf.Lerp(0.24f, 0.38f, charge01));
        Color railStart = new Color(baseTint.r, baseTint.g, baseTint.b, 0.10f);
        Color railEnd = new Color(tipTint.r, tipTint.g, tipTint.b, Mathf.Lerp(0.55f, 0.88f, charge01));
        Color tipPeak = new Color(1f, tipTint.g, tipTint.b, Mathf.Lerp(0.75f, 0.96f, charge01));
        Color spineCol = new Color(1f, 1f, 1f, Mathf.Lerp(0.20f, 0.52f, charge01));
        float spineHalfW = 0.025f;

        indicatorVertices.Clear();
        indicatorColors.Clear();
        indicatorTriangles.Clear();
        int groundMask = (playerMovement != null ? playerMovement.whatIsGround.value : LayerMask.GetMask("Ground")) | 1;
        float groundY = aimIndicatorTransform.position.y - aimIndicatorGroundOffset;
        Vector3 normal = Vector3.up;
        void SampleFloor(float z)
        {
            Vector3 point = aimIndicatorTransform.TransformPoint(new Vector3(0f, 0f, z));
            point.y = groundY + 1.8f;
            RaycastHit floor;
            bool found = playerMovement != null
                ? playerMovement.TryGetWalkableFloorBelow(point - Vector3.up * 0.5f, 5.5f, groundMask, out floor)
                : Physics.Raycast(point, Vector3.down, out floor, 6f, groundMask, QueryTriggerInteraction.Ignore);
            if (found && floor.normal.y >= 0.45f)
            {
                groundY = floor.point.y;
                normal = floor.normal;
            }
        }

        void Vertex(float x, float z, Color color)
        {
            float crossSlope = Vector3.Dot(normal, aimIndicatorTransform.right) / normal.y;
            float y = groundY - aimIndicatorTransform.position.y + Mathf.Max(0.06f, aimIndicatorGroundOffset) - x * crossSlope;
            indicatorVertices.Add(new Vector3(x, y, z));
            indicatorColors.Add(color);
        }

        void ConnectRows(int row, int columns)
        {
            for (int col = 0; col < columns - 1; col++)
            {
                int a = row + col - columns;
                indicatorTriangles.Add(a); indicatorTriangles.Add(a + columns); indicatorTriangles.Add(a + 1);
                indicatorTriangles.Add(a + 1); indicatorTriangles.Add(a + columns); indicatorTriangles.Add(a + columns + 1);
            }
        }

        int sections = Mathf.Max(1, Mathf.CeilToInt(bodyEnd / 0.35f));
        for (int i = 0; i <= sections; i++)
        {
            float t = i / (float)sections;
            float z = t * bodyEnd;
            SampleFloor(z);
            Color rail = Color.Lerp(railStart, railEnd, t);
            Color fill = z < pulseZ ? Color.Lerp(bodyStart, bodyMid, Mathf.InverseLerp(0f, pulseZ, z))
                : Color.Lerp(bodyMid, bodyEndCol, Mathf.InverseLerp(pulseZ, bodyEnd, z));
            int row = indicatorVertices.Count;
            Vertex(-halfW, z, rail);
            Vertex(-innerW, z, rail);
            Vertex(-innerW, z, fill);
            Vertex(-spineHalfW, z, spineCol);
            Vertex(spineHalfW, z, spineCol);
            Vertex(innerW, z, fill);
            Vertex(innerW, z, rail);
            Vertex(halfW, z, rail);
            if (i > 0) ConnectRows(row, 8);
        }

        int tipSections = Mathf.Max(1, Mathf.CeilToInt(tipLen / 0.35f));
        for (int i = 0; i <= tipSections; i++)
        {
            float t = i / (float)tipSections;
            float z = Mathf.Lerp(bodyEnd, safeRange, t);
            SampleFloor(z);
            int row = indicatorVertices.Count;
            float w = halfW * 1.28f * (1f - t);
            Color color = Color.Lerp(railEnd, tipPeak, t);
            Vertex(-w, z, color);
            Vertex(w, z, color);
            if (i > 0) ConnectRows(row, 2);
        }

        aimIndicatorMesh.Clear();
        aimIndicatorMesh.SetVertices(indicatorVertices);
        aimIndicatorMesh.SetColors(indicatorColors);
        aimIndicatorMesh.SetTriangles(indicatorTriangles, 0);
    }

    private Vector3 GetMouseAimDirection()
    {
        Transform playerTr = weaponManager != null ? weaponManager.transform : transform;
        Camera cam = Camera.main;
        if (cam != null)
        {
            Ray ray = cam.ScreenPointToRay(Input.mousePosition);
            Plane groundPlane = new Plane(Vector3.up, new Vector3(0f, playerTr.position.y + 1.0f, 0f));
            if (groundPlane.Raycast(ray, out float enter))
            {
                Vector3 hitPoint = ray.GetPoint(enter);
                Vector3 dir = hitPoint - playerTr.position;
                dir.y = 0f;
                if (dir.sqrMagnitude > 0.01f)
                    return dir.normalized;
            }
        }
        return playerTr.forward;
    }

    private void RotatePlayerTowardsMouse()
    {
        RotatePlayerTowardsDirection(GetMouseAimDirection());
    }

    private void RotatePlayerTowardsDirection(Vector3 dir)
    {
        if (weaponManager == null || dir.sqrMagnitude < 0.001f) return;
        dir.y = 0f;
        weaponManager.transform.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
    }

    private void TriggerPlayerAnimation(int triggerHash)
    {
        if (playerAnimator == null || !playerAnimator.isActiveAndEnabled) return;
        foreach (AnimatorControllerParameter p in playerAnimator.parameters)
        {
            if (p.type == AnimatorControllerParameterType.Trigger && p.nameHash == triggerHash)
            {
                playerAnimator.ResetTrigger(triggerHash);
                playerAnimator.SetTrigger(triggerHash);
                return;
            }
        }
    }

    private void SetAnimatorBoolSafe(int boolHash, bool value)
    {
        if (playerAnimator == null || !playerAnimator.isActiveAndEnabled) return;
        foreach (AnimatorControllerParameter p in playerAnimator.parameters)
        {
            if (p.type == AnimatorControllerParameterType.Bool && p.nameHash == boolHash)
            {
                playerAnimator.SetBool(boolHash, value);
                return;
            }
        }
    }

    // =========================================================================
    // SFX DO BUMERANGUE
    // =========================================================================

    private void EnsureSfxAudioSources()
    {
        if (sfxOneShotSource == null)
        {
            sfxOneShotSource = gameObject.AddComponent<AudioSource>();
            sfxOneShotSource.playOnAwake = false;
            sfxOneShotSource.loop = false;
            sfxOneShotSource.spatialBlend = 0f;
            if (GlobalAudioManager.Instance != null && GlobalAudioManager.Instance.sfxGroup != null)
                sfxOneShotSource.outputAudioMixerGroup = GlobalAudioManager.Instance.sfxGroup;
        }

        if (sfxLoopSource == null)
        {
            sfxLoopSource = gameObject.AddComponent<AudioSource>();
            sfxLoopSource.playOnAwake = false;
            sfxLoopSource.loop = true;
            sfxLoopSource.spatialBlend = 0f;
            if (GlobalAudioManager.Instance != null && GlobalAudioManager.Instance.sfxGroup != null)
                sfxLoopSource.outputAudioMixerGroup = GlobalAudioManager.Instance.sfxGroup;
        }
    }

    private float GetEffectiveSfxVolume(float baseVolume)
    {
        return Mathf.Clamp01(baseVolume * sfxMasterVolume * GlobalAudioManager.SFXVolumeMultiplier);
    }

    private void PlayOneShotSfx(AudioClip clip, float baseVolume = 1f, float pitch = 1f)
    {
        if (clip == null || IsInLobbyRack()) return;
        EnsureSfxAudioSources();

        float vol = GetEffectiveSfxVolume(baseVolume);
        if (vol <= 0.001f) return;

        sfxOneShotSource.pitch = Mathf.Clamp(pitch, 0.7f, 1.4f);
        sfxOneShotSource.PlayOneShot(clip, vol);
    }

    private void StartLoopSfx(AudioClip clip, float baseVolume = 0.8f, bool loop = true, float pitch = 1f)
    {
        if (clip == null || IsInLobbyRack())
        {
            StopLoopSfx();
            return;
        }

        EnsureSfxAudioSources();
        currentLoopBaseVolume = baseVolume;
        sfxLoopSource.loop = loop;
        sfxLoopSource.pitch = Mathf.Clamp(pitch, 0.7f, 1.4f);
        sfxLoopSource.volume = GetEffectiveSfxVolume(baseVolume);

        if (sfxLoopSource.clip != clip || !sfxLoopSource.isPlaying)
        {
            sfxLoopSource.clip = clip;
            sfxLoopSource.Play();
        }
    }

    private void StopLoopSfx()
    {
        if (sfxLoopSource != null && sfxLoopSource.isPlaying)
        {
            sfxLoopSource.Stop();
        }
    }

    private void UpdateLoopSfxVolume()
    {
        if (sfxLoopSource == null || !sfxLoopSource.isPlaying) return;
        if (GamePause.IsPaused || Time.timeScale <= 0.001f)
        {
            sfxLoopSource.volume = 0f;
            return;
        }
        sfxLoopSource.volume = GetEffectiveSfxVolume(currentLoopBaseVolume);
    }

    private AudioClip GetSpinClipForCharge(float charge01)
    {
        if (charge01 < 0.35f)
            return sfxGirandoCurto ?? sfxGirandoMedio ?? sfxGirandoLongo;
        if (charge01 < 0.72f)
            return sfxGirandoMedio ?? sfxGirandoLongo ?? sfxGirandoCurto;
        return sfxGirandoLongo ?? sfxGirandoMedio ?? sfxGirandoCurto;
    }

    private void PlayReflectVariationSfx(float baseVolume = 0.95f)
    {
        if (sfxRefletiuVariacoes == null || sfxRefletiuVariacoes.Length == 0)
        {
            PlayOneShotSfx(sfxRefletirInicio, baseVolume);
            return;
        }

        int count = sfxRefletiuVariacoes.Length;
        int chosen = (count == 1) ? 0 : UnityEngine.Random.Range(0, count);
        if (count > 1 && chosen == lastReflectSfxIndex)
        {
            chosen = (chosen + 1) % count;
        }
        lastReflectSfxIndex = chosen;

        AudioClip clip = sfxRefletiuVariacoes[chosen];
        if (clip != null)
        {
            PlayOneShotSfx(clip, baseVolume, UnityEngine.Random.Range(0.95f, 1.06f));
        }
    }

    private static Transform FindChildRecursive(Transform parent, string exactName)
    {
        if (parent == null) return null;
        if (parent.name.Equals(exactName, StringComparison.OrdinalIgnoreCase))
            return parent;

        for (int i = 0; i < parent.childCount; i++)
        {
            Transform found = FindChildRecursive(parent.GetChild(i), exactName);
            if (found != null) return found;
        }
        return null;
    }
}
