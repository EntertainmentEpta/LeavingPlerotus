using UnityEngine;
using System.Collections;
using System.Collections.Generic;

/// <summary>
/// Poça Ácida 2.0 — Fase 3 do Boss Cromático (Floresta Tóxica).
///
/// VISUAL MODERNIZADO:
///   • Substitui automaticamente o cilindro chapado antigo do prefab por um plano orgânico com o shader
///     customizado Custom/AcidPuddle_URP (silhueta irregular de respingo com gotas satélites, líquido borbulhando,
///     veias cáusticas, borda corrosiva, brilho úmido, sobrecarga de gêiser e evaporação orgânica!).
///   • Emite bolhas 3D e vapor ácido subindo da superfície + luz verde-tóxica sutil no solo.
///
/// COMPORTAMENTO:
///   • Dano contínuo (DoT) + Lentidão (slow) acumulada com segurança entre múltiplas poças.
///   • Sinergia com Gêiseres Tóxicos: pode ser detonada pelo Boss em uma coluna explosiva de ácido + smoke!
/// </summary>
[RequireComponent(typeof(Collider))]
public class AcidPuddle : MonoBehaviour
{
    [Header("Tamanho da Poça (Visual + Hitbox 1:1)")]
    [Tooltip("Diâmetro base da poça ácida no chão (em metros).")]
    public float puddleDiameter = 5.2f;
    [Tooltip("Variação aleatória mínima do tamanho geral da poça (ex: 0.78 = poça média).")]
    [Range(0.4f, 1.2f)] public float sizeVariationMin = 0.78f;
    [Tooltip("Variação aleatória máxima do tamanho geral da poça (ex: 1.48 = poça bem grande).")]
    [Range(1.0f, 2.2f)] public float sizeVariationMax = 1.48f;
    [Tooltip("Proporção mínima Largura x Comprimento (< 1.0 fica mais larga; > 1.0 fica mais comprida/oval).")]
    [Range(0.5f, 1.0f)] public float aspectVariationMin = 0.70f;
    [Tooltip("Proporção máxima Largura x Comprimento (gera respingos alongados bem orgânicos).")]
    [Range(1.0f, 1.8f)] public float aspectVariationMax = 1.50f;

    [Header("Dano Contínuo (DoT)")]
    public int damageMin = 3;
    public int damageMax = 5;
    public float tickInterval = 0.8f;

    [Header("Lentidão")]
    [Range(0.01f, 0.9f)]
    public float slowPercent = 0.3f;

    [Header("Duração")]
    public float lifetime = 8.5f;

    [Header("Spawn & Evaporação")]
    public float spawnDuration = 0.42f;
    public float fadeOutDuration = 1.25f;

    [Header("Debug")]
    public bool showDebugLog = false;

    // =====================================================
    // CONTADORES E REGISTRO ESTÁTICOS
    // =====================================================

    public static int ActiveCount { get; private set; } = 0;
    private static int playerInsideCount = 0;
    private static readonly List<AcidPuddle> activePuddles = new List<AcidPuddle>();

    private static readonly int SeedProp = Shader.PropertyToID("_Seed");
    private static readonly int SpreadProp = Shader.PropertyToID("_Spread");
    private static readonly int EruptChargeProp = Shader.PropertyToID("_EruptCharge");
    private static readonly int DissolveProp = Shader.PropertyToID("_Dissolve");
    private static readonly int AlphaProp = Shader.PropertyToID("_Alpha");
    private static Shader cachedAcidPuddleShader;
    private static bool searchedAcidPuddleShader = false;
    private static readonly Collider[] sharedGeyserOverlapBuf = new Collider[24];

    public static List<AcidPuddle> GetActivePuddlesSnapshot()
    {
        for (int i = activePuddles.Count - 1; i >= 0; i--)
        {
            if (activePuddles[i] == null || activePuddles[i].isExpiring)
                activePuddles.RemoveAt(i);
        }
        return new List<AcidPuddle>(activePuddles);
    }

