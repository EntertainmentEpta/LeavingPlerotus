using UnityEngine;
using UnityEngine.AI;

[RequireComponent(typeof(Rigidbody))]
public class PlayerM : MonoBehaviour
{
    [Header("Referências")]
    public DashM dashScript;
    public PrimaryAttackKnife attackScript;

    [Header("Controles de Movimento")]
    public KeyCode keyUp = KeyCode.W;
    public KeyCode keyDown = KeyCode.S;
    public KeyCode keyLeft = KeyCode.A;
    public KeyCode keyRight = KeyCode.D;

    [Header("Movement Settings")]
    public float walkSpeed = 6f;
    public float sprintSpeed = 11f;
    public float rotationSpeed = 12f;
    public float acceleration = 25f; 

    [Header("Hitbox Window Settings (O Ajuste Fino)")]
    [Tooltip("Velocidade FÍSICA durante o impacto. 0 = O boneco para no lugar. 5 = O boneco desliza.")]
    public float hitboxMoveSpeed = 4.5f; 

    [Tooltip("Rotação durante o impacto. 0 = Não vira. 2 = Vira devagar.")]
    public float hitboxRotationSpeed = 8f;

    [Tooltip("Velocidade da ANIMAÇÃO durante o impacto. 1 = Normal. 0.1 = Câmera Lenta (Matrix).")]
    public float hitboxAnimSpeed = 1f;

    [Header("Subida de Degraus e Raízes (Step Offset)")]
    [Tooltip("Altura máxima de degraus reais e pequenas juntas de piso que o player sobe suavemente.")]
    public float maxStepHeight = 0.18f;
    [Tooltip("Distância à frente do pé para checagem de degraus.")]
    public float stepCheckDistance = 0.42f;
    [Tooltip("Velocidade de subida suave sobre o degrau.")]
    public float stepSmoothSpeed = 6f;

    [Header("Física Anti-Catapulta & Ancoragem no Chão")]
    [Tooltip("Força vertical para baixo aplicada quando o player está no piso para evitar saltitar/flutuar em desníveis.")]
    public float groundStickVelocity = -2.2f;
    [Tooltip("Velocidade horizontal máxima fora do Dash (impede empilhamento absurdo de knockback).")]
    public float maxNonDashHorizontalSpeed = 20f;
    [Tooltip("Velocidade real (m/s) para a qual o clipe Running toca a 1.0x. Acima/abaixo disso, a animação escala proporcionalmente.")]
    public float referenceRunAnimSpeed = 9.5f;
    [Tooltip("Exibe sombra de contato suave sob os pés para ancorar visualmente o astronauta no piso.")]
    public bool enableContactShadow = true;
    [Range(0.2f, 1.5f)]
    public float contactShadowRadius = 0.58f;
    [Range(0f, 0.85f)]
    public float contactShadowAlpha = 0.48f;

    [Header("Ground Check")]
    public Transform groundCheck;
    public LayerMask whatIsGround;
    public float groundRadius = 0.2f;
    private bool grounded;

    [Header("Animation")]
    public Animator animator;

    private Rigidbody rb;
    private PlayerAttributesDefensive playerAttributes;
    private Player_WeaponManager cachedWeaponManager;
    private Vector3 moveDirection;
    private float targetSpeed;
    private float currentRotationSpeed;
    private bool isPlasmaActionLocked;
    private float plasmaMoveSpeedMultiplier = 1f;
    private int plasmaLockLastRefreshFrame = -100;
    private Vector3 plasmaAimDirection;
    private bool isBoomerangAiming;
    private float boomerangMoveSpeedMultiplier = 1f;
    private Vector3 boomerangAimDirection;
    private Vector3 lastSafeGroundedPos;
    private bool hasLastSafeGroundedPos;
    private bool hasSeenNavMesh;
    private float externalKnockbackTimer = 0f;
    private float externalKnockbackMaxSpeed = 28f;
    private Transform contactShadowTransform;
    private Material contactShadowMat;
    private Texture2D contactShadowTex;
    private static readonly int AnimStateRunningHash = Animator.StringToHash("Running");

    // Recuo / Knockback no Player
    private Vector3 recoilVelocity = Vector3.zero;
    [Header("Recoil / Knockback no Jogador")]
    [Tooltip("Taxa de desaceleração do recuo no jogador (quanto maior, mais rápido o recuo para).")]
    public float recoilDecayRate = 12f;

    // Mini-Dash de Recuo (Habilidade Secundária)
    private bool isRecoilDashing = false;
    private float recoilDashElapsed = 0f;
    private float recoilDashDuration = 0.22f;
    private Vector3 recoilDashDirection = Vector3.zero;
    private float recoilDashSpeed = 26f;

    public bool IsPlasmaActionLocked => isPlasmaActionLocked || isBoomerangAiming;
    public Vector3 MoveDirection => moveDirection;

    [HideInInspector]
    public float debuffSpeedMultiplier = 1.0f;

    private float temporarySpeedBoostMultiplier = 1.0f;
    private float temporarySpeedBoostDuration = 0f;

    public void ApplyTemporarySpeedBoost(float multiplier, float duration)
    {
        temporarySpeedBoostMultiplier = Mathf.Max(temporarySpeedBoostMultiplier, multiplier);
        temporarySpeedBoostDuration = Mathf.Max(temporarySpeedBoostDuration, duration);
    }

    [Header("Running Footstep SFX")]
    [Tooltip("Som de passos ao correr. Arraste o AudioClip Running aqui.")]
    public AudioClip runningFootstepClip;

    [Tooltip("Volume dos passos (0.0 a 1.0)")]
    [Range(0f, 1f)]
    public float footstepVolume = 0.60f;

