using UnityEngine;
using System.Collections;
using System.Collections.Generic;

public class PrimaryAttackKnife : MonoBehaviour
{
    // --- Variável que indica se a janela de dano está aberta ---
    public bool isHitboxActive { get; private set; } = false;
    public bool isAttacking { get; private set; }

    [Header("Input de Ataque")]
    public KeyCode attackKey = KeyCode.Q;

    [Header("Estado da Arma")]
    public bool hasWeapon = false;

    [Header("Required Components")]
    public Animator animator;
    public Rigidbody playerRb;
    public PlayerHealth playerHealth;
    private PlayerAttributesOffensive playerAttributes;
    private Tier4EffectManager tier4Manager;

    [Header("Weapon Hitbox")]
    public Collider handHitbox;
    private Collider equippedWeaponHitbox;
    private Collider currentHitbox;

    // Armazenar tamanhos originais para escalar com weaponRangeMelee
    private Vector3 originalHandHitboxSize;
    private Vector3 originalWeaponHitboxSize;
    private Vector3 currentOriginalSize;
    private float lastAppliedWeaponRange = 1f;

    [Header("Hades-Style Input Buffer Settings")]
    [Tooltip("Janela temporal (em segundos) que o buffer de entrada guarda os cliques")]
    public float inputBufferWindow = 0.20f;
    [Tooltip("Janela de buffer específica da adaga, em segundos")]
    public float daggerInputBufferWindow = 0.25f;
    private float currentInputBufferWindow;
    private float lastAttackInputTime = -999f;

    [Header("Attack Stats")]
    public float currentRange;
    public float defaultRange = 2f;
    public float daggerRange = 5f;
    public float swordRange = 7f;
    public float axeRange = 7.5f; 

    [Header("Soft Aim Assist")]
    [Min(0.1f)] public float aimAssistRange = 5f;
    [Min(0.1f)] public float daggerAimAssistRange = 5f;
    [Min(0.1f)] public float axeAimAssistRange = 2.5f;
    [Range(1f, 180f)] public float aimAssistConeAngle = 36f;
    [Range(1f, 180f)] public float daggerAimAssistConeAngle = 42f;
    [Range(1f, 180f)] public float axeAimAssistConeAngle = 18f;
    [Min(0.1f)] public float aimAssistCloseRange = 2f;
    [Min(0.1f)] public float aimAssistSmoothing = 14f;
    [Min(0.1f)] public float axeAimAssistSmoothing = 7f;
    [Tooltip("Ângulo máximo (graus) que o clique do mouse à frente pode desviar o ataque da direção em que o player está olhando. Cliques atrás do player são ignorados.")]
    [Range(0f, 60f)] public float maxMeleeMouseSteerAngle = 25f;
    public LayerMask enemyLayerMask = ~0;
    private Vector3 attackGuideDirection = Vector3.zero;

    [Header("VFX")]
    [Tooltip("Arraste aqui suas variações de VFX para hits NORMAIS. O script vai sortear um deles a cada hit!")]
    public GameObject[] hitImpactVariations;

    [Tooltip("VFX específico para ACERTO CRÍTICO. Se vazio, usa as variações normais mesmo em crits.")]
    public GameObject criticalHitImpactPrefab;

    // (Mantive o antigo escondido só para não dar erro se alguma outra coisa puxar ele)
    [HideInInspector] public GameObject hitImpactPrefab;

    [Header("Axe Hit SFX")]
    [Tooltip("Sons de impacto do machado em inimigos. Índice 0 = Hit 1, 1 = Hit 2, etc.")]
    public AudioClip[] axeHitSounds = new AudioClip[4];

    [Tooltip("Volume dos sons de impacto do machado (0.0 a 1.0)")]
    [Range(0f, 1f)]
    public float axeHitVolume = 0.8f;

    [Header("Axe Swing SFX (Animation Events)")]
    public AudioClip axeSwing1;
    [Range(0f, 1f)] public float swing1Volume = 0.6f;
    public AudioClip axeSwing2;
    [Range(0f, 1f)] public float swing2Volume = 0.6f;
    public AudioClip axeSwing3;
    [Range(0f, 1f)] public float swing3Volume = 0.6f;
    public AudioClip axeSwing4;
    [Range(0f, 1f)] public float swing4Volume = 0.6f;

    [Header("Trail Settings")]
    [Tooltip("Arraste aqui o TrailRenderer da arma (ou do objeto filho) para ativar automaticamente no momento do ataque.")]
    public TrailRenderer weaponTrail; 

    [Header("Settings")]
    public float attackAnimationSpeed = 1.15f;
    public float defaultAttackSpeed = 1.15f; // Para resetar a velocidade padrão
    [Tooltip("Velocidade das animações enquanto a adaga está equipada")]
    public float daggerAttackSpeed = 1.65f;
    [Tooltip("Multiplicador adicional para o terceiro golpe da adaga")]
    public float daggerThirdAttackSpeedMultiplier = 1.5f;
    public float axeAttackSpeed = 1.15f; // Velocidade aprimorada e fluida para o machado

    [Header("Combo Speed Modifiers (Fine Tuning)")]
    [Tooltip("Multiplicador de velocidade para o Hit 1")]
    public float hit1SpeedMultiplier = 1.35f;
    [Tooltip("Multiplicador de velocidade para o Hit 2")]
    public float hit2SpeedMultiplier = 1.05f; // Normalizado sem lentidão artificial!
    [Tooltip("Multiplicador de velocidade para o Hit 3")]
    public float hit3SpeedMultiplier = 1.15f;
    [Tooltip("Multiplicador de velocidade para o Hit 4")]
    public float hit4SpeedMultiplier = 1.20f;

    [Header("Weapon Damages")]
    public int[] defaultDamages = { 20, 25, 35 };
    public int[] daggerDamages = { 30, 35, 45 }; // Conforme Hp_Dano_Inimigos.pdf (Combo total = 105)
    public int[] swordDamages = { 35, 45, 60 };
    public int[] axeDamages = { 40, 45, 55, 55 }; // Conforme Hp_Dano_Inimigos.pdf (Combo total = 195)
    private int[] currentDamages;

    [Header("Combo Settings")]
    [Tooltip("Tempo limite do combo com as mãos vazias")]
    public float defaultComboResetTime = 1.2f;
    [Tooltip("Tempo limite do combo com a Adaga")]
    public float daggerComboResetTime = 1.0f;
    [Tooltip("Tempo limite do combo com a Espada")]
    public float swordComboResetTime = 1.2f;
    [Tooltip("Tempo limite do combo com o Machado")]
    public float axeComboResetTime = 1.8f;

    [HideInInspector]
    public float comboResetTime = 1.2f;

    private int comboStep = 0;

    [Header("Lunge Impulse Control")]
    [Tooltip("Se verdadeiro, aplica uma investida física (Lunge) para a frente ao atacar. Se falso, o ataque executa no lugar.")]
    public bool enableLunge = false;

    [Header("Backup Animation Timing Settings (When no Animation Events exist)")]
    [Tooltip("Delay (em segundos) para ativar o colisor de dano da Adaga")]
    public float daggerHitDelay = 0.05f;
    [Tooltip("Duração (em segundos) que o colisor da Adaga fica ativo")]
    public float daggerHitDuration = 0.2f;

    [Tooltip("Delay (em segundos) para ativar o colisor de dano do Machado")]
    public float axeHitDelay = 0.10f;
    [Tooltip("Duração (em segundos) que o colisor do Machado fica ativo")]
    public float axeHitDuration = 0.2f;

    [Tooltip("Delay (em segundos) para ativar o colisor de dano padrão")]
    public float defaultHitDelay = 0.05f;
    [Tooltip("Duração (em segundos) que o colisor padrão fica ativo")]
    public float defaultHitDuration = 0.2f;

