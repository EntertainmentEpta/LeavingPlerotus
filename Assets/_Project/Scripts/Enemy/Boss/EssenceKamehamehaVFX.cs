using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// VFX cinematográfico estilo Kamehameha / Essência Planetária (Fase 3 — SpellDemorado).
/// Camadas:
///   • CARGA: Núcleo solar fervendo (Custom/EssenceBeam_URP), 3 anéis orbitais acelerando,
///     4 arcos elétricos dourados convergindo nas mãos, partículas sugadas da arena, onda de pressão no chão
///     e corredor-guia dourado de mira travada.
///   • DISPARO: 3 tubos concêntricos de plasma (malha tubular 24x24 sem tampas com ondulação nos vértices!),
///     dupla hélice giratória de energia, 4 anéis de choque viajando pelo feixe, arcos elétricos crepitando,
///     esfera explosiva na origem, faíscas/poeira levantando do piso e explosão contínua onde bate na parede!
/// </summary>
public class EssenceKamehamehaVFX : MonoBehaviour
{
    private static Mesh sharedTubeMesh;
    private static Shader cachedEssenceBeamShader;
    private static bool searchedEssenceBeamShader = false;

    private static readonly int CoreColorProp = Shader.PropertyToID("_CoreColor");
    private static readonly int EdgeColorProp = Shader.PropertyToID("_EdgeColor");
    private static readonly int ScrollSpeedProp = Shader.PropertyToID("_ScrollSpeed");
    private static readonly int NoiseScaleProp = Shader.PropertyToID("_NoiseScale");
    private static readonly int FresnelProp = Shader.PropertyToID("_FresnelPower");
    private static readonly int WaveAmpProp = Shader.PropertyToID("_WaveAmp");
    private static readonly int WaveFreqProp = Shader.PropertyToID("_WaveFreq");
    private static readonly int IntensityProp = Shader.PropertyToID("_Intensity");
    private static readonly int AlphaProp = Shader.PropertyToID("_Alpha");
    private static readonly int IsSphereProp = Shader.PropertyToID("_IsSphereMode");

    // === Carga ===
    private GameObject chargeRoot;
    private Transform chargeCoreTf;
    private Transform chargePlasmaTf;
    private Transform[] orbitalRings = new Transform[3];
    private LineRenderer[] chargeArcs = new LineRenderer[4];
    private ParticleSystem chargeSuckPs;
    private ParticleSystem groundChargeDustPs;
    private GameObject groundChargeRingGo;
    private Light chargeLight;

    // === Guia travada ===
    private GameObject guideRoot;
    private LineRenderer guideCenterLr;
    private LineRenderer guideLeftLr;
    private LineRenderer guideRightLr;

    // === Feixe ===
    private GameObject beamRoot;
    private Transform muzzleSphereTf;
    private Transform[] beamTubes = new Transform[3];
    private Material[] beamMats = new Material[3];
    private LineRenderer[] twinHelices = new LineRenderer[2];
    private LineRenderer[] beamArcs = new LineRenderer[3];
    private Transform[] travelRings = new Transform[6];
    private float[] travelRingProgress = new float[6];
    private ParticleSystem beamTorrentPs;
    private ParticleSystem floorScorchPs;
    private Transform impactRootTf;
    private ParticleSystem impactSparksPs;
    private Light midLight;
    private Light impactLight;

    private readonly List<Material> ownedMaterials = new List<Material>();
    private float arcRefreshTimer = 0f;
    private float activeBeamMaxLength = 28f;
    private float activeBeamWidth = 3.4f;
    private float currentBeamActualLength = 28f;
    private float groundY;

    public float CurrentActualLength => currentBeamActualLength;

    // =========================================================================
    // MALHA TUBULAR SUAVE 24x24 (SEM TAMPAS, UV.y 0..1 PARA ONDULAÇÃO PERFEITA!)
    // =========================================================================

    private static Mesh GetSharedTubeMesh()
    {
        if (sharedTubeMesh != null) return sharedTubeMesh;

        const int radialSegs = 24;
        const int lengthSegs = 24;
        int vertCount = (radialSegs + 1) * (lengthSegs + 1);
        Vector3[] verts = new Vector3[vertCount];
        Vector3[] norms = new Vector3[vertCount];
        Vector2[] uvs = new Vector2[vertCount];
        int[] tris = new int[radialSegs * lengthSegs * 6];

        int v = 0;
        for (int y = 0; y <= lengthSegs; y++)
        {
            float vCoord = y / (float)lengthSegs; // 0 na origem -> 1 na ponta (eixo +Z!)
            for (int r = 0; r <= radialSegs; r++)
            {
                float uCoord = r / (float)radialSegs;
                float ang = uCoord * Mathf.PI * 2f;
                float cx = Mathf.Cos(ang);
                float cy = Mathf.Sin(ang);

                // Eixo local +Z de 0 até 1 (facilita alinhar com LookRotation e escalar Z = length!)
                verts[v] = new Vector3(cx * 0.5f, cy * 0.5f, vCoord);
                norms[v] = new Vector3(cx, cy, 0f);
                uvs[v] = new Vector2(uCoord, vCoord);
                v++;
            }
        }

        int ti = 0;
        int stride = radialSegs + 1;
        for (int y = 0; y < lengthSegs; y++)
        {
            for (int r = 0; r < radialSegs; r++)
            {
                int i0 = y * stride + r;
                int i1 = i0 + 1;
                int i2 = i0 + stride;
                int i3 = i2 + 1;

                tris[ti++] = i0;
                tris[ti++] = i2;
                tris[ti++] = i1;

                tris[ti++] = i1;
                tris[ti++] = i2;
                tris[ti++] = i3;
            }
        }

        sharedTubeMesh = new Mesh { name = "ProceduralEssenceBeamTube" };
        sharedTubeMesh.vertices = verts;
        sharedTubeMesh.normals = norms;
        sharedTubeMesh.uv = uvs;
        sharedTubeMesh.triangles = tris;
        sharedTubeMesh.RecalculateBounds();
        return sharedTubeMesh;
    }