    private AudioSource footstepSource;
    private bool isFootstepPlaying = false;
    private void OnEnable()
    {
        isPlasmaActionLocked = false;
        plasmaMoveSpeedMultiplier = 1f;
        plasmaLockLastRefreshFrame = -100;
        ClearBoomerangAim();
        UnityEngine.AI.NavMeshAgent navAgent = GetComponent<UnityEngine.AI.NavMeshAgent>() ?? GetComponentInParent<UnityEngine.AI.NavMeshAgent>() ?? GetComponentInChildren<UnityEngine.AI.NavMeshAgent>();
        if (navAgent != null)
        {
            navAgent.updatePosition = false;
            navAgent.updateRotation = false;
        }
    }

    private void Start()
    {
        rb = GetComponent<Rigidbody>();
        rb.freezeRotation = true;

        // SEGURANÇA NAVMESH: O jogador usa Rigidbody (linearVelocity).
        // Desativa updatePosition e updateRotation no NavMeshAgent para nunca criar paredes invisíveis em portas.
        UnityEngine.AI.NavMeshAgent navAgent = GetComponent<UnityEngine.AI.NavMeshAgent>() ?? GetComponentInParent<UnityEngine.AI.NavMeshAgent>() ?? GetComponentInChildren<UnityEngine.AI.NavMeshAgent>();
        if (navAgent != null)
        {
            navAgent.updatePosition = false;
            navAgent.updateRotation = false;
        }
        if (attackScript == null) attackScript = GetComponent<PrimaryAttackKnife>() ?? GetComponentInChildren<PrimaryAttackKnife>();
        if (dashScript == null) dashScript = GetComponent<DashM>() ?? GetComponentInChildren<DashM>() ?? GetComponentInParent<DashM>();
        
        // Buscar PlayerAttributesDefensive
        playerAttributes = GetComponent<PlayerAttributesDefensive>() ?? GetComponentInParent<PlayerAttributesDefensive>() ?? GetComponentInChildren<PlayerAttributesDefensive>();

        // Buscar Animator
        if (animator == null)
        {
            Player_WeaponManager wm = GetComponent<Player_WeaponManager>() ?? GetComponentInParent<Player_WeaponManager>();
            if (wm != null && wm.playerAnimator != null && wm.playerAnimator.isActiveAndEnabled)
            {
                animator = wm.playerAnimator;
            }
            else
            {
                animator = GetComponentInChildren<Animator>(false) ?? GetComponentInParent<Animator>();
            }
        }
        // Setup do AudioSource para passos (loop contínuo)
        footstepSource = gameObject.AddComponent<AudioSource>();
        footstepSource.clip = runningFootstepClip;
        footstepSource.loop = true;
        footstepSource.playOnAwake = false;
        footstepSource.volume = footstepVolume;
        footstepSource.spatialBlend = 0f; // Som 2D

        // Garante que o KeybindApplier esteja presente para aplicar as teclas configuradas
        if (GetComponent<KeybindApplier>() == null)
        {
            gameObject.AddComponent<KeybindApplier>();
        }
        ReloadKeybinds();

        if (rb != null)
        {
            // Mantém interpolação desligada para transform.rotation em Update() nunca brigar com rb.rotation!
            rb.interpolation = RigidbodyInterpolation.None;
        }
        if (animator != null)
        {
            animator.applyRootMotion = false;
        }
        if (enableContactShadow)
        {
            EnsureContactShadow();
        }
    }

    private void OnDestroy()
    {
        if (contactShadowTransform != null) Destroy(contactShadowTransform.gameObject);
        if (contactShadowMat != null) Destroy(contactShadowMat);
        if (contactShadowTex != null) Destroy(contactShadowTex);
    }

    public void ReloadKeybinds()
    {
        keyUp = KeybindApplier.ParseKey("KeyUp", "W");
        keyDown = KeybindApplier.ParseKey("KeyDown", "S");
        keyLeft = KeybindApplier.ParseKey("KeyLeft", "A");
        keyRight = KeybindApplier.ParseKey("KeyRight", "D");
    }

    private void Update()
    {
        if (temporarySpeedBoostDuration > 0f)
        {
            temporarySpeedBoostDuration -= Time.deltaTime;
            if (temporarySpeedBoostDuration <= 0f)
            {
                temporarySpeedBoostMultiplier = 1.0f;
            }
        }

        bool isUIBlocking = DialogManager.BlocksGameplayInput || 
                            GamePause.IsPaused || 
                            (CraftingUI.Instance != null && CraftingUI.Instance.IsOpen()) || 
                            (JournalBookUI.Instance != null && JournalBookUI.Instance.IsOpen);

        if (isUIBlocking)
        {
            if (footstepSource != null && footstepSource.isPlaying)
            {
                footstepSource.Stop();
                isFootstepPlaying = false;
            }
            if (rb != null)
            {
                rb.linearVelocity = new Vector3(0f, rb.linearVelocity.y, 0f);
            }
            if (animator != null && animator.isActiveAndEnabled)
            {
                animator.SetFloat("Speed", 0f);
            }
            return;
        }

        // Pressione K para imprimir diagnósticos de movimentação no console do Unity
        if (Input.GetKeyDown(KeyCode.K))
        {
            Debug.LogWarning($"=== DIAGNÓSTICO DE MOVIMENTAÇÃO ===");
            Debug.LogWarning($"[PlayerM] Script Ativo: {enabled}, Objeto: {gameObject.name}, Ativo na Hierarquia: {gameObject.activeInHierarchy}");
            Debug.LogWarning($"[PlayerM] targetSpeed: {targetSpeed}, debuffSpeedMultiplier: {debuffSpeedMultiplier}, speedMultiplier: {(playerAttributes != null ? playerAttributes.speedMultiplier : 1f)}");
        }

        // Bloquear rotação e movimentação manual se o Ultimate estiver ativo e travar movimento
        PlayerUltimate ult = GetComponent<PlayerUltimate>() ?? GetComponentInChildren<PlayerUltimate>();
        if (ult != null && ult.IsUltimateActive() && ult.IsMovementLocked()) return;

        if (groundCheck != null) grounded = Physics.CheckSphere(groundCheck.position, groundRadius, whatIsGround);

        MyInput();
        LookAtMoveDirection();
        UpdateAnimations();
        UpdateFootstepSound();
        UpdateContactShadow();
    }

