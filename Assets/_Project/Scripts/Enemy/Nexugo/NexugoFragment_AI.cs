using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// IA do fragmento do Nexugo. Não ataca.
/// Prioridade de alvo: Nexugo ferido (cura 15%) → grupo de 4 fragmentos livres (fusão em Nexugo novo)
/// → foge do jogador. Depois de alguns segundos sem alvo, derrete sozinho (sem drop) para a sala não travar.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(DummyHealth))]
public class NexugoFragment_AI : MonoBehaviour
{
    [Header("Referências")]
    [Tooltip("Prefab do Nexugo inteiro, usado na fusão de 4 fragmentos.")]
    public GameObject nexugoPrefab;

    [Header("Movimento")]
    public float moveSpeed = 3.8f;
    public float fleeSpeed = 3.2f;
    [Tooltip("Distância do jogador que o fragmento tenta manter quando não tem alvo.")]
    public float fleeDistance = 6f;
    public float rotationSpeed = 10f;

    [Header("Busca")]
    [Tooltip("Raio em que o fragmento procura Nexugos feridos e outros fragmentos.")]
    public float searchRadius = 25f;
    [Tooltip("Se ligado, o fragmento derrete sozinho depois de um tempo. Desligado: fica fugindo até o jogador matar.")]
    public bool meltWhenIdle = false;
    [Tooltip("Segundos sem alvo até derreter sozinho (só com meltWhenIdle ligado).")]
    public float noTargetTimeout = 10f;
    [Tooltip("Tempo máximo de vida do fragmento, mesmo com alvo (só com meltWhenIdle ligado).")]
    public float maxLifetime = 30f;

    [Header("Cura e Fusão")]
    [Tooltip("Cura aplicada no Nexugo alvo (fração da vida máxima dele).")]
    [Range(0f, 1f)] public float healPercent = 0.15f;
    [Tooltip("Distância para ser absorvido pelo Nexugo ferido.")]
    public float healContactDistance = 1.3f;
    [Tooltip("Distância entre os 4 fragmentos para a fusão acontecer.")]
    public float fuseDistance = 1.6f;

    [Header("Nascimento")]
    [Tooltip("Segundos de invulnerabilidade logo após a divisão, para o mesmo golpe que dividiu o Nexugo não matar os fragmentos junto.")]
    public float spawnInvulnerability = 0.6f;

    [Header("Morte")]
    [Tooltip("Duração do derretimento (morte, timeout ou absorção).")]
    public float meltDuration = 0.5f;

    // ── Estado público ──
    public bool IsConsumed { get; private set; }
    public bool IsAvailableForFusion => !IsConsumed && !isDying && canInteract && launchTimer <= 0f && health != null && health.CurrentHealth > 0;
    public RoomController Room { get; private set; }
    public float CurrentSpeed { get; private set; }
    public bool IsSeeking { get; private set; }

    private DummyHealth health;
    private Rigidbody rb;
    private NexugoMotor motor;
    private NexugoProceduralAnimator anim;
    private Transform player;

    private bool canInteract = true;
    private bool isDying;
    private float launchTimer;
    private float invulnerableTimer;
    private float noTargetTimer;
    private float lifeTimer;
    private float retargetTimer;
    private Nexugo_AI healTarget;
    private Vector3 moveTarget;
    private bool hasMoveTarget;
    private bool fleeing;
    private readonly List<NexugoFragment_AI> group = new List<NexugoFragment_AI>(4);

    private void Awake()
    {
        health = GetComponent<DummyHealth>();
        rb = GetComponent<Rigidbody>();
        anim = GetComponentInChildren<NexugoProceduralAnimator>();
        motor = new NexugoMotor(transform, rb);

        // Fragmento não dá biomassa no abate e nunca renasce Elite
        health.grantsBiomass = false;
        health.eliteRebirthChance = 0f;
    }

    private void OnEnable() => NexugoColony.Register(this);
    private void OnDestroy() => NexugoColony.Unregister(this);

