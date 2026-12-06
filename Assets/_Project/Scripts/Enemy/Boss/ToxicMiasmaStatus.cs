using System.Collections;
using UnityEngine;

/// <summary>
/// Debuff de Miasma Tóxico aplicado ao jogador ao entrar em uma nuvem de fumaça tóxica (ToxicSmokeZone) da Fase 3.
/// Mix de efeitos:
///   • Corrosão: +25% de dano recebido enquanto intoxicado (lido por PlayerHealth.TakeDamage)
///   • Sufocamento: +35% de tempo de recarga no Dash (lido por DashM.MaxCooldown)
///   • Lentidão leve (-18% velocidade)
///   • Dano contínuo leve (2 HP/s) enquanto permanecer dentro da fumaça
///   • Feedback visual imediato: vinheta esmeralda/roxa nas bordas da tela + badge de status + partículas ao redor do player
/// </summary>
public class ToxicMiasmaStatus : MonoBehaviour
{
    public const float IncomingDamageMultiplierValue = 1.25f;
    public const float DashCooldownMultiplierValue = 1.35f;
    public const float SlowPercentValue = 0.18f;
    public const int DotDamagePerSecond = 2;
    public const float LingerDurationAfterExit = 2.0f;

    private int activeZonesCount = 0;
    private float lingerTimer = 0f;
    private float dotTimer = 0f;
    private float visualIntensity = 0f;

    private PlayerHealth playerHealth;
    private PlayerM playerM;
    private PlayerDebuffs playerDebuffs;
    private bool slowApplied = false;

    private GameObject bodyVfxObj;
    private ParticleSystem bodyVfxPs;

    // Textura procedural da vinheta de miasma (compartilhada)
    private static Texture2D vignetteTexture;
    private static GUIStyle badgeStyle;
    private static int activeMiasmaStatusInstances = 0;
    private int lastDisplayedLingerTenths = -1;
    private string cachedResidualLabel = "";

    public bool IsActive => activeZonesCount > 0 || lingerTimer > 0f;

    // =========================================================================
    // API ESTÁTICA (usada por ToxicSmokeZone, PlayerHealth e DashM)
    // =========================================================================

    public static void EnterSmoke(GameObject playerObj)
    {
        if (playerObj == null) return;
        ToxicMiasmaStatus status = playerObj.GetComponent<ToxicMiasmaStatus>();
        if (status == null) status = playerObj.AddComponent<ToxicMiasmaStatus>();
        status.OnEnterSmokeZone();
    }

    public static void ExitSmoke(GameObject playerObj)
    {
        if (playerObj == null) return;
        ToxicMiasmaStatus status = playerObj.GetComponent<ToxicMiasmaStatus>();
        if (status != null) status.OnExitSmokeZone();
    }

    public static void ClearFromPlayer(GameObject playerObj)
    {
        if (playerObj == null) return;
        ToxicMiasmaStatus status = playerObj.GetComponent<ToxicMiasmaStatus>();
        if (status != null)
        {
            status.ForceClear();
            Destroy(status);
        }
    }

    public static float GetIncomingDamageMultiplier(GameObject playerObj)
    {
        if (activeMiasmaStatusInstances <= 0 || playerObj == null) return 1.0f;
        ToxicMiasmaStatus status = playerObj.GetComponent<ToxicMiasmaStatus>();
        return (status != null && status.IsActive) ? IncomingDamageMultiplierValue : 1.0f;
    }

    public static float GetDashCooldownMultiplier(GameObject playerObj)
    {
        if (activeMiasmaStatusInstances <= 0 || playerObj == null) return 1.0f;
        ToxicMiasmaStatus status = playerObj.GetComponent<ToxicMiasmaStatus>();
        return (status != null && status.IsActive) ? DashCooldownMultiplierValue : 1.0f;
    }

    // =========================================================================
    // CICLO DE VIDA
    // =========================================================================

    private void Awake()
    {
        activeMiasmaStatusInstances++;
        CachePlayerComponents();
        EnsureBodyVFX();
    }

    private void CachePlayerComponents()
    {
        if (playerHealth == null) playerHealth = GetComponent<PlayerHealth>() ?? GetComponentInParent<PlayerHealth>();
        if (playerM == null) playerM = GetComponent<PlayerM>() ?? GetComponentInParent<PlayerM>();
        if (playerDebuffs == null) playerDebuffs = GetComponent<PlayerDebuffs>() ?? GetComponentInParent<PlayerDebuffs>();
    }