    private Material CreateEssenceMaterial(
        Color coreCol,
        Color edgeCol,
        float scrollSpeed,
        Vector2 noiseScale,
        float fresnel,
        float waveAmp,
        float waveFreq,
        float intensity,
        bool sphereMode)
    {
        if (!searchedEssenceBeamShader || cachedEssenceBeamShader == null)
        {
            searchedEssenceBeamShader = true;
            cachedEssenceBeamShader = Shader.Find("Custom/EssenceBeam_URP");
        }
        Shader sh = cachedEssenceBeamShader;
        Material mat;
        if (sh != null)
        {
            mat = new Material(sh);
            mat.SetColor(CoreColorProp, coreCol);
            mat.SetColor(EdgeColorProp, edgeCol);
            mat.SetFloat(ScrollSpeedProp, scrollSpeed);
            mat.SetVector(NoiseScaleProp, new Vector4(noiseScale.x, noiseScale.y, 0f, 0f));
            mat.SetFloat(FresnelProp, fresnel);
            mat.SetFloat(WaveAmpProp, waveAmp);
            mat.SetFloat(WaveFreqProp, waveFreq);
            mat.SetFloat(IntensityProp, intensity);
            mat.SetFloat(AlphaProp, 1f);
            mat.SetFloat(IsSphereProp, sphereMode ? 1f : 0f);
        }
        else
        {
            Shader fb = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            mat = new Material(fb);
            Color c = new Color(edgeCol.r, edgeCol.g, edgeCol.b, 0.7f);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", c);
        }
        ownedMaterials.Add(mat);
        return mat;
    }

    private Material CreateAdditiveLineMaterial()
    {
        Material m = new Material(ToxicSmokeZone.GetSharedSporeAdditiveMaterial());
        ownedMaterials.Add(m);
        return m;
    }

    // =========================================================================
    // FASE 1: CARREGAMENTO NAS MÃOS
    // =========================================================================

    public void BeginCharge(Vector3 handsPos, Vector3 bossGroundPos)
    {
        groundY = bossGroundPos.y;

        chargeRoot = new GameObject("EssenceChargeRoot");
        chargeRoot.transform.SetParent(transform, false);
        chargeRoot.transform.position = handsPos;

        // 1. Núcleo branco-dourado incandescente
        GameObject core = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        core.name = "ChargeCore";
        Destroy(core.GetComponent<Collider>());
        core.transform.SetParent(chargeRoot.transform, false);
        core.transform.localScale = Vector3.one * 0.2f;
        chargeCoreTf = core.transform;
        Renderer coreR = core.GetComponent<Renderer>();
        coreR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        coreR.material = CreateEssenceMaterial(
            new Color(3.0f, 2.8f, 1.8f, 1f),
            new Color(2.4f, 1.8f, 0.25f, 1f),
            scrollSpeed: 3.5f,
            noiseScale: new Vector2(4f, 4f),
            fresnel: 0.7f,
            waveAmp: 0.03f,
            waveFreq: 10f,
            intensity: 1.5f,
            sphereMode: true);

        // 2. Casca externa de plasma solar fervendo
        GameObject plasma = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        plasma.name = "ChargePlasmaShell";
        Destroy(plasma.GetComponent<Collider>());
        plasma.transform.SetParent(chargeRoot.transform, false);
        plasma.transform.localScale = Vector3.one * 0.35f;
        chargePlasmaTf = plasma.transform;
        Renderer plR = plasma.GetComponent<Renderer>();
        plR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        plR.material = CreateEssenceMaterial(
            new Color(2.2f, 1.9f, 0.45f, 1f),
            new Color(1.9f, 0.95f, 0.05f, 1f),
            scrollSpeed: 5.5f,
            noiseScale: new Vector2(5f, 5f),
            fresnel: 1.8f,
            waveAmp: 0.08f,
            waveFreq: 14f,
            intensity: 1.25f,
            sphereMode: true);

        // 3. Três anéis orbitais girando em 3 eixos ao redor da esfera nas mãos
        Material lineMat = CreateAdditiveLineMaterial();
        for (int i = 0; i < orbitalRings.Length; i++)
        {
            GameObject rGo = new GameObject($"ChargeOrbitalRing_{i}");
            rGo.transform.SetParent(chargeRoot.transform, false);
            LineRenderer lr = rGo.AddComponent<LineRenderer>();
            const int segs = 32;
            lr.positionCount = segs;
            lr.loop = true;
            lr.useWorldSpace = false;
            lr.startWidth = 0.09f;
            lr.endWidth = 0.09f;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.material = lineMat;
            Color c = i == 0 ? new Color(1f, 0.98f, 0.65f, 0.95f) : new Color(1f, 0.78f, 0.12f, 0.75f);
            lr.startColor = c;
            lr.endColor = c;
            for (int s = 0; s < segs; s++)
            {
                float a = (s / (float)segs) * Mathf.PI * 2f;
                lr.SetPosition(s, new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f));
            }
            rGo.transform.localRotation = Quaternion.Euler(i * 55f, i * 65f, i * 35f);
            orbitalRings[i] = rGo.transform;
        }