    private float currentHitDelay = 0.15f;
    private float currentHitDuration = 0.2f;
    private bool canAttack = true;
    public bool CanAttack => canAttack;
    private bool hasBufferedAttack = false;
    private float lastAttackTime = 0f;
    private int lastAttackStartFrame = -1;
    private Coroutine comboResetCoroutine;
    private Coroutine backupAttackCoroutine;
    private AudioSource axeSwingAudioSource; // AudioSource reutilizável para interromper o swing anterior
    private bool eventFiredEnableHitbox = false;
    private bool eventFiredDisableHitbox = false;
    private bool eventFiredOpenWindow = false;
    private HashSet<GameObject> enemiesHitInThisAttack;
    private PlayerUltimate cachedPlayerUltimate;
    private Player_WeaponManager cachedWeaponManager;
    [Header("Desaceleração Progressiva por Golpe do Combo")]
    [Tooltip("Multiplicador de velocidade de movimento do Machado em cada golpe (Hit 1, 2, 3, 4). Hit 1 ágil e fluido, pesando apenas nos finalizadores.")]
    public float[] axeComboMoveMultipliers = { 0.88f, 0.74f, 0.56f, 0.22f };
    [Tooltip("Multiplicador de velocidade de movimento da Adaga/outras armas melee em cada golpe (Hit 1, 2, 3).")]
    public float[] meleeComboMoveMultipliers = { 0.92f, 0.84f, 0.76f };

    public int ComboStep => comboStep;

    private Player_WeaponManager ResolveWeaponManager()
    {
        if (cachedWeaponManager == null)
        {
            cachedWeaponManager = GetComponent<Player_WeaponManager>();
            if (cachedWeaponManager == null) cachedWeaponManager = GetComponentInParent<Player_WeaponManager>();
            if (cachedWeaponManager == null) cachedWeaponManager = GetComponentInChildren<Player_WeaponManager>();
        }
        return cachedWeaponManager;
    }

    private static bool IsRangedWeaponObject(GameObject weaponObj)
    {
        if (weaponObj == null) return false;
        WeaponOffset offset = weaponObj.GetComponent<WeaponOffset>();
        if (offset != null)
        {
            return offset.weaponType == WeaponType.Gun || offset.weaponType == WeaponType.Boomerang;
        }
        return weaponObj.GetComponent<GunAttack>() != null || weaponObj.GetComponent<BoomerangWeapon>() != null;
    }

    public bool HasDrawnMeleeWeapon()
    {
        Player_WeaponManager wm = ResolveWeaponManager();
        if (wm != null)
        {
            if (!wm.HasDrawnWeapon) return false;
            if (IsRangedWeaponObject(wm.currentWeapon)) return false;
            return hasWeapon;
        }
        return hasWeapon;
    }

    public float GetMovementSpeedMultiplier()
    {
        if (!HasDrawnMeleeWeapon() || !isAttacking || comboStep <= 0) return 1f;

        if (IsAxeEquipped())
        {
            if (axeComboMoveMultipliers != null && axeComboMoveMultipliers.Length > 0)
            {
                int idx = Mathf.Clamp(comboStep - 1, 0, axeComboMoveMultipliers.Length - 1);
                return Mathf.Clamp01(axeComboMoveMultipliers[idx]);
            }
            if (comboStep == 1) return 0.45f;
            if (comboStep == 2) return 0.34f;
            if (comboStep == 3) return 0.24f;
            return 0.04f;
        }

        if (meleeComboMoveMultipliers != null && meleeComboMoveMultipliers.Length > 0)
        {
            int idx = Mathf.Clamp(comboStep - 1, 0, meleeComboMoveMultipliers.Length - 1);
            return Mathf.Clamp01(meleeComboMoveMultipliers[idx]);
        }

        if (comboStep == 1) return 0.65f;
        if (comboStep == 2) return 0.52f;
        return 0.36f;
    }

    private void OnDisable()
    {
        ResetCombo();
    }

    private void Start()
    {
        defaultAttackSpeed = attackAnimationSpeed; // Salva a velocidade customizada do Inspector (como a da Adaga) antes de qualquer troca
        currentInputBufferWindow = inputBufferWindow;
        enemiesHitInThisAttack = new HashSet<GameObject>();
        EquipDefaultWeapon();
        Player_WeaponManager wmStart = ResolveWeaponManager();
        if (wmStart != null)
        {
            hasWeapon = wmStart.HasDrawnWeapon && !IsRangedWeaponObject(wmStart.currentWeapon);
        }
        else
        {
            hasWeapon = false;
        }
        isAttacking = false;
        isHitboxActive = false;

        SetTrailsEmitting(false);

        // Buscar PlayerAttributesOffensive
        playerAttributes = GetComponent<PlayerAttributesOffensive>();
        if (playerAttributes == null)
        {
            Debug.LogError("❌ PrimaryAttackKnife: PlayerAttributesOffensive NÃO ENCONTRADO!");
            Debug.LogError("   → Adicione PlayerAttributesOffensive ao GameObject 'astronaut'!");
        }
        else
        {
            Debug.Log("✅ PrimaryAttackKnife: PlayerAttributesOffensive encontrado!");
        }
    }

    private void Update()
    {
        try
        {
            // Pressione L para imprimir diagnósticos de ataque no console do Unity
            if (Input.GetKeyDown(KeyCode.L))
            {
                Debug.LogWarning($"=== DIAGNÓSTICO DE ATAQUE ===");
                Debug.LogWarning($"[PrimaryAttackKnife] Script Ativo: {enabled}, Objeto: {gameObject.name}, Ativo na Hierarquia: {gameObject.activeInHierarchy}");
                Debug.LogWarning($"[PrimaryAttackKnife] Animator associado: {(animator != null ? animator.name : "null")}, Animator Ativo: {(animator != null ? animator.isActiveAndEnabled.ToString() : "false")}");
                Debug.LogWarning($"[PrimaryAttackKnife] Controller: {(animator != null && animator.runtimeAnimatorController != null ? animator.runtimeAnimatorController.name : "null")}");
                Debug.LogWarning($"[PrimaryAttackKnife] canAttack: {canAttack}, hasWeapon: {hasWeapon}, isAttacking: {isAttacking}");
                Debug.LogWarning($"[PrimaryAttackKnife] hitbox: {(currentHitbox != null ? currentHitbox.name : "null")}, hitboxEnabled: {(currentHitbox != null ? currentHitbox.enabled.ToString() : "false")}");
            }

            // Aplicar weapon range scale dinamicamente
            if (playerAttributes != null && currentHitbox != null)
            {
                if (Mathf.Abs(playerAttributes.weaponRangeMelee - lastAppliedWeaponRange) > 0.01f)
                {
                    ApplyWeaponRangeScale();
                    lastAppliedWeaponRange = playerAttributes.weaponRangeMelee;
                }
            }

            // Manter attack speed durante combo (incluindo os multiplicadores específicos de cada passo do combo do machado)
            if (isAttacking && playerAttributes != null && animator != null && animator.isActiveAndEnabled)
            {
                float stepSpeedMult = 1.0f;
                
                // Verifica qual arma está equipada
                bool isAxe = IsAxeEquipped();
                bool isDagger = IsDaggerEquipped();

                if (isAxe)
                {
                    if (comboStep == 1) stepSpeedMult = hit1SpeedMultiplier;
                    else if (comboStep == 2) stepSpeedMult = hit2SpeedMultiplier;
                    else if (comboStep == 3) stepSpeedMult = hit3SpeedMultiplier;
                    else if (comboStep == 4) stepSpeedMult = hit4SpeedMultiplier;
                }
                else if (isDagger && comboStep == 3)
                {
                    stepSpeedMult = daggerThirdAttackSpeedMultiplier;
                }

                float targetSpeed = attackAnimationSpeed * playerAttributes.attackSpeedMelee * stepSpeedMult;
                if (Mathf.Abs(animator.speed - targetSpeed) > 0.01f)
                {
                    animator.speed = targetSpeed;
                }

                if (isHitboxActive && (isAxe || IsAxeEquipped()))
                {
                    PerformActiveMeleeSweep();
                }
            }
            else if (!isAttacking && !isHitboxActive)
            {
                // Garante que o Trail da arma (Machado/Adaga) nunca fique emitindo enquanto anda/corre
                if (cachedPlayerUltimate == null)
                    cachedPlayerUltimate = GetComponent<PlayerUltimate>() ?? GetComponentInParent<PlayerUltimate>();
                if (cachedPlayerUltimate == null || !cachedPlayerUltimate.IsUltimateActive())
                {
                    SetTrailsEmitting(false);
                }
            }

            // --- DETECÇÃO DE INPUTS DE ATAQUE ---
            // Sem arma melee empunhada na mão (desarmado, coldre ou arma à distância), ignora cliques e não trava rotação/mira
            if (!HasDrawnMeleeWeapon())
            {
                if (isAttacking || isHitboxActive || hasBufferedAttack)
                {
                    ResetCombo();
                }
                return;
            }

            bool isLightPressed = (Input.GetKeyDown(attackKey) || Input.GetMouseButtonDown(0));

            if (isLightPressed)
            {
                lastAttackInputTime = Time.time;

                if (IsAnyUIOpen())
                {
                    return;
                }

                if (canAttack)
                {
                    if (comboResetCoroutine != null) StopCoroutine(comboResetCoroutine);
                    PerformNextAttack();
                }
                else
                {
                    hasBufferedAttack = true;
                    int maxComboSteps = GetMaxComboSteps();
                    int nextStep = (comboStep >= maxComboSteps) ? 1 : comboStep + 1;
                    Debug.Log($"[PrimaryAttackKnife] Input buffered para o próximo passo do combo ({nextStep}/{maxComboSteps}).");
                }
            }
            else if (hasBufferedAttack && canAttack && (Time.time - lastAttackInputTime <= currentInputBufferWindow))
            {
                hasBufferedAttack = false;
                if (comboResetCoroutine != null) StopCoroutine(comboResetCoroutine);
                PerformNextAttack();
            }
        }
        catch (System.Exception)
        {
            // Evita crashar o loop de update se referências estiverem se restabelecendo
        }
    }