    private void OnEnterSmokeZone()
    {
        CachePlayerComponents();
        activeZonesCount++;
        lingerTimer = LingerDurationAfterExit;
        ApplySlowIfNeeded();
        if (bodyVfxPs != null && !bodyVfxPs.isPlaying) bodyVfxPs.Play();
    }

    private void OnExitSmokeZone()
    {
        activeZonesCount = Mathf.Max(0, activeZonesCount - 1);
        if (activeZonesCount == 0)
        {
            lingerTimer = Mathf.Max(lingerTimer, LingerDurationAfterExit);
        }
    }

    private void ApplySlowIfNeeded()
    {
        if (slowApplied) return;
        slowApplied = true;

        float effSlow = SlowPercentValue;
        if (EquipmentManager.Instance != null && EquipmentManager.Instance.HasSlowResistance)
        {
            effSlow *= 0.70f;
        }

        if (playerM != null)
        {
            playerM.debuffSpeedMultiplier = Mathf.Min(playerM.debuffSpeedMultiplier, 1f - effSlow);
        }
    }

    private void RemoveSlowIfNeeded()
    {
        if (!slowApplied) return;
        slowApplied = false;

        // Só restaura se o jogador não estiver atualmente sob PoisonedStatus (que também controla debuffSpeedMultiplier)
        if (playerM != null && GetComponent<PoisonedStatus>() == null)
        {
            playerM.debuffSpeedMultiplier = 1.0f;
        }
    }

    public void ForceClear()
    {
        activeZonesCount = 0;
        lingerTimer = 0f;
        visualIntensity = 0f;
        RemoveSlowIfNeeded();
        if (bodyVfxObj != null)
        {
            Destroy(bodyVfxObj);
            bodyVfxObj = null;
            bodyVfxPs = null;
        }
    }