    private void FixedUpdate()
    {
        if ((CraftingUI.Instance != null && CraftingUI.Instance.IsOpen()) || 
            (JournalBookUI.Instance != null && JournalBookUI.Instance.IsOpen))
        {
            if (rb != null) rb.linearVelocity = new Vector3(0f, rb.linearVelocity.y, 0f);
            EnforceBoundsAndVoidRescue();
            return;
        }

        PlayerUltimate ult = GetComponent<PlayerUltimate>() ?? GetComponentInChildren<PlayerUltimate>();
        if (ult != null && ult.IsUltimateActive() && ult.IsMovementLocked())
        {
            rb.linearVelocity = new Vector3(0, rb.linearVelocity.y, 0);
            EnforceBoundsAndVoidRescue();
            return;
        }

        if (dashScript != null && dashScript.isDashing)
        {
            externalKnockbackTimer = 0f;
            isRecoilDashing = false;
            ApplyAntiCatapultAndGroundStick(isDashing: true);
            EnforceBoundsAndVoidRescue();
            return;
        }

        if (externalKnockbackTimer > 0f)
        {
            externalKnockbackTimer = Mathf.Max(0f, externalKnockbackTimer - Time.fixedDeltaTime);
        }

        MovePlayer();
        HandleStepClimbing();
        ApplyAntiCatapultAndGroundStick(isDashing: false);
        EnforceBoundsAndVoidRescue();
    }

    /// <summary>
    /// Aplica um knockback horizontal real e imediato sem que MovePlayer() cancele a velocidade no FixedUpdate seguinte.
    /// O Dash do player cancela o knockback imediatamente para permitir esquiva limpa.
    /// </summary>
    public void ApplyExternalKnockback(Vector3 horizontalVelocity, float duration = 0.36f)
    {
        if (rb == null) rb = GetComponent<Rigidbody>();
        if (rb == null || rb.isKinematic) return;

        Vector3 planar = new Vector3(horizontalVelocity.x, 0f, horizontalVelocity.z);
        float speed = planar.magnitude;
        if (speed < 0.1f) return;

        externalKnockbackTimer = Mathf.Max(externalKnockbackTimer, Mathf.Clamp(duration, 0.12f, 0.65f));
        externalKnockbackMaxSpeed = Mathf.Max(maxNonDashHorizontalSpeed, speed + 2f);
        rb.linearVelocity = new Vector3(planar.x, Mathf.Min(rb.linearVelocity.y, 0f), planar.z);
    }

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

    private bool HasDrawnWeaponInHand()
    {
        Player_WeaponManager wm = ResolveWeaponManager();
        return wm == null || wm.HasDrawnWeapon;
    }

    public void SetPlasmaFiring(bool isFiring, float speedMultiplier = 0.85f)
    {
        if (isFiring && !HasDrawnWeaponInHand())
        {
            isPlasmaActionLocked = false;
            plasmaMoveSpeedMultiplier = 1f;
            plasmaLockLastRefreshFrame = -100;
            return;
        }
        isPlasmaActionLocked = isFiring;
        plasmaMoveSpeedMultiplier = isFiring ? Mathf.Clamp(speedMultiplier, 0f, 1.5f) : 1f;
        plasmaLockLastRefreshFrame = isFiring ? Time.frameCount : -100;
    }

    public void SetPlasmaAimDirection(Vector3 direction)
    {
        plasmaAimDirection = Vector3.ProjectOnPlane(direction, Vector3.up).normalized;
    }

    /// <summary>
    /// Aplica um recuo físico horizontal no jogador (ex: disparo da habilidade secundária da Pistola).
    /// </summary>
    public void ApplyRecoil(Vector3 recoilImpulse)
    {
        ApplyRecoilMiniDash(recoilImpulse.normalized, Mathf.Max(recoilImpulse.magnitude, 26f), 0.22f);
    }

    /// <summary>
    /// Executa um mini-dash de recuo na direção indicada (ex: recuo para trás no disparo da Pistola).
    /// </summary>
    public void ApplyRecoilMiniDash(Vector3 direction, float speed = 26f, float duration = 0.22f)
    {
        if (direction.sqrMagnitude < 0.001f) return;
        recoilDashDirection = Vector3.ProjectOnPlane(direction, Vector3.up).normalized;
        recoilDashSpeed = Mathf.Max(12f, speed);
        recoilDashDuration = Mathf.Max(0.05f, duration);
        recoilDashElapsed = 0f;
        isRecoilDashing = true;
        recoilVelocity = Vector3.zero;

        if (rb != null)
        {
            rb.linearVelocity = new Vector3(
                recoilDashDirection.x * recoilDashSpeed,
                rb.linearVelocity.y,
                recoilDashDirection.z * recoilDashSpeed);
        }
    }

    public void SetBoomerangAim(Vector3 direction, float speedMultiplier)
    {
        isBoomerangAiming = true;
        boomerangAimDirection = Vector3.ProjectOnPlane(direction, Vector3.up).normalized;
        boomerangMoveSpeedMultiplier = Mathf.Clamp01(speedMultiplier);
    }

    public void ClearBoomerangAim()
    {
        isBoomerangAiming = false;
        boomerangMoveSpeedMultiplier = 1f;
    }

