using System.Collections;
using UnityEngine;

/// <summary>
/// Animação 100% procedural do Nexugo e do fragmento (sem rig nem Animator), no mesmo espírito da
/// SpiderProceduralAnimation. Deforma a escala do modelo com uma mola (squash &amp; stretch com overshoot)
/// e acende um brilho ciano no material.
/// Animações: idle (respiração), andar (quique), compressão do bote, bote (estica), recuperação elástica,
/// dano (jiggle), cura (pulso ciano), nascer (pop), divisão (estouro), absorção e derretimento (morte).
/// </summary>
public class NexugoProceduralAnimator : MonoBehaviour
{
    [Tooltip("Transform do modelo a ser deformado. Se vazio, usa o primeiro filho chamado 'Visual'.")]
    public Transform visualRoot;

    [Header("Mola (squash & stretch)")]
    public float springStiffness = 170f;
    public float springDamping = 11f;

    [Header("Idle / Andar")]
    public float idleBreathAmount = 0.04f;
    public float idleBreathSpeed = 2.2f;
    public float walkBounceAmount = 0.12f;
    public float walkBounceSpeed = 9f;
    public float walkBobHeight = 0.08f;

    [Header("Bote")]
    [Tooltip("Achatamento máximo na compressão (0.35 = 35% mais baixo).")]
    public float windupSquash = 0.35f;
    public float lungeStretch = 0.4f;

    [Header("Brilho")]
    public Color glowColor = new Color(0.2f, 0.9f, 1f, 1f);
    public float windupGlowIntensity = 2.5f;
    public float healGlowIntensity = 3f;

    private Nexugo_AI nexugo;
    private NexugoFragment_AI fragment;
    private Vector3 baseScale = Vector3.one;
    private Vector3 basePos;
    private Vector3 offset;      // deformação atual (somada à escala base)
    private Vector3 velocity;    // velocidade da mola
    private float walkPhase;
    private float healGlow;
    private bool glowWritten;
    private bool overridden;     // estouro/derretimento/absorção controlam a escala diretamente
    private Renderer[] renderers;

    private void Awake()
    {
        nexugo = GetComponentInParent<Nexugo_AI>();
        fragment = GetComponentInParent<NexugoFragment_AI>();
        if (visualRoot == null)
        {
            Transform v = transform.Find("Visual");
            visualRoot = v != null ? v : (transform.childCount > 0 ? transform.GetChild(0) : transform);
        }
        baseScale = visualRoot.localScale;
        basePos = visualRoot.localPosition;
        renderers = visualRoot.GetComponentsInChildren<Renderer>(true);
        walkPhase = Random.value * 10f;
    }

    private void LateUpdate()
    {
        if (overridden || visualRoot == null) return;
        float dt = Mathf.Min(Time.deltaTime, 0.05f);

        Vector3 target = Vector3.zero;
        float bob = 0f;
        float glow = 0f;
        float speed = nexugo != null ? nexugo.CurrentSpeed : (fragment != null ? fragment.CurrentSpeed : 0f);

        // Respiração constante (gosma nunca fica parada)
        float breath = Mathf.Sin(Time.time * idleBreathSpeed + walkPhase) * idleBreathAmount;
        target += new Vector3(-breath * 0.5f, breath, -breath * 0.5f);

        // Andar: quique em squash/stretch
        if (speed > 0.2f)
        {
            walkPhase += dt * walkBounceSpeed * Mathf.Clamp(speed / 3f, 0.6f, 1.6f);
            float s = Mathf.Sin(walkPhase);
            target += new Vector3(-s * walkBounceAmount * 0.5f, s * walkBounceAmount, -s * walkBounceAmount * 0.5f);
            bob = Mathf.Abs(Mathf.Sin(walkPhase * 0.5f)) * walkBobHeight;
        }

        if (nexugo != null)
        {
            if (nexugo.IsWindingUp)
            {
                // Compressão: achata e alarga, brilho crescente
                float p = Mathf.SmoothStep(0f, 1f, nexugo.WindupProgress);
                target = new Vector3(windupSquash * 0.7f * p, -windupSquash * p, windupSquash * 0.7f * p);
                bob = 0f;
                glow = Mathf.Lerp(0.3f, windupGlowIntensity, p) * (0.85f + 0.15f * Mathf.Sin(Time.time * 40f));
            }
            else if (nexugo.IsLunging)
            {
                // Bote: estica para a frente (z local)
                target = new Vector3(-lungeStretch * 0.4f, -lungeStretch * 0.3f, lungeStretch);
                glow = windupGlowIntensity * 0.6f;
            }
        }

        // Mola: dá o overshoot elástico na volta do bote e nos golpes
        Vector3 accel = springStiffness * (target - offset) - springDamping * velocity;
        velocity += accel * dt;
        offset += velocity * dt;
        offset = Vector3.Max(offset, new Vector3(-0.8f, -0.8f, -0.8f));

        visualRoot.localScale = Vector3.Scale(baseScale, Vector3.one + offset);
        visualRoot.localPosition = basePos + Vector3.up * bob;

        healGlow = Mathf.MoveTowards(healGlow, 0f, dt * healGlowIntensity * 2.5f);
        ApplyGlow(Mathf.Max(glow, healGlow));
    }

