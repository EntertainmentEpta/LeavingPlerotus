using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Habilidade Ultimate do EXO-MORPH (Canhão de Convergência).
/// Congela o jogador no lugar durante toda a sequência: 2,0s de carregamento dramático com sucção de filamentos,
/// anel de ancoragem no chão, trilhos de mira e implosão -> 4,0s de feixe perfurante contínuo volumétrico
/// em múltiplas camadas com ticks de dano contínuos, tripla hélice, raios elétricos e ondas de choque.
/// </summary>
public class Ultimate_ExoMorph : MonoBehaviour
{
    private const int BeamSegments = 32;
    private const int RingSegments = 36;
    private const int ShockwaveRingCount = 6;
    private const int SuctionFilamentCount = 18;

    [Header("Tempos da Sequência")]
    [Tooltip("Tempo (em segundos) que os 4 braços levam para convergir, drenar energia e implodir antes do disparo.")]
    public float convergeChargeDuration = 2.0f;

    [Tooltip("Tempo (em segundos) que o feixe contínuo de energia permanece ativo atravessando o campo.")]
    public float beamActiveDuration = 4.0f;

    [Tooltip("Tempo (em segundos) para os braços se separarem e retornarem à pose normal após o disparo.")]
    public float recoveryDuration = 0.35f;

    [Header("Combate e Feixe Contínuo")]
    [Tooltip("Dano base por tick do feixe contínuo (com 0,20s/tick em 4s = 20 ticks -> 440 de dano total máximo; alta recompensa pelo risco).")]
    public int damagePerTick = 22;

    [Tooltip("Intervalo (em segundos) entre cada tick de dano contínuo durante os 4 segundos do feixe.")]
    public float beamTickInterval = 0.20f;

    [Tooltip("Multiplicador extra quando a Ultimate é disparada com o EXO-MORPH na Zona de Sobrepressão (60%-99%).")]
    public float overpressureBeamBonus = 1.15f;

    [Tooltip("Alcance máximo (metros) do feixe de energia em linha reta.")]
    public float beamRange = 16.0f;

    [Tooltip("Largura (metros) da área de dano perfurante do feixe.")]
    public float beamWidth = 1.05f;

    [Tooltip("Altura (metros) da área de detecção vertical do feixe.")]
    public float beamHeight = 1.7f;

    [Tooltip("Empurrão contínuo suave aplicado em inimigos comuns a cada tick do feixe.")]
    public float beamKnockbackPerTick = 1.8f;

    [Header("Visual do Feixe (Canhão de Convergência)")]
    [Tooltip("Cor do halo volumétrico externo do feixe (azul-violeta translúcido).")]
    public Color outerAuraColor = new Color(0.32f, 0.36f, 1.00f, 0.58f);

    [Tooltip("Cor da bainha volumétrica ciano elétrica do feixe.")]
    public Color outerBeamColor = new Color(0.08f, 0.92f, 1.00f, 0.90f);

    [Tooltip("Cor do núcleo central incandescente do feixe.")]
    public Color coreBeamColor = new Color(0.98f, 1.00f, 1.00f, 1.00f);

    [Tooltip("Cor da hélice dourado-âmbar do feixe.")]
    public Color spiralArcColor = new Color(1.00f, 0.72f, 0.16f, 0.96f);

    [Tooltip("Cor da terceira hélice violeta-plasma do feixe.")]
    public Color violetHelixColor = new Color(0.66f, 0.28f, 1.00f, 0.92f);

    [Tooltip("Cor dos arcos elétricos de alta voltagem ao longo do feixe.")]
    public Color lightningColor = new Color(0.62f, 0.98f, 1.00f, 0.96f);

    [Tooltip("Largura visual do halo externo do feixe.")]
    public float outerAuraWidth = 1.38f;

    [Tooltip("Largura visual da camada principal ciano do feixe.")]
    public float outerBeamWidth = 0.70f;

    [Tooltip("Largura visual do núcleo central incandescente.")]
    public float coreBeamWidth = 0.28f;

    [Tooltip("Largura visual das hélices energéticas.")]
    public float spiralArcWidth = 0.095f;

    [Header("Áudio (Crystal Watcher SFX)")]
    [Tooltip("Som de carregamento da Ultimate (CrystalWatcher/charging.mp3).")]
    public AudioClip chargeSfx;

    [Tooltip("Som do disparo/feixe contínuo (CrystalWatcher/attackLoop.mp3).")]
    public AudioClip beamSfx;

    [Tooltip("Som de impacto nos inimigos (CrystalWatcher/damageHit.mp3).")]
    public AudioClip impactSfx;

    [Range(0f, 1.2f)] public float chargeSfxVolume = 0.88f;
    [Range(0f, 1.2f)] public float beamSfxVolume = 0.92f;
    [Range(0f, 1.2f)] public float impactSfxVolume = 0.65f;

    private bool isUltActive = false;
    private AudioSource ultAudioSource;
    private PlayerUltimate playerUltimate;
    private Player_WeaponManager weaponManager;
    private PlayerAttributesOffensive playerAttributes;
    private PlayerHealth playerHealth;
    private Tier4EffectManager tier4Manager;
    private Rigidbody playerRb;
    private Animator playerAnimator;

    // Instâncias ativas durante a Ultimate (limpas em OnDisable se interrompida)
    private GameObject activeChargeRoot;
    private GameObject activeBeamRoot;
    private ExoMorphWeapon activeExoWeapon;
    private readonly List<GameObject> activeImpactBursts = new List<GameObject>();

    // Cache estático de materiais URP aditivos/translúcidos (zero Material leaks por uso)
    private static Material s_AdditiveLineMat;
    private static Material s_AdditiveMeshMat;
    private static Material s_SoftShellMat;

    private void Awake()
    {
        CacheComponents();
    }

    private void OnDisable()
    {
        if (!isUltActive) return;

        StopAllCoroutines();
        CleanupAllActiveVfx();
        StopUltAudio();

        if (activeExoWeapon != null)
        {
            activeExoWeapon.SetExternalControl(false);
            activeExoWeapon = null;
        }

        isUltActive = false;
        if (playerUltimate != null)
        {
            playerUltimate.EndUltimateSequence();
        }
    }

    private void CleanupAllActiveVfx()
    {
        if (activeChargeRoot != null)
        {
            Destroy(activeChargeRoot);
            activeChargeRoot = null;
        }
        if (activeBeamRoot != null)
        {
            Destroy(activeBeamRoot);
            activeBeamRoot = null;
        }
        for (int i = 0; i < activeImpactBursts.Count; i++)
        {
            if (activeImpactBursts[i] != null) Destroy(activeImpactBursts[i]);
        }
        activeImpactBursts.Clear();
    }

    private void CacheComponents()
    {
        if (playerUltimate == null)
            playerUltimate = GetComponent<PlayerUltimate>() ?? GetComponentInParent<PlayerUltimate>();
        if (weaponManager == null)
            weaponManager = GetComponent<Player_WeaponManager>() ?? GetComponentInChildren<Player_WeaponManager>();
        if (playerAttributes == null)
            playerAttributes = GetComponent<PlayerAttributesOffensive>() ?? GetComponentInChildren<PlayerAttributesOffensive>();
        if (playerHealth == null)
            playerHealth = GetComponent<PlayerHealth>() ?? GetComponentInChildren<PlayerHealth>();
        if (tier4Manager == null)
            tier4Manager = GetComponent<Tier4EffectManager>() ?? GetComponentInChildren<Tier4EffectManager>();
        if (playerRb == null)
            playerRb = GetComponent<Rigidbody>();
        if (playerAnimator == null)
            playerAnimator = (weaponManager != null && weaponManager.playerAnimator != null)
                ? weaponManager.playerAnimator
                : GetComponentInChildren<Animator>();
    }

    public void ExecuteUltimate()
    {
        if (isUltActive) return;

        CacheComponents();
        StartCoroutine(ConvergenceBeamRoutine());
    }

