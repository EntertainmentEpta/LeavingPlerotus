using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Movimento compartilhado do Nexugo e dos fragmentos, no mesmo padrão dos mobs atuais (Spider/Golem):
/// Rigidbody + NavMesh.CalculatePath, sem NavMeshAgent (a NavMesh é assada em runtime).
/// </summary>
public class NexugoMotor
{
    private readonly Transform owner;
    private readonly Rigidbody rb;
    private readonly NavMeshPath path = new NavMeshPath();
    private int cornerIndex;
    private float repathTimer;
    private Vector3 lastTarget;

    public float RepathInterval = 0.25f;

    public NexugoMotor(Transform owner, Rigidbody rb)
    {
        this.owner = owner;
        this.rb = rb;
    }

    /// <summary>Recalcula o caminho até o alvo de tempos em tempos (ou se o alvo andou muito).</summary>
    public void UpdatePath(Vector3 target, float deltaTime)
    {
        repathTimer -= deltaTime;
        if (repathTimer > 0f && (target - lastTarget).sqrMagnitude < 1f) return;
        repathTimer = RepathInterval;
        lastTarget = target;

        if (NavMesh.SamplePosition(owner.position, out NavMeshHit startHit, 3.5f, NavMesh.AllAreas) &&
            NavMesh.SamplePosition(target, out NavMeshHit targetHit, 3.5f, NavMesh.AllAreas) &&
            NavMesh.CalculatePath(startHit.position, targetHit.position, NavMesh.AllAreas, path) &&
            path.corners != null && path.corners.Length > 1)
        {
            cornerIndex = 1;
            return;
        }

        path.ClearCorners();
        cornerIndex = 0;
    }

    /// <summary>Direção plana para seguir o caminho (ou direto ao alvo, se não houver caminho).</summary>
    public Vector3 GetSteerDirection(Vector3 target)
    {
        Vector3[] corners = path.corners;
        if (corners != null && corners.Length > 1)
        {
            while (cornerIndex < corners.Length - 1)
            {
                Vector3 toCorner = corners[cornerIndex] - owner.position;
                toCorner.y = 0f;
                if (toCorner.magnitude < 0.6f) cornerIndex++;
                else break;
            }

            if (cornerIndex < corners.Length)
            {
                Vector3 dir = corners[cornerIndex] - owner.position;
                dir.y = 0f;
                if (dir.sqrMagnitude > 0.01f) return dir.normalized;
            }
        }

        Vector3 direct = target - owner.position;
        direct.y = 0f;
        return direct.sqrMagnitude > 0.001f ? direct.normalized : Vector3.zero;
    }

    /// <summary>Aplica velocidade horizontal mantendo a gravidade e acompanhando rampas.</summary>
    public void Move(Vector3 flatDir, float speed)
    {
        if (rb == null || rb.isKinematic) return;
        Vector3 desired = new Vector3(flatDir.x * speed, rb.linearVelocity.y, flatDir.z * speed);

        if (Physics.Raycast(owner.position + Vector3.up * 0.5f, Vector3.down, out RaycastHit hit, 1.6f, ~0, QueryTriggerInteraction.Ignore) &&
            hit.normal.y > 0.45f && !hit.collider.transform.IsChildOf(owner))
        {
            Vector3 slope = Vector3.ProjectOnPlane(flatDir, hit.normal);
            if (slope.sqrMagnitude > 0.0001f)
            {
                slope = slope.normalized * speed;
                desired = new Vector3(slope.x, Mathf.Clamp(slope.y, Mathf.Min(rb.linearVelocity.y, -0.5f), 2f), slope.z);
            }
        }

        rb.linearVelocity = desired;
    }

    public void Stop()
    {
        if (rb == null || rb.isKinematic) return;
        rb.linearVelocity = new Vector3(0f, Mathf.Min(rb.linearVelocity.y, 0f), 0f);
    }

    /// <summary>True se há parede de verdade (não chão/rampa) logo à frente.</summary>
    public bool HasWallAhead(Vector3 flatDir, float distance)
    {
        int mask = (1 << 0) | (1 << 3);
        RaycastHit[] hits = Physics.SphereCastAll(owner.position + Vector3.up * 0.5f, 0.25f, flatDir, distance, mask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < hits.Length; i++)
        {
            if (hits[i].collider.transform.IsChildOf(owner)) continue;
            if (hits[i].normal.y > 0.45f) continue;
            return true;
        }
        return false;
    }

    public static float FlatDistance(Vector3 a, Vector3 b)
    {
        float dx = a.x - b.x, dz = a.z - b.z;
        return Mathf.Sqrt(dx * dx + dz * dz);
    }

    public static Vector3 FlatDirection(Vector3 from, Vector3 to, Vector3 fallback)
    {
        Vector3 d = to - from;
        d.y = 0f;
        return d.sqrMagnitude > 0.001f ? d.normalized : fallback;
    }
}