    private void MyInput()
    {
        // Permite movimentação fluida durante o disparo da pistola (strafing)

        // === LÓGICA MANUAL DE MOVIMENTO (Substitui o GetAxisRaw) ===
        float horizontal = 0f;
        if (Input.GetKey(keyRight)) horizontal += 1f;
        if (Input.GetKey(keyLeft)) horizontal -= 1f;

        float vertical = 0f;
        if (Input.GetKey(keyUp)) vertical += 1f;
        if (Input.GetKey(keyDown)) vertical -= 1f;

        moveDirection = new Vector3(horizontal, 0, vertical).normalized;

        bool hasWeaponInHand = HasDrawnWeaponInHand();

        // Failsafe heartbeat: nenhuma arma pode deixar o player travado/lento para sempre
        // se parou de renovar SetPlasmaFiring(true) neste ou no frame anterior ou se estiver desarmado/no coldre.
        if (isPlasmaActionLocked && (!hasWeaponInHand || (Time.frameCount - plasmaLockLastRefreshFrame) > 1))
        {
            isPlasmaActionLocked = false;
            plasmaMoveSpeedMultiplier = 1f;
        }
        if (isBoomerangAiming && !hasWeaponInHand)
        {
            ClearBoomerangAim();
        }

        float attrMult = (playerAttributes != null) ? playerAttributes.speedMultiplier : 1f;
        float boostMult = (temporarySpeedBoostDuration > 0f) ? temporarySpeedBoostMultiplier : 1.0f;
        float totalSpeedMult = attrMult * debuffSpeedMultiplier * boostMult;

        float firingPenalty = (hasWeaponInHand && isPlasmaActionLocked) ? plasmaMoveSpeedMultiplier : 1.0f;
        bool isMeleeAttackActive = hasWeaponInHand && attackScript != null && attackScript.isAttacking && attackScript.HasDrawnMeleeWeapon();
        float attackPenalty = isMeleeAttackActive
            ? attackScript.GetMovementSpeedMultiplier()
            : 1f;

        if (isMeleeAttackActive)
        {
            targetSpeed = sprintSpeed * totalSpeedMult * firingPenalty * attackPenalty;
            currentRotationSpeed = rotationSpeed;
        }
        else
        {
            // Ao atirar com arma à distância, aplica o multiplicador de velocidade da ação (a Glaive aplica boomerangMoveSpeedMultiplier em MovePlayer)
            targetSpeed = sprintSpeed * totalSpeedMult * firingPenalty;
            currentRotationSpeed = rotationSpeed;
        }
    }

    private void MovePlayer()
    {
        // Se estiver em mini-dash de recuo para trás (Skill da Pistola), mantém a velocidade rápida de evasão
        if (isRecoilDashing)
        {
            recoilDashElapsed += Time.fixedDeltaTime;
            float progress = Mathf.Clamp01(recoilDashElapsed / Mathf.Max(0.01f, recoilDashDuration));

            // Curva rápida com amortecimento suave próximo ao fim
            float currentSpeed = Mathf.Lerp(recoilDashSpeed, recoilDashSpeed * 0.35f, progress);
            rb.linearVelocity = new Vector3(
                recoilDashDirection.x * currentSpeed,
                rb.linearVelocity.y,
                recoilDashDirection.z * currentSpeed);

            if (recoilDashElapsed >= recoilDashDuration)
            {
                isRecoilDashing = false;
                if (moveDirection.sqrMagnitude > 0.01f)
                {
                    rb.linearVelocity = new Vector3(moveDirection.x * targetSpeed, rb.linearVelocity.y, moveDirection.z * targetSpeed);
                }
                else
                {
                    rb.linearVelocity = new Vector3(0f, rb.linearVelocity.y, 0f);
                }
            }
            return;
        }

        if (externalKnockbackTimer > 0f)
        {
            // Mantém o impulso real do knockback com desaceleração natural suave (sem o MovePlayer anular no frame seguinte!)
            Vector3 vel = rb.linearVelocity;
            float decay = Mathf.Exp(-3.2f * Time.fixedDeltaTime);
            rb.linearVelocity = new Vector3(vel.x * decay, vel.y, vel.z * decay);
            return;
        }

        bool isAttacking = HasDrawnWeaponInHand() && attackScript != null && attackScript.isAttacking && attackScript.HasDrawnMeleeWeapon();

        Vector3 currentVelocity = rb.linearVelocity;
        Vector3 targetVelocity = moveDirection * (targetSpeed * boomerangMoveSpeedMultiplier);

        // Processa amortecimento suave do recuo físico
        if (recoilVelocity.sqrMagnitude > 0.001f)
        {
            targetVelocity += recoilVelocity;
            recoilVelocity = Vector3.Lerp(recoilVelocity, Vector3.zero, Mathf.Max(1f, recoilDecayRate) * Time.fixedDeltaTime);
            if (recoilVelocity.sqrMagnitude < 0.01f)
            {
                recoilVelocity = Vector3.zero;
            }
        }

        if (isAttacking)
        {
            // Mantém movimentação fluida nos primeiros golpes do combo, desacelerando mais apenas nos finalizadores
            Vector3 attackVelocity = (moveDirection.sqrMagnitude > 0.0001f || recoilVelocity.sqrMagnitude > 0.001f)
                ? new Vector3(targetVelocity.x, currentVelocity.y, targetVelocity.z)
                : new Vector3(0f, currentVelocity.y, 0f);
            float attackBlend = moveDirection.sqrMagnitude > 0.0001f ? 12f : 14f;
            rb.linearVelocity = Vector3.Lerp(currentVelocity, attackVelocity, 1f - Mathf.Exp(-attackBlend * Time.fixedDeltaTime));
        }
        else
        {
            // Movimento suave normal (com resposta rápida se houver recuo ativo ou desaceleração forte)
            float blendRate = ((isPlasmaActionLocked && plasmaMoveSpeedMultiplier <= 0.15f)
                || (isBoomerangAiming && boomerangMoveSpeedMultiplier <= 0.15f)
                || recoilVelocity.sqrMagnitude > 0.05f)
                ? Mathf.Max(acceleration, 50f)
                : acceleration;
            Vector3 newVelocity = new Vector3(targetVelocity.x, currentVelocity.y, targetVelocity.z);
            rb.linearVelocity = Vector3.Lerp(currentVelocity, newVelocity, blendRate * Time.fixedDeltaTime);
        }
    }