    /// <summary>
    /// Cancela a animação e o estado de ataque atual imediatamente para permitir que o Dash execute (Dash-Canceling estilo Hades).
    /// </summary>
    public void CancelAttackForDash()
    {
        isAttacking = false;
        canAttack = true;
        hasBufferedAttack = false;
        lastAttackInputTime = -999f;

        if (animator != null)
        {
            animator.speed = 1.0f;
            animator.applyRootMotion = false;
        }

        DisableHitbox();
        SetTrailsEmitting(false);

        if (comboResetCoroutine != null)
        {
            StopCoroutine(comboResetCoroutine);
        }

        Debug.Log("[PrimaryAttackKnife] Ataque cancelado via Dash-Canceling (Estilo Hades).");
    }

    public int GetMaxComboSteps()
    {
        // Garante que axeDamages tenha 4 elementos mesmo se o Inspector da Unity tiver salvo com 2 elementos
        if (axeDamages == null || axeDamages.Length < 4)
        {
            axeDamages = new int[] { 45, 60, 110, 150 };
        }

        Player_WeaponManager wm = GetComponent<Player_WeaponManager>() ?? GetComponentInParent<Player_WeaponManager>();
        if (wm != null && wm.rightHand != null && wm.rightHand.childCount > 0)
        {
            WeaponOffset offset = wm.rightHand.GetChild(0).GetComponent<WeaponOffset>();
            if (offset != null && offset.weaponType == WeaponType.Axe)
            {
                return 4;
            }
        }
        
        if (currentDamages != null && currentDamages.Length > 0)
        {
            return Mathf.Max(currentDamages.Length, 4);
        }
        return 4;
    }

    private bool IsAnyUIOpen()
    {
        if (DialogManager.BlocksGameplayInput || GamePause.IsPaused) return true;
        if (CheatConsole.IsOpen) return true;
        if (InventoryUI.Instance != null && InventoryUI.Instance.IsOpen()) return true;
        if (SyntheticBagUI.Instance != null && SyntheticBagUI.Instance.IsOpen()) return true;
        if (CraftingUI.Instance != null && CraftingUI.Instance.IsOpen()) return true;
        if (JournalBookUI.Instance != null && JournalBookUI.Instance.IsOpen) return true;
        if (EptinhoMenuController.instancia != null && EptinhoMenuController.instancia.IsOpen()) return true;
        if (MerchantUIController.HasInstance && MerchantUIController.Instance.IsUiOpen()) return true;
        return false;
    }

    private void PerformNextAttack()
    {
        try
        {
            if (!HasDrawnMeleeWeapon())
            {
                ResetCombo();
                return;
            }

            // Garante que o animator seja dinamicamente recuperado do modelo ativo ou do WeaponManager se estiver nulo ou desativado
            Player_WeaponManager wmRef = GetComponent<Player_WeaponManager>() ?? GetComponentInParent<Player_WeaponManager>();
            if (wmRef != null && wmRef.playerAnimator != null && wmRef.playerAnimator.isActiveAndEnabled)
            {
                animator = wmRef.playerAnimator;
            }
            else if (animator == null || !animator.isActiveAndEnabled)
            {
                animator = GetComponentInChildren<Animator>(false) ?? GetComponentInParent<Animator>();
            }

            if (animator == null || !animator.isActiveAndEnabled)
            {
                Debug.LogError("[PrimaryAttackKnife] Critical: Active Animator not found or disabled! Aborting attack sequence.");
                canAttack = true;
                isAttacking = false;
                return;
            }

            // Garante que o colisor esteja desativado ao iniciar um novo golpe para evitar hitboxes fantasmas residuais
            isHitboxActive = false;
            if (currentHitbox != null) currentHitbox.enabled = false;
            eventFiredEnableHitbox = false;
            eventFiredDisableHitbox = false;
            eventFiredOpenWindow = false;

            isAttacking = true;
            canAttack = false;
            hasBufferedAttack = false;
            lastAttackTime = Time.time;
            lastAttackStartFrame = Time.frameCount;
            comboStep++;

            // Captura a direção guia deste golpe (cursor do mouse quando em MouseAim, ou direção do movimento/personagem)
            CaptureAttackGuideDirection();
            ApplyInitialSmallConeSnap();

            // Ativa o rastro para cada novo ataque do combo (Hit 1, 2, 3, 4)
            SetTrailsEmitting(true);

            // Loop do combo de volta para o primeiro hit se passar do limite de ataques
            int maxComboSteps = GetMaxComboSteps();
            if (comboStep > maxComboSteps)
            {
                comboStep = 1;
            }

            Debug.Log($"⚔️ [PrimaryAttackKnife] Executando Golpe {comboStep}/{maxComboSteps} do Combo!");

            bool isAxeAttack = IsAxeEquipped();
            bool isDaggerAttack = IsDaggerEquipped();
            if (isAxeAttack || isDaggerAttack)
            {
                animator.applyRootMotion = false;
            }

            animator.ResetTrigger("Attack");
            animator.SetInteger("ComboStep", comboStep);
            animator.SetTrigger("Attack");


            // --- LUNGE FORWARD FOR ATTACKS (Apenas se enableLunge for ativado) ---
            if (enableLunge)
            {
                if (playerRb == null) playerRb = GetComponent<Rigidbody>();
                if (playerRb != null)
                {
                    float lungeForce = 3.5f; // lunge padrão
                    Player_WeaponManager wm = GetComponent<Player_WeaponManager>();
                    if (wm != null && wm.rightHand != null && wm.rightHand.childCount > 0)
                    {
                        WeaponOffset offsetData = wm.rightHand.GetChild(0).GetComponent<WeaponOffset>();
                        if (offsetData != null)
                        {
                            if (offsetData.weaponType == WeaponType.Axe)
                            {
                                lungeForce = 7.5f; // Machado lunge mais forte e pesado
                            }
                            else if (offsetData.weaponType == WeaponType.Dagger)
                            {
                                lungeForce = 5f; // Adaga lunge médio rápido
                            }
                        }
                    }

                    // Aplica impulso na direção frontal do jogador com verificação de parede próxima (Raycast)
                    Vector3 lungeDir = transform.forward;
                    if (Physics.Raycast(transform.position + Vector3.up * 0.5f, lungeDir, out RaycastHit wallHit, 1.2f))
                    {
                        lungeForce *= 0.15f; // Evita atravessar a geometria de paredes
                    }

                    playerRb.linearVelocity = new Vector3(lungeDir.x * lungeForce, playerRb.linearVelocity.y, lungeDir.z * lungeForce);
                    Debug.Log($"[PrimaryAttackKnife] Lunge aplicado com força {lungeForce} na direção {lungeDir}");
                }
            }

            // Aplicar Attack Speed multiplicada pela velocidade específica de cada passo do combo (apenas para o Machado)
            if (playerAttributes != null)
            {
                float stepSpeedMult = 1.0f;
                
                // Verifica qual arma está equipada
                bool isAxe = IsAxeEquipped();
                bool isDagger = IsDaggerEquipped();

                if (isAxe)
                {
                    if (comboStep == 1) stepSpeedMult = hit1SpeedMultiplier;
                    else if (comboStep == 2) stepSpeedMult = hit2SpeedMultiplier;
                    else if (comboStep == 3) stepSpeedMult = hit3SpeedMultiplier;
                    else if (comboStep == 4) stepSpeedMult = hit4SpeedMultiplier;
                }
                else if (isDagger && comboStep == 3)
                {
                    stepSpeedMult = daggerThirdAttackSpeedMultiplier;
                }

                animator.speed = attackAnimationSpeed * playerAttributes.attackSpeedMelee * stepSpeedMult;
            }

            if (comboResetCoroutine != null) StopCoroutine(comboResetCoroutine);
            comboResetCoroutine = StartCoroutine(ResetComboAfterTime());

            // Inicia a corrotina de backup caso a animação do modelo não tenha eventos configurados (ex: Goku/custom)
            if (backupAttackCoroutine != null) StopCoroutine(backupAttackCoroutine);
            backupAttackCoroutine = StartCoroutine(BackupAttackSequenceCoroutine());
        }
        catch (System.Exception ex)
        {
            Debug.LogError($"[PrimaryAttackKnife] Error during PerformNextAttack: {ex.Message}");
            canAttack = true;
            isAttacking = false;
        }
    }