    // =====================================================
    // ESTADO DA INSTÂNCIA
    // =====================================================

    private bool playerIsInside = false;
    private bool isExpiring = false;
    private bool isEruptingGeyser = false;
    private PlayerHealth cachedPlayerHealth;
    private PlayerDebuffs cachedPlayerDebuffs;
    private Coroutine dotCoroutine;

    private Transform visualQuadTransform;
    private Material puddleShaderMat;
    private Light puddleGlowLight;
    private ParticleSystem bubblesPs;
    private ParticleSystem steamPs;
    private float targetVisualWidth;
    private float targetVisualLength;
    private float externalSizeMultiplier = 1.0f;
    private bool hasDirectionalStretch = false;
    private Vector3 stretchForwardDir = Vector3.forward;

    /// <summary>
    /// Permite ao projétil/ataque influenciar o tamanho e alongar a poça na direção do impacto do respingo.
    /// Deve ser chamado logo após Instantiate (antes do Start rodar).
    /// </summary>
    public void ConfigureImpactShape(float sizeMultiplier, Vector3 impactDirectionXZ)
    {
        externalSizeMultiplier = Mathf.Clamp(sizeMultiplier, 0.65f, 1.75f);
        impactDirectionXZ.y = 0f;
        if (impactDirectionXZ.sqrMagnitude > 0.01f)
        {
            hasDirectionalStretch = true;
            stretchForwardDir = impactDirectionXZ.normalized;
        }
    }

    void Start()
    {
        ActiveCount++;
        activePuddles.Add(this);

        // Normaliza a escala da raiz para (1, 1, 1) evitando distorções herdadas do cilindro achatado (1, 0.1, 1)
        float prefabScaleXZ = Mathf.Max(transform.localScale.x, transform.localScale.z);
        float baseDiameter = puddleDiameter > 0.5f ? puddleDiameter : Mathf.Max(2.8f, prefabScaleXZ);
        transform.localScale = Vector3.one;

        // Orientação orgânica no chão: alonga na direção do impacto do cuspe (com leve variação) ou rotação aleatória
        if (hasDirectionalStretch)
        {
            float jitterYaw = Random.Range(-22f, 22f);
            transform.rotation = Quaternion.LookRotation(stretchForwardDir, Vector3.up) * Quaternion.Euler(0f, jitterYaw, 0f);
        }
        else
        {
            transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
        }

        // Sorteia tamanho geral E proporção independente de Largura (X) x Comprimento (Z)
        float scaleRoll = Random.Range(Mathf.Min(sizeVariationMin, sizeVariationMax), Mathf.Max(sizeVariationMin, sizeVariationMax)) * externalSizeMultiplier;
        float aspectMin = hasDirectionalStretch ? Mathf.Max(1.08f, aspectVariationMin) : Mathf.Min(aspectVariationMin, aspectVariationMax);
        float aspectMax = Mathf.Max(aspectMin + 0.05f, aspectVariationMax);
        float aspectRoll = Random.Range(aspectMin, aspectMax);
        float sqrtAspect = Mathf.Sqrt(Mathf.Max(0.25f, aspectRoll));

        targetVisualWidth = Mathf.Clamp((baseDiameter * scaleRoll) / sqrtAspect, 3.2f, 9.2f);
        targetVisualLength = Mathf.Clamp((baseDiameter * scaleRoll) * sqrtAspect, 3.2f, 10.2f);

        // Configura o CapsuleCollider horizontal em formato oval/estádio 1:1 com Largura x Comprimento!
        float halfW = targetVisualWidth * 0.40f;
        float halfL = targetVisualLength * 0.40f;
        CapsuleCollider cap = GetComponent<CapsuleCollider>();
        if (cap != null)
        {
            cap.isTrigger = true;
            if (halfL >= halfW)
            {
                cap.direction = 2; // Eixo Z (Comprimento)
                cap.radius = halfW;
                cap.height = Mathf.Max(halfL * 2f, halfW * 2f);
            }
            else
            {
                cap.direction = 0; // Eixo X (Largura)
                cap.radius = halfL;
                cap.height = Mathf.Max(halfW * 2f, halfL * 2f);
            }
            cap.center = new Vector3(0f, 0.35f, 0f);
        }
        else
        {
            Collider col = GetComponent<Collider>();
            if (col != null) col.isTrigger = true;
        }

        ReplaceDatedMeshWithOrganicAcidVisual();
        BuildLivingAcidSurfaceVFX(halfW, halfL);
        StartCoroutine(LifecycleRoutine());
    }