    private void LookAtMoveDirection()
    {
        Quaternion nextRot = transform.rotation;
        bool rotated = false;

        // Sem arma empunhada na mão (desarmado ou arma guardada), nenhuma trava de mira interfere:
        // o player gira sempre livremente e rápido na direção do WASD.
        if (HasDrawnWeaponInHand())
        {
            if (attackScript != null && attackScript.isAttacking && attackScript.HasDrawnMeleeWeapon())
            {
                Vector3 attackFacing = attackScript.GetMeleeAttackFacingDirection();
                if (attackFacing.sqrMagnitude > 0.0001f)
                {
                    float turnRate = attackScript.GetEffectiveAimAssistSmoothing();
                    float blend = 1f - Mathf.Exp(-turnRate * Time.deltaTime);
                    Quaternion targetRotation = Quaternion.LookRotation(attackFacing, Vector3.up);
                    nextRot = Quaternion.Slerp(transform.rotation, targetRotation, blend);
                    rotated = true;
                }
                if (rotated)
                {
                    transform.rotation = nextRot;
                    if (rb != null) rb.rotation = nextRot;
                }
                return;
            }

            Vector3 aimDirection = isBoomerangAiming ? boomerangAimDirection : plasmaAimDirection;
            if ((isBoomerangAiming || isPlasmaActionLocked) && aimDirection.sqrMagnitude > 0.0001f)
            {
                Quaternion aimRotation = Quaternion.LookRotation(aimDirection, Vector3.up);
                float aimBlend = 1f - Mathf.Exp(-Mathf.Max(rotationSpeed, 18f) * Time.deltaTime);
                nextRot = Quaternion.Slerp(transform.rotation, aimRotation, aimBlend);
                transform.rotation = nextRot;
                if (rb != null) rb.rotation = nextRot;
                return;
            }
        }

        if (moveDirection != Vector3.zero)
        {
            Quaternion targetRotation = Quaternion.LookRotation(moveDirection, Vector3.up);
            float effectiveRotSpeed = Mathf.Max(currentRotationSpeed, 18f);
            float angleDiff = Quaternion.Angle(transform.rotation, targetRotation);

            if (angleDiff > 120f)
            {
                // Inversão rápida (ex.: D -> A / 180°): usa RotateTowards de alta velocidade para nunca travar no Slerp 180° nem deslizar de lado!
                nextRot = Quaternion.RotateTowards(transform.rotation, targetRotation, 1080f * Time.deltaTime);
            }
            else
            {
                float blend = 1f - Mathf.Exp(-effectiveRotSpeed * Time.deltaTime);
                nextRot = Quaternion.Slerp(transform.rotation, targetRotation, blend);
            }

            transform.rotation = nextRot;
            if (rb != null) rb.rotation = nextRot;
        }
    }

    /// <summary>
    /// Interrompe imediatamente o momentum, o som de passos e a animação de corrida (usado ao sofrer Stun).
    /// </summary>
    public void ForceStopForStun()
    {
        moveDirection = Vector3.zero;
        targetSpeed = 0f;
        isRecoilDashing = false;
        recoilVelocity = Vector3.zero;
        ClearBoomerangAim();

        if (rb != null && !rb.isKinematic)
        {
            rb.linearVelocity = new Vector3(0f, Mathf.Min(rb.linearVelocity.y, 0f), 0f);
            rb.angularVelocity = Vector3.zero;
        }

        if (footstepSource != null && footstepSource.isPlaying)
        {
            footstepSource.Stop();
        }

        Player_WeaponManager wm = GetComponent<Player_WeaponManager>() ?? GetComponentInParent<Player_WeaponManager>();
        if (wm != null && wm.playerAnimator != null && wm.playerAnimator.isActiveAndEnabled)
        {
            animator = wm.playerAnimator;
        }
        else if (animator == null || !animator.isActiveAndEnabled)
        {
            animator = GetComponentInChildren<Animator>(false) ?? GetComponentInParent<Animator>();
        }

        if (animator != null && animator.isActiveAndEnabled)
        {
            animator.SetFloat("Speed", 0f);
            animator.speed = 1f;
        }
    }

    private void UpdateAnimations()
    {
        Player_WeaponManager wm = GetComponent<Player_WeaponManager>() ?? GetComponentInParent<Player_WeaponManager>();
        if (wm != null && wm.playerAnimator != null && wm.playerAnimator.isActiveAndEnabled)
        {
            animator = wm.playerAnimator;
        }
        else if (animator == null || !animator.isActiveAndEnabled)
        {
            animator = GetComponentInChildren<Animator>(false) ?? GetComponentInParent<Animator>();
        }

        if (animator == null || !animator.isActiveAndEnabled) return;
        
        try
        {
            bool inDamageWindow = attackScript != null && attackScript.hasWeapon && attackScript.isAttacking && attackScript.isHitboxActive;

            if (inDamageWindow)
            {
                animator.speed = hitboxAnimSpeed; 

                if (hitboxMoveSpeed < 0.1f)
                {
                    animator.SetFloat("Speed", 0f);
                }
            }
            else
            {
                // Lógica de pernas correndo/paradas baseada no input e na velocidade real (evita patinação!)
                bool isImmobilizedByCharge = IsImmobilizedByWeapon();
                float planarSpeed = rb != null ? new Vector2(rb.linearVelocity.x, rb.linearVelocity.z).magnitude : 0f;
                bool hasInput = moveDirection.sqrMagnitude > 0.01f;
                bool shouldRunAnim = !isImmobilizedByCharge && hasInput && (planarSpeed > 0.45f || targetSpeed > 1.2f);
                float speedParam = shouldRunAnim ? 1f : 0f;

                animator.SetFloat("Speed", speedParam);

                // Sincroniza a velocidade da animação Running com o deslocamento real no chão (sem acelerar demais os braços)
                AnimatorStateInfo stateInfo = animator.GetCurrentAnimatorStateInfo(0);
                bool inRunningState = stateInfo.shortNameHash == AnimStateRunningHash && !animator.IsInTransition(0);
                bool isMeleeAttacking = attackScript != null && attackScript.isAttacking;
                if (inRunningState && shouldRunAnim && !isMeleeAttacking && referenceRunAnimSpeed > 0.5f)
                {
                    float effectiveMoveSpeed = Mathf.Max(planarSpeed, targetSpeed * 0.65f);
                    animator.speed = Mathf.Clamp(effectiveMoveSpeed / referenceRunAnimSpeed, 0.65f, 1.18f);
                }
                else if (!isMeleeAttacking)
                {
                    animator.speed = 1f;
                }
            }
        }
        catch (System.Exception)
        {
            // Evita crashar
        }
    }

