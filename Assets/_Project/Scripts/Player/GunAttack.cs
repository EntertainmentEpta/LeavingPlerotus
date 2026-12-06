using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using TMPro;

public class GunAttack : MonoBehaviour
{
    [Header("Disparo")]
    public GunProjectile projectilePrefab;
    public Transform muzzle;
    public ParticleSystem muzzleFlashVFX;
    public float fireCooldown = 0.40f;
    public int baseDamage = 22;
    public int maxExtraProjectiles = 5;

    [Header("Alcance do Projétil")]
    [Min(1f)] public float minimumProjectileRange = 18f;
    [Min(0f)] public float mapRangePadding = 5f;

    [Header("Bateria de Plasma")]
    [Min(1)] public int batteryCapacity = 6;
    [Tooltip("Tempo sem atirar para começar a recuperar cargas passivamente.")]
    [Min(0.1f)] public float passiveChargeRegenDelay = 2.0f;
    [Tooltip("Tempo para recuperar uma carga enquanto a bateria ainda não está vazia após o delay.")]
    [Min(0.05f)] public float passiveChargeRegenInterval = 0.8f;
    [Tooltip("Tempo da recarga manual punitiva após a bateria zerar.")]
    [Min(0.1f)] public float batteryRechargeDuration = 2.0f;
    public KeyCode reloadKey = KeyCode.R;

    private KeyCode GetReloadKey()
    {
        string saved = PlayerPrefs.GetString("KeyReload", "R");
        if (System.Enum.TryParse<KeyCode>(saved, out KeyCode parsed)) return parsed;
        return reloadKey;
    }
    [Min(1)] public int chargePerTrigger = 1;

    [Header("HUD de Carga")]
    [Tooltip("Sprites ordenados de 0 a 4 cargas por esfera.")]
    public Sprite[] batteryOrbSprites = new Sprite[5];
    public Color batteryOrbTint = Color.white;
    [Min(16f)] public float batteryOrbSize = 96f;
    [Min(0f)] public float batteryOrbSpacing = 4f;
    public Vector2 batteryHUDOffset = new Vector2(24f, -24f);

    [Header("Mira")]
    public bool useMuzzleForward = true;
    public Transform aimTransform;
    [Min(0.1f)] public float minimumAimDistance = 1.25f;

    [Header("Indicador de Alcance")]
    public Color aimConeColor = new Color(0.05f, 0.75f, 1f, 0.2f);
    [Min(3)] public int aimConeSegments = 32;
    public float aimConeXOffset;
    [Min(0f)] public float aimConeGroundOffset = 0.04f;
    [Min(0f)] public float minimumAimConeHalfAngle = 5f;

    [Header("Habilidade Secundária (Botão Direito / Disparo de Recuo)")]
    [Tooltip("Habilita o disparo da habilidade secundária com recuo no botão direito do mouse.")]
    public bool enableSecondarySkill = true;
    [Tooltip("Tecla alternativa para ativar a habilidade secundária (além do Botão Direito do Mouse).")]
    public KeyCode secondarySkillAlternateKey = KeyCode.Mouse1;
    [Tooltip("Tempo de recarga da habilidade secundária em segundos.")]
    [Min(0.1f)] public float secondaryCooldown = 3.5f;
    [Tooltip("Quantidade de munições/cargas consumidas de uma vez.")]
    [Min(1)] public int secondaryBatteryCost = 2;
    [Tooltip("Multiplicador de dano da habilidade secundária em relação ao disparo comum.")]
    [Min(0.1f)] public float secondaryDamageMultiplier = 1.0f;
    [Tooltip("Multiplicador de empurrão (knockback) aplicado nos inimigos atingidos.")]
    [Min(0.1f)] public float secondaryEnemyKnockbackMultiplier = 8.5f;
    [Tooltip("Duração do atordoamento (stun/stagger) aplicado aos inimigos para segurá-los no lugar.")]
    [Min(0f)] public float secondaryEnemyStunDuration = 0.45f;
    [Tooltip("Percentual de lentidão residual após o impacto (0.30 = 30% de leve lentidão).")]
    [Range(0f, 1f)] public float secondaryEnemySlowPercent = 0.30f;
    [Tooltip("Duração da lentidão residual aplicada aos inimigos.")]
    [Min(0f)] public float secondaryEnemySlowDuration = 2.0f;
    [Tooltip("Velocidade do mini-dash de recuo do próprio jogador para trás.")]
    [Min(0f)] public float playerRecoilMiniDashSpeed = 26f;
    [Tooltip("Duração do mini-dash de recuo do jogador em segundos.")]
    [Min(0.05f)] public float playerRecoilMiniDashDuration = 0.22f;
    [Tooltip("Quantidade de projéteis disparados na rajada secundária.")]
    [Min(1)] public int secondaryProjectileCount = 1;
    [Tooltip("Dispersão angular dos tiros secundários caso haja múltiplos projéteis.")]
    [Min(0f)] public float secondarySpreadAngle = 8f;
    [Tooltip("Som opcional customizado para o disparo de recuo secundário.")]
    public AudioClip secondaryFireSFX;
    [Tooltip("Volume do som da habilidade secundária.")]
    [Range(0f, 1f)] public float secondaryFireVolume = 0.95f;

    private float nextFireTime;
    private float nextSecondaryFireTime;
    private float lastFireTime = -999f;
    private float batteryRechargeElapsed;
    private float passiveChargeRegenElapsed;
    private float infiniteBatteryDuration = 0f;
    private int batteryCharge;
    private Transform ownerRoot;
    private Transform cachedLookupRoot;
    private PlayerAttributesOffensive offensiveAttributes;
    private PlayerM playerMovement;
    private DashM dashController;
    private Player_WeaponManager weaponManager;
    private Tier4EffectManager tier4EffectManager;
    private Animator playerAnimator;
    private Camera aimCamera;
    private Vector3 currentAimPoint;
    private Vector3 currentAimDirection;
    private bool hasCurrentAimPoint;
    private bool isAimSessionActive;
    private bool aimCursorOverrideActive;
    private bool previousCursorVisible;
    private CursorLockMode previousCursorLockState;
    private GameObject aimConeObject;
    private Transform aimConeTransform;
    private Mesh aimConeMesh;
    private Material aimConeMaterial;
    private float cachedConeRange = -1f;
    private float cachedConeHalfAngle = -1f;
    private Canvas batteryHUDCanvas;
    private RectTransform batteryHUDRoot;
    private readonly List<Image> batteryOrbImages = new List<Image>();
    private int lastHUDCharge = -1;
    private int lastHUDCapacity = -1;
    private Color lastHUDTint = new Color(-1f, -1f, -1f, -1f);
    private RectTransform secondarySkillHUDRoot;
    private Image secondarySkillFillImage;
    private TextMeshProUGUI secondarySkillLabel;
    private AudioSource secondarySfxSource;

