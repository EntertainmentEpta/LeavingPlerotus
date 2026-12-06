using UnityEngine;
using System.Collections;
using System.Collections.Generic;

/// <summary>
/// Efeito de Impacto e Onda de Choque Exclusivo do Boss (AoE Knockback).
/// Substitui quads laranjas por uma linda onda de choque circular expansiva com LineRenderer e luz mística.
/// </summary>
public class BossAoEShockwave : MonoBehaviour
{
    [Header("💥 Parâmetros do Impacto Exclusivo do Boss")]
    public float shockwaveRadius = 6.0f;
    public int shockwaveDamage = 35;
    public float knockbackForce = 5.0f;
    public float upwardForce = 0.20f;

    [Header("✨ Estética Visual (Cristal Roxo/Ciano)")]
    public Color shockwaveColor = new Color(0.75f, 0.25f, 1.00f, 0.90f); // Roxo Místico
    public Color innerGlowColor = new Color(0.20f, 0.85f, 1.00f, 0.90f); // Ciano Brilhante
    public float duration = 0.65f;
    private static readonly Collider[] sharedOverlapBuf = new Collider[24];

    public static void TriggerBossExplosion(Vector3 centerPosition, float radius = 6.0f, int damage = 35, float pushForce = 5.0f)
    {
        GameObject shockwaveObj = new GameObject("Boss_Exclusive_Shockwave");
        shockwaveObj.transform.position = centerPosition;

        BossAoEShockwave script = shockwaveObj.AddComponent<BossAoEShockwave>();
        script.shockwaveRadius = radius;
        script.shockwaveDamage = damage;
        script.knockbackForce = pushForce;
        script.ExecuteBlast();
    }

    public void ExecuteBlast()
    {
        StartCoroutine(BlastRoutine());
    }

    private IEnumerator BlastRoutine()
    {
        // 1. Aplica o Dano (quando > 0) e o Knockback real no Player (sem alocação de array GC!)
        int hitCount = Physics.OverlapSphereNonAlloc(transform.position, shockwaveRadius, sharedOverlapBuf);
        for (int i = 0; i < hitCount; i++)
        {
            Collider hit = sharedOverlapBuf[i];
            if (hit == null || !hit.CompareTag("Player")) continue;

            PlayerHealth pHealth = hit.GetComponent<PlayerHealth>();
            if (pHealth == null) pHealth = hit.GetComponentInParent<PlayerHealth>();
            bool wasInvuln = (pHealth != null && pHealth.isInvulnerable);

            if (shockwaveDamage > 0 && pHealth != null)
            {
                pHealth.TakeDamage(shockwaveDamage, gameObject);
            }

            if (wasInvuln && shockwaveDamage > 0) continue;

            Vector3 pushDir = Vector3.ProjectOnPlane(hit.transform.position - transform.position, Vector3.up);
            if (pushDir.sqrMagnitude < 0.001f) pushDir = Vector3.forward;
            pushDir.Normalize();

            PlayerM pm = hit.GetComponent<PlayerM>();
            if (pm == null) pm = hit.GetComponentInParent<PlayerM>();
            if (pm != null)
            {
                pm.ApplyExternalKnockback(pushDir * Mathf.Max(11f, knockbackForce), 0.28f);
            }
            else
            {
                Rigidbody pRb = hit.GetComponent<Rigidbody>();
                if (pRb != null && !pRb.isKinematic)
                {
                    pRb.AddForce((pushDir + Vector3.up * upwardForce).normalized * knockbackForce, ForceMode.Impulse);
                }
            }
            break;
        }

        // 2. Luz de Flash Mística de Cristal
        GameObject lightObj = new GameObject("BossBlastLight");
        lightObj.transform.position = transform.position + Vector3.up * 1.2f;
        Light lightComp = lightObj.AddComponent<Light>();
        lightComp.color = shockwaveColor;
        lightComp.intensity = 25f;
        lightComp.range = shockwaveRadius * 1.8f;

        // 3. Cria Anéis Circulares Expansivos elegantes com LineRenderer (Material compartilhado — zero vazamento!)
        int segments = 48;
        GameObject ringObj = new GameObject("CrystalShockwaveRing");
        ringObj.transform.position = transform.position + Vector3.up * 0.05f;

        LineRenderer lr = ringObj.AddComponent<LineRenderer>();
        lr.loop = true;
        lr.positionCount = segments + 1;
        lr.startWidth = 0.4f;
        lr.endWidth = 0.1f;
        lr.useWorldSpace = true;
        lr.numCapVertices = 4;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;

        Material sharedMat = ToxicSmokeZone.GetSharedSpritesDefaultMaterial();
        if (sharedMat != null) lr.sharedMaterial = sharedMat;
        lr.startColor = shockwaveColor;
        lr.endColor = shockwaveColor;

        float elapsed = 0f;
        float animDuration = duration;

        while (elapsed < animDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / animDuration);
            float currentRadius = Mathf.Lerp(0.2f, shockwaveRadius, Mathf.Sin(t * Mathf.PI * 0.5f));
            float alpha = Mathf.Lerp(1.0f, 0f, t * t);

            // Atualiza o círculo
            for (int i = 0; i <= segments; i++)
            {
                float angle = (float)i / segments * Mathf.PI * 2f;
                Vector3 pos = ringObj.transform.position + new Vector3(Mathf.Cos(angle) * currentRadius, 0.03f, Mathf.Sin(angle) * currentRadius);
                lr.SetPosition(i, pos);
            }

            Color currentColor = Color.Lerp(shockwaveColor, innerGlowColor, t);
            currentColor.a = alpha;
            lr.startColor = currentColor;
            lr.endColor = currentColor;
            lr.startWidth = Mathf.Lerp(0.5f, 0.05f, t);
            lr.endWidth = lr.startWidth * 0.6f;

            if (lightComp != null)
            {
                lightComp.intensity = Mathf.Lerp(25f, 0f, t);
            }

            yield return null;
        }

        Destroy(lightObj);
        Destroy(ringObj);
        Destroy(gameObject);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = shockwaveColor;
        Gizmos.DrawWireSphere(transform.position, shockwaveRadius);
    }
}
