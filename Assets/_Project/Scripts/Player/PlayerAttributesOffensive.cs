using UnityEngine;

/// <summary>
/// Atributos OFENSIVOS do jogador (ficam no GameObject filho "astronaut").
/// Usado por PrimaryAttackKnife e outros scripts de combate.
/// </summary>
public class PlayerAttributesOffensive : MonoBehaviour
{
    public static PlayerAttributesOffensive Instance { get; private set; }

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
        }
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    // ========== ATRIBUTOS OFENSIVOS (3.1) ==========
    [Header("Offensive Attributes")]
    [Tooltip("Multiplicador de dano base. 1.0 = normal, 1.5 = +50% dano base (afeta críticos)")]
    public float baseDamageMultiplier = 1.0f;
    
    [Tooltip("Multiplicador de velocidade de ataque corpo-a-corpo. 1.0 = normal, 2.0 = dobro")]
    public float attackSpeedMelee = 1.0f;
    
    [Tooltip("Chance percentual de causar dano crítico (0-100)")]
    [Range(0f, 100f)]
    public float critChance = 5.0f;
    
    [Tooltip("Multiplicador de dano em acertos críticos (ex: 1.5 = +50% dano)")]
    public float critMultiplier = 1.5f;
    
    [Tooltip("Multiplicador de alcance para armas corpo-a-corpo. 1.0 = normal")]
    public float weaponRangeMelee = 1.0f;
    
    [Tooltip("Distância máxima que projéteis viajam antes de desaparecer")]
    public float weaponRangeProjectile = 10.0f;
    
    [Tooltip("Força física aplicada ao inimigo ao ser atingido. 1.0 = normal")]
    public float knockback = 1.0f;
    
    [Tooltip("Número de inimigos que um ataque pode atravessar. 0 = sem piercing")]
    public int piercing = 0;
    
    [Tooltip("Chance percentual de projétil ricochetear (0-100)")]
    [Range(0f, 100f)]
    public float bounceChance = 0f;
    
    [Tooltip("Quantidade máxima de ricochetes por projétil")]
    public int bounceCount = 0;
    
    [Tooltip("Chance percentual de disparar projéteis adicionais (0-100)")]
    [Range(0f, 100f)]
    public float multiShotChance = 0f;
    
    [Tooltip("Ângulo de dispersão dos disparos. 0 = preciso, valores maiores = mais spread")]
    public float spread = 0f;
    
    [Tooltip("Percentual de slow aplicado aos inimigos ao atacar (0-1)")]
    public float slowOnHit = 0f;

    [Header("Simulação de Build Forte (Playtest do Boss)")]
    [Tooltip("Simula um player de fim de run chegando ao Boss (desmarque ou aperte F9 em Play Mode para alternar para stats base).")]
    public bool simularBuildBossPlaytest = true;
    public KeyCode toggleBossPlaytestKey = KeyCode.F9;
    private bool bossPlaytestApplied = false;

    private void Start()
    {
        if (simularBuildBossPlaytest)
        {
            AplicarBuildSimuladaBoss();
        }
    }

    private void Update()
    {
        if (CheatConsole.CheatsAllowed && Input.GetKeyDown(toggleBossPlaytestKey))
        {
            RunStatsManager.Instance?.MarkRunModified("atalho F9 (build playtest Boss)");
            if (bossPlaytestApplied)
            {
                RemoverBuildSimuladaBoss();
            }
            else
            {
                AplicarBuildSimuladaBoss();
            }
        }
    }

    /// <summary>
    /// Aplica atributos realistas de um jogador que percorreu a run e chegou ao Boss com melhorias.
    /// </summary>
    public void AplicarBuildSimuladaBoss()
    {
        if (bossPlaytestApplied) return;
        bossPlaytestApplied = true;
        simularBuildBossPlaytest = true;

        // Ofensivos (build realista de 3º andar / chegada no Boss)
        baseDamageMultiplier = 2.00f;   // +100% Dano Base (Machado: ~80/90/110/110)
        attackSpeedMelee = 1.30f;       // +30% Vel. Ataque (cap do jogo é 1.60x)
        critChance = 25.0f;             // 25% Crítico (cap é 50%)
        critMultiplier = 1.85f;         // 1.85x Dano Crítico
        weaponRangeMelee = 1.15f;       // +15% Alcance Melee

        // Defensivos & Mobilidade
        PlayerAttributesDefensive def = GetComponent<PlayerAttributesDefensive>();
        if (def == null) def = GetComponentInParent<PlayerAttributesDefensive>();
        if (def == null) def = GetComponentInChildren<PlayerAttributesDefensive>();
        if (def != null)
        {
            def.damageNegation = 20f;           // -20% dano recebido
            def.speedMultiplier = 1.15f;        // +15% velocidade de movimento
            def.dashCooldownMultiplier = 0.80f; // -20% cooldown do Dash
            def.dashCounts = 3;                 // 3 cargas de Dash
            def.armorRegen = 1.35f;             // +35% regeneração de armadura
        }

        PlayerHealth ph = GetComponent<PlayerHealth>();
        if (ph == null) ph = GetComponentInParent<PlayerHealth>();
        if (ph == null) ph = GetComponentInChildren<PlayerHealth>();
        if (ph != null)
        {
            ph.ModifyAttribute("maxhealth", 60f, false); // 100 -> 160 HP
            ph.ModifyAttribute("maxarmor", 40f, false);  // 60 -> 100 Armadura
        }

        DashM dash = GetComponent<DashM>();
        if (dash == null) dash = GetComponentInParent<DashM>();
        if (dash == null) dash = GetComponentInChildren<DashM>();
        if (dash != null && dash.maxDashes < 3)
        {
            dash.maxDashes = 3;
        }

        Debug.Log("🔥 [BOSS PLAYTEST BUILD ATIVA] 2.0x Dano | 1.30x Vel.Ataque | 25% Crit (1.85x) | +60 HP | +40 Armadura | 20% Redução Dano | 3 Dashes (-20% CD) | Aperte F9 para alternar!");
    }

    /// <summary>
    /// Restaura os atributos base originais do jogador.
    /// </summary>
    public void RemoverBuildSimuladaBoss()
    {
        if (!bossPlaytestApplied) return;
        bossPlaytestApplied = false;
        simularBuildBossPlaytest = false;

        ResetToDefaults();

        PlayerAttributesDefensive def = GetComponent<PlayerAttributesDefensive>();
        if (def == null) def = GetComponentInParent<PlayerAttributesDefensive>();
        if (def == null) def = GetComponentInChildren<PlayerAttributesDefensive>();
        if (def != null) def.ResetToDefaults();

        PlayerHealth ph = GetComponent<PlayerHealth>();
        if (ph == null) ph = GetComponentInParent<PlayerHealth>();
        if (ph == null) ph = GetComponentInChildren<PlayerHealth>();
        if (ph != null)
        {
            ph.ModifyAttribute("maxhealth", -60f, false);
            ph.ModifyAttribute("maxarmor", -40f, false);
        }

        DashM dash = GetComponent<DashM>();
        if (dash == null) dash = GetComponentInParent<DashM>();
        if (dash == null) dash = GetComponentInChildren<DashM>();
        if (dash != null) dash.maxDashes = 2;

        Debug.Log("🧊 [BOSS PLAYTEST BUILD DESATIVADA] Atributos base restaurados. Aperte F9 para reativar.");
    }

    /// <summary>
    /// Modifica um atributo pelo nome.
    /// </summary>
    public void ModifyAttribute(string attributeName, float value, bool isMultiplier = false)
    {
        switch (attributeName.ToLower())
        {
            case "basedamagemultiplier":
            case "forca":
            case "strength":
            case "dano":
            case "damage":
                baseDamageMultiplier = isMultiplier ? baseDamageMultiplier * value : baseDamageMultiplier + value;
                break;
            case "attackspeedmelee":
                // Cap de balanceamento: no máximo 1.6x (+60% de velocidade de ataque)
                attackSpeedMelee = Mathf.Clamp(isMultiplier ? attackSpeedMelee * value : attackSpeedMelee + value, 0.2f, 1.60f);
                break;
            case "critchance":
                // Cap de balanceamento: no máximo 50% de chance crítica
                critChance = Mathf.Clamp(isMultiplier ? critChance * value : critChance + value, 0f, 50.0f);
                break;
            case "critmultiplier":
                critMultiplier = isMultiplier ? critMultiplier * value : critMultiplier + value;
                break;
            case "weaponrangemelee":
                weaponRangeMelee = isMultiplier ? weaponRangeMelee * value : weaponRangeMelee + value;
                break;
            case "weaponrangeprojectile":
                weaponRangeProjectile = isMultiplier ? weaponRangeProjectile * value : weaponRangeProjectile + value;
                break;
            case "knockback":
                knockback = isMultiplier ? knockback * value : knockback + value;
                break;
            case "piercing":
                piercing = Mathf.Max(0, isMultiplier ? Mathf.RoundToInt(piercing * value) : piercing + Mathf.RoundToInt(value));
                break;
            case "bouncechance":
                bounceChance = Mathf.Clamp(isMultiplier ? bounceChance * value : bounceChance + value, 0f, 100f);
                break;
            case "bouncecount":
                bounceCount = Mathf.Max(0, isMultiplier ? Mathf.RoundToInt(bounceCount * value) : bounceCount + Mathf.RoundToInt(value));
                break;
            case "multishotchance":
                multiShotChance = Mathf.Clamp(isMultiplier ? multiShotChance * value : multiShotChance + value, 0f, 100f);
                break;
            case "spread":
                spread = isMultiplier ? spread * value : spread + value;
                break;
            case "slowonhit":
                slowOnHit = isMultiplier ? slowOnHit * value : slowOnHit + value;
                break;
            default:
                Debug.LogWarning($"PlayerAttributesOffensive: Atributo '{attributeName}' não encontrado!");
                break;
        }
    }
    
    /// <summary>
    /// Retorna o valor de um atributo pelo nome.
    /// </summary>
    public float GetAttribute(string attributeName)
    {
        switch (attributeName.ToLower())
        {
            case "basedamagemultiplier":
            case "forca":
            case "strength":
            case "dano":
            case "damage":
                return baseDamageMultiplier;
            case "attackspeedmelee": return attackSpeedMelee;
            case "critchance": return critChance;
            case "critmultiplier": return critMultiplier;
            case "weaponrangemelee": return weaponRangeMelee;
            case "weaponrangeprojectile": return weaponRangeProjectile;
            case "knockback": return knockback;
            case "piercing": return piercing;
            case "bouncechance": return bounceChance;
            case "bouncecount": return bounceCount;
            case "multishotchance": return multiShotChance;
            case "spread": return spread;
            case "slowonhit": return slowOnHit;
            default:
                Debug.LogWarning($"PlayerAttributesOffensive: Atributo '{attributeName}' não encontrado!");
                return 0f;
        }
    }
    
    /// <summary>
    /// Reseta todos os atributos para valores padrão.
    /// </summary>
    public void ResetToDefaults()
    {
        baseDamageMultiplier = 1.0f;
        attackSpeedMelee = 1.0f;
        critChance = 5.0f;
        critMultiplier = 1.5f;
        weaponRangeMelee = 1.0f;
        weaponRangeProjectile = 10.0f;
        knockback = 1.0f;
        piercing = 0;
        bounceChance = 0f;
        bounceCount = 0;
        multiShotChance = 0f;
        spread = 0f;
        slowOnHit = 0f;
        
        Debug.Log("PlayerAttributesOffensive: Atributos ofensivos resetados.");
    }
}