    private void UpdateFootstepSound()
    {
        if (footstepSource == null || runningFootstepClip == null) return;

        bool isImmobilizedByCharge = IsImmobilizedByWeapon();
        bool isMoving = !isImmobilizedByCharge && moveDirection.sqrMagnitude > 0.01f;
        bool isDashing = dashScript != null && dashScript.isDashing;
        bool isAttacking = attackScript != null && attackScript.hasWeapon && attackScript.isAttacking && attackScript.isHitboxActive;

        // Verifica se o player está morto
        PlayerHealth health = GetComponent<PlayerHealth>();
        bool isDead = health != null && health.isDead;

        bool shouldPlay = isMoving && !isDashing && !isAttacking && !isDead;

        if (shouldPlay && !isFootstepPlaying)
        {
            footstepSource.clip = runningFootstepClip;
            footstepSource.volume = (footstepVolume * 1.25f) * GlobalAudioManager.SFXVolumeMultiplier;
            if (footstepSource.volume > 0.001f)
            {
                footstepSource.Play();
                isFootstepPlaying = true;
            }
        }
        else if (shouldPlay && isFootstepPlaying)
        {
            footstepSource.volume = (footstepVolume * 1.25f) * GlobalAudioManager.SFXVolumeMultiplier;
        }
        else if (!shouldPlay && isFootstepPlaying)
        {
            footstepSource.Stop();
            isFootstepPlaying = false;
        }
    }

    private bool IsImmobilizedByWeapon()
    {
        return (isPlasmaActionLocked && plasmaMoveSpeedMultiplier <= 0.01f)
            || (isBoomerangAiming && boomerangMoveSpeedMultiplier <= 0.01f);
    }

    /// <summary>
    /// Detecta e sobe pequenos degraus, raízes e desníveis de malha 3D sem prender o jogador.
    /// </summary>
    private void HandleStepClimbing()
    {
        if (moveDirection.sqrMagnitude < 0.01f || rb == null) return;

        Vector3 moveDirNorm = moveDirection.normalized;
        Vector3 footOrigin = transform.position + Vector3.up * 0.05f;
        Vector3 stepOrigin = transform.position + Vector3.up * maxStepHeight;

        int mask = (whatIsGround.value != 0) ? (whatIsGround.value | (1 << 0)) : ~0;

        // Raio inferior: detecta se os pés bateram em algum obstáculo/degrau
        if (Physics.Raycast(footOrigin, moveDirNorm, out RaycastHit footHit, stepCheckDistance, mask, QueryTriggerInteraction.Ignore))
        {
            if (footHit.collider != null && !footHit.collider.isTrigger && footHit.collider.gameObject != gameObject && !footHit.collider.CompareTag("Player"))
            {
                // Ignora inimigos para nunca tentar "subir" em cima de monstros
                if (footHit.collider.CompareTag("Enemy") || footHit.collider.GetComponentInParent<DummyHealth>() != null)
                    return;

                // Raio superior: verifica se na altura do degrau o espaço está LIVRE (não é parede alta)
                if (!Physics.Raycast(stepOrigin, moveDirNorm, stepCheckDistance + 0.15f, mask, QueryTriggerInteraction.Ignore))
                {
                    // Exige piso quase plano (normal.y >= 0.88, < 28°) para NUNCA escalar base inclinada de paredes de IA
                    Vector3 landProbeOrigin = transform.position + moveDirNorm * (stepCheckDistance + 0.20f) + Vector3.up * (maxStepHeight + 0.35f);
                    if (Physics.Raycast(landProbeOrigin, Vector3.down, out RaycastHit landHit, maxStepHeight + 0.55f, mask, QueryTriggerInteraction.Ignore) &&
                        landHit.collider != null && !landHit.collider.isTrigger && landHit.normal.y >= 0.88f)
                    {
                        float stepDelta = landHit.point.y - transform.position.y;
                        if (stepDelta > 0.015f && stepDelta <= maxStepHeight)
                        {
                            bool navValid = !(LevelGenerator.Instance != null && LevelGenerator.Instance.useNavMesh && LevelGenerator.Instance.useNavMeshConstraint && hasSeenNavMesh) ||
                                            NavMesh.SamplePosition(landHit.point, out _, 0.85f, NavMesh.AllAreas);
                            if (navValid)
                            {
                                float climbStep = Mathf.Min(stepDelta, stepSmoothSpeed * Time.fixedDeltaTime);
                                rb.position += Vector3.up * climbStep;
                                rb.linearVelocity = new Vector3(rb.linearVelocity.x, Mathf.Min(rb.linearVelocity.y, 0f), rb.linearVelocity.z);
                            }
                        }
                    }
                }
            }
        }
    }

