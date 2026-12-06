using System.Collections;
using UnityEngine;

/// <summary>
/// Pilar de Cristal destrutível (Fase 1 do Boss - Mestre do Solo).
/// Integrado ao sistema de dano (DummyHealth) para registrar Hit Impact VFX da arma,
/// números de dano flutuante, flash de material e explosão de estilhaços ao quebrar.
/// </summary>
[RequireComponent(typeof(DummyHealth))]
public class CrystalPillar : MonoBehaviour
{
    [Header("Configuração de Vida")]
    public int vidaMax = 30; 

    [Header("Feedback Visual & VFX")]
    public Renderer meshRenderer;
    public Color corDeDano = new Color(2f, 2f, 2f, 1f); // Piscar Branco Brilhante
    [Tooltip("Prefab de poeira/estilhaços ao receber cada golpe.")]
    public GameObject hitDustVFX;
    [Tooltip("Prefab de explosão/estilhaçamento de cristal ao ser totalmente destruído.")]
    public GameObject shatterDebrisVFX;

    [Header("Cores da Animação de Quebra (Editável no Inspector)")]
    [Tooltip("Cor principal dos pedaços 3D mais escuros ao quebrar o pilar.")]
    public Color corEstilhacoEscuro = new Color(0.11f, 0.04f, 0.20f, 1f);
    [Tooltip("Cor secundária dos pedaços 3D de cristal ao quebrar o pilar.")]
    public Color corEstilhacoClaro = new Color(0.42f, 0.12f, 0.68f, 1f);
    [Tooltip("Brilho emissivo suave dos pedaços de cristal.")]
    public Color corEmissaoEstilhaco = new Color(0.24f, 0.05f, 0.44f, 1f);
    [Tooltip("Cor A das partículas de estilhaçamento/impacto.")]
    public Color corParticulaQuebraA = new Color(0.12f, 0.04f, 0.22f, 0.96f);
    [Tooltip("Cor B das partículas de estilhaçamento/impacto.")]
    public Color corParticulaQuebraB = new Color(0.48f, 0.14f, 0.78f, 0.92f);

    private DummyHealth dummyHealth;
    private Color corOriginal;
    private int vidaAnterior;
    private bool piscando = false;

    private void Awake()
    {
        dummyHealth = GetComponent<DummyHealth>();
        if (dummyHealth != null)
        {
            dummyHealth.maxHealth = vidaMax;
            dummyHealth.ResetHealth();
            dummyHealth.onDeathOverride += DestruirPilar;
            vidaAnterior = dummyHealth.CurrentHealth;
        }

        if (meshRenderer == null) meshRenderer = GetComponentInChildren<Renderer>();
        if (meshRenderer != null && meshRenderer.material.HasProperty("_Color"))
        {
            corOriginal = meshRenderer.material.color;
        }
    }

    private void Start()
    {
        // Garante que o colisor do pilar seja sólido para dar impacto físico no golpe
        Collider col = GetComponent<Collider>();
        if (col == null) col = GetComponentInChildren<Collider>();
        if (col != null) col.isTrigger = false;
    }

    private void Update()
    {
        if (dummyHealth == null || piscando) return;

        // Se a vida reduziu por qualquer ataque do jogador
        if (dummyHealth.CurrentHealth < vidaAnterior)
        {
            vidaAnterior = dummyHealth.CurrentHealth;
            if (meshRenderer != null)
            {
                StartCoroutine(EfeitoPiscarDano());
            }

            if (hitDustVFX != null)
            {
                Instantiate(hitDustVFX, transform.position + Vector3.up * 1.2f, Quaternion.identity);
            }
            else
            {
                SpawnProceduralHitSparks(transform.position + Vector3.up * 1.1f);
            }
        }
    }

    private void DestruirPilar()
    {
        Vector3 center = transform.position + Vector3.up * 1.25f;

        // Efeito de estilhaçamento de cristal ao quebrar o pilar (prefab + destroços 3D físicos)
        if (shatterDebrisVFX != null)
        {
            Instantiate(shatterDebrisVFX, center, Quaternion.identity);
        }

        SpawnCrystalShatterDebris(center);
        BossController.TriggerCameraShake(0.14f, 0.09f);
        Destroy(gameObject);
    }