    public int BatteryCharge => batteryCharge;
    public bool IsRecharging { get; private set; }
    public float SecondaryCooldownRemaining => Mathf.Max(0f, nextSecondaryFireTime - Time.time);
    public float SecondaryCooldown01 => secondaryCooldown > 0.001f ? Mathf.Clamp01(SecondaryCooldownRemaining / secondaryCooldown) : 0f;
    public bool IsSecondaryReady => Time.time >= nextSecondaryFireTime && (batteryCharge >= secondaryBatteryCost || infiniteBatteryDuration > 0f) && !IsRecharging;
    public event System.Action<int, int> BatteryChanged;
    public event System.Action OnSecondarySkillFired;

    private void Awake()
    {
        ownerRoot = transform.root;
        offensiveAttributes = ownerRoot.GetComponentInChildren<PlayerAttributesOffensive>();
        playerMovement = ownerRoot.GetComponent<PlayerM>();
        dashController = ownerRoot.GetComponent<DashM>();
        weaponManager = ownerRoot.GetComponent<Player_WeaponManager>();
        tier4EffectManager = ownerRoot.GetComponent<Tier4EffectManager>();
        playerAnimator = ownerRoot.GetComponentInChildren<Animator>();
        batteryCharge = Mathf.Max(1, batteryCapacity);
        currentAimDirection = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
        CreateAimCone();

        if (muzzleFlashVFX != null)
        {
            var main = muzzleFlashVFX.main;
            main.playOnAwake = false;
        }

        SyncRechargeWithAnimation();
    }

    private void SyncRechargeWithAnimation()
    {
        if (playerAnimator == null || playerAnimator.runtimeAnimatorController == null) return;

        foreach (AnimationClip clip in playerAnimator.runtimeAnimatorController.animationClips)
        {
            if (clip.name.Contains("Reload") || clip.name.Contains("Reloading"))
            {
                batteryRechargeDuration = clip.length;
                Debug.Log($"[GunAttack] Tempo de recarga ajustado automaticamente para o tempo da animação: {clip.length}s");
                break;
            }
        }
    }

    private void OnEnable()
    {
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded;
        AimSettings.OnAimModeChanged += HandleAimModeChanged;
        RefreshOwnerReferences();
        if (batteryHUDCanvas != null) batteryHUDCanvas.gameObject.SetActive(true);
    }

    private void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
    {
        aimCamera = null;
        isAimSessionActive = false;
        RefreshOwnerReferences();
        if (batteryHUDCanvas != null)
        {
            batteryOrbImages.Clear();
            lastHUDCapacity = -1;
            lastHUDCharge = -1;
            lastHUDTint = new Color(-1f, -1f, -1f, -1f);
            batteryHUDCanvas.gameObject.SetActive(IsEquippedInPlayerHand());
        }
        EnsureBatteryHUD();
        RefreshBatteryHUD();
    }

    private void Update()
    {
        RefreshOwnerReferences();
        if (!IsEquippedInPlayerHand())
        {
            if (!(IsCurrentEquippedWeapon() && AimSettings.IsMouseAim))
            {
                RestoreAimCursor();
            }
            if (playerMovement != null) playerMovement.SetPlasmaFiring(false);
            if (aimConeObject != null) aimConeObject.SetActive(false);
            if (batteryHUDCanvas != null) batteryHUDCanvas.gameObject.SetActive(false);
            isAimSessionActive = false;
            return;
        }

        EnsureBatteryHUD();
        if (infiniteBatteryDuration > 0f) infiniteBatteryDuration -= Time.deltaTime;
        if (batteryCharge < batteryCapacity && !IsRecharging && Input.GetKeyDown(GetReloadKey()))
            BeginManualReload();
        UpdateBattery();
        RefreshBatteryHUD();
        RefreshSecondarySkillHUD();
        SetAnimatorBool("IsReloading", IsRecharging);

        UpdateAimCursor();

        bool isUiOpen = IsAnyUIOpen();
        bool attackKeyPressed = false;
        if (weaponManager != null && weaponManager.attackScript != null)
        {
            attackKeyPressed = Input.GetKey(weaponManager.attackScript.attackKey);
        }

        bool dashing = dashController != null && dashController.isDashing;

        // Disparo da Habilidade Secundária (Botão Direito / Recoil Blast)
        bool secondaryInput = enableSecondarySkill && !isUiOpen && !dashing && !IsRecharging &&
            (Input.GetMouseButtonDown(1) || (secondarySkillAlternateKey != KeyCode.None && secondarySkillAlternateKey != KeyCode.Mouse1 && Input.GetKeyDown(secondarySkillAlternateKey)));

        if (secondaryInput)
        {
            FireSecondarySkill();
        }

        bool firingInput = projectilePrefab != null && (Input.GetMouseButton(0) || attackKeyPressed) && !isUiOpen;

        if (firingInput && !IsRecharging && !isAimSessionActive) BeginAimSession();

        PrimaryAttackKnife meleeAimAssist = weaponManager != null
            ? weaponManager.attackScript
            : GetComponentInParent<PrimaryAttackKnife>();
        Vector3 aimAssistDirection = Vector3.zero;
        if (firingInput && !IsRecharging && !dashing && meleeAimAssist != null)
            aimAssistDirection = meleeAimAssist.GetAimAssistDirection();

        if (aimAssistDirection.sqrMagnitude > 0.0001f)
        {
            Vector3 currentDirection = currentAimDirection.sqrMagnitude > 0.0001f
                ? currentAimDirection.normalized
                : aimAssistDirection;
            float blend = 1f - Mathf.Exp(-meleeAimAssist.aimAssistSmoothing * Time.deltaTime);
            currentAimDirection = Vector3.Slerp(currentDirection, aimAssistDirection, blend).normalized;
            hasCurrentAimPoint = true;
        }
        else if (AimSettings.IsMouseAim)
        {
            hasCurrentAimPoint = TryGetAimPoint(out currentAimPoint);
            if (firingInput && !IsRecharging && !dashing) UpdateCurrentAimDirection();
        }
        else
        {
            hasCurrentAimPoint = true;
            if (firingInput && !IsRecharging && !dashing)
            {
                currentAimDirection = GetPlayerDirectionAim();
            }
        }

        if (!firingInput && !IsRecharging) isAimSessionActive = false;

        Vector3 aimDirection = currentAimDirection.sqrMagnitude > 0.0001f
            ? currentAimDirection
            : GetFallbackAimDirection();

        bool plasmaActionLocked = IsRecharging || (firingInput && !dashing);
        if (playerMovement != null)
        {
            playerMovement.SetPlasmaFiring(plasmaActionLocked);
            if (plasmaActionLocked) playerMovement.SetPlasmaAimDirection(aimDirection);
        }

        bool showCone = firingInput && !IsRecharging && !dashing && hasCurrentAimPoint;
        UpdateAimCone(showCone, aimDirection);

        if (!firingInput || dashing || Time.time < nextFireTime) return;

        if (Fire())
        {
            float attackSpeed = offensiveAttributes != null
                ? Mathf.Max(0.2f, offensiveAttributes.attackSpeedMelee)
                : 1f;
            nextFireTime = Time.time + Mathf.Max(0.01f, fireCooldown / attackSpeed);
        }
    }