    /// <summary>
    /// Impede que colisões em alta velocidade (Dash + knockback ou triângulos inclinados de malhas orgânicas)
    /// catapultem o player para cima no eixo Y ou escalonem a velocidade horizontal fora do controle.
    /// </summary>
    private void ApplyAntiCatapultAndGroundStick(bool isDashing)
    {
        if (rb == null || rb.isKinematic) return;

        Vector3 vel = rb.linearVelocity;

        // 1. Jogo top-down sem pulo: jamais permite ganho positivo de velocidade em Y (fim das catapultas!)
        if (vel.y > 0f)
        {
            vel.y = 0f;
        }

        // 2. Cap horizontal global: impede somar Dash + knockback e atravessar paredes
        float maxXZ = isDashing
            ? Mathf.Max(32f, dashScript != null ? dashScript.dashSpeed + 2f : 32f)
            : (isRecoilDashing
                ? Mathf.Max(maxNonDashHorizontalSpeed, recoilDashSpeed + 2f)
                : (externalKnockbackTimer > 0f
                    ? Mathf.Max(maxNonDashHorizontalSpeed, externalKnockbackMaxSpeed)
                    : Mathf.Max(maxNonDashHorizontalSpeed, sprintSpeed * 1.6f)));
        Vector2 planar = new Vector2(vel.x, vel.z);
        if (planar.magnitude > maxXZ)
        {
            planar = planar.normalized * maxXZ;
            vel.x = planar.x;
            vel.z = planar.y;
        }

        // 3. Leve downforce quando há chão plano logo abaixo para colar o personagem no piso
        int floorMask = ~((1 << 2) | (1 << 5) | (1 << 6) | (1 << 7) | (1 << 8) | (1 << 9) | (1 << 10));
        if (TryGetWalkableFloorBelow(transform.position, 0.55f, floorMask, out RaycastHit floorHit))
        {
            float heightAboveFloor = transform.position.y - floorHit.point.y;
            if (heightAboveFloor > 0.02f && heightAboveFloor <= 0.45f)
            {
                vel.y = Mathf.Min(vel.y, groundStickVelocity);
            }
        }

        rb.linearVelocity = vel;
    }