    // ─────────────────────────── Eventos ───────────────────────────

    /// <summary>Jiggle rápido ao levar dano (o flash de cor vem do DummyHealth).</summary>
    public void PlayHit()
    {
        velocity += new Vector3(Random.Range(2.5f, 4f), -Random.Range(4f, 6f), Random.Range(2.5f, 4f));
    }

    /// <summary>Pulso ciano e inchada ao receber cura.</summary>
    public void PlayHealPulse()
    {
        healGlow = healGlowIntensity;
        velocity += new Vector3(3f, 3f, 3f);
    }

    /// <summary>Nasce pequeno e cresce com overshoot (fragmento lançado ou Nexugo reconstruído).</summary>
    public void PlaySpawnPop()
    {
        offset = new Vector3(-0.7f, -0.7f, -0.7f);
        velocity = Vector3.zero;
        healGlow = healGlowIntensity * 0.6f;
    }

    /// <summary>Estouro da divisão: incha e some. Retorna a duração.</summary>
    public float PlaySplitBurst()
    {
        const float dur = 0.18f;
        StartCoroutine(ScaleRoutine(dur, t => Vector3.one * Mathf.Lerp(1.25f, 0.05f, t * t), healGlowIntensity));
        return dur;
    }

    /// <summary>Derretimento (morte): achata, espalha e some. Retorna a duração.</summary>
    public float PlayMelt(float duration)
    {
        StartCoroutine(ScaleRoutine(duration, t =>
        {
            float spread = Mathf.Lerp(1f, 1.7f, t);
            float fade = t > 0.6f ? Mathf.Lerp(1f, 0f, (t - 0.6f) / 0.4f) : 1f;
            return new Vector3(spread * fade, Mathf.Lerp(1f, 0.08f, Mathf.Sqrt(t)) * fade, spread * fade);
        }, 0f));
        return duration;
    }

    /// <summary>Absorção (cura ou fusão): estica e encolhe até sumir.</summary>
    public void PlayAbsorb(float duration)
    {
        StartCoroutine(ScaleRoutine(duration, t => new Vector3(1f - t, 1f - t, 1f + t * 0.6f) * (1f - t * 0.5f), healGlowIntensity));
    }

    private IEnumerator ScaleRoutine(float duration, System.Func<float, Vector3> curve, float glow)
    {
        overridden = true;
        float t = 0f;
        while (t < duration)
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / duration);
            if (visualRoot != null) visualRoot.localScale = Vector3.Scale(baseScale, curve(k));
            ApplyGlow(glow * (1f - k));
            yield return null;
        }
    }

    // ─────────────────────────── Brilho ───────────────────────────

    private void ApplyGlow(float intensity)
    {
        bool active = intensity > 0.01f;
        if (!active && !glowWritten) return; // não briga com o flash do DummyHealth quando apagado
        Color c = glowColor * intensity;
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer r = renderers[i];
            if (r == null || r is ParticleSystemRenderer || r is LineRenderer) continue;
            Material m = r.material;
            if (!m.HasProperty("_EmissionColor")) continue;
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", active ? c : Color.black);
        }
        glowWritten = active;
    }
}
