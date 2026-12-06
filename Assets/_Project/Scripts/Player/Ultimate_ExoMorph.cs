using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Habilidade Ultimate do EXO-MORPH (Canhão de Convergência).
/// Os 4 braços convergem à frente do jogador, carregam energia na ponta e disparam um feixe estreito e perfurante.
/// </summary>
public class Ultimate_ExoMorph : MonoBehaviour
{
    private const int BeamSegments = 20;

    [Header("Tempos da Sequência")]
    [Tooltip("Tempo (em segundos) que os 4 braços levam para convergir e carregar a energia antes do disparo.")]
    public float convergeChargeDuration = 0.45f;

    [Tooltip("Tempo (em segundos) que o feixe de energia permanece ativo atravessando o campo.")]
    public float beamActiveDuration = 0.30f;

    [Tooltip("Tempo (em segundos) para os braços retornarem à pose normal após o disparo.")]
    public float recoveryDuration = 0.22f;

    [Header("Combate e Feixe")]
    [Tooltip("Dano base causado pelo feixe em cada inimigo atravessado.")]
    public int beamDamage = 210;

    [Tooltip("Alcance máximo (metros) do feixe de energia em linha reta.")]
    public float beamRange = 14.0f;

    [Tooltip("Largura (metros) da área de dano perfurante do feixe.")]
    public float beamWidth = 0.85f;

    [Tooltip("Altura (metros) da área de detecção vertical do feixe.")]
    public float beamHeight = 1.6f;

    [Tooltip("Força de empurrão (knockback) aplicada aos inimigos atingidos pelo feixe.")]
    public float beamKnockback = 6.5f;

    [Header("Visual do Feixe")]
    [Tooltip("Cor da aura externa do feixe de energia.")]
    public Color outerBeamColor = new Color(0.10f, 0.88f, 1.00f, 0.78f);

    [Tooltip("Cor do núcleo central de alta intensidade do feixe.")]
    public Color coreBeamColor = new Color(0.95f, 1.00f, 1.00f, 1.00f);

    [Tooltip("Cor do arco espiralado de energia ao redor do feixe.")]
    public Color spiralArcColor = new Color(0.35f, 0.65f, 1.00f, 0.90f);

    [Tooltip("Largura visual da aura externa do feixe.")]
    public float outerBeamWidth = 0.56f;

    [Tooltip("Largura visual do núcleo central do feixe.")]
    public float coreBeamWidth = 0.16f;

    [Tooltip("Largura visual do arco espiralado ao redor do feixe.")]
    public float spiralArcWidth = 0.06f;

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

        // Fase 1: Convergência dos 4 braços com esfera de energia na ponta exata
        GameObject chargeOrb = CreateChargeOrb();
        float elapsed = 0f;

        while (elapsed < convergeChargeDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / convergeChargeDuration);

            if (exoWeapon != null)
            {
                exoWeapon.SetArmsConvergencePose(Mathf.Lerp(0.15f, 0.95f, t), t);
            }

            if (chargeOrb != null)
            {
                Vector3 tipPos = GetBeamOrigin(exoWeapon, transform.forward);
                chargeOrb.transform.position = tipPos;
                float scale = Mathf.Lerp(0.06f, 0.34f, t);
                chargeOrb.transform.localScale = Vector3.one * scale;
            }