    private bool TryGetMouseAimDirection(out Vector3 mouseDir)
    {
        mouseDir = Vector3.zero;
        Camera cam = Camera.main;
        if (cam == null) return false;

        Ray ray = cam.ScreenPointToRay(Input.mousePosition);
        Plane playerPlane = new Plane(Vector3.up, transform.position);
        if (!playerPlane.Raycast(ray, out float enter)) return false;

        Vector3 worldPoint = ray.GetPoint(enter);
        Vector3 dir = Vector3.ProjectOnPlane(worldPoint - transform.position, Vector3.up);
        if (dir.sqrMagnitude <= 0.0004f) return false;

        mouseDir = dir.normalized;
        return true;
    }

    private void CaptureAttackGuideDirection()
    {
        // Direção base sempre ancorada em para onde o player está olhando (ou se movendo com WASD)
        Vector3 baseForward = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
        PlayerM pm = GetComponent<PlayerM>();
        if (pm == null) pm = GetComponentInParent<PlayerM>();
        if (pm != null && pm.MoveDirection.sqrMagnitude > 0.01f)
        {
            baseForward = Vector3.ProjectOnPlane(pm.MoveDirection, Vector3.up);
        }
        if (baseForward.sqrMagnitude <= 0.0001f) baseForward = Vector3.forward;
        baseForward.Normalize();

        // Quando em MouseAim, o mouse apenas dá um leve ajuste SE estiver à frente do player (<= 80°),
        // limitado a maxMeleeMouseSteerAngle. Clicar atrás do player JAMAIS gira o personagem 180°!
        if (AimSettings.IsMouseAim && maxMeleeMouseSteerAngle > 0.5f && TryGetMouseAimDirection(out Vector3 mouseDir))
        {
            float angleToMouse = Vector3.Angle(baseForward, mouseDir);
            if (angleToMouse <= 80f)
            {
                float maxRadians = maxMeleeMouseSteerAngle * Mathf.Deg2Rad;
                attackGuideDirection = Vector3.RotateTowards(baseForward, mouseDir, maxRadians, 0f).normalized;
                return;
            }
        }

        attackGuideDirection = baseForward;
    }

    private void ApplyInitialSmallConeSnap()
    {
        // Machado usa apenas rotação suave sutil (sem snap instantâneo brusco no clique)
        if (IsAxeEquipped()) return;

        Vector3 assisted = GetAimAssistDirection(useAttackGuide: true);
        if (assisted.sqrMagnitude <= 0.0001f) return;

        GetAimAssistSettings(out _, out float coneAngle);
        float maxInstantSnapAngle = Mathf.Clamp(coneAngle * 0.5f, 6f, 25f);
        Vector3 currentFwd = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
        if (currentFwd.sqrMagnitude > 0.0001f && Vector3.Angle(currentFwd, assisted) <= maxInstantSnapAngle)
        {
            transform.rotation = Quaternion.LookRotation(assisted, Vector3.up);
        }
    }

    public float GetEffectiveAimAssistSmoothing()
    {
        if (IsAxeEquipped())
        {
            return Mathf.Max(1f, axeAimAssistSmoothing);
        }
        return Mathf.Max(1f, aimAssistSmoothing);
    }

    public Vector3 GetMeleeAttackFacingDirection()
    {
        if (!HasDrawnMeleeWeapon())
        {
            return Vector3.zero;
        }

        Vector3 assisted = GetAimAssistDirection(useAttackGuide: true);
        if (assisted.sqrMagnitude > 0.0001f)
        {
            return assisted;
        }

        // Sem alvo dentro do cone estreito: mantém a direção ancorada no olhar do player (com eventual leve ajuste frontal do mouse)
        if (attackGuideDirection.sqrMagnitude > 0.0001f)
        {
            return attackGuideDirection;
        }

        return Vector3.zero;
    }

    public Vector3 GetAimAssistDirection()
    {
        return GetAimAssistDirection(useAttackGuide: false);
    }

    private Vector3 GetAimAssistDirection(bool useAttackGuide)
    {
        GetAimAssistSettings(out float searchRange, out float coneAngle);
        float halfConeAngle = Mathf.Clamp(coneAngle * 0.5f, 4f, 45f);

        Vector3 guideDir = Vector3.zero;
        if (useAttackGuide && attackGuideDirection.sqrMagnitude > 0.0001f)
        {
            guideDir = attackGuideDirection;
        }
        else if (AimSettings.IsMouseAim && TryGetMouseAimDirection(out Vector3 mouseDir))
        {
            guideDir = mouseDir;
        }
        else
        {
            guideDir = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
        }

        if (guideDir.sqrMagnitude <= 0.0001f) return Vector3.zero;
        guideDir.Normalize();

        int layerMask = enemyLayerMask.value == 0 ? Physics.AllLayers : enemyLayerMask.value;
        Collider[] nearbyColliders = Physics.OverlapSphere(
            transform.position,
            searchRange,
            layerMask,
            QueryTriggerInteraction.Ignore);

        Vector3 bestDirection = Vector3.zero;
        float bestScore = float.PositiveInfinity;
        HashSet<GameObject> evaluatedTargets = new HashSet<GameObject>();

        foreach (Collider nearbyCollider in nearbyColliders)
        {
            GameObject target = ResolveEnemyTarget(nearbyCollider);
            if (target == null || !evaluatedTargets.Add(target)) continue;

            // Usa o ponto mais próximo da superfície do colisor (muito mais preciso em Bosses/Casulo grandes)
            Vector3 targetPoint = nearbyCollider.bounds.ClosestPoint(transform.position);
            Vector3 toTarget = Vector3.ProjectOnPlane(targetPoint - transform.position, Vector3.up);
            if (toTarget.sqrMagnitude <= 0.001f)
            {
                toTarget = Vector3.ProjectOnPlane(target.transform.position - transform.position, Vector3.up);
            }

            float distance = toTarget.magnitude;
            if (distance <= 0.001f || distance > searchRange) continue;

            Vector3 dirToTarget = toTarget / distance;
            float angle = Vector3.Angle(guideDir, dirToTarget);

            // RESPEITA RIGOROSAMENTE o cone pequeno ao redor da direção do mouse/guia:
            // Pilares ou inimigos que nasçam do lado ou atrás JAMAIS roubam a mira!
            if (angle > halfConeAngle) continue;

            // Pontuação: prioriza quem está mais alinhado com o mouse, com leve desempate por proximidade.
            // Pilares recebem leve penalidade apenas se um Boss/Inimigo real estiver dentro do mesmo cone estreito.
            bool isPillar = target.GetComponent<CrystalPillar>() != null || target.GetComponentInParent<CrystalPillar>() != null;
            float pillarTiebreakPenalty = isPillar ? 6.0f : 0f;
            float score = angle + (distance * 1.15f) + pillarTiebreakPenalty;

            if (score < bestScore)
            {
                bestScore = score;
                bestDirection = dirToTarget;
            }
        }

        return bestDirection;
    }

