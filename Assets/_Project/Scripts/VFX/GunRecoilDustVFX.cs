using System.Collections;
using UnityEngine;

/// <summary>
/// VFX procedural de poeira e atrito no chão emitido nos pés do jogador durante o recuo / mini-dash para trás da Pistola.
/// Totalmente autossuficiente em C#: utiliza shaders nativos (Universal Render Pipeline/Particles/Unlit ou Sprites/Default)
/// e textura circular suave procedural sem precisar de nenhum sprite ou asset externo.
/// As partículas utilizam Simulation Space = World para permanecerem no chão do cenário enquanto o jogador se afasta.
/// </summary>
public class GunRecoilDustVFX : MonoBehaviour
{
    private static Material _cachedDustMaterial;
    private static Texture2D _cachedSoftCircleTex;

    private ParticleSystem particleSystemComponent;
    private Coroutine followCoroutine;

    /// <summary>
    /// Emite um burst de poeira nos pés do jogador que permanece no chão do mundo enquanto ele desliza para trás.
    /// </summary>
    public static void EmitRecoilDust(Transform playerTransform, Vector3 dashDirection, float duration = 0.22f)
    {
        if (playerTransform == null) return;

        Vector3 spawnPos = playerTransform.position + Vector3.up * 0.05f;
        GameObject dustObj = new GameObject("PlayerRecoilDustVFX");
        dustObj.transform.position = spawnPos;

        GunRecoilDustVFX vfx = dustObj.AddComponent<GunRecoilDustVFX>();
        vfx.Initialize(playerTransform, dashDirection, duration);
    }

    private void Initialize(Transform playerTransform, Vector3 dashDirection, float duration)
    {
        particleSystemComponent = gameObject.AddComponent<ParticleSystem>();

        // 1. Módulo Main
        var main = particleSystemComponent.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World; // Fica no chão enquanto o jogador se move
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.55f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 1.2f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.20f, 0.42f);
        main.startColor = new Color(0.84f, 0.81f, 0.76f, 0.55f); // Tom de poeira/terra claro
        main.maxParticles = 60;
        main.playOnAwake = false;
        main.loop = false;

        // 2. Módulo Emission (Burst inicial + emissão contínua durante o deslocamento)
        var emission = particleSystemComponent.emission;
        emission.enabled = true;
        emission.rateOverTime = 38f;
        emission.SetBursts(new ParticleSystem.Burst[]
        {
            new ParticleSystem.Burst(0f, 12)
        });

        // 3. Módulo Shape (Círculo achatado no piso)
        var shape = particleSystemComponent.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Circle;
        shape.radius = 0.30f;
        shape.rotation = new Vector3(90f, 0f, 0f); // Alinhado ao plano XZ do chão

        // 4. Módulo Size Over Lifetime (Diminui de tamanho ao longo da vida útil)
        var sizeOverLifetime = particleSystemComponent.sizeOverLifetime;
        sizeOverLifetime.enabled = true;
        AnimationCurve sizeCurve = new AnimationCurve();
        sizeCurve.AddKey(0f, 1.0f);
        sizeCurve.AddKey(0.4f, 0.85f);
        sizeCurve.AddKey(1f, 0.12f);
        sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, sizeCurve);

        // 5. Módulo Color Over Lifetime (Fade-out suave no alpha)
        var colorOverLifetime = particleSystemComponent.colorOverLifetime;
        colorOverLifetime.enabled = true;
        Gradient grad = new Gradient();
        grad.SetKeys(
            new GradientColorKey[]
            {
                new GradientColorKey(new Color(0.88f, 0.84f, 0.78f), 0f),
                new GradientColorKey(new Color(0.78f, 0.74f, 0.70f), 1f)
            },
            new GradientAlphaKey[]
            {
                new GradientAlphaKey(0.55f, 0f),
                new GradientAlphaKey(0.50f, 0.25f),
                new GradientAlphaKey(0f, 1f)
            }
        );
        colorOverLifetime.color = grad;

        // 6. Configuração do Renderer com Material Procedural
        var psRenderer = GetComponent<ParticleSystemRenderer>();
        if (psRenderer != null)
        {
            psRenderer.renderMode = ParticleSystemRenderMode.Billboard;
            psRenderer.material = GetOrCreateDustMaterial();
        }

        particleSystemComponent.Play();

        // Inicia corrotina para acompanhar os pés do jogador durante o mini-dash
        followCoroutine = StartCoroutine(FollowPlayerRoutine(playerTransform, duration));
    }

    private IEnumerator FollowPlayerRoutine(Transform playerTransform, float duration)
    {
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            if (playerTransform != null)
            {
                transform.position = playerTransform.position + Vector3.up * 0.05f;
            }
            yield return null;
        }

        // Para a emissão para não gerar novas partículas
        if (particleSystemComponent != null)
        {
            var emission = particleSystemComponent.emission;
            emission.enabled = false;
            particleSystemComponent.Stop(false, ParticleSystemStopBehavior.StopEmitting);
        }

        // Aguarda as partículas já emitidas completarem seu fade-out no chão
        yield return new WaitForSeconds(0.65f);

        Destroy(gameObject);
    }

    /// <summary>
    /// Retorna (ou gera em runtime) um material unlit transparente com textura circular suave procedural.
    /// Não depende de nenhum asset no disco.
    /// </summary>
    public static Material GetOrCreateDustMaterial()
    {
        if (_cachedDustMaterial != null) return _cachedDustMaterial;

        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
            ?? Shader.Find("Universal Render Pipeline/Unlit")
            ?? Shader.Find("Sprites/Default")
            ?? Shader.Find("Particles/Standard Unlit");

        _cachedDustMaterial = new Material(shader);

        if (_cachedSoftCircleTex == null)
        {
            const int res = 32;
            _cachedSoftCircleTex = new Texture2D(res, res, TextureFormat.RGBA32, false);
            _cachedSoftCircleTex.wrapMode = TextureWrapMode.Clamp;
            float center = (res - 1) * 0.5f;

            for (int y = 0; y < res; y++)
            {
                for (int x = 0; x < res; x++)
                {
                    float dist = Vector2.Distance(new Vector2(x, y), new Vector2(center, center)) / center;
                    float alpha = Mathf.Clamp01(1f - dist);
                    alpha = alpha * alpha; // Curva quadrática para suavidade das bordas
                    _cachedSoftCircleTex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }
            _cachedSoftCircleTex.Apply();
        }

        _cachedDustMaterial.mainTexture = _cachedSoftCircleTex;
        if (_cachedDustMaterial.HasProperty("_BaseColor"))
            _cachedDustMaterial.SetColor("_BaseColor", Color.white);

        return _cachedDustMaterial;
    }

    private void OnDestroy()
    {
        if (followCoroutine != null)
        {
            StopCoroutine(followCoroutine);
        }
    }
}