    private void Update()
    {
        if (playerHealth != null && playerHealth.isDead)
        {
            ForceClear();
            Destroy(this);
            return;
        }

        if (activeZonesCount > 0)
        {
            lingerTimer = LingerDurationAfterExit;
            visualIntensity = Mathf.MoveTowards(visualIntensity, 1.0f, Time.deltaTime * 4.5f);

            // Aplica DoT leve apenas enquanto o player insistir em ficar dentro da fumaça
            dotTimer += Time.deltaTime;
            if (dotTimer >= 1.0f)
            {
                dotTimer = 0f;
                if (playerHealth != null && !playerHealth.isDead)
                {
                    int dmg = DotDamagePerSecond;
                    if (EquipmentManager.Instance != null && EquipmentManager.Instance.HasAcidPoisonResist)
                    {
                        dmg = Mathf.Max(1, Mathf.RoundToInt(dmg * 0.6f));
                    }
                    // Passa o próprio GameObject com ToxicSmokeZone marker? Não — passamos null (ou marker) para NÃO acionar Perfect Dash!
                    playerHealth.TakeDamage(dmg, null);
                }
            }
        }
        else if (lingerTimer > 0f)
        {
            lingerTimer -= Time.deltaTime;
            dotTimer = 0f;
            float targetVis = Mathf.Clamp01(lingerTimer / LingerDurationAfterExit) * 0.65f;
            visualIntensity = Mathf.MoveTowards(visualIntensity, targetVis, Time.deltaTime * 3.0f);

            if (lingerTimer <= 0f)
            {
                RemoveSlowIfNeeded();
                if (bodyVfxPs != null) bodyVfxPs.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
        }
        else
        {
            visualIntensity = Mathf.MoveTowards(visualIntensity, 0f, Time.deltaTime * 4.0f);
            if (visualIntensity <= 0.005f)
            {
                ForceClear();
                Destroy(this);
            }
        }
    }

    private void OnDestroy()
    {
        activeMiasmaStatusInstances = Mathf.Max(0, activeMiasmaStatusInstances - 1);
        ForceClear();
    }

    // =========================================================================
    // VFX CORPORAL AO REDOR DO PLAYER
    // =========================================================================

    private void EnsureBodyVFX()
    {
        if (bodyVfxObj != null) return;

        bodyVfxObj = new GameObject("VFX_PlayerToxicMiasma");
        bodyVfxObj.transform.SetParent(transform, false);
        bodyVfxObj.transform.localPosition = new Vector3(0f, 1.05f, 0f);

        bodyVfxPs = bodyVfxObj.AddComponent<ParticleSystem>();
        var main = bodyVfxPs.main;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 0.95f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.35f, 0.85f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.45f, 0.85f);
        main.startColor = new ParticleSystem.MinMaxGradient(
            new Color(0.22f, 0.98f, 0.36f, 0.45f),
            new Color(0.58f, 0.20f, 0.85f, 0.40f));
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 36;

        var emission = bodyVfxPs.emission;
        emission.rateOverTime = 16f;

        var shape = bodyVfxPs.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.55f;

        var vel = bodyVfxPs.velocityOverLifetime;
        vel.enabled = true;
        vel.y = new ParticleSystem.MinMaxCurve(0.4f, 0.9f);

        var colLife = bodyVfxPs.colorOverLifetime;
        colLife.enabled = true;
        Gradient g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(new Color(0.32f, 1f, 0.42f), 0f), new GradientColorKey(new Color(0.48f, 0.16f, 0.72f), 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.55f, 0.25f), new GradientAlphaKey(0f, 1f) });
        colLife.color = new ParticleSystem.MinMaxGradient(g);

        var sizeLife = bodyVfxPs.sizeOverLifetime;
        sizeLife.enabled = true;
        AnimationCurve sc = new AnimationCurve(new Keyframe(0f, 0.5f), new Keyframe(0.5f, 1.15f), new Keyframe(1f, 1.45f));
        sizeLife.size = new ParticleSystem.MinMaxCurve(1f, sc);

        var rend = bodyVfxObj.GetComponent<ParticleSystemRenderer>();
        rend.renderMode = ParticleSystemRenderMode.Billboard;
        rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        rend.receiveShadows = false;
        rend.material = ToxicSmokeZone.GetSharedSmokeParticleMaterial();
    }

    // =========================================================================
    // VINHETA TÓXICA E INDICADOR DE DEBUFF NA TELA
    // =========================================================================

    private static void EnsureVignetteTexture()
    {
        if (vignetteTexture != null) return;
        const int size = 128;
        vignetteTexture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        vignetteTexture.wrapMode = TextureWrapMode.Clamp;

        Color[] pixels = new Color[size * size];
        float half = (size - 1) * 0.5f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float nx = (x - half) / half;
                float ny = (y - half) / half;
                float dist = Mathf.Sqrt(nx * nx + ny * ny);
                // Centro 100% limpo, bordas com névoa esmeralda/roxa suave
                float edge = Mathf.Clamp01((dist - 0.58f) / 0.62f);
                edge = edge * edge;
                Color c = Color.Lerp(new Color(0.14f, 0.85f, 0.28f, edge), new Color(0.45f, 0.12f, 0.68f, edge), Mathf.Clamp01((dist - 0.85f) * 1.4f));
                pixels[y * size + x] = c;
            }
        }
        vignetteTexture.SetPixels(pixels);
        vignetteTexture.Apply();
    }

    private void OnGUI()
    {
        if (visualIntensity <= 0.01f) return;
        EnsureVignetteTexture();

        float pulse = 0.82f + 0.18f * Mathf.Sin(Time.time * 5.2f);
        float alpha = Mathf.Clamp01(visualIntensity * 0.62f * pulse);

        Color prev = GUI.color;
        GUI.color = new Color(1f, 1f, 1f, alpha);
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), vignetteTexture, ScaleMode.StretchToFill);

        // Badge discreto no topo-centro informando o debuff ativo
        if (badgeStyle == null)
        {
            badgeStyle = new GUIStyle(GUI.skin.box)
            {
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
        }
        badgeStyle.normal.textColor = new Color(0.45f, 1f, 0.52f, Mathf.Clamp01(visualIntensity));

        GUI.color = new Color(0.08f, 0.18f, 0.10f, Mathf.Clamp01(visualIntensity * 0.82f));
        float w = 310f;
        float h = 28f;
        Rect r = new Rect((Screen.width - w) * 0.5f, 78f, w, h);
        string label;
        if (activeZonesCount > 0)
        {
            label = "MIASMA TÓXICO  |  +25% Dano  •  Dash Lento";
        }
        else
        {
            int tenths = Mathf.Max(0, Mathf.RoundToInt(lingerTimer * 10f));
            if (tenths != lastDisplayedLingerTenths)
            {
                lastDisplayedLingerTenths = tenths;
                cachedResidualLabel = $"MIASMA RESIDUAL ({tenths * 0.1f:F1}s)  |  +25% Dano";
            }
            label = cachedResidualLabel;
        }
        GUI.Box(r, label, badgeStyle);

        GUI.color = prev;
    }
}