    private IEnumerator ConvergenceBeamRoutine()
    {
        isUltActive = true;

        ExoMorphWeapon exoWeapon = null;
        if (weaponManager != null && weaponManager.currentWeapon != null)
        {
            exoWeapon = weaponManager.currentWeapon.GetComponent<ExoMorphWeapon>();
        }
        if (exoWeapon == null)
        {
            exoWeapon = GetComponentInChildren<ExoMorphWeapon>();
        }

        activeExoWeapon = exoWeapon;
        ResolveAudioClips(exoWeapon);
        EnsureUltAudioSource();

        // Consome o calor acumulado (limpando até Superaquecimento) e concede +15% de dano se disparada em Sobrepressão
        bool firedInOverpressure = exoWeapon != null && exoWeapon.ConsumeHeatForUltimate();
        float ultPressureMult = firedInOverpressure ? overpressureBeamBonus : 1f;

        // Congela o jogador no lugar (zera velocidade + para animação de corrida)
        Vector3 frozenWorldPos = transform.position;
        FreezePlayerInPlace(frozenWorldPos);

        if (exoWeapon != null)
        {
            exoWeapon.SetExternalControl(true);
            exoWeapon.OrientPlayerTowardsAim();
        }

        // Inicia som de carregamento do Crystal Watcher em loop suave nos 2s com rampa crescente de pitch
        StartChargeAudio();

        // ====================================================================
        // FASE 1 (2,0s): Convergência + Ancoragem no Chão + Sucção + Implosão
        // ====================================================================
        activeChargeRoot = CreateChargeVisualRig(
            out Transform coreOrb,
            out Transform innerPlasma,
            out Transform outerShell,
            out LineRenderer anchorFloorRing,
            out LineRenderer ringA,
            out LineRenderer ringB,
            out LineRenderer ringC,
            out LineRenderer ringD,
            out LineRenderer telegraphCenter,
            out LineRenderer telegraphLeft,
            out LineRenderer telegraphRight,
            out LineRenderer[] siphonLines,
            out LineRenderer[] suctionFilaments,
            out Vector3[] suctionDirs);

        float elapsed = 0f;
        while (elapsed < convergeChargeDuration)
        {
            if (playerHealth != null && playerHealth.isDead)
            {
                AbortUltimateOnDeath(exoWeapon);
                yield break;
            }

            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / convergeChargeDuration);
            float easeOut = 1f - Mathf.Pow(1f - t, 3f);

            FreezePlayerInPlace(frozenWorldPos);

            // Permite escolher a mira durante o carregamento (0% -> 82%) e trava a direção antes da implosão final
            if (t < 0.82f)
            {
                RotateSlowlyTowardsAim(140f, Time.deltaTime);
            }

            if (exoWeapon != null)
            {
                float chargeVib = t > 0.35f ? Mathf.Sin(Time.time * 68f) * 0.035f * (t - 0.35f) : 0f;
                float implosionPull = t > 0.85f ? -0.15f * ((t - 0.85f) / 0.15f) : 0f;
                exoWeapon.SetArmsConvergencePose(Mathf.Lerp(0.18f, 1.04f, easeOut) + chargeVib + implosionPull, easeOut);
            }

            Vector3 aimFwd = GetFlatForward();
            Vector3 tipPos = GetBeamOrigin(exoWeapon, aimFwd);

            if (ultAudioSource != null && ultAudioSource.isPlaying)
            {
                ultAudioSource.pitch = Mathf.Lerp(0.86f, 1.32f, t);
            }

            UpdateChargeVisualFrame(
                exoWeapon,
                coreOrb,
                innerPlasma,
                outerShell,
                anchorFloorRing,
                ringA,
                ringB,
                ringC,
                ringD,
                telegraphCenter,
                telegraphLeft,
                telegraphRight,
                siphonLines,
                suctionFilaments,
                suctionDirs,
                tipPos,
                aimFwd,
                t);

            yield return null;
        }

        if (activeChargeRoot != null)
        {
            Destroy(activeChargeRoot);
            activeChargeRoot = null;
        }

        // ====================================================================
        // FASE 2 (4,0s): Disparo Contínuo Volumétrico + Ticks de Dano + Rumble
        // ====================================================================
        activeBeamRoot = CreateBeamVisualRoot(
            out Transform muzzleCore,
            out Transform muzzleHalo,
            out Transform coreCylinder,
            out Transform innerTube,
            out Transform endCapOrb,
            out LineRenderer anchorFloorBeamRing,
            out LineRenderer groundScorchLine,
            out LineRenderer auraLine,
            out LineRenderer glowLine,
            out LineRenderer coreLine,
            out LineRenderer spiralLineA,
            out LineRenderer spiralLineB,
            out LineRenderer spiralLineC,
            out LineRenderer lightningA,
            out LineRenderer lightningB,
            out LineRenderer[] shockwaveRings);

        StartBeamAudio();
        CameraShakeFeedback.TriggerShake(0.42f, 0.28f, 34f);

        // A partir do disparo, POSIÇÃO e DIREÇÃO ficam 100% travadas pela potência do canhão!
        Quaternion lockedBeamRotation = transform.rotation;
        Vector3 lockedForward = GetFlatForward();

        float fireElapsed = 0f;
        float nextDamageTickTime = 0f;
        float nextRumbleShakeTime = 0.45f;
        float nextImpactSfxTime = 0f;
        int tickIndex = 0;

        while (fireElapsed < beamActiveDuration)
        {
            if (playerHealth != null && playerHealth.isDead)
            {
                AbortUltimateOnDeath(exoWeapon);
                yield break;
            }

            float dt = Time.deltaTime;
            fireElapsed += dt;
            float progress = Mathf.Clamp01(fireElapsed / beamActiveDuration);

            // Mantém pés e direção 100% travados (player parado, sem girar e frágil)
            FreezePlayerInPlace(frozenWorldPos);
            transform.rotation = lockedBeamRotation;

            // Coice hidráulico contínuo + vibração de alta potência nos 4 braços
            if (exoWeapon != null)
            {
                float initialKick = progress < 0.08f ? Mathf.Lerp(0.54f, 0.78f, progress / 0.08f) : 0.78f;
                float vib = Mathf.Sin(Time.time * 74f) * 0.032f * (1f - progress * 0.35f);
                exoWeapon.SetArmsConvergencePose(initialKick + vib, 1f - progress * 0.08f);
            }

            Vector3 forward = lockedForward;
            Vector3 currentOrigin = GetBeamOrigin(exoWeapon, forward);

            // Ticks contínuos de dano perfurante a cada 0,20s
            if (fireElapsed >= nextDamageTickTime)
            {
                nextDamageTickTime = fireElapsed + Mathf.Max(0.08f, beamTickInterval);
                tickIndex++;

                List<Vector3> hitPoints = ApplyPiercingBeamTickDamage(currentOrigin, forward, exoWeapon, ultPressureMult);
                if (hitPoints.Count > 0)
                {
                    if (Time.time >= nextImpactSfxTime)
                    {
                        nextImpactSfxTime = Time.time + 0.32f;
                        PlayImpactSfx();
                    }
                    // Spawna bursts de impacto nos alvos atingidos (alternando para manter 60fps liso)
                    if (tickIndex % 2 == 1)
                    {
                        int maxBursts = Mathf.Min(hitPoints.Count, 4);
                        for (int i = 0; i < maxBursts; i++)
                        {
                            StartCoroutine(SpawnImpactBurstRoutine(hitPoints[i], forward));
                        }
                    }
                }
            }

            // Leve tremor contínuo de câmera enquanto sustenta o canhão
            if (fireElapsed >= nextRumbleShakeTime && progress < 0.88f)
            {
                nextRumbleShakeTime = fireElapsed + 0.38f;
                CameraShakeFeedback.TriggerShake(0.36f, 0.085f, 26f);
            }

            // Fade suave do volume no final dos 4 segundos
            if (ultAudioSource != null && ultAudioSource.isPlaying)
            {
                float volFade = progress > 0.86f ? Mathf.Clamp01(1f - (progress - 0.86f) / 0.14f) : 1f;
                ultAudioSource.volume = Mathf.Clamp01(beamSfxVolume * GlobalAudioManager.SFXVolumeMultiplier) * volFade;
            }

            UpdateBeamVisualFrame(
                muzzleCore,
                muzzleHalo,
                coreCylinder,
                innerTube,
                endCapOrb,
                anchorFloorBeamRing,
                groundScorchLine,
                auraLine,
                glowLine,
                coreLine,
                spiralLineA,
                spiralLineB,
                spiralLineC,
                lightningA,
                lightningB,
                shockwaveRings,
                currentOrigin,
                forward,
                progress);

            yield return null;
        }