    void OnDestroy()
    {
        ActiveCount = Mathf.Max(0, ActiveCount - 1);
        activePuddles.Remove(this);
        ReleasePlayerSlowIfInside();
        if (puddleShaderMat != null) Destroy(puddleShaderMat);
    }

    // =====================================================
    // VISUAL ORGÂNICO 2.0 (SUBSTITUI O CILINDRO DATADO DO PREFAB!)
    // =====================================================

    private void ReplaceDatedMeshWithOrganicAcidVisual()
    {
        // Desativa completamente o MeshRenderer antigo (cilindro chapado verde) e os filhos antigos do prefab
        MeshRenderer rootMr = GetComponent<MeshRenderer>();
        if (rootMr != null) rootMr.enabled = false;

        for (int i = 0; i < transform.childCount; i++)
        {
            Transform child = transform.GetChild(i);
            if (child != null && child.name != "OrganicAcidSurface" && child.name != "AcidPuddleVFXRoot")
            {
                child.gameObject.SetActive(false);
            }
        }

        // Cria o Quad horizontal rente ao chão alinhado aos eixos Largura (X) x Comprimento (Z) da raiz
        GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
        quad.name = "OrganicAcidSurface";
        Destroy(quad.GetComponent<Collider>());
        quad.transform.SetParent(transform, false);
        quad.transform.localPosition = new Vector3(0f, 0.045f, 0f);
        quad.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        quad.transform.localScale = Vector3.zero;
        visualQuadTransform = quad.transform;

        MeshRenderer quadMr = quad.GetComponent<MeshRenderer>();
        quadMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        quadMr.receiveShadows = false;

        if (!searchedAcidPuddleShader || cachedAcidPuddleShader == null)
        {
            searchedAcidPuddleShader = true;
            cachedAcidPuddleShader = Shader.Find("Custom/AcidPuddle_URP");
        }
        Shader acidShader = cachedAcidPuddleShader;
        if (acidShader != null)
        {
            puddleShaderMat = new Material(acidShader);
            puddleShaderMat.SetFloat(SeedProp, Random.Range(0.5f, 99.5f));
            puddleShaderMat.SetFloat(SpreadProp, 0.10f);
            puddleShaderMat.SetFloat(EruptChargeProp, 0f);
            puddleShaderMat.SetFloat(DissolveProp, 0f);
            puddleShaderMat.SetFloat(AlphaProp, 1f);
            quadMr.sharedMaterial = puddleShaderMat;
        }
        else
        {
            // Fallback seguro usando a textura de nuvem orgânica caso o shader ainda não tenha sido importado
            Shader fallbackSh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            puddleShaderMat = new Material(fallbackSh);
            Texture2D softTex = ToxicSmokeZone.GetSharedSoftCloudTexture();
            if (puddleShaderMat.HasProperty("_BaseMap")) puddleShaderMat.SetTexture("_BaseMap", softTex);
            if (puddleShaderMat.HasProperty("_MainTex")) puddleShaderMat.SetTexture("_MainTex", softTex);
            Color fallbackCol = new Color(0.24f, 0.96f, 0.22f, 0.88f);
            if (puddleShaderMat.HasProperty("_BaseColor")) puddleShaderMat.SetColor("_BaseColor", fallbackCol);
            if (puddleShaderMat.HasProperty("_Color")) puddleShaderMat.SetColor("_Color", fallbackCol);
            if (puddleShaderMat.HasProperty("_Surface")) puddleShaderMat.SetFloat("_Surface", 1f);
            if (puddleShaderMat.HasProperty("_ZWrite")) puddleShaderMat.SetFloat("_ZWrite", 0f);
            if (puddleShaderMat.HasProperty("_SrcBlend")) puddleShaderMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (puddleShaderMat.HasProperty("_DstBlend")) puddleShaderMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            puddleShaderMat.renderQueue = 3010;
            quadMr.sharedMaterial = puddleShaderMat;
        }

        // Luz verde-ácida sutil iluminando o piso e o player ao pisar perto
        GameObject lightGo = new GameObject("AcidPuddleGlowLight");
        lightGo.transform.SetParent(transform, false);
        lightGo.transform.localPosition = new Vector3(0f, 0.45f, 0f);
        puddleGlowLight = lightGo.AddComponent<Light>();
        puddleGlowLight.type = LightType.Point;
        puddleGlowLight.color = new Color(0.28f, 1f, 0.22f);
        puddleGlowLight.range = Mathf.Max(targetVisualWidth, targetVisualLength) * 1.15f;
        puddleGlowLight.intensity = 2.1f;
    }