    private void Start()
    {
        rb.freezeRotation = true;
        if (GetComponent<NavMeshBoundaryConstraint>() == null)
            gameObject.AddComponent<NavMeshBoundaryConstraint>();

        // Morte limpa: derrete sem drops (o DummyHealth criaria um EnemyDrops genérico)
        health.onDeathOverride = () => Melt(false);
        health.onDamageTaken += (dmg, src) => anim?.PlayHit();

        if (Room == null) Room = health.owningRoom;
        retargetTimer = Random.Range(0f, 0.2f);
    }

    /// <summary>Chamado pelo Nexugo ao se dividir: lança o fragmento para fora.</summary>
    public void Launch(Vector3 velocity, RoomController room, bool overCap)
    {
        Room = room;
        canInteract = !overCap; // acima do teto: só foge e derrete
        launchTimer = 0.4f;
        if (health == null) health = GetComponent<DummyHealth>();
        if (spawnInvulnerability > 0f)
        {
            health.isInvulnerable = true;
            invulnerableTimer = spawnInvulnerability;
        }
        if (rb == null) rb = GetComponent<Rigidbody>();
        rb.linearVelocity = velocity + Vector3.up * 1.5f;
        if (anim == null) anim = GetComponentInChildren<NexugoProceduralAnimator>();
        anim?.PlaySpawnPop();
    }

    public void MarkConsumed() => IsConsumed = true;

    // ─────────────────────────── Loop ───────────────────────────

    private void Update()
    {
        if (isDying || IsConsumed) return;
        if (player == null)
        {
            GameObject p = GameObject.FindGameObjectWithTag("Player");
            if (p != null) player = p.transform;
        }

        lifeTimer += Time.deltaTime;
        if (invulnerableTimer > 0f)
        {
            invulnerableTimer -= Time.deltaTime;
            if (invulnerableTimer <= 0f) health.isInvulnerable = false;
        }
        if (launchTimer > 0f) { launchTimer -= Time.deltaTime; return; }
        if (health.IsStunned) return;

        retargetTimer -= Time.deltaTime;
        if (retargetTimer <= 0f)
        {
            retargetTimer = 0.25f;
            ChooseTarget();
        }

        if (!fleeing) noTargetTimer = 0f;
        else noTargetTimer += Time.deltaTime;

        if (meltWhenIdle && (noTargetTimer >= noTargetTimeout || lifeTimer >= maxLifetime))
        {
            Melt(true);
            return;
        }

        TryInteract();

        if (hasMoveTarget)
        {
            motor.UpdatePath(moveTarget, Time.deltaTime);
            Vector3 dir = motor.GetSteerDirection(moveTarget);
            Vector3 look = fleeing && player != null ? NexugoMotor.FlatDirection(transform.position, player.position, dir) : dir;
            if (look.sqrMagnitude > 0.001f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(look), rotationSpeed * Time.deltaTime);
        }
    }

    private void FixedUpdate()
    {
        CurrentSpeed = rb != null ? new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z).magnitude : 0f;
        if (isDying || IsConsumed || launchTimer > 0f) return;
        if (health.IsStunned || !hasMoveTarget) { motor.Stop(); return; }