    private void GetAimAssistSettings(out float searchRange, out float coneAngle)
    {
        searchRange = aimAssistRange;
        coneAngle = aimAssistConeAngle;

        Player_WeaponManager weaponManager = GetComponent<Player_WeaponManager>() ??
                                             GetComponentInParent<Player_WeaponManager>();
        WeaponOffset weapon = weaponManager != null && weaponManager.rightHand != null &&
                              weaponManager.rightHand.childCount > 0
            ? weaponManager.rightHand.GetChild(0).GetComponent<WeaponOffset>()
            : null;

        if (weapon != null && weapon.weaponType == WeaponType.Dagger)
        {
            searchRange = daggerAimAssistRange;
            coneAngle = daggerAimAssistConeAngle;
        }
        else if ((weapon != null && weapon.weaponType == WeaponType.Axe) || IsAxeEquipped())
        {
            searchRange = axeAimAssistRange;
            coneAngle = axeAimAssistConeAngle;
        }
    }

    private GameObject ResolveEnemyTarget(Collider collider)
    {
        DummyHealth dummyHealth = collider.GetComponentInParent<DummyHealth>();
        if (dummyHealth != null && dummyHealth.CurrentHealth > 0)
            return dummyHealth.gameObject;

        ShardSwarmHealth swarmHealth = collider.GetComponentInParent<ShardSwarmHealth>();
        if (swarmHealth != null && swarmHealth.CurrentHealth > 0)
            return swarmHealth.gameObject;

        return null;
    }

    private bool ActiveAttackHasAnimationEvents()
    {
        if (animator == null || !animator.isActiveAndEnabled) return false;

        AnimatorClipInfo[] nextClips = animator.GetNextAnimatorClipInfo(0);
        if (CheckClipsForHitboxEvent(nextClips)) return true;

        AnimatorClipInfo[] curClips = animator.GetCurrentAnimatorClipInfo(0);
        if (CheckClipsForHitboxEvent(curClips)) return true;

        return IsAxeEquipped();
    }

    private bool CheckClipsForHitboxEvent(AnimatorClipInfo[] clips)
    {
        if (clips == null) return false;
        for (int i = 0; i < clips.Length; i++)
        {
            AnimationClip clip = clips[i].clip;
            if (clip == null || clip.events == null) continue;
            for (int e = 0; e < clip.events.Length; e++)
            {
                string fn = clip.events[e].functionName;
                if (fn == "EnableHitbox" || fn == "OpenAttackWindow")
                {
                    return true;
                }
            }
        }
        return false;
    }

    private System.Collections.IEnumerator BackupAttackSequenceCoroutine()
    {
        // Aguarda 1 frame para o Animator iniciar a transição ao clipe do golpe atual
        yield return null;

        float speedMultiplier = 1f;
        if (playerAttributes != null)
        {
            speedMultiplier = attackAnimationSpeed * playerAttributes.attackSpeedMelee;

            if (IsDaggerEquipped() && comboStep == 3)
            {
                speedMultiplier *= daggerThirdAttackSpeedMultiplier;
            }
        }
        if (speedMultiplier <= 0.1f) speedMultiplier = 1f;

        // Se o clipe tem Animation Events reais (ex.: todos os golpes do Machado), NÃO atropela os eventos!
        // Apenas mantém um failsafe generoso contra travamento caso alguma transição seja interrompida.
        if (ActiveAttackHasAnimationEvents())
        {
            float failsafeWait = Mathf.Clamp(1.65f / speedMultiplier, 0.75f, 2.2f);
            yield return new WaitForSeconds(failsafeWait);

            if (isAttacking && !eventFiredOpenWindow)
            {
                if (isHitboxActive) DisableHitbox();
                OpenAttackWindow();
            }
            yield break;
        }

        // Fallback apenas para animações customizadas sem Animation Events
        yield return new WaitForSeconds(currentHitDelay / speedMultiplier);
        if (!eventFiredEnableHitbox)
        {
            EnableHitbox();
        }

        yield return new WaitForSeconds(currentHitDuration / speedMultiplier);
        if (!eventFiredDisableHitbox)
        {
            DisableHitbox();
        }

        yield return new WaitForSeconds(0.1f / speedMultiplier);
        if (!eventFiredOpenWindow)
        {
            OpenAttackWindow();
        }
    }

    /// <summary>
    /// Varredura ativa em arco frontal (Ataques 1-3) e impacto pesado em área (Ataque 4) para o Machado.
    /// Complementa o colisor fino da lâmina garantindo detecção limpa e consistente no Ataque 2 e Ataque 4.
    /// </summary>
    private void PerformActiveMeleeSweep()
    {
        if (!isHitboxActive || !isAttacking) return;

        float rangeScale = playerAttributes != null ? Mathf.Clamp(playerAttributes.weaponRangeMelee, 0.7f, 2.5f) : 1f;
        Vector3 playerFwd = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
        if (playerFwd.sqrMagnitude < 0.0001f) playerFwd = Vector3.forward;
        playerFwd.Normalize();

        if (comboStep == 4)
        {
            // Ataque 4 (Slam pesado com duas mãos): impacto generoso na frente do player
            Vector3 slamCenter = transform.position + Vector3.up * 0.9f + playerFwd * (1.70f * rangeScale);
            float slamRadius = 2.55f * rangeScale;
            Collider[] slamHits = Physics.OverlapSphere(slamCenter, slamRadius, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < slamHits.Length; i++)
            {
                Collider col = slamHits[i];
                if (col == null || col.transform.IsChildOf(transform)) continue;

                Vector3 closest = col.bounds.ClosestPoint(slamCenter);
                if (Mathf.Abs(closest.y - slamCenter.y) > 2.6f) continue;

                RochaGeocinese orb = col.GetComponent<RochaGeocinese>();
                if (orb == null) orb = col.GetComponentInParent<RochaGeocinese>();
                if (orb != null)
                {
                    orb.AcionarOrbe();
                    continue;
                }

                RegisterHit(col);
            }
            return;
        }

        // Ataques 1, 2 e 3: arco frontal amplo de corte horizontal (corrige o Ataque 2 rápido que falhava no BoxCollider fino)
        Vector3 sweepOrigin = transform.position + Vector3.up * 1.0f;
        float reach = (comboStep == 2 ? 3.25f : 3.05f) * rangeScale;
        float halfArcAngle = comboStep == 2 ? 80f : 72f;

        Collider[] hits = Physics.OverlapSphere(sweepOrigin, reach, ~0, QueryTriggerInteraction.Collide);
        for (int i = 0; i < hits.Length; i++)
        {
            Collider col = hits[i];
            if (col == null || col.transform.IsChildOf(transform)) continue;

            Vector3 closest = col.bounds.ClosestPoint(sweepOrigin);
            if (Mathf.Abs(closest.y - sweepOrigin.y) > 2.35f) continue;

            Vector3 flatToTarget = Vector3.ProjectOnPlane(closest - sweepOrigin, Vector3.up);
            float flatDist = flatToTarget.magnitude;
            if (flatDist > reach) continue;

            bool withinArc = flatDist <= 1.25f || Vector3.Angle(playerFwd, flatToTarget / flatDist) <= halfArcAngle;
            if (!withinArc) continue;

            RochaGeocinese orb = col.GetComponent<RochaGeocinese>();
            if (orb == null) orb = col.GetComponentInParent<RochaGeocinese>();
            if (orb != null)
            {
                orb.AcionarOrbe();
                continue;
            }

            RegisterHit(col);
        }
    }

