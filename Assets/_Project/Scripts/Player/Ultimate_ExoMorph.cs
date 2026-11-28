using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Habilidade Ultimate do EXO-MORPH (Canhão de Convergência).
/// Os 4 braços convergem à frente do jogador, carregam energia e disparam um feixe estreito e perfurante.
/// </summary>
public class Ultimate_ExoMorph : MonoBehaviour
{
    [Header("Tempos da Sequência")]
    public float convergeChargeDuration = 0.45f;
    public float beamActiveDuration = 0.28f;
    public float recoveryDuration = 0.22f;

    [Header("Combate e Feixe")]
    public int beamDamage = 210;
    public float beamRange = 14.0f;
    public float beamWidth = 0.85f;
    public float beamHeight = 1.6f;
    public float beamKnockback = 6.5f;

    [Header("Visual do Feixe")]
    public Color outerBeamColor = new Color(0.15f, 0.90f, 1.0f, 0.9f);
    public Color coreBeamColor = new Color(1.0f, 1.0f, 1.0f, 1.0f);
    public float outerBeamWidth = 0.48f;
    public float coreBeamWidth = 0.18f;

    private bool isUltActive = false;
    private PlayerUltimate playerUltimate;
    private Player_WeaponManager weaponManager;
    private PlayerAttributesOffensive playerAttributes;
    private PlayerHealth playerHealth;
    private Tier4EffectManager tier4Manager;

    private void Awake()
    {
        CacheComponents();
    }

    private void CacheComponents()
    {
        if (playerUltimate == null)
            playerUltimate = GetComponent<PlayerUltimate>() ?? GetComponentInParent<PlayerUltimate>();
        if (weaponManager == null)
            weaponManager = GetComponent<Player_WeaponManager>() ?? GetComponentInChildren<Player_WeaponManager>();
        if (playerAttributes == null)
            playerAttributes = GetComponent<PlayerAttributesOffensive>() ?? GetComponentInChildren<PlayerAttributesOffensive>();
        if (playerHealth == null)
            playerHealth = GetComponent<PlayerHealth>() ?? GetComponentInChildren<PlayerHealth>();
        if (tier4Manager == null)
            tier4Manager = GetComponent<Tier4EffectManager>() ?? GetComponentInChildren<Tier4EffectManager>();
    }

    /// <summary>
    /// Chamado pelo PlayerUltimate.cs quando a tecla U é pressionada com o EXO-MORPH equipado.
    /// </summary>
    public void ExecuteUltimate()
    {
        if (isUltActive) return;

        CacheComponents();
        StartCoroutine(ConvergenceBeamRoutine());
    }

    private IEnumerator ConvergenceBeamRoutine()
    {
        isUltActive = true;

        ExoMorphWeapon exoWeapon = null;
        if (weaponManager != null && weaponManager.currentWeapon != null)
        {
            exoWeapon = weaponManager.currentWeapon.GetComponent<ExoMorphWeapon>();
        }
        if (exoWeapon == null)
        {
            exoWeapon = GetComponentInChildren<ExoMorphWeapon>();
        }

        if (exoWeapon != null)
        {
            exoWeapon.SetExternalControl(true);
        }

        // Cria esfera de carregamento no ponto focal
        GameObject chargeOrb = CreateChargeOrb();
        float elapsed = 0f;

        while (elapsed < convergeChargeDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / convergeChargeDuration);

            if (exoWeapon != null)
            {
                exoWeapon.SetArmsConvergencePose(Mathf.Lerp(0.1f, 0.95f, t), t);
            }

            if (chargeOrb != null)
            {
                Vector3 focusPos = exoWeapon != null
                    ? exoWeapon.GetConvergenceWorldOrigin(1.15f)
                    : transform.position + Vector3.up * 1.05f + transform.forward * 1.15f;
                chargeOrb.transform.position = focusPos;
                float scale = Mathf.Lerp(0.06f, 0.38f, t);
                chargeOrb.transform.localScale = Vector3.one * scale;
            }

            yield return null;
        }

        if (chargeOrb != null) Destroy(chargeOrb);