    private void OnDisable()
    {
        UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnSceneLoaded;
        AimSettings.OnAimModeChanged -= HandleAimModeChanged;
        RestoreAimCursor();
        if (playerMovement != null) playerMovement.SetPlasmaFiring(false);
        if (aimConeObject != null) aimConeObject.SetActive(false);
        if (batteryHUDCanvas != null) batteryHUDCanvas.gameObject.SetActive(false);
        isAimSessionActive = false;
    }

    private void HandleAimModeChanged(AimMode newMode)
    {
        if (IsEquippedInPlayerHand())
        {
            UpdateAimCursor();
        }
    }

    private void OnDestroy()
    {
        UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnSceneLoaded;
        if (aimConeMesh != null) Destroy(aimConeMesh);
        if (aimConeMaterial != null) Destroy(aimConeMaterial);
        if (aimConeObject != null) Destroy(aimConeObject);
        if (batteryHUDCanvas != null) Destroy(batteryHUDCanvas.gameObject);
    }

    private void RefreshOwnerReferences()
    {
        Transform currentRoot = transform.root;
        if (currentRoot == cachedLookupRoot) return;

        cachedLookupRoot = currentRoot;
        ownerRoot = currentRoot;
        offensiveAttributes = currentRoot.GetComponentInChildren<PlayerAttributesOffensive>();
        playerMovement = currentRoot.GetComponentInChildren<PlayerM>();
        dashController = currentRoot.GetComponentInChildren<DashM>();
        weaponManager = currentRoot.GetComponentInChildren<Player_WeaponManager>();
        tier4EffectManager = currentRoot.GetComponentInChildren<Tier4EffectManager>();
        playerAnimator = currentRoot.GetComponentInChildren<Animator>();
    }

    private bool IsEquippedInPlayerHand()
    {
        if (!gameObject.activeInHierarchy) return false;

        if (playerMovement == null || weaponManager == null)
        {
            RefreshOwnerReferences();
            if (playerMovement == null || weaponManager == null) return false;
        }

        if (!weaponManager.isWeaponDrawn) return false;

        bool isCurrentWeapon = weaponManager.currentWeapon == gameObject ||
                               (weaponManager.currentWeapon != null && weaponManager.currentWeapon.GetComponent<GunAttack>() == this);
        if (!isCurrentWeapon) return false;

        if (weaponManager.rightHand != null)
        {
            return transform.IsChildOf(weaponManager.rightHand);
        }

        return transform.IsChildOf(weaponManager.transform);
    }

    private void LateUpdate()
    {
        if (IsCurrentEquippedWeapon())
        {
            UpdateAimCursor();
        }
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (hasFocus && IsCurrentEquippedWeapon())
        {
            UpdateAimCursor();
        }
    }

    private bool IsCurrentEquippedWeapon()
    {
        if (!gameObject.activeInHierarchy) return false;
        RefreshOwnerReferences();
        if (weaponManager == null) return false;

        return weaponManager.currentWeapon == gameObject ||
               (weaponManager.currentWeapon != null && weaponManager.currentWeapon.GetComponent<GunAttack>() == this);
    }

    private void UpdateAimCursor()
    {
        if (AimSettings.IsGameplayUIOpen())
        {
            return;
        }

        if (AimSettings.IsMouseAim)
        {
            if (!aimCursorOverrideActive)
            {
                previousCursorVisible = Cursor.visible;
                previousCursorLockState = Cursor.lockState;
                aimCursorOverrideActive = true;
            }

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

    private bool IsAnyUIOpen() => AimSettings.IsGameplayUIOpen();

    private Vector3 GetPlayerDirectionAim()
    {
        float h = 0f;
        float v = 0f;
        if (playerMovement != null)
        {
            if (Input.GetKey(playerMovement.keyRight)) h += 1f;
            if (Input.GetKey(playerMovement.keyLeft)) h -= 1f;
            if (Input.GetKey(playerMovement.keyUp)) v += 1f;
            if (Input.GetKey(playerMovement.keyDown)) v -= 1f;
        }

        float joyH = Input.GetAxisRaw("Horizontal");
        float joyV = Input.GetAxisRaw("Vertical");
        if (Mathf.Abs(joyH) > 0.2f) h = joyH;
        if (Mathf.Abs(joyV) > 0.2f) v = joyV;

        Vector3 inputDir = new Vector3(h, 0f, v);
        if (inputDir.sqrMagnitude > 0.05f)
        {
            return inputDir.normalized;
        }

        Transform origin = playerMovement != null ? playerMovement.transform : ownerRoot;
        if (origin != null)
        {
            Vector3 forward = Vector3.ProjectOnPlane(origin.forward, Vector3.up);
            if (forward.sqrMagnitude > 0.001f)
                return forward.normalized;
        }

        return GetFallbackAimDirection();
    }

    private void TryResolveBatteryOrbSprites()
    {
        if (batteryOrbSprites == null || batteryOrbSprites.Length < 5)
        {
            batteryOrbSprites = new Sprite[5];
        }

        bool hasMissing = false;
        for (int i = 0; i < 5; i++)
        {
            if (batteryOrbSprites[i] == null)
            {
                hasMissing = true;
                break;
            }
        }

        if (!hasMissing) return;

        // Fallback 1: search loaded sprites across memory by asset name
        Sprite[] allSprites = Resources.FindObjectsOfTypeAll<Sprite>();
        foreach (Sprite s in allSprites)
        {
            if (s == null) continue;
            if (batteryOrbSprites[0] == null && s.name == "0_sem_carga") batteryOrbSprites[0] = s;
            else if (batteryOrbSprites[1] == null && s.name == "1_carga") batteryOrbSprites[1] = s;
            else if (batteryOrbSprites[2] == null && s.name == "2_carga") batteryOrbSprites[2] = s;
            else if (batteryOrbSprites[3] == null && s.name == "3_carga") batteryOrbSprites[3] = s;
            else if (batteryOrbSprites[4] == null && s.name == "4_carga") batteryOrbSprites[4] = s;
        }

        // Fallback 2: Generate procedural circular sprites if sprites are ever not loaded
        for (int i = 0; i < 5; i++)
        {
            if (batteryOrbSprites[i] == null)
            {
                batteryOrbSprites[i] = CreateFallbackOrbSprite(i);
            }
        }
    }

    private static Sprite CreateFallbackOrbSprite(int chargeLevel)
    {
        int size = 64;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        Color transparent = new Color(0, 0, 0, 0);
        Color ringColor = new Color(0.3f, 0.7f, 1f, 0.8f);
        Color fillColor = chargeLevel == 0 ? new Color(0.1f, 0.1f, 0.2f, 0.5f) : new Color(0.1f, 0.85f, 1f, 0.9f);

        float center = size / 2f;
        float radius = size / 2f - 2f;
        float innerRadius = radius * 0.75f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dist = Vector2.Distance(new Vector2(x, y), new Vector2(center, center));
                if (dist > radius)
                {
                    tex.SetPixel(x, y, transparent);
                }
                else if (dist >= innerRadius)
                {
                    tex.SetPixel(x, y, ringColor);
                }
                else
                {
                    tex.SetPixel(x, y, chargeLevel > 0 ? fillColor : transparent);
                }
            }
        }
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
    }

