using UnityEngine;
using System.Collections;
using System.Collections.Generic;

public enum HandSide
{
    Left,
    Right
}

public enum BossMeleeHitboxShape
{
    ConeArc,
    Rectangle,
    Circle
}

/// <summary>
/// Script de Hitbox & Trail exclusivo de UMA mão específica do Boss.
///  • SEM TELEPORTES: Mantém o movimento contínuo sem solavancos.
///  • SINCRONIA IMEDIATA: Ativa a janela de impacto no frame exato do golpe, sem atraso artificial.
///  • TRAVA ANTI-MORTE INSTANTÂNEA GLOBAL: Garante exatamente 1 hit por ataque por golpe do Boss (elimina multi-hit das duas mãos).
///  • VARREDURA DE ALCANCE CALIBRADA: Alcance de 4.8m para acompanhar a escala e o porte do Boss novo.
/// </summary>
public class BossHandHitbox : MonoBehaviour
{
    [Header("Identificação da Mão")]
    public HandSide handSide = HandSide.Right;

    [Header("GameObject da Mão para o Trail (Inspector)")]
    [Tooltip("Arraste aqui o GameObject 'hand' (coordenada/ponto na mão) para o Trail seguir exatamente ele.")]
    public Transform handTransform;

    [Header("Configurações de Dano & Hitbox desta Mão")]
    public Collider handCollider;
    public int damage = 35;
    public float knockbackForce = 12.0f;
    [Tooltip("Raio real de varredura frontal (calibrado 1:1 com o arco visual 3D do golpe).")]
    public float raioVarreduraArco = 3.6f;

    [Header("Sincronização com Animação")]
    public float duracaoJanelaImpacto = 0.35f;

    [Header("VFX & Trail Exclusivo desta Mão")]
    public BossMeleeTrail meleeTrail;
    public GameObject vfxImpactoChaoPrefab;
    public GameObject vfxAtaqueMeleePrefab;

    private bool isActive = false;
    private bool hasHitPlayerThisAttack = false;
    private float activeReachOverride = -1f;
    private float activeHalfAngleOverride = -1f;
    private float activeRectWidthOverride = 2.4f;
    private BossMeleeHitboxShape activeShape = BossMeleeHitboxShape.ConeArc;
    private BossController bossController;
    private Coroutine attackRoutine;
    private Transform playerTransformCached;

    void Awake()
    {
        if (handCollider == null)
            handCollider = GetComponent<Collider>();

        if (handCollider != null)
        {
            handCollider.isTrigger = true;
            handCollider.enabled = false;
        }

        bossController = GetComponentInParent<BossController>();

        // Garante que o Trail esteja posicionado no GameObject hand da mão (sem ?? em UnityEngine.Object!)
        Transform targetTrailTransform = handTransform != null ? handTransform : transform;
        if (meleeTrail == null) meleeTrail = targetTrailTransform.GetComponent<BossMeleeTrail>();
        if (meleeTrail == null) meleeTrail = targetTrailTransform.gameObject.AddComponent<BossMeleeTrail>();
    }

    private Transform GetPlayerTransform()
    {
        if (playerTransformCached == null)
        {
            if (bossController != null && bossController.playerTransform != null)
            {
                playerTransformCached = bossController.playerTransform;
            }
            else
            {
                GameObject p = GameObject.FindGameObjectWithTag("Player");
                if (p != null) playerTransformCached = p.transform;
            }
        }
        return playerTransformCached;
    }

    /// <summary>
    /// Ativa a hitbox imediatamente no momento do impacto disparado pelo BossController,
    /// respeitando exatamente o formato (ConeArc, Rectangle ou Circle), alcance e largura configurados.
    /// </summary>
    public void EnableHitbox(
        float totalDuration,
        int attackDamage = 35,
        float pushForce = 15f,
        float customReach = -1f,
        float customHalfAngle = -1f,
        BossMeleeHitboxShape shape = BossMeleeHitboxShape.ConeArc,
        float customRectWidth = 2.4f)
    {
        damage = attackDamage;
        knockbackForce = pushForce;
        activeReachOverride = customReach;
        activeHalfAngleOverride = customHalfAngle;
        activeShape = shape;
        activeRectWidthOverride = Mathf.Max(0.6f, customRectWidth);
        hasHitPlayerThisAttack = false;

        if (attackRoutine != null) StopCoroutine(attackRoutine);
        attackRoutine = StartCoroutine(RotinaAtivacaoImediata(totalDuration > 0.05f ? totalDuration : duracaoJanelaImpacto));
    }

