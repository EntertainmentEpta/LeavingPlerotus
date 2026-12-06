using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Zona volumosa de Fumaça / Névoa Tóxica (Floresta Tóxica — Fase 3 do Boss).
///  • Visual rico em camadas: nuvem densa de fumaça verde-esmeralda/roxa, esporos luminosos subindo,
///    borda legível no chão e integração opcional com CFXR2 Poison Cloud via VFXManager.
///  • Aplica ToxicMiasmaStatus ao jogador enquanto ele permanecer dentro da nuvem (e 2s residuais ao sair).
///  • Cap automático na arena (recicla a nuvem mais antiga se passar do limite) e fade-out suave.
/// </summary>
public class ToxicSmokeZone : MonoBehaviour
{
    public const int MaxSimultaneousZones = 8;
    private static readonly List<ToxicSmokeZone> activeZones = new List<ToxicSmokeZone>();

    private static Texture2D sharedSoftCloudTex;
    private static Material sharedSmokeMat;
    private static Material sharedSporeMat;
    private static Material sharedSpritesDefaultMat;

    [Header("Configuração da Nuvem")]
    public float radius = 3.8f;
    public float duration = 8.0f;
    public float fadeOutTime = 1.4f;

    private SphereCollider triggerCol;
    private ParticleSystem smokePs;
    private ParticleSystem coreSmokePs;
    private ParticleSystem sporesPs;
    private LineRenderer borderRing;
    private Light toxicLight;
    private GameObject cfxrVisualChild;

    private GameObject playerInsideObj;
    private bool isExpiring = false;
    private float spawnTime;

    public static int ActiveCount => activeZones.Count;

    // =========================================================================
    // SPAWN & CLEANUP ESTÁTICOS
    // =========================================================================

    public static ToxicSmokeZone Spawn(Vector3 worldPos, float radius = 3.8f, float duration = 8.0f)
    {
        // Limpa referências nulas antes de checar o cap
        for (int i = activeZones.Count - 1; i >= 0; i--)
        {
            if (activeZones[i] == null) activeZones.RemoveAt(i);
        }

        // Se atingir o cap, inicia o fade-out na nuvem mais antiga
        while (activeZones.Count >= MaxSimultaneousZones)
        {
            ToxicSmokeZone oldest = activeZones[0];
            activeZones.RemoveAt(0);
            if (oldest != null) oldest.BeginEarlyFadeOut();
        }

        GameObject go = new GameObject("Boss_ToxicSmokeZone");
        go.transform.position = worldPos;
        ToxicSmokeZone zone = go.AddComponent<ToxicSmokeZone>();
        zone.radius = Mathf.Clamp(radius, 1.8f, 8.0f);
        zone.duration = Mathf.Clamp(duration, 2.5f, 16.0f);
        zone.Initialize();
        return zone;
    }

    public static void CleanupAll()
    {
        for (int i = activeZones.Count - 1; i >= 0; i--)
        {
            ToxicSmokeZone z = activeZones[i];
            if (z != null)
            {
                z.ReleasePlayerIfInside();
                Destroy(z.gameObject);
            }
        }
        activeZones.Clear();
    }

    // =========================================================================
    // MATERIAIS COMPARTILHADOS (TEXTURA PROCEDURAL DE FUMAÇA SOFT!)
    // =========================================================================