        if (NexugoMotor.FlatDistance(transform.position, moveTarget) < 0.35f) { motor.Stop(); return; }
        motor.Move(motor.GetSteerDirection(moveTarget), fleeing ? fleeSpeed : moveSpeed);
    }

    // ─────────────────────────── Decisão ───────────────────────────

    private void ChooseTarget()
    {
        healTarget = null;
        fleeing = false;
        IsSeeking = false;

        if (canInteract)
        {
            // 1) Nexugo ferido mais próximo
            float best = searchRadius * searchRadius;
            var nexugos = NexugoColony.Nexugos;
            for (int i = 0; i < nexugos.Count; i++)
            {
                Nexugo_AI n = nexugos[i];
                if (!NexugoColony.CanBeHealed(n)) continue;
                float d = (n.transform.position - transform.position).sqrMagnitude;
                if (d < best) { best = d; healTarget = n; }
            }
            if (healTarget != null)
            {
                moveTarget = healTarget.transform.position;
                hasMoveTarget = IsSeeking = true;
                return;
            }

            // 2) Grupo de 4 fragmentos livres (de qualquer pai) → ponto de encontro no centro
            NexugoColony.GetNearestFree(this, transform.position, searchRadius, 4, group);
            if (group.Count >= 4)
            {
                Vector3 c = Vector3.zero;
                for (int i = 0; i < 4; i++) c += group[i].transform.position;
                moveTarget = c / 4f;
                hasMoveTarget = IsSeeking = true;
                return;
            }
        }

        // 3) Sem alvo: mantém distância do jogador
        fleeing = true;
        if (player != null && NexugoMotor.FlatDistance(transform.position, player.position) < fleeDistance)
        {
            Vector3 away = NexugoMotor.FlatDirection(player.position, transform.position, -transform.forward);
            moveTarget = transform.position + away * 3f;
            hasMoveTarget = true;
        }
        else
        {
            hasMoveTarget = false;
        }
    }

    private void TryInteract()
    {
        if (!canInteract) return;

        if (healTarget != null)
        {
            // Mede da borda do corpo do alvo (o tamanho do Nexugo pode mudar no prefab ou ao virar Elite)
            if (NexugoMotor.FlatDistance(transform.position, healTarget.transform.position) <= healContactDistance + healTarget.BodyRadius)
                NexugoColony.TryHeal(this, healTarget, healPercent);
            return;
        }

        if (fleeing) return;

        // Fusão: 4 fragmentos livres perto uns dos outros
        NexugoColony.GetNearestFree(this, transform.position, fuseDistance, 4, group);
        if (group.Count >= 4)
            NexugoColony.TryFuse(group, nexugoPrefab);
    }

    // ─────────────────────────── Fim ───────────────────────────

    /// <summary>Absorvido por um Nexugo (cura) ou por uma fusão: escorrega até o alvo e some.</summary>
    public void AbsorbInto(Transform target)
    {
        IsConsumed = true;
        if (isDying) return;
        isDying = true;
        StartCoroutine(AbsorbRoutine(target));
    }

    private IEnumerator AbsorbRoutine(Transform target)
    {
        PrepareForRemoval();
        Vector3 start = transform.position;
        float t = 0f;
        float dur = Mathf.Max(0.1f, meltDuration * 0.7f);
        anim?.PlayAbsorb(dur);
        while (t < dur)
        {
            t += Time.deltaTime;
            if (target != null)
                transform.position = Vector3.Lerp(start, target.position + Vector3.up * 0.3f, t / dur);
            yield return null;
        }
        Finish();
    }

    /// <summary>Morte (vida zerada) ou timeout: derrete no lugar, sem drops.</summary>
    private void Melt(bool timeout)
    {
        if (isDying) return;
        isDying = true;
        IsConsumed = true;
        if (timeout) Debug.Log($"[NEXUGO] Fragmento derreteu sozinho após {noTargetTimer:F1}s sem alvo.");
        PrepareForRemoval();
        float dur = anim != null ? anim.PlayMelt(meltDuration) : 0f;
        Invoke(nameof(Finish), dur);
    }

    private void PrepareForRemoval()
    {
        health.isInvulnerable = true;
        if (health.healthBarSlider != null) health.healthBarSlider.gameObject.SetActive(false);
        foreach (Collider c in GetComponentsInChildren<Collider>()) c.enabled = false;
        if (rb != null) { rb.linearVelocity = Vector3.zero; rb.isKinematic = true; }
        NexugoColony.Unregister(this);
    }

    private void Finish()
    {
        NexugoColony.RemoveFromRoom(gameObject, Room);
        Destroy(gameObject);
    }
}