    private IEnumerator RotinaAtivacaoImediata(float activeWindow)
    {
        OnAnimationEvent_EnableHitbox();
        CheckActiveShapeHit(); // Checagem imediata no frame 0 do impacto!

        yield return new WaitForSeconds(activeWindow);

        DisableHitbox();
    }

    // =========================================================================
    // ANIMATION EVENTS (Controlados pelos marcadores da timeline ou pelo controller)
    // =========================================================================

    public void OnAnimationEvent_EnableHitbox()
    {
        isActive = true;
        hasHitPlayerThisAttack = false;
        if (handCollider != null) handCollider.enabled = true;
    }

    public void OnAnimationEvent_EnableTrailOnly()
    {
        if (meleeTrail != null) meleeTrail.AtivarTrail(0.45f);
    }

    public void OnAnimationEvent_DisableTrailOnly()
    {
        if (meleeTrail != null) meleeTrail.DesativarTrail();
    }

    public void OnAnimationEvent_DisableHitbox()
    {
        DisableHitbox();
    }

    public void OnAnimationEvent_GroundImpact()
    {
        Transform player = GetPlayerTransform();
        if (vfxImpactoChaoPrefab != null && player != null)
        {
            Vector3 posImpacto = player.position + Vector3.up * 0.1f;
            Instantiate(vfxImpactoChaoPrefab, posImpacto, Quaternion.identity);
        }
        BossController.TriggerCameraShake(0.3f, 0.2f);
    }

    public void DisableHitbox()
    {
        isActive = false;
        hasHitPlayerThisAttack = false;
        activeReachOverride = -1f;
        activeHalfAngleOverride = -1f;
        activeShape = BossMeleeHitboxShape.ConeArc;
        activeRectWidthOverride = 2.4f;
        if (handCollider != null) handCollider.enabled = false;
        if (meleeTrail != null) meleeTrail.DesativarTrail();
    }