    private void EnsureContactShadow()
    {
        if (contactShadowTransform != null) return;

        GameObject shadowGo = GameObject.CreatePrimitive(PrimitiveType.Quad);
        shadowGo.name = "Player_ContactShadow";
        Collider col = shadowGo.GetComponent<Collider>();
        if (col != null) Destroy(col);

        shadowGo.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        float diameter = contactShadowRadius * 2f;
        shadowGo.transform.localScale = new Vector3(diameter, diameter, 1f);

        const int texSize = 64;
        contactShadowTex = new Texture2D(texSize, texSize, TextureFormat.RGBA32, false);
        contactShadowTex.wrapMode = TextureWrapMode.Clamp;
        Color[] pixels = new Color[texSize * texSize];
        for (int y = 0; y < texSize; y++)
        {
            for (int x = 0; x < texSize; x++)
            {
                float u = (x + 0.5f) / texSize * 2f - 1f;
                float v = (y + 0.5f) / texSize * 2f - 1f;
                float dist = Mathf.Sqrt(u * u + v * v);
                float falloff = Mathf.Clamp01(1f - dist);
                float alpha = falloff * falloff * contactShadowAlpha;
                pixels[y * texSize + x] = new Color(0f, 0f, 0f, alpha);
            }
        }
        contactShadowTex.SetPixels(pixels);
        contactShadowTex.Apply();

        Shader sh = Shader.Find("Universal Render Pipeline/Unlit")
            ?? Shader.Find("Sprites/Default")
            ?? Shader.Find("Unlit/Transparent");
        if (sh != null)
        {
            contactShadowMat = new Material(sh);
            if (contactShadowMat.HasProperty("_BaseMap")) contactShadowMat.SetTexture("_BaseMap", contactShadowTex);
            if (contactShadowMat.HasProperty("_MainTex")) contactShadowMat.SetTexture("_MainTex", contactShadowTex);
            if (contactShadowMat.HasProperty("_BaseColor")) contactShadowMat.SetColor("_BaseColor", Color.white);
            if (contactShadowMat.HasProperty("_Color")) contactShadowMat.SetColor("_Color", Color.white);
            if (contactShadowMat.HasProperty("_Surface")) contactShadowMat.SetFloat("_Surface", 1f);
            if (contactShadowMat.HasProperty("_ZWrite")) contactShadowMat.SetFloat("_ZWrite", 0f);
            if (contactShadowMat.HasProperty("_SrcBlend")) contactShadowMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (contactShadowMat.HasProperty("_DstBlend")) contactShadowMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            contactShadowMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            contactShadowMat.renderQueue = 2990;
        }

        MeshRenderer mr = shadowGo.GetComponent<MeshRenderer>();
        if (mr != null)
        {
            mr.sharedMaterial = contactShadowMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        contactShadowTransform = shadowGo.transform;
    }

    private void UpdateContactShadow()
    {
        if (!enableContactShadow)
        {
            if (contactShadowTransform != null) contactShadowTransform.gameObject.SetActive(false);
            return;
        }

        if (contactShadowTransform == null) EnsureContactShadow();
        if (contactShadowTransform == null) return;

        int floorMask = ~((1 << 2) | (1 << 5) | (1 << 6) | (1 << 7) | (1 << 8) | (1 << 9) | (1 << 10));
        if (TryGetWalkableFloorBelow(transform.position, 3.0f, floorMask, out RaycastHit floorHit))
        {
            if (!contactShadowTransform.gameObject.activeSelf) contactShadowTransform.gameObject.SetActive(true);
            float floorY = floorHit.point.y;
            float heightGap = Mathf.Max(0f, transform.position.y - floorY);
            float scaleMult = Mathf.Lerp(1f, 0.72f, Mathf.Clamp01(heightGap / 1.5f));
            float diameter = contactShadowRadius * 2f * scaleMult;
            contactShadowTransform.position = new Vector3(transform.position.x, floorY + 0.03f, transform.position.z);
            contactShadowTransform.localScale = new Vector3(diameter, diameter, 1f);
        }
        else
        {
            if (contactShadowTransform.gameObject.activeSelf) contactShadowTransform.gameObject.SetActive(false);
        }
    }

    /// <summary>
    /// Reseta a posição segura de resgate e sincroniza o Rigidbody após teleporte/troca de andar.
    /// Impede que o jogador seja puxado de volta para a coordenada da ExitRoom do andar anterior.
    /// </summary>
    public void ResetSafePositionForTeleport(Vector3 newPosition)
    {
        if (rb == null) rb = GetComponent<Rigidbody>();

        lastSafeGroundedPos = newPosition;
        hasLastSafeGroundedPos = true;
        hasSeenNavMesh = false;

        transform.position = newPosition;
        if (rb != null)
        {
            if (!rb.isKinematic)
            {
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }
            rb.position = newPosition;
        }
        Physics.SyncTransforms();
    }

    /// <summary>
    /// Mantém o jogador dentro dos limites do NavMesh/piso em salas procedurais (ex.: salas de transição sem paredes)
    /// e resgata para a última posição segura caso caia no vazio.
    /// </summary>
    private void EnforceBoundsAndVoidRescue()
    {
        if (rb == null) return;

        // Salas procedurais usam Default (layer 0) além de Ground (layer 3); usa ~0 filtrando entidades/triggers no RaycastAll.
        int floorMask = ~((1 << 2) | (1 << 5) | (1 << 6) | (1 << 7) | (1 << 8) | (1 << 9) | (1 << 10));
        bool hasFloorBelow = TryGetWalkableFloorBelow(transform.position, 1.8f, floorMask, out _);
        bool navConstraintActive = LevelGenerator.Instance != null && LevelGenerator.Instance.useNavMesh && LevelGenerator.Instance.useNavMeshConstraint;
        bool hasNavMeshNear = NavMesh.SamplePosition(transform.position, out _, 1.25f, NavMesh.AllAreas);
        if (hasNavMeshNear) hasSeenNavMesh = true;

        if (hasFloorBelow && (!navConstraintActive || !hasSeenNavMesh || hasNavMeshNear))
        {
            lastSafeGroundedPos = transform.position;
            hasLastSafeGroundedPos = true;
        }

        if (navConstraintActive && hasSeenNavMesh)
        {
            bool insideTightNav = NavMesh.SamplePosition(transform.position, out _, 0.75f, NavMesh.AllAreas);
            if ((!insideTightNav || !hasFloorBelow) && NavMesh.SamplePosition(transform.position, out NavMeshHit closestNav, 6.0f, NavMesh.AllAreas))
            {
                Vector2 curXZ = new Vector2(transform.position.x, transform.position.z);
                Vector2 navXZ = new Vector2(closestNav.position.x, closestNav.position.z);
                float xzDist = Vector2.Distance(curXZ, navXZ);

                if (!hasFloorBelow || xzDist > 0.75f)
                {
                    // Se ainda há piso válido, mantém rb.position.y intacto para não interferir na colisão física com a malha.
                    bool shouldRescueY = !hasFloorBelow && transform.position.y < closestNav.position.y - 0.5f;
                    float targetY = shouldRescueY ? closestNav.position.y + 0.1f : rb.position.y;
                    Vector3 clampedPos = new Vector3(closestNav.position.x, targetY, closestNav.position.z);
                    Vector3 outward = transform.position - clampedPos;
                    outward.y = 0f;

                    if (xzDist > 0.02f || shouldRescueY)
                    {
                        rb.position = clampedPos;
                    }

                    Vector3 vel = rb.linearVelocity;
                    if (outward.sqrMagnitude > 0.0001f)
                    {
                        Vector3 outwardNorm = outward.normalized;
                        float outwardSpeed = Vector3.Dot(new Vector3(vel.x, 0f, vel.z), outwardNorm);
                        if (outwardSpeed > 0f)
                        {
                            vel -= outwardNorm * outwardSpeed;
                        }
                    }
                    if (shouldRescueY && vel.y < 0f) vel.y = 0f;
                    rb.linearVelocity = vel;
                    return;
                }
            }
        }

        if (hasLastSafeGroundedPos && !TryGetWalkableFloorBelow(transform.position, 8.0f, floorMask, out _) && transform.position.y < lastSafeGroundedPos.y - 2.5f)
        {
            Vector3 rescuePos = lastSafeGroundedPos + Vector3.up * 0.1f;

            // Garante que a posição de resgate realmente possui chão/NavMesh no andar atual (nunca prende no vácuo)
            bool rescueHasFloor = TryGetWalkableFloorBelow(rescuePos, 4.0f, floorMask, out _);
            if (!rescueHasFloor)
            {
                Transform safeStart = LevelGenerator.Instance != null ? LevelGenerator.Instance.PlayerSpawnPoint : null;
                if (safeStart != null)
                {
                    rescuePos = safeStart.position + Vector3.up * 0.15f;
                    lastSafeGroundedPos = safeStart.position;
                }
                else if (NavMesh.SamplePosition(Vector3.zero, out NavMeshHit originNav, 25f, NavMesh.AllAreas))
                {
                    rescuePos = originNav.position + Vector3.up * 0.15f;
                    lastSafeGroundedPos = originNav.position;
                }
            }

            transform.position = rescuePos;
            rb.position = rescuePos;
            rb.linearVelocity = Vector3.zero;
            Physics.SyncTransforms();
        }
    }

    private readonly RaycastHit[] floorHits = new RaycastHit[12];

    internal bool TryGetWalkableFloorBelow(Vector3 pos, float maxDistance, int mask, out RaycastHit bestHit)
    {
        bestHit = default;
        Vector3 origin = pos + Vector3.up * 0.5f;
        RaycastHit[] hits = floorHits;
        int count = Physics.RaycastNonAlloc(origin, Vector3.down, hits, maxDistance + 0.5f, mask, QueryTriggerInteraction.Ignore);
        if (count == hits.Length)
        {
            hits = Physics.RaycastAll(origin, Vector3.down, maxDistance + 0.5f, mask, QueryTriggerInteraction.Ignore);
            count = hits.Length;
        }
        float closestDist = float.MaxValue;
        bool found = false;

        for (int i = 0; i < count; i++)
        {
            Collider col = hits[i].collider;
            if (col == null || col.isTrigger) continue;
            if (col.gameObject.layer == 2) continue; // Ignore Raycast
            if (col.transform == transform || col.transform.IsChildOf(transform)) continue;
            if (col.CompareTag("Player") || col.CompareTag("Enemy")) continue;
            if (hits[i].normal.y < 0.45f) continue;

            if (hits[i].distance < closestDist)
            {
                closestDist = hits[i].distance;
                bestHit = hits[i];
                found = true;
            }
        }

        return found;
    }
}