        // Calcula direção e origem do feixe
        Vector3 forward = transform.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.001f) forward = Vector3.forward;
        forward.Normalize();

        Vector3 beamOrigin = exoWeapon != null
            ? exoWeapon.GetConvergenceWorldOrigin(1.1f)
            : transform.position + Vector3.up * 1.05f + forward * 1.1f;

        // Dispara o feixe visual e aplica dano perfurante em linha reta
        GameObject beamObj = SpawnConvergenceBeamVisual(beamOrigin, forward);
        ApplyPiercingBeamDamage(beamOrigin, forward);

        yield return new WaitForSeconds(beamActiveDuration);

        if (beamObj != null) Destroy(beamObj);

        // Retorna os braços à posição normal
        if (exoWeapon != null)
        {
            exoWeapon.SetExternalControl(false);
        }

        yield return new WaitForSeconds(recoveryDuration);

        isUltActive = false;
        if (playerUltimate != null)
        {
            playerUltimate.EndUltimateSequence();
        }
    }

    private void ApplyPiercingBeamDamage(Vector3 origin, Vector3 forward)
    {
        Vector3 boxCenter = origin + forward * (beamRange * 0.5f);
        Vector3 halfExtents = new Vector3(beamWidth * 0.5f, beamHeight * 0.5f, beamRange * 0.5f);
        Quaternion orientation = Quaternion.LookRotation(forward, Vector3.up);

        Collider[] hits = Physics.OverlapBox(boxCenter, halfExtents, orientation, ~0, QueryTriggerInteraction.Collide);
        HashSet<GameObject> hitTargets = new HashSet<GameObject>();

        foreach (Collider col in hits)
        {
            if (col == null || col.transform.IsChildOf(transform)) continue;

            MerchantVFX merchant = col.GetComponent<MerchantVFX>() ?? col.GetComponentInParent<MerchantVFX>();
            if (merchant != null && !hitTargets.Contains(merchant.gameObject))
            {
                hitTargets.Add(merchant.gameObject);
                merchant.TriggerMerchantHitReaction(col.ClosestPoint(origin));
            }

            InvulnerableShieldNPC shield = col.GetComponent<InvulnerableShieldNPC>() ?? col.GetComponentInParent<InvulnerableShieldNPC>();
            if (shield != null && !hitTargets.Contains(shield.gameObject))
            {
                hitTargets.Add(shield.gameObject);
                shield.TriggerShield(col.ClosestPoint(origin));
            }

            DummyHealth enemy = col.GetComponent<DummyHealth>() ?? col.GetComponentInParent<DummyHealth>();
            ShardSwarmHealth swarm = col.GetComponent<ShardSwarmHealth>() ?? col.GetComponentInParent<ShardSwarmHealth>();

            if (enemy == null && swarm == null) continue;

            GameObject targetGO = enemy != null ? enemy.gameObject : swarm.gameObject;
            if (hitTargets.Contains(targetGO)) continue;
            hitTargets.Add(targetGO);

            int finalDamage = CalculateBeamDamage(out bool isCritical);

            if (enemy != null)
            {
                enemy.TakeDamage(finalDamage, isCritical);
                NotifyTier4(enemy.gameObject, finalDamage, isCritical, enemy.CurrentHealth > 0);
            }
            else if (swarm != null)
            {
                swarm.TakeDamage(finalDamage, isCritical);
                NotifyTier4(swarm.gameObject, finalDamage, isCritical, swarm.CurrentHealth > 0);
            }

            if (beamKnockback > 0f)
            {
                Rigidbody enemyRb = col.GetComponent<Rigidbody>() ?? col.GetComponentInParent<Rigidbody>();
                if (enemyRb != null && !enemyRb.isKinematic)
                {
                    float resist = enemy != null ? enemy.knockbackResistance : 0f;
                    float force = Mathf.Max(0f, beamKnockback * (1f - resist));
                    enemyRb.AddForce(forward * force, ForceMode.Impulse);
                }
            }
        }
    }

    private int CalculateBeamDamage(out bool isCritical)
    {
        float dmg = beamDamage;
        isCritical = false;

        if (playerAttributes != null)
            dmg *= playerAttributes.baseDamageMultiplier;
        if (playerHealth != null)
            dmg *= playerHealth.damageMultiplier;

        if (playerAttributes != null && Random.Range(0f, 100f) < playerAttributes.critChance)
        {
            dmg *= playerAttributes.critMultiplier;
            isCritical = true;
        }

        return Mathf.Max(1, Mathf.RoundToInt(dmg));
    }

    private void NotifyTier4(GameObject target, int finalDamage, bool isCritical, bool survived)
    {
        if (tier4Manager == null)
        {
            tier4Manager = GetComponent<Tier4EffectManager>()
                        ?? GetComponentInParent<Tier4EffectManager>()
                        ?? FindFirstObjectByType<Tier4EffectManager>();
        }
        if (tier4Manager == null) return;

        tier4Manager.ApplyDamageDealtEffects(finalDamage);
        tier4Manager.ApplyAreaDamageEffects(target, finalDamage);
        if (survived)
        {
            tier4Manager.ApplyOnHitEffects(target, isCritical);
        }
    }

    private GameObject CreateChargeOrb()
    {
        GameObject orb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        orb.name = "ExoMorph_UltChargeOrb";
        Collider col = orb.GetComponent<Collider>();
        if (col != null) Destroy(col);

        Renderer rend = orb.GetComponent<Renderer>();
        if (rend != null)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
            Material mat = new Material(shader);
            mat.SetColor("_BaseColor", outerBeamColor);
            mat.color = outerBeamColor;
            rend.sharedMaterial = mat;
        }

        orb.transform.localScale = Vector3.one * 0.06f;
        return orb;
    }

    private GameObject SpawnConvergenceBeamVisual(Vector3 origin, Vector3 forward)
    {
        GameObject root = new GameObject("ExoMorph_ConvergenceBeam");
        Vector3 endPos = origin + forward * beamRange;

        CreateBeamLine(root.transform, "OuterBeam", origin, endPos, outerBeamWidth, outerBeamColor);
        CreateBeamLine(root.transform, "CoreBeam", origin, endPos, coreBeamWidth, coreBeamColor);

        return root;
    }

    private void CreateBeamLine(Transform parent, string lineName, Vector3 start, Vector3 end, float width, Color color)
    {
        GameObject go = new GameObject(lineName);
        go.transform.SetParent(parent, false);

        LineRenderer lr = go.AddComponent<LineRenderer>();
        lr.positionCount = 2;
        lr.useWorldSpace = true;
        lr.SetPosition(0, start);
        lr.SetPosition(1, end);
        lr.startWidth = width;
        lr.endWidth = width * 0.7f;
        lr.numCapVertices = 4;

        Shader shader = Shader.Find("Universal Render Pipeline/Unlit")
                     ?? Shader.Find("Sprites/Default")
                     ?? Shader.Find("Unlit/Color");
        Material mat = new Material(shader);
        mat.SetColor("_BaseColor", color);
        mat.color = color;
        lr.sharedMaterial = mat;
    }
}