    public void RegisterHit(Collider enemyCollider)
    {
        if (!isHitboxActive || enemyCollider == null) return;

        // Busca explícita (sem ?? em UnityEngine.Object, que pode falhar em colisores filhos!)
        DummyHealth enemy = enemyCollider.GetComponent<DummyHealth>();
        if (enemy == null) enemy = enemyCollider.GetComponentInParent<DummyHealth>();

        ShardSwarmHealth swarmEnemy = enemyCollider.GetComponent<ShardSwarmHealth>();
        if (swarmEnemy == null) swarmEnemy = enemyCollider.GetComponentInParent<ShardSwarmHealth>();

        InvulnerableShieldNPC invShield = enemyCollider.GetComponent<InvulnerableShieldNPC>();
        if (invShield == null) invShield = enemyCollider.GetComponentInParent<InvulnerableShieldNPC>();

        MerchantVFX merchantVfx = enemyCollider.GetComponent<MerchantVFX>();
        if (merchantVfx == null) merchantVfx = enemyCollider.GetComponentInParent<MerchantVFX>();

        if (merchantVfx != null)
        {
            if (!enemiesHitInThisAttack.Contains(merchantVfx.gameObject))
            {
                enemiesHitInThisAttack.Add(merchantVfx.gameObject);
                Vector3 contactPoint = enemyCollider.ClosestPoint(transform.position + Vector3.up * 0.8f);
                merchantVfx.TriggerMerchantHitReaction(contactPoint);
            }
            if (enemy == null && swarmEnemy == null) return;
        }

        if (invShield != null)
        {
            if (!enemiesHitInThisAttack.Contains(invShield.gameObject))
            {
                enemiesHitInThisAttack.Add(invShield.gameObject);
                Vector3 contactPoint = enemyCollider.ClosestPoint(transform.position + Vector3.up * 0.8f);
                invShield.TriggerShield(contactPoint);
            }
            if (enemy == null && swarmEnemy == null) return;
        }

        if (enemy == null && swarmEnemy == null) return;

        // Anti-hit-duplo: usa o GameObject de vida do inimigo para garantir 1 hit único por golpe
        GameObject targetGO = enemy != null ? enemy.gameObject : swarmEnemy.gameObject;

        if (enemiesHitInThisAttack.Contains(targetGO)) return;
        enemiesHitInThisAttack.Add(targetGO);

        if (comboStep > 0 && comboStep <= currentDamages.Length)
        {
            int baseDamage = currentDamages[comboStep - 1];
            int finalDamage = baseDamage;
            bool isCritical = false;

            // Aplicar multiplicador de dano BASE
            if (playerAttributes != null)
                finalDamage = Mathf.RoundToInt(baseDamage * playerAttributes.baseDamageMultiplier);

            // Aplicar multiplicador de dano do PlayerHealth
            if (playerHealth != null)
                finalDamage = Mathf.RoundToInt(finalDamage * playerHealth.damageMultiplier);

            // Calcular crítico (incluindo bônus de Esquiva Perfeita)
            DashM dashRef = GetComponent<DashM>() ?? GetComponentInParent<DashM>();
            bool guaranteedCrit = dashRef != null && dashRef.ConsumeGuaranteedCrit();

            if (guaranteedCrit || (playerAttributes != null && Random.Range(0f, 100f) < playerAttributes.critChance))
            {
                float critMult = playerAttributes != null ? playerAttributes.critMultiplier : 1.5f;
                finalDamage = Mathf.RoundToInt(finalDamage * critMult);
                isCritical = true;
            }

            Debug.Log($"🗡️ [KNIFE DIAGNOSTIC] base={baseDamage} | attrMult={(playerAttributes != null ? playerAttributes.baseDamageMultiplier : 1)} | healthMult={(playerHealth != null ? playerHealth.damageMultiplier : 1)} | critMult={(isCritical ? playerAttributes.critMultiplier : 1)} => finalDamage={finalDamage}");

            // Aplica dano no componente correto
            if (enemy != null)
            {
                enemy.TakeDamage(finalDamage, isCritical);
                if (tier4Manager == null)
                    tier4Manager = GetComponent<Tier4EffectManager>()
                                ?? GetComponentInParent<Tier4EffectManager>()
                                ?? FindFirstObjectByType<Tier4EffectManager>();
                if (tier4Manager != null) tier4Manager.ApplyDamageDealtEffects(finalDamage);
                if (tier4Manager != null) tier4Manager.ApplyAreaDamageEffects(enemy.gameObject, finalDamage);

                // Efeitos T4 on-hit (ex: Poison) — só se o inimigo sobreviveu ao golpe
                if (tier4Manager == null)
                    tier4Manager = GetComponent<Tier4EffectManager>()
                                ?? GetComponentInParent<Tier4EffectManager>()
                                ?? FindFirstObjectByType<Tier4EffectManager>();
                if (tier4Manager != null && enemy != null && enemy.CurrentHealth > 0)
                    tier4Manager.ApplyOnHitEffects(enemy.gameObject, isCritical);
                if (playerAttributes != null && playerAttributes.slowOnHit > 0f)
                {
                    enemy.ApplySlow(playerAttributes.slowOnHit, 3.0f);
                }
            }
            else if (swarmEnemy != null)
            {
                swarmEnemy.TakeDamage(finalDamage, isCritical);
                if (tier4Manager == null)
                    tier4Manager = GetComponent<Tier4EffectManager>()
                                ?? GetComponentInParent<Tier4EffectManager>()
                                ?? FindFirstObjectByType<Tier4EffectManager>();
                if (tier4Manager != null) tier4Manager.ApplyDamageDealtEffects(finalDamage);
                if (tier4Manager != null) tier4Manager.ApplyAreaDamageEffects(swarmEnemy.gameObject, finalDamage);
                if (tier4Manager != null && swarmEnemy.CurrentHealth > 0)
                    tier4Manager.ApplyOnHitEffects(swarmEnemy.gameObject, isCritical);
                if (playerAttributes != null && playerAttributes.slowOnHit > 0f)
                {
                    swarmEnemy.ApplySlow(playerAttributes.slowOnHit, 3.0f);
                }
            }

            // Aplicar Knockback — o Rigidbody pode estar no pai (ex: ShardSwarm)
            if (playerAttributes != null)
            {
                Rigidbody enemyRb = enemyCollider.GetComponent<Rigidbody>()
                                 ?? enemyCollider.GetComponentInParent<Rigidbody>();
                if (enemyRb != null)
                {
                    float enemyKnockbackResist = enemy != null ? enemy.knockbackResistance : 0f;
                    Vector3 knockbackDirection = (enemyCollider.transform.position - transform.position).normalized;
                    knockbackDirection.y = 0;
                    float knockbackForce = playerAttributes.knockback * 10f * Mathf.Clamp01(1f - enemyKnockbackResist);
                    if (knockbackForce > 0.001f)
                        enemyRb.AddForce(knockbackDirection * knockbackForce, ForceMode.Impulse);
                }
            }

            // Escolhe o VFX: crítico usa prefab dedicado, normal sorteia das variações
            GameObject vfxToSpawn = null;

            if (isCritical && criticalHitImpactPrefab != null)
            {
                // Hit crítico com VFX dedicado!
                vfxToSpawn = criticalHitImpactPrefab;
            }
            else if (hitImpactVariations != null && hitImpactVariations.Length > 0)
            {
                // Hit normal: sorteia entre as variações
                vfxToSpawn = hitImpactVariations[Random.Range(0, hitImpactVariations.Length)];
            }
            else
            {
                // Fallback: prefab legado
                vfxToSpawn = hitImpactPrefab;
            }

            if (vfxToSpawn != null)
            {
                Vector3 hitPoint = enemyCollider.ClosestPoint(transform.position + Vector3.up);
                GameObject hitVFX = Instantiate(vfxToSpawn, hitPoint, Quaternion.identity);
                Destroy(hitVFX, 2f);
            }

            // --- SFX de impacto do Machado (interrompe o swing no ar ao conectar) ---
            if (axeHitSounds != null && comboStep > 0 && comboStep <= axeHitSounds.Length)
            {
                AudioClip hitClip = axeHitSounds[comboStep - 1];
                if (hitClip != null)
                {
                    // Interrompe o som de swing (whoosh) para que não se misture com o impacto
                    if (axeSwingAudioSource != null && axeSwingAudioSource.isPlaying)
                    {
                        axeSwingAudioSource.Stop();
                    }

                    float pitch = Random.Range(0.95f, 1.05f);
                    Vector3 sfxPoint = enemyCollider.ClosestPoint(transform.position + Vector3.up);
                    PlayClipAtPointWithPitch(hitClip, sfxPoint, pitch, axeHitVolume);
                }
            }
        }
    }

