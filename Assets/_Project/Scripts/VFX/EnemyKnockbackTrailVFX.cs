using System.Collections;
using UnityEngine;

/// <summary>
/// Efeito visual temporário anexado a um inimigo quando atingido e arremessado pelo tiro de recuo da Pistola.
/// Combina um TrailRenderer fino nos pés com partículas de poeira e atrito no chão (Simulation Space = World),
/// ativado exclusivamente durante o tempo em que o inimigo é arrastado para trás.
/// Totalmente procedural em C#, sem necessidade de sprites ou prefabs externos.
/// </summary>
public class EnemyKnockbackTrailVFX : MonoBehaviour
{
    private static Material _cachedTrailMaterial;
    private static Material _cachedFrictionDustMaterial;

    private GameObject anchorObj;
    private TrailRenderer trailRenderer;
    private ParticleSystem dustParticles;
    private Coroutine activeCoroutine;
    private float remainingDuration;

    /// <summary>
    /// Anexa ou renova o rastro de knockback no inimigo durante o tempo indicado.
    /// </summary>
    public static void AttachTo(GameObject enemyObj, float duration = 0.45f)
    {
        if (enemyObj == null) return;

        EnemyKnockbackTrailVFX existing = enemyObj.GetComponent<EnemyKnockbackTrailVFX>();
        if (existing != null)
        {
            existing.Renew(duration);
            return;
        }

        EnemyKnockbackTrailVFX vfx = enemyObj.AddComponent<EnemyKnockbackTrailVFX>();
        vfx.Initialize(duration);
    }

    public void Renew(float duration)
    {
        remainingDuration = Mathf.Max(remainingDuration, duration);
        if (trailRenderer != null) trailRenderer.emitting = true;
        if (dustParticles != null && !dustParticles.isPlaying) dustParticles.Play();
    }

    private void Initialize(float duration)
    {
        remainingDuration = Mathf.Max(0.15f, duration);

        // 1. Cria âncora nos pés do inimigo
        anchorObj = new GameObject("KnockbackFrictionAnchor");
        anchorObj.transform.SetParent(transform, false);
        anchorObj.transform.localPosition = new Vector3(0f, 0.08f, 0f);

        // 2. Configura TrailRenderer fino nos pés
        trailRenderer = anchorObj.AddComponent<TrailRenderer>();
        trailRenderer.time = 0.28f;
        trailRenderer.minVertexDistance = 0.06f;
        trailRenderer.autodestruct = false;

        // Largura fina de rastro no chão
        AnimationCurve widthCurve = new AnimationCurve();
        widthCurve.AddKey(0f, 0.28f);
        widthCurve.AddKey(0.5f, 0.16f);
        widthCurve.AddKey(1f, 0.01f);
        trailRenderer.widthCurve = widthCurve;

        // Cor de atrito e poeira com fade-out
        Gradient trailGrad = new Gradient();
        trailGrad.SetKeys(
            new GradientColorKey[]
            {
                new GradientColorKey(new Color(0.86f, 0.82f, 0.76f), 0f),
                new GradientColorKey(new Color(0.72f, 0.68f, 0.64f), 1f)
            },
            new GradientAlphaKey[]
            {
                new GradientAlphaKey(0.60f, 0f),
                new GradientAlphaKey(0.40f, 0.5f),
                new GradientAlphaKey(0f, 1f)
            }
        );
        trailRenderer.colorGradient = trailGrad;
        trailRenderer.material = GetOrCreateTrailMaterial();

        // 3. Configura ParticleSystem de poeira de atrito no chão
        dustParticles = anchorObj.AddComponent<ParticleSystem>();

        var main = dustParticles.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World; // Fica no chão enquanto o inimigo é empurrado
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.30f, 0.50f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 0.9f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.16f, 0.32f);
        main.startColor = new Color(0.84f, 0.80f, 0.74f, 0.50f);
        main.maxParticles = 50;
        main.playOnAwake = false;
        main.loop = false;

        var emission = dustParticles.emission;
        emission.enabled = true;
        emission.rateOverTime = 30f;
        emission.SetBursts(new ParticleSystem.Burst[]
        {
            new ParticleSystem.Burst(0f, 8) // Pequeno burst no impacto inicial
        });

        var shape = dustParticles.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Circle;
        shape.radius = 0.25f;
        shape.rotation = new Vector3(90f, 0f, 0f);

        // Diminuição de tamanho ao longo da vida útil
        var sizeOverLifetime = dustParticles.sizeOverLifetime;
        sizeOverLifetime.enabled = true;
        AnimationCurve sizeCurve = new AnimationCurve();
        sizeCurve.AddKey(0f, 1.0f);
        sizeCurve.AddKey(1f, 0.1f);
        sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, sizeCurve);

        // Fade-out no alpha
        var colorOverLifetime = dustParticles.colorOverLifetime;
        colorOverLifetime.enabled = true;
        Gradient dustGrad = new Gradient();
        dustGrad.SetKeys(
            new GradientColorKey[]
            {
                new GradientColorKey(new Color(0.86f, 0.82f, 0.76f), 0f),
                new GradientColorKey(new Color(0.70f, 0.66f, 0.62f), 1f)
            },
            new GradientAlphaKey[]
            {
                new GradientAlphaKey(0.50f, 0f),
                new GradientAlphaKey(0.40f, 0.3f),
                new GradientAlphaKey(0f, 1f)
            }
        );
        colorOverLifetime.color = dustGrad;

        var psRenderer = anchorObj.GetComponent<ParticleSystemRenderer>();
        if (psRenderer != null)
        {
            psRenderer.renderMode = ParticleSystemRenderMode.Billboard;
            psRenderer.material = GunRecoilDustVFX.GetOrCreateDustMaterial();
        }

        dustParticles.Play();

        activeCoroutine = StartCoroutine(KnockbackDurationRoutine());
    }

    private IEnumerator KnockbackDurationRoutine()
    {
        while (remainingDuration > 0f)
        {
            remainingDuration -= Time.deltaTime;
            yield return null;
        }

        // Finaliza o rastro e emissões
        if (trailRenderer != null)
        {
            trailRenderer.emitting = false;
        }

        if (dustParticles != null)
        {
            var emission = dustParticles.emission;
            emission.enabled = false;
            dustParticles.Stop(false, ParticleSystemStopBehavior.StopEmitting);
        }

        // Desacopla a âncora para que o rastro e as partículas já emitidas se dissipem suavemente no chão
        if (anchorObj != null)
        {
            anchorObj.transform.SetParent(null);
            Destroy(anchorObj, 0.60f);
            anchorObj = null;
        }

        Destroy(this);
    }

    private static Material GetOrCreateTrailMaterial()
    {
        if (_cachedTrailMaterial != null) return _cachedTrailMaterial;

        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
            ?? Shader.Find("Universal Render Pipeline/Unlit")
            ?? Shader.Find("Sprites/Default")
            ?? Shader.Find("Particles/Standard Unlit");

        _cachedTrailMaterial = new Material(shader);
        if (_cachedTrailMaterial.HasProperty("_BaseColor"))
            _cachedTrailMaterial.SetColor("_BaseColor", Color.white);

        return _cachedTrailMaterial;
    }

    private void OnDestroy()
    {
        if (activeCoroutine != null)
        {
            StopCoroutine(activeCoroutine);
        }

        if (anchorObj != null)
        {
            anchorObj.transform.SetParent(null);
            Destroy(anchorObj, 0.60f);
        }
    }
}
