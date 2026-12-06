using UnityEngine;

/// <summary>
/// Projétil da Cuspida Ácida 2.0 (e Cápsula de Miasma) — arco parabólico viscoso com visual orgânico em camadas,
/// gotículas pingando em voo, rastro de vapor tóxico, explosão líquida no impacto e criação de AcidPuddle / ToxicSmokeZone.
/// Continua herdando de ShieldProjectile (100% refletível pelo escudo do Bumerangue!).
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class AcidSpitProjectile : ShieldProjectile
{
    [Tooltip("Prefab da AcidPuddle instanciada ao aterrissar (fallback se não houver AcidPuddleSpawner na cena).")]
    public GameObject acidPuddlePrefab;

    [Tooltip("Segundos até auto-destruição caso nunca atinja o chão.")]
    public float lifetime = 6f;

    [Header("Impacto Ácido")]
    [Tooltip("Dano direto da explosão ácida ao atingir o jogador ou o solo.")]
    public int impactDamage = 22;
    [Tooltip("Raio (m) do respingo ácido na aterrissagem.")]
    public float splashRadius = 2.0f;
    [Tooltip("Se verdadeiro, cria uma AcidPuddle persistente ao pousar.")]
    public bool spawnPuddleOnImpact = true;

    [Header("Nuvem de Miasma (Smoke Tóxica)")]
    [Tooltip("Se verdadeiro, explode também em uma ToxicSmokeZone ao aterrissar.")]
    public bool spawnSmokeOnImpact = false;
    [Tooltip("Estilo visual de Cápsula de Miasma (núcleo roxo-esmeralda maior e fumaça densa).")]
    public bool isMiasmaBomb = false;
    [Tooltip("Raio da ToxicSmokeZone gerada no impacto.")]
    public float smokeRadius = 3.8f;
    [Tooltip("Duração (s) da ToxicSmokeZone gerada no impacto.")]
    public float smokeDuration = 8.0f;

    [Header("VFX")]
    [Tooltip("Particle System de rastro (opcional).")]
    public GameObject trailVFXPrefab;
    [Tooltip("Multiplicador visual do glóbulo ácido.")]
    public float visualScale = 1.0f;

    [Min(1)] public int reflectedDamage = 18;
    protected override int ReflectedDamage => reflectedDamage;
    protected override void Redirect(Vector3 aim)
    {
        rb.useGravity = false;
        rb.linearVelocity = aim * Mathf.Max(14f, rb.linearVelocity.magnitude);
        transform.forward = aim;
    }

    private Rigidbody rb;
    private bool hasLanded = false;
    private float spawnTime;
    private float groundY;

    private GameObject spawnedTrail;
    private Transform visualRoot;
    private Transform outerShellTransform;
    private ParticleSystem dripPs;
    private ParticleSystem vaporPs;
    private Light glowLight;
    private GameObject landingWarningRing;

    private Color primaryColor = new Color(0.26f, 1f, 0.24f, 1f);
    private Color secondaryColor = new Color(0.08f, 0.72f, 0.18f, 1f);

    // Cache estático de materiais e spawner — zero vazamento de Material e zero FindFirstObjectByType por disparo!
    private static Material sharedAcidCoreMat;
    private static Material sharedMiasmaCoreMat;
    private static Material sharedAcidShellMat;
    private static Material sharedMiasmaShellMat;
    private static AcidPuddleSpawner cachedPuddleSpawner;
    private static readonly Collider[] sharedSplashOverlapBuf = new Collider[24];

    private static Material GetSharedGlobCoreMaterial(bool miasma, Color col)
    {
        if (miasma && sharedMiasmaCoreMat != null) return sharedMiasmaCoreMat;
        if (!miasma && sharedAcidCoreMat != null) return sharedAcidCoreMat;

        Shader litSh = Shader.Find("Universal Render Pipeline/Lit")
                    ?? Shader.Find("Universal Render Pipeline/Simple Lit")
                    ?? Shader.Find("Standard");
        Material mat = new Material(litSh);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", col);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", col);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.92f);
        mat.EnableKeyword("_EMISSION");
        mat.SetColor("_EmissionColor", col * 2.2f);
        if (miasma) sharedMiasmaCoreMat = mat;
        else sharedAcidCoreMat = mat;
        return mat;
    }

    private static Material GetSharedGlobShellMaterial(bool miasma, Color col)
    {
        if (miasma && sharedMiasmaShellMat != null) return sharedMiasmaShellMat;
        if (!miasma && sharedAcidShellMat != null) return sharedAcidShellMat;

        Shader unlitSh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
        Material mat = new Material(unlitSh);
        Color shellCol = new Color(col.r, col.g, col.b, 0.42f);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", shellCol);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", shellCol);
        if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
        if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
        if (mat.HasProperty("_SrcBlend")) mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        if (mat.HasProperty("_DstBlend")) mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.One);
        mat.renderQueue = 3100;
        if (miasma) sharedMiasmaShellMat = mat;
        else sharedAcidShellMat = mat;
        return mat;
    }

    void Awake()
    {
        rb = GetComponent<Rigidbody>();

        if (GetComponent<Collider>() == null)
        {
            SphereCollider sc = gameObject.AddComponent<SphereCollider>();
            sc.radius = 0.24f;
            sc.isTrigger = false;
        }
    }

    /// <summary>
    /// Constrói o visual orgânico 2.0 do projétil (chamado no Launch após isMiasmaBomb/visualScale serem configurados).
    /// </summary>
    private void EnsureOrganicVisuals()
    {
        if (visualRoot != null) return;

        if (isMiasmaBomb)
        {
            primaryColor = new Color(0.55f, 0.18f, 0.96f, 1f);
            secondaryColor = new Color(0.20f, 0.96f, 0.36f, 1f);
        }
        else
        {
            primaryColor = new Color(0.32f, 1f, 0.20f, 1f);
            secondaryColor = new Color(0.06f, 0.68f, 0.14f, 1f);
        }

        // Remove qualquer MeshRenderer primitivo solto na raiz para usar nosso glóbulo estilizado
        MeshRenderer rootMr = GetComponent<MeshRenderer>();
        if (rootMr != null) rootMr.enabled = false;

        GameObject vRoot = new GameObject("AcidGlobVisual");
        vRoot.transform.SetParent(transform, false);
        vRoot.transform.localPosition = Vector3.zero;
        visualRoot = vRoot.transform;

        float baseScale = (isMiasmaBomb ? 0.56f : 0.40f) * Mathf.Clamp(visualScale, 0.6f, 2.2f);

        // 1. Núcleo viscoso emissivo (deforma ao longo da velocidade)
        GameObject core = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        core.name = "AcidCore";
        Destroy(core.GetComponent<Collider>());
        core.transform.SetParent(visualRoot, false);
        core.transform.localScale = new Vector3(baseScale * 0.85f, baseScale * 0.85f, baseScale * 1.35f);
        Renderer coreRend = core.GetComponent<Renderer>();
        if (coreRend != null)
        {
            coreRend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            coreRend.receiveShadows = false;
            coreRend.sharedMaterial = GetSharedGlobCoreMaterial(isMiasmaBomb, primaryColor);
        }

        // 2. Casca externa translúcida bioluminescente pulsante
        GameObject shell = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        shell.name = "AcidOuterShell";
        Destroy(shell.GetComponent<Collider>());
        shell.transform.SetParent(visualRoot, false);
        shell.transform.localScale = new Vector3(baseScale * 1.18f, baseScale * 1.18f, baseScale * 1.65f);
        outerShellTransform = shell.transform;
        Renderer shellRend = shell.GetComponent<Renderer>();
        if (shellRend != null)
        {
            shellRend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            shellRend.receiveShadows = false;
            shellRend.sharedMaterial = GetSharedGlobShellMaterial(isMiasmaBomb, secondaryColor);
        }

        // 3. Luz dinâmica acompanhando o projétil
        GameObject lightGo = new GameObject("AcidGlowLight");
        lightGo.transform.SetParent(visualRoot, false);
        glowLight = lightGo.AddComponent<Light>();
        glowLight.type = LightType.Point;
        glowLight.color = primaryColor;
        glowLight.range = isMiasmaBomb ? 6.5f : 4.5f;
        glowLight.intensity = isMiasmaBomb ? 4.5f : 3.2f;

        // 4. Rastro customizado ou conjunto de partículas viscosas + vapor em voo
        if (trailVFXPrefab != null)
        {
            spawnedTrail = Instantiate(trailVFXPrefab, transform);
            spawnedTrail.transform.localPosition = Vector3.zero;
        }
        CreateInFlightParticles(baseScale);
        CreateSleekTrail(baseScale);
    }

    private void CreateInFlightParticles(float baseScale)
    {
        // A. Gotículas ácidas pingando durante o arco parabólico
        GameObject dripGo = new GameObject("AcidDripParticles");
        dripGo.transform.SetParent(transform, false);
        dripPs = dripGo.AddComponent<ParticleSystem>();
        var dMain = dripPs.main;
        dMain.loop = true;
        dMain.startLifetime = new ParticleSystem.MinMaxCurve(0.28f, 0.55f);
        dMain.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 2.0f);
        dMain.startSize = new ParticleSystem.MinMaxCurve(baseScale * 0.22f, baseScale * 0.45f);
        dMain.gravityModifier = 0.85f;
        dMain.simulationSpace = ParticleSystemSimulationSpace.World;
        dMain.startColor = new ParticleSystem.MinMaxGradient(primaryColor, secondaryColor);
        dMain.maxParticles = 60;

        var dEm = dripPs.emission;
        dEm.rateOverTime = isMiasmaBomb ? 42f : 32f;

        var dShape = dripPs.shape;
        dShape.shapeType = ParticleSystemShapeType.Sphere;
        dShape.radius = baseScale * 0.45f;

        var dSize = dripPs.sizeOverLifetime;
        dSize.enabled = true;
        dSize.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0.1f)));

        var dRend = dripGo.GetComponent<ParticleSystemRenderer>();
        dRend.renderMode = ParticleSystemRenderMode.Billboard;
        dRend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        dRend.material = ToxicSmokeZone.GetSharedSporeAdditiveMaterial();

        // B. Vapor tóxico suave acompanhando o voo
        GameObject vapGo = new GameObject("AcidVaporTrail");
        vapGo.transform.SetParent(transform, false);
        vaporPs = vapGo.AddComponent<ParticleSystem>();
        var vMain = vaporPs.main;
        vMain.loop = true;
        vMain.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.78f);
        vMain.startSpeed = new ParticleSystem.MinMaxCurve(0.15f, 0.55f);
        vMain.startSize = new ParticleSystem.MinMaxCurve(baseScale * 1.1f, baseScale * 2.1f);
        vMain.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        vMain.simulationSpace = ParticleSystemSimulationSpace.World;
        vMain.startColor = new ParticleSystem.MinMaxGradient(
            new Color(primaryColor.r, primaryColor.g, primaryColor.b, 0.42f),
            new Color(secondaryColor.r, secondaryColor.g, secondaryColor.b, 0.26f));
        vMain.maxParticles = 45;

        var vEm = vaporPs.emission;
        vEm.rateOverTime = isMiasmaBomb ? 28f : 20f;

        var vShape = vaporPs.shape;
        vShape.shapeType = ParticleSystemShapeType.Sphere;
        vShape.radius = baseScale * 0.35f;

        var vCol = vaporPs.colorOverLifetime;
        vCol.enabled = true;
        Gradient vg = new Gradient();
        vg.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0.65f, 0f), new GradientAlphaKey(0f, 1f) });
        vCol.color = new ParticleSystem.MinMaxGradient(vg);

        var vSize = vaporPs.sizeOverLifetime;
        vSize.enabled = true;
        vSize.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.55f), new Keyframe(1f, 1.55f)));

        var vRend = vapGo.GetComponent<ParticleSystemRenderer>();
        vRend.renderMode = ParticleSystemRenderMode.Billboard;
        vRend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        vRend.material = ToxicSmokeZone.GetSharedSmokeParticleMaterial();
    }

    private void CreateSleekTrail(float baseScale)
    {
        TrailRenderer trail = GetComponent<TrailRenderer>();
        if (trail == null) trail = gameObject.AddComponent<TrailRenderer>();
        trail.time = 0.28f;
        trail.startWidth = baseScale * 0.65f;
        trail.endWidth = 0f;
        trail.minVertexDistance = 0.08f;
        trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        trail.receiveShadows = false;
        trail.material = ToxicSmokeZone.GetSharedSporeAdditiveMaterial();

        Gradient g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(primaryColor, 0f), new GradientColorKey(secondaryColor, 1f) },
            new[] { new GradientAlphaKey(0.88f, 0f), new GradientAlphaKey(0f, 1f) }
        );
        trail.colorGradient = g;
    }

    private void DetachParticleSystem(ParticleSystem ps)
    {
        if (ps == null) return;
        ps.transform.SetParent(null);
        ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        Destroy(ps.gameObject, ps.main.startLifetime.constantMax + 0.5f);
    }

    private void DetachTrail()
    {
        DetachParticleSystem(dripPs);
        DetachParticleSystem(vaporPs);
        dripPs = null;
        vaporPs = null;

        if (landingWarningRing != null)
        {
            Destroy(landingWarningRing);
            landingWarningRing = null;
        }

        if (spawnedTrail == null) return;
        spawnedTrail.transform.SetParent(null);
        ParticleSystem ps = spawnedTrail.GetComponent<ParticleSystem>();
        if (ps != null)
        {
            ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            Destroy(spawnedTrail, ps.main.duration + ps.main.startLifetime.constantMax);
        }
        else
        {
            Destroy(spawnedTrail, 1f);
        }
    }

    void Update()
    {
        if (hasLanded) return;

        // Deforma e alinha o glóbulo orgânico na direção do movimento parabólico
        if (visualRoot != null && rb != null)
        {
            Vector3 vel = rb.linearVelocity;
            if (vel.sqrMagnitude > 0.1f)
            {
                visualRoot.rotation = Quaternion.LookRotation(vel.normalized, Vector3.up);
            }
            float wobble = 1f + 0.14f * Mathf.Sin(Time.time * 22f);
            float invWobble = 1f / Mathf.Sqrt(wobble);
            visualRoot.localScale = new Vector3(invWobble, invWobble, wobble);
            if (outerShellTransform != null)
            {
                float sPulse = 1f + 0.12f * Mathf.Cos(Time.time * 16f);
                outerShellTransform.localRotation = Quaternion.Euler(Time.time * 140f, Time.time * 190f, 0f);
                outerShellTransform.localScale = Vector3.one * ((isMiasmaBomb ? 0.65f : 0.46f) * visualScale * sPulse);
            }
        }

        // Raycast fallback: detecta o chão quando caindo
        if (rb == null || rb.linearVelocity.y >= 0f) return;
        if (Time.time - spawnTime < 0.15f) return;

        if (Physics.Raycast(transform.position, Vector3.down, out RaycastHit hit, 0.45f,
                Physics.AllLayers, QueryTriggerInteraction.Ignore))
        {
            if (!hit.collider.CompareTag("Enemy") && !hit.collider.CompareTag("Player")
                && !hit.collider.transform.root.CompareTag("Enemy"))
            {
                hasLanded = true;
                SpawnPuddle(hit.point);
                Destroy(gameObject);
            }
        }
        else if (transform.position.y <= groundY + 0.12f)
        {
            hasLanded = true;
            SpawnPuddle(new Vector3(transform.position.x, groundY, transform.position.z));
            Destroy(gameObject);
        }
    }

    void OnTriggerEnter(Collider other)
    {
        if (HandleShieldContact(other.gameObject)) return;
        if (hasLanded) return;
        if (Time.time - spawnTime < 0.12f) return;
        if (!IsFriendly && (other.CompareTag("Enemy") || other.CompareTag("Boss") || other.transform.root.CompareTag("Enemy") || other.transform.root.CompareTag("Boss"))) return;

        PlayerHealth directPlayer = other.GetComponent<PlayerHealth>();
        if (directPlayer == null) directPlayer = other.GetComponentInParent<PlayerHealth>();
        if (directPlayer != null)
        {
            if (IsFriendly) return;
            hasLanded = true;
            SpawnPuddle(new Vector3(directPlayer.transform.position.x, groundY, directPlayer.transform.position.z));
            Destroy(gameObject);
            return;
        }

        if (other.isTrigger) return;
        hasLanded = true;
        SpawnPuddle(transform.position);
        Destroy(gameObject);
    }

    /// <summary>
    /// Velocidade inicial calculada para aterrissar exatamente em targetWorldPos.
    /// </summary>
    public void Launch(Vector3 targetWorldPos, float arcHeight = 3f, bool showLandingRing = false)
    {
        if (rb == null) rb = GetComponent<Rigidbody>();
        spawnTime = Time.time;
        groundY = targetWorldPos.y;
        EnsureOrganicVisuals();

        rb.linearVelocity = CalculateLaunchVelocity(transform.position, targetWorldPos, arcHeight);
        if (showLandingRing)
        {
            CreateLandingRing(targetWorldPos, isMiasmaBomb ? smokeRadius * 0.72f : splashRadius);
        }
        Destroy(gameObject, lifetime);
    }

    private void CreateLandingRing(Vector3 targetPos, float ringRadius)
    {
        landingWarningRing = new GameObject("AcidLandingRing");
        landingWarningRing.transform.position = new Vector3(targetPos.x, targetPos.y + 0.07f, targetPos.z);

        LineRenderer lr = landingWarningRing.AddComponent<LineRenderer>();
        const int segs = 28;
        lr.positionCount = segs;
        lr.loop = true;
        lr.useWorldSpace = false;
        lr.startWidth = 0.14f;
        lr.endWidth = 0.14f;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        Material sharedLineMat = ToxicSmokeZone.GetSharedSpritesDefaultMaterial();
        if (sharedLineMat != null) lr.sharedMaterial = sharedLineMat;

        Color ringCol = isMiasmaBomb
            ? new Color(0.68f, 0.25f, 1f, 0.78f)
            : new Color(0.30f, 1f, 0.30f, 0.78f);
        lr.startColor = ringCol;
        lr.endColor = ringCol;

        for (int i = 0; i < segs; i++)
        {
            float a = (i / (float)segs) * Mathf.PI * 2f;
            lr.SetPosition(i, new Vector3(Mathf.Cos(a) * ringRadius, 0f, Mathf.Sin(a) * ringRadius));
        }
        Destroy(landingWarningRing, 3.0f);
    }

    private Vector3 CalculateLaunchVelocity(Vector3 from, Vector3 to, float arcHeight)
    {
        float g = Mathf.Abs(Physics.gravity.y);
        float peakY = Mathf.Max(from.y, to.y) + arcHeight;

        float vy = Mathf.Sqrt(2f * g * (peakY - from.y));
        float timeUp = vy / g;
        float timeDown = Mathf.Sqrt(2f * (peakY - to.y) / g);
        float totalTime = timeUp + timeDown;

        Vector3 horizontal = to - from;
        horizontal.y = 0f;
        float hSpeed = totalTime > 0.001f ? horizontal.magnitude / totalTime : 0f;

        return horizontal.normalized * hSpeed + Vector3.up * vy;
    }

    void OnCollisionEnter(Collision collision)
    {
        if (HandleShieldContact(collision.gameObject)) return;
        if (hasLanded) return;
        if (Time.time - spawnTime < 0.12f) return;
        if (!IsFriendly && (collision.gameObject.CompareTag("Enemy") || collision.gameObject.CompareTag("Boss")
            || collision.transform.root.CompareTag("Enemy") || collision.transform.root.CompareTag("Boss"))) return;

        PlayerHealth directPlayer = collision.gameObject.GetComponent<PlayerHealth>();
        if (directPlayer == null) directPlayer = collision.gameObject.GetComponentInParent<PlayerHealth>();
        if (directPlayer != null)
        {
            if (IsFriendly) return;
            hasLanded = true;
            SpawnPuddle(new Vector3(directPlayer.transform.position.x, groundY, directPlayer.transform.position.z));
            Destroy(gameObject);
            return;
        }

        if (collision.contacts.Length > 0 && collision.contacts[0].normal.y < 0.5f) return;

        hasLanded = true;
        Vector3 hitPoint = collision.contacts.Length > 0 ? collision.contacts[0].point : transform.position;
        SpawnPuddle(hitPoint);
        Destroy(gameObject);
    }

    private void OnDestroy()
    {
        if (landingWarningRing != null) Destroy(landingWarningRing);
    }

    private void SpawnPuddle(Vector3 pos)
    {
        DetachTrail();
        if (IsFriendly) return;
        pos.y = groundY + 0.02f;

        // 1. Explosão líquida estilizada (CFXR Water/Blood Splash tingido de ácido + fonte 3D de gotas + anel!)
        SpawnAcidImpactBurstVFX(pos, isMiasmaBomb ? smokeRadius * 0.65f : splashRadius, primaryColor, secondaryColor);

        VFX_BossShockwave.CriarEfeitoOndaDeChoque(
            pos + Vector3.up * 0.06f,
            isMiasmaBomb ? Mathf.Max(splashRadius, smokeRadius * 0.72f) : splashRadius,
            new Color(primaryColor.r, primaryColor.g, primaryColor.b, 0.92f),
            new Color(secondaryColor.r, secondaryColor.g, secondaryColor.b, 0f),
            0.30f,
            0.55f);

        // 2. Dano direto do respingo (qualifica Esquiva Perfeita no impacto, sem alocação de GC!)
        float hitRad = isMiasmaBomb ? Mathf.Max(splashRadius, 2.3f) : splashRadius;
        int hitCount = Physics.OverlapSphereNonAlloc(pos + Vector3.up * 0.8f, hitRad, sharedSplashOverlapBuf);
        for (int i = 0; i < hitCount; i++)
        {
            Collider c = sharedSplashOverlapBuf[i];
            if (c == null) continue;
            PlayerHealth ph = c.GetComponent<PlayerHealth>();
            if (ph == null) ph = c.GetComponentInParent<PlayerHealth>();
            if (ph != null)
            {
                float planar = Vector3.Distance(
                    new Vector3(ph.transform.position.x, 0f, ph.transform.position.z),
                    new Vector3(pos.x, 0f, pos.z));
                if (planar <= hitRad + 0.18f)
                {
                    bool wasInvuln = ph.isInvulnerable;
                    ph.TakeDamage(Mathf.Max(10, impactDamage), owner != null ? owner : gameObject);
                    if (!wasInvuln)
                    {
                        PoisonedStatus.ApplyPoison(ph.gameObject, 3, 0.16f, 3.2f);
                    }
                }
                break;
            }
        }

        // 3. Spawna ToxicSmokeZone se configurado (Bomba de Miasma ou Globo Central de Cuspe)
        if (spawnSmokeOnImpact)
        {
            ToxicSmokeZone.Spawn(pos, smokeRadius, smokeDuration);
        }

        // 4. Spawna a poça ácida persistente no solo (alongando na direção do voo do cuspe!)
        if (spawnPuddleOnImpact)
        {
            Vector3 impactDir = rb != null ? rb.linearVelocity : transform.forward;
            impactDir.y = 0f;

            AcidPuddle spawnedPuddle = null;
            if (cachedPuddleSpawner == null) cachedPuddleSpawner = FindFirstObjectByType<AcidPuddleSpawner>();
            if (cachedPuddleSpawner != null)
            {
                spawnedPuddle = cachedPuddleSpawner.SpawnAtPosition(pos);
            }
            else if (acidPuddlePrefab != null && AcidPuddle.ActiveCount < 8)
            {
                GameObject pObj = Instantiate(acidPuddlePrefab, pos, Quaternion.identity);
                if (pObj != null) spawnedPuddle = pObj.GetComponentInChildren<AcidPuddle>();
            }

            if (spawnedPuddle != null)
            {
                spawnedPuddle.ConfigureImpactShape(visualScale, impactDir);
            }
        }
    }

    /// <summary>
    /// Explosão líquida ácida 3D reutilizável (usada pelo Cuspe Ácido, Sopro, Chuva de Esporos e Gêiseres!).
    /// </summary>
    public static void SpawnAcidImpactBurstVFX(Vector3 groundPos, float radius, Color primary, Color secondary)
    {
        // Tenta tocar os prefabs reais do CFXR tingidos em verde-ácido/miasma
        if (VFXManager.Instance != null)
        {
            GameObject splash = VFXManager.Play(VFXType.AcidSplash, groundPos + Vector3.up * 0.12f, Quaternion.identity, Mathf.Clamp(radius * 0.55f, 0.85f, 2.2f));
            TintParticleSystems(splash, primary);
        }

        // Fonte 3D de gotas viscosas + puff de fumaça ácida no impacto
        GameObject burstGo = new GameObject("VFX_AcidSplashBurst");
        burstGo.transform.position = groundPos + Vector3.up * 0.15f;

        ParticleSystem droplets = burstGo.AddComponent<ParticleSystem>();
        var dMain = droplets.main;
        dMain.loop = false;
        dMain.duration = 0.65f;
        dMain.startLifetime = new ParticleSystem.MinMaxCurve(0.32f, 0.62f);
        dMain.startSpeed = new ParticleSystem.MinMaxCurve(3.2f, 7.5f);
        dMain.startSize = new ParticleSystem.MinMaxCurve(0.14f, 0.34f);
        dMain.gravityModifier = 1.65f;
        dMain.startColor = new ParticleSystem.MinMaxGradient(primary, secondary);
        dMain.maxParticles = 40;

        var dEm = droplets.emission;
        dEm.rateOverTime = 0f;
        dEm.SetBursts(new[] { new ParticleSystem.Burst(0f, 26) });

        var dShape = droplets.shape;
        dShape.shapeType = ParticleSystemShapeType.Cone;
        dShape.angle = 52f;
        dShape.radius = Mathf.Clamp(radius * 0.25f, 0.2f, 0.8f);
        dShape.rotation = new Vector3(-90f, 0f, 0f);

        var dSize = droplets.sizeOverLifetime;
        dSize.enabled = true;
        dSize.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1.1f), new Keyframe(1f, 0.1f)));

        var dRend = burstGo.GetComponent<ParticleSystemRenderer>();
        dRend.renderMode = ParticleSystemRenderMode.Billboard;
        dRend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        dRend.material = ToxicSmokeZone.GetSharedSporeAdditiveMaterial();

        // Puff de vapor tóxico no estouro
        GameObject puffGo = new GameObject("Puff");
        puffGo.transform.SetParent(burstGo.transform, false);
        ParticleSystem puff = puffGo.AddComponent<ParticleSystem>();
        var pMain = puff.main;
        pMain.loop = false;
        pMain.duration = 0.9f;
        pMain.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 1.05f);
        pMain.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 2.4f);
        pMain.startSize = new ParticleSystem.MinMaxCurve(0.85f, 1.85f);
        pMain.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        pMain.startColor = new ParticleSystem.MinMaxGradient(
            new Color(primary.r, primary.g, primary.b, 0.55f),
            new Color(secondary.r, secondary.g, secondary.b, 0.35f));

        var pEm = puff.emission;
        pEm.rateOverTime = 0f;
        pEm.SetBursts(new[] { new ParticleSystem.Burst(0f, 10) });

        var pShape = puff.shape;
        pShape.shapeType = ParticleSystemShapeType.Circle;
        pShape.radius = Mathf.Clamp(radius * 0.35f, 0.3f, 1.1f);
        pShape.rotation = new Vector3(-90f, 0f, 0f);

        var pCol = puff.colorOverLifetime;
        pCol.enabled = true;
        Gradient pg = new Gradient();
        pg.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0.7f, 0f), new GradientAlphaKey(0f, 1f) });
        pCol.color = new ParticleSystem.MinMaxGradient(pg);

        var pSize = puff.sizeOverLifetime;
        pSize.enabled = true;
        pSize.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.55f), new Keyframe(1f, 1.65f)));

        var pRend = puffGo.GetComponent<ParticleSystemRenderer>();
        pRend.renderMode = ParticleSystemRenderMode.Billboard;
        pRend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        pRend.material = ToxicSmokeZone.GetSharedSmokeParticleMaterial();

        droplets.Play();
        puff.Play();
        Destroy(burstGo, 1.6f);
    }

    public static void TintParticleSystems(GameObject vfxRoot, Color tint)
    {
        if (vfxRoot == null) return;
        ParticleSystem[] systems = vfxRoot.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < systems.Length; i++)
        {
            if (systems[i] == null) continue;
            var main = systems[i].main;
            main.startColor = new ParticleSystem.MinMaxGradient(tint, new Color(tint.r * 0.65f, tint.g, tint.b * 0.75f, 0.85f));
        }
    }
}