    public void SetTrailsEmitting(bool active)
    {
        if (weaponTrail != null && weaponTrail.emitting != active)
        {
            if (active) weaponTrail.Clear();
            weaponTrail.emitting = active;
        }

        TrailRenderer[] childTrails = GetComponentsInChildren<TrailRenderer>(true);
        foreach (var t in childTrails)
        {
            if (t != null && t.emitting != active)
            {
                if (active && t.gameObject.activeInHierarchy) t.Clear();
                t.emitting = active;
            }
        }
    }

    // Eventos de Animação (ou chamados pela corrotina de backup)
    public void EnableHitbox()
    {
        // Ignora Animation Events residuais de clipes de armas não-melee (ex: SideBoomerang)
        // quando PrimaryAttackKnife não é a arma ativa ou não iniciou um golpe melee.
        if (!hasWeapon || !isAttacking)
        {
            isHitboxActive = false;
            if (currentHitbox != null) currentHitbox.enabled = false;
            return;
        }

        // Proteção anti-duplicação: impede que um segundo Animation Event no mesmo golpe limpe enemiesHitInThisAttack e cause hit duplo!
        if (eventFiredEnableHitbox && isHitboxActive)
        {
            return;
        }

        eventFiredEnableHitbox = true;
        isHitboxActive = true;
        enemiesHitInThisAttack.Clear();

        SetTrailsEmitting(true);

        if (currentHitbox != null)
        {
            currentHitbox.isTrigger = true;
            currentHitbox.enabled = true;

            WeaponHitbox hb = currentHitbox.GetComponent<WeaponHitbox>();
            if (hb == null)
            {
                hb = currentHitbox.gameObject.AddComponent<WeaponHitbox>();
            }
            hb.primaryAttackScript = this;
        }

        if (IsAxeEquipped())
        {
            PerformActiveMeleeSweep();
        }
    }

    public void DisableHitbox()
    {
        // Ignora evento residual DisableHitbox vindo de um clipe anterior ainda em crossfade
        if (isAttacking && !eventFiredEnableHitbox && (Time.time - lastAttackTime < 0.08f))
        {
            return;
        }

        eventFiredDisableHitbox = true;
        isHitboxActive = false;
        if (currentHitbox != null) currentHitbox.enabled = false;

        SetTrailsEmitting(false);
    }

    public void OpenAttackWindow()
    {
        if (!hasWeapon || !isAttacking)
        {
            isHitboxActive = false;
            if (currentHitbox != null) currentHitbox.enabled = false;
            return;
        }

        // Proteção crítica anti-duplicação / anti-crossfade:
        // Ignora OpenAttackWindow duplicado no mesmo frame ou residual dos primeiros 0.05s de um novo golpe!
        if (Time.frameCount == lastAttackStartFrame || (Time.time - lastAttackTime < 0.05f))
        {
            return;
        }

        eventFiredOpenWindow = true;
        if (animator != null) animator.applyRootMotion = false;
        
        // Proteção leve (0.08s) para funcionar bem inclusive com alta Attack Speed
        if (hasBufferedAttack && (Time.time - lastAttackTime >= 0.08f))
        {
            hasBufferedAttack = false;
            Debug.Log("[PrimaryAttackKnife] Consumindo ataque buffered.");
            if (comboResetCoroutine != null) StopCoroutine(comboResetCoroutine);
            PerformNextAttack();
        }
        else
        {
            canAttack = true;
            isAttacking = false;
            SetTrailsEmitting(false);
        }
    }

    // Reset Combo
    public void ResetCombo()
    {
        isAttacking = false;
        isHitboxActive = false;
        hasBufferedAttack = false;
        comboStep = 0;
        canAttack = true;

        if (animator != null) animator.applyRootMotion = false;

        SetTrailsEmitting(false);

        if (animator != null)
        {
            animator.SetInteger("ComboStep", 0);
            animator.speed = 1f;
        }

        if (currentHitbox != null) currentHitbox.enabled = false;
        if (comboResetCoroutine != null) StopCoroutine(comboResetCoroutine);
    }

    public float GetComboResetTime()
    {
        if (IsAxeEquipped())
        {
            return 2.5f; // Machado ganha 2.5 segundos de margem para nunca expirar durante o Ataque 4
        }
        return (comboResetTime > 0f) ? comboResetTime : 1.8f;
    }

    private IEnumerator ResetComboAfterTime()
    {
        float waitTime = GetComboResetTime();
        yield return new WaitForSeconds(waitTime);
        Debug.Log($"⏱️ [PrimaryAttackKnife] Tempo do combo expirou ({waitTime}s). Resetando ComboStep para 0.");
        ResetCombo();
    }

    // Aplicar escala de weapon range ao collider
    private void ApplyWeaponRangeScale()
    {
        try
        {
            if (currentHitbox == null || playerAttributes == null) return;

            BoxCollider boxCollider = currentHitbox as BoxCollider;
            if (boxCollider != null)
            {
                // Escalar apenas o eixo Y (para frente da arma) - como alongar uma adaga em espada
                Vector3 newSize = new Vector3(
                    currentOriginalSize.x,  // Largura: mantém original
                    currentOriginalSize.y * playerAttributes.weaponRangeMelee,  // Comprimento: escala
                    currentOriginalSize.z   // Profundidade: mantém original
                );
                boxCollider.size = newSize;
                Debug.Log($"🎯 Weapon Range aplicado! Size Y: {currentOriginalSize.y:F2} → {newSize.y:F2} ({playerAttributes.weaponRangeMelee}x)");
            }
        }
        catch (System.Exception)
        {
        }
    }

    // Equip Logic
    public void EquipDefaultWeapon()
    {
        currentDamages = defaultDamages;
        currentRange = defaultRange;
        attackAnimationSpeed = defaultAttackSpeed; // Retorna à velocidade padrão
        currentInputBufferWindow = inputBufferWindow;
        comboResetTime = defaultComboResetTime;
        currentHitDelay = defaultHitDelay;
        currentHitDuration = defaultHitDuration;
        currentHitbox = handHitbox;

        if (handHitbox != null)
        {
            BoxCollider boxCollider = handHitbox as BoxCollider;
            if (boxCollider != null)
            {
                originalHandHitboxSize = boxCollider.size;
                currentOriginalSize = originalHandHitboxSize;
            }
        }

        if (equippedWeaponHitbox != null) equippedWeaponHitbox.enabled = false;
        SetTrailsEmitting(false);
    }