            yield return null;
        }

        if (chargeOrb != null) Destroy(chargeOrb);

        // Calcula direção frontal nivelada
        Vector3 forward = transform.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.001f) forward = Vector3.forward;
        forward.Normalize();

        Vector3 beamOrigin = GetBeamOrigin(exoWeapon, forward);

        // Fase 2: Disparo do feixe em 3 camadas + dano perfurante em linha reta
        GameObject beamRoot = CreateBeamVisualRoot(
            out LineRenderer glowLine,
            out LineRenderer coreLine,
            out LineRenderer spiralLine);

        ApplyPiercingBeamDamage(beamOrigin, forward);

        float fireElapsed = 0f;
        while (fireElapsed < beamActiveDuration)
        {
            fireElapsed += Time.deltaTime;
            float progress = Mathf.Clamp01(fireElapsed / beamActiveDuration);
            Vector3 currentOrigin = GetBeamOrigin(exoWeapon, forward);

            UpdateBeamVisualFrame(glowLine, coreLine, spiralLine, currentOrigin, forward, progress);
            yield return null;
        }

        if (beamRoot != null) Destroy(beamRoot);

        // Fase 3: Retorna os braços à pose normal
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

    private Vector3 GetBeamOrigin(ExoMorphWeapon exoWeapon, Vector3 forward)
    {
        if (exoWeapon != null)
        {
            return exoWeapon.GetConvergenceTipWorldPosition();
        }
        return transform.position + Vector3.up * 1.05f + forward.normalized * 1.8f;
    }

    // ========================================================================
    // Dano Perfurante em Linha Reta
    // ========================================================================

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

    // ========================================================================
    // Visual do Feixe em 3 Camadas
    // ========================================================================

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

    private GameObject CreateBeamVisualRoot(
        out LineRenderer glowLine,
        out LineRenderer coreLine,
        out LineRenderer spiralLine)
    {
        GameObject root = new GameObject("ExoMorph_ConvergenceBeam");
        glowLine   = CreateSegmentedLine(root.transform, "OuterGlowBeam", outerBeamColor);
        coreLine   = CreateSegmentedLine(root.transform, "CoreBeam", coreBeamColor);
        spiralLine = CreateSegmentedLine(root.transform, "SpiralArcBeam", spiralArcColor);
        return root;
    }

    private LineRenderer CreateSegmentedLine(Transform parent, string lineName, Color color)
    {
        GameObject go = new GameObject(lineName);
        go.transform.SetParent(parent, false);

        LineRenderer lr = go.AddComponent<LineRenderer>();
        lr.positionCount = BeamSegments;
        lr.useWorldSpace = true;
        lr.numCapVertices = 4;

        Shader shader = Shader.Find("Universal Render Pipeline/Unlit")
                     ?? Shader.Find("Sprites/Default")
                     ?? Shader.Find("Unlit/Color");
        Material mat = new Material(shader);
        mat.SetColor("_BaseColor", color);
        mat.color = color;
        lr.sharedMaterial = mat;

        return lr;
    }

    private void UpdateBeamVisualFrame(
        LineRenderer glowLine,
        LineRenderer coreLine,
        LineRenderer spiralLine,
        Vector3 origin,
        Vector3 direction,
        float progress01)
    {
        Vector3 endPoint = origin + direction * beamRange;
        Vector3 right = Vector3.Cross(Vector3.up, direction).normalized;
        Vector3 up = Vector3.up;
        float t = Time.time;

        // Afina suavemente no final da duração para dissolver o feixe
        float fadeScale = progress01 > 0.7f ? Mathf.Lerp(1f, 0.1f, (progress01 - 0.7f) / 0.3f) : 1f;
        float pulse = Mathf.Sin(t * 22f) * 0.12f;

        for (int i = 0; i < BeamSegments; i++)
        {
            float u = i / (float)(BeamSegments - 1);
            Vector3 p = Vector3.Lerp(origin, endPoint, u);
            float endFade = Mathf.Sin(u * Mathf.PI);

            if (glowLine != null)
            {
                glowLine.SetPosition(i, p);
            }

            if (coreLine != null)
            {
                float jitter = Mathf.Sin(u * 26f - t * 34f) * 0.025f * endFade;
                coreLine.SetPosition(i, p + right * jitter);
            }

            if (spiralLine != null)
            {
                float spiralAngle = u * 18f - t * 24f;
                float spiralRadius = (0.16f + 0.05f * Mathf.Sin(u * 10f - t * 14f)) * endFade * fadeScale;
                Vector3 spiralOffset = (right * Mathf.Cos(spiralAngle) + up * Mathf.Sin(spiralAngle)) * spiralRadius;
                spiralLine.SetPosition(i, p + spiralOffset);
            }
        }

        if (glowLine != null)
        {
            glowLine.startWidth = (outerBeamWidth + pulse * 0.25f) * fadeScale;
            glowLine.endWidth = (outerBeamWidth * 0.65f + pulse * 0.15f) * fadeScale;
        }

        if (coreLine != null)
        {
            coreLine.startWidth = (coreBeamWidth + pulse * 0.08f) * fadeScale;
            coreLine.endWidth = (coreBeamWidth * 0.65f) * fadeScale;
        }

        if (spiralLine != null)
        {
            spiralLine.startWidth = spiralArcWidth * fadeScale;
            spiralLine.endWidth = spiralArcWidth * 0.5f * fadeScale;
        }
    }
}