    public static Texture2D GetSharedSoftCloudTexture()
    {
        if (sharedSoftCloudTex != null) return sharedSoftCloudTex;

        const int size = 128;
        sharedSoftCloudTex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        sharedSoftCloudTex.wrapMode = TextureWrapMode.Clamp;

        Color[] px = new Color[size * size];
        float half = (size - 1) * 0.5f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = (x - half) / half;
                float dy = (y - half) / half;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                // Ruído orgânico simples somando 3 lóbulos para parecer nuvem de fumaça e não círculo geométrico
                float angle = Mathf.Atan2(dy, dx);
                float wobble = 0.08f * Mathf.Sin(angle * 3f + 0.6f)
                             + 0.05f * Mathf.Cos(angle * 5f - 1.1f)
                             + 0.04f * Mathf.PerlinNoise(x * 0.08f + 3.1f, y * 0.08f + 7.4f);
                float a = Mathf.Clamp01(1f - (r + wobble));
                a = a * a * (3f - 2f * a); // Smoothstep macio
                px[y * size + x] = new Color(1f, 1f, 1f, a);
            }
        }
        sharedSoftCloudTex.SetPixels(px);
        sharedSoftCloudTex.Apply();
        return sharedSoftCloudTex;
    }

    public static Material GetSharedSmokeParticleMaterial()
    {
        if (sharedSmokeMat != null) return sharedSmokeMat;

        Shader sh = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                 ?? Shader.Find("Particles/Standard Unlit")
                 ?? Shader.Find("Sprites/Default");
        sharedSmokeMat = new Material(sh);
        Texture2D tex = GetSharedSoftCloudTexture();
        if (sharedSmokeMat.HasProperty("_BaseMap")) sharedSmokeMat.SetTexture("_BaseMap", tex);
        if (sharedSmokeMat.HasProperty("_MainTex")) sharedSmokeMat.SetTexture("_MainTex", tex);
        if (sharedSmokeMat.HasProperty("_Surface")) sharedSmokeMat.SetFloat("_Surface", 1f);
        if (sharedSmokeMat.HasProperty("_Blend")) sharedSmokeMat.SetFloat("_Blend", 0f); // Alpha blend
        if (sharedSmokeMat.HasProperty("_ZWrite")) sharedSmokeMat.SetFloat("_ZWrite", 0f);
        if (sharedSmokeMat.HasProperty("_SrcBlend")) sharedSmokeMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        if (sharedSmokeMat.HasProperty("_DstBlend")) sharedSmokeMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        sharedSmokeMat.renderQueue = 3050;
        return sharedSmokeMat;
    }

    public static Material GetSharedSporeAdditiveMaterial()
    {
        if (sharedSporeMat != null) return sharedSporeMat;

        Shader sh = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                 ?? Shader.Find("Particles/Standard Unlit")
                 ?? Shader.Find("Sprites/Default");
        sharedSporeMat = new Material(sh);
        Texture2D tex = GetSharedSoftCloudTexture();
        if (sharedSporeMat.HasProperty("_BaseMap")) sharedSporeMat.SetTexture("_BaseMap", tex);
        if (sharedSporeMat.HasProperty("_MainTex")) sharedSporeMat.SetTexture("_MainTex", tex);
        if (sharedSporeMat.HasProperty("_Surface")) sharedSporeMat.SetFloat("_Surface", 1f);
        if (sharedSporeMat.HasProperty("_Blend")) sharedSporeMat.SetFloat("_Blend", 2f); // Additive
        if (sharedSporeMat.HasProperty("_ZWrite")) sharedSporeMat.SetFloat("_ZWrite", 0f);
        if (sharedSporeMat.HasProperty("_SrcBlend")) sharedSporeMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        if (sharedSporeMat.HasProperty("_DstBlend")) sharedSporeMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.One);
        sharedSporeMat.renderQueue = 3100;
        return sharedSporeMat;
    }

    /// <summary>
    /// Material compartilhado para LineRenderers / Trails que usam cores por vértice (startColor/endColor).
    /// Elimina vazamentos de VRAM e spikes de Shader.Find durante o combate!
    /// </summary>
    public static Material GetSharedSpritesDefaultMaterial()
    {
        if (sharedSpritesDefaultMat != null) return sharedSpritesDefaultMat;
        Shader sh = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit");
        if (sh != null)
        {
            sharedSpritesDefaultMat = new Material(sh);
            sharedSpritesDefaultMat.name = "Shared_Boss_SpritesDefault";
        }
        return sharedSpritesDefaultMat;
    }

    // =========================================================================
    // INICIALIZAÇÃO & VISUAL VOLUMOSO EM CAMADAS
    // =========================================================================

    private void Initialize()
    {
        spawnTime = Time.time;
        activeZones.Add(this);

        // 1. Trigger de detecção do jogador
        triggerCol = gameObject.AddComponent<SphereCollider>();
        triggerCol.isTrigger = true;
        triggerCol.radius = radius * 0.92f;
        triggerCol.center = new Vector3(0f, 1.0f, 0f);

        // 2. Camada externa: nuvem volumosa verde-esmeralda tóxica
        smokePs = CreateSmokeLayer(
            "Smoke_OuterCloud",
            new Vector3(0f, 0.75f, 0f),
            radius * 0.78f,
            rate: Mathf.Lerp(16f, 28f, radius / 5f),
            burst: 22,
            sizeMin: radius * 0.55f,
            sizeMax: radius * 0.95f,
            lifeMin: 1.5f,
            lifeMax: 2.6f,
            colStart: new Color(0.14f, 0.78f, 0.26f, 0.52f),
            colEnd: new Color(0.26f, 0.14f, 0.42f, 0.34f),
            upSpeed: 0.45f,
            additive: false);

        // 3. Camada interna: miolo escuro roxo-miasma dando contraste e profundidade
        coreSmokePs = CreateSmokeLayer(
            "Smoke_MiasmaCore",
            new Vector3(0f, 0.55f, 0f),
            radius * 0.52f,
            rate: Mathf.Lerp(10f, 18f, radius / 5f),
            burst: 14,
            sizeMin: radius * 0.42f,
            sizeMax: radius * 0.75f,
            lifeMin: 1.3f,
            lifeMax: 2.2f,
            colStart: new Color(0.38f, 0.12f, 0.58f, 0.48f),
            colEnd: new Color(0.08f, 0.42f, 0.16f, 0.28f),
            upSpeed: 0.30f,
            additive: false);

        // 4. Esporos bioluminescentes flutuando na nuvem
        sporesPs = CreateSmokeLayer(
            "Smoke_GlowingSpores",
            new Vector3(0f, 0.45f, 0f),
            radius * 0.82f,
            rate: 18f,
            burst: 16,
            sizeMin: 0.10f,
            sizeMax: 0.24f,
            lifeMin: 1.1f,
            lifeMax: 2.1f,
            colStart: new Color(0.45f, 1f, 0.35f, 0.95f),
            colEnd: new Color(0.75f, 0.30f, 1f, 0.85f),
            upSpeed: 1.05f,
            additive: true);

        // 5. Dispara também CFXR2 Poison Cloud do pacote Cartoon FX se disponível no VFXManager
        if (VFXManager.Instance != null)
        {
            cfxrVisualChild = VFXManager.Play(VFXType.ToxicPoisonCloud, transform.position + Vector3.up * 0.6f, Quaternion.identity, Mathf.Clamp(radius * 0.32f, 0.8f, 2.2f));
        }

        // 6. Anel discreto no chão demarcando a zona de perigo
        CreateGroundBorderRing();

        // 7. Luz local sutil dando clima de floresta tóxica
        GameObject lightGo = new GameObject("ToxicSmokeLight");
        lightGo.transform.SetParent(transform, false);
        lightGo.transform.localPosition = new Vector3(0f, 1.3f, 0f);
        toxicLight = lightGo.AddComponent<Light>();
        toxicLight.type = LightType.Point;
        toxicLight.color = new Color(0.24f, 0.95f, 0.35f);
        toxicLight.range = radius * 2.0f;
        toxicLight.intensity = 3.2f;

        StartCoroutine(LifecycleRoutine());
    }

    private ParticleSystem CreateSmokeLayer(
        string layerName,
        Vector3 localOffset,
        float emitRadius,
        float rate,
        int burst,
        float sizeMin,
        float sizeMax,
        float lifeMin,
        float lifeMax,
        Color colStart,
        Color colEnd,
        float upSpeed,
        bool additive)
    {
        GameObject child = new GameObject(layerName);
        child.transform.SetParent(transform, false);
        child.transform.localPosition = localOffset;

        ParticleSystem ps = child.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(lifeMin, lifeMax);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.15f, 0.65f);
        main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startColor = new ParticleSystem.MinMaxGradient(colStart, colEnd);
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 96;

        var emission = ps.emission;
        emission.rateOverTime = rate;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)burst) });

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Circle;
        shape.radius = emitRadius;
        shape.rotation = new Vector3(-90f, 0f, 0f);

        var vel = ps.velocityOverLifetime;
        vel.enabled = true;
        vel.y = new ParticleSystem.MinMaxCurve(upSpeed * 0.5f, upSpeed * 1.25f);
        vel.orbitalY = new ParticleSystem.MinMaxCurve(-0.35f, 0.35f);

        var rot = ps.rotationOverLifetime;
        rot.enabled = true;
        rot.z = new ParticleSystem.MinMaxCurve(-0.45f, 0.45f);

        var colLife = ps.colorOverLifetime;
        colLife.enabled = true;
        Gradient g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.22f), new GradientAlphaKey(0.85f, 0.72f), new GradientAlphaKey(0f, 1f) });
        colLife.color = new ParticleSystem.MinMaxGradient(g);

        var sizeLife = ps.sizeOverLifetime;
        sizeLife.enabled = true;
        AnimationCurve curve = additive
            ? new AnimationCurve(new Keyframe(0f, 0.2f), new Keyframe(0.35f, 1.0f), new Keyframe(1f, 0.1f))
            : new AnimationCurve(new Keyframe(0f, 0.55f), new Keyframe(0.45f, 1.15f), new Keyframe(1f, 1.45f));
        sizeLife.size = new ParticleSystem.MinMaxCurve(1f, curve);

        var rend = child.GetComponent<ParticleSystemRenderer>();
        rend.renderMode = ParticleSystemRenderMode.Billboard;
        rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        rend.receiveShadows = false;
        rend.material = additive ? GetSharedSporeAdditiveMaterial() : GetSharedSmokeParticleMaterial();

        ps.Play();
        return ps;
    }

    private void CreateGroundBorderRing()
    {
        GameObject ringGo = new GameObject("SmokeGroundBorder");
        ringGo.transform.SetParent(transform, false);
        ringGo.transform.localPosition = new Vector3(0f, 0.08f, 0f);

        borderRing = ringGo.AddComponent<LineRenderer>();
        const int segs = 36;
        borderRing.positionCount = segs;
        borderRing.loop = true;
        borderRing.useWorldSpace = false;
        borderRing.startWidth = 0.16f;
        borderRing.endWidth = 0.16f;
        borderRing.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        borderRing.receiveShadows = false;

        Material sharedLineMat = GetSharedSpritesDefaultMaterial();
        if (sharedLineMat != null) borderRing.sharedMaterial = sharedLineMat;
        Color c = new Color(0.28f, 0.96f, 0.42f, 0.48f);
        borderRing.startColor = c;
        borderRing.endColor = c;

        for (int i = 0; i < segs; i++)
        {
            float ang = (i / (float)segs) * Mathf.PI * 2f;
            float r = radius * (0.94f + 0.04f * Mathf.Sin(ang * 5f));
            borderRing.SetPosition(i, new Vector3(Mathf.Cos(ang) * r, 0f, Mathf.Sin(ang) * r));
        }
    }

    // =========================================================================
    // CICLO DE VIDA & FADE-OUT
    // =========================================================================

    private IEnumerator LifecycleRoutine()
    {
        float activeTime = Mathf.Max(0.5f, duration - fadeOutTime);
        float elapsed = 0f;

        while (elapsed < activeTime && !isExpiring)
        {
            elapsed += Time.deltaTime;
            if (borderRing != null)
            {
                float pulse = 0.34f + 0.18f * Mathf.Sin((Time.time - spawnTime) * 3.8f);
                Color c = Color.Lerp(new Color(0.22f, 0.96f, 0.36f, pulse), new Color(0.62f, 0.22f, 0.88f, pulse), 0.35f + 0.35f * Mathf.Sin(Time.time * 2.2f));
                borderRing.startColor = c;
                borderRing.endColor = c;
            }
            if (toxicLight != null)
            {
                toxicLight.intensity = 2.6f + 0.9f * Mathf.Sin(Time.time * 4.0f);
            }
            yield return null;
        }

        // Início do fade-out: desativa trigger e libera player imediatamente
        isExpiring = true;
        if (triggerCol != null) triggerCol.enabled = false;
        ReleasePlayerIfInside();

        if (smokePs != null) smokePs.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        if (coreSmokePs != null) coreSmokePs.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        if (sporesPs != null) sporesPs.Stop(true, ParticleSystemStopBehavior.StopEmitting);

        float fElapsed = 0f;
        float startIntensity = toxicLight != null ? toxicLight.intensity : 0f;
        while (fElapsed < fadeOutTime)
        {
            fElapsed += Time.deltaTime;
            float t = 1f - Mathf.Clamp01(fElapsed / fadeOutTime);
            if (toxicLight != null) toxicLight.intensity = startIntensity * t;
            if (borderRing != null)
            {
                Color c = new Color(0.22f, 0.96f, 0.36f, 0.42f * t);
                borderRing.startColor = c;
                borderRing.endColor = c;
            }
            yield return null;
        }

        Destroy(gameObject);
    }

    public void BeginEarlyFadeOut()
    {
        isExpiring = true;
    }

    private void OnDestroy()
    {
        ReleasePlayerIfInside();
        activeZones.Remove(this);
    }

    // =========================================================================
    // TRIGGER COM O JOGADOR
    // =========================================================================

    private void OnTriggerEnter(Collider other)
    {
        if (isExpiring || other == null) return;
        GameObject playerRoot = ResolvePlayerRoot(other);
        if (playerRoot == null || playerInsideObj != null) return;

        playerInsideObj = playerRoot;
        ToxicMiasmaStatus.EnterSmoke(playerInsideObj);
    }

    private void OnTriggerExit(Collider other)
    {
        if (other == null || playerInsideObj == null) return;
        GameObject playerRoot = ResolvePlayerRoot(other);
        if (playerRoot == playerInsideObj)
        {
            ReleasePlayerIfInside();
        }
    }

    private void ReleasePlayerIfInside()
    {
        if (playerInsideObj != null)
        {
            ToxicMiasmaStatus.ExitSmoke(playerInsideObj);
            playerInsideObj = null;
        }
    }

    private static GameObject ResolvePlayerRoot(Collider other)
    {
        if (other.CompareTag("Player")) return other.gameObject;
        PlayerHealth ph = other.GetComponentInParent<PlayerHealth>();
        return ph != null ? ph.gameObject : null;
    }
}