    public void EquipDaggerWeapon(Collider daggerHitbox)
    {
        currentDamages = daggerDamages;
        currentRange = daggerRange;
        attackAnimationSpeed = daggerAttackSpeed;
        currentInputBufferWindow = daggerInputBufferWindow;
        comboResetTime = daggerComboResetTime;
        currentHitDelay = daggerHitDelay;
        currentHitDuration = daggerHitDuration;
        equippedWeaponHitbox = daggerHitbox;
        currentHitbox = equippedWeaponHitbox;

        if (equippedWeaponHitbox != null)
        {
            BoxCollider boxCollider = equippedWeaponHitbox as BoxCollider;
            if (boxCollider != null)
            {
                // Aumento de +30% na vertical e profundidade para acertar aranhas facilmente
                boxCollider.size = new Vector3(1.4f, 1.6f, 2.2f);
                boxCollider.center = new Vector3(0f, 0.2f, 1.2f);
                originalWeaponHitboxSize = boxCollider.size;
                currentOriginalSize = originalWeaponHitboxSize;
            }
        }

        if (handHitbox != null) handHitbox.enabled = false;
        hasWeapon = true;

        ApplyWeaponRangeScale();
        SetTrailsEmitting(false);
    }

    public void EquipSwordWeapon(Collider swordHitbox)
    {
        currentDamages = swordDamages;
        currentRange = swordRange;
        attackAnimationSpeed = defaultAttackSpeed; // Retorna à velocidade padrão
        currentInputBufferWindow = inputBufferWindow;
        comboResetTime = swordComboResetTime;
        currentHitDelay = defaultHitDelay; // Usa padrão para espada
        currentHitDuration = defaultHitDuration;
        equippedWeaponHitbox = swordHitbox;
        currentHitbox = equippedWeaponHitbox;

        if (equippedWeaponHitbox != null)
        {
            BoxCollider boxCollider = equippedWeaponHitbox as BoxCollider;
            if (boxCollider != null)
            {
                originalWeaponHitboxSize = boxCollider.size;
                currentOriginalSize = originalWeaponHitboxSize;
            }
        }

        if (handHitbox != null) handHitbox.enabled = false;
        hasWeapon = true;

        ApplyWeaponRangeScale();
        SetTrailsEmitting(false);
    }


    public void EquipAxeWeapon(Collider axeHitbox)
    {
        // Garante que o array tenha pelo menos 4 elementos no runtime (sobrescrevendo serializações antigas de 3 elementos da Unity)
        if (axeDamages == null || axeDamages.Length < 4)
        {
            axeDamages = new int[] { 45, 60, 110, 150 };
            Debug.LogWarning("[PrimaryAttackKnife] Corrigido tamanho de axeDamages em runtime para 4 elementos para liberar o quarto combo.");
        }

        currentDamages = axeDamages; 
        currentRange = axeRange; 
        attackAnimationSpeed = axeAttackSpeed; 
        currentInputBufferWindow = inputBufferWindow;
        comboResetTime = axeComboResetTime;
        currentHitDelay = axeHitDelay;
        currentHitDuration = axeHitDuration;
        
        equippedWeaponHitbox = axeHitbox;
        currentHitbox = equippedWeaponHitbox;

        if (equippedWeaponHitbox != null)
        {
            BoxCollider boxCollider = equippedWeaponHitbox as BoxCollider;
            if (boxCollider != null)
            {
                originalWeaponHitboxSize = boxCollider.size;
                currentOriginalSize = originalWeaponHitboxSize;
            }
        }

        if (handHitbox != null) handHitbox.enabled = false;
        hasWeapon = true;

        ApplyWeaponRangeScale();
        SetTrailsEmitting(false);
    }

    // --- Métodos de SFX para Swing do Machado (Animation Events) ---
    private bool IsAxeEquipped()
    {
        Player_WeaponManager wm = GetComponent<Player_WeaponManager>() ?? GetComponentInParent<Player_WeaponManager>();
        if (wm != null && wm.currentWeapon != null)
        {
            WeaponOffset offset = wm.currentWeapon.GetComponent<WeaponOffset>();
            if (offset != null && offset.weaponType == WeaponType.Axe) return true;
            string wName = wm.currentWeapon.name.ToLower();
            return wName.Contains("axe") || wName.Contains("machado");
        }
        return false;
    }

    private bool IsDaggerEquipped()
    {
        Player_WeaponManager wm = GetComponent<Player_WeaponManager>() ?? GetComponentInParent<Player_WeaponManager>();
        if (wm != null && wm.currentWeapon != null)
        {
            WeaponOffset offset = wm.currentWeapon.GetComponent<WeaponOffset>();
            if (offset != null && offset.weaponType == WeaponType.Dagger) return true;
            string weaponName = wm.currentWeapon.name.ToLower();
            return weaponName.Contains("dagger") || weaponName.Contains("adaga");
        }
        return false;
    }

    private void EnsureAxeSwingAudioSource()
    {
        if (axeSwingAudioSource == null)
        {
            GameObject audioObj = new GameObject("AxeSwingAudioSource");
            audioObj.transform.SetParent(transform);
            audioObj.transform.localPosition = Vector3.up;
            axeSwingAudioSource = audioObj.AddComponent<AudioSource>();
            axeSwingAudioSource.spatialBlend = 0f; // 2D para que os swings do jogador sejam ouvidos com máxima clareza
            axeSwingAudioSource.playOnAwake = false;
        }
    }

    private void PlayAxeSwingClip(AudioClip clip, float volume)
    {
        EnsureAxeSwingAudioSource();
        float effectiveVolume = volume * GlobalAudioManager.SFXVolumeMultiplier;
        if (effectiveVolume <= 0.001f) return;
        axeSwingAudioSource.pitch = Random.Range(0.93f, 1.07f);
        if (axeSwingAudioSource.outputAudioMixerGroup == null && GlobalAudioManager.Instance != null && GlobalAudioManager.Instance.sfxGroup != null)
            axeSwingAudioSource.outputAudioMixerGroup = GlobalAudioManager.Instance.sfxGroup;
        axeSwingAudioSource.PlayOneShot(clip, effectiveVolume);
    }

    public void PlaySwing1() { if (IsAxeEquipped() && axeSwing1 != null) PlayAxeSwingClip(axeSwing1, swing1Volume); }
    public void PlaySwing2() { if (IsAxeEquipped() && axeSwing2 != null) PlayAxeSwingClip(axeSwing2, swing2Volume); }
    public void PlaySwing3() { if (IsAxeEquipped() && axeSwing3 != null) PlayAxeSwingClip(axeSwing3, swing3Volume); }
    public void PlaySwing4() { if (IsAxeEquipped() && axeSwing4 != null) PlayAxeSwingClip(axeSwing4, swing4Volume); }

    // --- Método utilitário de áudio (mesmo padrão do projeto: GoblinMove, Golem_AI, Spider_AI, etc.) ---
    private void PlayClipAtPointWithPitch(AudioClip clip, Vector3 position, float pitch, float volume)
    {
        if (clip == null) return;
        float effectiveVolume = volume * GlobalAudioManager.SFXVolumeMultiplier;
        if (effectiveVolume <= 0.001f) return;

        GameObject audioObj = new GameObject("TempAxeHitAudio");
        audioObj.transform.position = position;
        AudioSource aSource = audioObj.AddComponent<AudioSource>();
        aSource.clip = clip;
        aSource.pitch = pitch;
        aSource.volume = effectiveVolume;
        aSource.spatialBlend = 1f;
        aSource.minDistance = 3f;
        aSource.maxDistance = 30f;
        aSource.rolloffMode = AudioRolloffMode.Linear;
        if (GlobalAudioManager.Instance != null && GlobalAudioManager.Instance.sfxGroup != null)
            aSource.outputAudioMixerGroup = GlobalAudioManager.Instance.sfxGroup;
        aSource.Play();
        float safePitch = Mathf.Abs(pitch) > 0.01f ? Mathf.Abs(pitch) : 1f;
        Destroy(audioObj, clip.length / safePitch);
    }
}