    private void SpawnProceduralHitSparks(Vector3 pos)
    {
        GameObject fx = new GameObject("VFX_PillarHitSparks");
        fx.transform.position = pos;
        ParticleSystem ps = fx.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.playOnAwake = false;
        main.duration = 0.25f;
        main.loop = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.18f, 0.35f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(2.8f, 6.0f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.14f);
        main.gravityModifier = 1.5f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startColor = new ParticleSystem.MinMaxGradient(corParticulaQuebraA, corParticulaQuebraB);

        var emission = ps.emission;
        emission.rateOverTime = 0;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 8, 12) });

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.35f;

        var rend = fx.GetComponent<ParticleSystemRenderer>();
        if (rend != null)
        {
            rend.material = CreateDarkCrystalParticleMaterial();
        }

        ps.Play();
        Destroy(fx, 0.6f);
    }

    private Material CreateCrystalShardMaterial(Color baseCol, Color emissCol)
    {
        Shader lit = Shader.Find("Universal Render Pipeline/Lit")
                  ?? Shader.Find("Universal Render Pipeline/Simple Lit")
                  ?? Shader.Find("Standard");
        Material mat = new Material(lit);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", baseCol);
        mat.color = baseCol;
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.72f);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.25f);
        if (mat.HasProperty("_EmissionColor"))
        {
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", emissCol);
        }
        return mat;
    }

    private static Material CreateDarkCrystalParticleMaterial()
    {
        Shader s = Shader.Find("Sprites/Default");
        Material mat = new Material(s);
        mat.color = Color.white;
        return mat;
    }

    private void SpawnCrystalShatterDebris(Vector3 origin)
    {
        // 1. Pedaços 3D de cristal usando as cores configuráveis do Inspector
        Material darkShardMat = CreateCrystalShardMaterial(corEstilhacoEscuro, corEmissaoEstilhaco * 0.45f);
        Material brightShardMat = CreateCrystalShardMaterial(corEstilhacoClaro, corEmissaoEstilhaco);

        int shardCount = 9;
        for (int i = 0; i < shardCount; i++)
        {
            GameObject shard = GameObject.CreatePrimitive(PrimitiveType.Cube);
            shard.name = "PillarCrystalShard";

            Collider c = shard.GetComponent<Collider>();
            if (c != null) Destroy(c);

            Vector3 randomOffset = new Vector3(Random.Range(-0.45f, 0.45f), Random.Range(-0.55f, 0.85f), Random.Range(-0.45f, 0.45f));
            shard.transform.position = origin + randomOffset;
            shard.transform.rotation = Random.rotation;
            shard.transform.localScale = new Vector3(
                Random.Range(0.14f, 0.30f),
                Random.Range(0.32f, 0.68f),
                Random.Range(0.14f, 0.28f)
            );

            Renderer r = shard.GetComponent<Renderer>();
            if (r != null) r.sharedMaterial = (i % 2 == 0) ? darkShardMat : brightShardMat;

            Vector3 dir = (randomOffset.normalized + Vector3.up * Random.Range(0.55f, 1.25f)).normalized;
            float speed = Random.Range(4.5f, 9.2f);
            Vector3 spin = Random.insideUnitSphere * Random.Range(240f, 520f);

            CrystalShardDebrisBehaviour debris = shard.AddComponent<CrystalShardDebrisBehaviour>();
            debris.Init(dir * speed, spin, Random.Range(0.75f, 1.15f), transform.position.y + 0.08f);
        }

        // 2. Burst de partículas usando as cores configuráveis do Inspector
        GameObject burstObj = new GameObject("VFX_PillarShatterBurst");
        burstObj.transform.position = origin;
        ParticleSystem ps = burstObj.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.playOnAwake = false;
        main.duration = 0.4f;
        main.loop = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.28f, 0.62f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(3.2f, 8.8f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.09f, 0.22f);
        main.gravityModifier = 1.6f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startColor = new ParticleSystem.MinMaxGradient(corParticulaQuebraA, corParticulaQuebraB);

        var emission = ps.emission;
        emission.rateOverTime = 0;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 20, 28) });

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.55f;

        var sizeOver = ps.sizeOverLifetime;
        sizeOver.enabled = true;
        AnimationCurve curve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0f));
        sizeOver.size = new ParticleSystem.MinMaxCurve(1f, curve);

        var rend = burstObj.GetComponent<ParticleSystemRenderer>();
        if (rend != null)
        {
            rend.material = CreateDarkCrystalParticleMaterial();
        }

        ps.Play();
        Destroy(burstObj, 1.0f);
    }

    private IEnumerator EfeitoPiscarDano()
    {
        piscando = true;
        if (meshRenderer != null && meshRenderer.material.HasProperty("_Color"))
        {
            meshRenderer.material.color = corDeDano;
        }

        yield return new WaitForSeconds(0.12f);

        if (meshRenderer != null && meshRenderer.material.HasProperty("_Color"))
        {
            meshRenderer.material.color = corOriginal;
        }
        piscando = false;
    }
}