        // 4. Quatro arcos elétricos dourados convergindo para dentro das mãos
        for (int i = 0; i < chargeArcs.Length; i++)
        {
            GameObject aGo = new GameObject($"ChargeLightningArc_{i}");
            aGo.transform.SetParent(chargeRoot.transform, false);
            LineRenderer lr = aGo.AddComponent<LineRenderer>();
            lr.positionCount = 9;
            lr.useWorldSpace = true;
            lr.startWidth = 0.14f;
            lr.endWidth = 0.03f;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.material = lineMat;
            lr.startColor = new Color(1f, 0.98f, 0.75f, 0.95f);
            lr.endColor = new Color(1f, 0.70f, 0.05f, 0.15f);
            chargeArcs[i] = lr;
        }

        // 5. Partículas de Essência sugadas da arena para dentro da esfera!
        GameObject suckGo = new GameObject("ChargeVortexParticles");
        suckGo.transform.SetParent(chargeRoot.transform, false);
        chargeSuckPs = suckGo.AddComponent<ParticleSystem>();
        var sMain = chargeSuckPs.main;
        sMain.loop = true;
        sMain.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.75f);
        sMain.startSpeed = new ParticleSystem.MinMaxCurve(-9.5f, -5.5f);
        sMain.startSize = new ParticleSystem.MinMaxCurve(0.14f, 0.42f);
        sMain.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.98f, 0.55f, 0.95f), new Color(1f, 0.72f, 0.06f, 0.85f));
        sMain.maxParticles = 180;
        var sEm = chargeSuckPs.emission;
        sEm.rateOverTime = 120f;
        var sShape = chargeSuckPs.shape;
        sShape.shapeType = ParticleSystemShapeType.Sphere;
        sShape.radius = 5.4f;
        sShape.radiusThickness = 0.25f;
        var sRend = suckGo.GetComponent<ParticleSystemRenderer>();
        sRend.renderMode = ParticleSystemRenderMode.Stretch;
        sRend.lengthScale = 3.2f;
        sRend.material = ToxicSmokeZone.GetSharedSporeAdditiveMaterial();
        chargeSuckPs.Play();

        // 6. Poeira & onda de pressão no chão sob os pés do Boss
        groundChargeRingGo = new GameObject("ChargeGroundPressure");
        groundChargeRingGo.transform.SetParent(transform, false);
        groundChargeRingGo.transform.position = bossGroundPos + Vector3.up * 0.12f;
        groundChargeDustPs = groundChargeRingGo.AddComponent<ParticleSystem>();
        var gMain = groundChargeDustPs.main;
        gMain.loop = true;
        gMain.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 1.0f);
        gMain.startSpeed = new ParticleSystem.MinMaxCurve(2.2f, 5.2f);
        gMain.startSize = new ParticleSystem.MinMaxCurve(0.65f, 1.55f);
        gMain.simulationSpace = ParticleSystemSimulationSpace.World;
        gMain.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.86f, 0.28f, 0.42f), new Color(0.65f, 0.48f, 0.18f, 0.28f));
        gMain.maxParticles = 60;
        var gEm = groundChargeDustPs.emission;
        gEm.rateOverTime = 38f;
        var gShape = groundChargeDustPs.shape;
        gShape.shapeType = ParticleSystemShapeType.Circle;
        gShape.radius = 2.6f;
        gShape.rotation = new Vector3(-90f, 0f, 0f);
        var gRend = groundChargeRingGo.GetComponent<ParticleSystemRenderer>();
        gRend.material = ToxicSmokeZone.GetSharedSmokeParticleMaterial();
        groundChargeDustPs.Play();

        // 7. Luz solar dinâmica
        chargeLight = chargeRoot.AddComponent<Light>();
        chargeLight.type = LightType.Point;
        chargeLight.color = new Color(1f, 0.88f, 0.22f);
        chargeLight.range = 22f;
        chargeLight.intensity = 3f;
    }

    public void UpdateCharge(Vector3 handsPos, Vector3 bossGroundPos, float progress01)
    {
        if (chargeRoot == null) return;
        float t = Mathf.Clamp01(progress01);
        chargeRoot.transform.position = handsPos;
        if (groundChargeRingGo != null) groundChargeRingGo.transform.position = bossGroundPos + Vector3.up * 0.12f;

        float pulse = 1f + 0.14f * Mathf.Sin(Time.time * (18f + t * 32f));
        float coreSize = Mathf.Lerp(0.22f, 1.38f, t) * pulse;
        if (chargeCoreTf != null) chargeCoreTf.localScale = Vector3.one * coreSize;
        if (chargePlasmaTf != null)
        {
            chargePlasmaTf.localScale = Vector3.one * (coreSize * 1.65f);
            chargePlasmaTf.Rotate(new Vector3(110f, 180f, 75f) * Time.deltaTime, Space.Self);
        }

        float ringSpeed = Mathf.Lerp(140f, 620f, t);
        for (int i = 0; i < orbitalRings.Length; i++)
        {
            if (orbitalRings[i] == null) continue;
            float ringRad = Mathf.Lerp(0.55f, 1.55f + i * 0.32f, t) * (1f + 0.08f * Mathf.Sin(Time.time * 16f + i));
            orbitalRings[i].localScale = Vector3.one * ringRad;
            Vector3 axis = i == 0 ? Vector3.up : (i == 1 ? new Vector3(1f, 0.5f, 0.3f) : new Vector3(-0.4f, 0.7f, 1f));
            orbitalRings[i].Rotate(axis.normalized, ringSpeed * (i % 2 == 0 ? 1f : -1.2f) * Time.deltaTime, Space.Self);
        }

        if (chargeLight != null) chargeLight.intensity = Mathf.Lerp(3.5f, 22f, t);

        // Atualiza arcos elétricos dourados convergindo nas mãos a 28Hz
        arcRefreshTimer -= Time.deltaTime;
        if (arcRefreshTimer <= 0f)
        {
            arcRefreshTimer = 0.036f;
            float arcReach = Mathf.Lerp(1.6f, 4.4f, t);
            for (int i = 0; i < chargeArcs.Length; i++)
            {
                LineRenderer lr = chargeArcs[i];
                if (lr == null) continue;
                Vector3 outerPt = handsPos + Random.onUnitSphere * arcReach;
                if (outerPt.y < bossGroundPos.y + 0.15f) outerPt.y = bossGroundPos.y + 0.15f;
                FillJaggedArc(lr, handsPos, outerPt, jitter: Mathf.Lerp(0.18f, 0.55f, t));
            }
        }
    }

    public void ShowLockedDangerCorridor(Vector3 groundOrigin, Vector3 lockedDir, float length, float width)
    {
        if (guideRoot != null) return;

        lockedDir.y = 0f;
        if (lockedDir.sqrMagnitude < 0.001f) lockedDir = Vector3.forward;
        lockedDir.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, lockedDir).normalized;

        guideRoot = new GameObject("EssenceBeamDangerCorridor");
        guideRoot.transform.SetParent(transform, false);

        Material lineMat = CreateAdditiveLineMaterial();
        float halfW = width * 0.5f;
        Vector3 p0 = groundOrigin + Vector3.up * 0.14f + lockedDir * 1.0f;
        Vector3 p1 = groundOrigin + Vector3.up * 0.14f + lockedDir * length;

        guideCenterLr = CreateGuideRail(guideRoot.transform, "GuideCenter", lineMat, width * 0.85f, new Color(1f, 0.86f, 0.14f, 0.22f), new Color(1f, 0.72f, 0.05f, 0.05f), p0, p1);
        guideLeftLr = CreateGuideRail(guideRoot.transform, "GuideLeft", lineMat, 0.18f, new Color(1f, 0.98f, 0.45f, 0.95f), new Color(1f, 0.82f, 0.12f, 0.20f), p0 - right * halfW, p1 - right * halfW);
        guideRightLr = CreateGuideRail(guideRoot.transform, "GuideRight", lineMat, 0.18f, new Color(1f, 0.98f, 0.45f, 0.95f), new Color(1f, 0.82f, 0.12f, 0.20f), p0 + right * halfW, p1 + right * halfW);
    }

    private LineRenderer CreateGuideRail(Transform parent, string name, Material mat, float w, Color c0, Color c1, Vector3 a, Vector3 b)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        LineRenderer lr = go.AddComponent<LineRenderer>();
        lr.positionCount = 2;
        lr.useWorldSpace = true;
        lr.startWidth = w;
        lr.endWidth = w;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.material = mat;
        lr.startColor = c0;
        lr.endColor = c1;
        lr.SetPosition(0, a);
        lr.SetPosition(1, b);
        return lr;
    }

    public void UpdateDangerCorridorPulse(float pulse01)
    {
        if (guideCenterLr == null) return;
        float flash = 0.55f + 0.45f * Mathf.Sin(Time.time * 38f);
        Color railCol = Color.Lerp(new Color(1f, 0.85f, 0.12f, 0.9f), new Color(1f, 1f, 0.85f, 1f), flash * pulse01);
        if (guideLeftLr != null) { guideLeftLr.startColor = railCol; guideLeftLr.endColor = new Color(railCol.r, railCol.g, railCol.b, 0.25f); }
        if (guideRightLr != null) { guideRightLr.startColor = railCol; guideRightLr.endColor = new Color(railCol.r, railCol.g, railCol.b, 0.25f); }
        guideCenterLr.startColor = new Color(1f, 0.90f, 0.18f, Mathf.Lerp(0.14f, 0.34f, flash));
    }

    // =========================================================================
    // FASE 2: DISPARO DO KAMEHAMEHA AMARELO
    // =========================================================================

    public void BeginFire(Vector3 origin, Vector3 dir, float maxLength, float width)
    {
        if (guideRoot != null) { Destroy(guideRoot); guideRoot = null; }
        if (chargeSuckPs != null) chargeSuckPs.Stop(true, ParticleSystemStopBehavior.StopEmitting);

        activeBeamMaxLength = maxLength;
        activeBeamWidth = width;
        currentBeamActualLength = maxLength;

        beamRoot = new GameObject("EssenceKamehamehaBeamRoot");
        beamRoot.transform.SetParent(transform, false);
        beamRoot.transform.position = origin;
        beamRoot.transform.rotation = Quaternion.LookRotation(dir, Vector3.up);

        Mesh tubeMesh = GetSharedTubeMesh();

        // 1. Esfera explosiva na origem (Muzzle Flare)
        GameObject muzzle = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        muzzle.name = "MuzzleFlareSphere";
        Destroy(muzzle.GetComponent<Collider>());
        muzzle.transform.SetParent(beamRoot.transform, false);
        muzzle.transform.localPosition = Vector3.zero;
        muzzle.transform.localScale = Vector3.one * (width * 0.92f);
        muzzleSphereTf = muzzle.transform;
        Renderer mR = muzzle.GetComponent<Renderer>();
        mR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mR.material = CreateEssenceMaterial(
            new Color(3.2f, 3.0f, 1.9f, 1f),
            new Color(2.4f, 1.6f, 0.12f, 1f),
            scrollSpeed: 8f,
            noiseScale: new Vector2(4f, 4f),
            fresnel: 1.1f,
            waveAmp: 0.08f,
            waveFreq: 14f,
            intensity: 1.6f,
            sphereMode: true);

        // 2. Três tubos concêntricos de plasma animado com shader Custom/EssenceBeam_URP!
        float[] radii = new float[] { width * 0.40f, width * 0.78f, width * 1.18f };
        float[] speeds = new float[] { 12.0f, 7.8f, 5.2f };
        float[] fresnels = new float[] { 0.85f, 1.55f, 2.35f };
        float[] waves = new float[] { 0.015f, 0.055f, 0.115f };
        float[] intensities = new float[] { 1.75f, 1.35f, 0.95f };
        Color[] cores = new Color[]
        {
            new Color(3.2f, 3.1f, 2.3f, 1f),
            new Color(2.6f, 2.2f, 0.65f, 1f),
            new Color(2.2f, 1.45f, 0.12f, 1f)
        };
        Color[] edges = new Color[]
        {
            new Color(2.8f, 2.4f, 0.55f, 1f),
            new Color(2.2f, 1.35f, 0.06f, 1f),
            new Color(1.8f, 0.75f, 0.02f, 1f)
        };

        for (int i = 0; i < 3; i++)
        {
            GameObject tGo = new GameObject($"PlasmaTube_{i}");
            tGo.transform.SetParent(beamRoot.transform, false);
            tGo.transform.localPosition = Vector3.zero;
            tGo.transform.localRotation = Quaternion.identity;
            tGo.transform.localScale = new Vector3(radii[i], radii[i], currentBeamActualLength);

            MeshFilter mf = tGo.AddComponent<MeshFilter>();
            mf.sharedMesh = tubeMesh;
            MeshRenderer mr = tGo.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            beamMats[i] = CreateEssenceMaterial(cores[i], edges[i], speeds[i], new Vector2(3.5f + i * 1.2f, 5.5f + i * 2.0f), fresnels[i], waves[i], 28f + i * 8f, intensities[i], sphereMode: false);
            mr.sharedMaterial = beamMats[i];
            beamTubes[i] = tGo.transform;
        }

        // 3. Dupla hélice giratória (Twin Energy Spirals!) ao redor do feixe
        Material lineMat = CreateAdditiveLineMaterial();
        for (int h = 0; h < 2; h++)
        {
            GameObject hGo = new GameObject($"BeamEnergyHelix_{h}");
            hGo.transform.SetParent(beamRoot.transform, false);
            LineRenderer lr = hGo.AddComponent<LineRenderer>();
            lr.positionCount = 72;
            lr.useWorldSpace = false;
            lr.startWidth = 0.28f;
            lr.endWidth = 0.14f;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.material = lineMat;
            lr.startColor = h == 0 ? new Color(1f, 0.98f, 0.65f, 0.95f) : new Color(1f, 0.76f, 0.10f, 0.85f);
            lr.endColor = new Color(1f, 0.72f, 0.08f, 0.25f);
            twinHelices[h] = lr;
        }

        // 4. Três arcos elétricos crepitando ao longo do raio
        for (int a = 0; a < beamArcs.Length; a++)
        {
            GameObject aGo = new GameObject($"BeamCracklingArc_{a}");
            aGo.transform.SetParent(beamRoot.transform, false);
            LineRenderer lr = aGo.AddComponent<LineRenderer>();
            lr.positionCount = 14;
            lr.useWorldSpace = false;
            lr.startWidth = 0.16f;
            lr.endWidth = 0.08f;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.material = lineMat;
            lr.startColor = new Color(1f, 1f, 0.75f, 0.95f);
            lr.endColor = new Color(1f, 0.82f, 0.10f, 0.65f);
            beamArcs[a] = lr;
        }

        // 5. Quatro anéis de choque (Shockwave Rings) que viajam da boca até a ponta do Kamehameha!
        for (int r = 0; r < travelRings.Length; r++)
        {
            GameObject rGo = new GameObject($"BeamShockRing_{r}");
            rGo.transform.SetParent(beamRoot.transform, false);
            LineRenderer lr = rGo.AddComponent<LineRenderer>();
            const int segs = 28;
            lr.positionCount = segs;
            lr.loop = true;
            lr.useWorldSpace = false;
            lr.startWidth = 0.24f;
            lr.endWidth = 0.24f;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.material = lineMat;
            Color c = new Color(1f, 0.96f, 0.45f, 0.92f);
            lr.startColor = c;
            lr.endColor = c;
            for (int s = 0; s < segs; s++)
            {
                float ang = (s / (float)segs) * Mathf.PI * 2f;
                lr.SetPosition(s, new Vector3(Mathf.Cos(ang) * (width * 0.78f), Mathf.Sin(ang) * (width * 0.78f), 0f));
            }
            travelRings[r] = rGo.transform;
            travelRingProgress[r] = r / (float)travelRings.Length;
        }

        // 6. Torrente de faíscas e estilhaços dourados disparando ao longo do feixe!
        GameObject torGo = new GameObject("BeamTorrentSparks");
        torGo.transform.SetParent(beamRoot.transform, false);
        beamTorrentPs = torGo.AddComponent<ParticleSystem>();
        var tMain = beamTorrentPs.main;
        tMain.loop = true;
        tMain.startLifetime = new ParticleSystem.MinMaxCurve(0.65f, 1.05f);
        tMain.startSpeed = new ParticleSystem.MinMaxCurve(75f, 115f);
        tMain.startSize = new ParticleSystem.MinMaxCurve(0.30f, 0.95f);
        tMain.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 1f, 0.70f, 0.98f), new Color(1f, 0.75f, 0.08f, 0.90f));
        tMain.maxParticles = 340;
        var tEm = beamTorrentPs.emission;
        tEm.rateOverTime = 240f;
        var tShape = beamTorrentPs.shape;
        tShape.shapeType = ParticleSystemShapeType.Cone;
        tShape.angle = 3.2f;
        tShape.radius = width * 0.40f;
        var tRend = torGo.GetComponent<ParticleSystemRenderer>();
        tRend.renderMode = ParticleSystemRenderMode.Stretch;
        tRend.lengthScale = 4.5f;
        tRend.material = ToxicSmokeZone.GetSharedSporeAdditiveMaterial();
        beamTorrentPs.Play();

        // 7. Faíscas e poeira dourada subindo do piso ao longo do caminho do raio!
        GameObject scGo = new GameObject("BeamFloorScorch");
        scGo.transform.SetParent(beamRoot.transform, false);
        scGo.transform.localPosition = new Vector3(0f, -1.6f, currentBeamActualLength * 0.5f);
        floorScorchPs = scGo.AddComponent<ParticleSystem>();
        var fMain = floorScorchPs.main;
        fMain.loop = true;
        fMain.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.85f);
        fMain.startSpeed = new ParticleSystem.MinMaxCurve(1.8f, 5.2f);
        fMain.startSize = new ParticleSystem.MinMaxCurve(0.55f, 1.45f);
        fMain.simulationSpace = ParticleSystemSimulationSpace.World;
        fMain.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.85f, 0.25f, 0.55f), new Color(0.85f, 0.45f, 0.08f, 0.35f));
        fMain.maxParticles = 90;
        var fEm = floorScorchPs.emission;
        fEm.rateOverTime = 75f;
        var fShape = floorScorchPs.shape;
        fShape.shapeType = ParticleSystemShapeType.Box;
        fShape.scale = new Vector3(width * 0.85f, 0.25f, currentBeamActualLength);
        var fRend = scGo.GetComponent<ParticleSystemRenderer>();
        fRend.material = ToxicSmokeZone.GetSharedSmokeParticleMaterial();
        floorScorchPs.Play();

        // 8. Explosão contínua na ponta/parede!
        GameObject impGo = new GameObject("BeamImpactExplosion");
        impGo.transform.SetParent(beamRoot.transform, false);
        impGo.transform.localPosition = new Vector3(0f, 0f, currentBeamActualLength);
        impactRootTf = impGo.transform;

        GameObject impOrb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Destroy(impOrb.GetComponent<Collider>());
        impOrb.transform.SetParent(impactRootTf, false);
        impOrb.transform.localScale = Vector3.one * (width * 1.15f);
        Renderer impR = impOrb.GetComponent<Renderer>();
        impR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        impR.material = CreateEssenceMaterial(
            new Color(3.2f, 2.9f, 1.8f, 1f),
            new Color(2.4f, 1.3f, 0.06f, 1f),
            scrollSpeed: 9f,
            noiseScale: new Vector2(5f, 5f),
            fresnel: 1.4f,
            waveAmp: 0.14f,
            waveFreq: 16f,
            intensity: 1.55f,
            sphereMode: true);

        impactSparksPs = impGo.AddComponent<ParticleSystem>();
        var iMain = impactSparksPs.main;
        iMain.loop = true;
        iMain.startLifetime = new ParticleSystem.MinMaxCurve(0.32f, 0.72f);
        iMain.startSpeed = new ParticleSystem.MinMaxCurve(6.0f, 16.0f);
        iMain.startSize = new ParticleSystem.MinMaxCurve(0.22f, 0.65f);
        iMain.gravityModifier = 0.75f;
        iMain.simulationSpace = ParticleSystemSimulationSpace.World;
        iMain.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.98f, 0.60f, 1f), new Color(1f, 0.65f, 0.05f, 0.9f));
        iMain.maxParticles = 140;
        var iEm = impactSparksPs.emission;
        iEm.rateOverTime = 110f;
        var iShape = impactSparksPs.shape;
        iShape.shapeType = ParticleSystemShapeType.Sphere;
        iShape.radius = width * 0.35f;
        var iRend = impGo.GetComponent<ParticleSystemRenderer>();
        iRend.renderMode = ParticleSystemRenderMode.Stretch;
        iRend.lengthScale = 3.0f;
        iRend.material = ToxicSmokeZone.GetSharedSporeAdditiveMaterial();
        impactSparksPs.Play();

        // 9. Luzes douradas iluminando o meio e o impacto
        GameObject midLightGo = new GameObject("BeamMidLight");
        midLightGo.transform.SetParent(beamRoot.transform, false);
        midLightGo.transform.localPosition = new Vector3(0f, 0.5f, currentBeamActualLength * 0.45f);
        midLight = midLightGo.AddComponent<Light>();
        midLight.type = LightType.Point;
        midLight.color = new Color(1f, 0.88f, 0.22f);
        midLight.range = 24f;
        midLight.intensity = 16f;

        impactLight = impGo.AddComponent<Light>();
        impactLight.type = LightType.Point;
        impactLight.color = new Color(1f, 0.82f, 0.16f);
        impactLight.range = 20f;
        impactLight.intensity = 18f;
    }

    public void UpdateFire(Vector3 origin, Vector3 lockedDir, float normalizedFireTime)
    {
        if (beamRoot == null) return;

        // O blast dispara rasgando o mapa inteiro sem limites (avança em alta velocidade nos primeiros 12% do disparo!)
        float shootOutProgress = Mathf.Clamp01(normalizedFireTime / 0.12f);
        float easedShoot = 1f - Mathf.Pow(1f - shootOutProgress, 2f);
        currentBeamActualLength = Mathf.Lerp(4.0f, activeBeamMaxLength, easedShoot);

        beamRoot.transform.position = origin;
        beamRoot.transform.rotation = Quaternion.LookRotation(lockedDir, Vector3.up);
        if (chargeRoot != null) chargeRoot.transform.position = origin;

        // Envelope dramático: dispara explosivo em 0.08s, pulsa forte, e afina suavemente no final
        float env = normalizedFireTime < 0.08f
            ? Mathf.SmoothStep(0.25f, 1.15f, normalizedFireTime / 0.08f)
            : (normalizedFireTime > 0.80f ? Mathf.SmoothStep(1f, 0f, (normalizedFireTime - 0.80f) / 0.20f) : 1.0f);
        float jitter = 1f + 0.09f * Mathf.Sin(Time.time * 58f);

        float[] baseRadii = new float[] { activeBeamWidth * 0.40f, activeBeamWidth * 0.78f, activeBeamWidth * 1.18f };
        for (int i = 0; i < 3; i++)
        {
            if (beamTubes[i] != null)
            {
                float r = baseRadii[i] * env * (i == 0 ? 1f : jitter);
                beamTubes[i].localScale = new Vector3(r, r, currentBeamActualLength);
            }
            if (beamMats[i] != null && beamMats[i].HasProperty(AlphaProp))
            {
                beamMats[i].SetFloat(AlphaProp, Mathf.Clamp01(env * 1.25f));
            }
        }

        if (muzzleSphereTf != null)
            muzzleSphereTf.localScale = Vector3.one * (activeBeamWidth * 0.95f * env * jitter);

        if (impactRootTf != null)
        {
            impactRootTf.localPosition = new Vector3(0f, 0f, currentBeamActualLength);
            impactRootTf.localScale = Vector3.one * Mathf.Clamp(env * jitter * 1.25f, 0.05f, 1.6f);
        }

        if (floorScorchPs != null)
        {
            float floorLocalY = groundY - origin.y + 0.15f;
            floorScorchPs.transform.localPosition = new Vector3(0f, floorLocalY, currentBeamActualLength * 0.5f);
        }

        // Atualiza dupla hélice girando rápido ao longo de toda a extensão do mapa!
        float spin = Time.time * 18f;
        for (int h = 0; h < 2; h++)
        {
            LineRenderer lr = twinHelices[h];
            if (lr == null) continue;
            int count = lr.positionCount;
            float phaseOffset = h * Mathf.PI;
            float helixRad = activeBeamWidth * 0.54f * env;
            lr.startWidth = 0.30f * env;
            lr.endWidth = 0.14f * env;
            for (int p = 0; p < count; p++)
            {
                float frac = p / (float)(count - 1);
                float z = frac * currentBeamActualLength;
                float ang = frac * Mathf.PI * 24f - spin + phaseOffset;
                lr.SetPosition(p, new Vector3(Mathf.Cos(ang) * helixRad, Mathf.Sin(ang) * helixRad, z));
            }
        }

        // Anéis de choque viajando em alta velocidade pela extensão do raio!
        for (int r = 0; r < travelRings.Length; r++)
        {
            if (travelRings[r] == null) continue;
            travelRingProgress[r] = (travelRingProgress[r] + Time.deltaTime * 2.4f) % 1.0f;
            float p = travelRingProgress[r];
            travelRings[r].localPosition = new Vector3(0f, 0f, p * currentBeamActualLength);
            float scale = Mathf.Lerp(0.55f, 1.45f, p) * env;
            travelRings[r].localScale = new Vector3(scale, scale, 1f);
        }

        // Arcos elétricos crepitando ao longo do feixe
        arcRefreshTimer -= Time.deltaTime;
        if (arcRefreshTimer <= 0f)
        {
            arcRefreshTimer = 0.04f;
            for (int a = 0; a < beamArcs.Length; a++)
            {
                LineRenderer lr = beamArcs[a];
                if (lr == null) continue;
                int count = lr.positionCount;
                float baseAng = Random.Range(0f, Mathf.PI * 2f);
                float arcRad = activeBeamWidth * 0.62f * env;
                lr.startWidth = 0.18f * env;
                lr.endWidth = 0.08f * env;
                for (int p = 0; p < count; p++)
                {
                    float frac = p / (float)(count - 1);
                    float ang = baseAng + frac * 3.5f + Random.Range(-0.45f, 0.45f);
                    float rad = arcRad * Random.Range(0.75f, 1.35f);
                    lr.SetPosition(p, new Vector3(Mathf.Cos(ang) * rad, Mathf.Sin(ang) * rad, frac * currentBeamActualLength));
                }
            }
        }

        if (midLight != null) midLight.intensity = 18f * env;
        if (impactLight != null) impactLight.intensity = 20f * env;
        if (chargeLight != null) chargeLight.intensity = 22f * env;
    }

    public void StopAndDissipate()
    {
        if (guideRoot != null) { Destroy(guideRoot); guideRoot = null; }
        if (chargeRoot != null) { Destroy(chargeRoot); chargeRoot = null; }
        if (groundChargeRingGo != null)
        {
            if (groundChargeDustPs != null) groundChargeDustPs.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            Destroy(groundChargeRingGo, 1.0f);
            groundChargeRingGo = null;
        }
        if (beamRoot != null)
        {
            // Desacopla partículas finais para dissiparem no ar sem corte seco
            DetachParticles(beamTorrentPs);
            DetachParticles(floorScorchPs);
            DetachParticles(impactSparksPs);
            Destroy(beamRoot);
            beamRoot = null;
        }
        Destroy(gameObject, 1.2f);
    }

    private void DetachParticles(ParticleSystem ps)
    {
        if (ps == null) return;
        ps.transform.SetParent(null);
        ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        Destroy(ps.gameObject, 1.1f);
    }

    private float ResolveBeamWallLength(Vector3 origin, Vector3 dir, float maxLen)
    {
        RaycastHit[] hits = Physics.RaycastAll(origin, dir, maxLen, Physics.AllLayers, QueryTriggerInteraction.Ignore);
        float closest = maxLen;
        for (int i = 0; i < hits.Length; i++)
        {
            Collider c = hits[i].collider;
            if (c == null) continue;
            if (c.CompareTag("Player") || c.CompareTag("Enemy") || c.CompareTag("Boss")) continue;
            if (c.transform.root.CompareTag("Player") || c.transform.root.CompareTag("Enemy") || c.transform.root.CompareTag("Boss")) continue;
            if (hits[i].distance < closest && hits[i].distance > 1.5f)
            {
                closest = hits[i].distance;
            }
        }
        return closest;
    }

    private static void FillJaggedArc(LineRenderer lr, Vector3 a, Vector3 b, float jitter)
    {
        int count = lr.positionCount;
        for (int i = 0; i < count; i++)
        {
            float t = i / (float)(count - 1);
            Vector3 pt = Vector3.Lerp(a, b, t);
            if (i > 0 && i < count - 1)
            {
                pt += Random.insideUnitSphere * jitter;
            }
            lr.SetPosition(i, pt);
        }
    }

    private void OnDestroy()
    {
        for (int i = 0; i < ownedMaterials.Count; i++)
        {
            if (ownedMaterials[i] != null) Destroy(ownedMaterials[i]);
        }
        ownedMaterials.Clear();
    }
}