        if (activeBeamRoot != null)
        {
            Destroy(activeBeamRoot);
            activeBeamRoot = null;
        }
        StopUltAudio();

        // ====================================================================
        // FASE 3: Sobrecarga Térmica (Superaquecimento obrigatório) + Liberação
        // ====================================================================
        if (exoWeapon != null)
        {
            exoWeapon.SetExternalControl(false);
            exoWeapon.ForceOverheatAfterUltimate();
        }
        activeExoWeapon = null;

        float recElapsed = 0f;
        while (recElapsed < recoveryDuration)
        {
            if (playerHealth != null && playerHealth.isDead)
            {
                AbortUltimateOnDeath(null);
                yield break;
            }
            recElapsed += Time.deltaTime;
            FreezePlayerInPlace(frozenWorldPos);
            transform.rotation = lockedBeamRotation;
            yield return null;
        }

        isUltActive = false;
        if (playerUltimate != null)
        {
            playerUltimate.EndUltimateSequence();
        }
    }

    private void AbortUltimateOnDeath(ExoMorphWeapon exoWeapon)
    {
        CleanupAllActiveVfx();
        StopUltAudio();
        if (exoWeapon != null)
        {
            exoWeapon.SetExternalControl(false);
        }
        activeExoWeapon = null;
        isUltActive = false;
        if (playerUltimate != null)
        {
            playerUltimate.EndUltimateSequence();
        }
    }

    private void FreezePlayerInPlace(Vector3 lockedWorldPos)
    {
        // Zera velocidade horizontal e segura posição XZ para o jogador não deslizar nem 1cm durante toda a Ultimate
        Vector3 pos = transform.position;
        pos.x = lockedWorldPos.x;
        pos.z = lockedWorldPos.z;
        transform.position = pos;

        if (playerRb != null && !playerRb.isKinematic)
        {
            playerRb.linearVelocity = new Vector3(0f, Mathf.Min(0f, playerRb.linearVelocity.y), 0f);
            playerRb.angularVelocity = Vector3.zero;
        }

        if (playerAnimator != null && playerAnimator.isActiveAndEnabled)
        {
            foreach (AnimatorControllerParameter p in playerAnimator.parameters)
            {
                if (p.type == AnimatorControllerParameterType.Float &&
                    (p.name == "Speed" || p.name == "speed" || p.name == "MoveSpeed"))
                {
                    playerAnimator.SetFloat(p.name, 0f);
                }
                else if (p.type == AnimatorControllerParameterType.Bool &&
                    (p.name == "IsMoving" || p.name == "isRunning" || p.name == "Walking"))
                {
                    playerAnimator.SetBool(p.name, false);
                }
            }
        }
    }

    private void RotateSlowlyTowardsAim(float maxDegPerSec, float dt)
    {
        if (!AimSettings.IsMouseAim) return;
        Camera cam = Camera.main;
        if (cam == null) return;

        Ray ray = cam.ScreenPointToRay(Input.mousePosition);
        Plane groundPlane = new Plane(Vector3.up, new Vector3(0f, transform.position.y + 0.9f, 0f));
        if (!groundPlane.Raycast(ray, out float enter)) return;

        Vector3 dir = ray.GetPoint(enter) - transform.position;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.04f) return;

        Quaternion targetRot = Quaternion.LookRotation(dir.normalized, Vector3.up);
        transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRot, maxDegPerSec * dt);
    }

    // ========================================================================
    // Áudio (Crystal Watcher SFX)
    // ========================================================================

    private void ResolveAudioClips(ExoMorphWeapon exoWeapon)
    {
        if (exoWeapon != null)
        {
            if (chargeSfx == null) chargeSfx = exoWeapon.ultChargeSfx;
            if (beamSfx == null) beamSfx = exoWeapon.ultBeamSfx;
            if (impactSfx == null) impactSfx = exoWeapon.ultImpactSfx;
        }

#if UNITY_EDITOR
        if (chargeSfx == null)
            chargeSfx = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/_Project/Audio/SoundFX/CrystalWatcher/charging.mp3");
        if (beamSfx == null)
            beamSfx = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/_Project/Audio/SoundFX/CrystalWatcher/attackLoop.mp3");
        if (impactSfx == null)
            impactSfx = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/_Project/Audio/SoundFX/CrystalWatcher/damageHit.mp3");
#endif
    }

    private void EnsureUltAudioSource()
    {
        if (ultAudioSource == null)
        {
            ultAudioSource = gameObject.AddComponent<AudioSource>();
            ultAudioSource.playOnAwake = false;
            ultAudioSource.spatialBlend = 0f;
            ultAudioSource.loop = false;
        }

        if (GlobalAudioManager.Instance != null && GlobalAudioManager.Instance.sfxGroup != null)
        {
            ultAudioSource.outputAudioMixerGroup = GlobalAudioManager.Instance.sfxGroup;
        }
    }

    private void StartChargeAudio()
    {
        if (ultAudioSource == null || chargeSfx == null) return;

        float vol = Mathf.Clamp01(chargeSfxVolume * GlobalAudioManager.SFXVolumeMultiplier);
        if (vol <= 0.001f) return;

        ultAudioSource.Stop();
        ultAudioSource.clip = chargeSfx;
        ultAudioSource.loop = true; // Garante continuidade durante todos os 2,0s de carga
        ultAudioSource.pitch = 0.86f;
        ultAudioSource.volume = vol;
        ultAudioSource.Play();
    }

    private void StartBeamAudio()
    {
        if (ultAudioSource == null) return;

        ultAudioSource.Stop();
        if (beamSfx == null) return;

        float vol = Mathf.Clamp01(beamSfxVolume * GlobalAudioManager.SFXVolumeMultiplier);
        if (vol <= 0.001f) return;

        ultAudioSource.clip = beamSfx;
        ultAudioSource.loop = true;
        ultAudioSource.pitch = 1.04f;
        ultAudioSource.volume = vol;
        ultAudioSource.Play();
    }

    private void PlayImpactSfx()
    {
        if (ultAudioSource == null || impactSfx == null) return;
        float impVol = Mathf.Clamp01(impactSfxVolume * GlobalAudioManager.SFXVolumeMultiplier);
        if (impVol > 0.001f)
        {
            ultAudioSource.PlayOneShot(impactSfx, impVol);
        }
    }

    private void StopUltAudio()
    {
        if (ultAudioSource != null && ultAudioSource.isPlaying)
        {
            ultAudioSource.Stop();
        }
    }

    private Vector3 GetFlatForward()
    {
        Vector3 forward = transform.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.001f) forward = Vector3.forward;
        return forward.normalized;
    }

    private Vector3 GetBeamOrigin(ExoMorphWeapon exoWeapon, Vector3 forward)
    {
        if (exoWeapon != null)
        {
            return exoWeapon.GetConvergenceTipWorldPosition();
        }
        return transform.position + Vector3.up * 1.05f + forward.normalized * 1.8f;
    }

    // ========================================================================
    // Dano Perfurante Contínuo em Linha Reta (Ticks a cada 0,20s)
    // ========================================================================

    private List<Vector3> ApplyPiercingBeamTickDamage(Vector3 origin, Vector3 forward, ExoMorphWeapon exoWeapon, float pressureBonusMult)
    {
        List<Vector3> impactPoints = new List<Vector3>();
        Vector3 boxCenter = origin + forward * (beamRange * 0.5f);
        Vector3 halfExtents = new Vector3(beamWidth * 0.5f, beamHeight * 0.5f, beamRange * 0.5f);
        Quaternion orientation = Quaternion.LookRotation(forward, Vector3.up);

        Collider[] hits = Physics.OverlapBox(boxCenter, halfExtents, orientation, ~0, QueryTriggerInteraction.Collide);
        HashSet<GameObject> hitTargets = new HashSet<GameObject>();

        foreach (Collider col in hits)
        {
            if (col == null || col.transform.IsChildOf(transform)) continue;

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

            Vector3 impactPos = col.bounds.center;
            impactPos.y = Mathf.Clamp(impactPos.y, origin.y - 0.5f, origin.y + 0.6f);
            impactPoints.Add(impactPos);

            float markMult = exoWeapon != null ? exoWeapon.GetThermalMarkDamageMultiplier(targetGO) : 1f;
            int finalDamage = CalculateTickDamage(pressureBonusMult * markMult, out bool isCritical);

            if (enemy != null)
            {
                enemy.TakeDamage(finalDamage, isCritical);
                NotifyTier4(enemy.gameObject, finalDamage, isCritical, enemy.CurrentHealth > 0);
            }
            else if (swarm != null)
            {
                swarm.TakeDamage(finalDamage, isCritical);
                NotifyTier4(swarm.gameObject, finalDamage, isCritical, swarm.CurrentHealth > 0);
            }

            if (beamKnockbackPerTick > 0f)
            {
                bool isBossTarget = col.GetComponentInParent<BossController>() != null ||
                                    col.GetComponentInParent<CristalCasulo>() != null;
                float resist = enemy != null ? enemy.knockbackResistance : 0f;
                if (!isBossTarget && resist < 0.99f)
                {
                    Rigidbody enemyRb = col.GetComponent<Rigidbody>() ?? col.GetComponentInParent<Rigidbody>();
                    if (enemyRb != null && !enemyRb.isKinematic)
                    {
                        float force = Mathf.Max(0f, beamKnockbackPerTick * (1f - resist));
                        if (force > 0.01f)
                        {
                            enemyRb.AddForce(forward * force, ForceMode.Impulse);
                        }
                    }
                }
            }
        }

        return impactPoints;
    }

    private int CalculateTickDamage(float extraMultiplier, out bool isCritical)
    {
        float dmg = damagePerTick * Mathf.Max(0.1f, extraMultiplier);
        isCritical = false;

        if (playerAttributes != null)
            dmg *= playerAttributes.baseDamageMultiplier;
        if (playerHealth != null)
            dmg *= playerHealth.damageMultiplier;

        if (playerAttributes != null && Random.Range(0f, 100f) < playerAttributes.critChance)
        {
            dmg *= playerAttributes.critMultiplier;
            isCritical = true;
        }

        return Mathf.Max(1, Mathf.RoundToInt(dmg));
    }

    private void NotifyTier4(GameObject target, int finalDamage, bool isCritical, bool survived)
    {
        if (tier4Manager == null)
        {
            tier4Manager = GetComponent<Tier4EffectManager>()
                        ?? GetComponentInParent<Tier4EffectManager>()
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
    // Fase 1 VFX (2,0s): Ancoragem + Trilhos + 18 Filamentos + 4 Anéis + Implosão
    // ========================================================================

    private GameObject CreateChargeVisualRig(
        out Transform coreOrb,
        out Transform innerPlasma,
        out Transform outerShell,
        out LineRenderer anchorFloorRing,
        out LineRenderer ringA,
        out LineRenderer ringB,
        out LineRenderer ringC,
        out LineRenderer ringD,
        out LineRenderer telegraphCenter,
        out LineRenderer telegraphLeft,
        out LineRenderer telegraphRight,
        out LineRenderer[] siphonLines,
        out LineRenderer[] suctionFilaments,
        out Vector3[] suctionDirs)
    {
        GameObject root = new GameObject("ExoMorph_UltChargeRig");

        coreOrb     = CreateGlowSphere(root.transform, "CoreChargeOrb", GetAdditiveMeshMat(), coreBeamColor);
        innerPlasma = CreateGlowSphere(root.transform, "InnerPlasmaOrb", GetAdditiveMeshMat(), spiralArcColor);
        outerShell  = CreateGlowSphere(root.transform, "OuterChargeShell", GetSoftShellMat(), outerBeamColor);

        anchorFloorRing = CreateRingLine(root.transform, "AnchorFloorRing", outerBeamColor, 0.08f);

        ringA = CreateRingLine(root.transform, "ChargeRingA", outerBeamColor, 0.06f);
        ringB = CreateRingLine(root.transform, "ChargeRingB", spiralArcColor, 0.055f);
        ringC = CreateRingLine(root.transform, "ChargeRingC_Aperture", coreBeamColor, 0.05f);
        ringD = CreateRingLine(root.transform, "ChargeRingD_Outer", violetHelixColor, 0.05f);

        telegraphCenter = CreateSegmentedLine(root.transform, "TelegraphCenter", 2, coreBeamColor);
        telegraphLeft   = CreateSegmentedLine(root.transform, "TelegraphLeftRail", 2, outerBeamColor);
        telegraphRight  = CreateSegmentedLine(root.transform, "TelegraphRightRail", 2, outerBeamColor);

        siphonLines = new LineRenderer[4];
        for (int i = 0; i < 4; i++)
        {
            siphonLines[i] = CreateSegmentedLine(root.transform, $"ArmSiphon_{i}", 8, spiralArcColor);
        }

        suctionFilaments = new LineRenderer[SuctionFilamentCount];
        suctionDirs = new Vector3[SuctionFilamentCount];
        for (int i = 0; i < SuctionFilamentCount; i++)
        {
            float goldenAngle = i * 2.39996f;
            float y = 1f - (i / (float)(SuctionFilamentCount - 1)) * 2f;
            float r = Mathf.Sqrt(Mathf.Max(0.01f, 1f - y * y));
            suctionDirs[i] = new Vector3(Mathf.Cos(goldenAngle) * r, y * 0.72f, Mathf.Sin(goldenAngle) * r).normalized;
            Color fc = (i % 3 == 0) ? spiralArcColor : ((i % 3 == 1) ? outerBeamColor : violetHelixColor);
            suctionFilaments[i] = CreateSegmentedLine(root.transform, $"SuctionFilament_{i}", 2, fc);
            suctionFilaments[i].numCapVertices = 2;
        }

        return root;
    }

    private void UpdateChargeVisualFrame(
        ExoMorphWeapon exoWeapon,
        Transform coreOrb,
        Transform innerPlasma,
        Transform outerShell,
        LineRenderer anchorFloorRing,
        LineRenderer ringA,
        LineRenderer ringB,
        LineRenderer ringC,
        LineRenderer ringD,
        LineRenderer telegraphCenter,
        LineRenderer telegraphLeft,
        LineRenderer telegraphRight,
        LineRenderer[] siphonLines,
        LineRenderer[] suctionFilaments,
        Vector3[] suctionDirs,
        Vector3 tipPos,
        Vector3 forward,
        float t)
    {
        float time = Time.time;
        Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
        Vector3 up = Vector3.up;

        // 0.00..0.85 = acúmulo crescente dramático; 0.85..1.00 = implosão violenta!
        bool inImplosion = t > 0.85f;
        float implosion01 = inImplosion ? Mathf.Clamp01((t - 0.85f) / 0.15f) : 0f;
        float build01 = Mathf.Clamp01(t / 0.85f);

        float pulseFreq = Mathf.Lerp(16f, 72f, build01);
        float pulse = 1f + Mathf.Sin(time * pulseFreq) * Mathf.Lerp(0.08f, 0.24f, build01);

        // Sol de plasma multi-camada na boca do canhão
        if (coreOrb != null)
        {
            coreOrb.position = tipPos;
            float coreSize = inImplosion
                ? Mathf.Lerp(0.46f, 0.14f, implosion01 * implosion01)
                : Mathf.Lerp(0.05f, 0.46f, build01) * pulse;
            coreOrb.localScale = Vector3.one * coreSize;
        }

        if (innerPlasma != null)
        {
            innerPlasma.position = tipPos;
            float innerSize = inImplosion
                ? Mathf.Lerp(0.68f, 0.10f, implosion01)
                : Mathf.Lerp(0.08f, 0.68f, build01) * (1.05f + Mathf.Cos(time * (pulseFreq * 0.8f)) * 0.14f);
            innerPlasma.localScale = Vector3.one * innerSize;
        }

        if (outerShell != null)
        {
            outerShell.position = tipPos;
            float shellSize = inImplosion
                ? Mathf.Lerp(0.95f, 0.08f, Mathf.Pow(implosion01, 0.7f))
                : Mathf.Lerp(0.14f, 0.95f, build01) * (1.06f - Mathf.Sin(time * (pulseFreq * 0.65f)) * 0.14f);
            outerShell.localScale = Vector3.one * shellSize;
        }

        // Anel de ancoragem no chão sob os pés do astronauta congelado
        if (anchorFloorRing != null)
        {
            Vector3 floorPos = transform.position + Vector3.up * 0.08f;
            float floorRad = inImplosion ? Mathf.Lerp(1.25f, 0.85f, implosion01) : Mathf.Lerp(1.75f, 1.25f, build01);
            UpdateFlatFloorRing(anchorFloorRing, floorPos, floorRad, time * Mathf.Lerp(2.5f, 9f, t));
            Color fc = Color.Lerp(outerBeamColor, spiralArcColor, build01 * 0.6f);
            fc.a = Mathf.Lerp(0.35f, 0.95f, t);
            SetLineColor(anchorFloorRing, fc, fc);
            anchorFloorRing.startWidth = anchorFloorRing.endWidth = Mathf.Lerp(0.05f, 0.12f, t);
        }

        // 4 Anéis orbitais acelerando e implodindo
        float radiusA = inImplosion ? Mathf.Lerp(0.40f, 0.06f, implosion01) : Mathf.Lerp(1.90f, 0.40f, build01 * build01);
        float radiusB = inImplosion ? Mathf.Lerp(0.30f, 0.05f, implosion01) : Mathf.Lerp(1.45f, 0.30f, build01);
        float radiusC = inImplosion ? Mathf.Lerp(0.50f, 0.07f, implosion01) : Mathf.Lerp(1.20f, 0.50f, build01);
        float radiusD = inImplosion ? Mathf.Lerp(0.68f, 0.08f, implosion01) : Mathf.Lerp(2.25f, 0.68f, build01);

        float spinBoost = Mathf.Lerp(4.5f, 22f, t);
        UpdateOrientedRing(ringA, tipPos, right, up, forward, radiusA, time * spinBoost, 24f);
        UpdateOrientedRing(ringB, tipPos, right, up, forward, radiusB, -time * (spinBoost * 1.4f), -36f);
        UpdateOrientedRing(ringC, tipPos + forward * Mathf.Lerp(0.85f, 0.04f, t), right, up, forward, radiusC, time * 11f, 0f);
        UpdateOrientedRing(ringD, tipPos + forward * Mathf.Lerp(1.50f, 0.08f, t), right, up, forward, radiusD, -time * 7.5f, 14f);

        Color ringColA = Color.Lerp(outerBeamColor, coreBeamColor, t * 0.75f); ringColA.a = Mathf.Lerp(0.35f, 1f, t);
        Color ringColB = Color.Lerp(spiralArcColor, coreBeamColor, implosion01 * 0.8f); ringColB.a = Mathf.Lerp(0.35f, 1f, t);
        Color ringColC = Color.Lerp(outerAuraColor, coreBeamColor, t); ringColC.a = Mathf.Lerp(0.30f, 1f, t);
        Color ringColD = Color.Lerp(violetHelixColor, outerBeamColor, t * 0.6f); ringColD.a = Mathf.Lerp(0.25f, 0.90f, t);

        SetLineColor(ringA, ringColA, ringColA); ringA.startWidth = ringA.endWidth = Mathf.Lerp(0.035f, 0.095f, build01);
        SetLineColor(ringB, ringColB, ringColB); ringB.startWidth = ringB.endWidth = Mathf.Lerp(0.030f, 0.080f, build01);
        SetLineColor(ringC, ringColC, ringColC); ringC.startWidth = ringC.endWidth = Mathf.Lerp(0.025f, 0.075f, t);
        SetLineColor(ringD, ringColD, ringColD); ringD.startWidth = ringD.endWidth = Mathf.Lerp(0.025f, 0.065f, build01);

        // Trilhos de mira paralelos + linha central que estreitam no momento da implosão
        float halfRail = inImplosion
            ? Mathf.Lerp(beamWidth * 0.5f, 0.05f, implosion01)
            : Mathf.Lerp(beamWidth * 0.95f, beamWidth * 0.5f, build01);
        Vector3 groundStart = new Vector3(tipPos.x, transform.position.y + 0.10f, tipPos.z);
        Vector3 groundEnd = groundStart + forward * beamRange;

        if (telegraphCenter != null)
        {
            telegraphCenter.SetPosition(0, tipPos);
            telegraphCenter.SetPosition(1, tipPos + forward * beamRange);
            float w = inImplosion ? Mathf.Lerp(0.16f, 0.04f, implosion01) : Mathf.Lerp(0.03f, 0.16f, build01);
            telegraphCenter.startWidth = w;
            telegraphCenter.endWidth = w * 0.55f;
            Color tc0 = Color.Lerp(outerBeamColor, coreBeamColor, implosion01); tc0.a = Mathf.Lerp(0.25f, 0.95f, t);
            Color tc1 = outerAuraColor; tc1.a = Mathf.Lerp(0.06f, 0.35f, t);
            SetLineColor(telegraphCenter, tc0, tc1);
        }

        if (telegraphLeft != null && telegraphRight != null)
        {
            telegraphLeft.SetPosition(0, groundStart - right * halfRail);
            telegraphLeft.SetPosition(1, groundEnd - right * halfRail);
            telegraphRight.SetPosition(0, groundStart + right * halfRail);
            telegraphRight.SetPosition(1, groundEnd + right * halfRail);
            float rw = Mathf.Lerp(0.03f, 0.075f, t);
            telegraphLeft.startWidth = telegraphRight.startWidth = rw;
            telegraphLeft.endWidth = telegraphRight.endWidth = rw * 0.6f;
            Color rc0 = Color.Lerp(outerBeamColor, spiralArcColor, build01 * 0.5f); rc0.a = Mathf.Lerp(0.20f, 0.85f, t);
            Color rc1 = rc0; rc1.a *= 0.25f;
            SetLineColor(telegraphLeft, rc0, rc1);
            SetLineColor(telegraphRight, rc0, rc1);
        }

        // 18 filamentos de energia sugados de 3,2m diretamente para o núcleo
        for (int i = 0; i < suctionFilaments.Length; i++)
        {
            LineRenderer sf = suctionFilaments[i];
            if (sf == null) continue;

            float speed = Mathf.Lerp(1.3f, 4.2f, build01);
            float cycle = Mathf.Repeat(t * speed + (i * 0.137f), 1f);
            float headDist = Mathf.Lerp(3.20f, 0.05f, cycle * cycle);
            float tailDist = Mathf.Min(3.55f, headDist + Mathf.Lerp(0.75f, 0.28f, cycle));

            Vector3 dir = Quaternion.AngleAxis(time * 95f + i * 21f, forward) * suctionDirs[i];
            sf.SetPosition(0, tipPos + dir * tailDist);
            sf.SetPosition(1, tipPos + dir * headDist);

            float fw = Mathf.Lerp(0.016f, 0.068f, cycle) * (inImplosion ? (1f - implosion01 * 0.4f) : 1f);
            sf.startWidth = fw * 0.2f;
            sf.endWidth = fw;

            Color cTail = (i % 3 == 0) ? spiralArcColor : ((i % 3 == 1) ? outerBeamColor : violetHelixColor);
            cTail.a = 0f;
            Color cHead = Color.Lerp(cTail, coreBeamColor, 0.65f);
            cHead.a = Mathf.Sin(cycle * Mathf.PI) * Mathf.Lerp(0.55f, 1.0f, t);
            SetLineColor(sf, cTail, cHead);
        }

        // 4 arcos de sifão drenando energia das ponteiras dos 4 braços
        IReadOnlyList<Transform> tips = exoWeapon != null ? exoWeapon.TipTransforms : null;
        for (int i = 0; i < siphonLines.Length; i++)
        {
            LineRenderer lr = siphonLines[i];
            if (lr == null) continue;

            if (tips != null && i < tips.Count && tips[i] != null)
            {
                Vector3 armTip = tips[i].position + tips[i].forward * 0.26f;
                for (int s = 0; s < lr.positionCount; s++)
                {
                    float u = s / (float)(lr.positionCount - 1);
                    Vector3 p = Vector3.Lerp(armTip, tipPos, u);
                    float wave = Mathf.Sin(u * Mathf.PI) * Mathf.Sin(time * 58f + i * 1.7f + u * 9f) * Mathf.Lerp(0.04f, 0.095f, build01);
                    p += (right * Mathf.Cos(i * 1.57f) + up * Mathf.Sin(i * 1.57f)) * wave;
                    lr.SetPosition(s, p);
                }
                lr.startWidth = Mathf.Lerp(0.03f, 0.085f, build01);
                lr.endWidth = Mathf.Lerp(0.05f, 0.13f, build01);
                Color c0 = spiralArcColor; c0.a = Mathf.Lerp(0.5f, 1f, t);
                Color c1 = coreBeamColor; c1.a = Mathf.Lerp(0.65f, 1f, t);
                SetLineColor(lr, c0, c1);
            }
            else
            {
                lr.enabled = false;
            }
        }
    }

    // ========================================================================
    // Fase 2 VFX (4,0s): Feixe Volumétrico 3D + Tripla Hélice + Duplo Raio + 6 Ondas
    // ========================================================================

    private GameObject CreateBeamVisualRoot(
        out Transform muzzleCore,
        out Transform muzzleHalo,
        out Transform coreCylinder,
        out Transform innerTube,
        out Transform endCapOrb,
        out LineRenderer anchorFloorBeamRing,
        out LineRenderer groundScorchLine,
        out LineRenderer auraLine,
        out LineRenderer glowLine,
        out LineRenderer coreLine,
        out LineRenderer spiralLineA,
        out LineRenderer spiralLineB,
        out LineRenderer spiralLineC,
        out LineRenderer lightningA,
        out LineRenderer lightningB,
        out LineRenderer[] shockwaveRings)
    {
        GameObject root = new GameObject("ExoMorph_ConvergenceBeam");

        muzzleCore   = CreateGlowSphere(root.transform, "MuzzleBurstCore", GetAdditiveMeshMat(), coreBeamColor);
        muzzleHalo   = CreateGlowSphere(root.transform, "MuzzleBurstHalo", GetSoftShellMat(), outerBeamColor);
        coreCylinder = CreateGlowCylinder(root.transform, "VolumetricCoreCylinder", GetAdditiveMeshMat(), coreBeamColor);
        innerTube    = CreateGlowCylinder(root.transform, "VolumetricInnerTube", GetSoftShellMat(), outerBeamColor);
        endCapOrb    = CreateGlowSphere(root.transform, "EndCapPlasmaOrb", GetAdditiveMeshMat(), outerBeamColor);

        anchorFloorBeamRing = CreateRingLine(root.transform, "AnchorFloorBeamRing", spiralArcColor, 0.11f);
        groundScorchLine    = CreateSegmentedLine(root.transform, "GroundScorchStreak", 2, outerAuraColor);

        auraLine    = CreateSegmentedLine(root.transform, "OuterAuraBeam", BeamSegments, outerAuraColor);
        glowLine    = CreateSegmentedLine(root.transform, "InnerCyanBeam", BeamSegments, outerBeamColor);
        coreLine    = CreateSegmentedLine(root.transform, "CoreWhiteBeam", BeamSegments, coreBeamColor);
        spiralLineA = CreateSegmentedLine(root.transform, "SpiralHelixA_Amber", BeamSegments, spiralArcColor);
        spiralLineB = CreateSegmentedLine(root.transform, "SpiralHelixB_Cyan", BeamSegments, outerBeamColor);
        spiralLineC = CreateSegmentedLine(root.transform, "SpiralHelixC_Violet", BeamSegments, violetHelixColor);
        lightningA  = CreateSegmentedLine(root.transform, "ElectricCrackleA", BeamSegments, lightningColor);
        lightningB  = CreateSegmentedLine(root.transform, "ElectricCrackleB", BeamSegments, spiralArcColor);

        shockwaveRings = new LineRenderer[ShockwaveRingCount];
        for (int i = 0; i < ShockwaveRingCount; i++)
        {
            Color rc = (i % 3 == 0) ? outerBeamColor : ((i % 3 == 1) ? spiralArcColor : violetHelixColor);
            shockwaveRings[i] = CreateRingLine(root.transform, $"ShockwaveRing_{i}", rc, 0.08f);
        }

        return root;
    }

    private void UpdateBeamVisualFrame(
        Transform muzzleCore,
        Transform muzzleHalo,
        Transform coreCylinder,
        Transform innerTube,
        Transform endCapOrb,
        LineRenderer anchorFloorBeamRing,
        LineRenderer groundScorchLine,
        LineRenderer auraLine,
        LineRenderer glowLine,
        LineRenderer coreLine,
        LineRenderer spiralLineA,
        LineRenderer spiralLineB,
        LineRenderer spiralLineC,
        LineRenderer lightningA,
        LineRenderer lightningB,
        LineRenderer[] shockwaveRings,
        Vector3 origin,
        Vector3 direction,
        float progress01)
    {
        Vector3 endPoint = origin + direction * beamRange;
        Vector3 midPoint = origin + direction * (beamRange * 0.5f);
        Vector3 right = Vector3.Cross(Vector3.up, direction).normalized;
        Vector3 up = Vector3.up;
        float t = Time.time;

        // Curva de potência: explosão inicial nos primeiros 6% -> feixe pleno por 84% -> dissipação suave nos últimos 10%
        float impactBoost = progress01 < 0.06f ? Mathf.Lerp(1.50f, 1.0f, progress01 / 0.06f) : 1.0f;
        float fadeScale = progress01 > 0.88f ? Mathf.Lerp(1f, 0.02f, (progress01 - 0.88f) / 0.12f) : 1f;
        float alphaFade = progress01 > 0.86f ? Mathf.Clamp01(1f - (progress01 - 0.86f) / 0.14f) : 1f;
        float pulse = Mathf.Sin(t * 42f) * 0.11f;
        float breath = Mathf.Sin(t * 14f) * 0.06f;

        Quaternion beamRot = Quaternion.LookRotation(direction, Vector3.up);
        // Cilindros nativos da Unity apontam em +Y -> gira +90° em X para apontar ao longo de +Z (direction)
        Quaternion cylRot = beamRot * Quaternion.Euler(90f, 0f, 0f);

        // Cilindro 3D Volumétrico Central (branco incandescente sólido)
        if (coreCylinder != null)
        {
            coreCylinder.position = midPoint;
            coreCylinder.rotation = cylRot;
            float coreDia = (0.24f + pulse * 0.06f) * fadeScale * impactBoost;
            coreCylinder.localScale = new Vector3(coreDia, beamRange * 0.5f, coreDia);
        }

        // Bainha 3D Volumétrica Ciano (envolve o núcleo com volume real em qualquer ângulo)
        if (innerTube != null)
        {
            innerTube.position = midPoint;
            innerTube.rotation = cylRot;
            float tubeDia = (0.58f + pulse * 0.12f + breath * 0.08f) * fadeScale * impactBoost;
            innerTube.localScale = new Vector3(tubeDia, beamRange * 0.5f, tubeDia);
        }

        // Explosão contínua na boca do canhão
        if (muzzleCore != null)
        {
            muzzleCore.position = origin + direction * 0.12f;
            float mScale = (0.62f + pulse * 0.18f) * fadeScale * impactBoost;
            muzzleCore.localScale = new Vector3(mScale, mScale, mScale * 1.55f);
            muzzleCore.rotation = beamRot;
        }

        if (muzzleHalo != null)
        {
            muzzleHalo.position = origin + direction * 0.16f;
            float hScale = (1.15f + breath * 0.25f) * fadeScale * impactBoost;
            muzzleHalo.localScale = new Vector3(hScale, hScale, hScale * 1.35f);
            muzzleHalo.rotation = beamRot;
        }

        if (endCapOrb != null)
        {
            endCapOrb.position = endPoint;
            float eScale = (0.65f + pulse * 0.20f) * fadeScale;
            endCapOrb.localScale = Vector3.one * eScale;
        }

        // Anel de ancoragem pulsando forte no chão sob o jogador
        if (anchorFloorBeamRing != null)
        {
            Vector3 floorPos = transform.position + Vector3.up * 0.08f;
            UpdateFlatFloorRing(anchorFloorBeamRing, floorPos, (1.35f + breath * 0.15f) * impactBoost, -t * 10f);
            anchorFloorBeamRing.startWidth = anchorFloorBeamRing.endWidth = 0.12f * fadeScale;
            Color afc = Color.Lerp(outerBeamColor, spiralArcColor, 0.5f + 0.5f * Mathf.Sin(t * 16f));
            afc.a = 0.85f * alphaFade;
            SetLineColor(anchorFloorBeamRing, afc, afc);
        }

        // Rastro luminoso refletido no chão sob todo o feixe
        if (groundScorchLine != null)
        {
            Vector3 gStart = new Vector3(origin.x, transform.position.y + 0.09f, origin.z);
            Vector3 gEnd = gStart + direction * beamRange;
            groundScorchLine.SetPosition(0, gStart);
            groundScorchLine.SetPosition(1, gEnd);
            groundScorchLine.startWidth = 0.85f * fadeScale * impactBoost;
            groundScorchLine.endWidth = 0.45f * fadeScale;
            Color gs0 = outerBeamColor; gs0.a = 0.35f * alphaFade;
            Color gs1 = violetHelixColor; gs1.a = 0.08f * alphaFade;
            SetLineColor(groundScorchLine, gs0, gs1);
        }

        for (int i = 0; i < BeamSegments; i++)
        {
            float u = i / (float)(BeamSegments - 1);
            Vector3 p = Vector3.Lerp(origin, endPoint, u);
            float endFade = Mathf.Sin(u * Mathf.PI);

            if (auraLine != null) auraLine.SetPosition(i, p);
            if (glowLine != null) glowLine.SetPosition(i, p);

            if (coreLine != null)
            {
                float jitter = Mathf.Sin(u * 36f - t * 54f) * 0.025f * endFade;
                coreLine.SetPosition(i, p + right * jitter);
            }

            float helixRadius = (0.34f + 0.08f * Mathf.Sin(u * 14f - t * 24f)) * Mathf.Lerp(0.45f, 1f, endFade) * fadeScale * impactBoost;
            float baseAngle = u * 26f - t * 34f;

            if (spiralLineA != null)
            {
                float a = baseAngle;
                spiralLineA.SetPosition(i, p + (right * Mathf.Cos(a) + up * Mathf.Sin(a)) * helixRadius);
            }
            if (spiralLineB != null)
            {
                float a = baseAngle + (Mathf.PI * 2f / 3f);
                spiralLineB.SetPosition(i, p + (right * Mathf.Cos(a) + up * Mathf.Sin(a)) * (helixRadius * 0.92f));
            }
            if (spiralLineC != null)
            {
                float a = baseAngle + (Mathf.PI * 4f / 3f);
                spiralLineC.SetPosition(i, p + (right * Mathf.Cos(a) + up * Mathf.Sin(a)) * (helixRadius * 1.12f));
            }

            if (lightningA != null)
            {
                float seed = Mathf.Floor(t * 30f) * 13.7f + i * 2.9f;
                float jx = (Mathf.PerlinNoise(seed, 0.3f) - 0.5f) * 0.78f * endFade * fadeScale;
                float jy = (Mathf.PerlinNoise(0.7f, seed) - 0.5f) * 0.78f * endFade * fadeScale;
                lightningA.SetPosition(i, p + right * jx + up * jy);
            }

            if (lightningB != null)
            {
                float seed = Mathf.Floor(t * 24f) * 19.3f + i * 3.7f + 7.1f;
                float jx = (Mathf.PerlinNoise(seed, 0.9f) - 0.5f) * 0.92f * endFade * fadeScale;
                float jy = (Mathf.PerlinNoise(0.2f, seed) - 0.5f) * 0.92f * endFade * fadeScale;
                lightningB.SetPosition(i, p + right * jx + up * jy);
            }
        }

        if (auraLine != null)
        {
            auraLine.startWidth = (outerAuraWidth + pulse * 0.35f) * fadeScale * impactBoost;
            auraLine.endWidth = (outerAuraWidth * 0.70f) * fadeScale;
            Color aStart = outerAuraColor; aStart.a *= alphaFade;
            Color aEnd = outerAuraColor; aEnd.a *= alphaFade * 0.30f;
            SetLineColor(auraLine, aStart, aEnd);
        }

        if (glowLine != null)
        {
            glowLine.startWidth = (outerBeamWidth + pulse * 0.22f) * fadeScale * impactBoost;
            glowLine.endWidth = (outerBeamWidth * 0.75f) * fadeScale;
            Color gStart = outerBeamColor; gStart.a *= alphaFade;
            Color gEnd = outerBeamColor; gEnd.a *= alphaFade * 0.55f;
            SetLineColor(glowLine, gStart, gEnd);
        }

        if (coreLine != null)
        {
            coreLine.startWidth = (coreBeamWidth + pulse * 0.09f) * fadeScale * impactBoost;
            coreLine.endWidth = (coreBeamWidth * 0.75f) * fadeScale;
            Color cStart = coreBeamColor; cStart.a *= alphaFade;
            Color cEnd = coreBeamColor; cEnd.a *= alphaFade * 0.85f;
            SetLineColor(coreLine, cStart, cEnd);
        }

        if (spiralLineA != null)
        {
            spiralLineA.startWidth = spiralArcWidth * fadeScale;
            spiralLineA.endWidth = spiralArcWidth * 0.45f * fadeScale;
            Color sCol = spiralArcColor; sCol.a *= alphaFade;
            SetLineColor(spiralLineA, sCol, sCol);
        }
        if (spiralLineB != null)
        {
            spiralLineB.startWidth = spiralArcWidth * 0.90f * fadeScale;
            spiralLineB.endWidth = spiralArcWidth * 0.45f * fadeScale;
            Color sCol = outerBeamColor; sCol.a *= alphaFade;
            SetLineColor(spiralLineB, sCol, sCol);
        }
        if (spiralLineC != null)
        {
            spiralLineC.startWidth = spiralArcWidth * 0.85f * fadeScale;
            spiralLineC.endWidth = spiralArcWidth * 0.40f * fadeScale;
            Color sCol = violetHelixColor; sCol.a *= alphaFade;
            SetLineColor(spiralLineC, sCol, sCol);
        }

        if (lightningA != null)
        {
            lightningA.startWidth = 0.068f * fadeScale;
            lightningA.endWidth = 0.032f * fadeScale;
            Color lCol = lightningColor; lCol.a *= alphaFade;
            SetLineColor(lightningA, lCol, lCol);
        }
        if (lightningB != null)
        {
            lightningB.startWidth = 0.052f * fadeScale;
            lightningB.endWidth = 0.024f * fadeScale;
            Color lCol = spiralArcColor; lCol.a *= alphaFade * 0.85f;
            SetLineColor(lightningB, lCol, lCol);
        }

        // 6 Anéis de onda de choque viajando continuamente ao longo dos 16m durante os 4 segundos
        for (int r = 0; r < shockwaveRings.Length; r++)
        {
            LineRenderer ring = shockwaveRings[r];
            if (ring == null) continue;

            float ringPhase = Mathf.Repeat(t * 2.4f + (r / (float)shockwaveRings.Length), 1f);
            float distAlong = ringPhase * beamRange * 0.96f;
            Vector3 ringCenter = origin + direction * distAlong;
            float ringRadius = Mathf.Lerp(0.42f, 1.18f, ringPhase) * impactBoost;

            UpdateOrientedRing(ring, ringCenter, right, up, direction, ringRadius, t * 7f + r, 0f);
            ring.startWidth = ring.endWidth = Mathf.Lerp(0.115f, 0.025f, ringPhase) * fadeScale;

            Color rc = (r % 3 == 0) ? outerBeamColor : ((r % 3 == 1) ? spiralArcColor : violetHelixColor);
            rc.a = Mathf.Sin(ringPhase * Mathf.PI) * alphaFade * 0.95f;
            SetLineColor(ring, rc, rc);
        }
    }

    private IEnumerator SpawnImpactBurstRoutine(Vector3 worldPos, Vector3 beamDir)
    {
        GameObject burstRoot = new GameObject("ExoMorph_UltImpactBurst");
        activeImpactBursts.Add(burstRoot);

        Transform flashSphere = CreateGlowSphere(burstRoot.transform, "ImpactFlash", GetAdditiveMeshMat(), spiralArcColor);
        LineRenderer shockRing = CreateRingLine(burstRoot.transform, "ImpactRing", outerBeamColor, 0.08f);

        Vector3 right = Vector3.Cross(Vector3.up, beamDir).normalized;
        if (right.sqrMagnitude < 0.001f) right = Vector3.right;
        Vector3 up = Vector3.up;

        float dur = 0.24f;
        float elapsed = 0f;
        while (elapsed < dur)
        {
            elapsed += Time.deltaTime;
            float u = Mathf.Clamp01(elapsed / dur);

            if (flashSphere != null)
            {
                flashSphere.position = worldPos;
                flashSphere.localScale = Vector3.one * Mathf.Lerp(0.55f, 0.02f, u);
            }

            if (shockRing != null)
            {
                float rad = Mathf.Lerp(0.18f, 1.35f, 1f - Mathf.Pow(1f - u, 2f));
                UpdateOrientedRing(shockRing, worldPos, right, up, beamDir, rad, u * 5f, 0f);
                shockRing.startWidth = shockRing.endWidth = Mathf.Lerp(0.10f, 0.01f, u);
                Color rc = Color.Lerp(coreBeamColor, spiralArcColor, u);
                rc.a = 1f - u;
                SetLineColor(shockRing, rc, rc);
            }

            yield return null;
        }

        activeImpactBursts.Remove(burstRoot);
        if (burstRoot != null) Destroy(burstRoot);
    }

    // ========================================================================
    // Helpers de Construção e Cache de Materiais (Zero Leaks)
    // ========================================================================

    private Transform CreateGlowSphere(Transform parent, string sphereName, Material sharedMat, Color tint)
    {
        return CreateGlowPrimitive(PrimitiveType.Sphere, parent, sphereName, sharedMat, tint);
    }

    private Transform CreateGlowCylinder(Transform parent, string cylName, Material sharedMat, Color tint)
    {
        return CreateGlowPrimitive(PrimitiveType.Cylinder, parent, cylName, sharedMat, tint);
    }

    private Transform CreateGlowPrimitive(PrimitiveType type, Transform parent, string objName, Material sharedMat, Color tint)
    {
        GameObject obj = GameObject.CreatePrimitive(type);
        obj.name = objName;
        obj.transform.SetParent(parent, false);

        Collider col = obj.GetComponent<Collider>();
        if (col != null) Destroy(col);

        if (obj.TryGetComponent<MeshRenderer>(out MeshRenderer mr))
        {
            mr.sharedMaterial = sharedMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            MaterialPropertyBlock mpb = new MaterialPropertyBlock();
            mpb.SetColor("_BaseColor", tint);
            mpb.SetColor("_Color", tint);
            mr.SetPropertyBlock(mpb);
        }

        obj.transform.localScale = Vector3.one * 0.08f;
        return obj.transform;
    }

    private LineRenderer CreateSegmentedLine(Transform parent, string lineName, int segmentCount, Color color)
    {
        GameObject go = new GameObject(lineName);
        go.transform.SetParent(parent, false);

        LineRenderer lr = go.AddComponent<LineRenderer>();
        lr.positionCount = segmentCount;
        lr.useWorldSpace = true;
        lr.numCapVertices = 4;
        lr.numCornerVertices = 2;
        lr.shadowCastingMode = ShadowCastingMode.Off;
        lr.receiveShadows = false;
        lr.sharedMaterial = GetAdditiveLineMat();
        SetLineColor(lr, color, color);
        return lr;
    }

    private LineRenderer CreateRingLine(Transform parent, string ringName, Color color, float width)
    {
        LineRenderer lr = CreateSegmentedLine(parent, ringName, RingSegments, color);
        lr.loop = true;
        lr.startWidth = width;
        lr.endWidth = width;
        return lr;
    }

    private static void UpdateFlatFloorRing(LineRenderer ring, Vector3 center, float radius, float spinRadians)
    {
        if (ring == null) return;
        int count = ring.positionCount;
        for (int i = 0; i < count; i++)
        {
            float a = (i / (float)count) * Mathf.PI * 2f + spinRadians;
            ring.SetPosition(i, center + new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius));
        }
    }

    private static void UpdateOrientedRing(
        LineRenderer ring,
        Vector3 center,
        Vector3 right,
        Vector3 up,
        Vector3 forward,
        float radius,
        float spinRadians,
        float tiltDegrees)
    {
        if (ring == null) return;

        Quaternion tiltRot = Quaternion.AngleAxis(tiltDegrees, right);
        Vector3 rAxis = tiltRot * right;
        Vector3 uAxis = tiltRot * up;

        int count = ring.positionCount;
        for (int i = 0; i < count; i++)
        {
            float a = (i / (float)count) * Mathf.PI * 2f + spinRadians;
            Vector3 p = center + (rAxis * Mathf.Cos(a) + uAxis * Mathf.Sin(a)) * radius;
            ring.SetPosition(i, p);
        }
    }

    private static void SetLineColor(LineRenderer lr, Color start, Color end)
    {
        if (lr == null) return;
        lr.startColor = start;
        lr.endColor = end;
    }

    private static Material GetAdditiveLineMat()
    {
        if (s_AdditiveLineMat != null) return s_AdditiveLineMat;

        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                     ?? Shader.Find("Sprites/Default")
                     ?? Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) return null;

        s_AdditiveLineMat = new Material(shader) { name = "ExoMorph_UltAdditiveLine_Static" };
        ConfigureTransparentAdditive(s_AdditiveLineMat, additive: true);
        return s_AdditiveLineMat;
    }

    private static Material GetAdditiveMeshMat()
    {
        if (s_AdditiveMeshMat != null) return s_AdditiveMeshMat;

        Shader shader = Shader.Find("Universal Render Pipeline/Unlit")
                     ?? Shader.Find("Universal Render Pipeline/Particles/Unlit")
                     ?? Shader.Find("Sprites/Default");
        if (shader == null) return null;

        s_AdditiveMeshMat = new Material(shader) { name = "ExoMorph_UltAdditiveMesh_Static" };
        ConfigureTransparentAdditive(s_AdditiveMeshMat, additive: true);
        return s_AdditiveMeshMat;
    }

    private static Material GetSoftShellMat()
    {
        if (s_SoftShellMat != null) return s_SoftShellMat;

        Shader shader = Shader.Find("Universal Render Pipeline/Unlit")
                     ?? Shader.Find("Sprites/Default");
        if (shader == null) return null;

        s_SoftShellMat = new Material(shader) { name = "ExoMorph_UltSoftShell_Static" };
        ConfigureTransparentAdditive(s_SoftShellMat, additive: false);
        return s_SoftShellMat;
    }

    private static void ConfigureTransparentAdditive(Material mat, bool additive)
    {
        if (mat == null) return;
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
        if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
        if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", additive ? 2f : 0f);
        if (mat.HasProperty("_SrcBlend")) mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        if (mat.HasProperty("_DstBlend")) mat.SetInt("_DstBlend", (int)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
        if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 0);
        if (mat.HasProperty("_Cull")) mat.SetInt("_Cull", (int)CullMode.Off);
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        if (additive) mat.EnableKeyword("_BLENDMODE_ADD");
        mat.renderQueue = (int)RenderQueue.Transparent + 60;
    }
}