/// <summary>
/// Anima destroços 3D de cristal com gravidade, quique no chão e redução suave até sumir (sem depender de Rigidbody).
/// </summary>
public class CrystalShardDebrisBehaviour : MonoBehaviour
{
    private Vector3 velocity;
    private Vector3 angularVelocity;
    private float lifetime;
    private float elapsed;
    private float floorY;
    private Vector3 initialScale;

    public void Init(Vector3 initialVel, Vector3 spinDegPerSec, float duration, float groundY)
    {
        velocity = initialVel;
        angularVelocity = spinDegPerSec;
        lifetime = Mathf.Max(0.4f, duration);
        floorY = groundY;
        initialScale = transform.localScale;
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        elapsed += dt;
        if (elapsed >= lifetime)
        {
            Destroy(gameObject);
            return;
        }

        velocity.y -= 18f * dt;
        Vector3 nextPos = transform.position + velocity * dt;
        if (nextPos.y < floorY)
        {
            nextPos.y = floorY;
            velocity.y = Mathf.Abs(velocity.y) * 0.32f;
            velocity.x *= 0.65f;
            velocity.z *= 0.65f;
            angularVelocity *= 0.6f;
        }

        transform.position = nextPos;
        transform.Rotate(angularVelocity * dt, Space.Self);

        float fadeStart = lifetime * 0.55f;
        if (elapsed > fadeStart)
        {
            float t = Mathf.Clamp01((elapsed - fadeStart) / (lifetime - fadeStart));
            transform.localScale = Vector3.Lerp(initialScale, Vector3.zero, t * t);
        }
    }
}

/// <summary>
/// Retrai suavemente um pilar/espinho de volta para dentro do solo antes de destruí-lo (em vez de sumir num estalo).
/// </summary>
public class PillarRetractBehaviour : MonoBehaviour
{
    private float waitBeforeRetract;
    private float retractDepth;
    private float retractDuration;
    private bool retractingNow;

    public void ScheduleRetract(float lifeDuration, float depth, float sinkDuration = 0.55f)
    {
        waitBeforeRetract = Mathf.Max(0.2f, lifeDuration);
        retractDepth = Mathf.Max(1.5f, depth);
        retractDuration = Mathf.Max(0.2f, sinkDuration);
        StopAllCoroutines();
        StartCoroutine(RetractRoutine());
    }

    public void TriggerImmediateRetract(float sinkDuration = 0.35f)
    {
        if (retractingNow) return;
        waitBeforeRetract = 0f;
        retractDuration = Mathf.Max(0.18f, sinkDuration);
        StopAllCoroutines();
        StartCoroutine(RetractRoutine());
    }

    private IEnumerator RetractRoutine()
    {
        if (waitBeforeRetract > 0f)
            yield return new WaitForSeconds(waitBeforeRetract);

        retractingNow = true;
        Vector3 startPos = transform.position;

        // Tremidinha curta avisando que o pilar vai voltar para o chão
        float rumbleTime = 0.16f;
        float rElapsed = 0f;
        while (rElapsed < rumbleTime)
        {
            rElapsed += Time.deltaTime;
            transform.position = startPos + new Vector3(Random.Range(-0.06f, 0.06f), 0f, Random.Range(-0.06f, 0.06f));
            yield return null;
        }
        transform.position = startPos;

        // Desabilita colisores ao afundar para nunca prender o player
        foreach (Collider col in GetComponentsInChildren<Collider>(true))
        {
            if (col != null) col.enabled = false;
        }

        Vector3 endPos = startPos + Vector3.down * retractDepth;
        float elapsed = 0f;
        while (elapsed < retractDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / retractDuration);
            float ease = t * t; // Acelera suavemente para dentro da terra
            transform.position = Vector3.Lerp(startPos, endPos, ease);
            yield return null;
        }

        Destroy(gameObject);
    }
}