    private void BuildLivingAcidSurfaceVFX(float halfWidth, float halfLength)
    {
        GameObject vfxRoot = new GameObject("AcidPuddleVFXRoot");
        vfxRoot.transform.SetParent(transform, false);
        vfxRoot.transform.localPosition = new Vector3(0f, 0.08f, 0f);

        // 1. Bolhas ácidas 3D estourando espalhadas no formato oval exato da poça
        GameObject bubGo = new GameObject("AcidPuddleBubbles");
        bubGo.transform.SetParent(vfxRoot.transform, false);
        bubblesPs = bubGo.AddComponent<ParticleSystem>();
        var bMain = bubblesPs.main;
        bMain.loop = true;
        bMain.startLifetime = new ParticleSystem.MinMaxCurve(0.38f, 0.78f);
        bMain.startSpeed = new ParticleSystem.MinMaxCurve(0.45f, 1.25f);
        bMain.startSize = new ParticleSystem.MinMaxCurve(0.10f, 0.24f);
        bMain.simulationSpace = ParticleSystemSimulationSpace.World;
        bMain.startColor = new ParticleSystem.MinMaxGradient(
            new Color(0.55f, 1f, 0.24f, 0.95f),
            new Color(0.18f, 0.92f, 0.24f, 0.85f));
        bMain.maxParticles = 64;

        float areaRatio = Mathf.Clamp((targetVisualWidth * targetVisualLength) / (4.2f * 4.2f), 0.75f, 2.8f);
        var bEm = bubblesPs.emission;
        bEm.rateOverTime = 18f * areaRatio;

        var bShape = bubblesPs.shape;
        bShape.shapeType = ParticleSystemShapeType.Circle;
        bShape.radius = 1.0f;
        bShape.scale = new Vector3(halfWidth * 0.88f, halfLength * 0.88f, 1f);
        bShape.rotation = new Vector3(-90f, 0f, 0f);

        var bSize = bubblesPs.sizeOverLifetime;
        bSize.enabled = true;
        bSize.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 0.2f), new Keyframe(0.72f, 1.15f), new Keyframe(1f, 0f)));

        var bRend = bubGo.GetComponent<ParticleSystemRenderer>();
        bRend.renderMode = ParticleSystemRenderMode.Billboard;
        bRend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        bRend.material = ToxicSmokeZone.GetSharedSporeAdditiveMaterial();

        // 2. Vapor corrosivo subindo suavemente da poça (também no formato oval!)
        GameObject stmGo = new GameObject("AcidPuddleSteam");
        stmGo.transform.SetParent(vfxRoot.transform, false);
        steamPs = stmGo.AddComponent<ParticleSystem>();
        var sMain = steamPs.main;
        sMain.loop = true;
        sMain.startLifetime = new ParticleSystem.MinMaxCurve(0.90f, 1.55f);
        sMain.startSpeed = new ParticleSystem.MinMaxCurve(0.30f, 0.75f);
        sMain.startSize = new ParticleSystem.MinMaxCurve(1.05f, 2.05f);
        sMain.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        sMain.simulationSpace = ParticleSystemSimulationSpace.World;
        sMain.startColor = new ParticleSystem.MinMaxGradient(
            new Color(0.24f, 0.95f, 0.28f, 0.28f),
            new Color(0.35f, 0.14f, 0.52f, 0.18f));
        sMain.maxParticles = 48;

        var sEm = steamPs.emission;
        sEm.rateOverTime = 9.5f * areaRatio;

        var sShape = steamPs.shape;
        sShape.shapeType = ParticleSystemShapeType.Circle;
        sShape.radius = 1.0f;
        sShape.scale = new Vector3(halfWidth * 0.80f, halfLength * 0.80f, 1f);
        sShape.rotation = new Vector3(-90f, 0f, 0f);

        var sCol = steamPs.colorOverLifetime;
        sCol.enabled = true;
        Gradient sg = new Gradient();
        sg.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.85f, 0.28f), new GradientAlphaKey(0f, 1f) });
        sCol.color = new ParticleSystem.MinMaxGradient(sg);

        var sSize = steamPs.sizeOverLifetime;
        sSize.enabled = true;
        sSize.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.55f), new Keyframe(1f, 1.55f)));

        var sRend = stmGo.GetComponent<ParticleSystemRenderer>();
        sRend.renderMode = ParticleSystemRenderMode.Billboard;
        sRend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        sRend.material = ToxicSmokeZone.GetSharedSmokeParticleMaterial();
    }

    // =====================================================
    // SPAWN + VIDA + EVAPORAÇÃO ORGÂNICA
    // =====================================================

    private IEnumerator LifecycleRoutine()
    {
        Collider col = GetComponent<Collider>();
        if (col != null) col.enabled = false;

        Vector3 fullQuadScale = new Vector3(targetVisualWidth, targetVisualLength, 1f);
        bool hasSpread = puddleShaderMat != null && puddleShaderMat.HasProperty(SpreadProp);

        // O plano já fica no tamanho final e o SHADER esparrama o líquido do centro para fora (deformando as bordas organicamente!)
        if (visualQuadTransform != null)
            visualQuadTransform.localScale = hasSpread ? fullQuadScale : Vector3.zero;

        // 1A. Splash inicial rápido (0.10 -> 0.78 em ~0.36s): líquido bate no piso e espirra para fora
        float fastSpreadDur = Mathf.Max(0.22f, spawnDuration);
        float elapsed = 0f;
        while (elapsed < fastSpreadDur)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / fastSpreadDur);
            float easeOut = 1f - Mathf.Pow(1f - t, 3f); // Sem bounce/overshoot!
            if (hasSpread)
                puddleShaderMat.SetFloat(SpreadProp, Mathf.Lerp(0.10f, 0.78f, easeOut));
            else if (visualQuadTransform != null)
                visualQuadTransform.localScale = fullQuadScale * easeOut;

            if (puddleGlowLight != null)
                puddleGlowLight.intensity = Mathf.Lerp(0f, 1.55f, easeOut);
            yield return null;
        }
        if (col != null) col.enabled = true;

        // 1B. Escorrimento lento (0.78 -> 1.00 em ~1.35s): dedos de líquido continuam esparramando devagar até assentar!
        const float oozeDur = 1.35f;
        float oozeElap = 0f;
        while (oozeElap < oozeDur && !isExpiring)
        {
            oozeElap += Time.deltaTime;
            float ot = Mathf.Clamp01(oozeElap / oozeDur);
            float oozeEase = 1f - Mathf.Pow(1f - ot, 2.2f);
            if (hasSpread)
                puddleShaderMat.SetFloat(SpreadProp, Mathf.Lerp(0.78f, 1.0f, oozeEase));
            yield return null;
        }
        if (hasSpread) puddleShaderMat.SetFloat(SpreadProp, 1.0f);
        if (visualQuadTransform != null) visualQuadTransform.localScale = fullQuadScale;

        // 2. Tempo ativo: LÍQUIDO ASSENTADO E ESTÁVEL NO SOLO (zero crescimento/encolhimento falso!)
        float activeTime = Mathf.Max(0.5f, lifetime - fastSpreadDur - oozeDur - fadeOutDuration);
        float alive = 0f;
        while (alive < activeTime && !isExpiring)
        {
            alive += Time.deltaTime;
            yield return null;
        }

        while (isEruptingGeyser)
        {
            yield return null;
        }

        // 3. Evaporação orgânica (seca das bordas para o centro + desliga trigger)
        isExpiring = true;
        if (col != null) col.enabled = false;
        ReleasePlayerSlowIfInside();

        if (bubblesPs != null) bubblesPs.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        if (steamPs != null) steamPs.Stop(true, ParticleSystemStopBehavior.StopEmitting);

        float startLightInt = puddleGlowLight != null ? puddleGlowLight.intensity : 0f;
        float fElap = 0f;
        float safeFade = Mathf.Max(0.2f, fadeOutDuration);
        bool hasDissolve = puddleShaderMat != null && puddleShaderMat.HasProperty(DissolveProp);

        while (fElap < safeFade)
        {
            fElap += Time.deltaTime;
            float t = Mathf.Clamp01(fElap / safeFade);
            if (hasDissolve)
            {
                puddleShaderMat.SetFloat(DissolveProp, t);
                puddleShaderMat.SetFloat(AlphaProp, 1f - t * t);
            }
            else if (visualQuadTransform != null)
            {
                visualQuadTransform.localScale = fullQuadScale * (1f - t);
            }
            if (puddleGlowLight != null)
                puddleGlowLight.intensity = startLightInt * (1f - t);
            yield return null;
        }

        Destroy(gameObject);
    }

    // =====================================================
    // ERUPÇÃO DE GÊISER TÓXICO (SINERGIA FASE 3!)
    // =====================================================

    public bool CanEruptAsGeyser => !isExpiring && !isEruptingGeyser;

    public void TriggerGeyserEruption(float telegraphTime, float geyserRadius, int geyserDamage, bool leaveSmoke, GameObject bossOwner)
    {
        if (!CanEruptAsGeyser) return;
        float scaledRadius = Mathf.Max(geyserRadius, Mathf.Max(targetVisualWidth, targetVisualLength) * 0.40f);
        StartCoroutine(GeyserEruptionRoutine(telegraphTime, scaledRadius, geyserDamage, leaveSmoke, bossOwner));
    }

    private IEnumerator GeyserEruptionRoutine(float telegraphTime, float geyserRadius, int geyserDamage, bool leaveSmoke, GameObject bossOwner)
    {
        isEruptingGeyser = true;

        if (bubblesPs != null)
        {
            var em = bubblesPs.emission;
            em.rateOverTime = 60f;
        }

        GameObject warnRing = new GameObject("GeyserWarningRing");
        warnRing.transform.position = transform.position + Vector3.up * 0.09f;
        LineRenderer lr = warnRing.AddComponent<LineRenderer>();
        const int segs = 28;
        lr.positionCount = segs;
        lr.loop = true;
        lr.useWorldSpace = false;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        Material sharedLineMat = ToxicSmokeZone.GetSharedSpritesDefaultMaterial();
        if (sharedLineMat != null) lr.sharedMaterial = sharedLineMat;

        for (int i = 0; i < segs; i++)
        {
            float a = (i / (float)segs) * Mathf.PI * 2f;
            lr.SetPosition(i, new Vector3(Mathf.Cos(a) * geyserRadius, 0f, Mathf.Sin(a) * geyserRadius));
        }

        bool hasCharge = puddleShaderMat != null && puddleShaderMat.HasProperty(EruptChargeProp);
        Vector3 baseScale = new Vector3(targetVisualWidth, targetVisualLength, 1f);

        float elapsed = 0f;
        while (elapsed < telegraphTime)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / Mathf.Max(0.1f, telegraphTime));
            if (hasCharge) puddleShaderMat.SetFloat(EruptChargeProp, t);
            if (visualQuadTransform != null)
            {
                float swell = 1f + t * 0.22f + 0.08f * Mathf.Sin(elapsed * 44f);
                visualQuadTransform.localScale = baseScale * swell;
            }
            if (puddleGlowLight != null) puddleGlowLight.intensity = Mathf.Lerp(2.4f, 6.5f, t);

            Color c = Color.Lerp(new Color(0.28f, 1f, 0.32f, 0.85f), new Color(1f, 0.95f, 0.30f, 1f), t);
            lr.startColor = c;
            lr.endColor = c;
            lr.startWidth = Mathf.Lerp(0.14f, 0.30f, t);
            lr.endWidth = lr.startWidth;
            yield return null;
        }

        Destroy(warnRing);

        SpawnToxicGeyserColumnVFX(transform.position, geyserRadius);
        BossController.TriggerCameraShake(0.22f, 0.15f);

        int hitCount = Physics.OverlapSphereNonAlloc(transform.position + Vector3.up * 1.4f, geyserRadius, sharedGeyserOverlapBuf);
        for (int i = 0; i < hitCount; i++)
        {
            Collider c = sharedGeyserOverlapBuf[i];
            if (c == null) continue;
            PlayerHealth ph = c.GetComponent<PlayerHealth>() ?? c.GetComponentInParent<PlayerHealth>();
            if (ph != null)
            {
                float planar = Vector3.Distance(
                    new Vector3(ph.transform.position.x, 0f, ph.transform.position.z),
                    new Vector3(transform.position.x, 0f, transform.position.z));
                if (planar <= geyserRadius + 0.18f)
                {
                    bool wasInvuln = ph.isInvulnerable;
                    ph.TakeDamage(geyserDamage, bossOwner != null ? bossOwner : gameObject);
                    if (!wasInvuln)
                    {
                        PoisonedStatus.ApplyPoison(ph.gameObject, 3, 0.18f, 3.0f);
                    }
                }
                break;
            }
        }

        if (leaveSmoke)
        {
            ToxicSmokeZone.Spawn(transform.position, Mathf.Clamp(geyserRadius * 1.15f, 2.8f, 4.4f), 6.5f);
        }

        isEruptingGeyser = false;
        isExpiring = true;
    }

    public static void SpawnToxicGeyserColumnVFX(Vector3 groundPos, float radius)
    {
        AcidSpitProjectile.SpawnAcidImpactBurstVFX(
            groundPos,
            radius,
            new Color(0.32f, 1f, 0.22f, 1f),
            new Color(0.50f, 0.18f, 0.88f, 1f));

        VFX_BossShockwave.CriarEfeitoOndaDeChoque(
            groundPos + Vector3.up * 0.08f,
            radius,
            new Color(0.32f, 1f, 0.35f, 0.95f),
            new Color(0.45f, 0.15f, 0.80f, 0f),
            0.36f,
            0.75f);

        GameObject colGo = new GameObject("VFX_ToxicGeyserColumn");
        colGo.transform.position = groundPos + Vector3.up * 0.15f;

        ParticleSystem jet = colGo.AddComponent<ParticleSystem>();
        var main = jet.main;
        main.loop = false;
        main.duration = 0.75f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.85f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(9.0f, 15.5f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.45f, 1.05f);
        main.gravityModifier = 1.1f;
        main.startColor = new ParticleSystem.MinMaxGradient(
            new Color(0.30f, 1f, 0.28f, 0.95f),
            new Color(0.58f, 0.22f, 0.95f, 0.85f));
        main.maxParticles = 60;

        var em = jet.emission;
        em.rateOverTime = 0f;
        em.SetBursts(new[] { new ParticleSystem.Burst(0f, 38) });

        var shape = jet.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 12f;
        shape.radius = Mathf.Clamp(radius * 0.35f, 0.35f, 1.0f);
        shape.rotation = new Vector3(-90f, 0f, 0f);

        var colLife = jet.colorOverLifetime;
        colLife.enabled = true;
        Gradient g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0.8f, 0.55f), new GradientAlphaKey(0f, 1f) });
        colLife.color = new ParticleSystem.MinMaxGradient(g);

        var rend = colGo.GetComponent<ParticleSystemRenderer>();
        rend.renderMode = ParticleSystemRenderMode.Billboard;
        rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        rend.material = ToxicSmokeZone.GetSharedSmokeParticleMaterial();

        jet.Play();
        Destroy(colGo, 1.6f);
    }

    // =====================================================
    // TRIGGER — ENTRADA / SAÍDA
    // =====================================================

    void OnTriggerEnter(Collider other)
    {
        if (isExpiring || other == null) return;
        if (!other.CompareTag("Player") && other.GetComponentInParent<PlayerHealth>() == null) return;

        if (cachedPlayerHealth == null)
            cachedPlayerHealth = other.GetComponent<PlayerHealth>() ?? other.GetComponentInParent<PlayerHealth>();
        if (cachedPlayerDebuffs == null)
            cachedPlayerDebuffs = other.GetComponent<PlayerDebuffs>() ?? other.GetComponentInParent<PlayerDebuffs>();
        if (playerIsInside) return;

        playerIsInside = true;
        playerInsideCount++;

        if (cachedPlayerDebuffs != null)
        {
            cachedPlayerDebuffs.ApplySlow(slowPercent);
        }

        if (dotCoroutine != null) StopCoroutine(dotCoroutine);
        dotCoroutine = StartCoroutine(DotRoutine());
    }

    void OnTriggerExit(Collider other)
    {
        if (other == null) return;
        if (!other.CompareTag("Player") && other.GetComponentInParent<PlayerHealth>() == null) return;
        if (!playerIsInside) return;

        ReleasePlayerSlowIfInside();
    }

    private void ReleasePlayerSlowIfInside()
    {
        if (!playerIsInside) return;

        playerIsInside = false;
        playerInsideCount = Mathf.Max(0, playerInsideCount - 1);

        if (dotCoroutine != null)
        {
            StopCoroutine(dotCoroutine);
            dotCoroutine = null;
        }

        if (playerInsideCount <= 0 && cachedPlayerDebuffs != null)
        {
            cachedPlayerDebuffs.RemoveSlow();
        }
    }

    private IEnumerator DotRoutine()
    {
        yield return new WaitForSeconds(tickInterval);

        while (playerIsInside && !isExpiring)
        {
            if (cachedPlayerHealth != null)
            {
                int dmg = Random.Range(damageMin, damageMax + 1);
                cachedPlayerHealth.TakeDamage(dmg, gameObject);
            }

            yield return new WaitForSeconds(tickInterval);
        }
    }

    public static void ResetStaticCounters()
    {
        ActiveCount = 0;
        playerInsideCount = 0;
        activePuddles.Clear();
    }
}