    private bool IsBossInValidActiveStrike()
    {
        if (bossController == null) return true;
        // Não bloqueia por IsRecovering pois o BossController entra no loop de recovery logo após
        // chamar EnableHitbox(duration); a janela fecha automaticamente ao fim de activeWindow!
        return bossController.isAttacking && !bossController.IsStunned && !bossController.IsDead;
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!isActive || hasHitPlayerThisAttack) return;
        // Em golpes com formato calibrado (ConeArc/Rectangle/Circle), a detecção exata é 100% controlada por CheckActiveShapeHit
        // para garantir correspondência 1:1 com a hitbox visual (evita acertos fantasmas pelas costas ou lateral do braço!).
        if (activeReachOverride > 0.5f) return;
        if (!IsBossInValidActiveStrike())
        {
            DisableHitbox();
            return;
        }
        if (other.CompareTag("Player"))
        {
            AplicarDanoEKnockbackNoPlayer(other.gameObject);
        }
    }

    private void Update()
    {
        CheckActiveShapeHit();
    }

    private void CheckActiveShapeHit()
    {
        // Varredura calibrada 1:1 com o formato real do golpe (ConeArc, Rectangle ou Circle)
        if (!isActive || hasHitPlayerThisAttack) return;
        if (!IsBossInValidActiveStrike())
        {
            DisableHitbox();
            return;
        }

        Transform player = GetPlayerTransform();
        if (player == null) return;

        Transform rootBoss = bossController != null ? bossController.transform : transform.root;
        Vector3 bossPos = rootBoss != null ? rootBoss.position : transform.position;
        Vector3 flatToPlayer = Vector3.ProjectOnPlane(player.position - bossPos, Vector3.up);
        float flatDist = flatToPlayer.magnitude;
        float heightDiff = Mathf.Abs(player.position.y - bossPos.y);
        if (heightDiff > 2.6f) return;

        Vector3 originHand = handTransform != null ? handTransform.position : transform.position;
        float distHand = Vector3.Distance(originHand, player.position + Vector3.up * 1.0f);

        float reach = activeReachOverride > 0.5f ? activeReachOverride : Mathf.Clamp(raioVarreduraArco, 3.1f, 3.8f);
        float maxHalfAngle = activeHalfAngleOverride > 5f ? activeHalfAngleOverride : 56f;

        Vector3 bossForward = Vector3.ProjectOnPlane(rootBoss != null ? rootBoss.forward : transform.forward, Vector3.up);
        if (bossForward.sqrMagnitude < 0.001f) bossForward = Vector3.forward;
        bossForward.Normalize();
        Vector3 bossRight = Vector3.Cross(Vector3.up, bossForward).normalized;

        Vector3 dirToPlayer = flatDist > 0.01f ? (flatToPlayer / flatDist) : bossForward;
        float angle = Vector3.Angle(bossForward, dirToPlayer);

        bool isHit = false;
        if (activeShape == BossMeleeHitboxShape.Circle)
        {
            isHit = flatDist <= (reach + 0.15f);
        }
        else if (activeShape == BossMeleeHitboxShape.Rectangle)
        {
            float forwardDist = Vector3.Dot(flatToPlayer, bossForward);
            float sideDist = Mathf.Abs(Vector3.Dot(flatToPlayer, bossRight));
            float halfW = (activeRectWidthOverride * 0.5f) + 0.15f;
            isHit = forwardDist >= -0.20f && forwardDist <= (reach + 0.15f) && sideDist <= halfW;
        }
        else // ConeArc
        {
            bool hitByActiveArc = flatDist <= (reach + 0.12f) && angle <= maxHalfAngle;
            bool hitDirectlyByHand = distHand <= 0.95f && angle <= Mathf.Min(92f, maxHalfAngle + 10f);
            isHit = hitByActiveArc || hitDirectlyByHand;
        }

        if (isHit)
        {
            AplicarDanoEKnockbackNoPlayer(player.gameObject);
        }
    }

    private void AplicarDanoEKnockbackNoPlayer(GameObject player)
    {
        if (player == null || hasHitPlayerThisAttack) return;

        // Trava compartilhada anti-multi-hit: se a outra mão já acertou neste golpe há menos de 0.35s, ignora
        if (bossController != null)
        {
            if (Time.time - bossController.lastMeleeHitPlayerTime < 0.35f)
            {
                hasHitPlayerThisAttack = true;
                return;
            }
            bossController.lastMeleeHitPlayerTime = Time.time;
        }

        hasHitPlayerThisAttack = true;

        PlayerHealth playerHealth = player.GetComponent<PlayerHealth>();
        if (playerHealth == null) playerHealth = player.GetComponentInParent<PlayerHealth>();
        bool wasInvulnerable = (playerHealth != null && playerHealth.isInvulnerable);
        if (playerHealth != null)
        {
            playerHealth.TakeDamage(damage, bossController != null ? bossController.gameObject : gameObject);
        }

        if (wasInvulnerable) return;

        Vector3 knockOrigin = bossController != null ? bossController.transform.position : transform.position;
        Vector3 pushDir = Vector3.ProjectOnPlane(player.transform.position - knockOrigin, Vector3.up);
        if (pushDir.sqrMagnitude < 0.001f) pushDir = transform.forward;
        pushDir.Normalize();

        PlayerM playerMove = player.GetComponent<PlayerM>();
        if (playerMove == null) playerMove = player.GetComponentInParent<PlayerM>();
        if (playerMove != null)
        {
            playerMove.ApplyExternalKnockback(pushDir * Mathf.Clamp(knockbackForce * 1.65f, 22f, 28f), 0.30f);
        }
        else
        {
            Rigidbody playerRb = player.GetComponent<Rigidbody>();
            if (playerRb == null) playerRb = player.GetComponentInParent<Rigidbody>();
            if (playerRb != null && !playerRb.isKinematic)
            {
                playerRb.AddForce((pushDir + Vector3.up * 0.25f).normalized * Mathf.Max(22f, knockbackForce * 1.6f), ForceMode.Impulse);
            }
        }

        Vector3 hitPos = player.transform.position + Vector3.up * 1.05f;
        if (vfxAtaqueMeleePrefab != null)
        {
            Instantiate(vfxAtaqueMeleePrefab, hitPos, Quaternion.identity);
        }
        else
        {
            VFXManager.Play(VFXType.BossPunchImpact, hitPos, Quaternion.identity);
        }

        VFXManager.Play(VFXType.ImpactFrame, hitPos, Quaternion.identity);
        VFXManager.Play(VFXType.ImpactEyeCandy, hitPos, Quaternion.identity);
        if (bossController != null)
        {
            bossController.TriggerHeavyPlayerHitFeedback(0.42f, 0.36f, 0.065f);
        }
        else
        {
            BossController.TriggerCameraShake(0.42f, 0.36f);
        }

        if (bossController != null && bossController.showDebugLog)
            Debug.Log($"[BossHandHitbox - {handSide}] Golpe pesado acertou o player! Dano: {damage}");
    }
}
