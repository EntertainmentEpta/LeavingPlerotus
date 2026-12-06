using UnityEngine;
using System.Collections.Generic;

public class DashHologram : MonoBehaviour
{
    private List<Mesh> meshes = new List<Mesh>();
    private List<Mesh> ownedBakedMeshes = new List<Mesh>();
    private List<Vector3> positions = new List<Vector3>();
    private List<Quaternion> rotations = new List<Quaternion>();
    private Material hologramMaterial;
    
    private float alpha;
    private Color baseTint = Color.white;
    private bool flickerDecoy = false;
    private bool fadeOutSmoothly = false;
    private float totalLifetime = 0.5f;
    private float spawnTime;

    public void Init(Transform target, Vector3 futurePos, Quaternion futureRot, float lifetime, Material mat, float initialAlpha)
    {
        Init(target, futurePos, futureRot, lifetime, mat, initialAlpha, null, false, false);
    }

    public void Init(Transform target, Vector3 futurePos, Quaternion futureRot, float lifetime, Material mat, float initialAlpha, Color? customTint, bool isFlickeringDecoy, bool smoothFadeOut = false)
    {
        // Cria uma cópia única do material para este holograma (destruída em OnDestroy!)
        hologramMaterial = new Material(mat);
        alpha = initialAlpha;
        flickerDecoy = isFlickeringDecoy;
        fadeOutSmoothly = smoothFadeOut;
        totalLifetime = Mathf.Max(0.05f, lifetime);
        spawnTime = Time.time;

        if (customTint.HasValue)
        {
            baseTint = customTint.Value;
            baseTint.a = alpha;
            if (hologramMaterial.HasProperty("_Color")) hologramMaterial.color = baseTint;
            if (hologramMaterial.HasProperty("_BaseColor")) hologramMaterial.SetColor("_BaseColor", baseTint);
            if (hologramMaterial.HasProperty("_EmissionColor"))
            {
                hologramMaterial.EnableKeyword("_EMISSION");
                hologramMaterial.SetColor("_EmissionColor", customTint.Value * (isFlickeringDecoy ? 0.65f : 1.85f));
            }
        }
        else
        {
            // 1. Aplica o valor FIXO de Alpha no material logo na criação
            if (hologramMaterial.HasProperty("_Color"))
            {
                Color col = hologramMaterial.color;
                col.a = alpha;
                baseTint = col;
                hologramMaterial.color = col;
            }
            else if (hologramMaterial.HasProperty("_BaseColor"))
            {
                Color col = hologramMaterial.GetColor("_BaseColor");
                col.a = alpha;
                baseTint = col;
                hologramMaterial.SetColor("_BaseColor", col);
            }
        }

        // Captura apenas malhas reais do modelo (ignora partículas, trails e esferas invisíveis na raiz)
        Renderer[] renderers = target.GetComponentsInChildren<Renderer>(true);

        foreach (var r in renderers)
        {
            if (r == null || r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
            if (r.gameObject.name.EndsWith("_XRaySilhouette")) continue;
            if (!r.gameObject.activeInHierarchy) continue;

            Mesh mesh = null;
            if (r is MeshRenderer mr)
            {
                MeshFilter mf = mr.GetComponent<MeshFilter>();
                if (mf != null) mesh = mf.sharedMesh;
            }
            else if (r is SkinnedMeshRenderer smr)
            {
                smr.updateWhenOffscreen = true;
                mesh = new Mesh();
                smr.BakeMesh(mesh);
                ownedBakedMeshes.Add(mesh);
            }

            if (mesh != null)
            {
                meshes.Add(mesh);
                positions.Add(r.transform.position - target.position);
                rotations.Add(Quaternion.Inverse(target.rotation) * r.transform.rotation);
            }
        }

        transform.position = futurePos;
        transform.rotation = futureRot;

        Destroy(gameObject, lifetime);
    }

    void Update()
    {
        if (hologramMaterial == null) return;

        if (fadeOutSmoothly)
        {
            float t = Mathf.Clamp01((Time.time - spawnTime) / totalLifetime);
            Color c = baseTint;
            c.a = alpha * (1f - t * t);
            if (hologramMaterial.HasProperty("_Color")) hologramMaterial.color = c;
            if (hologramMaterial.HasProperty("_BaseColor")) hologramMaterial.SetColor("_BaseColor", c);
        }
        else if (flickerDecoy)
        {
            float pulse = 0.55f + 0.45f * Mathf.Sin((Time.time - spawnTime) * 26f);
            Color c = baseTint;
            c.a = alpha * pulse;
            if (hologramMaterial.HasProperty("_Color")) hologramMaterial.color = c;
            if (hologramMaterial.HasProperty("_BaseColor")) hologramMaterial.SetColor("_BaseColor", c);
        }

        // Desenha as malhas na tela
        for (int i = 0; i < meshes.Count; i++)
        {
            Vector3 worldPos = transform.position + (transform.rotation * positions[i]);
            Quaternion worldRot = transform.rotation * rotations[i];
            
            Graphics.DrawMesh(meshes[i], worldPos, worldRot, hologramMaterial, gameObject.layer, null, 0);
        }
    }

    void OnDestroy()
    {
        for (int i = 0; i < ownedBakedMeshes.Count; i++)
        {
            if (ownedBakedMeshes[i] != null) Destroy(ownedBakedMeshes[i]);
        }
        ownedBakedMeshes.Clear();
        meshes.Clear();

        if (hologramMaterial != null)
        {
            Destroy(hologramMaterial);
            hologramMaterial = null;
        }
    }
}