    private void EnsureBatteryHUD()
    {
        TryResolveBatteryOrbSprites();

        bool hasAllSprites = batteryOrbSprites != null && batteryOrbSprites.Length >= 5;
        if (hasAllSprites)
        {
            for (int index = 0; index < 5; index++)
            {
                if (batteryOrbSprites[index] == null)
                {
                    hasAllSprites = false;
                    break;
                }
            }
        }

        if (playerMovement == null || !hasAllSprites)
        {
            if (batteryHUDCanvas != null) batteryHUDCanvas.gameObject.SetActive(false);
            return;
        }

        if (batteryHUDCanvas == null)
        {
            batteryOrbImages.Clear();
            lastHUDCapacity = -1;
            lastHUDCharge = -1;
            lastHUDTint = new Color(-1f, -1f, -1f, -1f);

            GameObject canvasObject = new GameObject("PlasmaBatteryHUD");
            DontDestroyOnLoad(canvasObject);
            batteryHUDCanvas = canvasObject.AddComponent<Canvas>();
            batteryHUDCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            batteryHUDCanvas.sortingOrder = 20;

            CanvasScaler scaler = canvasObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            GraphicRaycaster raycaster = canvasObject.AddComponent<GraphicRaycaster>();
            raycaster.enabled = false;

            GameObject rootObject = new GameObject("BatteryOrbs", typeof(RectTransform));
            rootObject.transform.SetParent(canvasObject.transform, false);
            batteryHUDRoot = rootObject.GetComponent<RectTransform>();
            batteryHUDRoot.anchorMin = new Vector2(0f, 1f);
            batteryHUDRoot.anchorMax = new Vector2(0f, 1f);
            batteryHUDRoot.pivot = new Vector2(0f, 1f);

            // Indicador compacto de cooldown da Habilidade Secundária (Botão Direito) logo abaixo dos orbes da bateria
            GameObject skillObj = new GameObject("SecondarySkillHUD", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            skillObj.transform.SetParent(canvasObject.transform, false);
            secondarySkillHUDRoot = skillObj.GetComponent<RectTransform>();
            secondarySkillHUDRoot.anchorMin = new Vector2(0f, 1f);
            secondarySkillHUDRoot.anchorMax = new Vector2(0f, 1f);
            secondarySkillHUDRoot.pivot = new Vector2(0f, 1f);
            secondarySkillHUDRoot.sizeDelta = new Vector2(158f, 22f);
            Image skillBg = skillObj.GetComponent<Image>();
            skillBg.color = new Color(0.05f, 0.08f, 0.12f, 0.85f);
            skillBg.raycastTarget = false;

            GameObject fillObj = new GameObject("Fill", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            fillObj.transform.SetParent(skillObj.transform, false);
            RectTransform fillRt = fillObj.GetComponent<RectTransform>();
            fillRt.anchorMin = Vector2.zero;
            fillRt.anchorMax = Vector2.one;
            fillRt.offsetMin = new Vector2(2f, 2f);
            fillRt.offsetMax = new Vector2(-2f, -2f);
            secondarySkillFillImage = fillObj.GetComponent<Image>();
            secondarySkillFillImage.color = new Color(0.14f, 0.82f, 0.96f, 0.85f);
            secondarySkillFillImage.raycastTarget = false;

            GameObject lblObj = new GameObject("Label", typeof(RectTransform));
            lblObj.transform.SetParent(skillObj.transform, false);
            RectTransform lblRt = lblObj.GetComponent<RectTransform>();
            lblRt.anchorMin = Vector2.zero;
            lblRt.anchorMax = Vector2.one;
            lblRt.offsetMin = Vector2.zero;
            lblRt.offsetMax = Vector2.zero;
            secondarySkillLabel = lblObj.AddComponent<TextMeshProUGUI>();
            TMP_FontAsset gameFont = Resources.Load<TMP_FontAsset>("Fonts & Materials/Oswald Bold SDF");
            if (gameFont != null) secondarySkillLabel.font = gameFont;
            secondarySkillLabel.fontSize = 13f;
            secondarySkillLabel.fontStyle = FontStyles.Bold;
            secondarySkillLabel.alignment = TextAlignmentOptions.Center;
            secondarySkillLabel.color = Color.white;
            secondarySkillLabel.raycastTarget = false;
        }

        // Limpa referências a imagens destruídas em transição de cena
        bool hasDeadImage = false;
        for (int i = 0; i < batteryOrbImages.Count; i++)
        {
            if (batteryOrbImages[i] == null)
            {
                hasDeadImage = true;
                break;
            }
        }
        if (hasDeadImage)
        {
            batteryOrbImages.Clear();
            lastHUDCapacity = -1;
            lastHUDCharge = -1;
            lastHUDTint = new Color(-1f, -1f, -1f, -1f);
        }

        batteryHUDCanvas.gameObject.SetActive(true);
    }

    private void RefreshBatteryHUD()
    {
        if (batteryHUDCanvas == null || !batteryHUDCanvas.gameObject.activeInHierarchy) return;

        int capacity = Mathf.Max(1, batteryCapacity);
        batteryCharge = Mathf.Clamp(batteryCharge, 0, capacity);
        Color displayTint = tier4EffectManager != null
            && tier4EffectManager.HasEffect(Tier4EffectType.HomingProjectiles)
                ? tier4EffectManager.homingBatteryOrbTint
                : batteryOrbTint;
        if (capacity == lastHUDCapacity && batteryCharge == lastHUDCharge && displayTint == lastHUDTint) return;

        int orbCount = Mathf.CeilToInt(capacity / 4f);
        while (batteryOrbImages.Count < orbCount)
        {
            GameObject orbObject = new GameObject("ChargeOrb", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            orbObject.transform.SetParent(batteryHUDRoot, false);
            Image orbImage = orbObject.GetComponent<Image>();
            orbImage.preserveAspect = true;
            orbImage.raycastTarget = false;
            batteryOrbImages.Add(orbImage);
        }

        while (batteryOrbImages.Count > orbCount)
        {
            Image lastImage = batteryOrbImages[batteryOrbImages.Count - 1];
            batteryOrbImages.RemoveAt(batteryOrbImages.Count - 1);
            Destroy(lastImage.gameObject);
        }

        float iconSize = Mathf.Max(16f, batteryOrbSize);
        float spacing = Mathf.Max(0f, batteryOrbSpacing);
        float stride = iconSize + spacing;
        float availableWidth = batteryHUDCanvas.pixelRect.width / Mathf.Max(0.01f, batteryHUDCanvas.scaleFactor);
        int columns = Mathf.Max(1, Mathf.FloorToInt((availableWidth - Mathf.Abs(batteryHUDOffset.x) * 2f) / stride));
        columns = Mathf.Min(columns, Mathf.Max(1, orbCount));
        int rows = Mathf.CeilToInt(orbCount / (float)columns);

        for (int index = 0; index < orbCount; index++)
        {
            int column = index % columns;
            int row = index / columns;
            RectTransform orbRect = batteryOrbImages[index].rectTransform;
            orbRect.anchorMin = new Vector2(0f, 1f);
            orbRect.anchorMax = new Vector2(0f, 1f);
            orbRect.pivot = new Vector2(0f, 1f);
            orbRect.sizeDelta = new Vector2(iconSize, iconSize);
            orbRect.anchoredPosition = new Vector2(column * stride, -row * stride);

            int orbCapacity = Mathf.Min(4, capacity - index * 4);
            int orbCharge = Mathf.Clamp(batteryCharge - index * 4, 0, orbCapacity);
            batteryOrbImages[index].sprite = batteryOrbSprites[orbCharge];
            batteryOrbImages[index].color = displayTint;
        }

        batteryHUDRoot.anchoredPosition = batteryHUDOffset;
        batteryHUDRoot.sizeDelta = new Vector2(
            columns * stride - spacing,
            rows * stride - spacing);
        lastHUDCapacity = capacity;
        lastHUDCharge = batteryCharge;
        lastHUDTint = displayTint;
    }

    private void RefreshSecondarySkillHUD()
    {
        if (secondarySkillHUDRoot == null) return;
        bool visible = enableSecondarySkill && batteryHUDCanvas != null && batteryHUDCanvas.gameObject.activeInHierarchy;
        if (secondarySkillHUDRoot.gameObject.activeSelf != visible)
            secondarySkillHUDRoot.gameObject.SetActive(visible);
        if (!visible) return;

        float orbsHeight = batteryHUDRoot != null ? batteryHUDRoot.sizeDelta.y : 42f;
        secondarySkillHUDRoot.anchoredPosition = new Vector2(batteryHUDOffset.x, batteryHUDOffset.y - orbsHeight - 8f);

        float cdRem = SecondaryCooldownRemaining;
        bool onCooldown = cdRem > 0.01f;
        bool hasAmmo = batteryCharge >= secondaryBatteryCost || infiniteBatteryDuration > 0f;

        if (secondarySkillFillImage != null)
        {
            float fill01 = onCooldown ? (1f - SecondaryCooldown01) : 1f;
            secondarySkillFillImage.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(fill01), 1f);
            if (onCooldown)
                secondarySkillFillImage.color = new Color(0.95f, 0.58f, 0.14f, 0.85f);
            else if (!hasAmmo || IsRecharging)
                secondarySkillFillImage.color = new Color(0.45f, 0.48f, 0.54f, 0.72f);
            else
                secondarySkillFillImage.color = new Color(0.14f, 0.85f, 0.98f, 0.90f);
        }

        if (secondarySkillLabel != null)
        {
            if (onCooldown)
                secondarySkillLabel.text = $"RMB  {cdRem:F1}s";
            else if (IsRecharging)
                secondarySkillLabel.text = "RMB  RECARGA";
            else if (!hasAmmo)
                secondarySkillLabel.text = $"RMB  -{secondaryBatteryCost} MUN";
            else
                secondarySkillLabel.text = "RMB  PRONTO";
        }
    }

    private bool TryGetAimPoint(out Vector3 aimPoint)
    {
        aimPoint = Vector3.zero;
        if (aimCamera == null || !aimCamera.isActiveAndEnabled)
        {
            aimCamera = Camera.main;
            if (aimCamera == null)
            {
                aimCamera = FindFirstObjectByType<Camera>();
            }
        }
        if (aimCamera == null) return false;

        Transform aimOrigin = playerMovement != null ? playerMovement.transform : ownerRoot;
        if (aimOrigin == null)
        {
            RefreshOwnerReferences();
            aimOrigin = playerMovement != null ? playerMovement.transform : ownerRoot;
            if (aimOrigin == null) return false;
        }

        Ray mouseRay = aimCamera.ScreenPointToRay(Input.mousePosition);
        Plane aimPlane = new Plane(Vector3.up, aimOrigin.position);
        if (!aimPlane.Raycast(mouseRay, out float distance) || distance < 0f) return false;

        aimPoint = mouseRay.GetPoint(distance);
        return true;
    }

    private void BeginAimSession()
    {
        if (AimSettings.IsPlayerDirectionAim)
        {
            currentAimDirection = GetPlayerDirectionAim();
        }
        else if (TryGetAimPoint(out Vector3 aimPoint))
        {
            Transform aimOrigin = playerMovement != null ? playerMovement.transform : ownerRoot;
            if (aimOrigin != null)
            {
                Vector3 desired = Vector3.ProjectOnPlane(aimPoint - aimOrigin.position, Vector3.up);
                currentAimDirection = desired.sqrMagnitude > 0.01f ? desired.normalized : GetFallbackAimDirection();
            }
            else
            {
                currentAimDirection = GetFallbackAimDirection();
            }
        }
        else
        {
            currentAimDirection = GetFallbackAimDirection();
        }
        isAimSessionActive = true;
    }

    private void UpdateCurrentAimDirection()
    {
        if (!isAimSessionActive) return;

        if (AimSettings.IsPlayerDirectionAim)
        {
            currentAimDirection = GetPlayerDirectionAim();
            return;
        }

        if (!hasCurrentAimPoint) return;

        Transform aimOrigin = playerMovement != null ? playerMovement.transform : ownerRoot;
        if (aimOrigin == null) return;

        Vector3 desiredDirection = Vector3.ProjectOnPlane(currentAimPoint - aimOrigin.position, Vector3.up);
        float minimumDistance = Mathf.Max(0.1f, minimumAimDistance);
        if (desiredDirection.sqrMagnitude < minimumDistance * minimumDistance) return;

        currentAimDirection = desiredDirection.normalized;
    }

    private float GetAimConeHalfAngle()
    {
        PlayerAttributesOffensive attributes = offensiveAttributes != null
            ? offensiveAttributes
            : PlayerAttributesOffensive.Instance;
        float spread = attributes != null ? Mathf.Max(0f, attributes.spread) : 0f;
        int extraProjectiles = Mathf.Max(0, maxExtraProjectiles);
        float maximumShotAngle = extraProjectiles > 0
            ? Mathf.Abs(GetSpreadAngle(extraProjectiles, extraProjectiles, spread))
            : 0f;
        return Mathf.Min(180f, Mathf.Max(minimumAimConeHalfAngle, maximumShotAngle));
    }

    private float GetEffectiveProjectileRange(PlayerAttributesOffensive attributes)
    {
        float attributeRange = attributes != null
            ? Mathf.Max(0.1f, attributes.weaponRangeProjectile)
            : 10f;
        float configuredRange = Mathf.Max(1f, minimumProjectileRange);

        if (playerMovement != null && LevelGenerator.Instance != null)
        {
            float mapRange = LevelGenerator.Instance.GetFarthestRoomDistance(playerMovement.transform.position);
            configuredRange = Mathf.Max(configuredRange, mapRange + Mathf.Max(0f, mapRangePadding));
        }

        return Mathf.Max(attributeRange, configuredRange);
    }

    private Vector3 GetFallbackAimDirection()
    {
        Transform fallback = muzzle != null ? muzzle : transform;
        Vector3 direction = Vector3.ProjectOnPlane(fallback.forward, Vector3.up);
        return direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector3.forward;
    }

    private void CreateAimCone()
    {
        if (aimConeObject != null) return;
        aimConeMaterial = AimSettings.CreateGroundIndicatorMaterial(aimConeColor, "PlasmaAimRangeMaterial");
        if (aimConeMaterial == null) return;

        aimConeObject = new GameObject("PlasmaAimRange");
        DontDestroyOnLoad(aimConeObject);
        aimConeTransform = aimConeObject.transform;
        MeshFilter meshFilter = aimConeObject.AddComponent<MeshFilter>();
        MeshRenderer meshRenderer = aimConeObject.AddComponent<MeshRenderer>();
        aimConeMesh = new Mesh { name = "PlasmaAimRangeMesh" };
        meshFilter.sharedMesh = aimConeMesh;

        meshRenderer.sharedMaterial = aimConeMaterial;
        meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
        meshRenderer.receiveShadows = false;
        meshRenderer.sortingOrder = 10;
        aimConeObject.SetActive(false);
    }

    private void UpdateAimCone(bool visible, Vector3 aimDirection)
    {
        if (aimConeObject == null)
        {
            CreateAimCone();
        }
        if (aimConeObject == null) return;
        if (aimConeObject.activeSelf != visible) aimConeObject.SetActive(visible);
        if (!visible) return;

        PlayerAttributesOffensive attributes = offensiveAttributes != null
            ? offensiveAttributes
            : PlayerAttributesOffensive.Instance;
        float range = GetEffectiveProjectileRange(attributes);
        float halfAngle = GetAimConeHalfAngle();

        Vector3 playerPosition = playerMovement != null ? playerMovement.transform.position : ownerRoot.position;
        Vector3 coneOrigin = muzzle != null ? muzzle.position : playerPosition;
        coneOrigin.y = playerPosition.y + aimConeGroundOffset;
        coneOrigin.x += aimConeXOffset;
        aimConeTransform.position = coneOrigin;
        aimConeTransform.rotation = Quaternion.LookRotation(aimDirection, Vector3.up);

        if (!Mathf.Approximately(range, cachedConeRange) || !Mathf.Approximately(halfAngle, cachedConeHalfAngle))
        {
            BuildAimConeMesh(range, halfAngle);
            cachedConeRange = range;
            cachedConeHalfAngle = halfAngle;
        }
    }

    private void BuildAimConeMesh(float range, float halfAngle)
    {
        int segments = Mathf.Max(3, aimConeSegments);
        Vector3[] vertices = new Vector3[segments + 2];
        int[] triangles = new int[segments * 3];
        vertices[0] = Vector3.zero;

        for (int index = 0; index <= segments; index++)
        {
            float angle = Mathf.Lerp(-halfAngle, halfAngle, index / (float)segments) * Mathf.Deg2Rad;
            vertices[index + 1] = new Vector3(Mathf.Sin(angle) * range, 0f, Mathf.Cos(angle) * range);
            if (index == segments) continue;

            int triangleIndex = index * 3;
            triangles[triangleIndex] = 0;
            triangles[triangleIndex + 1] = index + 1;
            triangles[triangleIndex + 2] = index + 2;
        }

        aimConeMesh.Clear();
        aimConeMesh.vertices = vertices;
        aimConeMesh.triangles = triangles;
        aimConeMesh.RecalculateNormals();
        aimConeMesh.RecalculateBounds();
    }

    public bool TryConsumeCharge(int amount = 1)
    {
        if (amount <= 0 || infiniteBatteryDuration > 0f) return true;
        if (IsRecharging || batteryCharge <= 0 || batteryCharge < amount) return false;

        batteryCharge -= amount;
        if (batteryCharge == 0) passiveChargeRegenElapsed = 0f;
        BatteryChanged?.Invoke(batteryCharge, Mathf.Max(1, batteryCapacity));
        return true;
    }

    public void RechargeBattery(int amount)
    {
        if (amount <= 0) return;

        int previousCharge = batteryCharge;
        batteryCharge = Mathf.Min(Mathf.Max(1, batteryCapacity), batteryCharge + amount);
        if (batteryCharge > 0)
        {
            IsRecharging = false;
            batteryRechargeElapsed = 0f;
            passiveChargeRegenElapsed = 0f;
        }

        if (batteryCharge != previousCharge)
            BatteryChanged?.Invoke(batteryCharge, Mathf.Max(1, batteryCapacity));
    }

    public void RestoreFullBattery()
    {
        int capacity = Mathf.Max(1, batteryCapacity);
        batteryCharge = capacity;
        IsRecharging = false;
        batteryRechargeElapsed = 0f;
        passiveChargeRegenElapsed = 0f;
        BatteryChanged?.Invoke(batteryCharge, capacity);
        RefreshBatteryHUD();
    }

    public void ActivateInfiniteBattery(float duration)
    {
        infiniteBatteryDuration = Mathf.Max(infiniteBatteryDuration, duration);
        RestoreFullBattery();
    }

    public bool Fire()
    {
        if (!isAimSessionActive)
        {
            BeginAimSession();
            if (AimSettings.IsMouseAim)
            {
                hasCurrentAimPoint = TryGetAimPoint(out currentAimPoint);
                UpdateCurrentAimDirection();
            }
            else
            {
                currentAimDirection = GetPlayerDirectionAim();
                hasCurrentAimPoint = true;
            }
        }

        if (projectilePrefab == null || !TryConsumeCharge(Mathf.Max(1, chargePerTrigger))) return false;
        lastFireTime = Time.time;

        PlayerAttributesOffensive attributes = offensiveAttributes != null
            ? offensiveAttributes
            : PlayerAttributesOffensive.Instance;

        float damageMultiplier = attributes != null ? attributes.baseDamageMultiplier : 1f;
        int damage = Mathf.Max(1, Mathf.RoundToInt(baseDamage * damageMultiplier));
        float spread = attributes != null ? attributes.spread : 0f;
        int extraProjectiles = GetExtraProjectileCount(attributes);
        float critChance = attributes != null ? attributes.critChance : 0f;
        DashM dashScriptRef = dashController != null ? dashController : GetComponentInParent<DashM>();
        if (dashScriptRef != null && dashScriptRef.ConsumeGuaranteedCrit())
        {
            critChance = 100f;
        }
        float critMultiplier = attributes != null ? attributes.critMultiplier : 1f;
        float knockback = attributes != null ? attributes.knockback : 1f;
        int piercing = attributes != null ? attributes.piercing : 0;
        float bounceChance = attributes != null ? attributes.bounceChance : 0f;
        int bounceCount = attributes != null ? attributes.bounceCount : 0;
        float slowOnHit = attributes != null ? attributes.slowOnHit : 0f;

        for (int index = 0; index <= extraProjectiles; index++)
        {
            float angle = GetSpreadAngle(index, extraProjectiles, spread);
            SpawnProjectile(damage, angle, attributes, critChance, critMultiplier, knockback,
                piercing, bounceChance, bounceCount, slowOnHit);
        }

        if (muzzleFlashVFX != null)
        {
            muzzleFlashVFX.gameObject.SetActive(true);
            muzzleFlashVFX.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            muzzleFlashVFX.Play(true);
        }

        SetAnimatorTrigger("Shoot");
        SetAnimatorBool("IsReloading", IsRecharging);
        return true;
    }

    /// <summary>
    /// Habilidade Secundária da Pistola (Botão Direito / Recoil Blast):
    /// - Consome 2 munições de uma vez.
    /// - Não conta na velocidade de ataque padrão (reseta o cooldown do ataque básico, permitindo combo Ataque -> Skill -> Ataque).
    /// - Empurra os inimigos levemente para trás (Knockback reforçado).
    /// - Dá um recuo no próprio player empurrando-o para trás (afastando-o do perigo na direção contrária ao tiro).
    /// - Cooldown de 3.5 segundos.
    /// </summary>
    public bool FireSecondarySkill()
    {
        if (!enableSecondarySkill || IsRecharging || projectilePrefab == null) return false;
        if (Time.time < nextSecondaryFireTime) return false;

        // Requer pelo menos secondaryBatteryCost (2 munições)
        if (batteryCharge < secondaryBatteryCost && infiniteBatteryDuration <= 0f)
        {
            Debug.Log("[GunAttack] Cargas insuficientes para a Habilidade Secundária (requer 2 munições).");
            return false;
        }

        // Garante que a mira e orientação estejam atualizadas para o instante do disparo
        if (!isAimSessionActive)
        {
            BeginAimSession();
        }

        if (AimSettings.IsMouseAim)
        {
            if (TryGetAimPoint(out currentAimPoint))
            {
                Transform aimOrigin = playerMovement != null ? playerMovement.transform : ownerRoot;
                if (aimOrigin != null)
                {
                    Vector3 desired = Vector3.ProjectOnPlane(currentAimPoint - aimOrigin.position, Vector3.up);
                    if (desired.sqrMagnitude > 0.01f) currentAimDirection = desired.normalized;
                }
            }
        }
        else
        {
            currentAimDirection = GetPlayerDirectionAim();
        }

        Vector3 aimDirection = currentAimDirection.sqrMagnitude > 0.0001f ? currentAimDirection : GetFallbackAimDirection();

        // 1. Consome 2 munições da bateria
        if (!TryConsumeCharge(secondaryBatteryCost)) return false;

        // 2. Cooldown da habilidade secundária (3.5s)
        nextSecondaryFireTime = Time.time + Mathf.Max(0.1f, secondaryCooldown);
        lastFireTime = Time.time;

        // 3. RESET DE AUTO-ATAQUE / CANCELAMENTO DE ANIMAÇÃO:
        // Libera imediatamente o próximo disparo básico (LMB), permitindo cancelar animações anteriores e emendar Ataque + Skill + Ataque!
        nextFireTime = Time.time;

        // 4. Orienta o astronauta na direção do tiro
        if (playerMovement != null)
        {
            playerMovement.SetPlasmaAimDirection(aimDirection);
        }

        // 5. RECUO NO PLAYER: Mini-Dash para trás na direção oposta ao disparo (-aimDirection)
        if (playerMovement != null && playerRecoilMiniDashSpeed > 0f)
        {
            Vector3 recoilDirection = -aimDirection;
            playerMovement.ApplyRecoilMiniDash(recoilDirection, playerRecoilMiniDashSpeed, playerRecoilMiniDashDuration);
            GunRecoilDustVFX.EmitRecoilDust(playerMovement.transform, recoilDirection, playerRecoilMiniDashDuration);
        }

        // 6. DISPARO DO PROJÉTIL DE IMPACTO / CONTROLE DE GRUPO COM KNOCKBACK REFORÇADO NOS INIMIGOS
        PlayerAttributesOffensive attributes = offensiveAttributes != null
            ? offensiveAttributes
            : PlayerAttributesOffensive.Instance;

        float damageMultiplier = attributes != null ? attributes.baseDamageMultiplier : 1f;
        int damage = Mathf.Max(1, Mathf.RoundToInt(baseDamage * damageMultiplier * secondaryDamageMultiplier));
        float critChance = attributes != null ? attributes.critChance : 0f;
        DashM dashScriptRef = dashController != null ? dashController : GetComponentInParent<DashM>();
        if (dashScriptRef != null && dashScriptRef.ConsumeGuaranteedCrit())
        {
            critChance = 100f;
        }
        float critMultiplier = attributes != null ? attributes.critMultiplier : 1f;
        float baseKnockback = attributes != null ? attributes.knockback : 1f;
        float finalKnockback = baseKnockback * Mathf.Max(1f, secondaryEnemyKnockbackMultiplier);
        int piercing = attributes != null ? attributes.piercing : 0;
        int finalPiercing = piercing + 1; // +1 Piercing para atravessar o primeiro inimigo caso agrupados
        float bounceChance = attributes != null ? attributes.bounceChance : 0f;
        int bounceCount = attributes != null ? attributes.bounceCount : 0;
        float slowOnHit = Mathf.Max(attributes != null ? attributes.slowOnHit : 0f, secondaryEnemySlowPercent);

        Transform spawnPoint = muzzle != null ? muzzle : transform;
        for (int index = 0; index < secondaryProjectileCount; index++)
        {
            float angle = GetSpreadAngle(index, secondaryProjectileCount - 1, secondarySpreadAngle);
            Vector3 direction = Quaternion.AngleAxis(angle, Vector3.up) * aimDirection;

            GunProjectile projectile = Instantiate(
                projectilePrefab,
                spawnPoint.position,
                Quaternion.LookRotation(direction, Vector3.up));

            projectile.isSecondarySkill = true; // Marca como projétil da skill secundária (ativa VFX de rastro de knockback)

            // Feedback visual: projétil de impacto ligeiramente maior e mais encorpado
            projectile.transform.localScale = projectile.transform.localScale * 1.35f;

            if (tier4EffectManager == null)
                tier4EffectManager = GetComponentInParent<Tier4EffectManager>() ?? FindFirstObjectByType<Tier4EffectManager>();

            float range = GetEffectiveProjectileRange(attributes);
            bool homingEnabled = tier4EffectManager != null
                && tier4EffectManager.HasEffect(Tier4EffectType.HomingProjectiles);

            projectile.Initialize(damage, range, finalPiercing, ownerRoot, critChance, critMultiplier,
                finalKnockback, bounceChance, bounceCount, slowOnHit,
                homingEnabled,
                homingEnabled ? tier4EffectManager.homingDetectionRadius : 0f,
                homingEnabled ? tier4EffectManager.homingTurnSpeed : 0f,
                homingEnabled ? tier4EffectManager.homingTargetRefreshInterval : 0f,
                secondaryEnemyStunDuration, secondaryEnemySlowDuration);
        }

        // 7. Efeitos Visuais e Sonoros
        if (muzzleFlashVFX != null)
        {
            muzzleFlashVFX.gameObject.SetActive(true);
            muzzleFlashVFX.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            muzzleFlashVFX.Play(true);
        }

        if (secondaryFireSFX != null)
        {
            PlaySecondaryFireSfx();
        }

        // 8. Reinicia animação do disparo e notifica ouvintes
        SetAnimatorTrigger("Shoot");
        SetAnimatorBool("IsReloading", IsRecharging);
        OnSecondarySkillFired?.Invoke();

        Debug.Log($"[GunAttack] 💥 Habilidade Secundária disparada! Munições consumidas: {secondaryBatteryCost}. Mini-dash player: {playerRecoilMiniDashSpeed} m/s, Knockback inimigo: {finalKnockback}, Cooldown: {secondaryCooldown}s.");
        return true;
    }

    private void PlaySecondaryFireSfx()
    {
        if (secondaryFireSFX == null) return;
        if (secondarySfxSource == null)
        {
            secondarySfxSource = gameObject.AddComponent<AudioSource>();
            secondarySfxSource.playOnAwake = false;
            secondarySfxSource.loop = false;
            secondarySfxSource.spatialBlend = 0f;
            if (GlobalAudioManager.Instance != null && GlobalAudioManager.Instance.sfxGroup != null)
            {
                secondarySfxSource.outputAudioMixerGroup = GlobalAudioManager.Instance.sfxGroup;
            }
        }

        float effectiveVol = Mathf.Clamp01(secondaryFireVolume * GlobalAudioManager.SFXVolumeMultiplier);
        if (effectiveVol > 0.001f)
        {
            secondarySfxSource.PlayOneShot(secondaryFireSFX, effectiveVol);
        }
    }

    /// <summary>
    /// Chamado via Animation Event na Unity para sincronizar com a animação de tiro (se houver).
    /// </summary>
    public void SpawnProjectileEvent()
    {
        if (muzzleFlashVFX != null)
        {
            muzzleFlashVFX.gameObject.SetActive(true);
            muzzleFlashVFX.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            muzzleFlashVFX.Play(true);
        }
    }

    private int GetExtraProjectileCount(PlayerAttributesOffensive attributes)
    {
        if (attributes == null) return 0;

        int extraProjectiles = 0;
        while (extraProjectiles < Mathf.Max(0, maxExtraProjectiles)
               && Random.value <= Mathf.Clamp01(attributes.multiShotChance / 100f))
        {
            extraProjectiles++;
        }

        return extraProjectiles;
    }

    private float GetSpreadAngle(int index, int totalExtraProjectiles, float spread)
    {
        if (index == 0 || totalExtraProjectiles == 0) return 0f;

        float position = (index - (totalExtraProjectiles + 1) * 0.5f) * 2f;
        return position * spread;
    }

    private void SpawnProjectile(int damage, float spreadAngle, PlayerAttributesOffensive attributes,
        float critChance, float critMultiplier, float knockback, int piercing,
        float bounceChance, int bounceCount, float slowOnHit)
    {
        Transform spawnPoint = muzzle != null ? muzzle : transform;
        Vector3 direction = GetFireDirection(spawnPoint);
        direction = Quaternion.AngleAxis(spreadAngle, Vector3.up) * direction;

        GunProjectile projectile = Instantiate(
            projectilePrefab,
            spawnPoint.position,
            Quaternion.LookRotation(direction, Vector3.up));

        if (tier4EffectManager == null)
            tier4EffectManager = GetComponentInParent<Tier4EffectManager>() ?? FindFirstObjectByType<Tier4EffectManager>();

        float range = GetEffectiveProjectileRange(attributes);
        bool homingEnabled = tier4EffectManager != null
            && tier4EffectManager.HasEffect(Tier4EffectType.HomingProjectiles);
        projectile.Initialize(damage, range, piercing, ownerRoot, critChance, critMultiplier,
            knockback, bounceChance, bounceCount, slowOnHit,
            homingEnabled,
            homingEnabled ? tier4EffectManager.homingDetectionRadius : 0f,
            homingEnabled ? tier4EffectManager.homingTurnSpeed : 0f,
            homingEnabled ? tier4EffectManager.homingTargetRefreshInterval : 0f);
    }

    private void BeginManualReload()
    {
        if (batteryCharge >= batteryCapacity || IsRecharging) return;

        IsRecharging = true;
        batteryRechargeElapsed = 0f;
        passiveChargeRegenElapsed = 0f;
    }

    private void UpdateBattery()
    {
        int capacity = Mathf.Max(1, batteryCapacity);
        if (IsRecharging)
        {
            batteryRechargeElapsed += Time.deltaTime;
            if (batteryRechargeElapsed < Mathf.Max(0.1f, batteryRechargeDuration)) return;

            int previousCharge = batteryCharge;
            batteryCharge = capacity;
            IsRecharging = false;
            batteryRechargeElapsed = 0f;
            passiveChargeRegenElapsed = 0f;
            BatteryChanged?.Invoke(batteryCharge, Mathf.Max(1, batteryCapacity));
            return;
        }

        batteryCharge = Mathf.Clamp(batteryCharge, 0, capacity);
        if (batteryCharge <= 0) return;
        if (batteryCharge >= capacity)
        {
            passiveChargeRegenElapsed = 0f;
            return;
        }

        // Delay sem disparar para a bateria esfriar e iniciar a regeneração passiva
        if (Time.time - lastFireTime < passiveChargeRegenDelay)
        {
            passiveChargeRegenElapsed = 0f;
            return;
        }

        passiveChargeRegenElapsed += Time.deltaTime;
        float interval = Mathf.Max(0.05f, passiveChargeRegenInterval);
        int chargesToRestore = Mathf.FloorToInt(passiveChargeRegenElapsed / interval);
        if (chargesToRestore <= 0) return;

        int oldCharge = batteryCharge;
        batteryCharge = Mathf.Min(capacity, batteryCharge + chargesToRestore);
        passiveChargeRegenElapsed -= chargesToRestore * interval;
        if (batteryCharge != oldCharge)
            BatteryChanged?.Invoke(batteryCharge, capacity);
    }

    private void SetAnimatorTrigger(string parameterName)
    {
        if (HasAnimatorParameter(parameterName, AnimatorControllerParameterType.Trigger))
            playerAnimator.SetTrigger(parameterName);
    }

    private void SetAnimatorBool(string parameterName, bool value)
    {
        if (HasAnimatorParameter(parameterName, AnimatorControllerParameterType.Bool))
            playerAnimator.SetBool(parameterName, value);
    }

    private bool HasAnimatorParameter(string parameterName, AnimatorControllerParameterType parameterType)
    {
        if (playerAnimator == null || !playerAnimator.isActiveAndEnabled) return false;

        foreach (AnimatorControllerParameter parameter in playerAnimator.parameters)
        {
            if (parameter.name == parameterName && parameter.type == parameterType) return true;
        }

        return false;
    }

    private Vector3 GetFireDirection(Transform spawnPoint)
    {
        if (isAimSessionActive && currentAimDirection.sqrMagnitude > 0.0001f)
            return currentAimDirection.normalized;

        if (!useMuzzleForward && aimTransform != null)
            return Vector3.ProjectOnPlane(aimTransform.forward, Vector3.up).normalized;

        Vector3 fallbackDirection = Vector3.ProjectOnPlane(spawnPoint.forward, Vector3.up);
        return fallbackDirection.sqrMagnitude > 0.0001f ? fallbackDirection.normalized : Vector3.forward;
    }
}